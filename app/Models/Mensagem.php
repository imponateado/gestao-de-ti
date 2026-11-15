<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\Relations\HasMany;

#[Fillable(['autor_id', 'autor_nome', 'tipo', 'texto', 'impressao'])]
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

    /** @return HasMany<Anexo, $this> */
    public function anexos(): HasMany
    {
        return $this->hasMany(Anexo::class)->orderBy('id');
    }

    /** @return BelongsTo<Pessoa, $this> */
    public function autor(): BelongsTo
    {
        // Pessoa excluída (exclusão lógica) continua assinando as mensagens que escreveu.
        return $this->belongsTo(Pessoa::class, 'autor_id')->withTrashed();
    }
}
