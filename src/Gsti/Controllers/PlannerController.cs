using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Planner semanal: cada pessoa planeja a própria semana em blocos (seg–dom), com
/// os feriados no topo de cada dia. Com planner.ver_todos dá para ver (só ler) o planner dos outros.
/// </summary>
public class PlannerController : ControladorBase
{
    public record Dia(DateOnly Data, string? Feriado, List<BlocoDoPlanner> Blocos);

    public record Tela(DateOnly Segunda, Pessoa Dono, bool SoLeitura, List<Dia> Dias, List<Pessoa> Pessoas, List<Tarefa> Tarefas, ISet<int> TarefasVisiveis);

    [HttpGet("/planner"), Pode("planner.ver")]
    public IActionResult Index(string? semana, int? pessoa_id)
    {
        var referencia = DateOnly.TryParseExact(semana, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : Relogio.Hoje;
        var segunda = Relogio.Segunda(referencia);
        var domingo = segunda.AddDays(6);

        var dono = Eu;
        if (pessoa_id is { } id && id != Eu.Id)
        {
            if (!Eu.TemPermissao("planner.ver_todos"))
            {
                return Proibido();
            }
            if (Banco.Pessoas.FirstOrDefault(p => p.Id == id && p.Situacao == Pessoa.Ativa) is not { } outra)
            {
                return NotFound();
            }
            dono = outra;
        }

        var blocos = Banco.BlocosDoPlanner.Include(b => b.Tarefa)
            .Where(b => b.PessoaId == dono.Id && b.Data <= domingo && (b.RepetirSemanalmente || b.Data >= segunda))
            .ToList();
        var dias = Enumerable.Range(0, 7).Select(i => segunda.AddDays(i)).Select(d => new Dia(
            d,
            Feriados.Em(d),
            blocos.Where(b => b.OcorreEm(d)).OrderBy(b => b.Hora is null).ThenBy(b => b.Hora).ThenBy(b => b.Id).ToList())).ToList();

        var ligadas = blocos.Where(b => b.TarefaId is not null).Select(b => b.TarefaId!.Value).Distinct().ToList();
        // As concluídas ficam fora da escolha, menos as já ligadas a um bloco: sem a opção, editar o bloco tiraria a ligação.
        var tarefas = Banco.TarefasVisiveisPara(Eu).Where(t => t.Status != "Concluída" || ligadas.Contains(t.Id)).OrderByDescending(t => t.Id).ToList();
        var visiveis = Banco.TarefasVisiveisPara(Eu).Where(t => ligadas.Contains(t.Id)).Select(t => t.Id).ToHashSet();

        return View(new Tela(segunda, dono, dono.Id != Eu.Id, dias,
            Eu.TemPermissao("planner.ver_todos") ? Banco.PessoasAtivasEmOrdem() : [], tarefas, visiveis));
    }

    [HttpPost("/planner/blocos"), Pode("planner.ver")]
    public async Task<IActionResult> Salvar()
    {
        var bloco = new BlocoDoPlanner { PessoaId = Eu.Id };
        await Validar(bloco);
        var entrada = await LerEntrada();
        new Validador(entrada).Campo("aplicar_em", Validador.Em(["dias_uteis", "semana"])).Validar();

        List<BlocoDoPlanner> blocos = [bloco];
        if (entrada.Texto("aplicar_em") is { } dias)
        {
            // Um bloco por dia, a partir da segunda: cada um é feito, movido e excluído sozinho.
            bloco.Data = Relogio.Segunda(bloco.Data);
            for (var i = 1; i < (dias == "semana" ? 7 : 5); i++)
            {
                var outro = new BlocoDoPlanner { PessoaId = Eu.Id };
                await Validar(outro);
                outro.Data = bloco.Data.AddDays(i);
                blocos.Add(outro);
            }
        }
        foreach (var novo in blocos)
        {
            Banco.BlocosDoPlanner.Add(novo);
            Banco.AjustarLembreteDoBloco(novo);
        }
        Banco.SaveChanges();
        // Volta para a semana do bloco, que pode não ser a que estava na tela: só lá ele abre.
        entrada.Mesclar("_semana", BlocoDoPlanner.Dia(bloco.Data));
        return await Responder(blocos.Count == 1 ? "Bloco adicionado." : $"{blocos.Count} blocos adicionados.", new { id = bloco.Id }, $"#editar-{bloco.Id}");
    }

    /// <summary>
    /// O formulário manda tudo; o arrastar manda só data (o dia de destino) e ocorrencia (o dia de onde saiu),
    /// e a série anda a diferença, com as conclusões junto.
    /// </summary>
    [HttpPut("/planner/blocos/{id:int}"), Pode("planner.ver")]
    public async Task<IActionResult> Atualizar(int id)
    {
        var bloco = Banco.BlocosDoPlanner.FirstOrDefault(b => b.Id == id);
        if (Recusou(bloco, out var recusa))
        {
            return recusa;
        }

        var entrada = await LerEntrada();
        if (!entrada.Tem("ocorrencia"))
        {
            await Validar(bloco);
            Banco.AjustarLembreteDoBloco(bloco);
            Banco.SaveChanges();
            return await Responder("Bloco atualizado.", new { id = bloco.Id });
        }

        new Validador(entrada)
            .Campo("data", Validador.Obrigatorio, Validador.Data)
            .Campo("ocorrencia", Validador.Obrigatorio, Validador.Data, (v, campo, valor) =>
                DateOnly.TryParse(valor, CultureInfo.InvariantCulture, out var dia) && !bloco.OcorreEm(dia) ? "O bloco não acontece nesse dia: recarregue a página." : null)
            .Validar();

        var destino = DateOnly.Parse(entrada.Texto("data")!, CultureInfo.InvariantCulture);
        var deslocamento = destino.DayNumber - DateOnly.Parse(entrada.Texto("ocorrencia")!, CultureInfo.InvariantCulture).DayNumber;
        bloco.Data = bloco.Data.AddDays(deslocamento);
        bloco.ConcluidoEm = bloco.ConcluidoEm.Select(d => BlocoDoPlanner.Dia(DateOnly.Parse(d, CultureInfo.InvariantCulture).AddDays(deslocamento))).ToList();
        Banco.AjustarLembreteDoBloco(bloco);
        Banco.SaveChanges();
        // "data" no formato do formulário (o arrastar.js mescla a resposta no data-editar); "ocorrencia" é o novo dia do item.
        return await Responder("Bloco movido.", new { id = bloco.Id, data = bloco.Data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), ocorrencia = BlocoDoPlanner.Dia(destino) });
    }

