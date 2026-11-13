<?php

namespace App\Http\Controllers;

use App\Models\Anexo;
use App\Models\Mensagem;
use App\Models\Tarefa;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

/**
 * Chat interno de uma tarefa. Responde em JSON: é consumido pelo public/js/chat.js.
 */
class MensagemController extends Controller
{
    public function index(Tarefa $tarefa): JsonResponse
    {
        $mensagens = $tarefa->mensagens()->with(['autor', 'anexos'])->orderBy('id')->get();

        return response()->json($mensagens->map($this->formatar(...))->values());
    }

    public function store(Request $request, Tarefa $tarefa): JsonResponse
    {
        // Vale mensagem só com texto, só com anexos ou com os dois.
        $dados = $request->validate([
            'texto' => ['nullable', 'required_without:anexos', 'string', 'max:2000'],
            'anexos' => ['nullable', 'array', 'max:'.Anexo::MAXIMO_POR_MENSAGEM],
            'anexos.*' => ['file', 'max:'.Anexo::limiteEmKb()],
        ]);

        $mensagem = DB::transaction(function () use ($request, $tarefa, $dados) {
            // O autor é sempre quem está logado, nunca um valor vindo do formulário.
            $mensagem = $tarefa->mensagens()->create([
                'tipo' => Mensagem::MENSAGEM,
                'texto' => $dados['texto'] ?? '',
                'autor_id' => $request->user()->id,
            ]);

            foreach ($request->file('anexos', []) as $arquivo) {
                $mensagem->anexos()->create([
                    'nome' => Str::limit($arquivo->getClientOriginalName(), 200, ''),
                    // No disco o arquivo ganha um nome sorteado e sem extensão: o nome original nunca vira caminho.
                    'caminho' => $arquivo->storeAs(Anexo::pastaDaTarefa($tarefa->id), Str::random(40), Anexo::DISCO),
                    'tipo' => $arquivo->getMimeType() ?: 'application/octet-stream',
                    'tamanho' => $arquivo->getSize(),
                ]);
            }

            return $mensagem;
        });

        return response()->json($this->formatar($mensagem->load(['autor', 'anexos'])), 201);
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
            'anexos' => $mensagem->anexos->map(fn (Anexo $anexo) => [
                'id' => $anexo->id,
                'nome' => $anexo->nome,
                'tamanho' => $anexo->tamanhoLegivel(),
                'imagem' => $anexo->ehImagem(),
                'url' => route('anexos.show', $anexo),
            ])->all(),
        ];
    }
}
