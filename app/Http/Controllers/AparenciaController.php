<?php

namespace App\Http\Controllers;

use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\Validation\ValidationException;
use Illuminate\View\View;

/**
 * Configurações → Aparência: cada pessoa escolhe a própria paleta de cores e o modo do chat.
 */
class AparenciaController extends Controller
{
    public function edit(Request $request): View
    {
        return view('configuracoes.aparencia', [
            'paletas' => Pessoa::PALETAS,
            'atual' => $request->user()->paleta,
            'corFundo' => $request->user()->cor_fundo ?? '#001b2e',
            'corTexto' => $request->user()->cor_texto ?? '#7fdbff',
            'modosDeChat' => Pessoa::MODOS_DE_CHAT,
            'modoDeChat' => $request->user()->modoDeChat(),
        ]);
    }

    public function update(Request $request): RedirectResponse
    {
        $personalizada = $request->input('paleta') === Pessoa::PALETA_PERSONALIZADA;
        $cor = [Rule::requiredIf($personalizada), 'nullable', 'string', 'regex:/^#[0-9a-fA-F]{6}$/'];

        $dados = $request->validate([
            'paleta' => ['nullable', 'string', Rule::in([...array_keys(Pessoa::PALETAS), Pessoa::PALETA_PERSONALIZADA])],
            'cor_fundo' => $cor,
            'cor_texto' => $cor,
            'modo_chat' => ['nullable', 'string', Rule::in(array_keys(Pessoa::MODOS_DE_CHAT))],
        ]);

        if ($personalizada && Pessoa::contraste($dados['cor_fundo'], $dados['cor_texto']) < Pessoa::CONTRASTE_MINIMO) {
            throw ValidationException::withMessages([
                'cor_texto' => 'As duas cores são quase iguais: o texto sumiria no fundo. Escolha cores mais diferentes entre si.',
            ]);
        }

        $pessoa = $request->user();
        $pessoa->update([
            'paleta' => $dados['paleta'] ?? null,
            // As cores escolhidas ficam guardadas mesmo quando a pessoa volta para outra paleta.
            'cor_fundo' => $personalizada ? strtolower($dados['cor_fundo']) : $pessoa->cor_fundo,
            'cor_texto' => $personalizada ? strtolower($dados['cor_texto']) : $pessoa->cor_texto,
            // Formulário antigo ou incompleto não apaga a escolha do modo de chat.
            'modo_chat' => $dados['modo_chat'] ?? $pessoa->modo_chat,
        ]);

        return redirect()->route('configuracoes.aparencia.edit')->with('aviso', 'Aparência atualizada.');
    }
}
