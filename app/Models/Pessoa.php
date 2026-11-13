<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Attributes\Hidden;
use Illuminate\Database\Eloquent\Builder;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Foundation\Auth\User as Authenticatable;
use Illuminate\Support\Str;
use Laravel\Passkeys\Contracts\PasskeyUser;
use Laravel\Passkeys\PasskeyAuthenticatable;
use Laravel\Passkeys\Passkeys;

/**
 * Pessoa é o usuário do sistema: entra com e-mail e senha, pode ser responsável
 * por tarefas e escrever nas conversas. Administradores têm `admin` ligado.
 */
#[Fillable(['nome', 'email', 'senha', 'time', 'papel', 'situacao', 'admin', 'paleta'])]
#[Hidden(['senha', 'remember_token'])]
class Pessoa extends Authenticatable implements PasskeyUser
{
    use PasskeyAuthenticatable;

    /** Pessoa do sistema: consegue entrar, ser responsável por tarefas e escrever nas conversas. */
    public const ATIVA = 'ativa';

    /** Solicitação de adição: ainda não entra no sistema, aguarda aprovação de um administrador. */
    public const PENDENTE = 'pendente';

    /** Paletas de Configurações → Aparência (as cores ficam em public/css/app.css). */
    public const PALETAS = [
        'branco-preto' => 'Branco no preto',
        'verde-preto' => 'Verde no preto',
        'amarelo-preto' => 'Amarelo no preto',
        'vermelho-preto' => 'Vermelho no preto',
    ];

    protected $table = 'pessoas';

    /** O Laravel procura a senha na coluna "password"; aqui ela se chama "senha". */
    protected $authPasswordName = 'senha';

    /** @var array<string, mixed> */
    protected $attributes = ['situacao' => self::ATIVA, 'admin' => false];

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'senha' => 'hashed',
            'admin' => 'boolean',
        ];
    }

    /**
     * Ordem alfabética por nome, sem diferenciar maiúsculas nem acentos ("Álvaro" antes de "Bruno").
     * A ordenação é feita aqui e não no banco porque o SQLite compara texto byte a byte.
     * Sem consulta própria, traz só as pessoas ativas (solicitações pendentes ficam de fora).
     *
     * @param  Builder<self>|null  $consulta
     * @return Collection<int, self>
     */
    public static function emOrdemAlfabetica(?Builder $consulta = null): Collection
    {
        return ($consulta ?? static::query()->where('situacao', self::ATIVA))->get()
            ->sortBy(fn (self $pessoa) => Str::lower(Str::ascii($pessoa->nome)).' '.$pessoa->id, SORT_NATURAL)
            ->values();
    }

    /** Passkeys cadastradas em Configurações → Passkeys (a tabela do pacote usa a coluna user_id). */
    public function passkeys(): HasMany
    {
        return $this->hasMany(Passkeys::passkeyModel(), 'user_id');
    }

    /** Nome que o navegador ou o celular mostra ao escolher a passkey. */
    public function getPasskeyDisplayName(): string
    {
        return $this->nome;
    }

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class, 'responsavel_id');
    }
}
