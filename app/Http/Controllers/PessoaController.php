<?php

namespace App\Http\Controllers;

use App\Models\Papel;
use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\Validation\ValidationException;
use Illuminate\View\View;

/**
 * Qualquer pessoa logada vê a lista e pode solicitar a adição de alguém.
 * Criar direto, editar, excluir, aprovar e recusar são só para administradores
 * (as rotas dessas ações exigem a permissão "administrar").
 */
class PessoaController extends Controller
{
    public function index(): View
    {
        return view('pessoas.index', [
            'pessoas' => Pessoa::emOrdemAlfabetica(Pessoa::withCount(['tarefas', 'passkeys'])->where('situacao', Pessoa::ATIVA)),
            'solicitacoes' => Pessoa::emOrdemAlfabetica(Pessoa::withCount('passkeys')->where('situacao', Pessoa::PENDENTE)),
            'papeis' => Papel::emOrdemAlfabetica(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        $ehAdmin = $request->user()->admin;
        // Quem não é administrador só consegue solicitar, mesmo que envie o formulário de criação direta.
        $solicitacao = $request->boolean('solicitacao') || ! $ehAdmin;

        $dados = $this->validar($request, podeDefinirAdmin: $ehAdmin && ! $solicitacao);

        if ($solicitacao) {
            Pessoa::create($dados + ['situacao' => Pessoa::PENDENTE, 'admin' => false]);

            return redirect()->route('pessoas.index')
                ->with('aviso', 'Solicitação registrada. Ela aguarda a aprovação de um administrador.');
        }

        $pessoa = Pessoa::create($dados);

        // Sem senha, a pessoa nova entra pelo link de acesso, onde cadastra a passkey dela.
        return redirect()->route('pessoas.index')
            ->with('aviso', 'Pessoa criada.')
            ->with('convite', ['nome' => $pessoa->nome, 'url' => $pessoa->gerarConvite()]);
    }

    public function update(Request $request, Pessoa $pessoa): RedirectResponse
    {
        $dados = $this->validar($request, $pessoa, podeDefinirAdmin: true);

        if ($pessoa->is($request->user()) && array_key_exists('admin', $dados) && ! $dados['admin']) {
            throw ValidationException::withMessages([
                'admin' => 'Você não pode tirar o seu próprio acesso de administrador.',
            ]);
        }

        $pessoa->update($dados);

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa atualizada.');
    }

    /** Aprova uma solicitação de adição: a pessoa passa a poder entrar no sistema. */
    public function aprovar(Pessoa $pessoa): RedirectResponse
    {
        abort_unless($pessoa->situacao === Pessoa::PENDENTE, 404);

        $pessoa->update(['situacao' => Pessoa::ATIVA]);

        $resposta = redirect()->route('pessoas.index')
            ->with('aviso', "Solicitação aprovada: {$pessoa->nome} agora faz parte do sistema.");

        // Quem pediu acesso pela tela de login já cadastrou a passkey; os demais precisam do link.
        return $pessoa->passkeys()->exists()
            ? $resposta
            : $resposta->with('convite', ['nome' => $pessoa->nome, 'url' => $pessoa->gerarConvite()]);
    }

    public function destroy(Request $request, Pessoa $pessoa): RedirectResponse
    {
        if ($pessoa->is($request->user())) {
            return redirect()->route('pessoas.index')->with('aviso', 'Você não pode excluir a si mesmo.');
        }

        $eraSolicitacao = $pessoa->situacao === Pessoa::PENDENTE;
        $pessoa->delete();

        return redirect()->route('pessoas.index')
            ->with('aviso', $eraSolicitacao ? 'Solicitação recusada.' : 'Pessoa excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Pessoa $pessoa = null, bool $podeDefinirAdmin = false): array
    {
        $dados = $request->validate([
            'nome' => ['required', 'string', 'max:120'],
            'email' => ['required', 'email', 'max:255', Rule::unique('pessoas', 'email')->ignore($pessoa)],
            'time' => ['required', 'string', 'max:60'],
            'papel' => ['required', 'string', Rule::exists('papeis', 'nome')],
            'admin' => ['nullable', 'boolean'],
        ]);

        if ($podeDefinirAdmin && $request->filled('admin')) {
            $dados['admin'] = $request->boolean('admin');
        } else {
            unset($dados['admin']);
        }

        return $dados;
    }
}
