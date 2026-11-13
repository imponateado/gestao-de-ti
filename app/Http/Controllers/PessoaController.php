<?php

namespace App\Http\Controllers;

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
            'pessoas' => Pessoa::withCount('tarefas')->orderBy('id')->get(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        Pessoa::create($this->validar($request));

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa criada.');
    }

    public function update(Request $request, Pessoa $pessoa): RedirectResponse
    {
        $pessoa->update($this->validar($request, $pessoa));

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa atualizada.');
    }

    public function destroy(Pessoa $pessoa): RedirectResponse
    {
        $pessoa->delete();

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Pessoa $pessoa = null): array
    {
        return $request->validate([
            'nome' => ['required', 'string', 'max:120'],
            'email' => ['required', 'email', 'max:255', Rule::unique('pessoas', 'email')->ignore($pessoa)],
            'time' => ['required', 'string', 'max:60'],
            'papel' => ['required', Rule::in(Pessoa::PAPEIS)],
        ]);
    }
}
