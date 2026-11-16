<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Support\Str;

/**
 * Aparência criada por uma pessoa em Configurações → Aparência: um nome e duas cores
 * (fundo e texto). Qualquer pessoa pode usar; só quem criou ou quem tem a permissão aparencias.moderar altera.
 * As demais tonalidades (bordas fracas, texto secundário) são misturadas no app.css.
 */
#[Fillable(['nome', 'cor_fundo', 'cor_texto', 'pessoa_id'])]
class Aparencia extends Model
{
    use ExclusaoLogica;

    protected $table = 'aparencias';

    /**
     * Contraste mínimo entre as duas cores. É só uma trava contra cores quase iguais, que
     * deixariam a tela em branco para quem a usa; gosto e conforto de leitura ficam com a pessoa.
     */
    public const CONTRASTE_MINIMO = 1.5;

    /** @return BelongsTo<Pessoa, $this> */
    public function autor(): BelongsTo
    {
        return $this->belongsTo(Pessoa::class, 'pessoa_id');
    }

    /**
     * Quem está usando esta aparência.
     *
     * @return HasMany<Pessoa, $this>
     */
    public function pessoas(): HasMany
    {
        return $this->hasMany(Pessoa::class);
    }

    public function podeSerAlteradaPor(Pessoa $pessoa): bool
    {
        return $this->pessoa_id === $pessoa->id || $pessoa->can('aparencias.moderar');
    }

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->with('autor')->withCount('pessoas')->get()
            ->sortBy(fn (self $aparencia) => Str::lower(Str::ascii($aparencia->nome)).' '.$aparencia->id, SORT_NATURAL)
            ->values();
    }

    /** As duas cores como variáveis de CSS, para o <html> ou para um cartão de amostra. */
    public function estilo(): string
    {
        // Fundo claro pede campos e barras de rolagem claros; fundo escuro, escuros.
        $esquema = $this->clara() ? 'light' : 'dark';

        return "--cor-fundo: {$this->cor_fundo}; --cor-texto: {$this->cor_texto}; color-scheme: {$esquema};";
    }

    /** Se o fundo é claro (pede campos e barras claros, e o tema claro no estilo DevBoard). */
    public function clara(): bool
    {
        return self::luminancia($this->cor_fundo) > 0.4;
    }

    /** Contraste entre duas cores #rrggbb, de 1 (iguais) a 21 (preto e branco), pela fórmula da WCAG. */
    public static function contraste(string $corA, string $corB): float
    {
        $a = self::luminancia($corA);
        $b = self::luminancia($corB);

        return (max($a, $b) + 0.05) / (min($a, $b) + 0.05);
    }

    private static function luminancia(string $cor): float
    {
        [$r, $g, $b] = array_map(function (string $par): float {
            $canal = hexdec($par) / 255;

            return $canal <= 0.03928 ? $canal / 12.92 : (($canal + 0.055) / 1.055) ** 2.4;
        }, str_split(ltrim($cor, '#'), 2));

        return 0.2126 * $r + 0.7152 * $g + 0.0722 * $b;
    }
}
