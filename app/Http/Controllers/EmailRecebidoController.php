<?php

namespace App\Http\Controllers;

use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Sprint;
use App\Models\Triagem;
use App\Services\LeitorDeEml;
use App\Services\RecebimentoDeEmails;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Collection;
use Illuminate\Support\Str;
use Illuminate\View\View;

/**
 * Aba E-mails: os e-mails trazidos das caixas conectadas esperando revisão. Aprovar cria a
 * tarefa com os campos revisados no modal; reprovar deixa o e-mail e o resto da conversa de fora. Cada pessoa vê só os e-mails das próprias contas.
 */
class EmailRecebidoController extends Controller
{
    public function index(Request $request, LeitorDeEml $leitor): View
    {
        $conexoes = $request->user()->conexoes()->get();
        $pessoas = Pessoa::emOrdemAlfabetica();

        $emails = EmailRecebido::whereIn('conexao_id', $conexoes->pluck('id'))
            ->with(['conexao', 'tarefa'])
            ->get();

        return view('emails.index', [
            'conversas' => $this->conversas($emails, $leitor, $pessoas->keyBy('id')),
            'totalDeEmails' => $emails->count(),
            'conexoes' => $conexoes,
            'pessoas' => $pessoas,
            'projetos' => Projeto::emOrdemAlfabetica(),
            'triagens' => Triagem::emOrdemAlfabetica(),
            'sprints' => Sprint::daMaisRecente(),
        ]);
    }

    /** Aprovar: cria a tarefa com os campos revisados no modal e a conversa do e-mail. */
    public function update(Request $request, EmailRecebido $email, RecebimentoDeEmails $recebimento): RedirectResponse
    {
        $this->conferirDono($request, $email);
        if ($email->situacao !== EmailRecebido::PENDENTE) {
            return $this->voltar('Esse e-mail já foi revisado.');
        }

        $this->datasParaOBanco($request, 'prazo');
        $tarefa = $recebimento->aprovar($email, $request->validate(TarefaController::regras()));

        return $this->voltar('Tarefa '.str_pad($tarefa->id, 4, '0', STR_PAD_LEFT).' criada a partir do e-mail.');
    }

    public function reprovar(Request $request, EmailRecebido $email, RecebimentoDeEmails $recebimento): RedirectResponse
    {
        $this->conferirDono($request, $email);
        if ($email->situacao !== EmailRecebido::PENDENTE) {
            return $this->voltar('Esse e-mail já foi revisado.');
        }

        $recebimento->reprovar($email);

        return $this->voltar('Conversa reprovada. As próximas mensagens dela também ficam de fora.');
    }

    public function restaurar(Request $request, EmailRecebido $email, RecebimentoDeEmails $recebimento): RedirectResponse
    {
        $this->conferirDono($request, $email);
        if ($email->situacao !== EmailRecebido::REPROVADO) {
            return $this->voltar('Só um e-mail reprovado pode voltar para a revisão.');
        }

        $recebimento->restaurar($email);

        return $this->voltar('A conversa voltou para a revisão.');
    }

    /** "Buscar agora": lê as caixas de quem está logado sem esperar a busca automática. */
    public function buscar(Request $request, RecebimentoDeEmails $recebimento): RedirectResponse
    {
        $conexoes = $request->user()->conexoes()->get()->filter->buscaEmails();
        if ($conexoes->isEmpty()) {
            return $this->voltar('Nenhuma conta busca e-mails ainda: conecte uma e escolha a pasta em Configurações → Conexões.');
        }

        set_time_limit(120);

        $novos = 0;
        $erros = [];
        foreach ($conexoes as $conexao) {
            $novos += $recebimento->buscar($conexao);
            if ($conexao->erro_de_busca) {
                $erros[] = $conexao->erro_de_busca;
            }
        }

        $aviso = match ($novos) {
            0 => 'Nenhum e-mail novo.',
            1 => '1 e-mail novo.',
            default => "{$novos} e-mails novos.",
        };

        return $this->voltar(implode(' ', [$aviso, ...$erros]));
    }

