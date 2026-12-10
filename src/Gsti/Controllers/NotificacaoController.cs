using Gsti.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>Onde a pessoa foi marcada (@apelido) nas conversas das tarefas. Cada um vê e lê só as próprias.</summary>
public class NotificacaoController : ControladorBase
{
    [HttpGet("/notificacoes")]
    public IActionResult Index() => View(Banco.NotificacoesDe(Eu.Id)
        .Include(n => n.Tarefa).Include(n => n.Mensagem).ThenInclude(m => m!.Autor)
        .OrderByDescending(n => n.Id).ToList());

    /// <summary>Abrir marca como lida e leva à tarefa, que a Tabela do Kanban abre pelo #editar-{id}.</summary>
    [HttpPut("/notificacoes/{id:int}")]
    public IActionResult Atualizar(int id)
    {
        if (Banco.NotificacoesDe(Eu.Id).FirstOrDefault(n => n.Id == id) is not { } notificacao)
        {
            return NotFound();
        }

        notificacao.LidaEm ??= Relogio.Agora;
        Banco.SaveChanges();
        return Redirect($"/kanban?visao=tabela#editar-{notificacao.TarefaId}");
    }
}
