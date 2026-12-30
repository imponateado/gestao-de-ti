using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>Anotações: livres, sem data. Cada um vê e mexe só nos próprios, nem administrador mexe nos alheios.</summary>
public class PostItController : ControladorBase
{
    [HttpGet("/anotacoes"), Pode("postits.usar")]
    public IActionResult Index() =>
        View(Banco.PostIts.Where(p => p.PessoaId == Eu.Id).OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id).ToList());

    [HttpPost("/anotacoes"), Pode("postits.usar")]
    public async Task<IActionResult> Salvar()
    {
        var postIt = new PostIt { PessoaId = Eu.Id };
        await Preencher(postIt);
        Banco.PostIts.Add(postIt);
        Banco.SaveChanges();
        return Voltar($"/anotacoes#editar-{postIt.Id}", "Anotação adicionada.");
    }

    [HttpPut("/anotacoes/{id:int}"), Pode("postits.usar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Dono(id) is not { } postIt) return NotFound();
        await Preencher(postIt);
        Banco.SaveChanges();
        return Voltar("/anotacoes", "Anotação atualizada.");
    }

    [HttpDelete("/anotacoes/{id:int}"), Pode("postits.usar")]
    public IActionResult Excluir(int id)
    {
        if (Dono(id) is not { } postIt) return NotFound();
        Banco.Excluir(postIt);
        Banco.SaveChanges();
        return Voltar("/anotacoes", "Anotação excluída.");
    }

    /// <summary>O post-it, se for da pessoa; o de outra pessoa responde 404, como se não existisse.</summary>
    private PostIt? Dono(int id) => Banco.PostIts.FirstOrDefault(p => p.Id == id && p.PessoaId == Eu.Id);

    private async Task Preencher(PostIt postIt)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("cor_rgb", entrada.Texto("cor_rgb")?.ToLowerInvariant());
        var outra = entrada.Texto("cor") == "outro";
        Validador.Regra[] rgb = outra ? [Validador.Obrigatorio, Validador.Formato(PostIt.FormatoDaCor)] : [];
        // A paleta do card manda só a cor: título e texto ficam como estão.
        var soACor = postIt.Id != 0 && entrada.Tem("cor") && !entrada.Tem("texto");
        Validador.Regra[] texto = soACor ? [] : [Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(2000)];
        new Validador(entrada)
            .Campo("titulo", Validador.ComoTexto, Validador.Max(255))
            .Campo("texto", texto)
            .Campo("cor", Validador.Em([.. PostIt.Cores.Keys, "outro"]))
            .Campo("cor_rgb", rgb)
            .Validar();
        if (entrada.Tem("titulo")) postIt.Titulo = entrada.Texto("titulo");
        if (!soACor) postIt.Texto = entrada.Texto("texto")!;
        postIt.Cor = outra ? entrada.Texto("cor_rgb")! : entrada.Texto("cor") ?? "amarelo";
    }
}
