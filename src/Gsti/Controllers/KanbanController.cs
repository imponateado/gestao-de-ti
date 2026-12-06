using System.Globalization;
using System.Text;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// O quadro das tarefas e as outras visões das mesmas tarefas filtradas (lista, tabela, calendário, Gantt,
/// atividade), mais a planilha CSV. Não é um recurso novo, só outras formas de ver /tarefas.
/// </summary>
public class KanbanController : ControladorBase
{
    /// <summary>A coluna Concluída mostra só o que foi concluído nestes últimos dias.</summary>
    public const int DiasDeConcluidas = 14;

    /// <summary>Visões do quadro, na ordem das abas. A primeira é a padrão.</summary>
    public static readonly OrderedDictionary<string, string> Visoes = new()
    {
        ["quadro"] = "Quadro", ["lista"] = "Lista", ["tabela"] = "Tabela",
        ["calendario"] = "Calendário", ["gantt"] = "Gantt", ["eisenhower"] = "Eisenhower", ["atividade"] = "Atividade",
    };

    /// <summary>Quantos eventos a aba Atividade mostra.</summary>
    public const int EventosNaAtividade = 50;

    /// <param name="DeEmail">A tarefa veio de um e-mail (tem mensagem com impressão): pode ser avisada na conversa dele.</param>
    public record Card(Tarefa Tarefa, int Mensagens, int Anexos, bool DeEmail = false);

    public record Filtro(int? ProjetoId, int? ResponsavelId, int? SprintId, bool Importantes, string? Tag = null, int? QuadroId = null)
    {
        public bool Vazio => this == new Filtro(null, null, null, false);

        /// <summary>Os filtros como query string (sem "?"), para as abas, o calendário e a planilha.</summary>
        public string Query() => string.Join("&", new[]
        {
            ProjetoId is { } p ? $"projeto_id={p}" : null,
            QuadroId is { } q ? $"quadro_id={q}" : null,
            ResponsavelId is { } r ? $"responsavel_id={r}" : null,
            SprintId is { } s ? $"sprint_id={s}" : null,
            Importantes ? "importantes=1" : null,
            Tag is { } tag ? "tag=" + Uri.EscapeDataString(tag) : null,
        }.Where(p => p is not null));

        public string Url(string visao, string? extra = null) =>
            "/kanban?" + string.Join("&", new[] { $"visao={visao}", extra, Query() }.Where(p => !string.IsNullOrEmpty(p)));
    }

    /// <param name="Visiveis">Todas as tarefas que a pessoa vê, não só as do quadro: o modal leva as relacionadas por elas, e
    /// uma relacionada que ficasse fora seria desfeita ao salvar.</param>
    /// <param name="Mes">Primeiro dia do mês do calendário.</param>
    /// <param name="Eventos">Só na aba Atividade.</param>
    /// <summary>Uma coluna da tela: sem quadro, um status (Chave = status); com quadro, uma coluna dele.</summary>
    public record Grupo(string Chave, string Titulo, string Status, int? ColunaId, List<Card> Cards);

    /// <summary>Um quadro na tela com todos empilhados; Quadro null = as tarefas sem quadro (sem projeto), pelos seis status.</summary>
    public record Secao(Quadro? Quadro, List<Grupo> Colunas)
    {
        public int Total => Colunas.Sum(c => c.Cards.Count);
    }

    /// <param name="Quadro">O quadro aberto pela aba (quadro_id); Colunas são as dele. Sem, Colunas são os seis status.</param>
    /// <param name="Secoes">Sem quadro aberto: todos os quadros (do projeto filtrado ou de todos), cada um com as suas colunas e
    /// tarefas, mais "Sem projeto". A visão Quadro os empilha; Lista e Gantt agrupam por eles.</param>
    /// <param name="Quadros">Os quadros do projeto filtrado, para as abas.</param>
    /// <param name="Caixas">Os e-mails das contas conectadas da pessoa, para mostrar o endereço do quadro.</param>
    public record Tela(List<Grupo> Colunas, Filtro Filtro, TarefaController.Tela Tarefas, ISet<int> Visiveis,
        string Visao, DateOnly Mes, List<Mensagem> Eventos, List<string> Tags, Quadro? Quadro = null, List<Quadro>? Quadros = null, List<string>? Caixas = null, List<Secao>? Secoes = null)
    {
        public IEnumerable<Card> Todos => Colunas.SelectMany(c => c.Cards);
    }

