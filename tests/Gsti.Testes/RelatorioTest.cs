using System.Globalization;
using Gsti.Controllers;
using Gsti.Infra;
using Gsti.Modelos;

namespace Gsti.Testes;

public class RelatorioTest : TesteBase
{
    [Fact]
    public void Relatorios_so_exporta_planilha_e_pdf_do_kanban_e_da_sprint()
    {
        EntrarComo();

        Get("/relatorios").AssertOk()
            .AssertSee("<a href=\"/relatorios\" title=\"Relatórios\" aria-current=\"page\">", false)
            .AssertSeeInOrder("Quadro Kanban", "Sprint atual")
            .AssertSee("href=\"/kanban/tarefas.xlsx\"", false)
            .AssertSee("href=\"/kanban/tarefas.pdf\"", false)
            .AssertSee("Nenhuma sprint em andamento hoje.");
        var sprint = new Sprint { Nome = "Sprint 7", Inicio = Relogio.Hoje.AddDays(-3), Fim = Relogio.Hoje.AddDays(10) };
        Banco.Sprints.Add(sprint);
        Banco.SaveChanges();
        Get("/relatorios").AssertSee($"href=\"/sprints/{sprint.Id}/planilha.xlsx\"", false).AssertSee($"href=\"/sprints/{sprint.Id}/sprint.pdf\"", false);
        // No menu lateral, não no topo do Kanban.
        Get("/kanban").AssertSee("<a href=\"/relatorios\" title=\"Relatórios\"", false).AssertDontSee("class=\"botao\" href=\"/relatorios", false);
    }

    [Fact]
    public void Cada_bloco_so_para_quem_ve_a_tela()
    {
        Banco.Papeis.Add(new Papel { Nome = "Só sprint", Permissoes = ["sprints.ver"] });
        Banco.SaveChanges();
        EntrarComo("Lia", "lia@exemplo.com", "Só sprint", admin: false);

        Get("/relatorios").AssertOk().AssertSee("Sprint atual").AssertDontSee("Quadro Kanban").AssertDontSee("tarefas.xlsx", false)
            .AssertDontSee("Por pessoa").AssertDontSee("Por projeto");
    }

    [Fact]
    public void Areas_por_pessoa_sprint_e_projeto_exportam_o_kanban_filtrado()
    {
        EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        var sprint = new Sprint { Nome = "Sprint 9", Inicio = Relogio.Hoje, Fim = Relogio.Hoje.AddDays(6) };
        var projeto = new Projeto { Nome = "Portal" };
        Banco.AddRange(sprint, projeto);
        Banco.SaveChanges();
        CriarTarefa("Do Bruno", extra: t => (t.ResponsavelId, t.SprintId, t.ProjetoId) = (bruno.Id, sprint.Id, projeto.Id));
        CriarTarefa("Antiga do Bruno", "Concluída", t => t.ResponsavelId = bruno.Id);

        Get("/relatorios").AssertOk()
            .AssertSeeInOrder("Por pessoa", "Por sprint", "Por projeto")
            .AssertSee($"<option value=\"{bruno.Id}\">Bruno (2 tarefas)</option>", false)
            .AssertSee($"<option value=\"{sprint.Id}\">Sprint 9 · {sprint.Periodo()} (1 tarefa)</option>", false)
            .AssertSee($"<option value=\"{projeto.Id}\">Portal (1 tarefa)</option>", false)
            .AssertSee("<select name=\"responsavel_id\" required>", false).AssertSee("<select name=\"sprint_id\" required>", false)
            .AssertSee("<form class=\"relatorio\" method=\"get\" action=\"/kanban/tarefas.xlsx\">", false)
            .AssertSee("formaction=\"/kanban/tarefas.pdf\" formtarget=\"_blank\"", false);

        // A planilha da pessoa traz também as concluídas.
        var textos = Get($"/kanban/tarefas.xlsx?responsavel_id={bruno.Id}").TextosDaPlanilha();
        Assert.Contains("Do Bruno", textos);
        Assert.Contains("Antiga do Bruno", textos);
    }
}
