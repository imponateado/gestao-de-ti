<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Http\UploadedFile;

/**
 * Arquivo anexado a uma mensagem da conversa de uma tarefa.
 * Fica no disco privado (storage/app/private) e só sai pelo AnexoController, para quem está logado.
 */
#[Fillable(['nome', 'caminho', 'tipo', 'tamanho', 'impressao'])]
class Anexo extends Model
{
    public const DISCO = 'local';

    public const MAXIMO_POR_MENSAGEM = 5;

    /** Limite do sistema para cada arquivo, em MB. O PHP pode impor um menor (ver limiteEmKb). */
    public const MAXIMO_EM_MB = 10;

    /** Imagens que o navegador mostra direto no chat. SVG fica de fora: pode carregar script. */
    public const IMAGENS = ['image/png', 'image/jpeg', 'image/gif', 'image/webp'];

    protected $table = 'anexos';

    /** @return BelongsTo<Mensagem, $this> */
    public function mensagem(): BelongsTo
    {
        return $this->belongsTo(Mensagem::class);
    }

    public function ehImagem(): bool
    {
        return in_array($this->tipo, self::IMAGENS, true);
    }

    /** Pasta dos anexos de uma tarefa, para apagar tudo junto quando ela é excluída. */
    public static function pastaDaTarefa(int $tarefaId): string
    {
        return "anexos/{$tarefaId}";
    }

    /**
     * Tamanho máximo aceito por arquivo, em KB: o do sistema ou o do PHP (upload_max_filesize
     * e post_max_size), o que for menor. Assim a tela avisa antes de o PHP recusar o envio.
     */
    public static function limiteEmKb(): int
    {
        $doPhp = min(UploadedFile::getMaxFilesize(), self::emBytes((string) ini_get('post_max_size')) ?: PHP_INT_MAX);

        return (int) floor(min(self::MAXIMO_EM_MB * 1024 * 1024, $doPhp) / 1024);
    }

    public function tamanhoLegivel(): string
    {
        return $this->tamanho >= 1024 * 1024
            ? number_format($this->tamanho / 1024 / 1024, 1, ',', '.').' MB'
            : max(1, (int) round($this->tamanho / 1024)).' KB';
    }

    private static function emBytes(string $valor): int
    {
        $numero = (int) $valor;

        return match (strtoupper(substr(trim($valor), -1))) {
            'G' => $numero * 1024 ** 3,
            'M' => $numero * 1024 ** 2,
            'K' => $numero * 1024,
            default => $numero,
        };
    }
}
