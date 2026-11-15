<?php

namespace App\Models\Concerns;

use App\Models\Pessoa;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\SoftDeletes;

/**
 * Exclusão lógica: delete() não apaga, só preenche deleted_at (quando) e excluido_por_id (quem).
 * O registro some de todas as consultas pelo model, mas continua no banco e pode ser restaurado
 * com restore(). Para apagar de verdade, forceDelete().
 *
 * Consultas que não passam pelo model (DB::table, regras exists/unique da validação) não sabem
 * disso sozinhas: use ->withoutTrashed() nas regras e filtre deleted_at nas consultas diretas.
 */
trait ExclusaoLogica
{
    use SoftDeletes;

    public static function bootExclusaoLogica(): void
    {
        static::softDeleted(function (Model $modelo) {
            if (auth()->id()) {
                $modelo->forceFill(['excluido_por_id' => auth()->id()])->saveQuietly();
            }
        });

        static::restoring(function (Model $modelo) {
            $modelo->excluido_por_id = null;
        });
    }

    /** @return BelongsTo<Pessoa, $this> quem excluiu (mesmo que essa pessoa também tenha sido excluída) */
    public function excluidoPor(): BelongsTo
    {
        return $this->belongsTo(Pessoa::class, 'excluido_por_id')->withTrashed();
    }
}
