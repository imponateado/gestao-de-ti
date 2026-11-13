<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;

#[Fillable(['autor_id', 'autor_nome', 'tipo', 'texto'])]
class Mensagem extends Model
{
    public const MENSAGEM = 'mensagem';

    public const EVENTO = 'evento';

    protected $table = 'mensagens';

    /** @return BelongsTo<Tarefa, $this> */
    public function tarefa(): BelongsTo
    {
        return $this->belongsTo(Tarefa::class);
    }

    /** @return BelongsTo<Pessoa, $this> */
    public function autor(): BelongsTo
    {
        return $this->belongsTo(Pessoa::class, 'autor_id');
    }
}
