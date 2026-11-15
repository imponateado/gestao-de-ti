<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Support\Str;

/**
 * Classificação de triagem de uma tarefa: um título e uma cor, cadastrados na aba Triagem.
 * Na lista de tarefas aparece só a cor; o título fica no modal e ao passar o mouse.
 */
#[Fillable(['titulo', 'cor'])]
class Triagem extends Model
{
    use ExclusaoLogica;

    protected $table = 'triagens';

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class);
    }

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->withCount('tarefas')->get()
            ->sortBy(fn (self $triagem) => Str::lower(Str::ascii($triagem->titulo)), SORT_NATURAL)
            ->values();
    }
}
