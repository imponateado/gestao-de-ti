<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\Relations\HasMany;

#[Fillable(['titulo', 'status', 'responsavel_id', 'abertura', 'prazo', 'projeto_id', 'triagem_id', 'sprint_id'])]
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
            'prazo' => 'date',
        ];
    }

    /**
     * Atrasada: o prazo já passou e a tarefa não foi concluída. O dia do prazo ainda conta como em dia.
     * É calculado na hora, não guardado: a tarefa vira atrasada sozinha quando a data passa.
     */
    public function atrasada(): bool
    {
        return $this->prazo !== null
            && $this->status !== 'Concluída'
            && $this->prazo->lt(today());
    }

    /** @return BelongsTo<Pessoa, $this> */
    public function responsavel(): BelongsTo
    {
        return $this->belongsTo(Pessoa::class, 'responsavel_id');
    }

    /** @return BelongsTo<Projeto, $this> */
    public function projeto(): BelongsTo
    {
        return $this->belongsTo(Projeto::class);
    }

    /** @return BelongsTo<Triagem, $this> */
    public function triagem(): BelongsTo
    {
        return $this->belongsTo(Triagem::class);
    }

    /** @return BelongsTo<Sprint, $this> */
    public function sprint(): BelongsTo
    {
        return $this->belongsTo(Sprint::class);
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
