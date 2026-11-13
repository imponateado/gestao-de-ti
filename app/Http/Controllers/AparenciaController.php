<?php

namespace App\Http\Controllers;

use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Configurações → Aparência: cada pessoa escolhe a própria paleta de cores.
 */
class AparenciaController extends Controller
{
    public function edit(Request $request): View
    {
        return view('configuracoes.aparencia', [
            'paletas' => Pessoa::PALETAS,
            'atual' => $request->user()->paleta,
        ]);
    }

    public function update(Request $request): RedirectResponse
    {
        $dados = $request->validate([
            'paleta' => ['nullable', 'string', Rule::in(array_keys(Pessoa::PALETAS))],
        ]);

        $request->user()->update(['paleta' => $dados['paleta'] ?? null]);

        return redirect()->route('configuracoes.aparencia.edit')->with('aviso', 'Aparência atualizada.');
    }
}