    /**
     * Agrupa os e-mails em conversas (a conversa do provedor, dentro da mesma caixa): a lista
     * mostra uma linha por conversa, e aprovar cria uma tarefa com ela inteira.
     *
     * @param  Collection<int, EmailRecebido>  $emails
     * @param  Collection<int, Pessoa>  $pessoas  pessoas ativas, por id
     * @return Collection<int, array<string, mixed>>
     */
    private function conversas(Collection $emails, LeitorDeEml $leitor, Collection $pessoas): Collection
    {
        return $emails
            ->groupBy(fn (EmailRecebido $email) => $email->thread_id ? $email->conexao_id.'|'.$email->thread_id : 'email-'.$email->id)
            ->map(function (Collection $grupo) use ($leitor, $pessoas) {
                $grupo = $grupo->sortBy(fn (EmailRecebido $email) => [$email->recebido_em?->timestamp ?? PHP_INT_MAX, $email->id])->values();
                $pendentes = $grupo->where('situacao', EmailRecebido::PENDENTE)->values();
                $situacao = match (true) {
                    $pendentes->isNotEmpty() => EmailRecebido::PENDENTE,
                    $grupo->contains('situacao', EmailRecebido::APROVADO) => EmailRecebido::APROVADO,
                    $grupo->contains('situacao', EmailRecebido::ADICIONADO) => EmailRecebido::ADICIONADO,
                    default => EmailRecebido::REPROVADO,
                };
                // Quem escreveu: a pessoa do sistema (pelo e-mail) ou, se não for ninguém daqui, o remetente.
                $pessoa = fn (EmailRecebido $email) => $pessoas[$email->autorId() ?? 0] ?? null;
                $autor = fn (EmailRecebido $email) => $pessoa($email)?->nome ?? ($email->de ?: 'Remetente desconhecido');
                $primeiro = $pendentes->first() ?? $grupo->first();

                return [
                    // Aprovar, reprovar e restaurar agem sobre a conversa a partir deste e-mail.
                    'email' => $situacao === EmailRecebido::REPROVADO ? $grupo->firstWhere('situacao', EmailRecebido::REPROVADO) : $primeiro,
                    'situacao' => $situacao,
                    'assunto' => $grupo->first()->assunto ?: '(sem assunto)',
                    'participantes' => $grupo->map($autor)->unique()->values()->all(),
                    'quantidade' => $grupo->count(),
                    'ultima' => $grupo->max('recebido_em'),
                    'tarefa' => $grupo->firstWhere('tarefa_id', '!=', null)?->tarefa,
                    'conta' => Conexao::PROVEDORES[$primeiro->conexao->provedor],
                    'titulo' => $primeiro->tituloSugerido(),
                    // O que entra na tarefa ao aprovar: o primeiro e-mail inteiro e, das respostas, só o texto novo.
                    'mensagens' => $pendentes->map(fn (EmailRecebido $email, int $posicao) => [
                        'autor' => $autor($email),
                        // Como no chat das tarefas: as mensagens de quem está logado aparecem como "minhas".
                        'autor_id' => $pessoa($email)?->id,
                        'autor_avatar' => $pessoa($email)?->avatarUrl(),
                        'quando' => $email->recebido_em?->format('d/m/Y H:i'),
                        'texto' => Str::limit(trim($posicao === 0 ? $email->corpo : $leitor->textoNovo($email->corpo)) ?: '(e-mail sem texto)', EmailRecebido::MAXIMO_DE_TEXTO - 3, '...'),
                    ])->all(),
                    'anexos' => $pendentes->flatMap(fn (EmailRecebido $email) => $email->anexos ?? [])->unique()->values()->all(),
                ];
            })
            ->sortByDesc(fn (array $conversa) => $conversa['ultima']?->timestamp ?? 0)
            ->values();
    }

    private function conferirDono(Request $request, EmailRecebido $email): void
    {
        abort_unless($email->conexao->pessoa_id === $request->user()->id, 403);
    }

    private function voltar(string $aviso): RedirectResponse
    {
        return redirect()->route('emails.index')->with('aviso', $aviso);
    }
}
