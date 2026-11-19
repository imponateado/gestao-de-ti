<?php

namespace App\Services;

use App\Models\Anexo;
use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use Illuminate\Support\Facades\Storage;
use Illuminate\Support\Str;
use RuntimeException;
use Symfony\Component\Mime\Address;
use Symfony\Component\Mime\Email;
use Throwable;

/**
 * Manda por e-mail o que foi escrito na conversa de uma tarefa que veio de e-mail: responde a todos
 * na mesma conversa, pela caixa que trouxe o último e-mail, se o dono dela ligou isso na conexão.
 */
class RespostaPorEmail
{
    /** Falso só quando tentou e não conseguiu (fica uma linha automática na tarefa). */
    public function enviar(Mensagem $mensagem): bool
    {
        $ultimo = EmailRecebido::with('conexao')->where('tarefa_id', $mensagem->tarefa_id)
            ->orderByDesc('recebido_em')->orderByDesc('id')->first();
        $conexao = $ultimo?->conexao;
        if (! $conexao?->responder_por_email || ! $conexao->podeUsarEmail()) {
            return true;
        }

        // shortcut: todos vão no Para (não separa Para de Cc), melhorar se alguém reclamar.
        $para = array_keys(array_diff_key($ultimo->participantes(), [Str::lower((string) $conexao->email) => true]));
        if ($para === []) {
            return true;
        }

        try {
            $token = $conexao->tokenDeAcesso() ?? throw new RuntimeException('Acesso à conta vencido.');
            $proprio = bin2hex(random_bytes(16)).'@'.Str::after((string) $conexao->email, '@');
            $messageId = $conexao->caixa()->enviar($token, $this->mime($mensagem, $ultimo, $conexao, $para, $proprio), $ultimo->thread_id);
        } catch (Throwable $erro) {
            report($erro);
            $mensagem->tarefa->registrarEvento('Não foi possível enviar a mensagem acima por e-mail. Responda pela sua caixa ou tente de novo.');

            return false;
        }

        // Com a impressão, a cópia que a busca vai achar nos Enviados não entra de novo na tarefa.
        $mensagem->update(['impressao' => EmailRecebido::impressaoDoId($messageId ?? $proprio)]);

        return true;
    }

    /** @param  list<string>  $para */
    private function mime(Mensagem $mensagem, EmailRecebido $ultimo, Conexao $conexao, array $para, string $messageId): string
    {
        $assunto = (string) $ultimo->assunto;
        $email = (new Email)
            ->from(new Address((string) $conexao->email, (string) $conexao->nome))
            ->to(...$para)
            ->subject(preg_match('/^\s*re\s*:/iu', $assunto) ? $assunto : "Re: {$assunto}")
            // O remetente é sempre a caixa conectada: quem escreveu assina embaixo.
            ->text(trim(($mensagem->formato === 'html' ? html_entity_decode(strip_tags($mensagem->texto)) : $mensagem->texto)."\n\n-- \n".$mensagem->autor?->nome));
        // Markdown e HTML seguem formatados também, ao lado da versão em texto.
        if (($html = $mensagem->html()) !== null) {
            $email->html($html.'<p>-- <br>'.e((string) $mensagem->autor?->nome).'</p>');
        }

        $cabecalhos = $email->getHeaders();
        $cabecalhos->addIdHeader('Message-ID', $messageId);
        if ($ultimo->message_id) {
            $cabecalhos->addIdHeader('In-Reply-To', $ultimo->message_id);
            $cabecalhos->addIdHeader('References', $ultimo->message_id);
        }

        foreach ($mensagem->anexos as $anexo) {
            $email->attach(Storage::disk(Anexo::DISCO)->get($anexo->caminho), $anexo->nome, $anexo->tipo);
        }

        return $email->toString();
    }
}
