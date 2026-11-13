<?php

namespace Tests\Feature;

use App\Models\Pessoa;
use App\Models\Tarefa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Facades\Hash;
use Tests\TestCase;

class AutenticacaoTest extends TestCase
{
    use RefreshDatabase;

    private function pessoa(array $dados = []): Pessoa
    {
        return Pessoa::create($dados + ['nome' => 'Fulano', 'email' => 'fulano@exemplo.com', 'senha' => 'senha1234', 'time' => 'Time A', 'papel' => 'Analista']);
    }

    public function test_sem_login_tudo_leva_para_a_tela_de_entrar(): void
    {
        foreach (['/', '/tarefas', '/pessoas', '/configuracoes', '/configuracoes/papeis', '/configuracoes/aparencia'] as $caminho) {
            $this->get($caminho)->assertRedirect('/entrar');
        }
        $this->post('/tarefas', ['titulo' => 'X', 'status' => 'Aberta'])->assertRedirect('/entrar');
        $this->getJson('/tarefas/1/mensagens')->assertUnauthorized();
        $this->assertSame(0, Tarefa::count());

        $this->get('/entrar')->assertOk()->assertSee('Pedir acesso');
    }

    public function test_entra_com_email_e_senha_e_sai(): void
    {
        $pessoa = $this->pessoa();

        $this->from('/entrar')->post('/entrar', ['email' => 'fulano@exemplo.com', 'senha' => 'errada'])
            ->assertRedirect('/entrar')->assertSessionHasErrors(['email' => 'E-mail ou senha incorretos.']);
        $this->assertGuest();

        $this->post('/entrar', ['email' => 'fulano@exemplo.com', 'senha' => 'senha1234'])->assertRedirect('/tarefas');
        $this->assertAuthenticatedAs($pessoa);
        $this->get('/tarefas')->assertOk()->assertSee('Fulano')->assertSee('Sair');
        $this->get('/entrar')->assertRedirect('/tarefas');

        $this->post('/sair')->assertRedirect('/entrar');
        $this->assertGuest();
    }

    public function test_pedido_de_acesso_so_entra_depois_de_aprovado(): void
    {
        $pedido = ['nome' => 'Nova', 'email' => 'nova@exemplo.com', 'time' => 'Time B', 'papel' => 'Analista', 'senha' => 'senha1234', 'senha_confirmation' => 'senha1234'];

        $this->post('/pedir-acesso', ['senha_confirmation' => 'outra-coisa'] + $pedido)->assertSessionHasErrors('senha');
        $this->post('/pedir-acesso', $pedido + ['admin' => '1'])->assertRedirect('/entrar');

        $pessoa = Pessoa::sole();
        $this->assertSame(Pessoa::PENDENTE, $pessoa->situacao);
        $this->assertFalse($pessoa->admin);
        $this->assertTrue(Hash::check('senha1234', $pessoa->senha));

        $this->post('/entrar', ['email' => 'nova@exemplo.com', 'senha' => 'senha1234'])
            ->assertSessionHasErrors(['email' => 'Seu pedido de acesso ainda aguarda a aprovação de um administrador.']);
        $this->assertGuest();

        $pessoa->update(['situacao' => Pessoa::ATIVA]);
        $this->post('/entrar', ['email' => 'nova@exemplo.com', 'senha' => 'senha1234'])->assertRedirect('/tarefas');
        $this->assertAuthenticatedAs($pessoa);
    }

    public function test_quem_nao_e_administrador_nao_administra(): void
    {
        $comum = $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@exemplo.com', 'admin' => false]);
        $outra = $this->pessoa();
        $pendente = $this->pessoa(['nome' => 'Pendente', 'email' => 'pendente@exemplo.com', 'situacao' => Pessoa::PENDENTE]);

        // Vê pessoas, mas sem os botões de administrador, e não vê a sub-aba Papel.
        $this->get('/pessoas')->assertOk()->assertSee('Solicitar adição de pessoa')
            ->assertDontSee('+ Nova pessoa')->assertDontSee('Aprovar')->assertDontSee('Excluir');
        $this->get('/configuracoes')->assertRedirect('/configuracoes/aparencia');
        $this->get('/configuracoes/aparencia')->assertOk()->assertDontSee('Papel');

        $this->get('/configuracoes/papeis')->assertForbidden();
        $this->post('/configuracoes/papeis', ['nome' => 'Chefe'])->assertForbidden();
        $this->put("/pessoas/{$outra->id}", ['nome' => 'Hackeado', 'email' => $outra->email, 'time' => 'T', 'papel' => 'Analista'])->assertForbidden();
        $this->delete("/pessoas/{$outra->id}")->assertForbidden();
        $this->post("/pessoas/{$pendente->id}/aprovar")->assertForbidden();
        $this->assertSame(Pessoa::PENDENTE, $pendente->fresh()->situacao);

        // Tentar criar direto vira solicitação, e sem poder de administrador.
        $this->post('/pessoas', ['nome' => 'Amiga', 'email' => 'amiga@exemplo.com', 'senha' => 'senha1234', 'time' => 'T', 'papel' => 'Analista', 'admin' => '1'])
            ->assertRedirect('/pessoas');
        $amiga = Pessoa::where('email', 'amiga@exemplo.com')->sole();
        $this->assertSame(Pessoa::PENDENTE, $amiga->situacao);
        $this->assertFalse($amiga->admin);

        // O dia a dia continua liberado: tarefas e conversa.
        $this->post('/tarefas', ['titulo' => 'Do comum', 'status' => 'Aberta', 'responsavel_id' => $comum->id])->assertRedirect('/tarefas');
        $this->postJson('/tarefas/'.Tarefa::sole()->id.'/mensagens', ['texto' => 'Oi'])->assertCreated()->assertJsonPath('autor', 'Comum');
    }

