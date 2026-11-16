<?php

namespace App\Services;

use App\Models\Anexo;
use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use App\Models\Papel;
use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Services\Email\CaixaDeEmail;
use finfo;
use Illuminate\Database\UniqueConstraintViolationException;
use Illuminate\Http\Client\ConnectionException;
use Illuminate\Http\Client\RequestException;
use Illuminate\Support\Collection;
use Illuminate\Support\Facades\Cache;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Storage;
use Illuminate\Support\Str;
use Throwable;

/**
 * Traz os e-mails das caixas conectadas e decide o destino de cada um.
 *
 * Um e-mail é identificado pela impressão (sha256 do Message-ID, ver EmailRecebido::impressao):
 * - se a impressão já está numa tarefa, não entra de novo;
 * - se é resposta de uma conversa que já virou tarefa, entra direto na conversa da tarefa;
 * - se a conversa foi reprovada, fica de fora;
 * - senão, espera revisão na aba E-mails.
 */
class RecebimentoDeEmails
{
    /**
     * E-mails em formato bruto já em mãos, pela impressão: os anexos saem deles. Na busca, é o
     * que acabou de ser baixado; na aprovação, o que foi baixado de novo antes de gravar.
     *
     * @var array<string, ?string>
     */
    private array $brutos = [];

    public function __construct(private LeitorDeEml $leitor)
    {
        // E-mails com prints colados passam de 128MB entre download (base64 no JSON) e leitura.
        // shortcut: a aprovação guarda a conversa inteira na memória, usar arquivos temporários se 512MB não bastar.
        ini_set('memory_limit', '512M');
    }

    /** Lê as novidades de uma conexão. Devolve quantos e-mails novos foram registrados. */
    public function buscar(Conexao $conexao): int
    {
        if (! $conexao->buscaEmails()) {
            return 0;
        }

        // "Buscar agora" e a busca agendada não leem a mesma caixa ao mesmo tempo. A trava dura até
        // uma hora porque a primeira busca de uma pasta cheia baixa todos os e-mails dela.
        return Cache::lock("buscar-emails-{$conexao->id}", 3600)->get(fn () => $this->buscarSemConcorrencia($conexao)) ?? 0;
    }

    private function buscarSemConcorrencia(Conexao $conexao): int
    {
        $token = $conexao->tokenDeAcesso();
        if ($token === null) {
            $conexao->update(['erro_de_busca' => 'O acesso à conta venceu. Conecte a conta de novo.']);

            return 0;
        }

        try {
            $caixa = $conexao->caixa();
            $novidades = $caixa->novidades($token, $conexao->pasta, $conexao->cursor);

            $registrados = 0;
            foreach ($novidades['mensagens'] as $mensagem) {
                $registrados += $this->registrar($conexao, $caixa, $token, $mensagem) ? 1 : 0;
            }
            $registrados += $this->completarConversas($conexao, $caixa, $token);
        } catch (RequestException $erro) {
            $status = $erro->response->status();
            if (! in_array($status, [401, 403], true)) {
                report($erro);
            }
            $conexao->update(['erro_de_busca' => in_array($status, [401, 403], true)
                ? 'O provedor recusou o acesso. Conecte a conta de novo.'
                : "O provedor respondeu com erro ({$status}). A próxima busca tenta de novo."]);

            return 0;
        } catch (ConnectionException) {
            $conexao->update(['erro_de_busca' => 'Não foi possível falar com o provedor. A próxima busca tenta de novo.']);

            return 0;
        }

        // O cursor só anda depois de tudo registrado: se algo falhar no meio, a próxima busca
        // relê o mesmo trecho, e o que já foi registrado é pulado.
        $conexao->update(['cursor' => $novidades['cursor'], 'buscado_em' => now(), 'erro_de_busca' => null]);

        return $registrados;
    }

    /**
     * Aprovar: cria uma tarefa com a conversa inteira, em ordem cronológica. O e-mail mais antigo
     * entra completo (é o contexto); os outros, só com o texto novo de cada resposta.
     *
     * @param  array<string, mixed>  $dados  campos da tarefa, já validados
     */
    public function aprovar(EmailRecebido $email, array $dados): Tarefa
    {
        $conversa = $this->pendentesDaConversa($email)->push($email)
            ->sortBy(fn (EmailRecebido $item) => [$item->recebido_em?->timestamp ?? PHP_INT_MAX, $item->id])
            ->values();
        $primeiro = $conversa->shift();

        // Os anexos não ficam guardados enquanto o e-mail espera revisão: baixa de novo, antes de
        // abrir a transação, só os e-mails que têm algum.
        foreach ($conversa->concat([$primeiro]) as $item) {
            if (! empty($item->anexos) && ! array_key_exists($item->impressao, $this->brutos)) {
                $this->brutos[$item->impressao] = $this->baixar($item);
            }
        }

        return DB::transaction(function () use ($primeiro, $conversa, $dados) {
            $tarefa = Tarefa::create($dados + ['abertura' => today()]);

            $this->gravarMensagem($primeiro, $tarefa, $primeiro->corpo);
            $primeiro->update(['situacao' => EmailRecebido::APROVADO, 'tarefa_id' => $tarefa->id]);

            foreach ($conversa as $resposta) {
                $this->destinar($resposta);
            }

            $tarefa->registrarEvento('Tarefa aberta a partir de um e-mail.');

            return $tarefa;
        });
    }

