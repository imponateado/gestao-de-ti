<?php

namespace Database\Seeders;

use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Sprint;
use App\Models\Tarefa;
use App\Models\Time;
use App\Models\Triagem;
use Illuminate\Database\Console\Seeds\WithoutModelEvents;
use Illuminate\Database\Seeder;

class DatabaseSeeder extends Seeder
{
    use WithoutModelEvents;

    /**
     * Os mesmos placeholders do protótipo em HTML. Fulano (fulano@exemplo.com) é o administrador.
     * Ninguém nasce com passkey: para entrar, rode `php artisan gsti:admin fulano@exemplo.com`
     * e abra o link de acesso que o comando mostra.
     */
    public function run(): void
    {
        $fulano = Pessoa::create(['nome' => 'Fulano de Tal', 'email' => 'fulano@exemplo.com', 'papel' => 'Gestor', 'admin' => true]);
        $ciclano = Pessoa::create(['nome' => 'Ciclano da Silva', 'email' => 'ciclano@exemplo.com', 'papel' => 'Analista']);
        $beltrano = Pessoa::create(['nome' => 'Beltrano de Souza', 'email' => 'beltrano@exemplo.com', 'papel' => 'Analista']);

        $timeA = Time::create(['nome' => 'Time A']);
        $timeB = Time::create(['nome' => 'Time B']);
        $fulano->times()->sync([$timeA->id, $timeB->id]);
        $ciclano->times()->sync([$timeA->id]);
        $beltrano->times()->sync([$timeB->id]);

        $portal = Projeto::create(['nome' => 'Portal do cliente']);
        $migracao = Projeto::create(['nome' => 'Migração de dados']);
        $fulano->projetos()->sync([$portal->id, $migracao->id]);
        $ciclano->projetos()->sync([$portal->id]);

        $urgente = Triagem::create(['titulo' => 'Urgente', 'cor' => '#d32f2f']);
        $normal = Triagem::create(['titulo' => 'Normal', 'cor' => '#2e7d32']);

        $sprint = Sprint::create(['nome' => 'Sprint 1', 'objetivo' => 'Colocar o portal no ar', 'inicio' => '2026-11-09', 'fim' => '2026-11-20']);

        $um = Tarefa::create(['titulo' => 'Título da tarefa placeholder um', 'status' => 'Aberta', 'responsavel_id' => $fulano->id, 'abertura' => '2026-11-10', 'prazo' => '2026-11-11', 'projeto_id' => $portal->id, 'triagem_id' => $urgente->id, 'sprint_id' => $sprint->id]);
        $dois = Tarefa::create(['titulo' => 'Título da tarefa placeholder dois', 'status' => 'Em andamento', 'responsavel_id' => $ciclano->id, 'abertura' => '2026-11-11', 'prazo' => '2026-12-31', 'projeto_id' => $migracao->id, 'triagem_id' => $normal->id, 'sprint_id' => $sprint->id]);
        $tres = Tarefa::create(['titulo' => 'Título da tarefa placeholder três', 'status' => 'Concluída', 'responsavel_id' => $beltrano->id, 'abertura' => '2026-11-12']);

        foreach ([$um, $dois, $tres] as $tarefa) {
            $tarefa->registrarEvento('Tarefa aberta.');
        }

        $dois->registrarEvento('Status: Aberta → Em andamento');
        $dois->mensagens()->create(['autor_id' => $fulano->id, 'texto' => 'Mensagem placeholder: alguma novidade por aqui?']);
        $dois->mensagens()->create(['autor_id' => $ciclano->id, 'texto' => 'Mensagem placeholder: comecei hoje, aviso quando terminar.']);
    }
}
