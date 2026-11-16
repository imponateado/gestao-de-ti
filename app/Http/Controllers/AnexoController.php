<?php

namespace App\Http\Controllers;

use App\Models\Anexo;
use Illuminate\Support\Facades\Gate;
use Illuminate\Support\Facades\Storage;
use Symfony\Component\HttpFoundation\StreamedResponse;

/**
 * Entrega um anexo da conversa. A rota exige login: os arquivos não ficam em pasta pública.
 */
class AnexoController extends Controller
{
    public function show(Anexo $anexo): StreamedResponse
    {
        // Só quem enxerga a tarefa baixa os anexos dela (withTrashed: a tarefa excluída guarda os anexos).
        $tarefa = $anexo->mensagem->tarefa()->withTrashed()->first();
        abort_unless($tarefa && Gate::allows('acessar-tarefa', $tarefa), 403);
        abort_unless(Storage::disk(Anexo::DISCO)->exists($anexo->caminho), 404);

        // Só imagens comuns abrem dentro do navegador; todo o resto é baixado, para que um
        // arquivo enviado por alguém (HTML, SVG...) nunca rode como página do sistema.
        return Storage::disk(Anexo::DISCO)->response(
            $anexo->caminho,
            $anexo->nome,
            ['Content-Type' => $anexo->ehImagem() ? $anexo->tipo : 'application/octet-stream', 'X-Content-Type-Options' => 'nosniff'],
            $anexo->ehImagem() ? 'inline' : 'attachment',
        );
    }
}