    /** Reprovar: o e-mail e o resto da conversa ficam de fora, inclusive o que chegar depois. */
    public function reprovar(EmailRecebido $email): void
    {
        $email->update(['situacao' => EmailRecebido::REPROVADO]);

        foreach ($this->pendentesDaConversa($email) as $outro) {
            $outro->update(['situacao' => EmailRecebido::REPROVADO]);
        }
    }

    /** Desfaz a reprovação: a conversa volta a esperar revisão. */
    public function restaurar(EmailRecebido $email): void
    {
        EmailRecebido::where('situacao', EmailRecebido::REPROVADO)
            ->where(fn ($consulta) => $consulta->whereKey($email->getKey())
                ->when(filled($email->thread_id), fn ($mesma) => $mesma->orWhere(fn ($conversa) => $conversa
                    ->where('conexao_id', $email->conexao_id)->where('thread_id', $email->thread_id))))
            ->update(['situacao' => EmailRecebido::PENDENTE]);
    }

    /**
     * Decide e grava a situação de um e-mail novo ou ainda pendente.
     */
    public function destinar(EmailRecebido $email): void
    {
        // Já está numa tarefa: chegou por outra caixa, ou veio citado dentro de um e-mail aprovado.
        $tarefaId = Mensagem::where('impressao', $email->impressao)->whereHas('tarefa')->value('tarefa_id')
            ?? EmailRecebido::whereHas('tarefa')->where('referencias', 'like', '%'.$email->impressao.'%')->value('tarefa_id');
        if ($tarefaId) {
            $email->fill(['situacao' => EmailRecebido::ADICIONADO, 'tarefa_id' => $tarefaId])->save();

            return;
        }

        if ($tarefa = $this->tarefaDaConversa($email)) {
            $this->adicionar($email, $tarefa);

            return;
        }

        if ($this->conversaReprovada($email)) {
            $email->fill(['situacao' => EmailRecebido::REPROVADO])->save();

            return;
        }

        $email->fill(['situacao' => EmailRecebido::PENDENTE])->save();
    }

    /** @param  array{id: string, thread_id: ?string, na_pasta: bool}  $mensagem */
    private function registrar(Conexao $conexao, CaixaDeEmail $caixa, string $token, array $mensagem): bool
    {
        if ($conexao->emailsRecebidos()->where('id_externo', $mensagem['id'])->exists()) {
            return false;
        }

        // Fora da pasta escolhida (enviadas, caixa de entrada), só interessa o que é de uma conversa
        // que já está no sistema: esperando revisão ou já virou tarefa. Reprovada, não.
        if (! $mensagem['na_pasta']) {
            $daConversa = filled($mensagem['thread_id']) && $conexao->emailsRecebidos()
                ->where('thread_id', $mensagem['thread_id'])
                ->where(fn ($consulta) => $consulta->where('situacao', EmailRecebido::PENDENTE)->orWhereHas('tarefa'))
                ->exists();
            if (! $daConversa) {
                return false;
            }
        }

        $bruto = $caixa->bruto($token, $mensagem['id']);
        if ($bruto === null) {
            return false; // apagado entre a listagem e o download
        }
        $lido = $this->leitor->ler($bruto);
        $impressao = EmailRecebido::impressao($lido['message_id'], $lido['de_email'], $lido['data'], $lido['corpo']);

        // Cópia de uma mensagem que já está aqui (a mesma mensagem duas vezes na caixa).
        if ($conexao->emailsRecebidos()->where('impressao', $impressao)->exists()) {
            return false;
        }

        $email = $conexao->emailsRecebidos()->make([
            'id_externo' => $mensagem['id'],
            'thread_id' => $mensagem['thread_id'],
            'message_id' => $lido['message_id'] ? Str::limit($lido['message_id'], 250, '') : null,
            'impressao' => $impressao,
            'referencias' => array_map(EmailRecebido::impressaoDoId(...), $lido['referencias']),
            'assunto' => Str::limit($lido['assunto'], 250, '...'),
            'de' => Str::limit($lido['de'], 250, '...'),
            'de_email' => $lido['de_email'] ? Str::limit($lido['de_email'], 250, '') : null,
            'para' => $lido['para'],
            'cc' => $lido['cc'],
            'recebido_em' => $lido['data'],
            'corpo' => $lido['corpo'],
            'anexos' => $lido['anexos'],
        ]);
        $email->setRelation('conexao', $conexao);

        $this->brutos[$impressao] = $bruto; // se entrar direto numa tarefa, os anexos saem daqui
        try {
            $this->destinar($email);
        } catch (UniqueConstraintViolationException) {
            return false; // outra busca registrou o mesmo e-mail enquanto este era baixado
        } finally {
            unset($this->brutos[$impressao]);
        }

        return true;
    }

