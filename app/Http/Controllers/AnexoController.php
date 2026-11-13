<?php

namespace App\Http\Controllers;

use App\Models\Anexo;
use Illuminate\Support\Facades\Storage;
use Symfony\Component\HttpFoundation\StreamedResponse;

/**
 * Entrega um anexo da conversa. A rota exige login: os arquivos não ficam em pasta pública.
 */
class AnexoController extends Controller
{
    public function show(Anexo $anexo): StreamedResponse
    {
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
