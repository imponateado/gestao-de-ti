<?php

namespace Database\Seeders;

use App\Models\Pessoa;
use App\Models\Tarefa;
use Illuminate\Database\Console\Seeds\WithoutModelEvents;
use Illuminate\Database\Seeder;

class DatabaseSeeder extends Seeder
{
    use WithoutModelEvents;

    /**
     * Os mesmos placeholders do protótipo em HTML. Todos entram com a senha "senha1234";
     * Fulano (fulano@exemplo.com) é o administrador. Só para desenvolvimento.
     */
    public function run(): void
    {
        $fulano = Pessoa::create(['nome' => 'Fulano de Tal', 'email' => 'fulano@exemplo.com', 'time' => 'Time A', 'papel' => 'Gestor', 'senha' => 'senha1234', 'admin' => true]);
        $ciclano = Pessoa::create(['nome' => 'Ciclano da Silva', 'email' => 'ciclano@exemplo.com', 'time' => 'Time A', 'papel' => 'Analista', 'senha' => 'senha1234']);
        $beltrano = Pessoa::create(['nome' => 'Beltrano de Souza', 'email' => 'beltrano@exemplo.com', 'time' => 'Time B', 'papel' => 'Analista', 'senha' => 'senha1234']);

        $um = Tarefa::create(['titulo' => 'Título da tarefa placeholder um', 'status' => 'Aberta', 'responsavel_id' => $fulano->id, 'abertura' => '2026-11-10']);
        $dois = Tarefa::create(['titulo' => 'Título da tarefa placeholder dois', 'status' => 'Em andamento', 'responsavel_id' => $ciclano->id, 'abertura' => '2026-11-11']);
        $tres = Tarefa::create(['titulo' => 'Título da tarefa placeholder três', 'status' => 'Concluída', 'responsavel_id' => $beltrano->id, 'abertura' => '2026-11-12']);

        foreach ([$um, $dois, $tres] as $tarefa) {
            $tarefa->registrarEvento('Tarefa aberta.');
        }

        $dois->registrarEvento('Status: Aberta → Em andamento');
        $dois->mensagens()->create(['autor_id' => $fulano->id, 'texto' => 'Mensagem placeholder: alguma novidade por aqui?']);
        $dois->mensagens()->create(['autor_id' => $ciclano->id, 'texto' => 'Mensagem placeholder: comecei hoje, aviso quando terminar.']);
    }
}
