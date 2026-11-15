<?php

namespace App\Services;

use DateTimeZone;
use Illuminate\Support\Str;
use ZBateson\MailMimeParser\Header\AddressHeader;
use ZBateson\MailMimeParser\Header\DateHeader;
use ZBateson\MailMimeParser\Message;

/**
 * Lê um e-mail no formato bruto (MIME, o mesmo de um arquivo .eml, que é o que o Gmail e a
 * Microsoft entregam) e extrai só o que interessa para virar tarefa: cabeçalhos principais,
 * os identificadores da conversa, o corpo em texto e o nome dos anexos (sem o conteúdo deles).
 */
class LeitorDeEml
{
    /**
     * @return array{assunto: string, de: string, de_email: ?string, para: string, cc: string, data: ?string,
     *               message_id: ?string, referencias: list<string>, corpo: string, anexos: list<string>}
     */
    public function ler(string $conteudo): array
    {
        $email = Message::from($conteudo, false);

        $corpo = trim((string) $email->getTextContent());
        if ($corpo === '') {
            $corpo = $this->htmlParaTexto((string) $email->getHtmlContent());
        }

        $data = $email->getHeader('Date');
        $de = $email->getHeader('From');

        return [
            'assunto' => trim((string) $email->getHeaderValue('Subject')),
            'de' => $this->enderecos($de),
            'de_email' => $de instanceof AddressHeader ? ($de->getAddresses()[0] ?? null)?->getEmail() : null,
            'para' => $this->enderecos($email->getHeader('To')),
            'cc' => $this->enderecos($email->getHeader('Cc')),
            'data' => $data instanceof DateHeader
                ? $data->getDateTimeImmutable()?->setTimezone(new DateTimeZone(config('app.timezone')))->format('Y-m-d H:i:s')
                : null,
            'message_id' => $this->ids($email->getHeader('Message-ID')?->getRawValue())[0] ?? null,
            // A que mensagens este e-mail responde: In-Reply-To e References, sem repetir.
            'referencias' => array_values(array_unique(array_merge(
                $this->ids($email->getHeader('In-Reply-To')?->getRawValue()),
                $this->ids($email->getHeader('References')?->getRawValue()),
            ))),
            'corpo' => $corpo,
            'anexos' => array_values(array_filter(array_map(
                fn ($anexo) => $anexo->getFilename(),
                $email->getAllAttachmentParts(),
            ))),
        ];
    }

    /**
     * Os arquivos anexados (inclusive as imagens coladas no corpo), já decodificados.
     *
     * @return list<array{nome: string, tipo: string, conteudo: string}>
     */
    public function arquivos(string $conteudo): array
    {
        $arquivos = [];
        foreach (Message::from($conteudo, false)->getAllAttachmentParts() as $parte) {
            $binario = $parte->getBinaryContentStream()?->getContents();
            if ($binario === null || $binario === '') {
                continue;
            }
            $arquivos[] = [
                'nome' => trim((string) $parte->getFilename()) ?: 'anexo',
                'tipo' => Str::lower($parte->getContentType('application/octet-stream')),
                'conteudo' => $binario,
            ];
        }

        return $arquivos;
    }

    /**
     * Só o que foi escrito nesta resposta: corta o trecho citado da mensagem anterior, que o
     * Gmail e o Outlook colam embaixo ("Em ..., Fulano escreveu:", "De: ... Enviado: ...", linhas com ">").
     * Se não sobrar nada, devolve o texto inteiro: é melhor repetir do que perder.
     */
    public function textoNovo(string $corpo): string
    {
        $marcadores = [
            '/^(Em|On)\s.{0,300}?(escreveu|wrote)\s*:\s*$/msu',
            '/^-{2,}\s*(Original Message|Mensagem original|Forwarded message|Mensagem encaminhada)/imu',
            '/^_{10,}\s*$/mu',
            '/^\*?(De|From)\s*:\*?\s.+\R\*?(Enviad[oa]|Sent|Data|Date)\s*:/miu',
            '/^>/mu',
        ];

        $corte = mb_strlen($corpo);
        foreach ($marcadores as $marcador) {
            if (preg_match($marcador, $corpo, $achado, PREG_OFFSET_CAPTURE)) {
                $corte = min($corte, mb_strlen(substr($corpo, 0, $achado[0][1])));
            }
        }

        $novo = trim(mb_substr($corpo, 0, $corte));

        return $novo !== '' ? $novo : trim($corpo);
    }

    /** @return list<string> os identificadores entre < e > de um cabeçalho (Message-ID, References...) */
    private function ids(?string $valor): array
    {
        if (blank($valor)) {
            return [];
        }
        preg_match_all('/<([^<>\s]+)>/', $valor, $achados);

        // Há quem mande o Message-ID sem os sinais de < e >.
        return $achados[1] ?: [trim($valor)];
    }

    private function enderecos(mixed $cabecalho): string
    {
        if (! $cabecalho instanceof AddressHeader) {
            return '';
        }

        return implode(', ', array_map(function ($endereco) {
            $nome = trim((string) $endereco->getName());

            return $nome !== '' ? "{$nome} <{$endereco->getEmail()}>" : $endereco->getEmail();
        }, $cabecalho->getAddresses()));
    }

    private function htmlParaTexto(string $html): string
    {
        $html = preg_replace('#<(style|script|head)\b.*?</\1>#is', '', $html) ?? $html;
        $html = preg_replace('#<br\s*/?>|</(p|div|tr|li|h[1-6]|blockquote)>#i', "\n", $html) ?? $html;
        $texto = html_entity_decode(strip_tags($html), ENT_QUOTES | ENT_HTML5, 'UTF-8');
        $texto = preg_replace("/[ \t\u{00A0}]+/u", ' ', $texto) ?? $texto;
        $texto = preg_replace("/\n\s*\n\s*\n+/", "\n\n", $texto) ?? $texto;

        return trim($texto);
    }
}
