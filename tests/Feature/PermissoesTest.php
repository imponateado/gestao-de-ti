<?php

namespace Tests\Feature;

use App\Models\Aparencia;
use App\Models\Mensagem;
use App\Models\Papel;
use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Models\Time;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

class PermissoesTest extends TestCase
{
    use RefreshDatabase;

    /** Cria (ou ajusta) um papel com exatamente estas permissões e entra como alguém que o tem. */
    private function entrarComPapel(array $permissoes, string $papel = 'Restrito'): Pessoa
    {
        Papel::updateOrCreate(['nome' => $papel], ['permissoes' => $permissoes]);

        return $this->entrarComo(['nome' => 'Ana', 'email' => 'ana@exemplo.com', 'papel' => $papel, 'admin' => false]);
    }

    private function pessoa(array $dados = []): Pessoa
    {
        return Pessoa::create($dados + ['nome' => 'Bruno', 'email' => 'bruno@exemplo.com', 'papel' => 'Analista']);
    }

    private function tarefa(string $titulo = 'Trocar o toner'): Tarefa
    {
        return Tarefa::create(['titulo' => $titulo, 'status' => 'Aberta', 'abertura' => today()]);
    }

    public function test_papeis_existentes_ficam_com_o_que_ja_podiam_fazer(): void
    {
        $analista = Papel::where('nome', 'Analista')->sole();

        $this->assertSame(Papel::PADRAO, $analista->listaDePermissoes());
        $this->assertContains('tarefas.excluir', $analista->listaDePermissoes());
        $this->assertNotContains('times.criar', $analista->listaDePermissoes());
        $this->assertNotContains('pessoas.criar', $analista->listaDePermissoes());
    }

    public function test_administrador_pode_tudo_qualquer_que_seja_o_papel(): void
    {
        Papel::where('nome', 'Gestor')->update(['permissoes' => '[]']);
        $admin = $this->entrarComo();

        $this->assertSame(Papel::todasAsPermissoes(), $admin->permissoes());
        $this->get('/tarefas')->assertOk();
        $this->post('/times', ['nome' => 'Suporte'])->assertRedirect('/times');
    }

    public function test_sem_ver_a_aba_some_do_menu_e_a_rota_e_recusada(): void
    {
        $this->entrarComPapel(['pessoas.ver', 'times.ver']);

        $this->get('/tarefas')->assertForbidden();
        $this->get('/emails')->assertForbidden();
        $this->get('/configuracoes/conexoes')->assertForbidden();
        $this->get('/papeis')->assertForbidden();

        // A raiz leva à primeira aba permitida, e o menu só mostra o que dá para abrir.
        $this->get('/')->assertRedirect('/pessoas');
        $this->get('/times')->assertOk()
            ->assertSee('href="'.route('pessoas.index').'"', false)
            ->assertDontSee('href="'.route('tarefas.index').'"', false)
            ->assertDontSee('href="'.route('papeis.index').'"', false)
            ->assertDontSee('Conexões');
    }

    public function test_cada_acao_de_um_cadastro_tem_a_sua_permissao(): void
    {
        $this->entrarComPapel(['times.ver', 'times.criar']);
        $suporte = Time::create(['nome' => 'Suporte']);

        $this->get('/times')->assertOk()->assertSee('+ Adicionar time')->assertDontSee('aria-label="Editar"', false)->assertDontSee('aria-label="Excluir"', false);
        $this->post('/times', ['nome' => 'Infra'])->assertRedirect('/times');
        $this->put("/times/{$suporte->id}", ['nome' => 'Outro'])->assertForbidden();
        $this->delete("/times/{$suporte->id}")->assertForbidden();
        $this->assertSame(['Infra', 'Suporte'], Time::orderBy('nome')->pluck('nome')->all());

        Papel::where('nome', 'Restrito')->update(['permissoes' => json_encode(['times.ver', 'times.excluir'])]);
        auth()->user()->unsetRelation('papelCadastrado');
        $this->get('/times')->assertOk()->assertDontSee('+ Adicionar time')->assertSee('aria-label="Excluir"', false);
        $this->delete("/times/{$suporte->id}")->assertRedirect('/times');
        $this->assertSoftDeleted($suporte);
    }

