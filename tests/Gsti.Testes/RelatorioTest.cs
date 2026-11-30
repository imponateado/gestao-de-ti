using System.Globalization;
using Gsti.Controllers;
using Gsti.Infra;
using Gsti.Modelos;

namespace Gsti.Testes;

public class RelatorioTest : TesteBase
{
    [Fact]
    public void Relatorios_so_exporta_csv_e_pdf_do_kanban_e_da_sprint()
    {
        EntrarComo();

        Get("/relatorios").AssertOk()
            .AssertSee("<a href=\"/relatorios\" title=\"Relatórios\" aria-current=\"page\">", false)
            .AssertSeeInOrder("Quadro Kanban", "Sprint atual")
            .AssertSee("href=\"/kanban/tarefas.csv\"", false)
            .AssertSee("href=\"/kanban?visao=tabela&amp;imprimir=1\"", false)
            .AssertSee("Nenhuma sprint em andamento hoje.");
        var sprint = new Sprint { Nome = "Sprint 7", Inicio = Relogio.Hoje.AddDays(-3), Fim = Relogio.Hoje.AddDays(10) };
        Banco.Sprints.Add(sprint);
        Banco.SaveChanges();
        Get("/relatorios").AssertSee($"href=\"/sprints/{sprint.Id}/planilha.csv\"", false).AssertSee($"href=\"/sprints/{sprint.Id}?imprimir=1\"", false);
        // No menu lateral, não no topo do Kanban.
        Get("/kanban").AssertSee("<a href=\"/relatorios\" title=\"Relatórios\"", false).AssertDontSee("class=\"botao\" href=\"/relatorios", false);
    }

    [Fact]
    public void Cada_bloco_so_para_quem_ve_a_tela()
    {
        Banco.Papeis.Add(new Papel { Nome = "Só sprint", Permissoes = ["sprints.ver"] });
        Banco.SaveChanges();
        EntrarComo("Lia", "lia@exemplo.com", "Só sprint", admin: false);

        Get("/relatorios").AssertOk().AssertSee("Sprint atual").AssertDontSee("Quadro Kanban").AssertDontSee("tarefas.csv", false);
    }
}