    public function test_administrador_nao_se_exclui_nem_se_rebaixa(): void
    {
        $admin = $this->entrarComo();

        $this->followingRedirects()->delete("/pessoas/{$admin->id}")->assertSee('Você não pode excluir a si mesmo.');
        $this->put("/pessoas/{$admin->id}", ['nome' => $admin->nome, 'email' => $admin->email, 'time' => 'T', 'papel' => 'Gestor', 'admin' => '0'])
            ->assertSessionHasErrors('admin');

        $this->assertTrue($admin->fresh()->admin);
    }

    public function test_cada_pessoa_escolhe_a_propria_paleta(): void
    {
        $eu = $this->entrarComo();
        $outra = $this->pessoa();

        $this->get('/configuracoes/aparencia')->assertOk()
            ->assertSeeInOrder(['Branco no preto', 'Verde no preto', 'Amarelo no preto', 'Vermelho no preto', 'Automática']);
        $this->get('/tarefas')->assertDontSee('data-paleta="verde-preto"', false);

        $this->put('/configuracoes/aparencia', ['paleta' => 'rosa-choque'])->assertSessionHasErrors('paleta');
        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto'])->assertRedirect('/configuracoes/aparencia');
        $this->assertSame('verde-preto', $eu->fresh()->paleta);
        $this->assertNull($outra->fresh()->paleta);
        $this->get('/tarefas')->assertSee('data-paleta="verde-preto"', false);

        // Voltar para a automática limpa a escolha.
        $this->put('/configuracoes/aparencia', ['paleta' => ''])->assertSessionHasNoErrors();
        $this->assertNull($eu->fresh()->paleta);
    }

    public function test_comando_cria_e_promove_administrador(): void
    {
        $this->artisan('gsti:admin', ['email' => 'chefe@exemplo.com', '--nome' => 'Chefe', '--senha' => 'senha-forte'])->assertExitCode(0);
        $chefe = Pessoa::sole();
        $this->assertTrue($chefe->admin);
        $this->assertSame(Pessoa::ATIVA, $chefe->situacao);
        $this->post('/entrar', ['email' => 'chefe@exemplo.com', 'senha' => 'senha-forte'])->assertRedirect('/tarefas');

        // Pessoa existente (até pendente) é promovida e ganha a senha nova.
        $pendente = $this->pessoa(['situacao' => Pessoa::PENDENTE]);
        $this->artisan('gsti:admin', ['email' => $pendente->email, '--senha' => 'outra-senha-1'])->assertExitCode(0);
        $pendente->refresh();
        $this->assertTrue($pendente->admin);
        $this->assertSame(Pessoa::ATIVA, $pendente->situacao);
        $this->assertTrue(Hash::check('outra-senha-1', $pendente->senha));

        $this->artisan('gsti:admin', ['email' => 'x@exemplo.com', '--nome' => 'X', '--senha' => 'curta'])->assertExitCode(1);
    }

    public function test_passkeys_tela_e_rotas_do_pacote(): void
    {
        // Sem login: dá para pedir o desafio de entrada, mas não o de cadastro.
        $this->get('/entrar')->assertSee('Entrar com passkey');
        $this->getJson('/passkeys/login/options')->assertOk()->assertJsonStructure(['options' => ['challenge', 'rpId']]);
        $this->getJson('/user/passkeys/options')->assertUnauthorized();
        $this->get('/configuracoes/passkeys')->assertRedirect('/entrar');

        $eu = $this->entrarComo();
        $this->get('/configuracoes/passkeys')->assertOk()->assertSee('Nenhuma passkey cadastrada');

        // O desafio de cadastro sai em nome da pessoa logada, sem pedir a senha de novo.
        $this->getJson('/user/passkeys/options')->assertOk()
            ->assertJsonPath('options.user.name', $eu->email)
            ->assertJsonPath('options.user.displayName', $eu->nome)
            ->assertJsonPath('options.rp.id', 'localhost');

        // Credencial inventada não cadastra nada.
        $this->postJson('/user/passkeys', ['name' => 'Falsa', 'credential' => ['id' => 'x', 'rawId' => 'x', 'type' => 'public-key', 'response' => ['a' => 'b']]])
            ->assertUnprocessable();
        $this->assertSame(0, $eu->passkeys()->count());

        // Uma passkey só pode ser excluída pelo dono.
        $passkey = $eu->passkeys()->create(['name' => 'Notebook', 'credential_id' => 'abc', 'credential' => []]);
        $this->get('/configuracoes/passkeys')->assertSee('Notebook');
        $outra = $this->pessoa();
        $this->actingAs($outra)->delete("/user/passkeys/{$passkey->id}")->assertForbidden();
        $this->actingAs($eu)->delete("/user/passkeys/{$passkey->id}")->assertRedirect();
        $this->assertSame(0, $eu->passkeys()->count());
    }
}
