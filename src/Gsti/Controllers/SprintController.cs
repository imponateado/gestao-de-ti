using System.Globalization;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Sprint semanal: uma tela à parte do Kanban, para apresentar. Uma sprint por semana (Banco.SprintDaSemana): você
/// escolhe as pessoas e descreve o que cada uma tem na sprint da semana e na próxima. A "próxima" desta semana é a
/// "da semana" da seguinte, e as semanas que passaram ficam como histórico.
/// Quem monta (sprints.editar) vê todas; quem só vê (sprints.ver) enxerga apenas as semanas em que foi mencionado.
/// </summary>
public class SprintController : ControladorBase
{
    public const int SemanasNoHistorico = 12;

    public record Linha(Sprint Sprint, int Tarefas, int Concluidas);

    /// <summary>Uma das duas colunas: a semana e o que cada pessoa tem nela.</summary>
    public record Coluna(string Titulo, DateOnly Segunda, ILookup<int, PlanoDaSprint> Tarefas);

    /// <param name="Pessoas">As linhas: só quem foi mencionado numa das duas colunas.</param>
    /// <param name="Escolhiveis">Quem pode ser escolhido no modal: qualquer pessoa ativa.</param>
    /// <param name="Historico">As segundas das semanas anteriores com sprint (que a pessoa pode ver).</param>
    public record Tela(DateOnly Semana, bool PodeVer, List<Pessoa> Pessoas, List<Pessoa> Escolhiveis, Coluna Atual, Coluna Proxima, List<DateOnly> Historico);

    /// <summary>As mais recentes primeiro, com a contagem de tarefas (total e concluídas): o campo Sprint da tarefa.</summary>
    public static List<Linha> DaMaisRecente(Dados.Banco banco) => banco.Sprints
        .OrderByDescending(s => s.Inicio).ThenByDescending(s => s.Id)
        .Select(s => new Linha(s, s.Tarefas.Count, s.Tarefas.Count(t => t.Status == "Concluída")))
        .ToList();

