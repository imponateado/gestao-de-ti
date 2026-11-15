<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Illuminate\Support\Carbon;
use Illuminate\Support\Collection;
use Illuminate\Support\Str;
use Throwable;

/**
 * E-mail trazido da caixa de uma pessoa (aba E-mails). Chega pendente e espera revisão:
 * aprovado vira tarefa, reprovado fica de fora. Quando a conversa dele já tem tarefa, nem
 * passa pela revisão: entra direto como mensagem da tarefa (situação "adicionado").
 */
#[Fillable([
    'id_externo', 'thread_id', 'message_id', 'impressao', 'referencias', 'assunto', 'de', 'de_email',
    'para', 'cc', 'recebido_em', 'corpo', 'anexos', 'situacao', 'sugestao', 'sugestao_erro', 'tarefa_id',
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

    /** Limites do que um e-mail leva para a conversa da tarefa. */
    public const MAXIMO_DE_MENSAGENS = 100;

    public const MAXIMO_DE_TEXTO = 5000;

    protected $table = 'emails_recebidos';

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'referencias' => 'array',
            'anexos' => 'array',
            'sugestao' => 'array',
            'recebido_em' => 'datetime',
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
     * tirados do e-mail em si (nunca da IA, que pode escrever diferente a cada vez).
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

    /** Título para o formulário: o da IA ou, sem ele, o assunto sem "RE:", "ENC:" e afins. */
    public function tituloSugerido(): string
    {
        $titulo = $this->sugestao['titulo'] ?? null;
        if (filled($titulo)) {
            return $titulo;
        }

        $assunto = preg_replace('/^\s*((re|res|enc|fw|fwd|tr)\s*:\s*)+/iu', '', (string) $this->assunto);

        return Str::limit(trim($assunto) ?: 'E-mail de '.($this->de ?: 'remetente desconhecido'), 197, '...');
    }

    /**
     * O que entra na conversa da tarefa ao aprovar: a conversa separada pela IA ou, sem ela,
     * o e-mail inteiro como uma mensagem só.
     *
     * @return list<array{autor_id: ?int, autor_nome: ?string, quando: ?string, texto: string}>
     */
    public function mensagensParaATarefa(): array
    {
        $daIa = $this->sugestao['mensagens'] ?? [];
        if ($daIa !== []) {
            return $daIa;
        }

        return [[
            'autor_id' => $this->autorId(),
            'autor_nome' => $this->de ? Str::limit($this->de, 117, '...') : null,
            'quando' => $this->recebido_em?->format('Y-m-d\TH:i'),
            'texto' => Str::limit(trim($this->corpo) ?: '(e-mail sem texto)', self::MAXIMO_DE_TEXTO - 3, '...'),
        ]];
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

    /** @return array{assunto: string, de: string, para: string, cc: string, data: ?string, corpo: string, anexos: list<string>} */
    public function paraOSugestor(): array
    {
        return [
            'assunto' => (string) $this->assunto,
            'de' => (string) $this->de,
            'para' => (string) $this->para,
            'cc' => (string) $this->cc,
            'data' => $this->recebido_em?->format('Y-m-d H:i'),
            'corpo' => $this->corpo,
            'anexos' => $this->anexos ?? [],
        ];
    }

    /**
     * A resposta da IA é tratada como dado não confiável: só passa o que o formulário aceita.
     *
     * @param  array<string, mixed>  $sugestao
     * @param  Collection<int, Pessoa>  $pessoas
     * @return array{titulo: string, status: string, responsavel_id: ?int, mensagens: list<array<string, mixed>>}
     */
    public static function conferirSugestao(array $sugestao, Collection $pessoas): array
    {
        $ids = $pessoas->pluck('id')->all();
        $idValido = fn ($id) => is_int($id) && in_array($id, $ids, true) ? $id : null;

        $mensagens = collect($sugestao['mensagens'] ?? [])
            ->filter(fn ($mensagem) => is_array($mensagem) && trim((string) ($mensagem['texto'] ?? '')) !== '')
            ->take(self::MAXIMO_DE_MENSAGENS)
            ->map(fn (array $mensagem) => [
                'autor_id' => $idValido($mensagem['autor_id'] ?? null),
                'autor_nome' => Str::limit(trim((string) ($mensagem['autor_nome'] ?? '')), 117, '...') ?: null,
                'quando' => self::dataValida($mensagem['quando'] ?? null),
                'texto' => Str::limit(trim((string) $mensagem['texto']), self::MAXIMO_DE_TEXTO - 3, '...'),
            ])
            ->values()
            ->all();

        return [
            'titulo' => Str::limit(trim((string) ($sugestao['titulo'] ?? '')), 197, '...'),
            'status' => in_array($sugestao['status'] ?? null, Tarefa::STATUS, true) ? $sugestao['status'] : 'Aberta',
            'responsavel_id' => $idValido($sugestao['responsavel_id'] ?? null),
            'mensagens' => $mensagens,
        ];
    }

    private static function dataValida(mixed $valor): ?string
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
