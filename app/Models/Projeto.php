<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsToMany;
use Illuminate\Support\Str;

/**
 * Projeto de pessoas, cadastrado na aba Projetos. Uma pessoa pode estar em vários projetos.
 */
#[Fillable(['nome'])]
class Projeto extends Model
{
    protected $table = 'projetos';

    /** @return BelongsToMany<Pessoa, $this> */
    public function pessoas(): BelongsToMany
    {
        return $this->belongsToMany(Pessoa::class, 'pessoa_projeto');
    }

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->withCount('pessoas')->get()
            ->sortBy(fn (self $projeto) => Str::lower(Str::ascii($projeto->nome)), SORT_NATURAL)
            ->values();
    }
}
