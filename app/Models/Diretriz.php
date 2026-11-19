<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsToMany;

/**
 * Regra de trabalho cadastrada na aba Diretrizes ("todos os projetos usam skeleton loading").
 * Sem projeto vale para todas as tarefas; com projetos, só para as tarefas deles. Aparece no
 * topo da conversa da tarefa, marcada como nova onde foi criada depois da abertura.
 */
#[Fillable(['titulo', 'descricao'])]
class Diretriz extends Model
{
    use ExclusaoLogica;

    protected $table = 'diretrizes';

    /** @return BelongsToMany<Projeto, $this> */
    public function projetos(): BelongsToMany
    {
        // Com os excluídos: a diretriz de um projeto excluído não pode virar "para todos".
        return $this->belongsToMany(Projeto::class, 'diretriz_projeto')->withTrashed();
    }

    public function html(): ?string
    {
        return Mensagem::paraHtml((string) $this->descricao, 'markdown');
    }
}