    public function test_tarefas_ver_editar_e_conversar_sao_separados(): void
    {
        $this->entrarComPapel(['tarefas.ver', 'tarefas.ver_todas', 'tarefas.comentar']);
        $tarefa = $this->tarefa();
        $outra = $this->tarefa('Outra');

        $this->get('/tarefas')->assertOk()->assertDontSee('+ Nova tarefa')->assertDontSee('aria-label="Excluir"', false)
            ->assertSee('data-pode-editar="0"', false)->assertSee('data-pode-comentar="1"', false);
        $this->post('/tarefas', ['titulo' => 'Nova', 'status' => 'Aberta'])->assertForbidden();
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Mudou', 'status' => 'Aberta'])->assertForbidden();
        $this->delete("/tarefas/{$tarefa->id}")->assertForbidden();

        // Conversa: escreve, mas mencionar outra tarefa não relaciona (relacionar é editar).
        $this->postJson("/tarefas/{$tarefa->id}/mensagens", ['texto' => 'Parecida com a #'.$outra->id])
            ->assertCreated()->assertJsonPath('relacionadas', []);
        $this->assertTrue($tarefa->fresh()->relacionadas()->isEmpty());

        // Sem comentar, só lê a conversa.
        Papel::where('nome', 'Restrito')->update(['permissoes' => json_encode(['tarefas.ver', 'tarefas.ver_todas'])]);
        auth()->user()->unsetRelation('papelCadastrado');
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertOk();
        $this->postJson("/tarefas/{$tarefa->id}/mensagens", ['texto' => 'Oi'])->assertForbidden();
        $this->assertSame(1, Mensagem::where('tipo', Mensagem::MENSAGEM)->count());
    }

    public function test_sem_ver_todas_a_pessoa_so_ve_as_suas_tarefas(): void
    {
        $bruno = $this->pessoa();
        $ana = $this->entrarComPapel(['tarefas.ver', 'tarefas.criar', 'tarefas.editar', 'tarefas.excluir', 'tarefas.comentar']);
        $minha = Tarefa::create(['titulo' => 'Sou responsável', 'status' => 'Aberta', 'abertura' => today(), 'responsavel_id' => $ana->id]);
        $alheia = Tarefa::create(['titulo' => 'Do Bruno', 'status' => 'Aberta', 'abertura' => today(), 'responsavel_id' => $bruno->id]);
        $anexo = $alheia->mensagens()->create(['tipo' => Mensagem::MENSAGEM, 'texto' => 'Segue', 'autor_id' => $bruno->id])
            ->anexos()->create(['nome' => 'a.txt', 'caminho' => 'anexos/x', 'tipo' => 'text/plain', 'tamanho' => 1]);

        // Abrir uma tarefa para outra pessoa continua mostrando a tarefa para quem abriu.
        $this->post('/tarefas', ['titulo' => 'Abri para o Bruno', 'status' => 'Aberta', 'responsavel_id' => $bruno->id])
            ->assertRedirect('/tarefas');

        $this->get('/tarefas')->assertOk()
            ->assertSee('Sou responsável')->assertSee('Abri para o Bruno')->assertDontSee('Do Bruno');

        // Nem pelo endereço direto.
        $this->getJson("/tarefas/{$alheia->id}/mensagens")->assertForbidden();
        $this->get("/tarefas/{$alheia->id}/mensagens/exportar")->assertForbidden();
        $this->postJson("/tarefas/{$alheia->id}/mensagens", ['texto' => 'Oi'])->assertForbidden();
        $this->put("/tarefas/{$alheia->id}", ['titulo' => 'Mudou', 'status' => 'Aberta'])->assertForbidden();
        $this->delete("/tarefas/{$alheia->id}")->assertForbidden();
        $this->get("/anexos/{$anexo->id}")->assertForbidden();

        // Mencionar ou escolher no formulário uma tarefa alheia não relaciona (nem revela o título).
        $this->postJson("/tarefas/{$minha->id}/mensagens", ['texto' => 'Parecida com a #'.$alheia->id])
            ->assertCreated()->assertJsonPath('relacionadas', []);
        $this->put("/tarefas/{$minha->id}", ['titulo' => 'Sou responsável', 'status' => 'Aberta', '_relacionadas' => '1', 'relacionadas' => [$alheia->id]]);
        $this->assertTrue($minha->fresh()->relacionadas()->isEmpty());

        // Relação feita por quem vê tudo não some quando a Ana salva a tarefa dela.
        // (direto na tabela: relacionar() logado como a Ana deixaria uma linha dela na tarefa do Bruno.)
        $minha->relacionadasComoA()->attach($alheia);
        $this->put("/tarefas/{$minha->id}", ['titulo' => 'Sou responsável', 'status' => 'Aberta', '_relacionadas' => '1']);
        $this->assertCount(1, $minha->fresh()->relacionadas());

        // Com a permissão, vê todas.
        Papel::where('nome', 'Restrito')->update(['permissoes' => json_encode(['tarefas.ver', 'tarefas.ver_todas'])]);
        auth()->user()->unsetRelation('papelCadastrado');
        $this->get('/tarefas')->assertOk()->assertSee('Do Bruno');
        $this->getJson("/tarefas/{$alheia->id}/mensagens")->assertOk();
    }

