<?php

namespace App\Services\Email;

use Illuminate\Http\Client\PendingRequest;
use Illuminate\Support\Carbon;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Str;

/**
 * Caixa da Microsoft (Outlook, Hotmail, Microsoft 365) pelo Microsoft Graph. As novidades vêm
 * de consultas delta, que são por pasta: além da escolhida, acompanha a Caixa de Entrada e os
 * Itens Enviados, por onde passam as respostas das conversas que já são tarefa.
 */
class Outlook implements CaixaDeEmail
{
    private const API = 'https://graph.microsoft.com/v1.0/me';

    public function pastas(string $token): array
    {
        $pastas = [];
        foreach ($this->listar($token, self::API.'/mailFolders?$top=100') as $pasta) {
            $pastas[$pasta['id']] = $pasta['displayName'];
            // Um nível abaixo: pastas criadas dentro da Caixa de Entrada são o caso comum.
            if (($pasta['childFolderCount'] ?? 0) > 0) {
                foreach ($this->listar($token, self::API.'/mailFolders/'.rawurlencode($pasta['id']).'/childFolders?$top=100') as $filha) {
                    $pastas[$filha['id']] = $pasta['displayName'].' / '.$filha['displayName'];
                }
            }
        }

        return collect($pastas)->sortBy(fn (string $nome) => Str::lower(Str::ascii($nome)))->all();
    }

    public function novidades(string $token, string $pasta, ?string $cursor): array
    {
        $links = json_decode((string) $cursor, true)['links'] ?? [];
        $acompanhadas = ['pasta' => $pasta, 'inbox' => 'inbox', 'sentitems' => 'sentitems'];

        $mensagens = [];
        $novosLinks = [];
        foreach ($acompanhadas as $chave => $idDaPasta) {
            // Na pasta escolhida, a primeira leitura traz tudo, de qualquer data. Na Caixa de Entrada
            // e nos Enviados só interessa o que chegar daqui para frente (as respostas novas).
            $desde = $chave === 'pasta' ? null : now();
            [$itens, $novosLinks[$chave]] = $this->delta($token, $idDaPasta, $links[$chave] ?? null, $desde);

            foreach ($itens as $item) {
                if (isset($item['@removed']) || ($item['isDraft'] ?? false) || empty($item['id'])) {
                    continue;
                }
                $id = $item['id'];
                $mensagens[$id] = [
                    'id' => $id,
                    'thread_id' => $item['conversationId'] ?? null,
                    'na_pasta' => ($mensagens[$id]['na_pasta'] ?? false) || $chave === 'pasta',
                ];
            }
        }

        return ['cursor' => json_encode(['links' => $novosLinks]), 'mensagens' => array_values($mensagens)];
    }

    public function conversa(string $token, string $threadId): array
    {
        $url = self::API.'/messages?'.http_build_query([
            '$filter' => "conversationId eq '".str_replace("'", "''", $threadId)."'",
            '$select' => 'id,conversationId,isDraft',
            '$top' => 50,
        ]);

        return collect($this->listar($token, $url))
            ->reject(fn (array $item) => ($item['isDraft'] ?? false) || empty($item['id']))
            ->map(fn (array $item) => ['id' => $item['id'], 'thread_id' => $item['conversationId'] ?? $threadId, 'na_pasta' => false])
            ->values()
            ->all();
    }

    public function bruto(string $token, string $id): ?string
    {
        $resposta = Http::withToken($token)->timeout(30)->get(self::API.'/messages/'.rawurlencode($id).'/$value');
        if ($resposta->notFound()) {
            return null;
        }

        return $resposta->throw()->body();
    }

    public function enviar(string $token, string $mime, ?string $threadId): ?string
    {
        // O Graph aceita MIME (em base64, como text/plain) ao criar um rascunho; depois é só enviá-lo.
        $rascunho = Http::withToken($token)->timeout(30)->withBody(base64_encode($mime), 'text/plain')
            ->post(self::API.'/messages')->throw();
        $this->api($token)->post(self::API.'/messages/'.rawurlencode((string) $rascunho->json('id')).'/send')->throw();

        return $rascunho->json('internetMessageId');
    }

    /**
     * Segue as páginas de uma consulta delta até o deltaLink, que é o ponto de partida da próxima.
     * Um deltaLink vencido (410) recomeça a pasta do zero.
     *
     * @return array{0: list<array<string, mixed>>, 1: string}
     */
    private function delta(string $token, string $pasta, ?string $link, ?Carbon $desde): array
    {
        $link = $link ?: null;
        $url = $link ?? self::API.'/mailFolders/'.rawurlencode($pasta).'/messages/delta?'.http_build_query(array_filter([
            '$select' => 'id,conversationId,isDraft',
            '$filter' => $desde ? 'receivedDateTime ge '.$desde->copy()->utc()->format('Y-m-d\TH:i:s\Z') : null,
        ]));

        $itens = [];
        while (true) {
            $resposta = $this->api($token)->withHeaders(['Prefer' => 'odata.maxpagesize=50'])->get($url);
            if ($resposta->status() === 410 && $link !== null) {
                return $this->delta($token, $pasta, null, $desde);
            }
            $resposta->throw();

            array_push($itens, ...($resposta->json('value') ?? []));

            if ($proxima = ($resposta->json()['@odata.nextLink'] ?? null)) {
                $url = $proxima;

                continue;
            }

            return [$itens, (string) ($resposta->json()['@odata.deltaLink'] ?? '')];
        }
    }

    /** @return list<array<string, mixed>> */
    private function listar(string $token, string $url): array
    {
        $itens = [];
        while ($url) {
            $resposta = $this->api($token)->get($url)->throw();
            array_push($itens, ...($resposta->json('value') ?? []));
            $url = ($resposta->json()['@odata.nextLink'] ?? null);
        }

        return $itens;
    }

    private function api(string $token): PendingRequest
    {
        return Http::withToken($token)->acceptJson()->timeout(30);
    }
}
