<?php

namespace Tests\Feature;

use App\Models\Aparencia;
use App\Models\Pessoa;
use App\Models\Tarefa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Facades\Schema;
use Tests\TestCase;

/**
 * O login é só por passkey. A cerimônia do WebAuthn em si (navegador + aparelho) não cabe
 * num teste de PHP; aqui ficam as regras em volta dela: quem pode o quê, links de acesso etc.
 */
class AutenticacaoTest extends TestCase
{
    public function test_endereco_das_passkeys_segue_o_endereco_extra_permitido(): void
    {
        config(['passkeys.enderecos_extras' => ['https://*.tunel.test']]);
        $padrao = config('passkeys.relying_party_id');

        $this->get('https://abc.tunel.test/entrar')->assertOk();
        $this->assertSame('abc.tunel.test', config('passkeys.relying_party_id'));
        $this->assertSame(['https://abc.tunel.test'], config('passkeys.allowed_origins'));

        // Endereço fora da lista (ou http no lugar de https) não muda nada.
        config(['passkeys.relying_party_id' => $padrao]);
        $this->get('https://outro.test/entrar')->assertOk();
        $this->get('http://abc.tunel.test/entrar')->assertOk();
        $this->assertSame($padrao, config('passkeys.relying_party_id'));
    }

    use RefreshDatabase;

    private function pessoa(array $dados = []): Pessoa
    {
        return Pessoa::create($dados + ['nome' => 'Fulano', 'email' => 'fulano@exemplo.com', 'papel' => 'Analista']);
    }

    /** Separa /acesso/{pessoa}/{codigo} de uma URL de link de acesso. */
    private function caminho(string $url): string
    {
        return parse_url($url, PHP_URL_PATH);
    }

    public function test_sem_login_tudo_leva_para_a_tela_de_entrar(): void
    {
        foreach (['/', '/tarefas', '/pessoas', '/configuracoes', '/papeis', '/configuracoes/aparencia', '/configuracoes/passkeys'] as $caminho) {
            $this->get($caminho)->assertRedirect('/entrar');
        }
        $this->post('/tarefas', ['titulo' => 'X', 'status' => 'Aberta'])->assertRedirect('/entrar');
        $this->getJson('/tarefas/1/mensagens')->assertUnauthorized();
        $this->assertSame(0, Tarefa::count());
    }

    public function test_nao_existe_login_por_senha(): void
    {
        $this->assertFalse(Schema::hasColumn('pessoas', 'senha'));

        $this->get('/entrar')->assertOk()
            ->assertSee('Entrar com passkey')->assertSee('Pedir acesso')
            ->assertDontSee('type="password"', false);
        $this->post('/entrar', ['email' => 'fulano@exemplo.com', 'senha' => 'qualquer'])->assertStatus(405);
        $this->assertGuest();

        // O desafio para entrar com passkey está disponível sem login.
        $this->getJson('/passkeys/login/options')->assertOk()->assertJsonStructure(['options' => ['challenge', 'rpId']]);
    }

    public function test_sair_encerra_a_sessao(): void
    {
        $this->entrarComo();
        $this->get('/tarefas')->assertOk()->assertSee('Admin de Teste')->assertSee('Sair');
        $this->get('/entrar')->assertRedirect('/tarefas');

        $this->post('/sair')->assertRedirect('/entrar');
        $this->assertGuest();
    }

    public function test_pedido_de_acesso_cria_pendente_e_leva_ao_cadastro_da_passkey(): void
    {
        $resposta = $this->post('/pedir-acesso', ['nome' => 'Nova', 'email' => 'nova@exemplo.com', 'papel' => 'Analista', 'admin' => '1']);

        $pessoa = Pessoa::sole();
        $this->assertSame(Pessoa::PENDENTE, $pessoa->situacao);
        $this->assertFalse($pessoa->admin);

        // Vai direto para o link de acesso dela, onde cadastra a passkey.
        $link = $this->caminho($resposta->headers->get('Location'));
        $this->assertStringStartsWith("/acesso/{$pessoa->id}/", $link);
        $this->get($link)->assertOk()->assertSee('Cadastrar passkey')->assertSee('Nova');
        $this->getJson("{$link}/opcoes")->assertOk()
            ->assertJsonPath('options.user.name', 'nova@exemplo.com')
            ->assertJsonPath('options.user.displayName', 'Nova')
            ->assertJsonPath('options.rp.id', 'localhost');

        $this->post('/pedir-acesso', ['nome' => 'Outra', 'email' => 'nova@exemplo.com', 'papel' => 'Analista'])
            ->assertSessionHasErrors('email');
    }