    public function test_gestor_presidente_e_administrador_veem_todas_as_tarefas(): void
    {
        $this->assertContains('tarefas.ver_todas', Papel::where('nome', 'Gestor')->sole()->listaDePermissoes());
        $this->assertNotContains('tarefas.ver_todas', Papel::where('nome', 'Analista')->sole()->listaDePermissoes());
        $this->assertNotContains('tarefas.ver_todas', Papel::PADRAO);
    }

    public function test_aprovar_email_pede_tambem_criar_tarefas(): void
    {
        $ana = $this->entrarComPapel(['emails.usar']);
        $conexao = $ana->conexoes()->create([
            'provedor' => 'google', 'id_externo' => 'g-1', 'email' => $ana->email,
            'token' => 'x', 'escopos' => ['https://mail.google.com/'], 'pasta' => 'INBOX',
        ]);
        $email = $conexao->emailsRecebidos()->create(['id_externo' => 'm1', 'impressao' => str_repeat('a', 64), 'corpo' => 'x', 'assunto' => 'Impressora']);

        $this->get('/emails')->assertOk()->assertSee('sem permissão para aprovar')->assertDontSee('>Revisar<', false);
        $this->put("/emails/{$email->id}", ['titulo' => 'Impressora', 'status' => 'Aberta'])->assertForbidden();
        $this->assertSame(0, Tarefa::count());
    }

    public function test_papel_guarda_as_permissoes_marcadas(): void
    {
        $this->entrarComo();

        $this->post('/papeis', ['nome' => 'Suporte', '_permissoes' => '1', 'permissoes' => ['times.criar', 'tarefas.ver', 'tarefas.ver']])
            ->assertRedirect('/papeis')->assertSessionHasNoErrors();
        $suporte = Papel::where('nome', 'Suporte')->sole();
        $this->assertSame(['tarefas.ver', 'times.criar'], $suporte->permissoes);

        // Sem a grade no envio: cria com o padrão; edita sem mexer nas permissões.
        $this->post('/papeis', ['nome' => 'Estagiário'])->assertSessionHasNoErrors();
        $this->assertSame(Papel::PADRAO, Papel::where('nome', 'Estagiário')->sole()->permissoes);
        $this->put("/papeis/{$suporte->id}", ['nome' => 'Suporte N1'])->assertSessionHasNoErrors();
        $this->assertSame(['tarefas.ver', 'times.criar'], $suporte->fresh()->permissoes);

        // Nenhuma caixa marcada = nenhuma permissão; permissão que não existe é recusada.
        $this->put("/papeis/{$suporte->id}", ['nome' => 'Suporte N1', '_permissoes' => '1'])->assertSessionHasNoErrors();
        $this->assertSame([], $suporte->fresh()->permissoes);
        $this->put("/papeis/{$suporte->id}", ['nome' => 'Suporte N1', '_permissoes' => '1', 'permissoes' => ['tudo.liberado']])
            ->assertSessionHasErrors('permissoes.0');

        $this->get('/papeis')->assertOk()->assertSee('name="permissoes[]" value="pessoas.gerar_link"', false);
    }

