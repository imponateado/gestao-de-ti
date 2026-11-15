<?php

namespace App\Http\Controllers;

use App\Models\EmailRecebido;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Sprint;
use App\Models\Triagem;
use App\Services\RecebimentoDeEmails;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\View\View;

/**
 * Aba E-mails: os e-mails trazidos das caixas conectadas esperando revisão. Aprovar abre a
 * tarefa (com o formulário preenchido pela IA, quando ela está configurada); reprovar deixa
 * o e-mail e o resto da conversa de fora. Cada pessoa vê só os e-mails das próprias contas.
 */
class EmailRecebidoController extends Controller
{
    public function index(Request $request): View
    {
        $conexoes = $request->user()->conexoes()->get();

        return view('emails.index', [
            'emails' => EmailRecebido::whereIn('conexao_id', $conexoes->pluck('id'))
                ->with(['conexao', 'tarefa'])
                ->orderByDesc('recebido_em')
                ->orderByDesc('id')
                ->get(),
            'conexoes' => $conexoes,
            'pessoas' => Pessoa::emOrdemAlfabetica(),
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

        return $this->voltar('E-mail reprovado. As próximas mensagens dessa conversa também ficam de fora.');
    }

    public function restaurar(Request $request, EmailRecebido $email, RecebimentoDeEmails $recebimento): RedirectResponse
    {
        $this->conferirDono($request, $email);
        if ($email->situacao !== EmailRecebido::REPROVADO) {
            return $this->voltar('Só um e-mail reprovado pode voltar para a revisão.');
        }

        $recebimento->restaurar($email);

        return $this->voltar('O e-mail voltou para a revisão.');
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

    private function conferirDono(Request $request, EmailRecebido $email): void
    {
        abort_unless($email->conexao->pessoa_id === $request->user()->id, 403);
    }

    private function voltar(string $aviso): RedirectResponse
    {
        return redirect()->route('emails.index')->with('aviso', $aviso);
    }
}
