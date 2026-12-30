using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>Lembretes pessoais com alarme no navegador (lembretes.js). Cada um vê e mexe só nos próprios, nem administrador mexe nos alheios.</summary>
public class LembreteController : ControladorBase
{
    private static readonly string[] Formatos = ["yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm"];

    [HttpGet("/lembretes"), Pode("lembretes.usar")]
    public IActionResult Index() => View(Banco.Lembretes.Where(l => l.PessoaId == Eu.Id).ToList()
        .OrderBy(l => l.TocaEm() is null).ThenBy(l => l.TocaEm()).ThenBy(l => l.Id).ToList());

    /// <summary>Os que tocam nas próximas 24 h (ou já deviam ter tocado): o lembretes.js agenda o alarme de cada um.</summary>
    [HttpGet("/lembretes/proximos"), Pode("lembretes.usar")]
    public IActionResult Proximos()
    {
        var limite = Relogio.Agora.AddHours(24);
        return Json(Banco.Lembretes.Where(l => l.PessoaId == Eu.Id).ToList()
            .Where(l => l.TocaEm() <= limite).OrderBy(l => l.TocaEm()).ThenBy(l => l.Id)
            .Select(l => new { id = l.Id, titulo = l.Titulo, conteudo = l.Conteudo, toca_em = Momento(l.TocaEm()!.Value), ocorrencia = l.Proxima() is { } o ? Momento(o) : null })
            .ToList(), 200);
    }

    [HttpPost("/lembretes"), Pode("lembretes.usar")]
    public async Task<IActionResult> Salvar()
    {
        var lembrete = new Lembrete { PessoaId = Eu.Id };
        await Validar(lembrete);
        Banco.Lembretes.Add(lembrete);
        Banco.SaveChanges();
        return Responder("Lembrete adicionado.", lembrete, $"#editar-{lembrete.Id}");
    }

    /// <summary>
    /// O formulário manda tudo. O alarme manda só tocado_ate (dispensar a ocorrência: a próxima passa a ser a seguinte)
    /// ou adiado_ate (adiar: a série não muda).
    /// </summary>
    [HttpPut("/lembretes/{id:int}"), Pode("lembretes.usar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        var lembrete = Banco.Lembretes.FirstOrDefault(l => l.Id == id);
        if (Recusou(lembrete, out var recusa))
        {
            return recusa;
        }

        var entrada = await LerEntrada();
        if (!entrada.Tem("tocado_ate") && !entrada.Tem("adiado_ate"))
        {
            await Validar(lembrete);
        }
        else
        {
            new Validador(entrada)
                .Campo("tocado_ate", Momentos)
                .Campo("adiado_ate", Momentos)
                .Validar();

            if (entrada.Texto("tocado_ate") is { } tocado && LerMomento(tocado) is { } ate)
            {
                // Dispensar uma ocorrência que já passou dispensa tudo até agora: ignorado por dias, um clique basta.
                if (ate < Relogio.Agora)
                {
                    ate = Relogio.Agora;
                }
                lembrete.TocadoAte = lembrete.TocadoAte is { } atual && atual > ate ? atual : ate;
                lembrete.AdiadoAte = null;
            }
            if (entrada.Texto("adiado_ate") is { } adiado)
            {
                lembrete.AdiadoAte = LerMomento(adiado);
            }
        }

        Banco.SaveChanges();
        return Responder("Lembrete atualizado.", lembrete);
    }

    [HttpDelete("/lembretes/{id:int}"), Pode("lembretes.usar")]
    public IActionResult Excluir(int id)
    {
        var lembrete = Banco.Lembretes.FirstOrDefault(l => l.Id == id);
        if (Recusou(lembrete, out var recusa))
        {
            return recusa;
        }

        Banco.Excluir(lembrete);
        Banco.SaveChanges();
        return Responder("Lembrete excluído.", lembrete);
    }

    /// <summary>"2026-11-20T09:05" (do formulário) ou com fuso ("…-03:00" ou Z, do alarme), sempre no fuso do sistema.</summary>
    public static DateTime? LerMomento(string? texto)
    {
        if (texto is null)
        {
            return null;
        }
        if (Regex.IsMatch(texto, @"(Z|[+-]\d{2}:\d{2})$") && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var comFuso))
        {
            return Relogio.ParaFuso(comFuso);
        }

        return DateTime.TryParseExact(texto, Formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var momento) ? momento : null;
    }

    /// <summary>Como o alarme recebe: com o fuso do sistema (…-03:00), para o navegador agendar certo em qualquer lugar.</summary>
    public static string Momento(DateTime momento) =>
        new DateTimeOffset(momento, Relogio.Fuso.GetUtcOffset(momento)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private static string? Momentos(Validador v, string campo, string valor) =>
        LerMomento(valor) is null ? $"O campo {Validador.Atributo(campo)} deve ser uma data e hora válidas." : null;

    private bool Recusou([NotNullWhen(false)] Lembrete? lembrete, [NotNullWhen(true)] out IActionResult? recusa)
    {
        recusa = lembrete is null ? NotFound() : lembrete.PessoaId != Eu.Id ? Proibido() : null;
        return recusa is not null;
    }

    private IActionResult Responder(string aviso, Lembrete lembrete, string ancora = "") =>
        Request.QuerJson() ? Json(new { id = lembrete.Id }, 200) : Voltar("/lembretes" + ancora, aviso);

    private async Task Validar(Lembrete lembrete)
    {
        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("titulo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(200))
            .Campo("conteudo", Validador.ComoTexto, Validador.Max(1000))
            .Campo("quando", Validador.Obrigatorio, Momentos)
            .Campo("repetir", Validador.Obrigatorio, Validador.ComoTexto, Validador.Em(Lembrete.Repeticoes.Keys))
            .Validar();

        var quando = LerMomento(entrada.Texto("quando"))!.Value;
        var repetir = entrada.Texto("repetir")!;
        if (quando != lembrete.Quando || repetir != lembrete.Repetir)
        {
            // Outra série: o que foi dispensado ou adiado da anterior não vale mais.
            lembrete.TocadoAte = null;
            lembrete.AdiadoAte = null;
        }

        lembrete.Titulo = entrada.Texto("titulo")!;
        lembrete.Conteudo = entrada.Texto("conteudo");
        lembrete.Quando = quando;
        lembrete.Repetir = repetir;
    }
}