    public function test_so_administrador_mexe_nos_papeis_mesmo_com_todas_as_permissoes(): void
    {
        $this->entrarComPapel(Papel::todasAsPermissoes());
        $analista = Papel::where('nome', 'Analista')->sole();

        $this->get('/papeis')->assertOk()->assertDontSee('Adicionar papel');
        $this->post('/papeis', ['nome' => 'Chefe'])->assertForbidden();
        $this->put("/papeis/{$analista->id}", ['nome' => 'Analista', '_permissoes' => '1', 'permissoes' => Papel::todasAsPermissoes()])->assertForbidden();
    }

    public function test_quem_cria_pessoas_nao_da_papel_mais_forte_que_o_seu(): void
    {
        $this->entrarComPapel(['pessoas.ver', 'pessoas.criar', 'tarefas.ver']);
        Papel::create(['nome' => 'Leitor', 'permissoes' => ['tarefas.ver']]);
        $dados = ['nome' => 'Nova', 'email' => 'nova@exemplo.com'];

        // Analista tem mais permissões que o papel de quem está criando: recusado.
        $this->post('/pessoas', $dados + ['papel' => 'Analista'])->assertSessionHasErrors(['papel' => 'Você não pode dar esse papel: ele permite coisas que o seu não permite.']);
        $this->assertNull(Pessoa::where('email', 'nova@exemplo.com')->first());

        // Leitor está contido no dela: cria direto, com link de acesso. "Administrador" é ignorado.
        $this->post('/pessoas', $dados + ['papel' => 'Leitor', 'admin' => '1'])->assertRedirect('/pessoas')->assertSessionHas('convite');
        $nova = Pessoa::where('email', 'nova@exemplo.com')->sole();
        $this->assertSame(Pessoa::ATIVA, $nova->situacao);
        $this->assertFalse($nova->admin);
    }

    public function test_quem_so_solicita_pede_qualquer_papel_e_quem_nao_tem_nada_e_recusado(): void
    {
        $this->entrarComPapel(['pessoas.ver', 'pessoas.solicitar']);
        $this->post('/pessoas', ['nome' => 'Nova', 'email' => 'nova@exemplo.com', 'papel' => 'Gestor'])
            ->assertRedirect('/pessoas')->assertSessionMissing('convite');
        $this->assertSame(Pessoa::PENDENTE, Pessoa::where('email', 'nova@exemplo.com')->sole()->situacao);

        Papel::where('nome', 'Restrito')->update(['permissoes' => json_encode(['pessoas.ver'])]);
        auth()->user()->unsetRelation('papelCadastrado');
        $this->get('/pessoas')->assertOk()->assertDontSee('>Solicitar adição de pessoa</button>', false);
        $this->post('/pessoas', ['nome' => 'Outra', 'email' => 'outra@exemplo.com', 'papel' => 'Analista'])->assertForbidden();
    }

