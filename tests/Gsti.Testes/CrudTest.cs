using System.Globalization;
using System.Text;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class CrudTest : TesteBase
{
    private readonly Pessoa _admin;

    public CrudTest() => _admin = EntrarComo();

    private Pessoa Pessoa(string nome = "Fulano", string email = "fulano@exemplo.com", string papel = "Gestor") => CriarPessoa(nome, email, papel);

    private Pessoa PorEmail(string email) => Banco.Pessoas.Include(p => p.Times.OrderBy(t => t.Nome)).Include(p => p.Projetos.OrderBy(p => p.Nome)).Single(p => p.Email == email);

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private void AssertExcluidoLogicamente<T>(DbSet<T> tabela, int id) where T : Registro, IExclusaoLogica =>
        Assert.NotNull(tabela.IgnoreQueryFilters().Single(r => r.Id == id).DeletedAt);

    [Fact]
    public void Raiz_redireciona_para_o_inicio() => Get("/").AssertRedirect("/inicio");

    [Fact]
    public void Lista_tarefas_e_pessoas()
    {
        var pessoa = Pessoa();
        CriarTarefa("Trocar o toner", extra: t => { t.ResponsavelId = pessoa.Id; t.Abertura = new DateOnly(2026, 11, 12); });

        Get("/kanban?visao=tabela").AssertOk().AssertSee("Trocar o toner").AssertSee("12/11/2026").AssertSee("Fulano");
        Get("/pessoas").AssertOk().AssertSee("fulano@exemplo.com");
    }

    [Fact]
    public void Cria_edita_e_exclui_tarefa()
    {
        var pessoa = Pessoa();

        // A abertura e o criador enviados pelo formulário são ignorados: valem sempre o dia da criação e quem está logado.
        Post("/tarefas", new { titulo = "Nova", status = "A fazer", responsavel_id = pessoa.Id, abertura = "2020-01-01", criador_id = pessoa.Id }).AssertRedirect("/kanban#editar-1");
        var tarefa = Banco.Tarefas.Single();
        Assert.Equal("Nova", tarefa.Titulo);
        Assert.Equal(Relogio.Hoje, tarefa.Abertura);
        Assert.Equal(_admin.Id, tarefa.CriadorId);

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Editada", status = "Concluída", responsavel_id = "", abertura = "2020-01-01", criador_id = pessoa.Id, criador = "Falso" }).AssertRedirect($"/kanban#editar-{tarefa.Id}");
        tarefa = Banco.Tarefas.Single();
        Assert.Equal("Editada", tarefa.Titulo);
        Assert.Equal("Concluída", tarefa.Status);
        Assert.Null(tarefa.ResponsavelId);
        Assert.Equal(Relogio.Hoje, tarefa.Abertura);
        Assert.Equal(_admin.Id, tarefa.CriadorId);

        Get("/kanban?visao=tabela").AssertOk()
            .AssertSee("name=\"criador\" disabled", false)
            .AssertSee("&quot;criador&quot;:&quot;Admin de Teste&quot;", false);

        // Criação e cada alteração viram linhas automáticas na conversa, em nome de quem fez.
        var eventos = Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).OrderBy(m => m.Id).ToList();
        Assert.Equal(["Tarefa aberta.", "Título: «Nova» → «Editada»", "Status: A fazer → Concluída", "Responsável: Fulano → ninguém"], eventos.Select(e => e.Texto));
        Assert.Equal([_admin.Id], eventos.Select(e => e.AutorId).Distinct());

        Delete($"/tarefas/{tarefa.Id}").AssertRedirect("/kanban");
        Assert.Equal(0, Banco.Tarefas.Count());
    }

    [Fact]
    public void Tarefa_invalida_volta_com_erros_e_reabre_o_modal()
    {
        var invalida = new { titulo = "", status = "Inventado", responsavel_id = 999 };

        Cliente.DefaultRequestHeaders.Referrer = new Uri("http://localhost/kanban?visao=tabela");
        Post("/tarefas", invalida).AssertRedirect("/kanban?visao=tabela").AssertSessionHasErrors("titulo", "status", "responsavel_id");
        Assert.Equal(0, Banco.Tarefas.Count());

        Post("/tarefas", invalida).Seguir()
            .AssertSee("data-reabrir", false)
            .AssertSee("O campo título é obrigatório.");
    }

    [Fact]
    public void Banco_antigo_prenche_o_criador_pela_abertura()
    {
        Post("/tarefas", new { titulo = "Antiga", status = "A fazer" }).AssertSessionHasNoErrors();
        var tarefa = Banco.Tarefas.Single();
        Assert.Equal(_admin.Id, tarefa.CriadorId);
        Banco.Database.ExecuteSqlRaw("update tarefas set criador_id = null where id = {0}", tarefa.Id);
        Banco.ChangeTracker.Clear();

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Assert.Equal(_admin.Id, Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id).CriadorId);
    }

    [Fact]
    public void Salvar_sem_mudar_nada_nao_gera_evento()
    {
        var pessoa = Pessoa();
        var tarefa = CriarTarefa("Igual", extra: t => t.ResponsavelId = pessoa.Id);

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Igual", status = "A fazer", responsavel_id = pessoa.Id.ToString() }).AssertRedirect($"/kanban#editar-{tarefa.Id}");

        Assert.Equal(0, Banco.Mensagens.Count(m => m.TarefaId == tarefa.Id));
    }

    [Fact]
    public void Lista_de_tarefas_agrupa_por_status()
    {
        foreach (var (status, i) in new[] { "Concluída", "Pausada", "A fazer", "Em andamento", "A fazer" }.Select((s, i) => (s, i)))
        {
            CriarTarefa($"Tarefa {i + 1}", status);
        }

        // Em andamento, depois abertas (a mais antiga primeiro), pausadas e concluídas.
        Get("/kanban?visao=tabela").AssertOk().AssertSeeInOrder("Tarefa 4", "Tarefa 3", "Tarefa 5", "Tarefa 2", "Tarefa 1");
    }

    [Fact]
    public void Conversa_da_tarefa_e_assinada_por_quem_esta_logado()
    {
        var autor = Pessoa();
        var tarefa = CriarTarefa("Com chat");

        Assert.Equal("[]", GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertOk().Corpo);

        // O autor vem do login: um autor_id enviado pelo formulário é ignorado.
        Entrar(autor);
        PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "Olá", autor_id = _admin.Id }).AssertCreated()
            .AssertJsonPath("tipo", "mensagem").AssertJsonPath("texto", "Olá").AssertJsonPath("autor", "Fulano").AssertJsonPath("autor_id", autor.Id);

        PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "" }).AssertUnprocessable().AssertJsonValidationErrors("texto");

        // Excluir o autor (exclusão lógica) mantém a mensagem assinada por ele.
        Entrar(_admin);
        Delete($"/pessoas/{autor.Id}").AssertRedirect("/pessoas");
        var conversa = GetJson($"/tarefas/{tarefa.Id}/mensagens");
        Assert.Single(conversa.Json()!.AsArray());
        conversa.AssertJsonPath("0.autor", "Fulano").AssertJsonPath("0.texto", "Olá");

        // Excluir a tarefa guarda a conversa e registra a exclusão nela; a tarefa some da lista.
        Delete($"/tarefas/{tarefa.Id}");
        Assert.Equal(["Olá", "Tarefa excluída."], Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).OrderBy(m => m.Id).Select(m => m.Texto));
        Get("/kanban?visao=tabela").AssertDontSee("Com chat");
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertNotFound();
    }

    [Fact]
    public void Cria_edita_e_exclui_pessoa()
    {
        Post("/pessoas", new { nome = "Ciclano", email = "ciclano@exemplo.com", papel = "Analista", admin = "0" })
            .AssertRedirect("/pessoas").AssertSessionHasNoErrors();
        var pessoa = PorEmail("ciclano@exemplo.com");
        Assert.Equal(Modelos.Pessoa.Ativa, pessoa.Situacao);
        Assert.False(pessoa.Admin);
        // Salvar sem trocar o e-mail não esbarra no e-mail único.
        Put($"/pessoas/{pessoa.Id}", new { nome = "Ciclano da Silva", email = "ciclano@exemplo.com", papel = "Gestor", admin = "1" })
            .AssertRedirect("/pessoas").AssertSessionHasNoErrors();
        pessoa = PorEmail("ciclano@exemplo.com");
        Assert.Equal("Ciclano da Silva", pessoa.Nome);
        Assert.True(pessoa.Admin);

        Delete($"/pessoas/{pessoa.Id}").AssertRedirect("/pessoas");
        AssertExcluidoLogicamente(Banco.Pessoas, pessoa.Id);
        Assert.Null(Banco.Pessoas.FirstOrDefault(p => p.Id == pessoa.Id));
    }

    [Fact]
    public void Email_de_pessoa_nao_pode_repetir()
    {
        Pessoa();

        Post("/pessoas", new { nome = "Outro", email = "fulano@exemplo.com", papel = "Analista" }).AssertSessionHasErrors("email");

        Assert.Equal(2, Banco.Pessoas.Count()); // só o admin do teste e o Fulano
    }

    [Fact]
    public void Excluir_pessoa_deixa_a_tarefa_sem_responsavel()
    {
        var pessoa = Pessoa();
        var tarefa = CriarTarefa("Órfã", extra: t => t.ResponsavelId = pessoa.Id);

        Delete($"/pessoas/{pessoa.Id}").AssertRedirect("/pessoas");

        // A tarefa guarda quem era, mas a pessoa excluída não aparece mais como responsável.
        Assert.Null(Banco.Tarefas.Include(t => t.Responsavel).Single(t => t.Id == tarefa.Id).Responsavel);
        Get("/kanban?visao=tabela").AssertOk().AssertSee("Órfã");
    }

    [Fact]
    public void Pessoas_em_ordem_alfabetica_sem_ligar_para_acento_ou_maiuscula()
    {
        foreach (var (nome, i) in new[] { "Zeca", "bruno", "Álvaro", "Carla" }.Select((n, i) => (n, i)))
        {
            Pessoa(nome, $"p{i}@exemplo.com");
        }

        Get("/pessoas").AssertOk().AssertSeeInOrder("Álvaro", "bruno", "Carla", "Zeca");
        // A mesma ordem vale para a lista de responsável nas tarefas.
        Get("/kanban?visao=tabela").AssertOk().AssertSeeInOrder("Álvaro", "bruno", "Carla", "Zeca");
    }

    [Fact]
    public void Solicitacao_de_adicao_fica_pendente_ate_ser_aprovada()
    {
        // Mesmo pedindo admin, quem entra por solicitação nunca vira administrador.
        Post("/pessoas", new { nome = "Nova Pessoa", email = "nova@exemplo.com", papel = "Analista", solicitacao = "1", admin = "1" }).AssertRedirect("/pessoas");
        var pessoa = PorEmail("nova@exemplo.com");
        Assert.Equal(Modelos.Pessoa.Pendente, pessoa.Situacao);
        Assert.False(pessoa.Admin);

        // Pendente aparece na tela de pessoas, mas não pode ser responsável por tarefa.
        Get("/pessoas").AssertOk().AssertSee("Nova Pessoa").AssertSee("1 solicitação pendente");
        Get("/kanban?visao=tabela").AssertOk().AssertDontSee("Nova Pessoa");
        Post("/tarefas", new { titulo = "X", status = "A fazer", responsavel_id = pessoa.Id }).AssertSessionHasErrors("responsavel_id");

        Post($"/pessoas/{pessoa.Id}/aprovar").AssertRedirect("/pessoas");
        Assert.Equal(Modelos.Pessoa.Ativa, PorEmail("nova@exemplo.com").Situacao);
        Get("/kanban?visao=tabela").AssertSee("Nova Pessoa");

        // Aprovar de novo quem já é ativa não existe.
        Post($"/pessoas/{pessoa.Id}/aprovar").AssertNotFound();
    }

    [Fact]
    public void Recusar_solicitacao_apaga_o_registro()
    {
        Post("/pessoas", new { nome = "Recusada", email = "r@exemplo.com", papel = "Analista", solicitacao = "1" });
        var pessoa = PorEmail("r@exemplo.com");

        Delete($"/pessoas/{pessoa.Id}").Seguir().AssertSee("Solicitação recusada.");
        Assert.Null(Banco.Pessoas.IgnoreQueryFilters().FirstOrDefault(p => p.Id == pessoa.Id));
    }

    [Fact]
    public void Papeis_sao_cadastrados_em_configuracoes()
    {
        Get("/configuracoes").AssertRedirect("/configuracoes/aparencia");
        Get("/papeis").AssertOk().AssertSeeInOrder("Analista", "Gestor");

        Post("/papeis", new { nome = " Estagiário " }).AssertRedirect("/papeis#editar-3");
        var papel = Banco.Papeis.Single(p => p.Nome == "Estagiário");
        Post("/papeis", new { nome = "Estagiário" }).AssertSessionHasErrors("nome");

        // O papel novo vale para pessoas; um papel que não existe, não.
        Get("/pessoas").AssertSee("Estagiário");
        Post("/pessoas", new { nome = "Ana", email = "ana@exemplo.com", papel = "Inventado" }).AssertSessionHasErrors("papel");
        Post("/pessoas", new { nome = "Ana", email = "ana@exemplo.com", papel = "Estagiário" }).AssertSessionHasNoErrors();
        var ana = PorEmail("ana@exemplo.com");

        // Renomear acompanha quem usa; excluir em uso é barrado.
        Put($"/papeis/{papel.Id}", new { nome = "Trainee" }).AssertSessionHasNoErrors();
        Assert.Equal("Trainee", PorEmail("ana@exemplo.com").Papel);

        // Perfil em uso fica fora da seleção em lote (a exclusão seria barrada); o que ninguém usa entra.
        Get("/papeis")
            .AssertSee("aria-label=\"Selecionar Analista\"", escapar: false)
            .AssertDontSee("aria-label=\"Selecionar Trainee\"", escapar: false);

        Delete($"/papeis/{papel.Id}").Seguir().AssertSee("1 pessoa tem esse perfil");
        Assert.NotNull(Banco.Papeis.FirstOrDefault(p => p.Id == papel.Id));

        var rastreada = Banco.Pessoas.Single(p => p.Id == ana.Id);
        Banco.Excluir(rastreada);
        Banco.SaveChanges();
        Delete($"/papeis/{papel.Id}").AssertRedirect("/papeis");
        AssertExcluidoLogicamente(Banco.Papeis, papel.Id);
    }

    [Fact]
    public void Times_sao_um_crud_e_uma_pessoa_pode_estar_em_varios()
    {
        Get("/times").AssertOk().AssertSee("Nenhum time cadastrado");

        Post("/times", new { nome = " Suporte " }).AssertRedirect("/times#editar-1");
        Post("/times", new { nome = "Infra" }).AssertRedirect("/times#editar-2");
        Post("/times", new { nome = "Suporte" }).AssertSessionHasErrors("nome");
        var suporte = Banco.Times.Single(t => t.Nome == "Suporte");
        var infra = Banco.Times.Single(t => t.Nome == "Infra");
        Get("/times").AssertSeeInOrder("Infra", "Suporte");

        // Vários times, nenhum time, e um time que não existe.
        Post("/pessoas", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista", times = new[] { 999 } }).AssertSessionHasErrors("times.0");
        Post("/pessoas", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista", times = new[] { suporte.Id, infra.Id } }).AssertSessionHasNoErrors();
        var ana = PorEmail("ana@exemplo.com");
        Assert.Equal(["Infra", "Suporte"], ana.Times.Select(t => t.Nome));
        Get("/pessoas").AssertSee("Infra, Suporte");

        Put($"/pessoas/{ana.Id}", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista", times = new[] { infra.Id } }).AssertSessionHasNoErrors();
        Assert.Equal(["Infra"], PorEmail("ana@exemplo.com").Times.Select(t => t.Nome));
        Put($"/pessoas/{ana.Id}", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista" }).AssertSessionHasNoErrors();
        Assert.Empty(PorEmail("ana@exemplo.com").Times);

        // Renomear vale para quem está no time; excluir tira o time das pessoas, sem apagá-las.
        var rastreada = PorEmail("ana@exemplo.com");
        rastreada.Times.Add(Banco.Times.Single(t => t.Id == infra.Id));
        Banco.SaveChanges();
        Put($"/times/{infra.Id}", new { nome = "Infraestrutura" }).AssertRedirect("/times");
        Assert.Equal(["Infraestrutura"], PorEmail("ana@exemplo.com").Times.Select(t => t.Nome));
        Delete($"/times/{infra.Id}").AssertRedirect("/times");
        AssertExcluidoLogicamente(Banco.Times, infra.Id);
        Assert.Empty(PorEmail("ana@exemplo.com").Times);

        // Quem não é administrador vê a lista, mas não mexe nela.
        EntrarComo("Comum", "comum@teste.com", admin: false);
        Get("/times").AssertOk().AssertSee("Suporte").AssertDontSee("Adicionar time");
        Post("/times", new { nome = "Outro" }).AssertForbidden();
        Put($"/times/{suporte.Id}", new { nome = "Outro" }).AssertForbidden();
        Delete($"/times/{suporte.Id}").AssertForbidden();
    }

    [Fact]
    public void Projetos_sao_um_crud_e_uma_pessoa_pode_estar_em_varios()
    {
        Get("/projetos").AssertOk().AssertSee("Nenhum projeto cadastrado");

        Post("/projetos", new { nome = " Portal " }).AssertRedirect("/projetos#editar-1");
        Post("/projetos", new { nome = "Migração" }).AssertRedirect("/projetos#editar-2");
        Post("/projetos", new { nome = "Portal" }).AssertSessionHasErrors("nome");
        var portal = Banco.Projetos.Single(p => p.Nome == "Portal");
        var migracao = Banco.Projetos.Single(p => p.Nome == "Migração");
        Get("/projetos").AssertSeeInOrder("Migração", "Portal");

        Post("/pessoas", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista", projetos = new[] { 999 } }).AssertSessionHasErrors("projetos.0");
        Post("/pessoas", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista", projetos = new[] { portal.Id, migracao.Id } }).AssertSessionHasNoErrors();
        var ana = PorEmail("ana@exemplo.com");
        Assert.Equal(["Migração", "Portal"], ana.Projetos.Select(p => p.Nome));
        Get("/pessoas").AssertSee("Migração, Portal");

        Put($"/pessoas/{ana.Id}", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista", projetos = new[] { migracao.Id } }).AssertSessionHasNoErrors();
        Assert.Equal(["Migração"], PorEmail("ana@exemplo.com").Projetos.Select(p => p.Nome));
        Put($"/pessoas/{ana.Id}", new { nome = "Ana", email = "ana@exemplo.com", papel = "Analista" }).AssertSessionHasNoErrors();
        Assert.Empty(PorEmail("ana@exemplo.com").Projetos);

        var rastreada = PorEmail("ana@exemplo.com");
        rastreada.Projetos.Add(Banco.Projetos.Single(p => p.Id == migracao.Id));
        Banco.SaveChanges();
        Put($"/projetos/{migracao.Id}", new { nome = "Migração de dados" }).AssertRedirect("/projetos");
        Assert.Equal(["Migração de dados"], PorEmail("ana@exemplo.com").Projetos.Select(p => p.Nome));
        Delete($"/projetos/{migracao.Id}").AssertRedirect("/projetos");
        AssertExcluidoLogicamente(Banco.Projetos, migracao.Id);
        Assert.Empty(PorEmail("ana@exemplo.com").Projetos);

        EntrarComo("Comum", "comum@teste.com", admin: false);
        Get("/projetos").AssertOk().AssertSee("Portal").AssertDontSee("Adicionar projeto");
        Post("/projetos", new { nome = "Outro" }).AssertForbidden();
        Put($"/projetos/{portal.Id}", new { nome = "Outro" }).AssertForbidden();
        Delete($"/projetos/{portal.Id}").AssertForbidden();
    }

    [Fact]
    public void Tarefa_pode_ter_projeto_e_as_listas_trazem_a_barra_de_filtros()
    {
        var portal = new Projeto { Nome = "Portal" };
        var suporte = new Time { Nome = "Suporte" };
        var admin = PorEmail("admin@teste.com");
        admin.Projetos.Add(portal);
        admin.Times.Add(suporte);
        Banco.SaveChanges();

        Post("/tarefas", new { titulo = "Com projeto", status = "A fazer", projeto_id = 999 }).AssertSessionHasErrors("projeto_id");
        Post("/tarefas", new { titulo = "Com projeto", status = "A fazer", projeto_id = portal.Id }).AssertSessionHasNoErrors();
        var tarefa = Banco.Tarefas.Include(t => t.Projeto).Single();
        Assert.Equal("Portal", tarefa.Projeto!.Nome);

        // A barra de filtros vem em toda lista; a coluna que começa escolhida e os valores vêm da tabela.
        Get("/kanban?visao=tabela").AssertOk()
            .AssertSee("data-coluna-padrao=\"Status\"", false)
            .AssertSee("data-abas=\"Em andamento|Em revisão|A fazer|Backlog|Pausada|Concluída\"", false)
            .AssertSee("data-valores=\"A fazer\"", false);
        Get("/pessoas").AssertOk()
            .AssertSee("data-coluna-padrao=\"Times\"", false)
            .AssertSee("data-valores=\"Suporte\"", false)
            .AssertSee("data-valores=\"Portal\"", false)
            .AssertSee("data-valores=\"Gestor|Admin\"", false);
        foreach (var tela in new[] { "/times", "/projetos", "/papeis", "/configuracoes/passkeys" })
        {
            Get(tela).AssertOk().AssertSee("data-filtros", false).AssertSee("data-filtro-busca", false);
        }

        // Tirar o projeto fica registrado na conversa; excluir o projeto não apaga a tarefa.
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Com projeto", status = "A fazer", projeto_id = "" }).AssertSessionHasNoErrors();
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Projeto: Portal → nenhum");
        // (No PHP, o update daqui não gravava nada: o model em memória já tinha esse projeto_id.)
        Banco.Tarefas.Where(t => t.Id == tarefa.Id).ExecuteUpdate(s => s.SetProperty(t => t.ProjetoId, portal.Id));
        Delete($"/projetos/{portal.Id}").AssertRedirect("/projetos");
        Assert.Null(Banco.Tarefas.Include(t => t.Projeto).Single(t => t.Id == tarefa.Id).Projeto);
    }

    [Fact]
    public void Mensagem_aceita_anexos_e_so_quem_esta_logado_os_abre()
    {
        Post("/tarefas", new { titulo = "Com anexo", status = "A fazer" });
        var tarefa = Banco.Tarefas.Single();
        var url = $"/tarefas/{tarefa.Id}/mensagens";

        // Nem texto nem arquivo: recusada. Arquivo demais ou grande demais: também.
        PostJson(url, new { }).AssertUnprocessable().AssertJsonValidationErrors("texto");
        var muitos = Enumerable.Range(0, Anexo.MaximoPorMensagem + 1).Select(_ => ("anexos[]", "a.txt", new byte[1024]));
        PostMultipart(url, null, muitos).AssertUnprocessable().AssertJsonValidationErrors("anexos");
        PostMultipart(url, null, [("anexos[]", "grande.bin", new byte[(Anexo.LimiteEmKb() + 1) * 1024])]).AssertUnprocessable().AssertJsonValidationErrors("anexos.0");
        Assert.Equal(0, Banco.Anexos.Count());

        // Só anexos, sem texto: uma imagem (com miniatura) e um arquivo qualquer.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        var resposta = PostMultipart(url, null, [("anexos[]", "print.png", png), ("anexos[]", "pagina.html", Encoding.UTF8.GetBytes("<script>alert(1)</script>"))])
            .AssertCreated()
            .AssertJsonPath("texto", "")
            .AssertJsonPath("anexos.0.nome", "print.png").AssertJsonPath("anexos.0.imagem", true)
            .AssertJsonPath("anexos.1.nome", "pagina.html").AssertJsonPath("anexos.1.imagem", false);

        var anexos = Banco.Anexos.OrderBy(a => a.Id).ToList();
        var (imagem, pagina) = (anexos[0], anexos[1]);
        Assert.True(File.Exists(Path.Combine(Disco, imagem.Caminho)));
        Assert.True(File.Exists(Path.Combine(Disco, pagina.Caminho)));
        Assert.DoesNotContain("pagina", pagina.Caminho); // o nome original não vira caminho
        GetJson(url).AssertJsonPath("1.anexos.0.url", resposta.Json("anexos.0.url")!.ToString());

        // A imagem abre no navegador; o HTML é sempre baixado, nunca exibido como página.
        Get($"/anexos/{imagem.Id}").AssertOk().AssertHeader("Content-Type", "image/png");
        var baixado = Get($"/anexos/{pagina.Id}").AssertOk().AssertHeader("X-Content-Type-Options", "nosniff");
        Assert.StartsWith("attachment", baixado.Cabecalho("Content-Disposition"));
        Assert.Equal("application/octet-stream", baixado.Cabecalho("Content-Type"));

        // Excluir a tarefa (exclusão lógica) guarda os arquivos e os registros deles.
        Delete($"/tarefas/{tarefa.Id}");
        AssertExcluidoLogicamente(Banco.Tarefas, tarefa.Id);
        Assert.True(File.Exists(Path.Combine(Disco, imagem.Caminho)));
        Assert.Equal(2, Banco.Anexos.Count());

        Sair();
        Get($"/anexos/{imagem.Id}").AssertRedirect("/entrar");
    }

    [Fact]
    public void Tarefa_guarda_descricao_sem_criar_mensagem()
    {
        var outra = CriarTarefa("Outra");
        var ana = CriarPessoa("Ana", "ana@teste.com");

        // Recusada: a tarefa não fica; o texto volta no formulário.
        Post("/tarefas", new { titulo = "Longa", status = "A fazer", descricao = new string('x', Tarefa.MaximoDaDescricao + 1) }).AssertSessionHasErrors("descricao");
        Assert.Equal(1, Banco.Tarefas.Count());

        // A descrição é campo da tarefa: não cria mensagem, relação nem notificação.
        var texto = $"**Trava** ao salvar, @ana, como na #{outra.Id}";
        Post("/tarefas", new { titulo = "Descrita", status = "A fazer", _relacionadas = "1", descricao = texto }).AssertRedirect("/kanban#editar-2");
        var tarefa = Banco.Tarefas.Single(t => t.Titulo == "Descrita");
        Assert.Equal(texto, tarefa.Descricao);
        Assert.Equal("Tarefa aberta.", Assert.Single(Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id)).Texto);
        Assert.Empty(Banco.IdsRelacionadas(tarefa.Id));
        Assert.Empty(Banco.Notificacoes.ToList());

        // Só espaços = sem descrição.
        Post("/tarefas", new { titulo = "Sem descrição", status = "A fazer", descricao = "  " }).AssertSessionHasNoErrors();
        Assert.Null(Banco.Tarefas.Single(t => t.Titulo == "Sem descrição").Descricao);

        // Editar a descrição a grava, aparece no data-editar e vira linha automática.
        Put($"/tarefas/{tarefa.Id}", new { titulo = tarefa.Titulo, status = tarefa.Status, descricao = "Texto novo" }).AssertSessionHasNoErrors();
        tarefa = Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id);
        Assert.Equal("Texto novo", tarefa.Descricao);
        Assert.Equal("Descrição alterada.", Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).OrderBy(m => m.Id).Last().Texto);
        Get("/kanban").AssertOk().AssertSee("&quot;descricao&quot;:&quot;Texto novo&quot;", false);
    }

    [Fact]
    public void Criar_tarefa_com_descricao_nao_exige_tarefas_comentar()
    {
        Banco.Papeis.Add(new Papel { Nome = "Abre", Permissoes = ["tarefas.ver", "tarefas.criar"] });
        Banco.SaveChanges();
        EntrarComo("Rui", "rui@teste.com", "Abre", admin: false);

        Get("/kanban").AssertOk().AssertSee("name=\"descricao\"", false);
        Post("/tarefas", new { titulo = "X", status = "A fazer", descricao = "oi" }).AssertSessionHasNoErrors();
        Assert.Equal("oi", Banco.Tarefas.Single(t => t.Titulo == "X").Descricao);
        Assert.DoesNotContain(Banco.Mensagens.ToList(), m => m.Texto == "oi");
    }

    [Fact]
    public void Conversa_exportada_em_json_com_eventos_e_nomes_dos_anexos()
    {
        var tarefa = CriarTarefa("Impressora");
        Banco.UsuarioAtualId = _admin.Id;
        Banco.RegistrarEvento(tarefa.Id, "Status: A fazer → Em andamento");
        Banco.Mensagens.Add(new Mensagem
        {
            TarefaId = tarefa.Id, Texto = "Troquei o cabo.", AutorId = _admin.Id,
            Anexos = [new Anexo { Nome = "foto.png", Caminho = "anexos/x", Tipo = "image/png", Tamanho = 1 }],
        });
        Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = "Obrigado!", AutorNome = "Cliente <c@x.com>" });
        Banco.SaveChanges();

        var exportada = Get($"/tarefas/{tarefa.Id}/mensagens/exportar").AssertOk()
            .AssertHeader("Content-Disposition", $"attachment; filename=\"tarefa-{tarefa.Numero()}.json\"")
            .AssertJsonPath("tarefa.numero", tarefa.Numero()).AssertJsonPath("tarefa.titulo", "Impressora").AssertJsonPath("tarefa.status", "A fazer")
            .AssertJsonPath("mensagens.0.tipo", Mensagem.TipoEvento)
            .AssertJsonPath("mensagens.0.texto", "Status: A fazer → Em andamento")
            .AssertJsonPath("mensagens.1.autor", "Admin de Teste")
            .AssertJsonPath("mensagens.1.anexos", (Func<System.Text.Json.Nodes.JsonNode?, bool>)(n => n!.ToJsonString() == "[\"foto.png\"]"))
            .AssertJsonPath("mensagens.2.autor", "Cliente <c@x.com>")
            .AssertJsonPath("mensagens.2.texto", "Obrigado!");
        Assert.Equal(3, exportada.Json("mensagens")!.AsArray().Count);
    }

    [Fact]
    public void Tarefa_exportada_em_json_leva_todos_os_campos()
    {
        var bruno = Pessoa();
        var projeto = new Projeto { Nome = "Portal", Quadros = [Quadro.Novo(0, "Principal")] };
        var sprint = new Sprint { Nome = "Sprint 1", Inicio = Relogio.Hoje, Fim = Relogio.Hoje };
        Banco.AddRange(projeto, sprint);
        Banco.SaveChanges();
        var outra = CriarTarefa("Cabo novo");
        Post("/tarefas", new
        {
            titulo = "Impressora", descricao = "Não imprime", status = "A fazer", triagem = "Urgente + Importante", responsavel_id = bruno.Id,
            projeto_id = projeto.Id, sprint_id = sprint.Id, prazo = "05/12/2020", tags = "rede, infra",
            _checklist = "1", checklist = new[] { "[x] Ligar", "[ ] Testar" }, _relacionadas = "1", relacionadas = new[] { outra.Id },
        }).AssertSessionHasNoErrors();
        var tarefa = Banco.Tarefas.Single(t => t.Titulo == "Impressora");

        var exportada = Get($"/tarefas/{tarefa.Id}/mensagens/exportar").AssertOk()
            .AssertJsonPath("tarefa.descricao", "Não imprime").AssertJsonPath("tarefa.triagem", "Urgente + Importante")
            .AssertJsonPath("tarefa.responsavel", bruno.Nome).AssertJsonPath("tarefa.criador", _admin.Nome)
            .AssertJsonPath("tarefa.projeto", "Portal").AssertJsonPath("tarefa.quadro", "Principal").AssertJsonPath("tarefa.coluna", "A fazer")
            .AssertJsonPath("tarefa.sprint", "Sprint 1").AssertJsonPath("tarefa.abertura", Texto.Data(Relogio.Hoje))
            .AssertJsonPath("tarefa.prazo", "05/12/2020").AssertJsonPath("tarefa.atrasada", true)
            .AssertJsonPath("tarefa.relacionadas.0.numero", outra.Numero()).AssertJsonPath("tarefa.relacionadas.0.titulo", "Cabo novo");
        Assert.Equal("[\"rede\",\"infra\"]", exportada.Json("tarefa.tags")!.ToJsonString());
        Assert.Equal("[\"[x] Ligar\",\"[ ] Testar\"]", exportada.Json("tarefa.checklist")!.ToJsonString());
        Assert.NotNull(exportada.Json("tarefa.criada_em"));
        Assert.NotNull(exportada.Json("tarefa.atualizada_em"));

        // Sem nada preenchido, as chaves continuam lá, vazias.
        var vazia = Get($"/tarefas/{outra.Id}/mensagens/exportar").AssertJsonPath("tarefa.projeto", null).AssertJsonPath("tarefa.prazo", null);
        Assert.True(vazia.Json("tarefa")!.AsObject().ContainsKey("prazo"));
    }

    [Fact]
    public void Mensagem_em_markdown_ou_html_chega_higienizada()
    {
        var tarefa = CriarTarefa("Impressora");
        var url = $"/tarefas/{tarefa.Id}/mensagens";

        // Em texto puro, escolhido em Aparência, nada vira HTML e não há barra de formatação.
        Put("/configuracoes/aparencia", new { formato_texto = "texto" }).AssertSessionHasNoErrors();
        PostJson(url, new { texto = "**oi**" }).AssertCreated().AssertJsonPath("html", null);
        Get("/kanban?visao=tabela").AssertDontSee("data-ferramentas", false);

        Put("/configuracoes/aparencia", new { formato_texto = "rtf" }).AssertSessionHasErrors("formato_texto");
        Put("/configuracoes/aparencia", new { formato_texto = "markdown" }).AssertSessionHasNoErrors();
        Get("/kanban?visao=tabela").AssertSee("data-ferramentas=\"markdown\"", false).AssertSee("aria-label=\"Lista numerada\"", false);
        var html = PostJson(url, new { texto = "**oi** <script>alert(1)</script> [x](javascript:alert(1))\nhttps://a.b" }).AssertCreated().Json("html")!.ToString();
        Assert.Contains("<strong>oi</strong>", html);
        Assert.Contains("<br", html); // Enter quebra a linha
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("javascript:", html);

        Put("/configuracoes/aparencia", new { formato_texto = "html" }).AssertSessionHasNoErrors();
        html = PostJson(url, new { texto = "<b>oi</b><img src=x onerror=alert(1)><a href=\"https://a.b\" onclick=\"x()\">l</a>" }).AssertCreated().Json("html")!.ToString();
        Assert.Contains("<b>oi</b>", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("onclick", html);
        Assert.Contains("rel=\"noopener noreferrer\"", html);

        // Cada mensagem guarda o formato em que foi escrita.
        GetJson(url).AssertJsonPath("0.html", null).AssertJsonPath("1.html", (Func<System.Text.Json.Nodes.JsonNode?, bool>)(h => h!.ToString().Contains("<strong>oi</strong>")));
        Get($"{url}/exportar").AssertJsonPath("mensagens.1.formato", "markdown");
    }

    [Fact]
    public void Quem_nunca_escolheu_o_formato_escreve_em_markdown_com_a_barra()
    {
        var tarefa = CriarTarefa("Impressora");

        Get("/kanban?visao=tabela").AssertSee("data-ferramentas=\"markdown\"", false);
        Assert.Contains("<strong>oi</strong>", PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "**oi**" }).AssertCreated().Json("html")!.ToString());
        Get("/configuracoes/aparencia").AssertSee("value=\"markdown\" checked", false);
    }

    [Fact]
    public void Modo_do_chat_e_escolhido_em_aparencia()
    {
        Get("/kanban?visao=tabela").AssertSee("data-chat=\"baloes\"", false);
        Get("/configuracoes/aparencia").AssertOk().AssertSee("Modo do chat").AssertSee("Balões").AssertSee("Lista");

        Put("/configuracoes/aparencia", new { paleta = "verde-preto", modo_chat = "irc" }).AssertSessionHasErrors("modo_chat");
        Put("/configuracoes/aparencia", new { paleta = "verde-preto", modo_chat = "lista" }).AssertSessionHasNoErrors();
        Get("/kanban?visao=tabela").AssertSee("data-chat=\"lista\"", false);

        // Salvar só a paleta não desfaz o modo escolhido.
        Put("/configuracoes/aparencia", new { paleta = "" }).AssertSessionHasNoErrors();
        Assert.Equal("lista", PorEmail("admin@teste.com").ModoChat);
    }

    [Fact]
    public void Aparencias_dos_usuarios_sao_um_crud_que_todos_podem_usar()
    {
        var admin = PorEmail("admin@teste.com");
        Get("/configuracoes/aparencia").AssertOk()
            .AssertSeeInOrder("Aparências fixas", "Aparências dos usuários", "Nenhuma ainda")
            .AssertDontSee("Personalizada");

        // Duas cores válidas e diferentes entre si; contraste moderado é escolha da pessoa.
        Post("/configuracoes/aparencias", new { nome = "", cor_fundo = "#000000", cor_texto = "#ffffff" }).AssertSessionHasErrors("nome");
        Post("/configuracoes/aparencias", new { nome = "Torta", cor_fundo = "azul", cor_texto = "#ffffff" }).AssertSessionHasErrors("cor_fundo");
        Post("/configuracoes/aparencias", new { nome = "Sumida", cor_fundo = "#102030", cor_texto = "#112233" }).AssertSessionHasErrors("cor_texto");
        Post("/configuracoes/aparencias", new { nome = " Terra ", cor_fundo = "#846A59", cor_texto = "#FDA85F" }).AssertRedirect("/configuracoes/aparencia#editar-1");
        var terra = Banco.Aparencias.Single();
        Assert.Equal(("Terra", "#846a59", "#fda85f", (int?)admin.Id), (terra.Nome, terra.CorFundo, terra.CorTexto, terra.PessoaId));

        // Quem cria já passa a usar; a página sai com as duas cores.
        Assert.Equal(terra.Id, PorEmail("admin@teste.com").AparenciaId);
        Get("/kanban?visao=tabela").AssertSee("data-paleta=\"usuario\"", false)
            .AssertSee("--cor-fundo: #846a59; --cor-texto: #fda85f; color-scheme: dark;", false);

        // Escolher uma fixa larga a de usuário, e vice-versa.
        Put("/configuracoes/aparencia", new { paleta = "verde-preto" }).AssertSessionHasNoErrors();
        Assert.Equal(("verde-preto", (int?)null), (PorEmail("admin@teste.com").Paleta, PorEmail("admin@teste.com").AparenciaId));
        Get("/kanban?visao=tabela").AssertSee("data-paleta=\"verde-preto\"", false).AssertDontSee("--cor-fundo", false);
        Put("/configuracoes/aparencia", new { paleta = "usuario-999" }).AssertSessionHasErrors("paleta");
        Put("/configuracoes/aparencia", new { paleta = "personalizada" }).AssertSessionHasErrors("paleta");

        // Outra pessoa, sem ser administradora: usa a aparência alheia, mas não a altera; cuida só da dela.
        var comum = EntrarComo("Comum", "comum@teste.com", admin: false);
        Get("/configuracoes/aparencia").AssertSee("Terra").AssertSee("Criada por Admin de Teste").AssertDontSee("data-editar=", false);
        Put("/configuracoes/aparencia", new { paleta = $"usuario-{terra.Id}" }).AssertSessionHasNoErrors();
        Assert.Equal(((string?)null, (int?)terra.Id), (PorEmail("comum@teste.com").Paleta, PorEmail("comum@teste.com").AparenciaId));
        Put($"/configuracoes/aparencias/{terra.Id}", new { nome = "Minha", cor_fundo = "#000000", cor_texto = "#ffffff" }).AssertForbidden();
        Delete($"/configuracoes/aparencias/{terra.Id}").AssertForbidden();

        Post("/configuracoes/aparencias", new { nome = "Papel", cor_fundo = "#fff8e7", cor_texto = "#3b2f2f" }).AssertSessionHasNoErrors();
        var papel = Banco.Aparencias.Single(a => a.Nome == "Papel");
        Get("/kanban?visao=tabela").AssertSee("color-scheme: light;", false); // fundo claro troca o esquema
        Get("/configuracoes/aparencia").AssertSee("data-editar=", false);
        Put($"/configuracoes/aparencias/{papel.Id}", new { nome = "Papel velho", cor_fundo = "#fff8e7", cor_texto = "#3b2f2f" }).AssertSessionHasNoErrors();
        Assert.Equal("Papel velho", Banco.Aparencias.Single(a => a.Id == papel.Id).Nome);

        // Administrador altera a de qualquer um; excluir devolve quem a usava para a automática.
        Entrar(admin);
        Put($"/configuracoes/aparencias/{papel.Id}", new { nome = "Papel", cor_fundo = "#fff8e7", cor_texto = "#000000" }).AssertSessionHasNoErrors();
        Delete($"/configuracoes/aparencias/{papel.Id}").AssertRedirect("/configuracoes/aparencia");
        var depois = Banco.Pessoas.Include(p => p.Aparencia).Single(p => p.Id == comum.Id);
        Assert.Null(depois.Paleta);
        Assert.Null(depois.Aparencia);
        Assert.Equal(["Terra"], Banco.Aparencias.Select(a => a.Nome));
    }

    [Fact]
    public void Triagem_e_uma_lista_fixa_e_a_tabela_mostra_so_a_cor()
    {
        Assert.False(Banco.TemTabela("triagens"));
        Assert.False(Banco.TemColuna("tarefas", "triagem_id"));
        Get("/triagens").AssertNotFound();

        Post("/tarefas", new { titulo = "Triada", status = "A fazer", triagem = "Urgente + Não importante" }).AssertSessionHasNoErrors();
        Get("/kanban?visao=tabela").AssertOk()
            .AssertSee("class=\"triagem-cor\" style=\"background: #f9a825\" title=\"Urgente &#x2B; Não importante\"", false)
            .AssertSee("<option>Urgente &#x2B; Não importante</option>", false);
    }

    [Fact]
    public void Modal_da_tarefa_fecha_com_cancelar_e_exclui_so_com_permissao()
    {
        Get("/kanban").AssertOk()
            .AssertSee("data-titulo-editar=\"Tarefa\"", false)
            .AssertSee("<button class=\"botao\" type=\"button\" data-cancelar><svg class=\"icone\" aria-hidden=\"true\"><use href=\"#i-fechar\"/></svg>Cancelar</button>", false)
            .AssertSee("form=\"excluir-tarefa\" data-excluir hidden", false)
            .AssertSee("<form id=\"excluir-tarefa\" method=\"post\" hidden", false);

        Banco.Papeis.Add(new Papel { Nome = "Sem excluir", Permissoes = ["tarefas.ver", "tarefas.editar"] });
        Banco.SaveChanges();
        EntrarComo("Sem Excluir", "sem.excluir@exemplo.com", "Sem excluir", admin: false);
        Get("/kanban").AssertOk().AssertDontSee("excluir-tarefa", false);
    }

    [Fact]
    public void Sprints_sao_um_crud_e_a_tarefa_pertence_a_uma()
    {
        Get("/sprints").AssertOk().AssertSee("Nenhuma sprint cadastrada");
        var ontem = Data(Relogio.Hoje.AddDays(-1));
        var amanha = Data(Relogio.Hoje.AddDays(1));

        // Datas em dia/mês/ano; o fim não pode vir antes do início.
        Post("/sprints", new { nome = "Sprint 1", inicio = amanha, fim = ontem }).AssertSessionHasErrors("fim");
        Post("/sprints", new { nome = "Sprint 1", inicio = "31/02/2026", fim = amanha }).AssertSessionHasErrors("inicio");
        Post("/sprints", new { nome = " Sprint 1 ", objetivo = "Entregar o portal", inicio = ontem, fim = amanha }).AssertRedirect("/sprints#editar-1");
        Post("/sprints", new { nome = "Sprint 1", inicio = ontem, fim = amanha }).AssertSessionHasErrors("nome");
        var sprint = Banco.Sprints.Single();
        Assert.Equal(("Sprint 1", "Entregar o portal", "Em andamento"), (sprint.Nome, sprint.Objetivo, sprint.Situacao()));
        Get("/sprints").AssertSee($"href=\"/sprints/{sprint.Id}\">Sprint atual", false);

        // A situação sai das datas.
        sprint.Inicio = Relogio.Hoje.AddDays(2);
        sprint.Fim = Relogio.Hoje.AddDays(9);
        Banco.SaveChanges();
        Assert.Equal("Planejada", sprint.Situacao());
        Put($"/sprints/{sprint.Id}", new { nome = "Sprint 1", objetivo = "", inicio = "01/01/2020", fim = "15/01/2020" }).AssertRedirect("/sprints");
        sprint = Banco.Sprints.Single();
        Assert.Equal(("Encerrada", "01/01 a 15/01/2020", (string?)null), (sprint.Situacao(), sprint.Periodo(), sprint.Objetivo));

        // Na tarefa: escolhe-se no modal, aparece na tabela, e a sprint conta as concluídas.
        Post("/tarefas", new { titulo = "Na sprint", status = "A fazer", sprint_id = 999 }).AssertSessionHasErrors("sprint_id");
        Post("/tarefas", new { titulo = "Na sprint", status = "Concluída", sprint_id = sprint.Id }).AssertSessionHasNoErrors();
        Post("/tarefas", new { titulo = "Também", status = "A fazer", sprint_id = sprint.Id }).AssertSessionHasNoErrors();
        var tarefa = Banco.Tarefas.Single(t => t.Titulo == "Na sprint");
        Get("/kanban?visao=tabela").AssertOk().AssertSee("Sprint 1 (01/01 a 15/01/2020)");
        Get("/sprints").AssertSee("1 de 2 concluídas").AssertSee("Encerrada");

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Na sprint", status = "Concluída", sprint_id = "" }).AssertSessionHasNoErrors();
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Sprint: Sprint 1 → nenhuma");

        // Excluir a sprint não apaga as tarefas dela.
        Delete($"/sprints/{sprint.Id}").AssertRedirect("/sprints");
        Assert.Equal([null, null], Banco.Tarefas.Include(t => t.Sprint).OrderBy(t => t.Id).Select(t => t.Sprint).ToList());

        EntrarComo("Comum", "comum@teste.com", admin: false);
        Get("/sprints").AssertOk().AssertDontSee("Adicionar sprint");
        Post("/sprints", new { nome = "Outra", inicio = ontem, fim = amanha }).AssertForbidden();
    }

    [Fact]
    public void Tarefa_com_prazo_vencido_aparece_como_atrasada()
    {
        var hoje = Relogio.Hoje.ToString("yyyy-MM-dd");
        var ontem = Relogio.Hoje.AddDays(-1).ToString("yyyy-MM-dd");

        Post("/tarefas", new { titulo = "Vence hoje", status = "A fazer", prazo = hoje }).AssertSessionHasNoErrors();
        Post("/tarefas", new { titulo = "Sem prazo", status = "A fazer", prazo = "" }).AssertSessionHasNoErrors();
        Post("/tarefas", new { titulo = "Prazo torto", status = "A fazer", prazo = "amanhã" }).AssertSessionHasErrors("prazo");
        // A tela manda dia/mês/ano (nunca mês/dia): 05/12 é 5 de dezembro, e 31/02 não existe.
        Post("/tarefas", new { titulo = "Formato brasileiro", status = "A fazer", prazo = "05/12/2026" }).AssertSessionHasNoErrors();
        Assert.Equal(new DateOnly(2026, 12, 5), Banco.Tarefas.Single(t => t.Titulo == "Formato brasileiro").Prazo);
        Post("/tarefas", new { titulo = "Dia que não existe", status = "A fazer", prazo = "31/02/2026" }).AssertSessionHasErrors("prazo");
        // (O JSON do PHP escapava a barra: 05\/12\/2026; o daqui não precisa.)
        Get("/kanban?visao=tabela").AssertSee("placeholder=\"dd/mm/aaaa\"", false).AssertSee("&quot;prazo&quot;:&quot;05/12/2026&quot;", false);
        var brasileira = Banco.Tarefas.Single(t => t.Titulo == "Formato brasileiro");
        Banco.Excluir(brasileira);
        Banco.SaveChanges();

        var tarefa = Banco.Tarefas.Single(t => t.Titulo == "Vence hoje");
        Assert.False(tarefa.Atrasada()); // o dia do prazo ainda conta como em dia
        Assert.Null(Banco.Tarefas.Single(t => t.Titulo == "Sem prazo").Prazo);
        Get("/kanban?visao=tabela").AssertOk().AssertSee(Data(Relogio.Hoje)).AssertDontSee("status atrasada", false);

        // Mudar o prazo para ontem deixa atrasada e fica registrado na conversa.
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Vence hoje", status = "A fazer", prazo = ontem }).AssertSessionHasNoErrors();
        Assert.True(Banco.Tarefas.Single(t => t.Id == tarefa.Id).Atrasada());
        Get("/kanban?visao=tabela").AssertSee("status atrasada", false);
        Assert.Equal($"Prazo: {Data(Relogio.Hoje)} → {Data(Relogio.Hoje.AddDays(-1))}",
            Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).OrderByDescending(m => m.Id).First().Texto);

        // A data passa sozinha: o atrasada é calculado na hora, não guardado.
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Vence hoje", status = "A fazer", prazo = hoje });
        Assert.False(Banco.Tarefas.Single(t => t.Id == tarefa.Id).Atrasada());
        Assert.True(new Tarefa { Status = "A fazer", Prazo = Relogio.Hoje.AddDays(-1) }.Atrasada());

        // Concluída nunca é atrasada, e tirar o prazo também tira a etiqueta.
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Vence hoje", status = "Concluída", prazo = ontem });
        Assert.False(Banco.Tarefas.Single(t => t.Id == tarefa.Id).Atrasada());
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Vence hoje", status = "A fazer", prazo = "" });
        Assert.Null(Banco.Tarefas.Single(t => t.Id == tarefa.Id).Prazo);
        Get("/kanban?visao=tabela").AssertDontSee("status atrasada", false);
    }

    [Fact]
    public void Diretrizes_so_se_criam_e_excluem_e_aparecem_na_conversa_da_tarefa()
    {
        Get("/diretrizes").AssertOk().AssertSee("Nenhuma diretriz cadastrada");
        var projeto = new Projeto { Nome = "Portal" };
        Banco.Projetos.Add(projeto);
        Banco.SaveChanges();

        Post("/diretrizes", new { titulo = " " }).AssertSessionHasErrors("titulo");
        Post("/diretrizes", new { titulo = "X", projetos = new[] { 999 } }).AssertSessionHasErrors("projetos.0");
        Post("/diretrizes", new { titulo = "API v2", projetos = new[] { projeto.Id } }).AssertRedirect("/diretrizes");
        Post("/diretrizes", new { titulo = " Usar skeleton loading ", descricao = "**Sempre**<script>alert(1)</script>" }).AssertRedirect("/diretrizes");

        var global = Banco.Diretrizes.Single(d => d.Titulo == "Usar skeleton loading");
        var doPortal = Banco.Diretrizes.Include(d => d.Projetos).Single(d => d.Titulo == "API v2");
        Assert.Equal([projeto.Id], doPortal.Projetos.Select(p => p.Id));
        // A mais nova primeiro; a última linha tem projeto e o modal continua listando os projetos.
        Get("/diretrizes").AssertSeeInOrder("Usar skeleton loading", "Todos os projetos", "API v2", "Portal")
            .AssertSee($"name=\"projetos[]\" value=\"{projeto.Id}\"", false)
            .AssertSee("<strong>Sempre</strong>", false).AssertDontSee("<script>alert", false);

        // Sem edição.
        Put($"/diretrizes/{global.Id}", new { titulo = "Outra" }).AssertStatus(405);

        // Na tarefa vêm todas, com os projetos de cada uma, para o chat.js filtrar.
        Get("/kanban?visao=tabela").AssertOk()
            .AssertSee($"data-projetos=\"\" data-criada=\"{Relogio.Hoje:yyyy-MM-dd}\"", false)
            .AssertSee($"data-projetos=\"{projeto.Id}\"", false);

        // Projeto excluído: a diretriz continua presa a ele, não vira "para todos".
        var rastreado = Banco.Projetos.Single(p => p.Id == projeto.Id);
        Banco.Excluir(rastreado);
        Banco.SaveChanges();
        Banco.ChangeTracker.Clear();
        Assert.Equal([projeto.Id], Banco.Diretrizes.IgnoreQueryFilters().Include(d => d.Projetos).Single(d => d.Id == doPortal.Id).Projetos.Select(p => p.Id));
        Get("/diretrizes").AssertSee("Projeto excluído");

        Delete($"/diretrizes/{global.Id}").AssertRedirect("/diretrizes");
        AssertExcluidoLogicamente(Banco.Diretrizes, global.Id);
        Get("/kanban?visao=tabela").AssertDontSee("Usar skeleton loading");

        // O Analista não tem as permissões: não vê a aba, mas lê as diretrizes na tarefa.
        EntrarComo("Comum", "comum@teste.com", "Analista", admin: false);
        Get("/diretrizes").AssertForbidden();
        Post("/diretrizes", new { titulo = "Outra" }).AssertForbidden();
        Get("/kanban?visao=tabela").AssertOk().AssertSee("API v2").AssertDontSee("href=\"/diretrizes\"", false);
    }

    [Fact]
    public void Diretriz_com_times_so_aparece_para_quem_e_de_um_deles()
    {
        var (infra, dev) = (new Time { Nome = "Infra" }, new Time { Nome = "Dev" });
        Banco.Times.AddRange(infra, dev);
        Banco.Papeis.Add(new Papel { Nome = "Leitor", Permissoes = [.. Papel.Padrao, "diretrizes.ver"] });
        Banco.SaveChanges();

        Post("/diretrizes", new { titulo = "X", times = new[] { 999 } }).AssertSessionHasErrors("times.0");
        Post("/diretrizes", new { titulo = "Senha do cofre", times = new[] { infra.Id } }).AssertRedirect("/diretrizes");
        Post("/diretrizes", new { titulo = "Regra geral" }).AssertRedirect("/diretrizes");

        void Confere(string url, bool ve)
        {
            var pagina = Get(url).AssertOk().AssertSee("Regra geral");
            if (ve) pagina.AssertSee("Senha do cofre"); else pagina.AssertDontSee("Senha do cofre");
        }

        // O admin lê todas, mesmo sem time.
        Confere("/diretrizes", true);
        Confere("/kanban", true);

        EntrarComo("De dentro", "dentro@teste.com", "Leitor", admin: false, extra: p => p.Times.Add(Banco.Times.Single(t => t.Id == infra.Id)));
        Confere("/diretrizes", true);
        Confere("/kanban", true);

        EntrarComo("De fora", "fora@teste.com", "Leitor", admin: false, extra: p => p.Times.Add(Banco.Times.Single(t => t.Id == dev.Id)));
        Confere("/diretrizes", false);
        Confere("/kanban", false);

        // Quem administra vê todas na aba, mas na tarefa só as do time.
        EntrarComo("Gestor de fora", "gestor@teste.com", "Gestor", admin: false);
        Confere("/diretrizes", true);
        Confere("/kanban", false);

        // Time excluído: a diretriz continua restrita, não vira "para todos".
        Banco.Excluir(Banco.Times.Single(t => t.Id == infra.Id));
        Banco.SaveChanges();
        Get("/diretrizes").AssertSee("Time excluído");
        Entrar(Banco.Pessoas.Single(p => p.Email == "dentro@teste.com"));
        Confere("/diretrizes", false);
        Confere("/kanban", false);
    }

    [Fact]
    public void Wiki_cria_edita_e_exclui_paginas_e_todo_papel_novo_le_e_escreve()
    {
        Get("/wiki").AssertOk().AssertSee("Nenhuma página cadastrada")
            .AssertSee("<label for=\"wiki-conteudo\">", false).AssertSee("data-ferramentas=\"markdown\"", false);

        Post("/wiki", new { titulo = " " }).AssertSessionHasErrors("titulo");
        Post("/wiki", new { titulo = " Deploy ", conteudo = "**Passo 1**<script>alert(1)</script>" }).AssertRedirect("/wiki#editar-1");
        Post("/wiki", new { titulo = "Deploy" }).AssertSessionHasErrors("titulo");
        Post("/wiki", new { titulo = "Acessos" }).AssertRedirect("/wiki#editar-2");

        var deploy = Banco.PaginasWiki.Single(p => p.Titulo == "Deploy");
        Get("/wiki").AssertSeeInOrder("Acessos", "Deploy")
            .AssertSee("<strong>Passo 1</strong>", false).AssertDontSee("<script>alert", false);

        Put($"/wiki/{deploy.Id}", new { titulo = "Deploy do Portal", conteudo = "Outro texto" }).AssertRedirect("/wiki");
        Banco.ChangeTracker.Clear();
        Assert.Equal("Outro texto", Banco.PaginasWiki.Single(p => p.Id == deploy.Id).Conteudo);

        Delete($"/wiki/{deploy.Id}").AssertRedirect("/wiki");
        AssertExcluidoLogicamente(Banco.PaginasWiki, deploy.Id);
        // Título de página excluída fica livre.
        Post("/wiki", new { titulo = "Deploy do Portal" }).AssertRedirect("/wiki#editar-3");

        // O Analista lê, cria e edita, mas não exclui.
        EntrarComo("Comum", "comum@teste.com", "Analista", admin: false);
        Get("/wiki").AssertOk().AssertSee("href=\"/wiki\"", false).AssertDontSee("aria-label=\"Excluir\"", false);
        Post("/wiki", new { titulo = "Dicas" }).AssertRedirect("/wiki#editar-4");
        Delete($"/wiki/{Banco.PaginasWiki.Single(p => p.Titulo == "Dicas").Id}").AssertForbidden();
    }

    [Fact]
    public void Banco_existente_sem_a_wiki_ganha_a_tabela_e_as_permissoes()
    {
        Banco.Database.ExecuteSqlRaw("drop table paginas_wiki");
        foreach (var papel in Banco.Papeis.ToList())
        {
            papel.Permissoes = papel.Permissoes!.Where(p => !p.StartsWith("wiki.")).ToList();
        }
        Banco.SaveChanges();

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir(); // a segunda vez não faz nada

        Banco.ChangeTracker.Clear();
        Assert.Equal(["wiki.ver", "wiki.criar", "wiki.editar"], Banco.Papeis.Single(p => p.Nome == "Analista").ListaDePermissoes().Where(p => p.StartsWith("wiki.")));
        Assert.Contains("wiki.excluir", Banco.Papeis.Single(p => p.Nome == "Gestor").ListaDePermissoes());
        Banco.PaginasWiki.Add(new PaginaWiki { Titulo = "Funciona" });
        Banco.SaveChanges();
    }
}
