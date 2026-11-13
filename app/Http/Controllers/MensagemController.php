<?php

namespace App\Http\Controllers;

use App\Models\Mensagem;
use App\Models\Tarefa;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;

/**
 * Chat interno de uma tarefa. Responde em JSON: é consumido pelo public/js/chat.js.
 */
class MensagemController extends Controller
{
    public function index(Tarefa $tarefa): JsonResponse
    {
        $mensagens = $tarefa->mensagens()->with('autor')->orderBy('id')->get();

        return response()->json($mensagens->map($this->formatar(...))->values());
    }

    public function store(Request $request, Tarefa $tarefa): JsonResponse
    {
        $dados = $request->validate([
            'texto' => ['required', 'string', 'max:2000'],
        ]);

        // O autor é sempre quem está logado, nunca um valor vindo do formulário.
        $mensagem = $tarefa->mensagens()->create($dados + [
            'tipo' => Mensagem::MENSAGEM,
            'autor_id' => $request->user()->id,
        ]);

        return response()->json($this->formatar($mensagem->load('autor')), 201);
    }

    /** @return array<string, mixed> */
    private function formatar(Mensagem $mensagem): array
    {
        return [
            'id' => $mensagem->id,
            'tipo' => $mensagem->tipo,
            'texto' => $mensagem->texto,
            'autor_id' => $mensagem->autor_id,
            // Quem escreveu: a pessoa cadastrada ou, em e-mail importado, o nome do remetente.
            'autor' => $mensagem->autor?->nome ?? $mensagem->autor_nome,
            'autor_avatar' => $mensagem->autor?->avatarUrl(),
            'quando' => $mensagem->created_at->format('d/m/Y H:i'),
        ];
    }
}
