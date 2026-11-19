<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Support\Str;
use Symfony\Component\HtmlSanitizer\HtmlSanitizer;
use Symfony\Component\HtmlSanitizer\HtmlSanitizerConfig;

#[Fillable(['autor_id', 'autor_nome', 'tipo', 'texto', 'formato', 'impressao'])]
class Mensagem extends Model
{
    public const MENSAGEM = 'mensagem';

    public const EVENTO = 'evento';

    public const TEXTO = 'texto';

    /** Como o texto de uma mensagem é lido (Configurações → Aparência). E-mails e eventos são sempre texto puro. */
    public const FORMATOS = [
        self::TEXTO => 'Texto puro',
        'markdown' => 'Markdown',
        'html' => 'HTML',
    ];

    protected $table = 'mensagens';

    private static ?HtmlSanitizer $higienizador = null;

    /** @return BelongsTo<Tarefa, $this> */
    public function tarefa(): BelongsTo
    {
        return $this->belongsTo(Tarefa::class);
    }

    /** @return HasMany<Anexo, $this> */
    public function anexos(): HasMany
    {
        return $this->hasMany(Anexo::class)->orderBy('id');
    }

    /** @return BelongsTo<Pessoa, $this> */
    public function autor(): BelongsTo
    {
        // Pessoa excluída (exclusão lógica) continua assinando as mensagens que escreveu.
        return $this->belongsTo(Pessoa::class, 'autor_id')->withTrashed();
    }

    /** O texto em HTML já higienizado, pronto para a tela e para o e-mail; null em texto puro. */
    public function html(): ?string
    {
        return self::paraHtml((string) $this->texto, $this->formato);
    }

    /** Texto em Markdown ou HTML convertido e higienizado; null em texto puro. Também usado pelas diretrizes. */
    public static function paraHtml(string $texto, ?string $formato): ?string
    {
        if (! in_array($formato, ['markdown', 'html'], true)) {
            return null;
        }

        // Enter no chat é quebra de linha também no Markdown.
        $html = $formato === 'markdown'
            ? (string) Str::markdown($texto, ['renderer' => ['soft_break' => "<br>\n"]])
            : $texto;

        // O texto vem de quem escreveu: só passam marcações de formatação, sem scripts, estilos nem imagens.
        return (self::$higienizador ??= new HtmlSanitizer((new HtmlSanitizerConfig)
            ->allowElement('p')->allowElement('br')->allowElement('hr')
            ->allowElement('strong')->allowElement('b')->allowElement('em')->allowElement('i')
            ->allowElement('u')->allowElement('s')->allowElement('del')
            ->allowElement('code')->allowElement('pre')->allowElement('blockquote')
            ->allowElement('ul')->allowElement('ol')->allowElement('li')
            ->allowElement('h1')->allowElement('h2')->allowElement('h3')->allowElement('h4')->allowElement('h5')->allowElement('h6')
            ->allowElement('table')->allowElement('thead')->allowElement('tbody')->allowElement('tr')->allowElement('th')->allowElement('td')
            ->allowElement('a', ['href'])
            ->allowLinkSchemes(['http', 'https', 'mailto'])
            ->forceAttribute('a', 'target', '_blank')
            ->forceAttribute('a', 'rel', 'noopener noreferrer')))
            ->sanitize($html);
    }
}
