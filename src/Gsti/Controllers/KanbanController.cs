using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>O quadro das tarefas: uma coluna por status. Não é um recurso novo, só outra forma de ver /tarefas.</summary>
public class KanbanController : ControladorBase
{
    /// <summary>A coluna Concluída mostra só o que foi concluído nestes últimos dias.</summary>
    public const int DiasDeConcluidas = 14;

    public record Card(Tarefa Tarefa, int Mensagens, int Anexos);

    public record Filtro(int? ProjetoId, int? ResponsavelId, int? SprintId, bool Importantes);

    /// <param name="Visiveis">Todas as tarefas que a pessoa vê, não só as do quadro: o modal leva as relacionadas por elas, e
    /// uma relacionada que ficasse fora seria desfeita ao salvar.</param>
    public record Tela(Dictionary<string, List<Card>> Colunas, Filtro Filtro, TarefaController.Tela Tarefas, ISet<int> Visiveis);

    [HttpGet("/kanban"), Pode("kanban.ver")]
    public async Task<IActionResult> Index()
    {
        var entrada = await LerEntrada();
        var filtro = new Filtro(entrada.Inteiro("projeto_id"), entrada.Inteiro("responsavel_id"), entrada.Inteiro("sprint_id"), entrada.Booleano("importantes"));

        var consulta = Banco.TarefasVisiveisPara(Eu);
        if (filtro.ProjetoId is { } projeto) consulta = consulta.Where(t => t.ProjetoId == projeto);
        if (filtro.ResponsavelId is { } responsavel) consulta = consulta.Where(t => t.ResponsavelId == responsavel);
        if (filtro.SprintId is { } sprint) consulta = consulta.Where(t => t.SprintId == sprint);
        if (filtro.Importantes) consulta = consulta.Where(t => t.Importante);

        // Concluída: só as que entraram nela há até 14 dias, pela data do último evento "Status: … → Concluída"
        // (sem evento, conta a última alteração da tarefa).
        var limite = Relogio.Agora.AddDays(-DiasDeConcluidas);
        consulta = consulta.Where(t => t.Status != "Concluída"
            || (t.Mensagens.Where(m => m.Tipo == Mensagem.TipoEvento && m.Texto.StartsWith("Status:") && m.Texto.EndsWith("→ Concluída")).Max(m => m.CreatedAt)
                ?? t.UpdatedAt) >= limite);

        var cards = Cards(consulta)
            // Dentro da coluna: urgente pela triagem primeiro, depois o prazo mais perto (sem prazo no fim), depois o número.
            .OrderByDescending(c => c.Tarefa.Urgente()).ThenBy(c => c.Tarefa.Prazo ?? DateOnly.MaxValue).ThenBy(c => c.Tarefa.Id)
            .ToList();

        var colunas = Tarefa.StatusPossiveis.ToDictionary(s => s, s => cards.Where(c => c.Tarefa.Status == s).ToList());
        return View(new Tela(colunas, filtro, TarefaController.MontarTela(Banco, cards.Select(c => c.Tarefa).ToList()),
            Banco.TarefasVisiveisPara(Eu).Select(t => t.Id).ToHashSet()));
    }

    /// <summary>Os cards (tarefa, mensagens, anexos) de uma consulta de tarefas, com o que o card mostra. Também usado pela matriz.</summary>
    public static List<Card> Cards(IQueryable<Tarefa> consulta) => consulta
        .Include(t => t.Responsavel).Include(t => t.Triagem)
        .Include(t => t.RelacionadasComoA).Include(t => t.RelacionadasComoB)
        .AsSplitQuery()
        .Select(t => new Card(t, t.Mensagens.Count(m => m.Tipo == Mensagem.TipoMensagem), t.Mensagens.SelectMany(m => m.Anexos).Count()))
        .ToList();
}
