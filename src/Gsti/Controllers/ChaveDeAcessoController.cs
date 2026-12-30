using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Gsti.Controllers;

/// <summary>Configurações → IA: as chaves de acesso de quem está logado, e o guia de rotas que a IA lê.</summary>
public class ChaveDeAcessoController(IActionDescriptorCollectionProvider acoes) : ControladorBase
{
    [HttpGet("/configuracoes/ia")]
    public IActionResult Index() => View("~/Views/Configuracoes/Ia.cshtml",
        Banco.ChavesDeAcesso.Where(c => c.PessoaId == Eu.Id).OrderBy(c => c.Id).ToList());

    [HttpPost("/configuracoes/ia/chaves")]
    public async Task<IActionResult> Salvar()
    {
        var entrada = await LerEntrada();
        new Validador(entrada).Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(120)).Validar();

        var segredo = Texto.Aleatorio(48);
        Banco.ChavesDeAcesso.Add(new ChaveDeAcesso { PessoaId = Eu.Id, Nome = entrada.Texto("nome")!, Hash = Texto.Sha256(segredo) });
        Banco.SaveChanges();
        Flash.Gravar(HttpContext, "chave", segredo);
        return Voltar("/configuracoes/ia", "Chave criada.");
    }

    [HttpDelete("/configuracoes/ia/chaves/{id:int}")]
    public IActionResult Excluir(int id)
    {
        Banco.ChavesDeAcesso.Remove(Banco.ChavesDeAcesso.Where(c => c.PessoaId == Eu.Id).AcharOu404(id));
        Banco.SaveChanges();
        return Voltar("/configuracoes/ia", "Chave revogada.");
    }

    /// <summary>O que uma IA precisa saber para usar o sistema: como chamar e as rotas que a chave alcança, tiradas dos controllers.</summary>
    [HttpGet("/rotas")]
    public IActionResult Rotas()
    {
        var rotas = acoes.ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Where(a => a.AttributeRouteInfo?.Template is not null && !a.EndpointMetadata.OfType<IAllowAnonymous>().Any())
            .SelectMany(a => a.ActionConstraints!.OfType<HttpMethodActionConstraint>().SelectMany(c => c.HttpMethods)
                .Select(metodo => (Metodo: metodo, Rota: "/" + a.AttributeRouteInfo!.Template!.TrimStart('/'))))
            .Where(r => ChaveDeAcesso.Alcanca(r.Metodo, r.Rota))
            .OrderBy(r => r.Rota, StringComparer.Ordinal).ThenBy(r => r.Metodo)
            .Select(r => $"{r.Metodo} {r.Rota}");

        return Content($$"""
            Você age em nome de {{Eu.Nome}}, com as permissões dessa pessoa. Envie "Authorization: Bearer <chave>" em toda requisição.

            ROTAS
            {{string.Join("\n", rotas)}}
            """, "text/plain; charset=utf-8");
    }
}
