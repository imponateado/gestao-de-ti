<?php

namespace App\Http\Controllers;

use App\Models\Diretriz;
use App\Models\Projeto;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Arr;
use Illuminate\Support\Facades\DB;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Aba Diretrizes: só listar, adicionar e excluir (não há edição; errou, exclui e cria de novo).
 * Quem lê as diretrizes no dia a dia é o modal da tarefa, que não pede permissão nenhuma.
 */
class DiretrizController extends Controller
{
    public function index(): View
    {
        return view('diretrizes.index', [
            'diretrizes' => Diretriz::with('projetos')->latest('id')->get(),
            'projetos' => Projeto::emOrdemAlfabetica(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        $request->merge(['titulo' => trim((string) $request->input('titulo'))]);
        $dados = $request->validate([
            'titulo' => ['required', 'string', 'max:120'],
            'descricao' => ['nullable', 'string', 'max:5000'],
            'projetos' => ['nullable', 'array'],
            'projetos.*' => ['integer', 'distinct', Rule::exists('projetos', 'id')->withoutTrashed()],
        ]);

        DB::transaction(function () use ($dados) {
            $projetos = Arr::pull($dados, 'projetos') ?? [];
            Diretriz::create($dados)->projetos()->sync($projetos);
        });

        return redirect()->route('diretrizes.index')->with('aviso', 'Diretriz adicionada.');
    }

    public function destroy(Diretriz $diretriz): RedirectResponse
    {
        $diretriz->delete();

        return redirect()->route('diretrizes.index')->with('aviso', 'Diretriz excluída.');
    }
}
