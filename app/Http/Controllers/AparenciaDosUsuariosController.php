<?php

namespace App\Http\Controllers;

use App\Models\Aparencia;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\ValidationException;

/**
 * Configurações → Aparência → "Aparências dos usuários": qualquer pessoa adiciona uma
 * (nome e duas cores) e todos podem usar. Editar e excluir, só quem criou ou um administrador.
 */
class AparenciaDosUsuariosController extends Controller
{
    public function store(Request $request): RedirectResponse
    {
        $aparencia = Aparencia::create($this->validar($request) + ['pessoa_id' => $request->user()->id]);

        // Quem cria uma aparência quer vê-la: já passa a usá-la.
        $request->user()->update(['paleta' => null, 'aparencia_id' => $aparencia->id]);
        $request->user()->unsetRelation('aparencia');

        return $this->voltar('Aparência adicionada e aplicada para você.');
    }

    public function update(Request $request, Aparencia $aparencia): RedirectResponse
    {
        abort_unless($aparencia->podeSerAlteradaPor($request->user()), 403);

        $aparencia->update($this->validar($request));

        return $this->voltar('Aparência atualizada.');
    }

    public function destroy(Request $request, Aparencia $aparencia): RedirectResponse
    {
        abort_unless($aparencia->podeSerAlteradaPor($request->user()), 403);

        // Quem a estava usando volta para a automática (a aparência excluída deixa de ser encontrada).
        $aparencia->delete();

        return $this->voltar('Aparência excluída.');
    }

    private function voltar(string $aviso): RedirectResponse
    {
        return redirect()->route('configuracoes.aparencia.edit')->with('aviso', $aviso);
    }

    /** @return array<string, mixed> */
    private function validar(Request $request): array
    {
        $request->merge([
            'nome' => trim((string) $request->input('nome')),
            'cor_fundo' => strtolower((string) $request->input('cor_fundo')),
            'cor_texto' => strtolower((string) $request->input('cor_texto')),
        ]);

        $dados = $request->validate([
            'nome' => ['required', 'string', 'max:40'],
            'cor_fundo' => ['required', 'string', 'regex:/^#[0-9a-f]{6}$/'],
            'cor_texto' => ['required', 'string', 'regex:/^#[0-9a-f]{6}$/'],
        ]);

        if (Aparencia::contraste($dados['cor_fundo'], $dados['cor_texto']) < Aparencia::CONTRASTE_MINIMO) {
            throw ValidationException::withMessages([
                'cor_texto' => 'As duas cores são quase iguais: o texto sumiria no fundo. Escolha cores mais diferentes entre si.',
            ]);
        }

        return $dados;
    }
}
