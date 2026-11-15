<?php

namespace App\Services\Email;

/**
 * O que o sistema precisa de uma caixa de e-mail, seja qual for o provedor: listar as pastas,
 * saber o que chegou desde a última leitura e baixar uma mensagem no formato bruto (MIME).
 * Erros de rede ou de permissão sobem como Illuminate\Http\Client\RequestException.
 */
interface CaixaDeEmail
{
    /** Na primeira leitura de uma pasta, quantos dias para trás trazer. */
    public const DIAS_NA_PRIMEIRA_BUSCA = 7;

    /** @return array<string, string> id da pasta => nome que a pessoa vê */
    public function pastas(string $token): array;

    /**
     * Mensagens novas desde o cursor (null = primeira leitura) e o cursor para a próxima vez.
     * Traz o que entrou na pasta escolhida (na_pasta) e também o que entrou no resto da caixa,
     * inclusive as enviadas, para quem chama achar as respostas de conversas que já são tarefa.
     *
     * @return array{cursor: string, mensagens: list<array{id: string, thread_id: ?string, na_pasta: bool}>}
     */
    public function novidades(string $token, string $pasta, ?string $cursor): array;

    /** A mensagem em MIME, ou null se ela não existe mais. */
    public function bruto(string $token, string $id): ?string;
}
