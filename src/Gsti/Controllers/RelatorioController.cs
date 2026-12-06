using Gsti.Infra;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>
/// Relatórios: só a tela de exportar. Planilha (XLSX) e PDF, gerados no servidor, do quadro Kanban, da sprint atual e, por
/// área, de cada pessoa, sprint e projeto (os do Kanban com o filtro escolhido); cada bloco aparece para quem pode ver aquela tela.
/// </summary>
public class RelatorioController : ControladorBase
{
    /// <summary>Uma linha de área: o filtro do Kanban (responsavel_id, sprint_id ou projeto_id) e quantas tarefas a pessoa logada vê ali.</summary>
    public record Linha(int Id, string Nome, string? Detalhe, int Tarefas);

    public record Tela(List<Linha> Pessoas, List<Linha> Sprints, List<Linha> Projetos);

    [HttpGet("/relatorios")]
    public IActionResult Index()
    {
        if (!Eu.TemPermissao("tarefas.ver")) return View(new Tela([], [], []));

        // Todas as que a pessoa enxerga, concluídas inclusive: o mesmo que o CSV e a Tabela trazem.
        var visiveis = Banco.TarefasVisiveisPara(Eu);
        var porPessoa = visiveis.Where(t => t.ResponsavelId != null).GroupBy(t => t.ResponsavelId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var porSprint = visiveis.Where(t => t.SprintId != null).GroupBy(t => t.SprintId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var porProjeto = visiveis.Where(t => t.ProjetoId != null).GroupBy(t => t.ProjetoId!.Value).ToDictionary(g => g.Key, g => g.Count());

        return View(new Tela(
            Banco.PessoasAtivasEmOrdem().Select(p => new Linha(p.Id, p.Nome, null, porPessoa.GetValueOrDefault(p.Id))).ToList(),
            SprintController.DaMaisRecente(Banco).Select(l => new Linha(l.Sprint.Id, l.Sprint.Nome, l.Sprint.Periodo(), porSprint.GetValueOrDefault(l.Sprint.Id))).ToList(),
            Banco.Projetos.ToList().EmOrdemAlfabetica(p => p.Nome).Select(p => new Linha(p.Id, p.Nome, null, porProjeto.GetValueOrDefault(p.Id))).ToList()));
    }
}
