using System.Globalization;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// O resumo da semana: entregas, foco (Planner) e o que pede atenção, nas tarefas que a pessoa vê. Não é um
/// recurso novo, só uma leitura das tarefas, das conversas, do Planner e das ausências.
/// </summary>
public class InicioController : ControladorBase
{
    /// <summary>Semana de trabalho usada na carga de reuniões.</summary>
    public const int HorasNaSemana = 40;
    public const int ReunioesIdeal = 30;
    /// <summary>Em andamento sem nada novo há este tanto conta como parada.</summary>
    public const int DiasParada = 7;
    /// <summary>Acima disto o WIP vira alerta.</summary>
    public const int WipLimite = 5;
    public const int SemanasNoGrafico = 8;

    public record Indicador(string Chave, string Nome, string Valor, string Detalhe, bool Alerta = false);
    public record Barra(string Rotulo, string Titulo, decimal Valor);
    public record Insight(string Texto, bool Alerta);

    public record Tela(DateOnly Semana, List<Indicador> Indicadores, List<Barra> HorasPorDia, List<Barra> EntregasPorSemana, List<Insight> Insights, RelatorioDoDia.Tela Hoje);

    private static readonly CultureInfo PtBR = CultureInfo.GetCultureInfo("pt-BR");

    [HttpGet("/inicio"), Pode("tarefas.ver")]
    public async Task<IActionResult> Index()
    {
        var entrada = await LerEntrada();
        var dia = DateOnly.TryParseExact(entrada.Texto("semana"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : Relogio.Hoje;
        var semana = dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));
        var dias = Enumerable.Range(0, 7).Select(semana.AddDays).ToList();

        // ponytail: conclusões calculadas em memória a partir dos eventos; levar para SQL se o volume de tarefas crescer muito.
        var visiveis = Banco.TarefasVisiveisPara(Eu);
        var conclusoes = visiveis.Where(t => t.Status == "Concluída")
            .Select(t => new
            {
                Tarefa = t,
                Quando = t.Mensagens.Where(m => m.Tipo == Mensagem.TipoEvento && m.Texto.StartsWith(Mensagem.InicioDoEventoDeStatus) && m.Texto.EndsWith(Mensagem.FimDoEventoDeConcluida)).Max(m => m.CreatedAt),
            })
            .ToList()
            .Where(c => c.Quando is not null)
            .Select(c => (c.Tarefa, Quando: DateOnly.FromDateTime(c.Quando!.Value)))
            .ToList();
        List<Tarefa> ConcluidasEntre(DateOnly de) => conclusoes.Where(c => c.Quando >= de && c.Quando < de.AddDays(7)).Select(c => c.Tarefa).ToList();
        var daSemana = conclusoes.Where(c => c.Quando >= semana && c.Quando < semana.AddDays(7)).ToList();
        var anterior = ConcluidasEntre(semana.AddDays(-7)).Count;

        var indicadores = new List<Indicador>();
        var diferenca = daSemana.Count - anterior;
        indicadores.Add(new("concluidos", "Concluídos", daSemana.Count.ToString(),
            diferenca == 0 ? "igual à semana anterior" : $"{Math.Abs(diferenca)} a {(diferenca > 0 ? "mais" : "menos")} que a semana anterior"));

        var comPrazo = daSemana.Where(c => c.Tarefa.Prazo is not null).ToList();
        indicadores.Add(comPrazo.Count == 0
            ? new("no-prazo", "Entregas no prazo", "—", daSemana.Count == 0 ? "nenhum concluído na semana" : "nenhum concluído tinha prazo")
            : new("no-prazo", "Entregas no prazo", Porcento(comPrazo.Count(c => c.Quando <= c.Tarefa.Prazo), comPrazo.Count),
                $"{comPrazo.Count(c => c.Quando <= c.Tarefa.Prazo)} de {comPrazo.Count} com prazo"));

        indicadores.Add(daSemana.Count == 0
            ? new("lead-time", "Lead time médio", "—", "nenhum concluído na semana")
            : new("lead-time", "Lead time médio",
                daSemana.Average(c => c.Quando.DayNumber - c.Tarefa.Abertura.DayNumber).ToString("0.#", PtBR) + " d", "da abertura à conclusão"));

        // Planner da própria pessoa
        var ultimoDia = dias[^1];
        var blocos = Banco.BlocosDoPlanner.Where(b => b.PessoaId == Eu.Id && b.Data <= ultimoDia).ToList();
        var ocorrencias = dias.SelectMany(dia => blocos.Where(b => b.OcorreEm(dia)).Select(b => (Dia: dia, Bloco: b))).ToList();
        var feitos = ocorrencias.Count(o => o.Bloco.ConcluidoNo(o.Dia));
        indicadores.Add(ocorrencias.Count == 0
            ? new("plano", "Plano cumprido", "—", "nada planejado no Planner")
            : new("plano", "Plano cumprido", Porcento(feitos, ocorrencias.Count), $"{feitos} de {ocorrencias.Count} blocos feitos"));

        var minutosDeReuniao = ocorrencias.Where(o => o.Bloco.Titulo.Contains("reuni", StringComparison.OrdinalIgnoreCase)).Sum(o => o.Bloco.DuracaoMinutos);
        var cargaDeReunioes = (int)Math.Round(minutosDeReuniao / 60m / HorasNaSemana * 100);
        indicadores.Add(new("reunioes", "Carga de reuniões", $"{cargaDeReunioes}%",
            $"{Horas(minutosDeReuniao)} h · ideal até {ReunioesIdeal}%", cargaDeReunioes > ReunioesIdeal));

        var emAndamento = visiveis.Where(t => t.Status == "Em andamento")
            .Select(t => new { t.Id, Ultima = t.Mensagens.Max(m => m.CreatedAt), t.UpdatedAt })
            .ToList();
        var limiteParada = Relogio.Agora.AddDays(-DiasParada);
        var paradas = emAndamento.Count(t => (new[] { t.Ultima, t.UpdatedAt }.Max() ?? DateTime.MinValue) < limiteParada);
        indicadores.Add(new("wip", "WIP / parados", $"{emAndamento.Count} / {paradas}",
            emAndamento.Count > WipLimite ? $"acima do limite sugerido de {WipLimite}" : $"limite sugerido {WipLimite}", emAndamento.Count > WipLimite || paradas > 0));

        var horasPorDia = dias.Select(dia =>
        {
            var minutos = ocorrencias.Where(o => o.Dia == dia).Sum(o => o.Bloco.DuracaoMinutos);
            var rotulo = $"{DiaCurto(dia)} {dia.Day}";
            return new Barra(rotulo, $"{rotulo}: {Horas(minutos)} h", minutos / 60m);
        }).ToList();

        var entregas = Enumerable.Range(0, SemanasNoGrafico).Reverse().Select(i => semana.AddDays(-7 * i)).Select(inicio =>
        {
            var total = ConcluidasEntre(inicio).Count;
            return new Barra(inicio.ToString("dd/MM", CultureInfo.InvariantCulture), $"Semana de {inicio:dd/MM}: {total}", total);
        }).ToList();

        // O que pede atenção
        var insights = new List<Insight>();
        var atrasadas = visiveis.Where(t => t.Status != "Concluída" && t.Prazo != null && t.Prazo < Relogio.Hoje).OrderBy(t => t.Prazo).ToList();
        if (atrasadas.Count > 0)
        {
            var maisAntiga = atrasadas[0];
            insights.Add(new($"{Plural(atrasadas.Count, "card atrasado", "cards atrasados")}. O mais antigo: #{maisAntiga.Numero()} “{maisAntiga.Titulo}” " +
                $"({Plural(Relogio.Hoje.DayNumber - maisAntiga.Prazo!.Value.DayNumber, "dia", "dias")}).", true));
        }
        if (emAndamento.Count > WipLimite)
        {
            insights.Add(new($"WIP alto: {emAndamento.Count} cards em andamento. Termine antes de puxar novos para reduzir a troca de contexto.", true));
        }
        if (paradas > 0)
        {
            insights.Add(new($"{Plural(paradas, "card em andamento", "cards em andamento")} sem movimento há {DiasParada} dias ou mais: revise ou devolva ao backlog.", true));
        }
        foreach (var feriado in dias.Select(dia => (Dia: dia, Nome: Feriados.Em(dia))).Where(f => f.Nome is not null))
        {
            insights.Add(new($"Feriado: {feriado.Nome} ({DiaCurto(feriado.Dia).ToLowerInvariant()} {feriado.Dia:dd/MM}). Revise prazos e o que vence no período.", false));
        }
        var ausentes = Banco.AusenciasEntre(dias[0], dias[^1]);
        if (ausentes.Count > 0)
        {
            insights.Add(new("Ausentes nesta semana: " + string.Join(", ", ausentes.Select(a => $"{a.Pessoa?.Nome} ({a.Tipo})")) +
                ". Confira cards e reuniões com essas pessoas.", false));
        }

        return View(new Tela(semana, indicadores, horasPorDia, entregas, insights, RelatorioDoDia.Montar(Banco, Eu)));
    }

    private static string Porcento(int parte, int total) => $"{(int)Math.Round(parte * 100m / total)}%";

    public static string Horas(decimal minutos) => (minutos / 60m).ToString("0.#", PtBR);

    private static string DiaCurto(DateOnly dia) => dia.DayOfWeek switch
    {
        DayOfWeek.Monday => "Seg", DayOfWeek.Tuesday => "Ter", DayOfWeek.Wednesday => "Qua", DayOfWeek.Thursday => "Qui",
        DayOfWeek.Friday => "Sex", DayOfWeek.Saturday => "Sáb", _ => "Dom",
    };

    private static string Plural(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";
}
