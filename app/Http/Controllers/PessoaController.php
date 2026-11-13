<?php

namespace App\Http\Controllers;

use App\Models\Papel;
use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

class PessoaController extends Controller
{
    public function index(): View
    {
        return view('pessoas.index', [
            'pessoas' => Pessoa::emOrdemAlfabetica(Pessoa::withCount('tarefas')->where('situacao', Pessoa::ATIVA)),
            'solicitacoes' => Pessoa::emOrdemAlfabetica(Pessoa::where('situacao', Pessoa::PENDENTE)),
            'papeis' => Papel::emOrdemAlfabetica(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        $dados = $this->validar($request);

        // "Solicitar adição de pessoa": entra como pendente e só vira pessoa do sistema ao ser aprovada.
        if ($request->boolean('solicitacao')) {
            Pessoa::create($dados + ['situacao' => Pessoa::PENDENTE]);

            return redirect()->route('pessoas.index')->with('aviso', 'Solicitação registrada. Ela aguarda aprovação.');
        }

        Pessoa::create($dados);

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa criada.');
    }

    public function update(Request $request, Pessoa $pessoa): RedirectResponse
    {
        $pessoa->update($this->validar($request, $pessoa));

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa atualizada.');
    }

    /**
     * Aprova uma solicitação de adição.
     * TODO: quando existir login, restringir a administradores (aqui e em destroy, para recusar).
     */
    public function aprovar(Pessoa $pessoa): RedirectResponse
    {
        abort_unless($pessoa->situacao === Pessoa::PENDENTE, 404);

        $pessoa->update(['situacao' => Pessoa::ATIVA]);

        return redirect()->route('pessoas.index')->with('aviso', "Solicitação aprovada: {$pessoa->nome} agora faz parte do sistema.");
    }

    public function destroy(Pessoa $pessoa): RedirectResponse
    {
        $eraSolicitacao = $pessoa->situacao === Pessoa::PENDENTE;
        $pessoa->delete();

        return redirect()->route('pessoas.index')->with('aviso', $eraSolicitacao ? 'Solicitação recusada.' : 'Pessoa excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Pessoa $pessoa = null): array
    {
        return $request->validate([
            'nome' => ['required', 'string', 'max:120'],
            'email' => ['required', 'email', 'max:255', Rule::unique('pessoas', 'email')->ignore($pessoa)],
            'time' => ['required', 'string', 'max:60'],
            'papel' => ['required', 'string', Rule::exists('papeis', 'nome')],
        ]);
    }
}
