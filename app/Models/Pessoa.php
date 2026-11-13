<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Builder;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Support\Str;

#[Fillable(['nome', 'email', 'time', 'papel', 'situacao'])]
class Pessoa extends Model
{
    /** Pessoa do sistema: pode ser responsável por tarefas e escrever nas conversas. */
    public const ATIVA = 'ativa';

    /** Solicitação de adição: ainda não é pessoa do sistema, aguarda aprovação. */
    public const PENDENTE = 'pendente';

    protected $table = 'pessoas';

    /** @var array<string, string> */
    protected $attributes = ['situacao' => self::ATIVA];

    /**
     * Ordem alfabética por nome, sem diferenciar maiúsculas nem acentos ("Álvaro" antes de "Bruno").
     * A ordenação é feita aqui e não no banco porque o SQLite compara texto byte a byte.
     * Sem consulta própria, traz só as pessoas ativas (solicitações pendentes ficam de fora).
     *
     * @param  Builder<self>|null  $consulta
     * @return Collection<int, self>
     */
    public static function emOrdemAlfabetica(?Builder $consulta = null): Collection
    {
        return ($consulta ?? static::query()->where('situacao', self::ATIVA))->get()
            ->sortBy(fn (self $pessoa) => Str::lower(Str::ascii($pessoa->nome)).' '.$pessoa->id, SORT_NATURAL)
            ->values();
    }

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class, 'responsavel_id');
    }
}