    public function test_link_de_acesso_e_de_uso_unico_expira_e_e_substituido(): void
    {
        $pessoa = $this->pessoa();

        // Sem link gerado, nada abre; o banco guarda só o hash do código.
        $this->get("/acesso/{$pessoa->id}/qualquer-coisa")->assertStatus(410)->assertSee('Link de acesso inválido');

        $primeiro = $this->caminho($pessoa->gerarConvite());
        $codigo = basename($primeiro);
        $this->assertNotSame($codigo, $pessoa->fresh()->convite_hash);
        $this->get($primeiro)->assertOk();

        // Código errado ou de outra pessoa não vale.
        $outra = $this->pessoa(['email' => 'outra@exemplo.com']);
        $this->get("/acesso/{$pessoa->id}/errado")->assertStatus(410);
        $this->get("/acesso/{$outra->id}/{$codigo}")->assertStatus(410);

        // Credencial inventada não cadastra passkey nem gasta o link.
        $this->getJson("{$primeiro}/opcoes")->assertOk();
        $this->postJson($primeiro, ['name' => 'Falsa', 'credential' => ['id' => 'x', 'rawId' => 'x', 'type' => 'public-key', 'response' => ['a' => 'b']]])
            ->assertUnprocessable();
        $this->assertSame(0, $pessoa->passkeys()->count());
        $this->assertGuest();
        $this->get($primeiro)->assertOk();

        // Gerar outro invalida o anterior.
        $segundo = $this->caminho($pessoa->gerarConvite());
        $this->get($primeiro)->assertStatus(410);
        $this->get($segundo)->assertOk();

        // Depois de usado (ou vencido), acabou.
        $this->travel(Pessoa::HORAS_DO_CONVITE + 1)->hours();
        $this->get($segundo)->assertStatus(410);
        $this->getJson("{$segundo}/opcoes")->assertStatus(410);

        $this->travelBack();
        $terceiro = $this->caminho($pessoa->gerarConvite());
        $pessoa->encerrarConvite();
        $this->get($terceiro)->assertStatus(410);
    }

    public function test_link_de_acesso_entra_sem_passkey_uma_vez_e_so_para_quem_esta_ativo(): void
    {
        $pendente = $this->pessoa(['email' => 'pendente@exemplo.com', 'situacao' => Pessoa::PENDENTE]);
        $link = $this->caminho($pendente->gerarConvite());
        $this->post("{$link}/entrar")->assertRedirect('/entrar');
        $this->assertGuest();
        $this->get($link)->assertOk(); // não gastou o link

        $pessoa = $this->pessoa();
        $link = $this->caminho($pessoa->gerarConvite());
        $this->get($link)->assertSee('Entrar sem passkey');
        $this->post("{$link}/entrar")->assertRedirect('/');
        $this->assertAuthenticatedAs($pessoa);
        $this->assertSame(0, $pessoa->passkeys()->count());

        $this->post('/sair');
        $this->post("{$link}/entrar")->assertStatus(410);
        $this->assertGuest();
    }

    public function test_administrador_gera_link_ao_criar_aprovar_e_sob_demanda(): void
    {
        $this->entrarComo();

        // Criar direto já mostra o link da pessoa nova.
        $this->followingRedirects()
            ->post('/pessoas', ['nome' => 'Ciclano', 'email' => 'ciclano@exemplo.com', 'papel' => 'Analista'])
            ->assertSee('Link de acesso de')->assertSee('/acesso/'.Pessoa::where('email', 'ciclano@exemplo.com')->sole()->id.'/');

        // Aprovar quem não tem passkey também; quem já tem, não precisa.
        $semPasskey = $this->pessoa(['situacao' => Pessoa::PENDENTE]);
        $this->post("/pessoas/{$semPasskey->id}/aprovar")->assertSessionHas('convite');

        $comPasskey = $this->pessoa(['email' => 'com@exemplo.com', 'situacao' => Pessoa::PENDENTE]);
        $comPasskey->passkeys()->create(['name' => 'Celular', 'credential_id' => 'abc', 'credential' => []]);
        $this->post("/pessoas/{$comPasskey->id}/aprovar")->assertSessionMissing('convite');

        // Sob demanda (aparelho perdido): o link gerado funciona.
        $resposta = $this->post("/pessoas/{$comPasskey->id}/convite")->assertRedirect('/pessoas');
        $link = $this->caminho($resposta->getSession()->get('convite')['url']);
        auth()->logout();
        $this->get($link)->assertOk()->assertSee('Cadastrar passkey');
    }

