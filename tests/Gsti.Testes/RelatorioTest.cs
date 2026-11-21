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
            .AssertSeeInOrder("Quadro Kanban", "Sprint semanal")
            .AssertSee("href=\"/kanban/tarefas.csv\"", false)
            .AssertSee("href=\"/kanban?visao=tabela&amp;imprimir=1\"", false)
            .AssertSee("action=\"/sprints/semana.csv\"", false)
            .AssertSee("formaction=\"/sprints\"", false);
        // No menu lateral, não no topo do Kanban.
        Get("/kanban").AssertSee("<a href=\"/relatorios\" title=\"Relatórios\"", false).AssertDontSee("class=\"botao\" href=\"/relatorios", false);
    }

    [Fact]
    public void Cada_bloco_so_para_quem_ve_a_tela()
    {
        Banco.Papeis.Add(new Papel { Nome = "Só sprint", Permissoes = ["sprints.ver"] });
        Banco.SaveChanges();
        EntrarComo("Lia", "lia@exemplo.com", "Só sprint", admin: false);

        Get("/relatorios").AssertOk().AssertSee("Sprint semanal").AssertDontSee("Quadro Kanban").AssertDontSee("tarefas.csv", false);
    }

    [Fact]
    public void Csv_da_sprint_da_semana_com_as_duas_colunas()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var segunda = SprintController.Segunda(Relogio.Hoje);
        string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Post("/sprints/tarefas", new { semana = Iso(segunda), pessoa_id = ana.Id, descricao = "Inventário" });
        Post("/sprints/tarefas", new { semana = Iso(segunda.AddDays(7)), pessoa_id = ana.Id, descricao = "=Fórmula" });

        var resposta = Get($"/sprints/semana.csv?semana={Iso(segunda.AddDays(2))}").AssertOk();
        Assert.StartsWith("text/csv", resposta.Cabecalho("Content-Type"));
        var linhas = resposta.Corpo.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Sprint;Semana;Pessoa;O que tem;Status", linhas[0]);
        Assert.Equal($"Sprint da semana;{segunda.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)};Ana;Inventário;Parado", linhas[1]);
        Assert.StartsWith("Próxima sprint;", linhas[2]);
        Assert.Contains("'=Fórmula", linhas[2]);
    }
}
