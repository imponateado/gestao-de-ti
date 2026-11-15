<?php

namespace App\Http\Controllers;

use App\Models\Triagem;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Aba Triagem. Todos veem a lista; adicionar, editar e excluir são só para
 * administradores (ver routes/web.php).
 */
class TriagemController extends Controller
{
    public function index(): View
    {
        return view('triagens.index', ['triagens' => Triagem::emOrdemAlfabetica()]);
    }

    public function store(Request $request): RedirectResponse
    {
        Triagem::create($this->validar($request));

        return redirect()->route('triagens.index')->with('aviso', 'Triagem adicionada.');
    }

    public function update(Request $request, Triagem $triagem): RedirectResponse
    {
        $triagem->update($this->validar($request, $triagem));

        return redirect()->route('triagens.index')->with('aviso', 'Triagem atualizada.');
    }

    public function destroy(Triagem $triagem): RedirectResponse
    {
        // As tarefas continuam existindo, só ficam sem triagem.
        $triagem->delete();

        return redirect()->route('triagens.index')->with('aviso', 'Triagem excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Triagem $triagem = null): array
    {
        $request->merge([
            'titulo' => trim((string) $request->input('titulo')),
            'cor' => strtolower((string) $request->input('cor')),
        ]);

        return $request->validate([
            'titulo' => ['required', 'string', 'max:60', Rule::unique('triagens', 'titulo')->withoutTrashed()->ignore($triagem)],
            'cor' => ['required', 'string', 'regex:/^#[0-9a-f]{6}$/'],
        ]);
    }
}
