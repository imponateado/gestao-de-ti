<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsToMany;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Support\Str;

/**
 * Projeto, cadastrado na aba Projetos. Uma pessoa pode estar em vários projetos;
 * uma tarefa pertence a no máximo um.
 */
#[Fillable(['nome'])]
class Projeto extends Model
{
    use ExclusaoLogica;

    protected $table = 'projetos';

    /** @return BelongsToMany<Pessoa, $this> */
    public function pessoas(): BelongsToMany
    {
        return $this->belongsToMany(Pessoa::class, 'pessoa_projeto');
    }

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class);
    }

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->withCount(['pessoas', 'tarefas'])->get()
            ->sortBy(fn (self $projeto) => Str::lower(Str::ascii($projeto->nome)), SORT_NATURAL)
            ->values();
    }
}
