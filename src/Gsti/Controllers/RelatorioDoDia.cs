using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Dados;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// O card "Hoje" do Início: indicadores que pedem ação e o saldo de cada tarefa mexida hoje, nas tarefas que a pessoa vê.
/// Não é um recurso novo, só uma leitura de /tarefas e das conversas, como o Kanban.
/// </summary>
public static class RelatorioDoDia
{
    /// <param name="Link">Para onde o indicador leva (a lista que explica o número); null = não leva.</param>
    public record Indicador(string Nome, int Valor, string Detalhe, string? Link = null, bool Alerta = false);

    /// <summary>O saldo do dia de uma tarefa. De: o status antes da primeira mudança de hoje (null = não mudou).</summary>
    public record Resumo(Tarefa Tarefa, string? De, bool AbertaHoje, int Mensagens, DateTime? Ultima)
    {
        public bool MudouStatus => De is not null && De != Tarefa.Status;
    }

    public const int PorPagina = 10;

    /// <param name="Tarefas">Só as da página pedida.</param>
    public record Tela(DateOnly Dia, List<Indicador> Indicadores, List<Resumo> Tarefas, int Pagina, int Paginas);

    public static Tela Montar(Banco Banco, Pessoa Eu, int pagina)
    {
        var hoje = Relogio.Hoje;
        var inicio = hoje.ToDateTime(TimeOnly.MinValue);
        var tarefas = Banco.TarefasVisiveisPara(Eu);
        var ids = tarefas.Select(t => t.Id);
        var doDia = Banco.Mensagens.Where(m => ids.Contains(m.TarefaId) && m.CreatedAt >= inicio);
        var abertas = tarefas.Where(t => t.Status != "Concluída");
        // Os indicadores levam ao Kanban só para quem pode vê-lo.

        var indicadores = new List<Indicador>
        {
            new("Abertas hoje", tarefas.Count(t => t.CreatedAt >= inicio), "tarefas criadas desde 00:00"),
            new("Concluídas hoje", doDia.Count(Mensagem.EventoDeConcluida),
                "passaram para Concluída", "/kanban"),
            new("Vencem hoje", abertas.Count(t => t.Prazo == hoje), "prazo para hoje", "/kanban?visao=calendario", Alerta: true),
            new("Atrasadas", abertas.Count(t => t.Prazo < hoje), "prazo já passou", "/kanban?visao=tabela", Alerta: true),
        };
        if (Eu.TemPermissao("emails.usar"))
        {
            // Conta conversas, como a aba Recebidos: uma conversa com várias respostas é uma linha lá e uma tarefa ao aprovar.
            var conversas = Banco.EmailsRecebidos.Where(e => e.Conexao!.PessoaId == Eu.Id && e.Situacao == EmailRecebido.Pendente)
                .ToList().Select(e => e.ChaveDaConversa()).Distinct().Count();
            indicadores.Add(new("E-mails para revisar", conversas, conversas == 1 ? "conversa esperando aprovação" : "conversas esperando aprovação",
                "/emails", Alerta: true));
        }

        // shortcut: o saldo do dia é calculado em memória e só a página vai para a tela, levar para SQL se um dia tiver milhares de mensagens.
        // Uma linha por tarefa com o saldo do dia; ida e volta de status sem conversa não é importante.
        var resumos = doDia.Include(m => m.Tarefa).ToList().GroupBy(m => m.TarefaId).Select(g =>
        {
            var primeira = g.Where(m => m.Tipo == Mensagem.TipoEvento && m.Texto.StartsWith(Mensagem.InicioDoEventoDeStatus))
                .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).FirstOrDefault();
            var tarefa = g.First().Tarefa!;
            return new Resumo(tarefa, primeira?.Texto[Mensagem.InicioDoEventoDeStatus.Length..].Split(Mensagem.Seta)[0], tarefa.CreatedAt >= inicio,
                g.Count(m => m.Tipo == Mensagem.TipoMensagem), g.Max(m => m.CreatedAt));
        }).Where(r => r.AbertaHoje || r.MudouStatus || r.Mensagens > 0).OrderByDescending(r => r.Ultima).ThenByDescending(r => r.Tarefa.Id).ToList();

        var paginas = Math.Max(1, (int)Math.Ceiling(resumos.Count / (double)PorPagina));
        pagina = Math.Clamp(pagina, 1, paginas);
        return new Tela(hoje, indicadores, resumos.Skip((pagina - 1) * PorPagina).Take(PorPagina).ToList(), pagina, paginas);
    }
}
