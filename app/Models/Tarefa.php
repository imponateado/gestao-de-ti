<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Builder;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Database\Eloquent\Relations\BelongsToMany;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Support\Collection;
use Illuminate\Support\Facades\DB;

#[Fillable(['titulo', 'status', 'responsavel_id', 'abertura', 'prazo', 'projeto_id', 'triagem_id', 'sprint_id'])]
class Tarefa extends Model
{
    use ExclusaoLogica;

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

    /**
     * As duas metades da relação "relacionada" (cada par fica guardado uma vez só, com o número
     * menor em tarefa_a_id). Para ler, use relacionadas(), que junta as duas.
     *
     * @return BelongsToMany<Tarefa, $this>
     */
    public function relacionadasComoA(): BelongsToMany
    {
        return $this->belongsToMany(self::class, 'tarefas_relacionadas', 'tarefa_a_id', 'tarefa_b_id')->withTimestamps();
    }

    /** @return BelongsToMany<Tarefa, $this> */
    public function relacionadasComoB(): BelongsToMany
    {
        return $this->belongsToMany(self::class, 'tarefas_relacionadas', 'tarefa_b_id', 'tarefa_a_id')->withTimestamps();
    }

    /**
     * Tarefas relacionadas a esta, nos dois sentidos, em ordem de número.
     *
     * @return Collection<int, Tarefa>
     */
    public function relacionadas(): Collection
    {
        return $this->relacionadasComoA->merge($this->relacionadasComoB)->sortBy('id')->values();
    }

    /**
     * Relaciona esta tarefa a outra e registra o fato na conversa das duas.
     * Devolve false quando já estavam relacionadas (ou é a mesma tarefa).
     */
    public function relacionar(self $outra, string $complemento = ''): bool
    {
        if ($outra->is($this)) {
            return false;
        }

        [$a, $b] = $this->id < $outra->id ? [$this->id, $outra->id] : [$outra->id, $this->id];
        $criada = DB::table('tarefas_relacionadas')->insertOrIgnore([
            'tarefa_a_id' => $a, 'tarefa_b_id' => $b, 'created_at' => now(), 'updated_at' => now(),
        ]) > 0;

        if ($criada) {
            $this->registrarEvento('Relacionada à tarefa '.$outra->numero().$complemento);
            $outra->registrarEvento('Relacionada à tarefa '.$this->numero().$complemento);
        }

        return $criada;
    }

    /** Desfaz a relação com outra tarefa e registra o fato na conversa das duas. */
    public function desrelacionar(self $outra): bool
    {
        [$a, $b] = $this->id < $outra->id ? [$this->id, $outra->id] : [$outra->id, $this->id];
        $desfeita = DB::table('tarefas_relacionadas')->where('tarefa_a_id', $a)->where('tarefa_b_id', $b)->delete() > 0;

        if ($desfeita) {
            $this->registrarEvento('Relação com a tarefa '.$outra->numero().' desfeita');
            $outra->registrarEvento('Relação com a tarefa '.$this->numero().' desfeita');
        }

        return $desfeita;
    }

    /** O número como aparece na tela: 0012. */
    public function numero(): string
    {
        return str_pad((string) $this->id, 4, '0', STR_PAD_LEFT);
    }

    /**
     * Só as tarefas que a pessoa enxerga. Quem tem tarefas.ver_todas (e administrador) vê todas;
     * os demais, as suas: aquelas de que são responsáveis ou em cuja conversa já aparecem, o que
     * inclui as que abriram ou editaram (as linhas automáticas levam o nome de quem fez).
     */
    public function scopeVisiveisPara(Builder $query, Pessoa $pessoa): void
    {
        if ($pessoa->can('tarefas.ver_todas')) {
            return;
        }

        $query->where(fn (Builder $minhas) => $minhas
            ->where('responsavel_id', $pessoa->id)
            ->orWhereHas('mensagens', fn (Builder $mensagem) => $mensagem->where('autor_id', $pessoa->id)));
    }

    /** A mesma regra de visiveisPara(), para uma tarefa só. */
    public function visivelPara(Pessoa $pessoa): bool
    {
        return $pessoa->can('tarefas.ver_todas')
            || $this->responsavel_id === $pessoa->id
            || $this->mensagens()->where('autor_id', $pessoa->id)->exists();
    }

    /** Grava no chat da tarefa uma linha automática, atribuída a quem está logado (se houver). */
    public function registrarEvento(string $texto): void
    {
        $this->mensagens()->create(['tipo' => Mensagem::EVENTO, 'texto' => $texto, 'autor_id' => auth()->id()]);
    }
}
