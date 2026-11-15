<?php

namespace App\Services;

use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use App\Models\Tarefa;
use App\Services\Email\CaixaDeEmail;
use Illuminate\Database\UniqueConstraintViolationException;
use Illuminate\Http\Client\ConnectionException;
use Illuminate\Http\Client\RequestException;
use Illuminate\Support\Collection;
use Illuminate\Support\Facades\Cache;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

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
    public function __construct(private LeitorDeEml $leitor) {}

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
     * Aprovar: cria a tarefa com a conversa do e-mail. Os outros e-mails pendentes da mesma
     * conversa entram nela em seguida, sem precisar de nova revisão.
     *
     * @param  array<string, mixed>  $dados  campos da tarefa, já validados
     */
    public function aprovar(EmailRecebido $email, array $dados): Tarefa
    {
        $tarefa = DB::transaction(function () use ($email, $dados) {
            $tarefa = Tarefa::create($dados + ['abertura' => today()]);

            // O primeiro e-mail entra inteiro, com o que veio citado nele: é o contexto da tarefa.
            $this->gravarMensagem($email, $tarefa, $email->corpo);
            $tarefa->registrarEvento('Tarefa aberta a partir de um e-mail.');
            $email->update(['situacao' => EmailRecebido::APROVADO, 'tarefa_id' => $tarefa->id]);

            return $tarefa;
        });

        foreach ($this->pendentesDaConversa($email) as $outro) {
            $this->destinar($outro);
        }

        return $tarefa;
    }

    /** Reprovar: o e-mail e o resto da conversa ficam de fora, inclusive o que chegar depois. */
    public function reprovar(EmailRecebido $email): void
    {
        $email->update(['situacao' => EmailRecebido::REPROVADO]);

        foreach ($this->pendentesDaConversa($email) as $outro) {
            $outro->update(['situacao' => EmailRecebido::REPROVADO]);
        }
    }

    /** Desfaz a reprovação: o e-mail volta a esperar revisão. */
    public function restaurar(EmailRecebido $email): void
    {
        $email->update(['situacao' => EmailRecebido::PENDENTE]);
    }

    /**
     * Decide e grava a situação de um e-mail novo ou ainda pendente.
     */
    public function destinar(EmailRecebido $email): void
    {
        // Já está numa tarefa: chegou por outra caixa, ou veio citado dentro de um e-mail aprovado.
        $tarefaId = Mensagem::where('impressao', $email->impressao)->value('tarefa_id')
            ?? EmailRecebido::whereNotNull('tarefa_id')->where('referencias', 'like', '%'.$email->impressao.'%')->value('tarefa_id');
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

        // Fora da pasta escolhida, só interessa resposta de conversa que já virou tarefa.
        if (! $mensagem['na_pasta']) {
            $daTarefa = filled($mensagem['thread_id']) && $conexao->emailsRecebidos()
                ->where('thread_id', $mensagem['thread_id'])->whereNotNull('tarefa_id')->exists();
            if (! $daTarefa) {
                return false;
            }
        }

        $bruto = $caixa->bruto($token, $mensagem['id']);
        if ($bruto === null) {
            return false; // apagado entre a listagem e o download
        }
        $lido = $this->leitor->ler($bruto);

        $email = $conexao->emailsRecebidos()->make([
            'id_externo' => $mensagem['id'],
            'thread_id' => $mensagem['thread_id'],
            'message_id' => $lido['message_id'] ? Str::limit($lido['message_id'], 250, '') : null,
            'impressao' => EmailRecebido::impressao($lido['message_id'], $lido['de_email'], $lido['data'], $lido['corpo']),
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

        try {
            $this->destinar($email);
        } catch (UniqueConstraintViolationException) {
            return false; // outra busca registrou o mesmo e-mail enquanto este era baixado
        }

        return true;
    }

    /** Responde a uma conversa que já é tarefa: pela conversa no provedor ou pelas referências do e-mail. */
    private function tarefaDaConversa(EmailRecebido $email): ?Tarefa
    {
        $tarefaId = null;

        if (filled($email->thread_id)) {
            $tarefaId = EmailRecebido::where('conexao_id', $email->conexao_id)
                ->where('thread_id', $email->thread_id)
                ->whereNotNull('tarefa_id')
                ->value('tarefa_id');
        }

        $referencias = $email->referencias ?? [];
        if (! $tarefaId && $referencias !== []) {
            $tarefaId = Mensagem::whereIn('impressao', $referencias)->value('tarefa_id')
                ?? EmailRecebido::whereIn('impressao', $referencias)->whereNotNull('tarefa_id')->value('tarefa_id');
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