    [HttpGet("/kanban"), Pode("tarefas.ver")]
    public async Task<IActionResult> Index()
    {
        var entrada = await LerEntrada();
        var filtro = LerFiltro(entrada);
        // Os quadros do projeto filtrado (ou de todos). A aba abre um; sem aba, a visão Quadro mostra todos empilhados.
        var quadros = Banco.Quadros.Where(q => filtro.ProjetoId == null || q.ProjetoId == filtro.ProjetoId)
            .Include(q => q.Colunas).Include(q => q.Projeto).ToList()
            .EmOrdemAlfabetica(q => q.Projeto!.Nome + " " + q.Id.ToString("D9"));
        var quadro = quadros.FirstOrDefault(q => q.Id == filtro.QuadroId);
        filtro = filtro with { QuadroId = quadro?.Id };
        var visao = entrada.Texto("visao") is { } v && Visoes.ContainsKey(v) && (v != "eisenhower" || Eu.TemPermissao("eisenhower.ver")) ? v : Visoes.GetAt(0).Key;
        var mes = DateOnly.TryParseExact(entrada.Texto("mes"), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : new DateOnly(Relogio.Hoje.Year, Relogio.Hoje.Month, 1);

        var cards = Ordenar(ComTag(Cards(Consultar(filtro, todas: visao == "tabela")), filtro));
        // Com quadro, as colunas dele e as tarefas dele; sem, os seis status.
        var colunas = quadro is null ? PorStatus(cards) : DoQuadro(quadro, cards);
        List<Secao>? secoes = null;
        if (quadro is null && quadros.Count > 0)
        {
            secoes = quadros.Select(q => new Secao(q, DoQuadro(q, cards.Where(c => c.Tarefa.QuadroId == q.Id).ToList()))).ToList();
            var soltas = cards.Where(c => !quadros.Any(q => q.Id == c.Tarefa.QuadroId)).ToList();
            if (soltas.Count > 0) secoes.Add(new Secao(null, PorStatus(soltas)));
        }
        var ids = cards.Select(c => c.Tarefa.Id).ToList();
        var eventos = visao != "atividade" ? [] : Banco.Mensagens
            .Where(e => e.Tipo == Mensagem.TipoEvento && ids.Contains(e.TarefaId))
            .Include(e => e.Tarefa).Include(e => e.Autor)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Take(EventosNaAtividade).ToList();

        return View(new Tela(colunas, filtro, TarefaController.MontarTela(Banco, cards.Select(c => c.Tarefa).ToList()),
            Banco.TarefasVisiveisPara(Eu).Select(t => t.Id).ToHashSet(), visao, mes, eventos,
            // As tags de todas as tarefas que a pessoa vê, para o filtro.
            Banco.TarefasVisiveisPara(Eu).Select(t => t.Tags).ToList().SelectMany(t => t).DistinctBy(t => t.ToLowerInvariant()).ToList().EmOrdemAlfabetica(t => t),
            quadro, quadros, Banco.Conexoes.Where(c => c.PessoaId == Eu.Id && c.Email != null).Select(c => c.Email!).ToList(), secoes));
    }

    private static List<Grupo> PorStatus(List<Card> cards) =>
        Tarefa.StatusPossiveis.Select(s => new Grupo(s, s, s, null, cards.Where(c => c.Tarefa.Status == s).ToList())).ToList();

    private static List<Grupo> DoQuadro(Quadro quadro, List<Card> cards) => quadro.Colunas.OrderBy(c => c.Ordem).ThenBy(c => c.Id)
        .Select(col => new Grupo(col.Id.ToString(), col.Titulo, col.Status, col.Id, cards.Where(c => c.Tarefa.QuadroId == quadro.Id && quadro.ColunaDe(c.Tarefa) == col).ToList()))
        .ToList();

    /// <summary>
    /// A planilha das tarefas (com os mesmos filtros), para abrir no Excel ou no Google Planilhas. Traz o mesmo que a
    /// visão Tabela (e o PDF dela), inclusive as concluídas há mais de 14 dias.
    /// </summary>
    [HttpGet("/kanban/tarefas.csv"), Pode("tarefas.ver")]
    public async Task<IActionResult> Planilha()
    {
        var filtro = LerFiltro(await LerEntrada());
        var cards = Ordenar(ComTag(Cards(Consultar(filtro, todas: true)), filtro))
            .OrderBy(c => Array.IndexOf(Tarefa.StatusPossiveis, c.Tarefa.Status)).ToList();
        string Data(DateOnly? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
        string SimNao(bool b) => b ? "Sim" : "Não";

        var csv = new StringBuilder();
        Linha(csv, "Número", "Título", "Status", "Triagem", "Importante", "Responsável", "Projeto", "Sprint", "Abertura", "Prazo", "Atrasada", "Tags", "Checklist");
        foreach (var t in cards.Select(c => c.Tarefa))
        {
            Linha(csv, t.Numero(), t.Titulo, t.Status, t.Triagem, SimNao(t.Importante()), t.Responsavel?.Nome,
                t.Projeto?.Nome, t.Sprint?.Nome, Data(t.Abertura), Data(t.Prazo), SimNao(t.Atrasada()),
                string.Join(", ", t.Tags), t.ResumoDaChecklist());
        }

        return Csv(csv, $"tarefas-{Relogio.Hoje:yyyy-MM-dd}.csv");
    }

    /// <summary>BOM + ";" é o que o Excel em português abre direto, com acentos e colunas certas.</summary>
    public static FileContentResult Csv(StringBuilder csv, string nome) =>
        new(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8") { FileDownloadName = nome };

    /// <summary>Uma linha do CSV. Texto que o Excel leria como fórmula (=, +, -, @) ganha um apóstrofo na frente.</summary>
    public static void Linha(StringBuilder csv, params string?[] campos)
    {
        csv.Append(string.Join(";", campos.Select(campo =>
        {
            var valor = campo ?? "";
            var formula = valor.Length > 0 && "=+-@\t\r".Contains(valor[0]);
            if (formula) valor = "'" + valor;
            return formula || valor.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{valor.Replace("\"", "\"\"")}\"" : valor;
        })));
        csv.Append("\r\n");
    }

    private static Filtro LerFiltro(Entrada entrada) =>
        new(entrada.Inteiro("projeto_id"), entrada.Inteiro("responsavel_id"), entrada.Inteiro("sprint_id"), entrada.Booleano("importantes"), entrada.Texto("tag"), entrada.Inteiro("quadro_id"));

    // shortcut: a tag é filtrada em memória (a coluna é JSON); levar para SQL (json_each) se o quadro ficar lento.
    private static List<Card> ComTag(List<Card> cards, Filtro filtro) => filtro.Tag is not { } tag ? cards
        : cards.Where(c => c.Tarefa.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>As tarefas visíveis com os filtros; das concluídas, só as dos últimos 14 dias.</summary>
    /// <param name="todas">A tabela (a antiga tela de Tarefas) mostra também as concluídas há mais tempo.</param>
    private IQueryable<Tarefa> Consultar(Filtro filtro, bool todas = false)
    {
        var consulta = Banco.TarefasVisiveisPara(Eu);
        if (filtro.ProjetoId is { } projeto) consulta = consulta.Where(t => t.ProjetoId == projeto);
        if (filtro.QuadroId is { } quadro) consulta = consulta.Where(t => t.QuadroId == quadro);
        if (filtro.ResponsavelId is { } responsavel) consulta = consulta.Where(t => t.ResponsavelId == responsavel);
        if (filtro.SprintId is { } sprint) consulta = consulta.Where(t => t.SprintId == sprint);
        if (filtro.Importantes) consulta = consulta.Where(t => Tarefa.TriagensImportantes.Contains(t.Triagem));

        // Concluída: só as que entraram nela há até 14 dias, pela data do último evento "Status: … → Concluída"
        // (sem evento, conta a última alteração da tarefa).
        if (todas) return consulta;
        var limite = Relogio.Agora.AddDays(-DiasDeConcluidas);
        return consulta.Where(t => t.Status != "Concluída"
            || (t.Mensagens.AsQueryable().Where(Mensagem.EventoDeConcluida).Max(m => m.CreatedAt)
                ?? t.UpdatedAt) >= limite);
    }

    /// <summary>Urgentes primeiro, depois o prazo mais perto (sem prazo no fim), depois o número.</summary>
    private static List<Card> Ordenar(List<Card> cards) => cards
        .OrderByDescending(c => c.Tarefa.Urgente()).ThenBy(c => c.Tarefa.Prazo ?? DateOnly.MaxValue).ThenBy(c => c.Tarefa.Id)
        .ToList();

    /// <summary>Os cards (tarefa, mensagens, anexos) de uma consulta de tarefas, com o que o card mostra. </summary>
    public static List<Card> Cards(IQueryable<Tarefa> consulta) => consulta
        .Include(t => t.Responsavel).Include(t => t.Projeto).Include(t => t.Sprint)
        .Include(t => t.RelacionadasComoA).Include(t => t.RelacionadasComoB)
        .AsSplitQuery()
        .Select(t => new Card(t, t.Mensagens.Count(m => m.Tipo == Mensagem.TipoMensagem), t.Mensagens.SelectMany(m => m.Anexos).Count(),
            t.Mensagens.Any(m => m.Impressao != null)))
        .ToList();

    /// <summary>Um quadrante da matriz de Eisenhower: o endereço (data-quadrante), o nome, o eixo e a frase de ação.</summary>
    public record Quadrante(string Chave, string Nome, bool Importante, bool Urgente, string Eixo, string Acao, string Vazio, List<Card> Cards)
    {
        /// <summary>A triagem que cai neste quadrante: é o que arrastar um card para cá grava.</summary>
        public string Triagem => Tarefa.Triagens.Single(n => n.Importante == Importante && n.Urgente == Urgente).Nome;
    }

    /// <summary>A aba Eisenhower: os quatro quadrantes (importante × urgente) das tarefas não concluídas, por prazo.</summary>
    public static List<Quadrante> Quadrantes(IEnumerable<Card> todos)
    {
        // A triagem da tarefa decide o quadrante (Tarefa.Triagens); sem triagem, Eliminar.
        var cards = todos.Where(c => c.Tarefa.Status != "Concluída")
            .OrderBy(c => c.Tarefa.Prazo ?? DateOnly.MaxValue).ThenBy(c => c.Tarefa.Id)
            .ToList();

        List<Card> Em(bool importante, bool urgente) => cards.Where(c => c.Tarefa.Importante() == importante && c.Tarefa.Urgente() == urgente).ToList();

        return
        [
            new("fazer-agora", "Fazer agora", true, true, "Importante · urgente", "Faça você mesmo, hoje", "Nada pegando fogo", Em(true, true)),
            new("agendar", "Agendar", true, false, "Importante · não urgente", "Reserve um horário para fazer", "Solte aqui o que merece um horário", Em(true, false)),
            new("delegar", "Delegar", false, true, "Não importante · urgente", "Passe para quem possa fazer", "Nada para repassar agora", Em(false, true)),
            new("eliminar", "Eliminar", false, false, "Não importante · não urgente", "Corte ou deixe para depois", "Nada para cortar agora", Em(false, false)),
        ];
    }
}
