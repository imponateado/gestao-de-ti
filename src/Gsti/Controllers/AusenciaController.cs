using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>Ausências (férias, folgas, viagens…) por início e quantidade de dias; aparecem no planner de todos.</summary>
public class AusenciaController : ControladorBase
{
    public record Tela(List<Ausencia> Ausencias, List<Pessoa> Pessoas);

    [HttpGet("/ausencias"), Pode("ausencias.ver")]
    public IActionResult Index() => View(new Tela(
        Banco.Ausencias.Include(a => a.Pessoa).OrderByDescending(a => a.Inicio).ThenByDescending(a => a.Id).ToList(),
        Banco.PessoasAtivasEmOrdem()));

    [HttpPost("/ausencias"), Pode("ausencias.criar")]
    public async Task<IActionResult> Salvar()
    {
        var ausencia = new Ausencia();
        await Validar(ausencia);
        Banco.Ausencias.Add(ausencia);
        Banco.SaveChanges();
        return Voltar("/ausencias", "Ausência adicionada.");
    }

    [HttpPut("/ausencias/{id:int}"), Pode("ausencias.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Ausencias.FirstOrDefault(a => a.Id == id) is not { } ausencia)
        {
            return NotFound();
        }

        await Validar(ausencia);
        Banco.SaveChanges();
        return Voltar("/ausencias", "Ausência atualizada.");
    }

    [HttpDelete("/ausencias/{id:int}"), Pode("ausencias.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Ausencias.FirstOrDefault(a => a.Id == id) is not { } ausencia)
        {
            return NotFound();
        }

        Banco.Excluir(ausencia);
        Banco.SaveChanges();
        return Voltar("/ausencias", "Ausência excluída.");
    }

    private async Task Validar(Ausencia ausencia)
    {
        var entrada = await LerEntrada();
        entrada.DatasParaOBanco("inicio");
        new Validador(entrada)
            .Campo("pessoa_id", Validador.Obrigatorio, Validador.Inteiro, Validador.Existe(v => int.TryParse(v, out var id) && Banco.Pessoas.Any(p => p.Id == id && p.Situacao == Pessoa.Ativa)))
            .Campo("tipo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Em(Ausencia.Tipos))
            .Campo("inicio", Validador.Obrigatorio, Validador.Data)
            .Campo("dias", Validador.Obrigatorio, Validador.Inteiro, (v, campo, valor) =>
                int.TryParse(valor, out var n) && n is >= 1 and <= 366 ? null : $"O campo {Validador.Atributo(campo)} deve ser entre 1 e 366.")
            .Campo("observacao", Validador.ComoTexto, Validador.Max(500))
            .Validar();

        ausencia.PessoaId = entrada.Inteiro("pessoa_id")!.Value;
        ausencia.Tipo = entrada.Texto("tipo")!;
        ausencia.Inicio = DateOnly.Parse(entrada.Texto("inicio")!);
        ausencia.Dias = entrada.Inteiro("dias")!.Value;
        if (entrada.Tem("observacao"))
        {
            ausencia.Observacao = entrada.Texto("observacao");
        }
    }
}
