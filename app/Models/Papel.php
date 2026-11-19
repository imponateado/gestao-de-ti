<?php

namespace App\Models;

use App\Models\Concerns\ExclusaoLogica;
use Illuminate\Database\Eloquent\Attributes\Fillable;
use Illuminate\Database\Eloquent\Collection;
use Illuminate\Database\Eloquent\Model;
use Illuminate\Support\Str;

/**
 * Papel que uma pessoa pode ter (Analista, Gestor...). Cadastrado na aba Papéis.
 * A pessoa guarda o nome do papel em `pessoas.papel`; renomear um papel atualiza quem o usa.
 *
 * O papel é o que define o que a pessoa pode fazer: `permissoes` guarda a lista de chaves
 * marcadas (ex.: "tarefas.editar"). Administradores (`pessoas.admin`) podem tudo, tenham o papel que tiverem.
 */
#[Fillable(['nome', 'permissoes'])]
class Papel extends Model
{
    use ExclusaoLogica;

    protected $table = 'papeis';

    /**
     * Todas as permissões que existem, por recurso. A lista é fixa no código porque cada uma só
     * vale se uma rota ou uma tela perguntar por ela; a aba Papéis só escolhe quais cada papel tem.
     * A chave final é "recurso.ação" (ex.: "times.criar"), usada em `can:` nas rotas e em `@can` nas telas.
     */
    public const PERMISSOES = [
        'tarefas' => ['rotulo' => 'Tarefas', 'acoes' => [
            'ver' => 'Ver',
            // Sem esta, a pessoa só vê as suas: as de que é responsável ou em que já escreveu ou mexeu.
            'ver_todas' => 'Ver as de todos',
            'criar' => 'Criar',
            'editar' => 'Editar',
            'excluir' => 'Excluir',
            'comentar' => 'Escrever na conversa',
        ]],
        'emails' => ['rotulo' => 'E-mails', 'acoes' => [
            'usar' => 'Conectar contas e revisar os e-mails',
        ]],
        'pessoas' => ['rotulo' => 'Pessoas', 'acoes' => [
            'ver' => 'Ver',
            'solicitar' => 'Solicitar adição',
            'criar' => 'Criar',
            'editar' => 'Editar',
            'excluir' => 'Excluir',
            'aprovar' => 'Aprovar e recusar solicitações',
            'gerar_link' => 'Gerar link de acesso',
        ]],
        'sprints' => ['rotulo' => 'Sprints', 'acoes' => ['ver' => 'Ver', 'criar' => 'Criar', 'editar' => 'Editar', 'excluir' => 'Excluir']],
        'times' => ['rotulo' => 'Times', 'acoes' => ['ver' => 'Ver', 'criar' => 'Criar', 'editar' => 'Editar', 'excluir' => 'Excluir']],
        'projetos' => ['rotulo' => 'Projetos', 'acoes' => ['ver' => 'Ver', 'criar' => 'Criar', 'editar' => 'Editar', 'excluir' => 'Excluir']],
        'triagens' => ['rotulo' => 'Triagem', 'acoes' => ['ver' => 'Ver', 'criar' => 'Criar', 'editar' => 'Editar', 'excluir' => 'Excluir']],
        // Sem edição: errou, exclui e cria de novo. Ler no modal da tarefa não pede permissão.
        'diretrizes' => ['rotulo' => 'Diretrizes', 'acoes' => ['ver' => 'Ver', 'criar' => 'Criar', 'excluir' => 'Excluir']],
        // Criar, editar e excluir papéis é só para administradores: quem mexe aqui decide as próprias permissões.
        'papeis' => ['rotulo' => 'Papéis', 'acoes' => ['ver' => 'Ver']],
        'aparencias' => ['rotulo' => 'Aparências dos usuários', 'acoes' => [
            'moderar' => 'Editar e excluir as de outras pessoas',
        ]],
    ];

    /** Com o que um papel novo começa marcado no formulário: o dia a dia, sem mexer em cadastros. */
    public const PADRAO = [
        'tarefas.ver', 'tarefas.criar', 'tarefas.editar', 'tarefas.excluir', 'tarefas.comentar',
        'emails.usar',
        'pessoas.ver', 'pessoas.solicitar',
        'sprints.ver', 'times.ver', 'projetos.ver', 'triagens.ver', 'papeis.ver',
    ];

    /** @return array<string, string> */
    protected function casts(): array
    {
        return ['permissoes' => 'array'];
    }

    /** @return list<string> todas as chaves "recurso.ação" que existem */
    public static function todasAsPermissoes(): array
    {
        $chaves = [];
        foreach (self::PERMISSOES as $recurso => $grupo) {
            foreach (array_keys($grupo['acoes']) as $acao) {
                $chaves[] = "{$recurso}.{$acao}";
            }
        }

        return $chaves;
    }

    /**
     * As permissões marcadas que ainda existem no código (uma removida do código deixa de contar).
     *
     * @return list<string>
     */
    public function listaDePermissoes(): array
    {
        return array_values(array_intersect(self::todasAsPermissoes(), $this->permissoes ?? []));
    }

    /** @return Collection<int, self> */
    public static function emOrdemAlfabetica(): Collection
    {
        return static::query()->get()
            ->sortBy(fn (self $papel) => Str::lower(Str::ascii($papel->nome)), SORT_NATURAL)
            ->values();
    }
}
