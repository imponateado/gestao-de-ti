<?php

namespace App\Http\Controllers;

use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Services\LeitorDeEml;
use App\Services\SugestorDeTarefa;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Carbon;
use Illuminate\Support\Collection;
use Illuminate\Support\Str;
use Throwable;

/**
 * Recebe um .eml e devolve, em JSON, como preencher o modal "Nova tarefa".
 * Não grava nada: quem salva é o formulário, depois de a pessoa revisar.
 */
class ImportacaoController extends Controller
{
    /** Acima disso o e-mail não é enviado à LLM (nada é cortado em silêncio). */
    private const LIMITE_DO_CORPO = 150_000;

    public function store(Request $request, LeitorDeEml $leitor, SugestorDeTarefa $sugestor): JsonResponse
    {
        $request->validate([
            'arquivo' => ['required', 'file', 'extensions:eml', 'max:2048'],
        ]);

        if (blank(config('services.anthropic.key'))) {
            return response()->json(['message' => 'A importação por IA não está configurada: defina ANTHROPIC_API_KEY no arquivo .env.'], 503);
        }

        set_time_limit(120); // a resposta da LLM pode demorar mais que o limite padrão

        try {
            $email = $leitor->ler($request->file('arquivo')->getRealPath());
        } catch (Throwable $erro) {
            report($erro);

            return response()->json(['message' => 'Não consegui ler esse arquivo como e-mail (.eml).'], 422);
        }

        if (mb_strlen($email['corpo']) > self::LIMITE_DO_CORPO) {
            return response()->json(['message' => 'Esse e-mail é longo demais para importar automaticamente.'], 422);
        }

        $pessoas = Pessoa::orderBy('nome')->get();

        try {
            $sugestao = $sugestor->sugerir($email, $pessoas);
        } catch (Throwable $erro) {
            report($erro);

            return response()->json(['message' => 'A IA não conseguiu processar o e-mail: '.$erro->getMessage()], 502);
        }

        return response()->json($this->conferir($sugestao, $pessoas));
    }

    /**
     * A resposta da LLM é tratada como dado não confiável: só passa o que o formulário aceita.
     *
     * @param  array<string, mixed>  $sugestao
     * @param  Collection<int, Pessoa>  $pessoas
     * @return array<string, mixed>
     */
    private function conferir(array $sugestao, Collection $pessoas): array
    {
        $ids = $pessoas->pluck('id')->all();
        $idValido = fn ($id) => is_int($id) && in_array($id, $ids, true) ? $id : null;

        $mensagens = collect($sugestao['mensagens'] ?? [])
            ->filter(fn ($mensagem) => is_array($mensagem) && trim((string) ($mensagem['texto'] ?? '')) !== '')
            ->take(TarefaController::MAXIMO_DE_IMPORTADAS)
            ->map(fn (array $mensagem) => [
                'autor_id' => $idValido($mensagem['autor_id'] ?? null),
                'autor_nome' => Str::limit(trim((string) ($mensagem['autor_nome'] ?? '')), 117, '...') ?: null,
                'quando' => $this->dataValida($mensagem['quando'] ?? null),
                'texto' => Str::limit(trim((string) $mensagem['texto']), TarefaController::MAXIMO_DE_TEXTO_IMPORTADO - 3, '...'),
            ])
            ->values();

        return [
            'titulo' => Str::limit(trim((string) ($sugestao['titulo'] ?? '')), 197, '...'),
            'status' => in_array($sugestao['status'] ?? null, Tarefa::STATUS, true) ? $sugestao['status'] : 'Aberta',
            'responsavel_id' => $idValido($sugestao['responsavel_id'] ?? null),
            'mensagens' => $mensagens,
        ];
    }

    private function dataValida(mixed $valor): ?string
    {
        if (! is_string($valor) || $valor === '') {
            return null;
        }

        try {
            return Carbon::parse($valor)->format('Y-m-d\TH:i');
        } catch (Throwable) {
            return null;
        }
    }
}
