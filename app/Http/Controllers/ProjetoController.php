<?php

namespace App\Http\Controllers;

use App\Models\Projeto;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Aba Projetos. Todos veem a lista; adicionar, editar e excluir são só para
 * administradores (ver routes/web.php).
 */
class ProjetoController extends Controller
{
    public function index(): View
    {
        return view('projetos.index', ['projetos' => Projeto::emOrdemAlfabetica()]);
    }

    public function store(Request $request): RedirectResponse
    {
        Projeto::create($this->validar($request));

        return redirect()->route('projetos.index')->with('aviso', 'Projeto adicionado.');
    }

    public function update(Request $request, Projeto $projeto): RedirectResponse
    {
        $projeto->update($this->validar($request, $projeto));

        return redirect()->route('projetos.index')->with('aviso', 'Projeto atualizado.');
    }

    public function destroy(Projeto $projeto): RedirectResponse
    {
        // As pessoas continuam existindo, só deixam de estar neste projeto.
        $projeto->delete();

        return redirect()->route('projetos.index')->with('aviso', 'Projeto excluído.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Projeto $projeto = null): array
    {
        $request->merge(['nome' => trim((string) $request->input('nome'))]);

        return $request->validate([
            'nome' => ['required', 'string', 'max:60', Rule::unique('projetos', 'nome')->withoutTrashed()->ignore($projeto)],
        ]);
    }
}