    [HttpDelete("/planner/blocos/{id:int}"), Pode("planner.ver")]
    public async Task<IActionResult> Excluir(int id)
    {
        var bloco = Banco.BlocosDoPlanner.FirstOrDefault(b => b.Id == id);
        if (Recusou(bloco, out var recusa))
        {
            return recusa;
        }

        Banco.Excluir(bloco);
        Banco.AjustarLembreteDoBloco(bloco);
        Banco.SaveChanges();
        return await Responder("Bloco excluído.", new { id = bloco.Id });
    }

    [HttpPost("/planner/blocos/{id:int}/conclusoes"), Pode("planner.ver")]
    public async Task<IActionResult> Concluir(int id)
    {
        var bloco = Banco.BlocosDoPlanner.FirstOrDefault(b => b.Id == id);
        if (Recusou(bloco, out var recusa))
        {
            return recusa;
        }

        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("data", Validador.Obrigatorio, Validador.Data, (v, campo, valor) =>
                DateOnly.TryParse(valor, CultureInfo.InvariantCulture, out var dia) && !bloco.OcorreEm(dia) ? "O bloco não acontece nesse dia." : null)
            .Validar();

        var data = entrada.Texto("data")!;
        if (!bloco.ConcluidoEm.Contains(data))
        {
            bloco.ConcluidoEm = [.. bloco.ConcluidoEm, data];
            Banco.SaveChanges();
        }
        return await Responder("Bloco feito.", new { id = bloco.Id, data });
    }

