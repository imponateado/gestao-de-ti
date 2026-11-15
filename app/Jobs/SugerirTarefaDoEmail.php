<?php

namespace App\Jobs;

use App\Models\EmailRecebido;
use App\Models\Pessoa;
use App\Services\SugestorDeTarefa;
use Illuminate\Contracts\Queue\ShouldQueue;
use Illuminate\Foundation\Queue\Queueable;
use Illuminate\Support\Str;
use Throwable;

/**
 * Pede à IA como preencher a tarefa de um e-mail pendente. Roda na fila porque a resposta
 * pode levar alguns segundos; a sugestão fica guardada no e-mail até alguém revisar.
 */
class SugerirTarefaDoEmail implements ShouldQueue
{
    use Queueable;

    /** Acima disso o e-mail não é enviado à IA (nada é cortado em silêncio). */
    public const LIMITE_DO_CORPO = 150_000;

    public int $tries = 1;

    public int $timeout = 120;

    public bool $deleteWhenMissingModels = true;

    public function __construct(public EmailRecebido $email) {}

    public function handle(SugestorDeTarefa $sugestor): void
    {
        $email = $this->email->fresh();
        if (! $email || $email->situacao !== EmailRecebido::PENDENTE || $email->sugestao !== null
            || blank(config('services.anthropic.key'))) {
            return;
        }

        if (mb_strlen($email->corpo) > self::LIMITE_DO_CORPO) {
            $email->update(['sugestao_erro' => 'Esse e-mail é longo demais para a IA.']);

            return;
        }

        $pessoas = Pessoa::emOrdemAlfabetica();

        try {
            $bruta = $sugestor->sugerir($email->paraOSugestor(), $pessoas);
        } catch (Throwable $erro) {
            report($erro);
            $email->update(['sugestao_erro' => Str::limit('A IA não conseguiu processar o e-mail: '.$erro->getMessage(), 250, '...')]);

            return;
        }

        $email->update(['sugestao' => EmailRecebido::conferirSugestao($bruta, $pessoas), 'sugestao_erro' => null]);
    }
}
