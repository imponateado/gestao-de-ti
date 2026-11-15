<?php

namespace App\Http\Controllers;

use App\Models\Sprint;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Aba Sprints. Todos veem a lista; adicionar, editar e excluir são só para
 * administradores (ver routes/web.php).
 */
class SprintController extends Controller
{
    public function index(): View
    {
        return view('sprints.index', ['sprints' => Sprint::daMaisRecente()]);
    }

    public function store(Request $request): RedirectResponse
    {
        Sprint::create($this->validar($request));

        return redirect()->route('sprints.index')->with('aviso', 'Sprint adicionada.');
    }

    public function update(Request $request, Sprint $sprint): RedirectResponse
    {
        $sprint->update($this->validar($request, $sprint));

        return redirect()->route('sprints.index')->with('aviso', 'Sprint atualizada.');
    }

    public function destroy(Sprint $sprint): RedirectResponse
    {
        // As tarefas continuam existindo, só ficam sem sprint.
        $sprint->delete();

        return redirect()->route('sprints.index')->with('aviso', 'Sprint excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Sprint $sprint = null): array
    {
        $request->merge(['nome' => trim((string) $request->input('nome'))]);
        $this->datasParaOBanco($request, 'inicio', 'fim');

        return $request->validate([
            'nome' => ['required', 'string', 'max:60', Rule::unique('sprints', 'nome')->withoutTrashed()->ignore($sprint)],
            'objetivo' => ['nullable', 'string', 'max:500'],
            'inicio' => ['required', 'date_format:Y-m-d'],
            'fim' => ['required', 'date_format:Y-m-d', 'after_or_equal:inicio'],
        ]);
    }
}
