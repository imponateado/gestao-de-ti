using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>Mural de post-its: anotações livres, sem data. Cada um vê e mexe só nos próprios, nem administrador mexe nos alheios.</summary>
public class PostItController : ControladorBase
{
    [HttpGet("/post-its"), Pode("postits.usar")]
    public IActionResult Index() =>
        View(Banco.PostIts.Where(p => p.PessoaId == Eu.Id).OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id).ToList());

    [HttpPost("/post-its"), Pode("postits.usar")]
    public async Task<IActionResult> Salvar()
    {
        var postIt = new PostIt { PessoaId = Eu.Id };
        await Preencher(postIt);
        Banco.PostIts.Add(postIt);
        Banco.SaveChanges();
        return Voltar("/post-its", "Post-it adicionado.");
    }

    [HttpPut("/post-its/{id:int}"), Pode("postits.usar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Dono(id) is not { } postIt) return NotFound();
        await Preencher(postIt);
        Banco.SaveChanges();
        return Voltar("/post-its", "Post-it atualizado.");
    }

    [HttpDelete("/post-its/{id:int}"), Pode("postits.usar")]
    public IActionResult Excluir(int id)
    {
        if (Dono(id) is not { } postIt) return NotFound();
        Banco.Excluir(postIt);
        Banco.SaveChanges();
        return Voltar("/post-its", "Post-it excluído.");
    }

    /// <summary>O post-it, se for da pessoa; o de outra pessoa responde 404, como se não existisse.</summary>
    private PostIt? Dono(int id) => Banco.PostIts.FirstOrDefault(p => p.Id == id && p.PessoaId == Eu.Id);

    private async Task Preencher(PostIt postIt)
    {
        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("texto", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(2000))
            .Campo("cor", Validador.Em(PostIt.Cores.Keys))
            .Validar();
        postIt.Texto = entrada.Texto("texto")!;
        postIt.Cor = entrada.Texto("cor") ?? "amarelo";
    }
}
