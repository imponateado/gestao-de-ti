<?php

namespace Tests\Feature;

use App\Models\Pessoa;
use App\Models\Tarefa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

class CrudTest extends TestCase
{
    use RefreshDatabase;

    private function pessoa(array $dados = []): Pessoa
    {
        return Pessoa::create($dados + ['nome' => 'Fulano', 'email' => 'fulano@exemplo.com', 'time' => 'Time A', 'papel' => 'Gestor']);
    }

    public function test_raiz_redireciona_para_tarefas(): void
    {
        $this->get('/')->assertRedirect('/tarefas');
    }

    public function test_lista_tarefas_e_pessoas(): void
    {
        $pessoa = $this->pessoa();
        Tarefa::create(['titulo' => 'Trocar o toner', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2026-11-12']);

        $this->get('/tarefas')->assertOk()->assertSee('Trocar o toner')->assertSee('12/11/2026')->assertSee('Fulano');
        $this->get('/pessoas')->assertOk()->assertSee('fulano@exemplo.com');
    }

    public function test_cria_edita_e_exclui_tarefa(): void
    {
        $pessoa = $this->pessoa();

        // A abertura enviada pelo formulário é ignorada: vale sempre o dia da criação.
        $this->post('/tarefas', ['titulo' => 'Nova', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2020-01-01'])
            ->assertRedirect('/tarefas');
        $tarefa = Tarefa::sole();
        $this->assertSame('Nova', $tarefa->titulo);
        $this->assertTrue($tarefa->abertura->isSameDay(today()));

        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Editada', 'status' => 'Concluída', 'responsavel_id' => '', 'abertura' => '2020-01-01'])
            ->assertRedirect('/tarefas');
        $tarefa->refresh();
        $this->assertSame('Editada', $tarefa->titulo);
        $this->assertSame('Concluída', $tarefa->status);
        $this->assertNull($tarefa->responsavel_id);
        $this->assertTrue($tarefa->abertura->isSameDay(today()));

        // Criação e cada alteração viram linhas automáticas na conversa.
        $this->assertSame(
            ['Tarefa aberta.', 'Título: «Nova» → «Editada»', 'Status: Aberta → Concluída', 'Responsável: Fulano → ninguém'],
            $tarefa->mensagens()->orderBy('id')->pluck('texto')->all(),
        );

        $this->delete("/tarefas/{$tarefa->id}")->assertRedirect('/tarefas');
        $this->assertSame(0, Tarefa::count());
    }

    public function test_tarefa_invalida_volta_com_erros_e_reabre_o_modal(): void
    {
        $invalida = ['titulo' => '', 'status' => 'Inventado', 'responsavel_id' => 999];

        $this->from('/tarefas')
            ->post('/tarefas', $invalida)
            ->assertRedirect('/tarefas')
            ->assertSessionHasErrors(['titulo', 'status', 'responsavel_id']);
        $this->assertSame(0, Tarefa::count());

        $this->from('/tarefas')
            ->followingRedirects()
            ->post('/tarefas', $invalida)
            ->assertSee('data-reabrir', false)
            ->assertSee('O campo título é obrigatório.');
    }

    public function test_cria_edita_e_exclui_pessoa(): void
    {
        $this->post('/pessoas', ['nome' => 'Ciclano', 'email' => 'ciclano@exemplo.com', 'time' => 'Time B', 'papel' => 'Analista'])
            ->assertRedirect('/pessoas');
        $pessoa = Pessoa::sole();

        // Salvar sem trocar o e-mail não pode esbarrar na regra de e-mail único.
        $this->put("/pessoas/{$pessoa->id}", ['nome' => 'Ciclano da Silva', 'email' => 'ciclano@exemplo.com', 'time' => 'Time B', 'papel' => 'Gestor'])
            ->assertRedirect('/pessoas')
            ->assertSessionHasNoErrors();
        $this->assertSame('Ciclano da Silva', $pessoa->refresh()->nome);

        $this->delete("/pessoas/{$pessoa->id}")->assertRedirect('/pessoas');
        $this->assertSame(0, Pessoa::count());
    }

    public function test_email_de_pessoa_nao_pode_repetir(): void
    {
        $this->pessoa();

        $this->post('/pessoas', ['nome' => 'Outro', 'email' => 'fulano@exemplo.com', 'time' => 'Time A', 'papel' => 'Analista'])
            ->assertSessionHasErrors('email');
        $this->assertSame(1, Pessoa::count());
    }

    public function test_excluir_pessoa_deixa_a_tarefa_sem_responsavel(): void
    {
        $pessoa = $this->pessoa();
        $tarefa = Tarefa::create(['titulo' => 'Órfã', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2026-11-12']);

        $this->delete("/pessoas/{$pessoa->id}")->assertRedirect('/pessoas');

        $this->assertNull($tarefa->refresh()->responsavel_id);
        $this->get('/tarefas')->assertOk()->assertSee('Órfã');
    }

    public function test_salvar_sem_mudar_nada_nao_gera_evento(): void
    {
        $pessoa = $this->pessoa();
        $tarefa = Tarefa::create(['titulo' => 'Igual', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2026-11-12']);

        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Igual', 'status' => 'Aberta', 'responsavel_id' => (string) $pessoa->id])
            ->assertRedirect('/tarefas');

        $this->assertSame(0, $tarefa->mensagens()->count());
    }

    public function test_conversa_da_tarefa(): void
    {
        $pessoa = $this->pessoa();
        $tarefa = Tarefa::create(['titulo' => 'Com chat', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2026-11-12']);

        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertOk()->assertExactJson([]);

        $this->postJson("/tarefas/{$tarefa->id}/mensagens", ['texto' => 'Olá', 'autor_id' => $pessoa->id])
            ->assertCreated()
            ->assertJson(['tipo' => 'mensagem', 'texto' => 'Olá', 'autor' => 'Fulano', 'autor_id' => $pessoa->id]);

        $this->postJson("/tarefas/{$tarefa->id}/mensagens", ['texto' => '', 'autor_id' => 999])
            ->assertUnprocessable()
            ->assertJsonValidationErrors(['texto', 'autor_id']);

        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertOk()->assertJsonCount(1);
        $this->get('/tarefas')->assertSee('(1)');

        // Excluir o autor mantém a mensagem; excluir a tarefa leva a conversa junto.
        $this->delete("/pessoas/{$pessoa->id}");
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertJsonPath('0.autor', null)->assertJsonPath('0.texto', 'Olá');

        $this->delete("/tarefas/{$tarefa->id}");
        $this->assertSame(0, \App\Models\Mensagem::count());
    }
}