    public function test_quem_nao_e_administrador_nao_administra(): void
    {
        $comum = $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@exemplo.com', 'admin' => false]);
        $outra = $this->pessoa();
        $pendente = $this->pessoa(['nome' => 'Pendente', 'email' => 'pendente@exemplo.com', 'situacao' => Pessoa::PENDENTE]);

        // Vê pessoas, mas sem os botões de administrador, e vê os papéis sem poder mexer neles.
        $this->get('/pessoas')->assertOk()->assertSee('Solicitar adição de pessoa')
            ->assertDontSee('+ Nova pessoa')->assertDontSee('Aprovar')->assertDontSee('Excluir')->assertDontSee('Link de acesso');
        $this->get('/configuracoes')->assertRedirect('/configuracoes/aparencia');
        $this->get('/configuracoes/aparencia')->assertOk();

        $this->get('/papeis')->assertOk()->assertSee('Analista')->assertDontSee('Adicionar papel');
        $this->post('/papeis', ['nome' => 'Chefe'])->assertForbidden();
        $this->put("/pessoas/{$outra->id}", ['nome' => 'Hackeado', 'email' => $outra->email, 'papel' => 'Analista'])->assertForbidden();
        $this->delete("/pessoas/{$outra->id}")->assertForbidden();
        $this->post("/pessoas/{$pendente->id}/aprovar")->assertForbidden();
        $this->post("/pessoas/{$outra->id}/convite")->assertForbidden();
        $this->assertSame(Pessoa::PENDENTE, $pendente->fresh()->situacao);
        $this->assertNull($outra->fresh()->convite_hash);

        // Tentar criar direto vira solicitação, sem poder de administrador e sem link de acesso.
        $this->post('/pessoas', ['nome' => 'Amiga', 'email' => 'amiga@exemplo.com', 'papel' => 'Analista', 'admin' => '1'])
            ->assertRedirect('/pessoas')->assertSessionMissing('convite');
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
        $this->put("/pessoas/{$admin->id}", ['nome' => $admin->nome, 'email' => $admin->email, 'papel' => 'Gestor', 'admin' => '0'])
            ->assertSessionHasErrors('admin');

        $this->assertTrue($admin->fresh()->admin);
    }

    public function test_cada_pessoa_escolhe_a_propria_paleta(): void
    {
        $eu = $this->entrarComo();
        $outra = $this->pessoa();

        $this->get('/configuracoes/aparencia')->assertOk()
            ->assertSeeInOrder(['Branco no preto', 'Verde no preto', 'Amarelo no preto', 'Vermelho no preto', 'Preto no branco', 'Verde no branco', 'Amarelo no branco', 'Vermelho no branco', 'Automática']);
        $this->get('/tarefas')->assertDontSee('data-paleta="verde-preto"', false);

        $this->put('/configuracoes/aparencia', ['paleta' => 'rosa-choque'])->assertSessionHasErrors('paleta');
        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto'])->assertRedirect('/configuracoes/aparencia');
        $this->assertSame('verde-preto', $eu->fresh()->paleta);
        $this->assertNull($outra->fresh()->paleta);
        $this->get('/tarefas')->assertSee('data-paleta="verde-preto"', false);

        // As claras ("X no branco") também valem.
        $this->put('/configuracoes/aparencia', ['paleta' => 'amarelo-branco'])->assertSessionHasNoErrors();
        $this->get('/tarefas')->assertSee('data-paleta="amarelo-branco"', false);
        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto']);

        // Voltar para a automática limpa a escolha.
        $this->put('/configuracoes/aparencia', ['paleta' => ''])->assertSessionHasNoErrors();
        $this->assertNull($eu->fresh()->paleta);
    }

