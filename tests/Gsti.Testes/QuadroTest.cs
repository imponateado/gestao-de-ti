using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class QuadroTest : TesteBase
{
    private Quadro CriarQuadro(string projeto = "Portal")
    {
        EntrarComo();
        Post("/projetos", new { nome = projeto }).AssertRedirect();
        return Banco.Quadros.Include(q => q.Colunas).Single(q => q.Projeto!.Nome == projeto);
    }

    [Fact]
    public void Projeto_novo_nasce_com_um_quadro_dos_seis_status_e_o_kanban_mostra_as_abas()
    {
        var quadro = CriarQuadro();
        Assert.Equal("Principal", quadro.Nome);
        Assert.Equal(Tarefa.StatusPossiveis, quadro.Colunas.OrderBy(c => c.Ordem).Select(c => c.Status));

        Post("/quadros", new { projeto_id = quadro.ProjetoId, nome = "Infra" }).AssertRedirect().AssertSessionHasNoErrors();
        var infra = Banco.Quadros.Single(q => q.Nome == "Infra");
        Get($"/kanban?projeto_id={quadro.ProjetoId}&quadro_id={infra.Id}").AssertOk()
            .AssertSee("Principal").AssertSee("Infra").AssertSee($"action=\"/quadros/{infra.Id}\"", false).AssertSee("Renomear");
        // Sem projeto filtrado: o quadro de sempre, com todos os quadros nas abas ("Projeto · Quadro") e "+ Novo quadro".
        Get("/kanban").AssertOk().AssertSee("Portal · Infra").AssertSee("+ Novo quadro").AssertDontSee("+ Nova coluna");
    }

    [Fact]
    public void Colunas_renomeiam_reordenam_e_escondem_os_status_que_ficam_de_fora()
    {
        var quadro = CriarQuadro();
        CriarTarefa("Tarefa pausada", "Pausada", t => t.ProjetoId = quadro.ProjetoId);
        var andamento = quadro.Colunas.Single(c => c.Status == "Em andamento");
        var pausada = quadro.Colunas.Single(c => c.Status == "Pausada");

        Put($"/colunas/{andamento.Id}", new { titulo = "Fazendo", ordem = 0 }).AssertRedirect().AssertSessionHasNoErrors();
        Banco.ChangeTracker.Clear();
        var ordem = Banco.Colunas.Where(c => c.QuadroId == quadro.Id).OrderBy(c => c.Ordem).Select(c => c.Titulo).ToList();
        Assert.Equal(["Fazendo", "Backlog", "A fazer", "Em revisão", "Pausada", "Concluída"], ordem);

        // Coluna com tarefa não sai (nem o botão aparece); depois de esvaziada (arrastando a tarefa), sai.
        Get($"/kanban?projeto_id={quadro.ProjetoId}&quadro_id={quadro.Id}").AssertDontSee($"aria-label=\"Excluir coluna Pausada\"", false);
        Delete($"/colunas/{pausada.Id}").AssertSessionHasErrors("coluna");
        Assert.True(Banco.Colunas.Any(c => c.Id == pausada.Id));
        var tarefa = Banco.Tarefas.Single(t => t.Titulo == "Tarefa pausada");
        PutJson($"/tarefas/{tarefa.Id}", new { coluna_id = andamento.Id }).AssertOk();
        Get($"/kanban?projeto_id={quadro.ProjetoId}&quadro_id={quadro.Id}").AssertSee($"aria-label=\"Excluir coluna Pausada\"", false);
        Delete($"/colunas/{pausada.Id}").AssertSessionHasNoErrors();
        Banco.ChangeTracker.Clear();
        Assert.False(Banco.Colunas.Any(c => c.Id == pausada.Id));

        // Colunas livres: quantas quiser, várias podendo contar como o mesmo status.
        Post($"/quadros/{quadro.Id}/colunas", new { titulo = "Travadas", status = "Pausada" }).AssertSessionHasNoErrors();
        Post($"/quadros/{quadro.Id}/colunas", new { titulo = "Esperando cliente", status = "Pausada" }).AssertSessionHasNoErrors();
        Post($"/quadros/{quadro.Id}/colunas", new { titulo = "X", status = "Inventado" }).AssertSessionHasErrors("status");
        Get($"/kanban?projeto_id={quadro.ProjetoId}").AssertSee("Travadas").AssertSee("Esperando cliente");
    }

    [Fact]
    public void Cada_quadro_tem_as_suas_tarefas_e_arrastar_para_a_coluna_muda_o_status()
    {
        var principal = CriarQuadro();
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Infra" });
        var infra = Banco.Quadros.Include(q => q.Colunas).Single(q => q.Nome == "Infra");
        Post($"/quadros/{infra.Id}/colunas", new { titulo = "Esperando fornecedor", status = "Pausada" });
        var esperando = Banco.Colunas.Single(c => c.Titulo == "Esperando fornecedor");

        // Criada pelo "+ Criar tarefa" da coluna do Infra: fica nele, naquela coluna e com o status dela.
        Post("/tarefas", new { titulo = "Trocar switch", status = "Pausada", projeto_id = principal.ProjetoId, quadro_id = infra.Id, coluna_id = esperando.Id });
        var trocar = Banco.Tarefas.AsNoTracking().Single(t => t.Titulo == "Trocar switch");
        Assert.Equal((infra.Id, esperando.Id, "Pausada"), (trocar.QuadroId, trocar.ColunaId, trocar.Status));
        // Sem quadro escolhido, vai para o primeiro do projeto.
        Post("/tarefas", new { titulo = "Ajustar login", status = "A fazer", projeto_id = principal.ProjetoId });
        Assert.Equal(principal.Id, Banco.Tarefas.AsNoTracking().Single(t => t.Titulo == "Ajustar login").QuadroId);

        Get($"/kanban?projeto_id={principal.ProjetoId}&quadro_id={infra.Id}").AssertSee("Trocar switch").AssertDontSee("Ajustar login")
            .AssertSee($"data-campo=\"coluna_id\" data-valor=\"{esperando.Id}\"", false);
        Get($"/kanban?projeto_id={principal.ProjetoId}&quadro_id={principal.Id}").AssertSee("Ajustar login").AssertDontSee("Trocar switch");

        // Arrastar (JSON só com a coluna): a tarefa vai para ela e ganha o status dela, com o evento.
        var fazendo = infra.Colunas.Single(c => c.Status == "Em andamento");
        PutJson($"/tarefas/{trocar.Id}", new { coluna_id = fazendo.Id }).AssertOk();
        var depois = Banco.Tarefas.AsNoTracking().Single(t => t.Id == trocar.Id);
        Assert.Equal((fazendo.Id, "Em andamento"), (depois.ColunaId, depois.Status));
        Assert.Contains(Banco.Mensagens.Where(m => m.TarefaId == trocar.Id).Select(m => m.Texto).ToList(), t => t == "Status: Pausada → Em andamento");

        // Mudar só o status (o modal ou o quadro sem projeto) leva para a primeira coluna desse status no quadro.
        PutJson($"/tarefas/{trocar.Id}", new { status = "Pausada" }).AssertOk();
        Assert.Equal(infra.Colunas.Single(c => c.Titulo == "Pausada").Id, Banco.Tarefas.AsNoTracking().Single(t => t.Id == trocar.Id).ColunaId);

        // Quadro com tarefa não sai; arrastada para o outro quadro, sai.
        Delete($"/quadros/{infra.Id}").AssertSessionHasErrors("quadro");
        var doPrincipal = Banco.Colunas.AsNoTracking().First(c => c.QuadroId == principal.Id);
        PutJson($"/tarefas/{trocar.Id}", new { coluna_id = doPrincipal.Id }).AssertOk();
        Delete($"/quadros/{infra.Id}").AssertSessionHasNoErrors();
        Assert.Equal(principal.Id, Banco.Tarefas.AsNoTracking().Single(t => t.Id == trocar.Id).QuadroId);
    }

    [Fact]
    public void Primeiro_quadro_de_um_projeto_antigo_recebe_as_tarefas_dele_sem_mexer_na_data()
    {
        EntrarComo();
        var projeto = new Projeto { Nome = "Legado" };
        Banco.Projetos.Add(projeto);
        Banco.SaveChanges();
        var antiga = CriarTarefa("Antiga", "Concluída", t => t.ProjetoId = projeto.Id);
        var atualizada = Banco.Tarefas.AsNoTracking().Single(t => t.Id == antiga.Id).UpdatedAt;

        Post("/quadros", new { projeto_id = projeto.Id, nome = "Principal" }).AssertSessionHasNoErrors();
        var depois = Banco.Tarefas.AsNoTracking().Single(t => t.Id == antiga.Id);
        var quadro = Banco.Quadros.Include(q => q.Colunas).Single(q => q.ProjetoId == projeto.Id);
        Assert.Equal((quadro.Id, quadro.Colunas.Single(c => c.Status == "Concluída").Id, atualizada), (depois.QuadroId, depois.ColunaId, depois.UpdatedAt));
    }

    [Fact]
    public void Projeto_fica_com_ao_menos_um_quadro_e_so_quem_edita_projetos_mexe()
    {
        var quadro = CriarQuadro();
        Delete($"/quadros/{quadro.Id}").AssertSessionHasErrors("quadro");
        Post("/quadros", new { projeto_id = quadro.ProjetoId, nome = "Outro" });
        Delete($"/quadros/{quadro.Id}").AssertSessionHasNoErrors();
        Assert.Equal(["Outro"], Banco.Quadros.Where(q => q.ProjetoId == quadro.ProjetoId).Select(q => q.Nome).ToList());

        EntrarComo("Analista", "analista@teste.com", papel: "Analista", admin: false);
        Post("/quadros", new { projeto_id = quadro.ProjetoId, nome = "Meu" }).AssertForbidden();
    }

    [Fact]
    public void Endereco_de_email_do_quadro_e_gerado_trocado_e_desativado()
    {
        var quadro = CriarQuadro();
        Post($"/quadros/{quadro.Id}/endereco").AssertSessionHasNoErrors();
        var token = Banco.Quadros.AsNoTracking().Single(q => q.Id == quadro.Id).TokenDeEmail;
        Assert.Matches("^[a-z0-9]{12}$", token);
        Assert.Equal($"eu+{token}@gmail.com", new Quadro { TokenDeEmail = token }.Endereco("eu+antigo@gmail.com"));

        Post($"/quadros/{quadro.Id}/endereco");
        Assert.NotEqual(token, Banco.Quadros.AsNoTracking().Single(q => q.Id == quadro.Id).TokenDeEmail);
        Delete($"/quadros/{quadro.Id}/endereco");
        Assert.Null(Banco.Quadros.AsNoTracking().Single(q => q.Id == quadro.Id).TokenDeEmail);
    }

    [Fact]
    public void Atalhos_do_assunto_tiram_do_titulo_so_as_tags_e_pessoas_que_existem()
    {
        var (titulo, tags, apelidos) = Quadro.LerAtalhos("Login quebrado #Portal #nova @ana e-mail@x.com", ["portal"], ["ana"]);
        Assert.Equal("Login quebrado #nova e-mail@x.com", titulo);
        Assert.Equal(["portal"], tags);
        Assert.Equal(["ana"], apelidos);
    }

    [Fact]
    public void Quadro_novo_em_qualquer_projeto_so_com_as_colunas_marcadas()
    {
        var portal = CriarQuadro();
        Post("/projetos", new { nome = "Infra" });
        var infra = Banco.Projetos.Single(p => p.Nome == "Infra");

        Post("/quadros", new { projeto_id = infra.Id, nome = "Suporte", status = new[] { "Concluída", "A fazer" } })
            .AssertSessionHasNoErrors();
        var suporte = Banco.Quadros.Include(q => q.Colunas).Single(q => q.Nome == "Suporte");
        Assert.Equal(infra.Id, suporte.ProjetoId);
        Assert.Equal(["A fazer", "Concluída"], suporte.Colunas.OrderBy(c => c.Ordem).Select(c => c.Status));
        Get($"/kanban?projeto_id={infra.Id}&quadro_id={suporte.Id}").AssertSee("+ Nova coluna").AssertSee($"action=\"/quadros/{suporte.Id}/colunas\"", false);

        Post("/quadros", new { projeto_id = 999, nome = "X" }).AssertSessionHasErrors("projeto_id");
        Post("/quadros", new { projeto_id = portal.ProjetoId, nome = "X", status = new[] { "Inventado" } })
            .AssertSessionHasErrors("status.0");
    }

    [Fact]
    public void Sem_aba_escolhida_os_quadros_aparecem_empilhados_e_o_card_passa_de_um_para_outro()
    {
        var principal = CriarQuadro();
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Infra" });
        var infra = Banco.Quadros.Include(q => q.Colunas).Single(q => q.Nome == "Infra");
        CriarTarefa("Do principal", extra: t => t.ProjetoId = principal.ProjetoId);
        CriarTarefa("Sem projeto");

        Get("/kanban").AssertOk().AssertSee("<select name=\"quadro_id\">", false).AssertDontSee("Todos os quadros")
            .AssertSeeInOrder("Portal · Principal", "Do principal", "Portal · Infra", "Sem projeto");

        // Arrastar para uma coluna do outro quadro muda o quadro da tarefa.
        var tarefa = Banco.Tarefas.Single(t => t.Titulo == "Do principal");
        var destino = infra.Colunas.Single(c => c.Status == "Em revisão");
        PutJson($"/tarefas/{tarefa.Id}", new { coluna_id = destino.Id }).AssertOk();
        var depois = Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id);
        Assert.Equal((infra.Id, destino.Id, "Em revisão"), (depois.QuadroId, depois.ColunaId, depois.Status));
    }

    [Fact]
    public void Modal_da_tarefa_deixa_escolher_o_quadro_e_a_troca_vira_evento()
    {
        var principal = CriarQuadro();
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Infra" });
        var infra = Banco.Quadros.Include(q => q.Colunas).Single(q => q.Nome == "Infra");
        Get("/kanban").AssertOk().AssertSee($"<optgroup label=\"Portal\" data-projeto=\"{principal.ProjetoId}\">", false)
            .AssertSee($"<option value=\"{infra.Id}\">Infra</option>", false).AssertDontSee("<input type=\"hidden\" name=\"quadro_id\">", false);

        // Como o formulário manda depois de escolher o quadro: sem coluna, que segue o status.
        Post("/tarefas", new { titulo = "Trocar switch", status = "A fazer", projeto_id = principal.ProjetoId, quadro_id = infra.Id, coluna_id = "" }).AssertSessionHasNoErrors();
        var tarefa = Banco.Tarefas.AsNoTracking().Single(t => t.Titulo == "Trocar switch");
        Assert.Equal((infra.Id, infra.Colunas.Single(c => c.Status == "A fazer").Id), (tarefa.QuadroId, tarefa.ColunaId));

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Trocar switch", status = "A fazer", projeto_id = principal.ProjetoId, quadro_id = principal.Id, coluna_id = "" }).AssertSessionHasNoErrors();
        var depois = Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id);
        Assert.Equal((principal.Id, principal.Colunas.Single(c => c.Status == "A fazer").Id), (depois.QuadroId, depois.ColunaId));
        Assert.True(Banco.Mensagens.Any(m => m.TarefaId == tarefa.Id && m.Texto == "Quadro: Infra → Principal"));
    }

    [Fact]
    public void Lista_gantt_e_tabela_tambem_separam_os_quadros()
    {
        var principal = CriarQuadro();
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Infra" });
        var infra = Banco.Quadros.Single(q => q.Nome == "Infra");
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Vazio" });
        var prazo = Gsti.Infra.Relogio.Hoje;
        CriarTarefa("Do principal", extra: t => (t.ProjetoId, t.Prazo) = (principal.ProjetoId, prazo));
        CriarTarefa("Do infra", extra: t => (t.ProjetoId, t.QuadroId, t.Prazo) = (principal.ProjetoId, infra.Id, prazo));

        Get("/kanban?visao=lista").AssertSeeInOrder("Portal · Principal", "Do principal", "Portal · Infra", "Do infra");
        // Todos os quadros aparecem, um card por quadro, inclusive o vazio.
        foreach (var visao in new[] { "lista", "gantt", "calendario", "tabela" })
        {
            Get($"/kanban?visao={visao}").AssertSeeInOrder("Portal · Principal", "Do principal", "Portal · Infra", "Do infra", "Portal · Vazio");
        }
        Get("/kanban?visao=tabela").AssertSee("<th>Quadro</th>", false);
        // Com a aba de um quadro, todas as visões mostram só as tarefas dele.
        Get($"/kanban?visao=lista&projeto_id={principal.ProjetoId}&quadro_id={infra.Id}").AssertSee("Do infra").AssertDontSee("Do principal");
        Get($"/kanban?visao=gantt&projeto_id={principal.ProjetoId}&quadro_id={infra.Id}").AssertSee("Do infra").AssertDontSee("Do principal");
    }

    [Fact]
    public void Planilha_respeita_o_filtro_de_quadro()
    {
        var principal = CriarQuadro();
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Infra" });
        var infra = Banco.Quadros.Single(q => q.Nome == "Infra");
        CriarTarefa("Do principal", extra: t => t.ProjetoId = principal.ProjetoId);
        CriarTarefa("Do infra", extra: t => (t.ProjetoId, t.QuadroId) = (principal.ProjetoId, infra.Id));

        var textos = Get($"/kanban/tarefas.xlsx?quadro_id={infra.Id}").AssertOk().TextosDaPlanilha();
        Assert.Contains("Do infra", textos);
        Assert.Contains("Quadro: Infra", textos);
        Assert.DoesNotContain("Do principal", textos);
    }

    [Fact]
    public void Soltar_na_coluna_de_um_quadro_de_outro_projeto_e_recusado()
    {
        var portal = CriarQuadro("Portal");
        Post("/projetos", new { nome = "Rede" });
        var rede = Banco.Quadros.Include(q => q.Colunas).Single(q => q.Projeto!.Nome == "Rede");
        var tarefa = CriarTarefa("Do portal", extra: t => t.ProjetoId = portal.ProjetoId);
        var colunaDaRede = rede.Colunas.First(c => c.Status == "Em revisão");

        PutJson($"/tarefas/{tarefa.Id}", new { coluna_id = colunaDaRede.Id }).AssertUnprocessable().AssertJsonValidationErrors("coluna_id");
        var depois = Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id);
        Assert.Equal((portal.Id, "A fazer"), (depois.QuadroId!.Value, depois.Status));
    }

    [Fact]
    public void Calendario_muda_de_mes_so_no_quadro_escolhido()
    {
        var principal = CriarQuadro();
        Post("/quadros", new { projeto_id = principal.ProjetoId, nome = "Infra" });
        var infra = Banco.Quadros.Single(q => q.Nome == "Infra");
        var ptBR = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        string Nome(DateOnly d) { var n = d.ToString("MMMM 'de' yyyy", ptBR); return char.ToUpper(n[0]) + n[1..]; }
        var hoje = Gsti.Infra.Relogio.Hoje;
        var esteMes = new DateOnly(hoje.Year, hoje.Month, 1);
        var proximo = esteMes.AddMonths(1);

        // O Infra foi para o próximo mês; o Principal continua neste.
        var corpo = Get($"/kanban?visao=calendario&mes_{infra.Id}={proximo:yyyy-MM}").AssertOk()
            .AssertSeeInOrder("Portal · Principal", Nome(esteMes), "Portal · Infra", Nome(proximo)).Corpo;
        // A seta do Principal muda só o mês dele e mantém o do Infra.
        Assert.Contains($"mes_{principal.Id}={esteMes.AddMonths(1):yyyy-MM}", corpo);
        Assert.Contains($"mes_{infra.Id}={proximo:yyyy-MM}", corpo);
    }
}
