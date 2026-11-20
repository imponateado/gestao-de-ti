using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// A tela inicial: o relatório do dia (indicadores e tudo o que aconteceu hoje) nas tarefas que a pessoa vê.
/// Não é um recurso novo, só uma leitura de /tarefas e das conversas, como o Kanban.
/// </summary>
public class HojeController : ControladorBase
{
    /// <summary>Quantos registros do dia a linha do tempo mostra.</summary>
    public const int RegistrosNoDia = 100;

    /// <param name="Link">Para onde o indicador leva (a lista que explica o número); null = não leva.</param>
    public record Indicador(string Nome, int Valor, string Detalhe, string? Link = null, bool Alerta = false);

    public record Tela(DateOnly Dia, List<Indicador> Indicadores, List<Mensagem> Registros, int TotalDeRegistros);

    [HttpGet("/hoje"), Pode("tarefas.ver")]
    public IActionResult Index()
    {
        var hoje = Relogio.Hoje;
        var inicio = hoje.ToDateTime(TimeOnly.MinValue);
        var tarefas = Banco.TarefasVisiveisPara(Eu);
        var ids = tarefas.Select(t => t.Id);
        var doDia = Banco.Mensagens.Where(m => ids.Contains(m.TarefaId) && m.CreatedAt >= inicio);
        var abertas = tarefas.Where(t => t.Status != "Concluída");
        // Os indicadores levam ao Kanban só para quem pode vê-lo.
        string? Kanban(string caminho) => Eu.TemPermissao("kanban.ver") ? caminho : null;

        var indicadores = new List<Indicador>
        {
            new("Abertas hoje", tarefas.Count(t => t.CreatedAt >= inicio), "tarefas criadas desde 00:00"),
            new("Concluídas hoje", doDia.Count(m => m.Tipo == Mensagem.TipoEvento && m.Texto.StartsWith("Status:") && m.Texto.EndsWith("→ Concluída")),
                "passaram para Concluída", Kanban("/kanban")),
            new("Em andamento", abertas.Count(t => t.Status == "Em andamento"), "sendo feitas agora", Kanban("/kanban")),
            new("Vencem hoje", abertas.Count(t => t.Prazo == hoje), "prazo para hoje", Kanban("/kanban?visao=calendario"), Alerta: true),
            new("Atrasadas", abertas.Count(t => t.Prazo < hoje), "prazo já passou", Kanban("/kanban?visao=tabela"), Alerta: true),
            new("Mensagens hoje", doDia.Count(m => m.Tipo == Mensagem.TipoMensagem), "escritas nas conversas"),
        };
        if (Eu.TemPermissao("emails.usar"))
        {
            indicadores.Add(new("E-mails para revisar",
                Banco.EmailsRecebidos.Count(e => e.Conexao!.PessoaId == Eu.Id && e.Situacao == EmailRecebido.Pendente),
                "esperando aprovação", "/emails", Alerta: true));
        }

        // shortcut: mostra só os 100 registros mais recentes do dia; paginar se um dia passar disso com frequência.
        var registros = doDia.Include(m => m.Tarefa).Include(m => m.Autor)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Take(RegistrosNoDia).ToList();

        return View(new Tela(hoje, indicadores, registros, doDia.Count()));
    }
}
