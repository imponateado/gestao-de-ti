<?php

namespace Tests\Feature;

use App\Models\Anexo;
use App\Models\Aparencia;
use App\Models\Diretriz;
use App\Models\Mensagem;
use App\Models\Papel;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Sprint;
use App\Models\Tarefa;
use App\Models\Time;
use App\Models\Triagem;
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

        // Excluir o autor (exclusão lógica) mantém a mensagem assinada por ele.
        $this->actingAs($this->admin)->delete("/pessoas/{$autor->id}")->assertRedirect('/pessoas');
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")
            ->assertJsonCount(1)->assertJsonPath('0.autor', 'Fulano')->assertJsonPath('0.texto', 'Olá');

        // Excluir a tarefa guarda a conversa e registra a exclusão nela; a tarefa some da lista.
        $this->delete("/tarefas/{$tarefa->id}");
        $this->assertSame(['Olá', 'Tarefa excluída.'], Mensagem::where('tarefa_id', $tarefa->id)->orderBy('id')->pluck('texto')->all());
        $this->get('/tarefas')->assertDontSee('Tarefa '.$tarefa->titulo);
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertNotFound();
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
        $this->assertSoftDeleted($pessoa);
        $this->assertNull(Pessoa::find($pessoa->id));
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

        // A tarefa guarda quem era, mas a pessoa excluída não aparece mais como responsável.
        $this->assertNull($tarefa->refresh()->responsavel);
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
        $this->assertSoftDeleted($papel);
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
        $this->assertSoftDeleted($infra);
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
        $this->assertSoftDeleted($migracao);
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
            $this->get($tela)->assertOk()->assertSee('data-filtros', false)->assertSee('data-filtro-busca', false);
        }

        // Tirar o projeto fica registrado na conversa; excluir o projeto não apaga a tarefa.
        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Com projeto', 'status' => 'Aberta', 'projeto_id' => ''])->assertSessionHasNoErrors();
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertJsonFragment(['texto' => 'Projeto: Portal → nenhum']);
        $tarefa->update(['projeto_id' => $portal->id]);
        $this->delete("/projetos/{$portal->id}")->assertRedirect('/projetos');
        $this->assertNull($tarefa->refresh()->projeto_id);
    }

    public function test_mensagem_aceita_anexos_e_so_quem_esta_logado_os_abre(): void
    {
        Storage::fake(Anexo::DISCO);
        $this->post('/tarefas', ['titulo' => 'Com anexo', 'status' => 'Aberta']);
        $tarefa = Tarefa::sole();
        $url = "/tarefas/{$tarefa->id}/mensagens";

        // Nem texto nem arquivo: recusada. Arquivo demais ou grande demais: também.
        $this->postJson($url, [])->assertUnprocessable()->assertJsonValidationErrors('texto');
        $muitos = array_fill(0, Anexo::MAXIMO_POR_MENSAGEM + 1, UploadedFile::fake()->create('a.txt', 1));
        $this->post($url, ['anexos' => $muitos], ['Accept' => 'application/json'])->assertUnprocessable()->assertJsonValidationErrors('anexos');
        $grande = UploadedFile::fake()->create('grande.bin', Anexo::limiteEmKb() + 1);
        $this->post($url, ['anexos' => [$grande]], ['Accept' => 'application/json'])->assertUnprocessable()->assertJsonValidationErrors('anexos.0');
        $this->assertSame(0, Anexo::count());

        // Só anexos, sem texto: uma imagem (com miniatura) e um arquivo qualquer.
        $resposta = $this->post($url, ['anexos' => [
            UploadedFile::fake()->createWithContent('print.png', base64_decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==')),
            UploadedFile::fake()->createWithContent('pagina.html', '<script>alert(1)</script>'),
        ]], ['Accept' => 'application/json'])->assertCreated()
            ->assertJsonPath('texto', '')
            ->assertJsonPath('anexos.0.nome', 'print.png')->assertJsonPath('anexos.0.imagem', true)
            ->assertJsonPath('anexos.1.nome', 'pagina.html')->assertJsonPath('anexos.1.imagem', false);

        [$imagem, $pagina] = Anexo::orderBy('id')->get()->all();
        Storage::disk(Anexo::DISCO)->assertExists([$imagem->caminho, $pagina->caminho]);
        $this->assertStringNotContainsString('pagina', $pagina->caminho); // o nome original não vira caminho
        $this->getJson($url)->assertJsonPath('1.anexos.0.url', $resposta->json('anexos.0.url'));

        // A imagem abre no navegador; o HTML é sempre baixado, nunca exibido como página.
        $this->get("/anexos/{$imagem->id}")->assertOk()->assertHeader('Content-Type', 'image/png');
        $baixado = $this->get("/anexos/{$pagina->id}")->assertOk()->assertHeader('X-Content-Type-Options', 'nosniff');
        $this->assertStringStartsWith('attachment', $baixado->headers->get('Content-Disposition'));
        $this->assertSame('application/octet-stream', $baixado->headers->get('Content-Type'));

        // Excluir a tarefa (exclusão lógica) guarda os arquivos e os registros deles.
        $this->delete("/tarefas/{$tarefa->id}");
        $this->assertSoftDeleted($tarefa);
        Storage::disk(Anexo::DISCO)->assertExists([$imagem->caminho, $pagina->caminho]);
        $this->assertSame(2, Anexo::count());

        auth()->logout();
        $this->get("/anexos/{$imagem->id}")->assertRedirect('/entrar');
    }

    public function test_conversa_exportada_em_json_com_eventos_e_nomes_dos_anexos(): void
    {
        $tarefa = Tarefa::create(['titulo' => 'Impressora', 'status' => 'Aberta', 'abertura' => today()]);
        $tarefa->registrarEvento('Status: Aberta → Em andamento');
        $tarefa->mensagens()->create(['tipo' => Mensagem::MENSAGEM, 'texto' => 'Troquei o cabo.', 'autor_id' => auth()->id()])
            ->anexos()->create(['nome' => 'foto.png', 'caminho' => 'anexos/x', 'tipo' => 'image/png', 'tamanho' => 1]);
        $tarefa->mensagens()->create(['tipo' => Mensagem::MENSAGEM, 'texto' => 'Obrigado!', 'autor_nome' => 'Cliente <c@x.com>']);

        $this->get("/tarefas/{$tarefa->id}/mensagens/exportar")->assertOk()
            ->assertHeader('Content-Disposition', 'attachment; filename="tarefa-'.$tarefa->numero().'.json"')
            ->assertJsonPath('tarefa', ['numero' => $tarefa->numero(), 'titulo' => 'Impressora', 'status' => 'Aberta'])
            ->assertJsonCount(3, 'mensagens')
            ->assertJsonPath('mensagens.0.tipo', Mensagem::EVENTO)
            ->assertJsonPath('mensagens.0.texto', 'Status: Aberta → Em andamento')
            ->assertJsonPath('mensagens.1.autor', 'Admin de Teste')
            ->assertJsonPath('mensagens.1.anexos', ['foto.png'])
            ->assertJsonPath('mensagens.2.autor', 'Cliente <c@x.com>')
            ->assertJsonPath('mensagens.2.texto', 'Obrigado!');
    }

    public function test_mensagem_em_markdown_ou_html_chega_higienizada(): void
    {
        $tarefa = Tarefa::create(['titulo' => 'Impressora', 'status' => 'Aberta', 'abertura' => today()]);
        $url = "/tarefas/{$tarefa->id}/mensagens";

        // Texto puro é o padrão: nada vira HTML e não há barra de formatação.
        $this->postJson($url, ['texto' => '**oi**'])->assertCreated()->assertJsonPath('html', null);
        $this->get('/tarefas')->assertDontSee('data-ferramentas', false);

        $this->put('/configuracoes/aparencia', ['formato_texto' => 'rtf'])->assertSessionHasErrors('formato_texto');
        $this->put('/configuracoes/aparencia', ['formato_texto' => 'markdown'])->assertSessionHasNoErrors();
        $this->get('/tarefas')->assertSee('data-ferramentas="markdown"', false);
        $html = $this->postJson($url, ['texto' => "**oi** <script>alert(1)</script> [x](javascript:alert(1))\nhttps://a.b"])->assertCreated()->json('html');
        $this->assertStringContainsString('<strong>oi</strong>', $html);
        $this->assertStringContainsString('<br />', $html); // Enter quebra a linha
        $this->assertStringNotContainsString('<script', $html);
        $this->assertStringNotContainsString('javascript:', $html);

        $this->put('/configuracoes/aparencia', ['formato_texto' => 'html'])->assertSessionHasNoErrors();
        $html = $this->postJson($url, ['texto' => '<b>oi</b><img src=x onerror=alert(1)><a href="https://a.b" onclick="x()">l</a>'])->assertCreated()->json('html');
        $this->assertStringContainsString('<b>oi</b>', $html);
        $this->assertStringNotContainsString('<img', $html);
        $this->assertStringNotContainsString('onclick', $html);
        $this->assertStringContainsString('rel="noopener noreferrer"', $html);

        // Cada mensagem guarda o formato em que foi escrita.
        $this->getJson($url)->assertJsonPath('0.html', null)->assertJsonPath('1.html', fn ($h) => str_contains($h, '<strong>oi</strong>'));
        $this->get("{$url}/exportar")->assertJsonPath('mensagens.1.formato', 'markdown');
    }

    public function test_modo_do_chat_e_escolhido_em_aparencia(): void
    {
        $this->get('/tarefas')->assertSee('data-chat="baloes"', false);
        $this->get('/configuracoes/aparencia')->assertOk()->assertSee('Modo do chat')->assertSee('Balões')->assertSee('Lista');

        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto', 'modo_chat' => 'irc'])->assertSessionHasErrors('modo_chat');
        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto', 'modo_chat' => 'lista'])->assertSessionHasNoErrors();
        $this->get('/tarefas')->assertSee('data-chat="lista"', false);

        // Salvar só a paleta não desfaz o modo escolhido.
        $this->put('/configuracoes/aparencia', ['paleta' => ''])->assertSessionHasNoErrors();
        $this->assertSame('lista', $this->porEmail('admin@teste.com')->modo_chat);
    }

    public function test_aparencias_dos_usuarios_sao_um_crud_que_todos_podem_usar(): void
    {
        $admin = $this->porEmail('admin@teste.com');
        $this->get('/configuracoes/aparencia')->assertOk()
            ->assertSeeInOrder(['Aparências fixas', 'Aparências dos usuários', 'Nenhuma ainda'])
            ->assertDontSee('Personalizada');

        // Duas cores válidas e diferentes entre si; contraste moderado é escolha da pessoa.
        $this->post('/configuracoes/aparencias', ['nome' => '', 'cor_fundo' => '#000000', 'cor_texto' => '#ffffff'])->assertSessionHasErrors('nome');
        $this->post('/configuracoes/aparencias', ['nome' => 'Torta', 'cor_fundo' => 'azul', 'cor_texto' => '#ffffff'])->assertSessionHasErrors('cor_fundo');
        $this->post('/configuracoes/aparencias', ['nome' => 'Sumida', 'cor_fundo' => '#102030', 'cor_texto' => '#112233'])->assertSessionHasErrors('cor_texto');
        $this->post('/configuracoes/aparencias', ['nome' => ' Terra ', 'cor_fundo' => '#846A59', 'cor_texto' => '#FDA85F'])->assertRedirect('/configuracoes/aparencia');
        $terra = Aparencia::sole();
        $this->assertSame(['Terra', '#846a59', '#fda85f', $admin->id], [$terra->nome, $terra->cor_fundo, $terra->cor_texto, $terra->pessoa_id]);

        // Quem cria já passa a usar; a página sai com as duas cores.
        $this->assertSame($terra->id, $admin->fresh()->aparencia_id);
        $this->get('/tarefas')->assertSee('data-paleta="usuario"', false)
            ->assertSee('--cor-fundo: #846a59; --cor-texto: #fda85f; color-scheme: dark;', false);

        // Escolher uma fixa larga a de usuário, e vice-versa.
        $this->put('/configuracoes/aparencia', ['paleta' => 'verde-preto'])->assertSessionHasNoErrors();
        $this->assertSame(['verde-preto', null], [$admin->fresh()->paleta, $admin->fresh()->aparencia_id]);
        $this->get('/tarefas')->assertSee('data-paleta="verde-preto"', false)->assertDontSee('--cor-fundo', false);
        $this->put('/configuracoes/aparencia', ['paleta' => 'usuario-999'])->assertSessionHasErrors('paleta');
        $this->put('/configuracoes/aparencia', ['paleta' => 'personalizada'])->assertSessionHasErrors('paleta');

        // Outra pessoa, sem ser administradora: usa a aparência alheia, mas não a altera; cuida só da dela.
        $comum = $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@teste.com', 'admin' => false]);
        $this->get('/configuracoes/aparencia')->assertSee('Terra')->assertSee('Criada por Admin de Teste')->assertDontSee('data-editar=', false);
        $this->put('/configuracoes/aparencia', ['paleta' => "usuario-{$terra->id}"])->assertSessionHasNoErrors();
        $this->assertSame([null, $terra->id], [$comum->fresh()->paleta, $comum->fresh()->aparencia_id]);
        $this->put("/configuracoes/aparencias/{$terra->id}", ['nome' => 'Minha', 'cor_fundo' => '#000000', 'cor_texto' => '#ffffff'])->assertForbidden();
        $this->delete("/configuracoes/aparencias/{$terra->id}")->assertForbidden();

        $this->post('/configuracoes/aparencias', ['nome' => 'Papel', 'cor_fundo' => '#fff8e7', 'cor_texto' => '#3b2f2f'])->assertSessionHasNoErrors();
        $papel = Aparencia::where('nome', 'Papel')->sole();
        $this->get('/tarefas')->assertSee('color-scheme: light;', false); // fundo claro troca o esquema
        $this->get('/configuracoes/aparencia')->assertSee('data-editar=', false);
        $this->put("/configuracoes/aparencias/{$papel->id}", ['nome' => 'Papel velho', 'cor_fundo' => '#fff8e7', 'cor_texto' => '#3b2f2f'])->assertSessionHasNoErrors();
        $this->assertSame('Papel velho', $papel->fresh()->nome);

        // Administrador altera a de qualquer um; excluir devolve quem a usava para a automática.
        $this->actingAs($admin);
        $this->put("/configuracoes/aparencias/{$papel->id}", ['nome' => 'Papel', 'cor_fundo' => '#fff8e7', 'cor_texto' => '#000000'])->assertSessionHasNoErrors();
        $this->delete("/configuracoes/aparencias/{$papel->id}")->assertRedirect('/configuracoes/aparencia');
        $this->assertSame([null, null], [$comum->fresh()->paleta, $comum->fresh()->aparencia]);
        $this->assertSame(['Terra'], Aparencia::pluck('nome')->all());
    }

    public function test_triagem_e_um_crud_e_a_tarefa_mostra_so_a_cor(): void
    {
        // Todo banco começa com as três triagens padrão.
        $this->assertSame(
            ['Emergência' => '#d32f2f', 'Não urgente' => '#388e3c', 'Urgência' => '#f9a825'],
            Triagem::emOrdemAlfabetica()->pluck('cor', 'titulo')->all(),
        );
        $this->get('/triagens')->assertOk()->assertSeeInOrder(['Emergência', 'Não urgente', 'Urgência']);

        $this->post('/triagens', ['titulo' => ' Urgente ', 'cor' => '#D32F2F'])->assertRedirect('/triagens');
        $this->post('/triagens', ['titulo' => 'Urgente', 'cor' => '#000000'])->assertSessionHasErrors('titulo');
        $this->post('/triagens', ['titulo' => 'Sem cor'])->assertSessionHasErrors('cor');
        $this->post('/triagens', ['titulo' => 'Cor torta', 'cor' => 'vermelho'])->assertSessionHasErrors('cor');
        $urgente = Triagem::where('titulo', 'Urgente')->sole();
        $this->assertSame(['Urgente', '#d32f2f'], [$urgente->titulo, $urgente->cor]);

        $this->put("/triagens/{$urgente->id}", ['titulo' => 'Crítica', 'cor' => '#b71c1c'])->assertRedirect('/triagens');
        $this->get('/triagens')->assertSee('Crítica')->assertSee('#b71c1c');

        // Na tarefa: escolhe-se no modal, e a lista mostra só a cor (o título vai como dica).
        $this->post('/tarefas', ['titulo' => 'Triada', 'status' => 'Aberta', 'triagem_id' => 999])->assertSessionHasErrors('triagem_id');
        $this->post('/tarefas', ['titulo' => 'Triada', 'status' => 'Aberta', 'triagem_id' => $urgente->id])->assertSessionHasNoErrors();
        $tarefa = Tarefa::sole();
        $this->get('/tarefas')->assertOk()
            ->assertSee('class="triagem-cor" style="background: #b71c1c" title="Crítica"', false)
            ->assertSee('<option value="'.$urgente->id.'">Crítica</option>', false);

        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Triada', 'status' => 'Aberta', 'triagem_id' => ''])->assertSessionHasNoErrors();
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertJsonFragment(['texto' => 'Triagem: Crítica → nenhuma']);

        // Excluir a triagem não apaga a tarefa.
        $tarefa->update(['triagem_id' => $urgente->id]);
        $this->delete("/triagens/{$urgente->id}")->assertRedirect('/triagens');
        $this->assertNull($tarefa->refresh()->triagem_id);

        // Quem não é administrador vê a lista, mas não mexe nela.
        $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@teste.com', 'admin' => false]);
        $this->get('/triagens')->assertOk()->assertDontSee('Adicionar triagem');
        $this->post('/triagens', ['titulo' => 'Outra', 'cor' => '#000000'])->assertForbidden();
    }

    public function test_sprints_sao_um_crud_e_a_tarefa_pertence_a_uma(): void
    {
        $this->get('/sprints')->assertOk()->assertSee('Nenhuma sprint cadastrada');
        $ontem = today()->subDay()->format('d/m/Y');
        $amanha = today()->addDay()->format('d/m/Y');

        // Datas em dia/mês/ano; o fim não pode vir antes do início.
        $this->post('/sprints', ['nome' => 'Sprint 1', 'inicio' => $amanha, 'fim' => $ontem])->assertSessionHasErrors('fim');
        $this->post('/sprints', ['nome' => 'Sprint 1', 'inicio' => '31/02/2026', 'fim' => $amanha])->assertSessionHasErrors('inicio');
        $this->post('/sprints', ['nome' => ' Sprint 1 ', 'objetivo' => 'Entregar o portal', 'inicio' => $ontem, 'fim' => $amanha])->assertRedirect('/sprints');
        $this->post('/sprints', ['nome' => 'Sprint 1', 'inicio' => $ontem, 'fim' => $amanha])->assertSessionHasErrors('nome');
        $sprint = Sprint::sole();
        $this->assertSame(['Sprint 1', 'Entregar o portal', 'Em andamento'], [$sprint->nome, $sprint->objetivo, $sprint->situacao()]);

        // A situação sai das datas.
        $sprint->update(['inicio' => today()->addDays(2), 'fim' => today()->addDays(9)]);
        $this->assertSame('Planejada', $sprint->situacao());
        $this->put("/sprints/{$sprint->id}", ['nome' => 'Sprint 1', 'objetivo' => '', 'inicio' => '01/01/2020', 'fim' => '15/01/2020'])->assertRedirect('/sprints');
        $this->assertSame(['Encerrada', '01/01 a 15/01/2020', null], [$sprint->refresh()->situacao(), $sprint->periodo(), $sprint->objetivo]);

        // Na tarefa: escolhe-se no modal, aparece na lista, e a sprint conta as concluídas.
        $this->post('/tarefas', ['titulo' => 'Na sprint', 'status' => 'Aberta', 'sprint_id' => 999])->assertSessionHasErrors('sprint_id');
        $this->post('/tarefas', ['titulo' => 'Na sprint', 'status' => 'Concluída', 'sprint_id' => $sprint->id])->assertSessionHasNoErrors();
        $this->post('/tarefas', ['titulo' => 'Também', 'status' => 'Aberta', 'sprint_id' => $sprint->id])->assertSessionHasNoErrors();
        $tarefa = Tarefa::where('titulo', 'Na sprint')->sole();
        $this->get('/tarefas')->assertOk()->assertSee('Sprint 1 (01/01 a 15/01/2020)');
        $this->get('/sprints')->assertSee('1 de 2 concluídas')->assertSee('Encerrada');

        $this->put("/tarefas/{$tarefa->id}", ['titulo' => 'Na sprint', 'status' => 'Concluída', 'sprint_id' => ''])->assertSessionHasNoErrors();
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertJsonFragment(['texto' => 'Sprint: Sprint 1 → nenhuma']);

        // Excluir a sprint não apaga as tarefas dela.
        $this->delete("/sprints/{$sprint->id}")->assertRedirect('/sprints');
        $this->assertSame([null, null], Tarefa::orderBy('id')->with('sprint')->get()->pluck('sprint')->all());

        // Quem não é administrador vê a lista, mas não mexe nela.
        $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@teste.com', 'admin' => false]);
        $this->get('/sprints')->assertOk()->assertDontSee('Adicionar sprint');
        $this->post('/sprints', ['nome' => 'Outra', 'inicio' => $ontem, 'fim' => $amanha])->assertForbidden();
    }

    public function test_tarefa_com_prazo_vencido_aparece_como_atrasada(): void
    {
        $hoje = today()->format('Y-m-d');
        $ontem = today()->subDay()->format('Y-m-d');

        $this->post('/tarefas', ['titulo' => 'Vence hoje', 'status' => 'Aberta', 'prazo' => $hoje])->assertSessionHasNoErrors();
        $this->post('/tarefas', ['titulo' => 'Sem prazo', 'status' => 'Aberta', 'prazo' => ''])->assertSessionHasNoErrors();
        $this->post('/tarefas', ['titulo' => 'Prazo torto', 'status' => 'Aberta', 'prazo' => 'amanhã'])->assertSessionHasErrors('prazo');
        // A tela manda dia/mês/ano (nunca mês/dia): 05/12 é 5 de dezembro, e 31/02 não existe.
        $this->post('/tarefas', ['titulo' => 'Formato brasileiro', 'status' => 'Aberta', 'prazo' => '05/12/2026'])->assertSessionHasNoErrors();
        $this->assertSame('2026-12-05', Tarefa::where('titulo', 'Formato brasileiro')->sole()->prazo->format('Y-m-d'));
        $this->post('/tarefas', ['titulo' => 'Dia que não existe', 'status' => 'Aberta', 'prazo' => '31/02/2026'])->assertSessionHasErrors('prazo');
        $this->get('/tarefas')->assertSee('placeholder="dd/mm/aaaa"', false)->assertSee('&quot;prazo&quot;:&quot;05\\/12\\/2026&quot;', false);
        Tarefa::where('titulo', 'Formato brasileiro')->delete();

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

    public function test_diretrizes_so_se_criam_e_excluem_e_aparecem_na_conversa_da_tarefa(): void
    {
        $this->get('/diretrizes')->assertOk()->assertSee('Nenhuma diretriz cadastrada');
        $projeto = Projeto::create(['nome' => 'Portal']);

        $this->post('/diretrizes', ['titulo' => ' '])->assertSessionHasErrors('titulo');
        $this->post('/diretrizes', ['titulo' => 'X', 'projetos' => [999]])->assertSessionHasErrors('projetos.0');
        $this->post('/diretrizes', ['titulo' => 'API v2', 'projetos' => [$projeto->id]])->assertRedirect('/diretrizes');
        $this->post('/diretrizes', ['titulo' => ' Usar skeleton loading ', 'descricao' => '**Sempre**<script>alert(1)</script>'])->assertRedirect('/diretrizes');

        $global = Diretriz::where('titulo', 'Usar skeleton loading')->sole();
        $doPortal = Diretriz::where('titulo', 'API v2')->sole();
        $this->assertSame([$projeto->id], $doPortal->projetos->modelKeys());
        // A mais nova primeiro; a última linha tem projeto e o modal continua listando os projetos.
        $this->get('/diretrizes')->assertSeeInOrder(['Usar skeleton loading', 'Todos os projetos', 'API v2', 'Portal'])
            ->assertSee('name="projetos[]" value="'.$projeto->id.'"', false)
            ->assertSee('<strong>Sempre</strong>', false)->assertDontSee('<script>alert', false);

        // Sem edição.
        $this->put("/diretrizes/{$global->id}", ['titulo' => 'Outra'])->assertStatus(405);

        // Na tarefa vêm todas, com os projetos de cada uma, para o chat.js filtrar.
        $this->get('/tarefas')->assertOk()
            ->assertSee('data-projetos="" data-criada="'.today()->toDateString().'"', false)
            ->assertSee('data-projetos="'.$projeto->id.'"', false);

        // Projeto excluído: a diretriz continua presa a ele, não vira "para todos".
        $projeto->delete();
        $this->assertSame([$projeto->id], $doPortal->refresh()->projetos->modelKeys());
        $this->get('/diretrizes')->assertSee('Projeto excluído');

        $this->delete("/diretrizes/{$global->id}")->assertRedirect('/diretrizes');
        $this->assertSoftDeleted($global);
        $this->get('/tarefas')->assertDontSee('Usar skeleton loading');

        // O Analista não tem as permissões: não vê a aba, mas lê as diretrizes na tarefa.
        $this->entrarComo(['nome' => 'Comum', 'email' => 'comum@teste.com', 'papel' => 'Analista', 'admin' => false]);
        $this->get('/diretrizes')->assertForbidden();
        $this->post('/diretrizes', ['titulo' => 'Outra'])->assertForbidden();
        $this->get('/tarefas')->assertOk()->assertSee('API v2')->assertDontSee('href="'.route('diretrizes.index').'"', false);
    }
}
