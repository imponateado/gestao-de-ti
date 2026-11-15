<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\HasMany;

/**
 * Sprint: um período de trabalho com data de início e de fim e, opcionalmente, um objetivo.
 * Cada tarefa pertence a no máximo uma sprint. Cadastrada na aba Sprints.
 */
#[Fillable(['nome', 'objetivo', 'inicio', 'fim'])]
class Sprint extends Model
{
    use ExclusaoLogica;

    protected $table = 'sprints';

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'inicio' => 'date',
            'fim' => 'date',
        ];
    }

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class);
    }

    /**
     * Planejada (ainda não começou), Em andamento ou Encerrada. Sai das datas e é calculada
     * na hora, como o "atrasada" das tarefas: a sprint muda de situação sozinha com o calendário.
     */
    public function situacao(): string
    {
        return match (true) {
            today()->lt($this->inicio) => 'Planejada',
            today()->gt($this->fim) => 'Encerrada',
            default => 'Em andamento',
        };
    }

    /** Período para mostrar em listas e seleções: "03/11 a 14/11/2026". */
    public function periodo(): string
    {
        return $this->inicio->format($this->inicio->year === $this->fim->year ? 'd/m' : 'd/m/Y').' a '.$this->fim->format('d/m/Y');
    }

    /**
     * As mais recentes primeiro, com a contagem de tarefas (total e concluídas).
     *
     * @return Collection<int, self>
     */
    public static function daMaisRecente(): Collection
    {
        return static::query()
            ->withCount(['tarefas', 'tarefas as concluidas_count' => fn ($consulta) => $consulta->where('status', 'Concluída')])
            ->orderByDesc('inicio')->orderByDesc('id')
            ->get();
    }
}
