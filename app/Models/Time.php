<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsToMany;
use Illuminate\Support\Str;

/**
 * Time de pessoas, cadastrado na aba Times. Uma pessoa pode estar em vários times.
 */
#[Fillable(['nome'])]
class Time extends Model
{
    use ExclusaoLogica;

    protected $table = 'times';

    /** @return BelongsToMany<Pessoa, $this> */
    public function pessoas(): BelongsToMany
    {
        return $this->belongsToMany(Pessoa::class, 'pessoa_time');
    }

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->withCount('pessoas')->get()
            ->sortBy(fn (self $time) => Str::lower(Str::ascii($time->nome)), SORT_NATURAL)
            ->values();
    }
}
