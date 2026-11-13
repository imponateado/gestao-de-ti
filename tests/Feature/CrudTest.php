<?php

namespace Tests\Feature;

use App\Models\Mensagem;
use App\Models\Anexo;
use App\Models\Papel;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Tarefa;
use App\Models\Time;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Storage;
use Tests\TestCase;

class CrudTest extends TestCase
{
    use RefreshDatabase;

    private Pessoa $admin;

    protected function setUp(): void
    {
        parent::setUp();
        $this->admin = $this->entrarComo();
    }

    private function pessoa(array $dados = []): Pessoa
    {
        return Pessoa::create($dados + ['nome' => 'Fulano', 'email' => 'fulano@exemplo.com', 'papel' => 'Gestor']);
    }

    private function porEmail(string $email): Pessoa
    {
        return Pessoa::where('email', $email)->sole();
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

        // Criação e cada alteração viram linhas automáticas na conversa, em nome de quem fez.
        $eventos = $tarefa->mensagens()->orderBy('id')->get();
        $this->assertSame(
            ['Tarefa aberta.', 'Título: «Nova» → «Editada»', 'Status: Aberta → Concluída', 'Responsável: Fulano → ninguém'],
            $eventos->pluck('texto')->all(),
        );
        $this->assertSame([$this->admin->id], $eventos->pluck('autor_id')->unique()->all());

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

    public function test_salvar_sem_mudar_nada_nao_gera_evento(): void
    {
        $pessoa = $this->pessoa();
        $tarefa = Tarefa::create(['titulo' => 'Igual', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2026-11-12']);

        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Igual', 'status' => 'Aberta', 'responsavel_id' => (string) $pessoa->id])
            ->assertRedirect('/tarefas');

        $this->assertSame(0, $tarefa->mensagens()->count());
    }

    public function test_lista_de_tarefas_agrupa_por_status(): void
    {
        foreach (['Concluída', 'Pausada', 'Aberta', 'Em andamento', 'Aberta'] as $i => $status) {
            Tarefa::create(['titulo' => 'Tarefa '.($i + 1), 'status' => $status, 'abertura' => '2026-11-12']);
        }

        // Em andamento, depois abertas (a mais antiga primeiro), pausadas e concluídas.
        $this->get('/tarefas')->assertOk()
            ->assertSeeInOrder(['Tarefa 4', 'Tarefa 3', 'Tarefa 5', 'Tarefa 2', 'Tarefa 1']);
    }

    public function test_conversa_da_tarefa_e_assinada_por_quem_esta_logado(): void
    {
        $autor = $this->pessoa();
        $tarefa = Tarefa::create(['titulo' => 'Com chat', 'status' => 'Aberta', 'abertura' => '2026-11-12']);

        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertOk()->assertExactJson([]);

        // O autor vem do login: um autor_id enviado pelo formulário é ignorado.
        $this->actingAs($autor)
            ->postJson("/tarefas/{$tarefa->id}/mensagens", ['texto' => 'Olá', 'autor_id' => $this->admin->id])
            ->assertCreated()
            ->assertJson(['tipo' => 'mensagem', 'texto' => 'Olá', 'autor' => 'Fulano', 'autor_id' => $autor->id]);

        $this->postJson("/tarefas/{$tarefa->id}/mensagens", ['texto' => ''])
            ->assertUnprocessable()
            ->assertJsonValidationErrors(['texto']);

        // Excluir o autor mantém a mensagem; excluir a tarefa leva a conversa junto.
        $this->actingAs($this->admin)->delete("/pessoas/{$autor->id}")->assertRedirect('/pessoas');
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")
            ->assertJsonCount(1)->assertJsonPath('0.autor', null)->assertJsonPath('0.texto', 'Olá');

        $this->delete("/tarefas/{$tarefa->id}");
        $this->assertSame(0, Mensagem::count());
    }

    public function test_cria_edita_e_exclui_pessoa(): void
    {
        $this->post('/pessoas', ['nome' => 'Ciclano', 'email' => 'ciclano@exemplo.com', 'papel' => 'Analista', 'admin' => '0'])
            ->assertRedirect('/pessoas')->assertSessionHasNoErrors();
        $pessoa = $this->porEmail('ciclano@exemplo.com');
        $this->assertSame(Pessoa::ATIVA, $pessoa->situacao);
        $this->assertFalse($pessoa->admin);
        // Salvar sem trocar o e-mail não esbarra no e-mail único.
        $this->put("/pessoas/{$pessoa->id}", ['nome' => 'Ciclano da Silva', 'email' => 'ciclano@exemplo.com', 'papel' => 'Gestor', 'admin' => '1'])
            ->assertRedirect('/pessoas')->assertSessionHasNoErrors();
        $pessoa->refresh();
        $this->assertSame('Ciclano da Silva', $pessoa->nome);
        $this->assertTrue($pessoa->admin);

        $this->delete("/pessoas/{$pessoa->id}")->assertRedirect('/pessoas');
        $this->assertNull($pessoa->fresh());
    }

    public function test_email_de_pessoa_nao_pode_repetir(): void
    {
        $this->pessoa();

        $this->post('/pessoas', ['nome' => 'Outro', 'email' => 'fulano@exemplo.com', 'papel' => 'Analista'])
            ->assertSessionHasErrors('email');

        $this->assertSame(2, Pessoa::count()); // só o admin do teste e o Fulano
    }

    public function test_excluir_pessoa_deixa_a_tarefa_sem_responsavel(): void
    {
        $pessoa = $this->pessoa();
        $tarefa = Tarefa::create(['titulo' => 'Órfã', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id, 'abertura' => '2026-11-12']);

        $this->delete("/pessoas/{$pessoa->id}")->assertRedirect('/pessoas');

        $this->assertNull($tarefa->refresh()->responsavel_id);
        $this->get('/tarefas')->assertOk()->assertSee('Órfã');
    }

    public function test_pessoas_em_ordem_alfabetica_sem_ligar_para_acento_ou_maiuscula(): void
    {
        foreach (['Zeca', 'bruno', 'Álvaro', 'Carla'] as $i => $nome) {
            $this->pessoa(['nome' => $nome, 'email' => "p{$i}@exemplo.com"]);
        }

        $this->get('/pessoas')->assertOk()->assertSeeInOrder(['Álvaro', 'bruno', 'Carla', 'Zeca']);
        // A mesma ordem vale para a lista de responsável nas tarefas.
        $this->get('/tarefas')->assertOk()->assertSeeInOrder(['Álvaro', 'bruno', 'Carla', 'Zeca']);
    }

    public function test_solicitacao_de_adicao_fica_pendente_ate_ser_aprovada(): void
    {
        $dados = ['nome' => 'Nova Pessoa', 'email' => 'nova@exemplo.com', 'papel' => 'Analista'];

        // Mesmo pedindo admin, quem entra por solicitação nunca vira administrador.
        $this->post('/pessoas', $dados + ['solicitacao' => '1', 'admin' => '1'])->assertRedirect('/pessoas');
        $pessoa = $this->porEmail('nova@exemplo.com');
        $this->assertSame(Pessoa::PENDENTE, $pessoa->situacao);
        $this->assertFalse($pessoa->admin);

        // Pendente aparece na tela de pessoas, mas não pode ser responsável por tarefa.
        $this->get('/pessoas')->assertOk()->assertSee('Nova Pessoa')->assertSee('1 solicitação pendente');
        $this->get('/tarefas')->assertOk()->assertDontSee('Nova Pessoa');
        $this->post('/tarefas', ['titulo' => 'X', 'status' => 'Aberta', 'responsavel_id' => $pessoa->id])
            ->assertSessionHasErrors('responsavel_id');

        $this->post("/pessoas/{$pessoa->id}/aprovar")->assertRedirect('/pessoas');
        $this->assertSame(Pessoa::ATIVA, $pessoa->refresh()->situacao);
        $this->get('/tarefas')->assertSee('Nova Pessoa');

        // Aprovar de novo quem já é ativa não existe.
        $this->post("/pessoas/{$pessoa->id}/aprovar")->assertNotFound();
    }

    public function test_recusar_solicitacao_apaga_o_registro(): void
    {
        $this->post('/pessoas', ['nome' => 'Recusada', 'email' => 'r@exemplo.com', 'papel' => 'Analista', 'solicitacao' => '1']);
        $pessoa = $this->porEmail('r@exemplo.com');

        $this->followingRedirects()->delete("/pessoas/{$pessoa->id}")->assertSee('Solicitação recusada.');
        $this->assertNull($pessoa->fresh());
    }

    public function test_papeis_sao_cadastrados_em_configuracoes(): void
    {
        $this->get('/configuracoes')->assertRedirect('/configuracoes/aparencia');
        $this->get('/configuracoes/papeis')->assertRedirect('/papeis');
        $this->get('/papeis')->assertOk()->assertSeeInOrder(['Analista', 'Gestor']);

        $this->post('/papeis', ['nome' => ' Estagiário '])->assertRedirect('/papeis');
        $papel = Papel::where('nome', 'Estagiário')->sole();
        $this->post('/papeis', ['nome' => 'Estagiário'])->assertSessionHasErrors('nome');

        // O papel novo vale para pessoas; um papel que não existe, não.
        $this->get('/pessoas')->assertSee('Estagiário');
        $dados = ['nome' => 'Ana', 'email' => 'ana@exemplo.com'];
        $this->post('/pessoas', $dados + ['papel' => 'Inventado'])->assertSessionHasErrors('papel');
        $this->post('/pessoas', $dados + ['papel' => 'Estagiário'])->assertSessionHasNoErrors();
        $ana = $this->porEmail('ana@exemplo.com');

        // Renomear acompanha quem usa; excluir em uso é barrado.
        $this->put("/papeis/{$papel->id}", ['nome' => 'Trainee'])->assertSessionHasNoErrors();
        $this->assertSame('Trainee', $ana->refresh()->papel);

        $this->followingRedirects()->delete("/papeis/{$papel->id}")->assertSee('1 pessoa tem esse papel');
        $this->assertNotNull($papel->fresh());

        $ana->delete();
        $this->delete("/papeis/{$papel->id}")->assertRedirect('/papeis');
        $this->assertNull($papel->fresh());
    }

    public function test_times_sao_um_crud_e_uma_pessoa_pode_estar_em_varios(): void
    {
        $this->get('/times')->assertOk()->assertSee('Nenhum time cadastrado');

        $this->post('/times', ['nome' => ' Suporte '])->assertRedirect('/times');
        $this->post('/times', ['nome' => 'Infra'])->assertRedirect('/times');
        $this->post('/times', ['nome' => 'Suporte'])->assertSessionHasErrors('nome');
        $suporte = Time::where('nome', 'Suporte')->sole();
        $infra = Time::where('nome', 'Infra')->sole();
        $this->get('/times')->assertSeeInOrder(['Infra', 'Suporte']);

        // Vários times, nenhum time, e um time que não existe.
        $dados = ['nome' => 'Ana', 'email' => 'ana@exemplo.com', 'papel' => 'Analista'];
        $this->post('/pessoas', $dados + ['times' => [999]])->assertSessionHasErrors('times.0');
        $this->post('/pessoas', $dados + ['times' => [$suporte->id, $infra->id]])->assertSessionHasNoErrors();
        $ana = $this->porEmail('ana@exemplo.com');
        $this->assertSame(['Infra', 'Suporte'], $ana->times->pluck('nome')->all());
        $this->get('/pessoas')->assertSee('Infra, Suporte');

        $this->put("/pessoas/{$ana->id}", $dados + ['times' => [$infra->id]])->assertSessionHasNoErrors();
        $this->assertSame(['Infra'], $ana->refresh()->times->pluck('nome')->all());
        $this->put("/pessoas/{$ana->id}", $dados)->assertSessionHasNoErrors();
        $this->assertCount(0, $ana->refresh()->times);

        // Renomear vale para quem está no time; excluir tira o time das pessoas, sem apagá-las.
        $ana->times()->sync([$infra->id]);
        $this->put("/times/{$infra->id}", ['nome' => 'Infraestrutura'])->assertRedirect('/times');
        $this->assertSame(['Infraestrutura'], $ana->refresh()->times->pluck('nome')->all());
        $this->delete("/times/{$infra->id}")->assertRedirect('/times');
        $this->assertNull($infra->fresh());
        $this->assertCount(0, $ana->refresh()->times);

        // Quem não é administrador vê a lista, mas não mexe nela.
        $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@teste.com', 'admin' => false]);
        $this->get('/times')->assertOk()->assertSee('Suporte')->assertDontSee('Adicionar time');
        $this->post('/times', ['nome' => 'Outro'])->assertForbidden();
        $this->put("/times/{$suporte->id}", ['nome' => 'Outro'])->assertForbidden();
        $this->delete("/times/{$suporte->id}")->assertForbidden();
    }

    public function test_projetos_sao_um_crud_e_uma_pessoa_pode_estar_em_varios(): void
    {
        $this->get('/projetos')->assertOk()->assertSee('Nenhum projeto cadastrado');

        $this->post('/projetos', ['nome' => ' Portal '])->assertRedirect('/projetos');
        $this->post('/projetos', ['nome' => 'Migração'])->assertRedirect('/projetos');
        $this->post('/projetos', ['nome' => 'Portal'])->assertSessionHasErrors('nome');
        $portal = Projeto::where('nome', 'Portal')->sole();
        $migracao = Projeto::where('nome', 'Migração')->sole();
        $this->get('/projetos')->assertSeeInOrder(['Migração', 'Portal']);

        // Vários projetos, nenhum projeto, e um projeto que não existe.
        $dados = ['nome' => 'Ana', 'email' => 'ana@exemplo.com', 'papel' => 'Analista'];
        $this->post('/pessoas', $dados + ['projetos' => [999]])->assertSessionHasErrors('projetos.0');
        $this->post('/pessoas', $dados + ['projetos' => [$portal->id, $migracao->id]])->assertSessionHasNoErrors();
        $ana = $this->porEmail('ana@exemplo.com');
        $this->assertSame(['Migração', 'Portal'], $ana->projetos->pluck('nome')->all());
        $this->get('/pessoas')->assertSee('Migração, Portal');

        $this->put("/pessoas/{$ana->id}", $dados + ['projetos' => [$migracao->id]])->assertSessionHasNoErrors();
        $this->assertSame(['Migração'], $ana->refresh()->projetos->pluck('nome')->all());
        $this->put("/pessoas/{$ana->id}", $dados)->assertSessionHasNoErrors();
        $this->assertCount(0, $ana->refresh()->projetos);

        // Renomear vale para quem está no projeto; excluir tira o projeto das pessoas, sem apagá-las.
        $ana->projetos()->sync([$migracao->id]);
        $this->put("/projetos/{$migracao->id}", ['nome' => 'Migração de dados'])->assertRedirect('/projetos');
        $this->assertSame(['Migração de dados'], $ana->refresh()->projetos->pluck('nome')->all());
        $this->delete("/projetos/{$migracao->id}")->assertRedirect('/projetos');
        $this->assertNull($migracao->fresh());
        $this->assertCount(0, $ana->refresh()->projetos);

        // Quem não é administrador vê a lista, mas não mexe nela.
        $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@teste.com', 'admin' => false]);
        $this->get('/projetos')->assertOk()->assertSee('Portal')->assertDontSee('Adicionar projeto');
        $this->post('/projetos', ['nome' => 'Outro'])->assertForbidden();
        $this->put("/projetos/{$portal->id}", ['nome' => 'Outro'])->assertForbidden();
        $this->delete("/projetos/{$portal->id}")->assertForbidden();
    }

    public function test_tarefa_pode_ter_projeto_e_as_listas_trazem_a_barra_de_filtros(): void
    {
        $portal = Projeto::create(['nome' => 'Portal']);
        $suporte = Time::create(['nome' => 'Suporte']);
        $this->porEmail('admin@teste.com')->projetos()->sync([$portal->id]);
        $this->porEmail('admin@teste.com')->times()->sync([$suporte->id]);

        $this->post('/tarefas', ['titulo' => 'Com projeto', 'status' => 'Aberta', 'projeto_id' => 999])->assertSessionHasErrors('projeto_id');
        $this->post('/tarefas', ['titulo' => 'Com projeto', 'status' => 'Aberta', 'projeto_id' => $portal->id])->assertSessionHasNoErrors();
        $tarefa = Tarefa::sole();
        $this->assertSame('Portal', $tarefa->projeto->nome);

        // A barra de filtros vem em toda lista; a coluna que começa escolhida e os valores vêm da tabela.
        $this->get('/tarefas')->assertOk()
            ->assertSee('data-coluna-padrao="Status"', false)
            ->assertSee('data-abas="Em andamento|Aberta|Pausada|Concluída"', false)
            ->assertSee('data-valores="Aberta"', false);
        $this->get('/pessoas')->assertOk()
            ->assertSee('data-coluna-padrao="Times"', false)
            ->assertSee('data-valores="Suporte"', false)
            ->assertSee('data-valores="Portal"', false)
            ->assertSee('data-valores="Gestor|Admin"', false);
        foreach (['/times', '/projetos', '/papeis', '/configuracoes/passkeys'] as $tela) {
            $this->get($tela)->assertOk()->assertSee('data-filtros', false);
        }

        // Tirar o projeto fica registrado na conversa; excluir o projeto não apaga a tarefa.
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Com projeto', 'status' => 'Aberta', 'projeto_id' => ''])->assertSessionHasNoErrors();
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertJsonFragment(['texto' => 'Projeto: Portal → nenhum']);
        $tarefa->update(['projeto_id' => $portal->id]);
        $this->delete("/projetos/{$portal->id}")->assertRedirect('/projetos');
        $this->assertNull($tarefa->refresh()->projeto_id);
    }

    public function test_tarefa_com_prazo_vencido_aparece_como_atrasada(): void
    {
        $hoje = today()->format('Y-m-d');
        $ontem = today()->subDay()->format('Y-m-d');

        $this->post('/tarefas', ['titulo' => 'Vence hoje', 'status' => 'Aberta', 'prazo' => $hoje])->assertSessionHasNoErrors();
        $this->post('/tarefas', ['titulo' => 'Sem prazo', 'status' => 'Aberta', 'prazo' => ''])->assertSessionHasNoErrors();
        $this->post('/tarefas', ['titulo' => 'Prazo torto', 'status' => 'Aberta', 'prazo' => 'amanhã'])->assertSessionHasErrors('prazo');

        $tarefa = Tarefa::where('titulo', 'Vence hoje')->sole();
        $this->assertFalse($tarefa->atrasada()); // o dia do prazo ainda conta como em dia
        $this->assertNull(Tarefa::where('titulo', 'Sem prazo')->sole()->prazo);
        $this->get('/tarefas')->assertOk()->assertSee(today()->format('d/m/Y'))->assertDontSee('status atrasada', false);

        // Mudar o prazo para ontem deixa atrasada e fica registrado na conversa.
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Vence hoje', 'status' => 'Aberta', 'prazo' => $ontem])->assertSessionHasNoErrors();
        $this->assertTrue($tarefa->refresh()->atrasada());
        $this->get('/tarefas')->assertSee('status atrasada', false);
        $this->assertSame(
            'Prazo: '.today()->format('d/m/Y').' → '.today()->subDay()->format('d/m/Y'),
            $tarefa->mensagens()->latest('id')->first()->texto,
        );

        // A data passa sozinha: quem vencia hoje fica atrasada amanhã.
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Vence hoje', 'status' => 'Aberta', 'prazo' => $hoje]);
        $this->assertFalse($tarefa->refresh()->atrasada());
        $this->travel(1)->days();
        $this->assertTrue($tarefa->refresh()->atrasada());

        // Concluída nunca é atrasada, e tirar o prazo também tira a etiqueta.
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Vence hoje', 'status' => 'Concluída', 'prazo' => $hoje]);
        $this->assertFalse($tarefa->refresh()->atrasada());
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Vence hoje', 'status' => 'Aberta', 'prazo' => '']);
        $this->assertNull($tarefa->refresh()->prazo);
        $this->get('/tarefas')->assertDontSee('status atrasada', false);
    }
}