    /**
     * A pasta só tem parte de cada conversa: as respostas que a pessoa enviou ficam nos Enviados.
     * Para cada conversa pendente ainda não completada, busca as outras mensagens dela na caixa
     * inteira, uma vez só. Devolve quantas mensagens novas entraram.
     */
    private function completarConversas(Conexao $conexao, CaixaDeEmail $caixa, string $token): int
    {
        $conversas = $conexao->emailsRecebidos()
            ->where('situacao', EmailRecebido::PENDENTE)
            ->where('conversa_completa', false)
            ->whereNotNull('thread_id')
            ->distinct()
            ->pluck('thread_id');

        $registrados = 0;
        foreach ($conversas as $threadId) {
            foreach ($caixa->conversa($token, $threadId) as $mensagem) {
                $registrados += $this->registrar($conexao, $caixa, $token, $mensagem) ? 1 : 0;
            }
            $conexao->emailsRecebidos()->where('thread_id', $threadId)->update(['conversa_completa' => true]);
        }

        return $registrados;
    }

    /** Responde a uma conversa que já é tarefa: pela conversa no provedor ou pelas referências do e-mail. */
    private function tarefaDaConversa(EmailRecebido $email): ?Tarefa
    {
        $tarefaId = null;

        if (filled($email->thread_id)) {
            $tarefaId = EmailRecebido::where('conexao_id', $email->conexao_id)
                ->where('thread_id', $email->thread_id)
                ->whereHas('tarefa') // tarefa excluída não puxa mais a conversa
                ->value('tarefa_id');
        }

        $referencias = $email->referencias ?? [];
        if (! $tarefaId && $referencias !== []) {
            $tarefaId = Mensagem::whereIn('impressao', $referencias)->whereHas('tarefa')->value('tarefa_id')
                ?? EmailRecebido::whereIn('impressao', $referencias)->whereHas('tarefa')->value('tarefa_id');
        }

        return $tarefaId ? Tarefa::find($tarefaId) : null;
    }

    private function conversaReprovada(EmailRecebido $email): bool
    {
        $reprovados = EmailRecebido::where('situacao', EmailRecebido::REPROVADO)
            ->when($email->exists, fn ($consulta) => $consulta->whereKeyNot($email->getKey()));

        if (filled($email->thread_id)
            && (clone $reprovados)->where('conexao_id', $email->conexao_id)->where('thread_id', $email->thread_id)->exists()) {
            return true;
        }

        return ($email->referencias ?? []) !== []
            && (clone $reprovados)->whereIn('impressao', $email->referencias)->exists();
    }

    /** Entra na conversa da tarefa só o que foi escrito nesta resposta, com a data do e-mail. */
    private function adicionar(EmailRecebido $email, Tarefa $tarefa): void
    {
        DB::transaction(function () use ($email, $tarefa) {
            $this->gravarMensagem($email, $tarefa, $this->leitor->textoNovo($email->corpo));
            $email->fill(['situacao' => EmailRecebido::ADICIONADO, 'tarefa_id' => $tarefa->id])->save();
        });
    }

    /** Grava o e-mail na conversa da tarefa, com o remetente, a data e a impressão dele. */
    private function gravarMensagem(EmailRecebido $email, Tarefa $tarefa, string $texto): void
    {
        $mensagem = $tarefa->mensagens()->make([
            'tipo' => Mensagem::MENSAGEM,
            'autor_id' => $email->autorId(),
            'autor_nome' => $email->de ? Str::limit($email->de, 117, '...') : null,
            'texto' => Str::limit(trim($texto) ?: '(e-mail sem texto)', EmailRecebido::MAXIMO_DE_TEXTO - 3, '...'),
            'impressao' => $email->impressao,
        ]);
        if ($email->recebido_em) {
            $mensagem->created_at = $email->recebido_em;
        }
        $mensagem->save();

        $this->anexarArquivos($email, $mensagem, $tarefa);
        $this->solicitarAdicao($email, $tarefa);
    }