    [HttpDelete("/planner/blocos/{id:int}/conclusoes/{data}"), Pode("planner.ver")]
    public async Task<IActionResult> Desconcluir(int id, string data)
    {
        var bloco = Banco.BlocosDoPlanner.FirstOrDefault(b => b.Id == id);
        if (!DateOnly.TryParseExact(data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return NotFound();
        }
        if (Recusou(bloco, out var recusa))
        {
            return recusa;
        }

        bloco.ConcluidoEm = bloco.ConcluidoEm.Where(d => d != data).ToList();
        Banco.SaveChanges();
        return await Responder("Bloco desmarcado.", new { id = bloco.Id, data });
    }

    /// <summary>Cada um mexe só nos próprios blocos, nem administrador mexe no planner alheio. false = pode.</summary>
    private bool Recusou([NotNullWhen(false)] BlocoDoPlanner? bloco, [NotNullWhen(true)] out IActionResult? recusa)
    {
        recusa = bloco is null ? NotFound() : bloco.PessoaId != Eu.Id ? Proibido() : null;
        return recusa is not null;
    }

    /// <summary>JSON para o arrastar; senão volta para a semana de onde veio o formulário (_semana).</summary>
    private async Task<IActionResult> Responder(string aviso, object json, string ancora = "")
    {
        if (Request.QuerJson())
        {
            return Json(json, 200);
        }

        var semana = DateOnly.TryParseExact((await LerEntrada()).Texto("_semana"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)
            ? $"?semana={BlocoDoPlanner.Dia(dia)}" : "";
        return Voltar("/planner" + semana + ancora, aviso);
    }

    private async Task Validar(BlocoDoPlanner bloco)
    {
        var entrada = await LerEntrada();
        entrada.DatasParaOBanco("data");
        new Validador(entrada)
            .Campo("titulo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(200))
            .Campo("observacao", Validador.ComoTexto, Validador.Max(500))
            .Campo("data", Validador.Obrigatorio, Validador.Data)
            .Campo("hora", Validador.Formato(@"^([01]\d|2[0-3]):[0-5]\d$"))
            .Campo("duracao_minutos", Validador.Obrigatorio, Validador.Inteiro, (v, campo, valor) =>
                int.TryParse(valor, out var n) && n is >= 5 and <= 1440 ? null : $"O campo {Validador.Atributo(campo)} deve ser entre 5 e 1440.")
            .Campo("repetir_semanalmente", Validador.Booleano)
            .Campo("tarefa_id", Validador.Inteiro, Validador.Existe(v => int.TryParse(v, out var id) && Banco.TarefasVisiveisPara(Eu).Any(t => t.Id == id)))
            .Campo("avisar_minutos_antes", Validador.Inteiro, (v, campo, valor) =>
                !int.TryParse(valor, out var n) || n is < 0 or > 1440 ? $"O campo {Validador.Atributo(campo)} deve ser entre 0 e 1440 minutos."
                : entrada.Texto("hora") is null ? "Para avisar, o bloco precisa de hora." : null)
            .Validar();

        bloco.Titulo = entrada.Texto("titulo")!;
        bloco.Observacao = entrada.Texto("observacao");
        bloco.Data = DateOnly.Parse(entrada.Texto("data")!, CultureInfo.InvariantCulture);
        bloco.Hora = entrada.Texto("hora") is { } hora ? TimeOnly.ParseExact(hora, "HH:mm", CultureInfo.InvariantCulture) : null;
        bloco.DuracaoMinutos = entrada.Inteiro("duracao_minutos")!.Value;
        bloco.RepetirSemanalmente = entrada.Booleano("repetir_semanalmente");
        bloco.TarefaId = entrada.Inteiro("tarefa_id");
        // Sem lembretes.usar não há alarme no navegador (o lembretes.js nem carrega).
        bloco.AvisarMinutosAntes = Eu.TemPermissao("lembretes.usar") ? entrada.Inteiro("avisar_minutos_antes") : null;
    }
}
