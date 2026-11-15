<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Support\Str;

/**
 * E-mail trazido da caixa de uma pessoa (aba E-mails). Chega pendente e espera revisão:
 * aprovado vira tarefa, reprovado fica de fora. Quando a conversa dele já tem tarefa, nem
 * passa pela revisão: entra direto como mensagem da tarefa (situação "adicionado").
 */
#[Fillable([
    'id_externo', 'thread_id', 'message_id', 'impressao', 'referencias', 'assunto', 'de', 'de_email',
    'para', 'cc', 'recebido_em', 'corpo', 'anexos', 'situacao', 'tarefa_id', 'conversa_completa',
])]
class EmailRecebido extends Model
{
    public const PENDENTE = 'pendente';

    public const APROVADO = 'aprovado';

    public const ADICIONADO = 'adicionado';

    public const REPROVADO = 'reprovado';

    /** Como cada situação aparece na lista, na ordem das abas. */
    public const SITUACOES = [
        self::PENDENTE => 'Pendente',
        self::APROVADO => 'Virou tarefa',
        self::ADICIONADO => 'Entrou na tarefa',
        self::REPROVADO => 'Reprovado',
    ];

    /** Tamanho máximo do texto que um e-mail leva para a conversa da tarefa. */
    public const MAXIMO_DE_TEXTO = 5000;

    /** Título do formulário quando o e-mail não tem assunto. */
    public const TITULO_A_PREENCHER = 'A preencher';

    protected $table = 'emails_recebidos';

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'referencias' => 'array',
            'anexos' => 'array',
            'recebido_em' => 'datetime',
            'conversa_completa' => 'boolean',
        ];
    }

    /** @return BelongsTo<Conexao, $this> */
    public function conexao(): BelongsTo
    {
        return $this->belongsTo(Conexao::class);
    }

    /** @return BelongsTo<Tarefa, $this> */
    public function tarefa(): BelongsTo
    {
        return $this->belongsTo(Tarefa::class);
    }

    /**
     * Impressão digital de um e-mail: o sha256 do Message-ID, que é o mesmo em todas as caixas
     * que receberam a mensagem. Sem Message-ID (raro), o sha256 do remetente, da data e do corpo,
     * tirados do e-mail como ele chegou (texto normalizado só nos espaços).
     */
    public static function impressao(?string $messageId, ?string $deEmail, ?string $data, string $corpo): string
    {
        if (filled($messageId)) {
            return self::impressaoDoId($messageId);
        }

        $corpo = preg_replace('/\s+/u', ' ', trim($corpo));

        return hash('sha256', 'conteudo:'.Str::lower((string) $deEmail)."\n".$data."\n".$corpo);
    }

    public static function impressaoDoId(string $messageId): string
    {
        return hash('sha256', 'id:'.trim($messageId, "<> \t\r\n"));
    }

    /** Título inicial do formulário: o assunto sem "RE:", "ENC:" e afins. A pessoa ajusta ao aprovar. */
    public function tituloSugerido(): string
    {
        $assunto = preg_replace('/^\s*((re|res|enc|fw|fwd|tr)\s*:\s*)+/iu', '', (string) $this->assunto);

        return Str::limit(trim($assunto), 197, '...') ?: self::TITULO_A_PREENCHER;
    }

    /**
     * Quem mandou, se for alguém do sistema: o dono da caixa (quando é resposta que ele mesmo
     * enviou) ou uma pessoa ativa com aquele e-mail.
     */
    public function autorId(): ?int
    {
        if (blank($this->de_email)) {
            return null;
        }

        $email = Str::lower($this->de_email);
        if ($this->conexao && Str::lower((string) $this->conexao->email) === $email) {
            return $this->conexao->pessoa_id;
        }

        return Pessoa::where('situacao', Pessoa::ATIVA)->whereRaw('lower(email) = ?', [$email])->value('id');
    }
}
