<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\Relations\HasMany;

#[Fillable(['titulo', 'status', 'responsavel_id', 'abertura'])]
class Tarefa extends Model
{
    public const STATUS = ['Aberta', 'Em andamento', 'Pausada', 'Concluída'];

    /** Ordem em que os status aparecem na lista: o que está sendo feito primeiro, o que acabou por último. */
    public const ORDEM_NA_LISTA = ['Em andamento', 'Aberta', 'Pausada', 'Concluída'];

    protected $table = 'tarefas';

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'abertura' => 'date',
        ];
    }

    /** @return BelongsTo<Pessoa, $this> */
    public function responsavel(): BelongsTo
    {
        return $this->belongsTo(Pessoa::class, 'responsavel_id');
    }

    /** @return HasMany<Mensagem, $this> */
    public function mensagens(): HasMany
    {
        return $this->hasMany(Mensagem::class);
    }

    /** Grava no chat da tarefa uma linha automática, atribuída a quem está logado (se houver). */
    public function registrarEvento(string $texto): void
    {
        $this->mensagens()->create(['tipo' => Mensagem::EVENTO, 'texto' => $texto, 'autor_id' => auth()->id()]);
    }
}
