<?php

namespace App\Http\Controllers;

use App\Models\Aparencia;
use App\Models\Mensagem;
use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Configurações → Aparência: cada pessoa escolhe a própria aparência (uma das fixas, a
 * automática ou uma das criadas pelos usuários), o estilo visual, o modo do chat e o formato do texto.
 */
class AparenciaController extends Controller
{
    /** Como o formulário identifica uma aparência de usuário entre as opções: "usuario-12". */
    private const PREFIXO = 'usuario-';

    public function edit(Request $request): View
    {
        $pessoa = $request->user();

        return view('configuracoes.aparencia', [
            'paletas' => Pessoa::PALETAS,
            'aparencias' => Aparencia::emOrdemAlfabetica(),
            'atual' => $pessoa->aparencia_id ? self::PREFIXO.$pessoa->aparencia_id : $pessoa->paleta,
            'prefixo' => self::PREFIXO,
            'estilos' => Pessoa::ESTILOS,
            'estilo' => $pessoa->estiloEscolhido(),
            'modosDeChat' => Pessoa::MODOS_DE_CHAT,
            'modoDeChat' => $pessoa->modoDeChat(),
            'formatos' => Mensagem::FORMATOS,
            'formato' => $pessoa->formatoDeTexto(),
        ]);
    }

    public function update(Request $request): RedirectResponse
    {
        $dados = $request->validate([
            'paleta' => ['nullable', 'string', Rule::in([
                ...array_keys(Pessoa::PALETAS),
                ...Aparencia::pluck('id')->map(fn (int $id) => self::PREFIXO.$id),
            ])],
            'modo_chat' => ['nullable', 'string', Rule::in(array_keys(Pessoa::MODOS_DE_CHAT))],
            'estilo' => ['nullable', 'string', Rule::in(array_keys(Pessoa::ESTILOS))],
            'formato_texto' => ['nullable', 'string', Rule::in(array_keys(Mensagem::FORMATOS))],
        ]);

        $escolha = $dados['paleta'] ?? null;
        $deUsuario = $escolha !== null && str_starts_with($escolha, self::PREFIXO);

        $pessoa = $request->user();
        $pessoa->update([
            'paleta' => $deUsuario ? null : $escolha,
            'aparencia_id' => $deUsuario ? (int) substr($escolha, strlen(self::PREFIXO)) : null,
            // Formulário antigo ou incompleto não apaga a escolha do modo de chat.
            'modo_chat' => $dados['modo_chat'] ?? $pessoa->modo_chat,
            'estilo' => $dados['estilo'] ?? $pessoa->estilo,
            'formato_texto' => $dados['formato_texto'] ?? $pessoa->formato_texto,
        ]);
        $pessoa->unsetRelation('aparencia');

        return redirect()->route('configuracoes.aparencia.edit')->with('aviso', 'Aparência atualizada.');
    }
}
