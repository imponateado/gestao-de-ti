<?php

namespace App\Http\Controllers;

use App\Models\Anexo;
use App\Models\Mensagem;
use App\Models\Tarefa;
use App\Services\RespostaPorEmail;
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

    /** A conversa inteira em JSON, um item por mensagem, para guardar ou levar a outro lugar. Anexos só pelo nome. */
    public function exportar(Tarefa $tarefa): JsonResponse
    {
        $mensagens = $tarefa->mensagens()->with(['autor', 'anexos'])->orderBy('id')->get()->map(function (Mensagem $mensagem) {
            $dados = $this->formatar($mensagem);

            return [
                'tipo' => $dados['tipo'],
                'quando' => $dados['quando'],
                'autor' => $dados['autor'],
                'texto' => $dados['texto'],
                'formato' => $mensagem->formato,
                'anexos' => array_column($dados['anexos'], 'nome'),
            ];
        });

        return response()->json([
            'tarefa' => ['numero' => $tarefa->numero(), 'titulo' => $tarefa->titulo, 'status' => $tarefa->status],
            'exportada_em' => now()->format('d/m/Y H:i'),
            'mensagens' => $mensagens,
        ], 200, [
            'Content-Disposition' => "attachment; filename=\"tarefa-{$tarefa->numero()}.json\"",
        ], JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
    }

    public function store(Request $request, Tarefa $tarefa, RespostaPorEmail $respostaPorEmail): JsonResponse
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
                'formato' => $request->user()->formatoDeTexto(),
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

        $enviou = $respostaPorEmail->enviar($mensagem);

        // Relacionar muda a tarefa: a menção só relaciona para quem pode editar tarefas.
        $mencionadas = $request->user()->can('tarefas.editar')
            ? $this->relacionarMencionadas($request, $tarefa, (string) ($dados['texto'] ?? ''))
            : [];

        // "relacionadas": tarefas que passaram a ser relacionadas por esta mensagem, para a tela
        // atualizar o campo e recarregar a conversa (que ganhou as linhas automáticas).
        // "recarregar": a conversa ganhou linhas automáticas (relação, falha no envio por e-mail).
        return response()->json($this->formatar($mensagem->load(['autor', 'anexos'])) + [
            'relacionadas' => $mencionadas,
            'recarregar' => $mencionadas !== [] || ! $enviou,
        ], 201);
    }

    /**
     * Escrever "#0012" (ou "#12") numa mensagem relaciona esta tarefa à de número 12, se ela existir
     * e a pessoa puder vê-la (senão a resposta revelaria o título de uma tarefa alheia).
     *
     * @return list<array{id: int, titulo: string}> as relações novas
     */
    private function relacionarMencionadas(Request $request, Tarefa $tarefa, string $texto): array
    {
        preg_match_all('/(?<![\w&#])#(\d{1,9})\b/u', $texto, $achados);
        $ids = array_diff(array_unique(array_map('intval', $achados[1])), [$tarefa->id]);
        if ($ids === []) {
            return [];
        }

        $novas = [];
        foreach (Tarefa::whereKey($ids)->visiveisPara($request->user())->orderBy('id')->get() as $outra) {
            if ($tarefa->relacionar($outra, ' (mencionada na conversa)')) {
                $novas[] = ['id' => $outra->id, 'titulo' => $outra->titulo];
            }
        }

        return $novas;
    }

    /** @return array<string, mixed> */
    private function formatar(Mensagem $mensagem): array
    {
        return [
            'id' => $mensagem->id,
            'tipo' => $mensagem->tipo,
            'texto' => $mensagem->texto,
            // Markdown e HTML já chegam higienizados; null = texto puro, que a tela mostra como texto.
            'html' => $mensagem->html(),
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
