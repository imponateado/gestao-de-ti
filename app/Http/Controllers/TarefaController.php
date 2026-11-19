<?php

namespace App\Http\Controllers;

use App\Models\Diretriz;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Sprint;
use App\Models\Tarefa;
use App\Models\Triagem;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

class TarefaController extends Controller
{
    public function index(): View
    {
        return view('tarefas.index', [
            // Agrupa por status na ordem de Tarefa::ORDEM_NA_LISTA; dentro do grupo, a mais antiga primeiro.
            // Sem tarefas.ver_todas, só as da pessoa (Tarefa::visiveisPara).
            'tarefas' => Tarefa::visiveisPara(auth()->user())->with(['responsavel', 'projeto', 'triagem', 'sprint', 'relacionadasComoA', 'relacionadasComoB'])->orderBy('id')->get()
                ->sortBy(fn (Tarefa $tarefa) => array_search($tarefa->status, Tarefa::ORDEM_NA_LISTA, true))
                ->values(),
            'pessoas' => Pessoa::emOrdemAlfabetica(),
            'projetos' => Projeto::emOrdemAlfabetica(),
            'triagens' => Triagem::emOrdemAlfabetica(),
            'sprints' => Sprint::daMaisRecente(),
            // Todas: o chat.js mostra as da tarefa aberta.
            'diretrizes' => Diretriz::with('projetos')->latest('id')->get(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        $dados = $this->validar($request);
        $relacionadas = $this->relacionadasDoFormulario($request);

        DB::transaction(function () use ($dados, $relacionadas) {
            // A abertura é sempre o dia da criação e nunca vem do formulário.
            $tarefa = Tarefa::create($dados + ['abertura' => today()]);
            $tarefa->registrarEvento('Tarefa aberta.');
            $this->sincronizarRelacionadas($tarefa, $relacionadas ?? []);
        });

        return redirect()->route('tarefas.index')->with('aviso', 'Tarefa criada.');
    }

    public function update(Request $request, Tarefa $tarefa): RedirectResponse
    {
        $antes = $tarefa->only(['titulo', 'status']);
        $prazoAntes = $tarefa->prazo?->format('d/m/Y');
        // Com withTrashed: se o responsável, o projeto, a triagem ou a sprint foram excluídos, o
        // registro de alteração ainda mostra de onde a tarefa saiu.
        $responsavelAntes = $tarefa->responsavel()->withTrashed()->first()?->nome;
        $projetoAntes = $tarefa->projeto()->withTrashed()->first()?->nome;
        $triagemAntes = $tarefa->triagem()->withTrashed()->first()?->titulo;
        $sprintAntes = $tarefa->sprint()->withTrashed()->first()?->nome;

        $dados = $this->validar($request);
        $relacionadas = $this->relacionadasDoFormulario($request);
        $tarefa->update($dados);
        if ($relacionadas !== null) {
            $this->sincronizarRelacionadas($tarefa, $relacionadas);
        }

        if ($tarefa->wasChanged('titulo')) {
            $tarefa->registrarEvento("Título: «{$antes['titulo']}» → «{$tarefa->titulo}»");
        }
        if ($tarefa->wasChanged('status')) {
            $tarefa->registrarEvento("Status: {$antes['status']} → {$tarefa->status}");
        }
        if ($tarefa->wasChanged('responsavel_id')) {
            $depois = $tarefa->responsavel()->first()?->nome;
            $tarefa->registrarEvento('Responsável: '.($responsavelAntes ?? 'ninguém').' → '.($depois ?? 'ninguém'));
        }

        if ($tarefa->wasChanged('sprint_id')) {
            $depois = $tarefa->sprint()->first()?->nome;
            $tarefa->registrarEvento('Sprint: '.($sprintAntes ?? 'nenhuma').' → '.($depois ?? 'nenhuma'));
        }
        if ($tarefa->wasChanged('triagem_id')) {
            $depois = $tarefa->triagem()->first()?->titulo;
            $tarefa->registrarEvento('Triagem: '.($triagemAntes ?? 'nenhuma').' → '.($depois ?? 'nenhuma'));
        }
        if ($tarefa->wasChanged('projeto_id')) {
            $depois = $tarefa->projeto()->first()?->nome;
            $tarefa->registrarEvento('Projeto: '.($projetoAntes ?? 'nenhum').' → '.($depois ?? 'nenhum'));
        }

        if ($tarefa->wasChanged('prazo')) {
            $tarefa->registrarEvento('Prazo: '.($prazoAntes ?? 'sem prazo').' → '.($tarefa->prazo?->format('d/m/Y') ?? 'sem prazo'));
        }

        return redirect()->route('tarefas.index')->with('aviso', 'Tarefa atualizada.');
    }

    public function destroy(Tarefa $tarefa): RedirectResponse
    {
        // Exclusão lógica: a tarefa some da lista, mas a conversa, os anexos e as relações ficam
        // guardados (e voltam se ela for restaurada).
        $tarefa->registrarEvento('Tarefa excluída.');
        $tarefa->delete();

        return redirect()->route('tarefas.index')->with('aviso', 'Tarefa excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request): array
    {
        $this->datasParaOBanco($request, 'prazo');

        return $request->validate(self::regras());
    }

    /**
     * Tarefas relacionadas escolhidas no formulário (campo relacionadas[]). Null quando o
     * formulário não tem o campo: aí as relações ficam como estão.
     *
     * @return list<int>|null
     */
    private function relacionadasDoFormulario(Request $request): ?array
    {
        if (! $request->has('_relacionadas')) {
            return null;
        }

        $request->validate([
            'relacionadas' => ['nullable', 'array'],
            'relacionadas.*' => ['integer', Rule::exists('tarefas', 'id')->withoutTrashed()],
        ]);

        return array_values(array_unique(array_map('intval', $request->input('relacionadas', []))));
    }

    /**
     * Deixa a tarefa relacionada exatamente às tarefas da lista, registrando o que mudou nas duas pontas.
     * Só mexe nas relações com tarefas que a pessoa enxerga: as outras nem chegam ao formulário
     * e por isso ficam como estão.
     */
    private function sincronizarRelacionadas(Tarefa $tarefa, array $ids): void
    {
        $visiveis = fn (array $lista) => Tarefa::whereKey($lista)->visiveisPara(auth()->user())->pluck('id')->all();
        $atuais = $visiveis($tarefa->relacionadas()->pluck('id')->all());
        $ids = $visiveis(array_diff($ids, [$tarefa->id]));

        foreach (Tarefa::whereKey(array_diff($ids, $atuais))->orderBy('id')->get() as $outra) {
            $tarefa->relacionar($outra);
        }
        foreach (Tarefa::whereKey(array_diff($atuais, $ids))->orderBy('id')->get() as $outra) {
            $tarefa->desrelacionar($outra);
        }
    }

    /**
     * Regras dos campos da tarefa. Valem também ao aprovar um e-mail, que cria a tarefa por outra tela.
     * O prazo chega aqui já convertido por datasParaOBanco().
     *
     * @return array<string, mixed>
     */
    public static function regras(): array
    {
        return [
            'titulo' => ['required', 'string', 'max:200'],
            'status' => ['required', Rule::in(Tarefa::STATUS)],
            'responsavel_id' => ['nullable', 'integer', Rule::exists('pessoas', 'id')->withoutTrashed()->where('situacao', Pessoa::ATIVA)],
            'projeto_id' => ['nullable', 'integer', Rule::exists('projetos', 'id')->withoutTrashed()],
            'triagem_id' => ['nullable', 'integer', Rule::exists('triagens', 'id')->withoutTrashed()],
            'sprint_id' => ['nullable', 'integer', Rule::exists('sprints', 'id')->withoutTrashed()],
            'prazo' => ['nullable', 'date_format:Y-m-d'],
        ];
    }
}
