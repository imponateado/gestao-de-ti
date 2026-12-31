using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class PermissoesTest : TesteBase
{
    /// <summary>Cria (ou ajusta) um papel com exatamente estas permissões e entra como alguém que o tem.</summary>
    private Pessoa EntrarComPapel(string[] permissoes, string nomeDoPapel = "Restrito")
    {
        TrocarPermissoes(nomeDoPapel, permissoes);
        return EntrarComo("Ana", "ana@exemplo.com", nomeDoPapel, admin: false);
    }

    /// <summary>O papel muda no banco; o app lê de novo a cada requisição (não há o cache do model logado do Laravel).</summary>
    private void TrocarPermissoes(string nomeDoPapel, string[] permissoes)
    {
        var papel = Banco.Papeis.FirstOrDefault(p => p.Nome == nomeDoPapel);
        if (papel is null)
        {
            Banco.Papeis.Add(papel = new Papel { Nome = nomeDoPapel });
        }
        papel.Permissoes = [.. permissoes];
        Banco.SaveChanges();
    }

    private Pessoa Pessoa(string nome = "Bruno", string email = "bruno@exemplo.com", string papel = "Analista", bool admin = false, string situacao = Modelos.Pessoa.Ativa) =>
        CriarPessoa(nome, email, papel, admin, situacao);

    private Tarefa Tarefa(string titulo = "Trocar o toner") => CriarTarefa(titulo);

    private bool ExcluidoLogicamente<T>(DbSet<T> tabela, int id) where T : Registro, IExclusaoLogica =>
        tabela.IgnoreQueryFilters().Single(r => r.Id == id).DeletedAt is not null;

    [Fact]
    public void Papeis_existentes_ficam_com_o_que_ja_podiam_fazer()
    {
        var analista = Banco.Papeis.Single(p => p.Nome == "Analista");

        Assert.Equal(Papel.Padrao, analista.ListaDePermissoes());
        Assert.Contains("tarefas.excluir", analista.ListaDePermissoes());
        Assert.DoesNotContain("times.criar", analista.ListaDePermissoes());
        Assert.DoesNotContain("pessoas.criar", analista.ListaDePermissoes());
    }

    [Fact]
    public void Administrador_pode_tudo_qualquer_que_seja_o_papel()
    {
        TrocarPermissoes("Gestor", []);
        var admin = EntrarComo();

        Assert.Equal(Papel.TodasAsPermissoes(), admin.Permissoes());
        Get("/kanban?visao=tabela").AssertOk();
        Post("/times", new { nome = "Suporte" }).AssertRedirect("/times#editar-1");
    }

    [Fact]
    public void Sem_ver_a_aba_some_do_menu_e_a_rota_e_recusada()
    {
        EntrarComPapel(["pessoas.ver", "times.ver"]);

        Get("/kanban?visao=tabela").AssertForbidden();
        Get("/emails").AssertForbidden();
        Get("/configuracoes/conexoes").AssertForbidden();
        Get("/papeis").AssertForbidden();

        // A raiz leva à primeira aba permitida, e o menu só mostra o que dá para abrir.
        Get("/").AssertRedirect("/pessoas");
        Get("/times").AssertOk()
            .AssertSee("href=\"/pessoas\"", false)
            .AssertDontSee("href=\"/tarefas\"", false)
            .AssertDontSee("href=\"/papeis\"", false)
            .AssertDontSee("Conexões");
    }

    [Fact]
    public void Cada_acao_de_um_cadastro_tem_a_sua_permissao()
    {
        EntrarComPapel(["times.ver", "times.criar"]);
        var suporte = new Time { Nome = "Suporte" };
        Banco.Times.Add(suporte);
        Banco.SaveChanges();

        Get("/times").AssertOk().AssertSee("+ Adicionar time").AssertDontSee("aria-label=\"Editar\"", false).AssertDontSee("aria-label=\"Excluir\"", false);
        Post("/times", new { nome = "Infra" }).AssertRedirect("/times#editar-2");
        Put($"/times/{suporte.Id}", new { nome = "Outro" }).AssertForbidden();
        Delete($"/times/{suporte.Id}").AssertForbidden();
        Assert.Equal(["Infra", "Suporte"], Banco.Times.OrderBy(t => t.Nome).Select(t => t.Nome));

        TrocarPermissoes("Restrito", ["times.ver", "times.excluir"]);
        Get("/times").AssertOk().AssertDontSee("+ Adicionar time").AssertSee("aria-label=\"Excluir\"", false);
        Delete($"/times/{suporte.Id}").AssertRedirect("/times");
        Assert.True(ExcluidoLogicamente(Banco.Times, suporte.Id));
    }

    [Fact]
    public void Tarefas_ver_editar_e_conversar_sao_separados()
    {
        EntrarComPapel(["tarefas.ver", "tarefas.ver_todas", "tarefas.comentar"]);
        var tarefa = Tarefa();
        var outra = Tarefa("Outra");

        Get("/kanban?visao=tabela").AssertOk().AssertDontSee("+ Nova tarefa").AssertDontSee("aria-label=\"Excluir\"", false)
            .AssertSee("data-pode-editar=\"0\"", false).AssertSee("data-pode-comentar=\"1\"", false);
        Post("/tarefas", new { titulo = "Nova", status = "A fazer" }).AssertForbidden();
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Mudou", status = "A fazer" }).AssertForbidden();
        Delete($"/tarefas/{tarefa.Id}").AssertForbidden();

        // Conversa: escreve, mas mencionar outra tarefa não relaciona (relacionar é editar).
        var resposta = PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "Parecida com a #" + outra.Id }).AssertCreated();
        Assert.Empty(resposta.Json("relacionadas")!.AsArray());
        Assert.Empty(Banco.IdsRelacionadas(tarefa.Id));

        // Sem comentar, só lê a conversa.
        TrocarPermissoes("Restrito", ["tarefas.ver", "tarefas.ver_todas"]);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertOk();
        PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "Oi" }).AssertForbidden();
        Assert.Equal(1, Banco.Mensagens.Count(m => m.Tipo == Mensagem.TipoMensagem));
    }

    [Fact]
    public void Sem_ver_todas_a_pessoa_so_ve_as_suas_tarefas()
    {
        var bruno = Pessoa();
        var ana = EntrarComPapel(["tarefas.ver", "tarefas.criar", "tarefas.editar", "tarefas.excluir", "tarefas.comentar"]);
        var minha = CriarTarefa("Sou responsável", extra: t => t.ResponsavelId = ana.Id);
        var alheia = CriarTarefa("Do Bruno", extra: t => t.ResponsavelId = bruno.Id);
        var anexo = new Anexo { Nome = "a.txt", Caminho = "anexos/x", Tipo = "text/plain", Tamanho = 1 };
        Banco.Mensagens.Add(new Mensagem { TarefaId = alheia.Id, Texto = "Segue", AutorId = bruno.Id, Anexos = [anexo] });
        Banco.SaveChanges();

        // Abrir uma tarefa para outra pessoa continua mostrando a tarefa para quem abriu.
        Post("/tarefas", new { titulo = "Abri para o Bruno", status = "A fazer", responsavel_id = bruno.Id }).AssertRedirect("/kanban#editar-3");

        Get("/kanban?visao=tabela").AssertOk().AssertSee("Sou responsável").AssertSee("Abri para o Bruno").AssertDontSee("Do Bruno");

        // Nem pelo endereço direto.
        GetJson($"/tarefas/{alheia.Id}/mensagens").AssertForbidden();
        Get($"/tarefas/{alheia.Id}/mensagens/exportar").AssertForbidden();
        PostJson($"/tarefas/{alheia.Id}/mensagens", new { texto = "Oi" }).AssertForbidden();
        Put($"/tarefas/{alheia.Id}", new { titulo = "Mudou", status = "A fazer" }).AssertForbidden();
        Delete($"/tarefas/{alheia.Id}").AssertForbidden();
        Get($"/anexos/{anexo.Id}").AssertForbidden();

        // Mencionar ou escolher no formulário uma tarefa alheia não relaciona (nem revela o título).
        var resposta = PostJson($"/tarefas/{minha.Id}/mensagens", new { texto = "Parecida com a #" + alheia.Id }).AssertCreated();
        Assert.Empty(resposta.Json("relacionadas")!.AsArray());
        Put($"/tarefas/{minha.Id}", new { titulo = "Sou responsável", status = "A fazer", _relacionadas = "1", relacionadas = new[] { alheia.Id } });
        Assert.Empty(Banco.IdsRelacionadas(minha.Id));

        // Relação feita por quem vê tudo não some quando a Ana salva a tarefa dela.
        Banco.TarefasRelacionadas.Add(new TarefaRelacionada { TarefaAId = minha.Id, TarefaBId = alheia.Id });
        Banco.SaveChanges();
        // E não aparece na exportação dela.
        Assert.Empty(Get($"/tarefas/{minha.Id}/mensagens/exportar").Json("tarefa.relacionadas")!.AsArray());
        Put($"/tarefas/{minha.Id}", new { titulo = "Sou responsável", status = "A fazer", _relacionadas = "1" });
        Assert.Single(Banco.IdsRelacionadas(minha.Id));

        // Com a permissão, vê todas.
        TrocarPermissoes("Restrito", ["tarefas.ver", "tarefas.ver_todas"]);
        Get("/kanban?visao=tabela").AssertOk().AssertSee("Do Bruno");
        GetJson($"/tarefas/{alheia.Id}/mensagens").AssertOk();
    }

    [Fact]
    public void Analista_ve_as_tarefas_dos_projetos_do_cadastro_dele()
    {
        var bruno = Pessoa();
        var (portal, infra) = (new Projeto { Nome = "Portal" }, new Projeto { Nome = "Infra" });
        Banco.Projetos.AddRange(portal, infra);
        Banco.SaveChanges();
        var ana = EntrarComo("Ana", "ana@teste.com", "Analista", admin: false);
        Banco.Pessoas.Single(p => p.Id == ana.Id).Projetos.Add(portal);
        Banco.SaveChanges();
        var colega = CriarTarefa("Do colega no Portal", extra: t => (t.ResponsavelId, t.ProjetoId) = (bruno.Id, portal.Id));
        var alheia = CriarTarefa("Do colega na Infra", extra: t => (t.ResponsavelId, t.ProjetoId) = (bruno.Id, infra.Id));
        CriarTarefa("Do colega sem projeto", extra: t => t.ResponsavelId = bruno.Id);
        CriarTarefa("Minha na Infra", extra: t => (t.ResponsavelId, t.ProjetoId) = (ana.Id, infra.Id));

        foreach (var visao in new[] { "quadro", "lista", "tabela", "calendario", "gantt" })
        {
            Get($"/kanban?visao={visao}").AssertOk().AssertSee("Do colega no Portal").AssertSee("Minha na Infra")
                .AssertDontSee("Do colega na Infra").AssertDontSee("Do colega sem projeto");
        }
        GetJson($"/tarefas/{colega.Id}/mensagens").AssertOk();
        GetJson($"/tarefas/{alheia.Id}/mensagens").AssertForbidden();
        Put($"/tarefas/{alheia.Id}", new { titulo = "Mudou", status = "A fazer" }).AssertForbidden();

        // Saiu do projeto no cadastro: deixa de ver.
        Banco.Pessoas.Include(p => p.Projetos).Single(p => p.Id == ana.Id).Projetos.Clear();
        Banco.SaveChanges();
        GetJson($"/tarefas/{colega.Id}/mensagens").AssertForbidden();
    }

    [Fact]
    public void Analista_nao_exclui_tarefa_de_colega_nem_ve_quadro_de_outro_projeto()
    {
        var bruno = Pessoa();
        var (portal, infra, rh) = (new Projeto { Nome = "Portal", Quadros = [Quadro.Novo(0, "Principal")] },
            new Projeto { Nome = "Infra", Quadros = [Quadro.Novo(0, "Principal")] }, new Projeto { Nome = "RH", Quadros = [Quadro.Novo(0, "Principal")] });
        Banco.Projetos.AddRange(portal, infra, rh);
        Banco.SaveChanges();
        var ana = EntrarComo("Ana", "ana@teste.com", "Analista", admin: false);
        Banco.Pessoas.Single(p => p.Id == ana.Id).Projetos.Add(portal);
        Banco.SaveChanges();
        var colega = CriarTarefa("Do colega", extra: t => (t.ResponsavelId, t.CriadorId, t.ProjetoId) = (bruno.Id, bruno.Id, portal.Id));
        var aberta = CriarTarefa("Abri para o colega", extra: t => (t.ResponsavelId, t.CriadorId, t.ProjetoId) = (bruno.Id, ana.Id, portal.Id));
        var minha = CriarTarefa("Minha na Infra", extra: t => (t.ResponsavelId, t.CriadorId, t.ProjetoId) = (ana.Id, bruno.Id, infra.Id));

        // O quadro da Infra aparece porque tem uma tarefa dela; o do RH, não, nem pelo endereço.
        Get("/kanban").AssertOk().AssertSee("aria-label=\"Portal · Principal\"", false).AssertSee("aria-label=\"Infra · Principal\"", false)
            .AssertDontSee("aria-label=\"RH · Principal\"", false);
        Get($"/kanban?quadro_id={rh.Quadros[0].Id}").AssertOk().AssertDontSee("Tirar este filtro");

        Get("/kanban?visao=tabela").AssertOk().AssertSee($"action=\"/tarefas/{minha.Id}\"", false).AssertDontSee($"action=\"/tarefas/{colega.Id}\"", false);
        Put($"/tarefas/{colega.Id}", new { titulo = "Do colega", status = "Em andamento" }).AssertRedirect();
        Delete($"/tarefas/{colega.Id}").AssertForbidden();
        Delete($"/tarefas/{aberta.Id}").AssertRedirect();
        Delete($"/tarefas/{minha.Id}").AssertRedirect();

        // Quem edita projetos vê todos os quadros, para poder mexer neles; quem vê todas as tarefas exclui a de qualquer um.
        TrocarPermissoes("Analista", ["tarefas.ver", "projetos.editar"]);
        Get("/kanban").AssertOk().AssertSee("aria-label=\"RH · Principal\"", false);
        TrocarPermissoes("Analista", ["tarefas.ver", "tarefas.ver_todas", "tarefas.excluir"]);
        Delete($"/tarefas/{colega.Id}").AssertRedirect();
    }

    [Fact]
    public void Gestor_presidente_e_administrador_veem_todas_as_tarefas()
    {
        Assert.Contains("tarefas.ver_todas", Banco.Papeis.Single(p => p.Nome == "Gestor").ListaDePermissoes());
        Assert.DoesNotContain("tarefas.ver_todas", Banco.Papeis.Single(p => p.Nome == "Analista").ListaDePermissoes());
        Assert.DoesNotContain("tarefas.ver_todas", Papel.Padrao);
    }

    [Fact]
    public void Aprovar_email_pede_tambem_criar_tarefas()
    {
        var ana = EntrarComPapel(["emails.usar"]);
        var conexao = new Conexao
        {
            PessoaId = ana.Id, Provedor = "google", IdExterno = "g-1", Email = ana.Email,
            Token = "x", EscoposConcedidos = ["https://mail.google.com/"], Pasta = "INBOX",
        };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();
        var email = new EmailRecebido { ConexaoId = conexao.Id, IdExterno = "m1", Impressao = new string('a', 64), Corpo = "x", Assunto = "Impressora" };
        Banco.EmailsRecebidos.Add(email);
        Banco.SaveChanges();

        Get("/emails").AssertOk().AssertSee("sem permissão para aprovar").AssertDontSee(">Revisar<", false);
        Put($"/emails/{email.Id}", new { titulo = "Impressora", status = "A fazer" }).AssertForbidden();
        Assert.Equal(0, Banco.Tarefas.Count());
    }

    [Fact]
    public void Papel_guarda_as_permissoes_marcadas()
    {
        EntrarComo();

        Post("/papeis", new { nome = "Suporte", _permissoes = "1", permissoes = new[] { "times.criar", "tarefas.ver", "tarefas.ver" } })
            .AssertRedirect("/papeis#editar-3").AssertSessionHasNoErrors();
        var suporte = Banco.Papeis.Single(p => p.Nome == "Suporte");
        Assert.Equal(["tarefas.ver", "times.criar"], suporte.Permissoes!);

        // Sem a grade no envio: cria com o padrão; edita sem mexer nas permissões.
        Post("/papeis", new { nome = "Estagiário" }).AssertSessionHasNoErrors();
        Assert.Equal(Papel.Padrao, Banco.Papeis.Single(p => p.Nome == "Estagiário").Permissoes!);
        Put($"/papeis/{suporte.Id}", new { nome = "Suporte N1" }).AssertSessionHasNoErrors();
        Assert.Equal(["tarefas.ver", "times.criar"], Banco.Papeis.Single(p => p.Id == suporte.Id).Permissoes!);

        // Nenhuma caixa marcada = nenhuma permissão; permissão que não existe é recusada.
        Put($"/papeis/{suporte.Id}", new { nome = "Suporte N1", _permissoes = "1" }).AssertSessionHasNoErrors();
        Assert.Empty(Banco.Papeis.Single(p => p.Id == suporte.Id).Permissoes!);
        Put($"/papeis/{suporte.Id}", new { nome = "Suporte N1", _permissoes = "1", permissoes = new[] { "tudo.liberado" } })
            .AssertSessionHasErrors("permissoes.0");

        Get("/papeis").AssertOk().AssertSee("name=\"permissoes[]\" value=\"pessoas.gerar_link\"", false);
    }

    [Fact]
    public void Excluir_papel_e_so_do_administrador_mesmo_com_todas_as_permissoes()
    {
        EntrarComPapel([.. Papel.TodasAsPermissoes()]);
        var analista = Banco.Papeis.Single(p => p.Nome == "Analista");

        Delete($"/papeis/{analista.Id}").AssertForbidden();
    }

    [Fact]
    public void Analista_tem_as_ferramentas_do_dia_a_dia_e_nao_a_matriz()
    {
        var analista = Banco.Papeis.Single(p => p.Nome == "Analista").Permissoes!;
        Assert.Contains("planner.ver", analista);
        Assert.Contains("lembretes.usar", analista);
        Assert.DoesNotContain("eisenhower.ver", analista);

        var gestor = Banco.Papeis.Single(p => p.Nome == "Gestor").Permissoes!;
        Assert.Contains("eisenhower.ver", gestor);
        Assert.Contains("papeis.editar", gestor);
    }

    [Fact]
    public void Gestor_edita_papel_so_com_permissoes_que_tem()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        var analista = Banco.Papeis.Single(p => p.Nome == "Analista");

        Put($"/papeis/{analista.Id}", new { nome = "Analista", _permissoes = 1, permissoes = new[] { "planner.ver", "eisenhower.ver" } })
            .AssertSessionHasNoErrors();
        Assert.Equal(["eisenhower.ver", "planner.ver"], Banco.Papeis.Single(p => p.Id == analista.Id).Permissoes!);

        Put($"/papeis/{analista.Id}", new { nome = "Analista", _permissoes = 1, permissoes = new[] { "pessoas.aprovar" } })
            .AssertSessionHasErrors("permissoes");
    }

    [Fact]
    public void Gestor_nao_edita_o_proprio_papel_nem_exclui_papel()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        var gestor = Banco.Papeis.Single(p => p.Nome == "Gestor");
        var analista = Banco.Papeis.Single(p => p.Nome == "Analista");

        Put($"/papeis/{gestor.Id}", new { nome = "Gestor", _permissoes = 1, permissoes = new[] { "tarefas.ver" } }).AssertForbidden();
        Delete($"/papeis/{analista.Id}").AssertForbidden();
    }

    [Fact]
    public void Backfill_roda_uma_vez_e_remocao_do_admin_sobrevive()
    {
        Banco.Database.ExecuteSqlRaw("pragma user_version = 0");
        Banco.CriarSeNaoExistir();
        var gestor = Banco.Papeis.Single(p => p.Nome == "Gestor");
        gestor.Permissoes = [.. gestor.Permissoes!.Where(p => p != "papeis.editar" && p != "planner.ver")];
        Banco.SaveChanges();

        Banco.CriarSeNaoExistir();

        var atuais = Banco.Papeis.AsNoTracking().Single(p => p.Nome == "Gestor").Permissoes!;
        Assert.DoesNotContain("papeis.editar", atuais);
        Assert.DoesNotContain("planner.ver", atuais);
    }

    [Fact]
    public void Gestor_ve_desabilitadas_as_permissoes_que_nao_tem()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);

        Get("/papeis").AssertOk().AssertSee("title=\"Você não tem esta permissão.\"", false);
    }

    [Fact]
    public void Papel_novo_de_gestor_nao_leva_padrao_que_ele_nao_tem()
    {
        TrocarPermissoes("Gestor", [.. Papel.Padrao.Where(p => p != "wiki.criar"), "papeis.editar"]);
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);

        Post("/papeis", new { nome = "Novo" }).AssertSessionHasNoErrors();

        var novo = Banco.Papeis.Single(p => p.Nome == "Novo").Permissoes!;
        Assert.DoesNotContain("wiki.criar", novo);
        Assert.Contains("wiki.ver", novo);
    }

    [Fact]
    public void Gestor_nao_cria_papel_com_permissao_que_nao_tem_nem_edita_papel_mais_forte()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        Post("/papeis", new { nome = "Novo", _permissoes = 1, permissoes = new[] { "pessoas.aprovar" } }).AssertSessionHasErrors("permissoes");

        TrocarPermissoes("Forte", ["pessoas.aprovar"]);
        var forte = Banco.Papeis.Single(p => p.Nome == "Forte");
        Put($"/papeis/{forte.Id}", new { nome = "Forte", _permissoes = 1, permissoes = new[] { "planner.ver" } }).AssertForbidden();
    }

    [Fact]
    public void Banco_antigo_ganha_as_permissoes_novas()
    {
        TrocarPermissoes("Antigo", ["tarefas.ver", "tarefas.ver_todas"]);
        TrocarPermissoes("Gestor", [.. Banco.Papeis.AsNoTracking().Single(p => p.Nome == "Gestor").Permissoes!.Except(Papel.ExtrasDoGestor)]);
        Banco.Database.ExecuteSqlRaw("pragma user_version = 0");
        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        // Todo papel ganha o padrão novo; os extras só o Gestor, não qualquer um que veja as tarefas de todos.
        var antigo = Banco.Papeis.AsNoTracking().Single(p => p.Nome == "Antigo").Permissoes!;
        var gestor = Banco.Papeis.AsNoTracking().Single(p => p.Nome == "Gestor").Permissoes!;
        foreach (var chave in new[] { "planner.ver", "lembretes.usar" })
        {
            Assert.Single(antigo, chave);
        }
        foreach (var chave in Papel.ExtrasDoGestor)
        {
            Assert.DoesNotContain(chave, antigo);
            Assert.Single(gestor, chave);
        }
    }

    [Fact]
    public void Quem_cria_pessoas_nao_da_papel_mais_forte_que_o_seu()
    {
        EntrarComPapel(["pessoas.ver", "pessoas.criar", "tarefas.ver"]);
        TrocarPermissoes("Leitor", ["tarefas.ver"]);

        // Analista tem mais permissões que o papel de quem está criando: recusado.
        var recusado = Post("/pessoas", new { nome = "Nova", email = "nova@exemplo.com", papel = "Analista" }).AssertSessionHasErrors("papel");
        Assert.Equal("Você não pode dar esse perfil: ele permite coisas que o seu não permite.", recusado.ErrosDaSessao["papel"][0]);
        Assert.Null(Banco.Pessoas.FirstOrDefault(p => p.Email == "nova@exemplo.com"));

        // Leitor está contido no dela: cria direto, com link de acesso. "Administrador" é ignorado.
        Post("/pessoas", new { nome = "Nova", email = "nova@exemplo.com", papel = "Leitor", admin = "1" }).AssertRedirect("/pessoas").AssertSessionHas("convite");
        var nova = Banco.Pessoas.Single(p => p.Email == "nova@exemplo.com");
        Assert.Equal(Modelos.Pessoa.Ativa, nova.Situacao);
        Assert.False(nova.Admin);
    }

    [Fact]
    public void Quem_so_solicita_pede_qualquer_papel_e_quem_nao_tem_nada_e_recusado()
    {
        EntrarComPapel(["pessoas.ver", "pessoas.solicitar"]);
        Post("/pessoas", new { nome = "Nova", email = "nova@exemplo.com", papel = "Gestor" })
            .AssertRedirect("/pessoas").AssertSessionMissing("convite");
        Assert.Equal(Modelos.Pessoa.Pendente, Banco.Pessoas.Single(p => p.Email == "nova@exemplo.com").Situacao);

        TrocarPermissoes("Restrito", ["pessoas.ver"]);
        Get("/pessoas").AssertOk().AssertDontSee(">Solicitar adição de pessoa</button>", false);
        Post("/pessoas", new { nome = "Outra", email = "outra@exemplo.com", papel = "Analista" }).AssertForbidden();
    }

    [Fact]
    public void Nao_mexe_em_administrador_nem_em_papel_mais_forte()
    {
        EntrarComPapel(["pessoas.ver", "pessoas.editar", "pessoas.excluir", "pessoas.aprovar", "pessoas.gerar_link"]);
        TrocarPermissoes("Fraco", ["pessoas.ver"]);

        var admin = Pessoa("Chefe", "chefe@exemplo.com", "Fraco", admin: true);
        var forte = Pessoa("Forte", "forte@exemplo.com", "Analista");
        var fraco = Pessoa("Fraco", "fraco@exemplo.com", "Fraco");
        var pedidoForte = Pessoa("Pede muito", "pm@exemplo.com", "Analista", situacao: Modelos.Pessoa.Pendente);
        var pedidoFraco = Pessoa("Pede pouco", "pp@exemplo.com", "Fraco", situacao: Modelos.Pessoa.Pendente);

        // Com o link de acesso, entraria como a pessoa: nunca para administrador ou papel mais forte.
        foreach (var alvo in new[] { admin, forte })
        {
            Post($"/pessoas/{alvo.Id}/convite").AssertForbidden();
            Put($"/pessoas/{alvo.Id}", new { nome = "X", email = "meu@exemplo.com", papel = "Fraco" }).AssertForbidden();
            Delete($"/pessoas/{alvo.Id}").AssertForbidden();
            Assert.Null(Banco.Pessoas.Single(p => p.Id == alvo.Id).ConviteHash);
        }
        Post($"/pessoas/{pedidoForte.Id}/aprovar").AssertForbidden();
        Delete($"/pessoas/{pedidoForte.Id}").AssertForbidden();
        Assert.Equal(Modelos.Pessoa.Pendente, Banco.Pessoas.Single(p => p.Id == pedidoForte.Id).Situacao);

        // Quem tem papel contido no seu: pode tudo, menos dar um papel mais forte.
        Post($"/pessoas/{fraco.Id}/convite").AssertRedirect("/pessoas").AssertSessionHas("convite");
        Put($"/pessoas/{fraco.Id}", new { nome = "Fraco", email = "fraco@exemplo.com", papel = "Analista" }).AssertSessionHasErrors("papel");
        Put($"/pessoas/{fraco.Id}", new { nome = "Fraquinho", email = "fraco@exemplo.com", papel = "Fraco", admin = "1" }).AssertSessionHasNoErrors();
        Assert.Equal("Fraquinho", Banco.Pessoas.Single(p => p.Id == fraco.Id).Nome);
        Assert.False(Banco.Pessoas.Single(p => p.Id == fraco.Id).Admin);
        Post($"/pessoas/{pedidoFraco.Id}/aprovar").AssertRedirect("/pessoas");
        Assert.Equal(Modelos.Pessoa.Ativa, Banco.Pessoas.Single(p => p.Id == pedidoFraco.Id).Situacao);
        Delete($"/pessoas/{fraco.Id}").AssertRedirect("/pessoas");
        Assert.True(ExcluidoLogicamente(Banco.Pessoas, fraco.Id));

        // A tela mostra os botões só onde eles funcionam.
        Get("/pessoas").AssertOk().AssertSee("perfil acima do seu")
            .AssertDontSee("+ Nova pessoa").AssertDontSee("name=\"admin\"", false);
    }

    [Fact]
    public void Recusar_e_excluir_sao_permissoes_diferentes()
    {
        EntrarComPapel(["pessoas.ver", "pessoas.excluir"]);
        var pedido = Pessoa("Pedido", "pedido@exemplo.com", "Restrito", situacao: Modelos.Pessoa.Pendente);
        var colega = Pessoa("Colega", "colega@exemplo.com", "Restrito");

        Delete($"/pessoas/{pedido.Id}").AssertForbidden();
        Assert.NotNull(Banco.Pessoas.FirstOrDefault(p => p.Id == pedido.Id));
        Delete($"/pessoas/{colega.Id}").AssertRedirect("/pessoas");
        Assert.True(ExcluidoLogicamente(Banco.Pessoas, colega.Id));
    }

    [Fact]
    public void Moderar_aparencias_de_outras_pessoas()
    {
        var bruno = Pessoa();
        var dele = new Aparencia { Nome = "Do Bruno", CorFundo = "#000000", CorTexto = "#ffffff", PessoaId = bruno.Id };
        Banco.Aparencias.Add(dele);
        Banco.SaveChanges();

        EntrarComPapel(["tarefas.ver"]);
        Delete($"/configuracoes/aparencias/{dele.Id}").AssertForbidden();

        TrocarPermissoes("Restrito", ["tarefas.ver", "aparencias.moderar"]);
        Delete($"/configuracoes/aparencias/{dele.Id}").AssertRedirect();
        Assert.True(ExcluidoLogicamente(Banco.Aparencias, dele.Id));
    }
}