    public function test_nao_mexe_em_administrador_nem_em_papel_mais_forte(): void
    {
        $tudoDePessoas = ['pessoas.ver', 'pessoas.editar', 'pessoas.excluir', 'pessoas.aprovar', 'pessoas.gerar_link'];
        $this->entrarComPapel($tudoDePessoas);
        Papel::create(['nome' => 'Fraco', 'permissoes' => ['pessoas.ver']]);

        $admin = $this->pessoa(['nome' => 'Chefe', 'email' => 'chefe@exemplo.com', 'admin' => true, 'papel' => 'Fraco']);
        $forte = $this->pessoa(['nome' => 'Forte', 'email' => 'forte@exemplo.com', 'papel' => 'Analista']);
        $fraco = $this->pessoa(['nome' => 'Fraco', 'email' => 'fraco@exemplo.com', 'papel' => 'Fraco']);
        $pedidoForte = $this->pessoa(['nome' => 'Pede muito', 'email' => 'pm@exemplo.com', 'papel' => 'Analista', 'situacao' => Pessoa::PENDENTE]);
        $pedidoFraco = $this->pessoa(['nome' => 'Pede pouco', 'email' => 'pp@exemplo.com', 'papel' => 'Fraco', 'situacao' => Pessoa::PENDENTE]);

        // Com o link de acesso, entraria como a pessoa: nunca para administrador ou papel mais forte.
        foreach ([$admin, $forte] as $alvo) {
            $this->post("/pessoas/{$alvo->id}/convite")->assertForbidden();
            $this->put("/pessoas/{$alvo->id}", ['nome' => 'X', 'email' => 'meu@exemplo.com', 'papel' => 'Fraco'])->assertForbidden();
            $this->delete("/pessoas/{$alvo->id}")->assertForbidden();
            $this->assertNull($alvo->fresh()->convite_hash);
        }
        $this->post("/pessoas/{$pedidoForte->id}/aprovar")->assertForbidden();
        $this->delete("/pessoas/{$pedidoForte->id}")->assertForbidden();
        $this->assertSame(Pessoa::PENDENTE, $pedidoForte->fresh()->situacao);

        // Quem tem papel contido no seu: pode tudo, menos dar um papel mais forte.
        $this->post("/pessoas/{$fraco->id}/convite")->assertRedirect('/pessoas')->assertSessionHas('convite');
        $this->put("/pessoas/{$fraco->id}", ['nome' => 'Fraco', 'email' => 'fraco@exemplo.com', 'papel' => 'Analista'])->assertSessionHasErrors('papel');
        $this->put("/pessoas/{$fraco->id}", ['nome' => 'Fraquinho', 'email' => 'fraco@exemplo.com', 'papel' => 'Fraco', 'admin' => '1'])->assertSessionHasNoErrors();
        $this->assertSame('Fraquinho', $fraco->fresh()->nome);
        $this->assertFalse($fraco->fresh()->admin);
        $this->post("/pessoas/{$pedidoFraco->id}/aprovar")->assertRedirect('/pessoas');
        $this->assertSame(Pessoa::ATIVA, $pedidoFraco->fresh()->situacao);
        $this->delete("/pessoas/{$fraco->id}")->assertRedirect('/pessoas');
        $this->assertSoftDeleted($fraco);

        // A tela mostra os botões só onde eles funcionam.
        $this->get('/pessoas')->assertOk()->assertSee('papel acima do seu')
            ->assertDontSee('+ Nova pessoa')->assertDontSee('name="admin"', false);
    }

    public function test_recusar_e_excluir_sao_permissoes_diferentes(): void
    {
        $this->entrarComPapel(['pessoas.ver', 'pessoas.excluir']);
        $pedido = $this->pessoa(['nome' => 'Pedido', 'email' => 'pedido@exemplo.com', 'situacao' => Pessoa::PENDENTE, 'papel' => 'Restrito']);
        $colega = $this->pessoa(['nome' => 'Colega', 'email' => 'colega@exemplo.com', 'papel' => 'Restrito']);

        $this->delete("/pessoas/{$pedido->id}")->assertForbidden();
        $this->assertNotNull($pedido->fresh());
        $this->delete("/pessoas/{$colega->id}")->assertRedirect('/pessoas');
        $this->assertSoftDeleted($colega);
    }

    public function test_moderar_aparencias_de_outras_pessoas(): void
    {
        $bruno = $this->pessoa();
        $dele = Aparencia::create(['nome' => 'Do Bruno', 'cor_fundo' => '#000000', 'cor_texto' => '#ffffff', 'pessoa_id' => $bruno->id]);

        $this->entrarComPapel(['tarefas.ver']);
        $this->delete("/configuracoes/aparencias/{$dele->id}")->assertForbidden();

        Papel::where('nome', 'Restrito')->update(['permissoes' => json_encode(['tarefas.ver', 'aparencias.moderar'])]);
        auth()->user()->unsetRelation('papelCadastrado');
        $this->delete("/configuracoes/aparencias/{$dele->id}")->assertRedirect();
        $this->assertSoftDeleted($dele);
    }
}
