<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Attributes\Hidden;
use Illuminate\Database\Eloquent\Builder;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Relations\BelongsTo;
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
#[Fillable(['nome', 'email', 'papel', 'situacao', 'admin', 'paleta', 'modo_chat', 'formato_texto', 'estilo', 'aparencia_id', 'origem'])]
#[Hidden(['remember_token', 'convite_hash'])]
class Pessoa extends Authenticatable implements PasskeyUser
{
    use ExclusaoLogica;
    use PasskeyAuthenticatable;

    /** Pessoa do sistema: consegue entrar, ser responsável por tarefas e escrever nas conversas. */
    public const ATIVA = 'ativa';

    /** Solicitação de adição: ainda não entra no sistema, aguarda aprovação de um administrador. */
    public const PENDENTE = 'pendente';

    /** Aparências fixas de Configurações → Aparência (as cores ficam em public/css/app.css). */
    public const PALETAS = [
        'branco-preto' => 'Branco no preto',
        'verde-preto' => 'Verde no preto',
        'amarelo-preto' => 'Amarelo no preto',
        'vermelho-preto' => 'Vermelho no preto',
        // Claras: o fundo é um branco-gelo, não o branco puro.
        'preto-branco' => 'Preto no branco',
        'verde-branco' => 'Verde no branco',
        'amarelo-branco' => 'Amarelo no branco',
        'vermelho-branco' => 'Vermelho no branco',
    ];

    /** Como a conversa das tarefas é desenhada (Configurações → Aparência). O primeiro é o padrão. */
    public const MODOS_DE_CHAT = [
        'baloes' => 'Balões',
        'lista' => 'Lista',
    ];

    /**
     * Estilos visuais de Configurações → Aparência (public/css/app.css é o clássico; o DevBoard
     * vem por cima, em public/css/devboard.css). Quem não escolheu usa o de config('gsti.estilo').
     */
    public const ESTILOS = [
        'devboard' => 'DevBoard',
        'classico' => 'Clássico',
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
     * Mensagens que vieram de e-mails escritos por esta pessoa antes de ela estar no sistema
     * (gravadas só com o nome do remetente) passam a ser dela, com nome e avatar.
     * Devolve quantas mensagens mudaram.
     */
    public function assumirMensagensDeEmail(): int
    {
        $email = Str::lower(trim($this->email));
        if ($email === '' || $this->situacao !== self::ATIVA) {
            return 0;
        }

        return Mensagem::whereNull('autor_id')
            ->where('tipo', Mensagem::MENSAGEM)
            ->whereNotNull('impressao') // só as que vieram de e-mail
            ->where(fn ($consulta) => $consulta->whereRaw('lower(autor_nome) = ?', [$email])
                ->orWhereRaw('lower(autor_nome) like ?', ['%<'.$email.'>%']))
            ->update(['autor_id' => $this->id]);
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
     * Aparência criada por um usuário que a pessoa está usando; nula quando ela usa uma das
     * fixas (coluna `paleta`) ou a automática.
     *
     * @return BelongsTo<Aparencia, $this>
     */
    public function aparencia(): BelongsTo
    {
        return $this->belongsTo(Aparencia::class);
    }

    public function modoDeChat(): string
    {
        return isset(self::MODOS_DE_CHAT[$this->modo_chat ?? '']) ? $this->modo_chat : array_key_first(self::MODOS_DE_CHAT);
    }

    public function formatoDeTexto(): string
    {
        return isset(Mensagem::FORMATOS[$this->formato_texto ?? '']) ? $this->formato_texto : Mensagem::TEXTO;
    }

    /** O estilo padrão do sistema; um valor inválido no .env cai no primeiro da lista. */
    public static function estiloPadrao(): string
    {
        $padrao = (string) config('gsti.estilo');

        return isset(self::ESTILOS[$padrao]) ? $padrao : array_key_first(self::ESTILOS);
    }

    /** O estilo que a pessoa escolheu ou, se ela não escolheu nenhum, o padrão do sistema. */
    public function estiloEscolhido(): string
    {
        return isset(self::ESTILOS[$this->estilo ?? '']) ? $this->estilo : self::estiloPadrao();
    }

    /**
     * Claro ou escuro, conforme a aparência escolhida; nulo na automática (segue o sistema).
     * O estilo DevBoard tem cores próprias e só usa isto da aparência.
     */
    public function tema(): ?string
    {
        if ($this->aparencia) {
            return $this->aparencia->clara() ? 'claro' : 'escuro';
        }
        if ($this->paleta) {
            return str_ends_with($this->paleta, '-branco') ? 'claro' : 'escuro';
        }

        return null;
    }

    /**
     * O registro do papel da pessoa (aba Papéis), ligado pelo nome guardado em `pessoas.papel`.
     *
     * @return BelongsTo<Papel, $this>
     */
    public function papelCadastrado(): BelongsTo
    {
        return $this->belongsTo(Papel::class, 'papel', 'nome');
    }

    /**
     * O que a pessoa pode fazer: tudo, se for administradora; senão, o que o papel dela marca.
     *
     * @return list<string>
     */
    public function permissoes(): array
    {
        return $this->admin ? Papel::todasAsPermissoes() : ($this->papelCadastrado?->listaDePermissoes() ?? []);
    }

    /** Chave "recurso.ação" de Papel::PERMISSOES. As rotas e as telas perguntam pelo Gate de mesmo nome. */
    public function temPermissao(string $permissao): bool
    {
        return $this->admin || in_array($permissao, $this->permissoes(), true);
    }

    /**
     * Só dá um papel a alguém quem já tem tudo o que esse papel permite. Sem isso, quem cria
     * pessoas poderia criar uma com um papel mais forte, pegar o link de acesso dela e entrar como ela.
     */
    public function podeAtribuir(Papel $papel): bool
    {
        return $this->admin || array_diff($papel->listaDePermissoes(), $this->permissoes()) === [];
    }

    /**
     * Editar, excluir, aprovar ou gerar o link de acesso de outra pessoa: quem não é
     * administrador só mexe em quem não é administrador e não tem papel mais forte que o seu.
     */
    public function podeGerenciar(self $alvo): bool
    {
        if ($this->admin) {
            return true;
        }
        if ($alvo->admin) {
            return false;
        }

        return $alvo->papelCadastrado === null || $this->podeAtribuir($alvo->papelCadastrado);
    }

    /** Nomes dos papéis que a pessoa pode dar a alguém (ver podeAtribuir()). */
    public function papeisQuePodeAtribuir(): array
    {
        return Papel::query()->get()->filter(fn (Papel $papel) => $this->podeAtribuir($papel))->pluck('nome')->all();
    }

    /** A primeira aba que a pessoa pode ver, para onde vai quem abre o endereço raiz. */
    public function telaInicial(): string
    {
        foreach (['tarefas.ver' => 'tarefas.index', 'emails.usar' => 'emails.index', 'sprints.ver' => 'sprints.index', 'pessoas.ver' => 'pessoas.index'] as $permissao => $rota) {
            if ($this->temPermissao($permissao)) {
                return route($rota);
            }
        }

        return route('configuracoes.aparencia.edit');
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
