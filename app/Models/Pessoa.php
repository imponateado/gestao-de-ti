<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\HasMany;

#[Fillable(['nome', 'email', 'time', 'papel'])]
class Pessoa extends Model
{
    public const PAPEIS = ['Analista', 'Gestor'];

    protected $table = 'pessoas';

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class, 'responsavel_id');
    }
}
