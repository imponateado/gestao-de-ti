<?php

namespace App\Services\Email;

use Illuminate\Http\Client\PendingRequest;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Str;

/**
 * Caixa do Gmail pela API REST. As novidades vêm do histórico da caixa (users.history), que
 * cobre a caixa inteira de uma vez: e-mails que chegaram, que a pessoa enviou e que ganharam
 * o marcador escolhido depois de chegar.
 */
class Gmail implements CaixaDeEmail
{
    private const API = 'https://gmail.googleapis.com/gmail/v1/users/me';

    /** Mensagens com estes marcadores nunca viram tarefa. */
    private const IGNORADOS = ['DRAFT', 'SPAM', 'TRASH'];

    public function pastas(string $token): array
    {
        return collect($this->api($token)->get(self::API.'/labels')->throw()->json('labels') ?? [])
            ->filter(fn (array $marcador) => ($marcador['type'] ?? null) === 'user')
            ->sortBy(fn (array $marcador) => Str::lower(Str::ascii($marcador['name'])))
            ->mapWithKeys(fn (array $marcador) => [$marcador['id'] => $marcador['name']])
            ->all();
    }

    public function novidades(string $token, string $pasta, ?string $cursor): array
    {
        if ($cursor !== null) {
            $resultado = $this->historico($token, $pasta, $cursor);
            if ($resultado !== null) {
                return $resultado;
            }
        }

        return $this->primeiraBusca($token, $pasta);
    }

    public function conversa(string $token, string $threadId): array
    {
        $resposta = $this->api($token)->get(self::API.'/threads/'.rawurlencode($threadId), ['format' => 'minimal']);
        if ($resposta->notFound()) {
            return [];
        }

        return collect($resposta->throw()->json('messages') ?? [])
            ->reject(fn (array $mensagem) => array_intersect($mensagem['labelIds'] ?? [], self::IGNORADOS) !== [])
            ->map(fn (array $mensagem) => ['id' => $mensagem['id'], 'thread_id' => $mensagem['threadId'] ?? $threadId, 'na_pasta' => false])
            ->values()
            ->all();
    }

    public function bruto(string $token, string $id): ?string
    {
        $resposta = $this->api($token)->get(self::API.'/messages/'.rawurlencode($id), ['format' => 'raw']);
        if ($resposta->notFound()) {
            return null;
        }

        return base64_decode(strtr((string) $resposta->throw()->json('raw'), '-_', '+/'));
    }

    public function enviar(string $token, string $mime, ?string $threadId): ?string
    {
        $id = $this->api($token)->post(self::API.'/messages/send', array_filter([
            'raw' => rtrim(strtr(base64_encode($mime), '+/', '-_'), '='),
            'threadId' => $threadId,
        ]))->throw()->json('id');

        // O Gmail pode trocar o Message-ID. Sem throw: a mensagem já saiu, uma falha aqui não é falha de envio.
        $cabecalhos = $this->api($token)->get(self::API.'/messages/'.rawurlencode((string) $id), [
            'format' => 'metadata', 'metadataHeaders' => 'Message-ID',
        ])->json('payload.headers') ?? [];

        return collect($cabecalhos)->first(fn (array $cabecalho) => strcasecmp($cabecalho['name'] ?? '', 'Message-ID') === 0)['value'] ?? null;
    }

    /**
     * Tudo o que tem o marcador, de qualquer data (a listagem do Gmail já deixa de fora spam e lixeira).
     *
     * @return array{cursor: string, mensagens: list<array{id: string, thread_id: ?string, na_pasta: bool}>}
     */
    private function primeiraBusca(string $token, string $pasta): array
    {
        // O ponto de partida é pego antes de listar, para não perder o que chegar no meio.
        $cursor = (string) $this->api($token)->get(self::API.'/profile')->throw()->json('historyId');

        $mensagens = [];
        $pagina = null;
        do {
            $resposta = $this->api($token)->get(self::API.'/messages', array_filter([
                'labelIds' => $pasta,
                'maxResults' => 500,
                'pageToken' => $pagina,
            ]))->throw();

            foreach ($resposta->json('messages') ?? [] as $mensagem) {
                $mensagens[] = ['id' => $mensagem['id'], 'thread_id' => $mensagem['threadId'] ?? null, 'na_pasta' => true];
            }
            $pagina = $resposta->json('nextPageToken');
        } while ($pagina);

        return ['cursor' => $cursor, 'mensagens' => $mensagens];
    }

    /**
     * Devolve null quando o Gmail não tem mais o histórico desde o cursor (ele guarda cerca de
     * uma semana): aí a busca recomeça como se fosse a primeira.
     *
     * @return array{cursor: string, mensagens: list<array{id: string, thread_id: ?string, na_pasta: bool}>}|null
     */
    private function historico(string $token, string $pasta, string $cursor): ?array
    {
        $mensagens = [];
        $pagina = null;
        $novoCursor = $cursor;

        $anotar = function (array $mensagem) use (&$mensagens, $pasta) {
            $marcadores = $mensagem['labelIds'] ?? [];
            if (array_intersect($marcadores, self::IGNORADOS) !== []) {
                return;
            }
            $id = $mensagem['id'];
            $mensagens[$id] = [
                'id' => $id,
                'thread_id' => $mensagem['threadId'] ?? null,
                'na_pasta' => ($mensagens[$id]['na_pasta'] ?? false) || in_array($pasta, $marcadores, true),
            ];
        };

        do {
            $resposta = $this->api($token)->get(self::API.'/history', array_filter([
                'startHistoryId' => $cursor,
                'maxResults' => 500,
                'pageToken' => $pagina,
            ]));
            if ($resposta->notFound()) {
                return null;
            }
            $resposta->throw();

            foreach ($resposta->json('history') ?? [] as $registro) {
                foreach ($registro['messagesAdded'] ?? [] as $item) {
                    $anotar($item['message']);
                }
                // Marcador posto depois: é o jeito mais comum de mandar um e-mail antigo para a pasta.
                foreach ($registro['labelsAdded'] ?? [] as $item) {
                    if (in_array($pasta, $item['labelIds'] ?? [], true)) {
                        $anotar($item['message']);
                    }
                }
            }

            $novoCursor = (string) ($resposta->json('historyId') ?? $novoCursor);
            $pagina = $resposta->json('nextPageToken');
        } while ($pagina);

        return ['cursor' => $novoCursor, 'mensagens' => array_values($mensagens)];
    }

    private function api(string $token): PendingRequest
    {
        return Http::withToken($token)->acceptJson()->timeout(30);
    }
}
