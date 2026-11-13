<?php

namespace App\Models;

use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Attributes\Hidden;
use Illuminate\Database\Eloquent\Builder;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Relations\BelongsToMany;
use Illuminate\Database\Eloquent\Relations\HasMany;
use Illuminate\Foundation\Auth\User as Authenticatable;
use Illuminate\Support\Str;
use Laravel\Passkeys\Contracts\PasskeyUser;
use Laravel\Passkeys\PasskeyAuthenticatable;
use Laravel\Passkeys\Passkeys;

/**
 * Pessoa é o usuário do sistema: entra com passkey (não existe senha), pode ser responsável
 * por tarefas e escrever nas conversas. Administradores têm `admin` ligado.
 */
#[Fillable(['nome', 'email', 'papel', 'situacao', 'admin', 'paleta', 'modo_chat', 'cor_fundo', 'cor_texto'])]
#[Hidden(['remember_token', 'convite_hash'])]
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

    /** Paleta em que a própria pessoa escolhe as duas cores (guardadas em cor_fundo e cor_texto). */
    public const PALETA_PERSONALIZADA = 'personalizada';

    /**
     * Contraste mínimo entre as duas cores escolhidas. É só uma trava contra cores quase iguais,
     * que deixariam a tela em branco para a pessoa; gosto e conforto de leitura ficam com ela.
     */
    public const CONTRASTE_MINIMO = 1.5;

    /** Como a conversa das tarefas é desenhada (Configurações → Aparência). O primeiro é o padrão. */
    public const MODOS_DE_CHAT = [
        'baloes' => 'Balões',
        'lista' => 'Lista',
    ];

    protected $table = 'pessoas';

    /** Por quanto tempo um link de acesso vale depois de gerado. */
    public const HORAS_DO_CONVITE = 48;

    /** @var array<string, mixed> */
    protected $attributes = ['situacao' => self::ATIVA, 'admin' => false];

    /** @return array<string, string> */
    protected function casts(): array
    {
        return [
            'admin' => 'boolean',
            'convite_expira_em' => 'datetime',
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

    /**
     * Foto de perfil: um desenho gerado pelo serviço DiceBear, sempre o mesmo para a mesma pessoa.
     * A semente é um código derivado do número da pessoa e da chave do app, para que nenhum
     * dado pessoal (nome, e-mail) saia do sistema.
     */
    public function avatarUrl(): string
    {
        $semente = substr(hash_hmac('sha256', 'avatar-'.$this->id, (string) config('app.key')), 0, 16);

        return 'https://api.dicebear.com/10.x/notionists/svg?backgroundColor=ececed&inkColor=3b3d42&paperColor=fafafa&seed='.$semente;
    }

    /**
     * Para a paleta personalizada: as duas cores, como variáveis de CSS para o <html>.
     * O resto da paleta (bordas fracas, texto secundário) é misturado a partir delas no app.css.
     */
    public function estiloDaPaleta(): ?string
    {
        if ($this->paleta !== self::PALETA_PERSONALIZADA || ! $this->cor_fundo || ! $this->cor_texto) {
            return null;
        }

        // Fundo claro pede campos e barras de rolagem claros; fundo escuro, escuros.
        $esquema = self::luminancia($this->cor_fundo) > 0.4 ? 'light' : 'dark';

        return "--cor-fundo: {$this->cor_fundo}; --cor-texto: {$this->cor_texto}; color-scheme: {$esquema};";
    }

    /** Contraste entre duas cores #rrggbb, de 1 (iguais) a 21 (preto e branco), pela fórmula da WCAG. */
    public static function contraste(string $corA, string $corB): float
    {
        $a = self::luminancia($corA);
        $b = self::luminancia($corB);

        return (max($a, $b) + 0.05) / (min($a, $b) + 0.05);
    }

    private static function luminancia(string $cor): float
    {
        [$r, $g, $b] = array_map(function (string $par): float {
            $canal = hexdec($par) / 255;

            return $canal <= 0.03928 ? $canal / 12.92 : (($canal + 0.055) / 1.055) ** 2.4;
        }, str_split(ltrim($cor, '#'), 2));

        return 0.2126 * $r + 0.7152 * $g + 0.0722 * $b;
    }

    public function modoDeChat(): string
    {
        return isset(self::MODOS_DE_CHAT[$this->modo_chat ?? '']) ? $this->modo_chat : array_key_first(self::MODOS_DE_CHAT);
    }

    /** Não há senha: o login é só por passkey. */
    public function getAuthPassword(): ?string
    {
        return null;
    }

    /**
     * Gera um link de acesso novo (o anterior deixa de valer) e devolve a URL.
     * O código só existe na URL devolvida: no banco fica apenas o hash dele.
     */
    public function gerarConvite(): string
    {
        $codigo = Str::random(48);

        $this->forceFill([
            'convite_hash' => hash('sha256', $codigo),
            'convite_expira_em' => now()->addHours(self::HORAS_DO_CONVITE),
        ])->save();

        return route('convite.formulario', ['pessoa' => $this->id, 'codigo' => $codigo]);
    }

    public function conviteValido(string $codigo): bool
    {
        return $this->convite_hash !== null
            && $this->convite_expira_em?->isFuture()
            && hash_equals($this->convite_hash, hash('sha256', $codigo));
    }

    /** O link é de uso único: depois de cadastrar a passkey, ele some. */
    public function encerrarConvite(): void
    {
        $this->forceFill(['convite_hash' => null, 'convite_expira_em' => null])->save();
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

    /**
     * Times da pessoa (aba Times), em ordem alfabética. Pode ser nenhum ou vários.
     *
     * @return BelongsToMany<Time, $this>
     */
    public function times(): BelongsToMany
    {
        return $this->belongsToMany(Time::class, 'pessoa_time')->orderBy('nome');
    }

    /**
     * Projetos da pessoa (aba Projetos), em ordem alfabética. Pode ser nenhum ou vários.
     *
     * @return BelongsToMany<Projeto, $this>
     */
    public function projetos(): BelongsToMany
    {
        return $this->belongsToMany(Projeto::class, 'pessoa_projeto')->orderBy('nome');
    }

    /** Contas externas conectadas em Configurações → Conexões. */
    public function conexoes(): HasMany
    {
        return $this->hasMany(Conexao::class);
    }

    /** @return HasMany<Tarefa, $this> */
    public function tarefas(): HasMany
    {
        return $this->hasMany(Tarefa::class, 'responsavel_id');
    }
}