    public static DateOnly Segunda(DateOnly dia) => dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));

    public static string Endereco(DateOnly semana) => "/sprints?semana=" + semana.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [HttpGet("/sprints"), Pode("sprints.ver")]
    public async Task<IActionResult> Index()
    {
        var (semana, podeVer, pessoas, atual, proxima) = await Ler();
        var monta = Eu.TemPermissao("sprints.editar");
        var escolhiveis = Banco.PessoasAtivasEmOrdem();

        // Semanas anteriores com algo na sprint; quem só vê, só as que o mencionam.
        var historico = Banco.PlanosDaSprint
            .Where(p => p.Sprint!.Inicio < semana && (monta || p.PessoaId == Eu.Id))
            .Select(p => new { p.Sprint!.Inicio, p.Sprint.Fim }).Distinct().ToList()
            .Where(s => s.Fim == s.Inicio.AddDays(6)).Select(s => s.Inicio).OrderByDescending(i => i).Take(SemanasNoHistorico).ToList();

        return View(new Tela(semana, podeVer, pessoas, escolhiveis, atual, proxima, historico));
    }

    /// <summary>A planilha da sprint da semana (aba Relatórios): uma linha por item, das duas colunas, com o mesmo "quem vê" da tela.</summary>
    [HttpGet("/sprints/semana.csv"), Pode("sprints.ver")]
    public async Task<IActionResult> Planilha()
    {
        var (semana, _, pessoas, atual, proxima) = await Ler();
        var csv = new System.Text.StringBuilder();
        KanbanController.Linha(csv, "Sprint", "Semana", "Pessoa", "O que tem", "Status");
        foreach (var coluna in new[] { atual, proxima })
        {
            foreach (var pessoa in pessoas)
            {
                foreach (var item in coluna.Tarefas[pessoa.Id])
                {
                    KanbanController.Linha(csv, coluna.Titulo, coluna.Segunda.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), pessoa.Nome, item.Texto, item.Situacao);
                }
            }
        }
        return KanbanController.Csv(csv, $"sprint-{semana:yyyy-MM-dd}.csv");
    }

    /// <summary>
    /// A semana pedida (?semana=, qualquer dia dela; padrão a atual), as duas colunas e as linhas (quem foi mencionado).
    /// Quem só vê (sem sprints.editar) e não está na semana recebe as colunas vazias.
    /// </summary>
    private async Task<(DateOnly Semana, bool PodeVer, List<Pessoa> Pessoas, Coluna Atual, Coluna Proxima)> Ler()
    {
        var entrada = await LerEntrada();
        var semana = Segunda(DateOnly.TryParseExact(entrada.Texto("semana"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : Relogio.Hoje);

        Coluna Montar(string titulo, DateOnly segunda) => new(titulo, segunda, Banco.PlanosDaSprint
            .Where(p => p.Sprint!.Inicio == segunda && p.Sprint.Fim == segunda.AddDays(6))
            .OrderBy(p => p.Id).ToList().ToLookup(p => p.PessoaId));
        var (atual, proxima) = (Montar("Sprint da semana", semana), Montar("Próxima sprint", semana.AddDays(7)));
        var mencionados = atual.Tarefas.Concat(proxima.Tarefas).Select(g => g.Key).ToHashSet();
        var podeVer = Eu.TemPermissao("sprints.editar") || mencionados.Contains(Eu.Id);
        if (!podeVer) return (semana, false, [], Vazia(atual), Vazia(proxima));

        var pessoas = Banco.Pessoas.Where(p => mencionados.Contains(p.Id)).ToList().EmOrdemAlfabetica(p => p.Nome, p => p.Id);
        return (semana, true, pessoas, atual, proxima);
    }

    private static Coluna Vazia(Coluna coluna) => coluna with { Tarefas = Array.Empty<PlanoDaSprint>().ToLookup(p => p.PessoaId) };

    /// <summary>"+ Adicionar à sprint": o que uma pessoa tem na sprint da semana escolhida. Só da sprint, não vai para o Kanban.</summary>
    [HttpPost("/sprints/tarefas"), Pode("sprints.editar")]
    public async Task<IActionResult> Salvar()
    {
        var plano = new PlanoDaSprint();
        var semana = await Preencher(plano);
        Banco.PlanosDaSprint.Add(plano);
        Banco.SaveChanges();
        return Voltar(Endereco(semana), "Incluído na sprint.");
    }

    /// <summary>
    /// Editar (quem monta a sprint) ou só trocar o status (o seletor do item manda apenas "situacao"): isso também pode
    /// a própria pessoa do item, mesmo só com a permissão de ver. "Outro…" vem como situacao vazia + situacao_outro.
    /// </summary>
    [HttpPut("/sprints/tarefas/{id:int}"), Pode("sprints.ver")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.PlanosDaSprint.Include(p => p.Sprint).FirstOrDefault(p => p.Id == id) is not { } plano) return NotFound();
        var monta = Eu.TemPermissao("sprints.editar");
        var entrada = await LerEntrada();
        if (!entrada.Tem("descricao") && (entrada.Tem("situacao") || entrada.Tem("situacao_outro")))
        {
            if (!monta && plano.PessoaId != Eu.Id) return Proibido();
            entrada.Mesclar("situacao", entrada.Texto("situacao") ?? entrada.Texto("situacao_outro")?.Trim());
            new Validador(entrada).Campo("situacao", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(40)).Validar();
            plano.Situacao = entrada.Texto("situacao")!;
            Banco.SaveChanges();
            return Voltar(Endereco(plano.Sprint!.Inicio), $"Status: {plano.Situacao}.");
        }
        if (!monta) return Proibido();

        var semana = await Preencher(plano);
        Banco.SaveChanges();
        return Voltar(Endereco(semana), "Sprint atualizada.");
    }

    [HttpDelete("/sprints/tarefas/{id:int}"), Pode("sprints.editar")]
    public IActionResult Excluir(int id)
    {
        if (Banco.PlanosDaSprint.Include(p => p.Sprint).FirstOrDefault(p => p.Id == id) is not { } plano) return NotFound();
        Banco.Excluir(plano);
        Banco.SaveChanges();
        return Voltar(Endereco(plano.Sprint!.Inicio), "Tirado da sprint.");
    }

    /// <summary>Valida semana, pessoa (qualquer pessoa ativa) e descrição; a sprint da semana é criada se ainda não existe.</summary>
    private async Task<DateOnly> Preencher(PlanoDaSprint plano)
    {
        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("semana", Validador.Obrigatorio, Validador.Data)
            .Campo("pessoa_id", Validador.Obrigatorio, Validador.Inteiro,
                Validador.Existe(v => int.TryParse(v, out var id) && Banco.Pessoas.Any(p => p.Id == id && p.Situacao == Pessoa.Ativa)))
            .Campo("descricao", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(2000))
            .Validar();

        var semana = Segunda(DateOnly.Parse(entrada.Texto("semana")!, CultureInfo.InvariantCulture));
        plano.Sprint = Banco.SprintDaSemana(semana);
        plano.PessoaId = entrada.Inteiro("pessoa_id")!.Value;
        plano.Texto = entrada.Texto("descricao")!;
        return semana;
    }
}