    public function test_estilo_vem_do_sistema_ate_a_pessoa_escolher(): void
    {
        config(['gsti.estilo' => 'devboard']);
        $this->get('/entrar')->assertOk()->assertSee('data-estilo="devboard"', false)->assertSee('css/devboard.css', false);

        $eu = $this->entrarComo();
        $this->get('/tarefas')->assertSee('data-estilo="devboard"', false)->assertSee('fonts.googleapis.com', false);
        $this->get('/configuracoes/aparencia')->assertOk()->assertSeeInOrder(['Estilo', 'DevBoard', 'Clássico', 'Aparências fixas']);

        $this->put('/configuracoes/aparencia', ['estilo' => 'neon'])->assertSessionHasErrors('estilo');
        $this->put('/configuracoes/aparencia', ['estilo' => 'classico'])->assertRedirect('/configuracoes/aparencia');
        $this->assertSame('classico', $eu->fresh()->estilo);
        $this->get('/tarefas')->assertSee('data-estilo="classico"', false)->assertDontSee('fonts.googleapis.com', false);

        // Formulário sem o campo não apaga a escolha.
        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto']);
        $this->assertSame('classico', $eu->fresh()->estilo);

        // Quem não escolheu segue o padrão do .env; um valor inválido lá cai no primeiro estilo.
        $outra = $this->pessoa();
        config(['gsti.estilo' => 'classico']);
        $this->assertSame('classico', $outra->estiloEscolhido());
        config(['gsti.estilo' => 'inexistente']);
        $this->assertSame('devboard', $outra->estiloEscolhido());
    }

    public function test_aparencia_decide_claro_ou_escuro_no_estilo_devboard(): void
    {
        $eu = $this->entrarComo();
        $this->get('/tarefas')->assertDontSee('data-tema=', false);

        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-branco']);
        $this->get('/tarefas')->assertSee('data-tema="claro"', false);

        $this->put('/configuracoes/aparencia', ['paleta' => 'amarelo-preto']);
        $this->get('/tarefas')->assertSee('data-tema="escuro"', false);

        $clara = Aparencia::create(['nome' => 'Papel', 'cor_fundo' => '#fdf6e3', 'cor_texto' => '#073642', 'pessoa_id' => $eu->id]);
        $this->put('/configuracoes/aparencia', ['paleta' => 'usuario-'.$clara->id]);
        $this->get('/tarefas')->assertSee('data-tema="claro"', false);
    }

    public function test_passkeys_de_quem_esta_logado(): void
    {
        $this->getJson('/user/passkeys/options')->assertUnauthorized();

        $eu = $this->entrarComo();
        $this->get('/configuracoes/passkeys')->assertOk()->assertSee('Nenhuma passkey cadastrada');
        $this->getJson('/user/passkeys/options')->assertOk()->assertJsonPath('options.user.displayName', $eu->nome);

        // Uma passkey só pode ser excluída pelo dono.
        $passkey = $eu->passkeys()->create(['name' => 'Notebook', 'credential_id' => 'abc', 'credential' => []]);
        $this->get('/configuracoes/passkeys')->assertSee('Notebook')->assertSee('É a sua única passkey');
        $outra = $this->pessoa();
        $this->actingAs($outra)->delete("/user/passkeys/{$passkey->id}")->assertForbidden();
        $this->actingAs($eu)->delete("/user/passkeys/{$passkey->id}")->assertRedirect();
        $this->assertSame(0, $eu->passkeys()->count());
    }

    public function test_comando_cria_ou_promove_administrador_e_mostra_o_link(): void
    {
        $this->artisan('gsti:admin', ['email' => 'chefe@exemplo.com', '--nome' => 'Chefe'])
            ->expectsOutputToContain('/acesso/')
            ->assertExitCode(0);
        $chefe = Pessoa::sole();
        $this->assertTrue($chefe->admin);
        $this->assertSame(Pessoa::ATIVA, $chefe->situacao);
        $this->assertNotNull($chefe->convite_hash);

        // Pessoa existente (até pendente) é promovida.
        $pendente = $this->pessoa(['situacao' => Pessoa::PENDENTE]);
        $this->artisan('gsti:admin', ['email' => $pendente->email])->assertExitCode(0);
        $pendente->refresh();
        $this->assertTrue($pendente->admin);
        $this->assertSame(Pessoa::ATIVA, $pendente->situacao);

        $this->artisan('gsti:admin', ['email' => 'isso-nao-e-email', '--nome' => 'X'])->assertExitCode(1);
    }
}
