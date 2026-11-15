<?php

namespace App\Http\Controllers;

use App\Models\Time;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Aba Times. Todos veem a lista; adicionar, editar e excluir são só para
 * administradores (ver routes/web.php).
 */
class TimeController extends Controller
{
    public function index(): View
    {
        return view('times.index', ['times' => Time::emOrdemAlfabetica()]);
    }

    public function store(Request $request): RedirectResponse
    {
        Time::create($this->validar($request));

        return redirect()->route('times.index')->with('aviso', 'Time adicionado.');
    }

    public function update(Request $request, Time $time): RedirectResponse
    {
        $time->update($this->validar($request, $time));

        return redirect()->route('times.index')->with('aviso', 'Time atualizado.');
    }

    public function destroy(Time $time): RedirectResponse
    {
        // As pessoas continuam existindo, só deixam de estar neste time.
        $time->delete();

        return redirect()->route('times.index')->with('aviso', 'Time excluído.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Time $time = null): array
    {
        $request->merge(['nome' => trim((string) $request->input('nome'))]);

        return $request->validate([
            'nome' => ['required', 'string', 'max:60', Rule::unique('times', 'nome')->withoutTrashed()->ignore($time)],
        ]);
    }
}
