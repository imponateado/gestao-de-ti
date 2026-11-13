<?php

namespace App\Services;

use RuntimeException;
use ZBateson\MailMimeParser\Header\AddressHeader;
use ZBateson\MailMimeParser\Header\DateHeader;
use ZBateson\MailMimeParser\Message;

/**
 * Extrai de um arquivo .eml só o que interessa para virar tarefa:
 * cabeçalhos principais, o corpo em texto e o nome dos anexos (sem o conteúdo deles).
 */
class LeitorDeEml
{
    /**
     * @return array{assunto: string, de: string, para: string, cc: string, data: ?string, corpo: string, anexos: list<string>}
     */
    public function ler(string $caminho): array
    {
        $arquivo = fopen($caminho, 'r');
        if ($arquivo === false) {
            throw new RuntimeException('Não foi possível abrir o arquivo enviado.');
        }

        $email = Message::from($arquivo, true);

        $corpo = trim((string) $email->getTextContent());
        if ($corpo === '') {
            $corpo = $this->htmlParaTexto((string) $email->getHtmlContent());
        }
        if ($corpo === '') {
            throw new RuntimeException('Não encontrei texto nesse e-mail. O arquivo é mesmo um .eml?');
        }

        $data = $email->getHeader('Date');

        return [
            'assunto' => trim((string) $email->getHeaderValue('Subject')),
            'de' => $this->enderecos($email->getHeader('From')),
            'para' => $this->enderecos($email->getHeader('To')),
            'cc' => $this->enderecos($email->getHeader('Cc')),
            'data' => $data instanceof DateHeader
                ? $data->getDateTimeImmutable()?->setTimezone(new \DateTimeZone(config('app.timezone')))->format('Y-m-d\TH:i')
                : null,
            'corpo' => $corpo,
            'anexos' => array_values(array_filter(array_map(
                fn ($anexo) => $anexo->getFilename(),
                $email->getAllAttachmentParts(),
            ))),
        ];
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
