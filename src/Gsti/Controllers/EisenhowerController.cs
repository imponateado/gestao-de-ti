using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>A matriz de Eisenhower: as mesmas tarefas do Kanban, em quatro quadrantes (importante × urgente).</summary>
public class EisenhowerController : ControladorBase
{
    /// <summary>Um quadrante: o endereço (data-quadrante), o nome, o eixo e a frase de ação.</summary>
    public record Quadrante(string Chave, string Nome, bool Importante, bool Urgente, string Eixo, string Acao, string Vazio, List<KanbanController.Card> Cards);

    /// <param name="Visiveis">Todas as tarefas que a pessoa vê (ver KanbanController.Tela).</param>
    public record Tela(List<Quadrante> Quadrantes, TarefaController.Tela Tarefas, ISet<int> Visiveis);

    [HttpGet("/eisenhower"), Pode("eisenhower.ver")]
    public IActionResult Index()
    {
        var cards = KanbanController.Cards(Banco.TarefasVisiveisPara(Eu).Where(t => t.Status != "Concluída"));
        return View(new Tela(Quadrantes(cards), TarefaController.MontarTela(Banco, cards.Select(c => c.Tarefa).ToList()),
            Banco.TarefasVisiveisPara(Eu).Select(t => t.Id).ToHashSet()));
    }

    /// <summary>Os quatro quadrantes das tarefas não concluídas, por prazo. Também a aba Eisenhower do Kanban.</summary>
    public static List<Quadrante> Quadrantes(IEnumerable<KanbanController.Card> todos)
    {
        // Urgente é pela triagem ou pelo prazo (Tarefa.Urgente), como no Kanban.
        var cards = todos.Where(c => c.Tarefa.Status != "Concluída")
            .OrderBy(c => c.Tarefa.Prazo ?? DateOnly.MaxValue).ThenBy(c => c.Tarefa.Id)
            .ToList();

        List<KanbanController.Card> Em(bool importante, bool urgente) => cards.Where(c => c.Tarefa.Importante == importante && c.Tarefa.Urgente() == urgente).ToList();

        return
        [
            new("fazer-agora", "Fazer agora", true, true, "Importante · urgente", "Faça você mesmo, hoje", "Nada pegando fogo", Em(true, true)),
            new("agendar", "Agendar", true, false, "Importante · não urgente", "Reserve um horário para fazer", "Solte aqui o que merece um horário", Em(true, false)),
            new("delegar", "Delegar", false, true, "Não importante · urgente", "Passe para quem possa fazer", "Nada para repassar agora", Em(false, true)),
            new("eliminar", "Eliminar", false, false, "Não importante · não urgente", "Corte ou deixe para depois", "Nada para cortar agora", Em(false, false)),
        ];
    }
}
