<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Attributes\Hidden;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
use Laravel\Socialite\Facades\Socialite;
use Throwable;

/**
 * Conta de e-mail que uma pessoa conectou em Configurações → Conexões, autorizando o sistema
 * a receber e enviar e-mails em nome dela. Não é forma de login: quem entra é sempre a passkey.
 */
#[Fillable(['provedor', 'id_externo', 'nome', 'email', 'token', 'token_de_renovacao', 'expira_em', 'escopos'])]
#[Hidden(['token', 'token_de_renovacao'])]
class Conexao extends Model
{
    /**
     * Provedores oferecidos, na ordem em que aparecem na tela, com as permissões pedidas a cada um:
     * identificar a conta, ler e enviar e-mails, e continuar valendo sem a pessoa presente.
     * As credenciais do aplicativo ficam em config/services.php.
     */
    public const PROVEDORES = [
        'google' => 'Google',
        'microsoft' => 'Microsoft',
    ];

    public const ESCOPOS = [
        'google' => [
            'openid', 'profile', 'email',
            'https://www.googleapis.com/auth/gmail.readonly',
            'https://www.googleapis.com/auth/gmail.send',
        ],
        'microsoft' => ['openid', 'profile', 'email', 'offline_access', 'User.Read', 'Mail.Read', 'Mail.Send'],
    ];

    /** O que cada provedor chama de permissão de ler e de enviar e-mail. */
    private const ESCOPOS_DE_EMAIL = [
        'google' => ['gmail.readonly', 'gmail.send'],
        'microsoft' => ['Mail.Read', 'Mail.Send'],
    ];

    protected $table = 'conexoes';

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'token' => 'encrypted',
            'token_de_renovacao' => 'encrypted',
            'expira_em' => 'datetime',
            'escopos' => 'array',
        ];
    }

    /** @return BelongsTo<Pessoa, $this> */
    public function pessoa(): BelongsTo
    {
        return $this->belongsTo(Pessoa::class);
    }

    /** O provedor só aparece como conectável quando as credenciais do aplicativo estão no .env. */
    public static function configurado(string $provedor): bool
    {
        return filled(config("services.{$provedor}.client_id")) && filled(config("services.{$provedor}.client_secret"));
    }

    /**
     * A pessoa pode desmarcar permissões na tela do provedor. Sem as de e-mail a conexão existe,
     * mas não serve para receber nem enviar.
     */
    public function podeUsarEmail(): bool
    {
        $concedidos = implode(' ', $this->escopos ?? []);

        return collect(self::ESCOPOS_DE_EMAIL[$this->provedor] ?? [])
            ->every(fn (string $escopo) => str_contains($concedidos, $escopo));
    }

    /**
     * Token de acesso pronto para usar numa chamada à API do provedor. O token dura cerca de
     * uma hora; vencido, é trocado por um novo com o token de renovação, sem a pessoa presente.
     * Devolve null quando não dá mais para renovar: a pessoa precisa conectar a conta de novo.
     */
    public function tokenDeAcesso(): ?string
    {
        if ($this->token && (! $this->expira_em || $this->expira_em->gt(now()->addMinute()))) {
            return $this->token;
        }
        if (! $this->token_de_renovacao) {
            return null;
        }

        try {
            $novo = Socialite::driver($this->provedor)->refreshToken($this->token_de_renovacao);
        } catch (Throwable $erro) {
            report($erro);

            return null;
        }

        $this->update([
            'token' => $novo->token,
            // Alguns provedores trocam também o token de renovação a cada uso.
            'token_de_renovacao' => $novo->refreshToken ?: $this->token_de_renovacao,
            'expira_em' => $novo->expiresIn ? now()->addSeconds((int) $novo->expiresIn) : null,
        ]);

        return $this->token;
    }
}
