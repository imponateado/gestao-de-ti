<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Support\Str;

/**
 * Papel que uma pessoa pode ter (Analista, Gestor...). Cadastrado na aba Papéis.
 * A pessoa guarda o nome do papel em `pessoas.papel`; renomear um papel atualiza quem o usa.
 */
#[Fillable(['nome'])]
class Papel extends Model
{
    use ExclusaoLogica;

    protected $table = 'papeis';

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->get()
            ->sortBy(fn (self $papel) => Str::lower(Str::ascii($papel->nome)), SORT_NATURAL)
            ->values();
    }
}