    /**
     * Os arquivos do e-mail viram anexos da mensagem, como os enviados pelo chat. Um arquivo
     * idêntico a outro que já está na tarefa (a mesma imagem reanexada no histórico de cada
     * resposta) não entra de novo.
     */
    private function anexarArquivos(EmailRecebido $email, Mensagem $mensagem, Tarefa $tarefa): void
    {
        if (empty($email->anexos)) {
            return;
        }

        $bruto = array_key_exists($email->impressao, $this->brutos) ? $this->brutos[$email->impressao] : $this->baixar($email);
        if ($bruto === null) {
            $tarefa->registrarEvento('Os anexos do e-mail de '.($email->de ?: 'remetente desconhecido')
                .($email->recebido_em ? ' de '.$email->recebido_em->format('d/m/Y H:i') : '').' não puderam ser baixados.');

            return;
        }

        $naTarefa = Anexo::whereIn('mensagem_id', $tarefa->mensagens()->select('id'))
            ->whereNotNull('impressao')->pluck('impressao')->flip();

        foreach ($this->leitor->arquivos($bruto) as $arquivo) {
            $impressao = hash('sha256', $arquivo['conteudo']);
            if ($naTarefa->has($impressao)) {
                continue;
            }
            $naTarefa[$impressao] = true;

            // No disco, nome sorteado e sem extensão, como os anexos do chat.
            $caminho = Anexo::pastaDaTarefa($tarefa->id).'/'.Str::random(40);
            Storage::disk(Anexo::DISCO)->put($caminho, $arquivo['conteudo']);

            $mensagem->anexos()->create([
                'nome' => Str::limit($arquivo['nome'], 200, ''),
                'caminho' => $caminho,
                // Tipo detectado pelo conteúdo, não o declarado no e-mail (que pode mentir).
                'tipo' => Str::limit((new finfo(FILEINFO_MIME_TYPE))->buffer($arquivo['conteudo']) ?: 'application/octet-stream', 100, ''),
                'tamanho' => strlen($arquivo['conteudo']),
                'impressao' => $impressao,
            ]);
        }
    }

    /** O e-mail em formato bruto, baixado de novo da caixa; null se não der (acesso vencido, apagado). */
    private function baixar(EmailRecebido $email): ?string
    {
        $conexao = $email->conexao;
        $token = $conexao?->tokenDeAcesso();
        if ($token === null) {
            return null;
        }

        try {
            return $conexao->caixa()->bruto($token, $email->id_externo);
        } catch (Throwable $erro) {
            report($erro);

            return null;
        }
    }

    /**
     * Quem participa de uma conversa que virou tarefa (De, Para e Cc) e ainda não está no sistema
     * vira uma solicitação de adição na aba Pessoas, para um administrador aprovar ou recusar.
     * Recusada, a solicitação é apagada e volta se a pessoa aparecer de novo numa tarefa.
     */
    private function solicitarAdicao(EmailRecebido $email, Tarefa $tarefa): void
    {
        $papel = Papel::emOrdemAlfabetica()->first()?->nome;
        if ($papel === null) {
            return; // sem papéis cadastrados não dá para criar a solicitação
        }

        // O dono da caixa já está no sistema, mesmo que o e-mail da conta seja outro.
        $donos = array_filter([Str::lower((string) $email->conexao?->email), Str::lower((string) $email->conexao?->pessoa?->email)]);

        foreach ($email->participantes() as $endereco => $nome) {
            if (in_array($endereco, $donos, true) || mb_strlen($endereco) > 255
                || Pessoa::whereRaw('lower(email) = ?', [$endereco])->exists()) {
                continue;
            }

            try {
                Pessoa::create([
                    'nome' => Str::limit($nome ?: Str::before($endereco, '@'), 120, ''),
                    'email' => $endereco,
                    'papel' => $papel,
                    'situacao' => Pessoa::PENDENTE,
                    'admin' => false,
                    'origem' => 'E-mail da tarefa '.str_pad($tarefa->id, 4, '0', STR_PAD_LEFT),
                ]);
            } catch (UniqueConstraintViolationException) {
                // criada ao mesmo tempo por outra busca
            }
        }
    }

    /**
     * Os outros e-mails pendentes ligados a este: a mesma conversa na mesma caixa, a mesma
     * mensagem em outra caixa, e respostas a ele ou mensagens a que ele responde.
     *
     * @return Collection<int, EmailRecebido>
     */
    private function pendentesDaConversa(EmailRecebido $email)
    {
        return EmailRecebido::where('situacao', EmailRecebido::PENDENTE)
            ->whereKeyNot($email->getKey())
            ->where(function ($consulta) use ($email) {
                $consulta->where('impressao', $email->impressao)
                    ->orWhere('referencias', 'like', '%'.$email->impressao.'%')
                    ->orWhereIn('impressao', $email->referencias ?? []);
                if (filled($email->thread_id)) {
                    $consulta->orWhere(fn ($mesma) => $mesma->where('conexao_id', $email->conexao_id)->where('thread_id', $email->thread_id));
                }
            })
            ->orderBy('recebido_em')
            ->orderBy('id')
            ->get();
    }
}
