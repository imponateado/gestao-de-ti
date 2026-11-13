<?php

namespace App\Http\Controllers;

use App\Models\Mensagem;
use App\Models\Anexo;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Sprint;
use App\Models\Tarefa;
use App\Models\Triagem;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Storage;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Validator;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

class TarefaController extends Controller
{
    public const MAXIMO_DE_IMPORTADAS = 100;

    public const MAXIMO_DE_TEXTO_IMPORTADO = 5000;

    public function index(): View
    {
        return view('tarefas.index', [
            // Agrupa por status na ordem de Tarefa::ORDEM_NA_LISTA; dentro do grupo, a mais antiga primeiro.
            'tarefas' => Tarefa::with(['responsavel', 'projeto', 'triagem', 'sprint'])->orderBy('id')->get()
                ->sortBy(fn (Tarefa $tarefa) => array_search($tarefa->status, Tarefa::ORDEM_NA_LISTA, true))
                ->values(),
            'pessoas' => Pessoa::emOrdemAlfabetica(),
            'projetos' => Projeto::emOrdemAlfabetica(),
            'triagens' => Triagem::emOrdemAlfabetica(),
            'sprints' => Sprint::daMaisRecente(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        $dados = $this->validar($request);
        $importadas = $this->mensagensImportadas($request);

        DB::transaction(function () use ($dados, $importadas) {
            // A abertura é sempre o dia da criação e nunca vem do formulário.
            $tarefa = Tarefa::create($dados + ['abertura' => today()]);

            foreach ($importadas as $importada) {
                $mensagem = $tarefa->mensagens()->make([
                    'tipo' => Mensagem::MENSAGEM,
                    'autor_id' => $importada['autor_id'] ?? null,
                    'autor_nome' => $importada['autor_nome'] ?? null,
                    'texto' => $importada['texto'],
                ]);
                // Mantém a data original do e-mail, quando se sabe qual é.
                if (! empty($importada['quando'])) {
                    $mensagem->created_at = $importada['quando'];
                }
                $mensagem->save();
            }

            $tarefa->registrarEvento($importadas === [] ? 'Tarefa aberta.' : 'Tarefa aberta a partir de um e-mail importado.');
        });

        return redirect()->route('tarefas.index')->with('aviso', 'Tarefa criada.');
    }

    /**
     * Conversa vinda da importação de e-mail: chega como JSON num campo oculto do formulário.
     *
     * @return list<array{autor_id?: ?int, autor_nome?: ?string, quando?: ?string, texto: string}>
     */
    private function mensagensImportadas(Request $request): array
    {
        $bruto = $request->input('mensagens_importadas');
        if (blank($bruto)) {
            return [];
        }

        $validador = Validator::make(
            ['mensagens_importadas' => is_string($bruto) ? json_decode($bruto, true) : null],
            [
                'mensagens_importadas' => ['required', 'array', 'list', 'max:'.self::MAXIMO_DE_IMPORTADAS],
                'mensagens_importadas.*.autor_id' => ['nullable', 'integer', Rule::exists('pessoas', 'id')->where('situacao', Pessoa::ATIVA)],
                'mensagens_importadas.*.autor_nome' => ['nullable', 'string', 'max:120'],
                'mensagens_importadas.*.quando' => ['nullable', 'date'],
                'mensagens_importadas.*.texto' => ['required', 'string', 'max:'.self::MAXIMO_DE_TEXTO_IMPORTADO],
            ],
            attributes: [
                'mensagens_importadas' => 'conversa importada',
                'mensagens_importadas.*.autor_id' => 'autor da mensagem importada',
                'mensagens_importadas.*.autor_nome' => 'nome do autor da mensagem importada',
                'mensagens_importadas.*.quando' => 'data da mensagem importada',
                'mensagens_importadas.*.texto' => 'texto da mensagem importada',
            ],
        );

        return $validador->validate()['mensagens_importadas'];
    }

    public function update(Request $request, Tarefa $tarefa): RedirectResponse
    {
        $antes = $tarefa->only(['titulo', 'status']);
        $prazoAntes = $tarefa->prazo?->format('d/m/Y');
        $responsavelAntes = $tarefa->responsavel?->nome;
        $projetoAntes = $tarefa->projeto?->nome;
        $triagemAntes = $tarefa->triagem?->titulo;
        $sprintAntes = $tarefa->sprint?->nome;

        $tarefa->update($this->validar($request));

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
        $tarefa->delete();
        // As mensagens e os registros dos anexos somem junto no banco; os arquivos, aqui.
        Storage::disk(Anexo::DISCO)->deleteDirectory(Anexo::pastaDaTarefa($tarefa->id));

        return redirect()->route('tarefas.index')->with('aviso', 'Tarefa excluída.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request): array
    {
        $this->datasParaOBanco($request, 'prazo');

        return $request->validate([
            'titulo' => ['required', 'string', 'max:200'],
            'status' => ['required', Rule::in(Tarefa::STATUS)],
            'responsavel_id' => ['nullable', 'integer', Rule::exists('pessoas', 'id')->where('situacao', Pessoa::ATIVA)],
            'projeto_id' => ['nullable', 'integer', Rule::exists('projetos', 'id')],
            'triagem_id' => ['nullable', 'integer', Rule::exists('triagens', 'id')],
            'sprint_id' => ['nullable', 'integer', Rule::exists('sprints', 'id')],
            'prazo' => ['nullable', 'date_format:Y-m-d'],
        ]);
    }
}
