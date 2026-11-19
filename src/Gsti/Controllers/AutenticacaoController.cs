using System.Text.Json;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Gsti.Controllers;

/// <summary>
/// A entrada é só por passkey: a tela mostra o botão, e as rotas /passkeys/... conferem a passkey e
/// abrem a sessão (as mesmas do pacote laravel/passkeys, que o public/js/passkeys.js chama).
/// </summary>
public class AutenticacaoController(Passkeys passkeys) : ControladorBase
{
    [HttpGet("/entrar"), AllowAnonymous, SomenteVisitante]
    public IActionResult Formulario() => View("~/Views/Auth/Entrar.cshtml");

    [HttpPost("/sair")]
    public async Task<IActionResult> Sair()
    {
        await Autenticacao.Sair(HttpContext);
        return Redirect("/entrar");
    }

    /// <summary>A raiz leva à primeira aba que a pessoa pode ver (normalmente Tarefas).</summary>
    [HttpGet("/")]
    public IActionResult Raiz() => Redirect(Eu.TelaInicial());

    [HttpGet("/up"), AllowAnonymous]
    public IActionResult Saude() => Content("ok");

    [HttpGet("/passkeys/login/options"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("6-por-minuto")]
    public IActionResult OpcoesDeEntrada() => Ok(new { options = passkeys.OpcoesDeEntrada(HttpContext) });

    [HttpPost("/passkeys/login"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("6-por-minuto")]
    public async Task<IActionResult> Entrar([FromBody] JsonElement corpo)
    {
        var credencial = CredencialDo(corpo);
        var passkey = await passkeys.Verificar(HttpContext, credencial);
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Id == passkey.UserId);

        // Passkey válida não basta: só pessoa ativa entra. Quem ainda aguarda aprovação recebe o motivo.
        if (pessoa?.Situacao == Pessoa.Pendente)
        {
            throw ErroDeValidacao.Com("credential", "Seu pedido de acesso ainda aguarda a aprovação de um administrador.");
        }
        if (pessoa?.Situacao != Pessoa.Ativa)
        {
            throw ErroDeValidacao.Com("credential", "Não foi possível entrar com esta conta.");
        }

        var lembrar = corpo.TryGetProperty("remember", out var valor) && valor.ValueKind == JsonValueKind.True;
        var destino = HttpContext.Session.GetString("url.intended") ?? "/tarefas";
        await Autenticacao.Entrar(HttpContext, pessoa, lembrar);
        return Ok(new { redirect = destino });
    }

    /// <summary>As regras do pacote: credential precisa vir com id, rawId, type "public-key" e response.</summary>
    public static JsonElement CredencialDo(JsonElement corpo)
    {
        if (corpo.ValueKind != JsonValueKind.Object || !corpo.TryGetProperty("credential", out var credencial) || credencial.ValueKind != JsonValueKind.Object)
        {
            throw ErroDeValidacao.Com("credential", "O campo credential é obrigatório.");
        }
        foreach (var campo in new[] { "id", "rawId", "type" })
        {
            if (!credencial.TryGetProperty(campo, out var valor) || valor.ValueKind != JsonValueKind.String)
            {
                throw ErroDeValidacao.Com($"credential.{campo}", $"O campo credential.{campo} é obrigatório.");
            }
        }
        if (credencial.GetProperty("type").GetString() != "public-key" || !credencial.TryGetProperty("response", out var resposta) || resposta.ValueKind != JsonValueKind.Object)
        {
            throw ErroDeValidacao.Com("credential", "A credencial veio num formato inválido.");
        }

        return credencial;
    }
}

/// <summary>Passkeys de quem está logado (Configurações → Passkeys): listar, cadastrar e excluir.</summary>
public class PasskeyController(Passkeys passkeys) : ControladorBase
{
    public record Tela(List<Passkey> Passkeys);

    [HttpGet("/configuracoes/passkeys")]
    public IActionResult Index() => View("~/Views/Configuracoes/Passkeys.cshtml",
        new Tela(Banco.Passkeys.Where(p => p.UserId == Eu.Id).OrderBy(p => p.Id).ToList()));

    [HttpGet("/user/passkeys/options"), EnableRateLimiting("6-por-minuto")]
    public IActionResult Opcoes() => Ok(new { options = passkeys.OpcoesDeCadastro(HttpContext, Eu) });

    [HttpPost("/user/passkeys"), EnableRateLimiting("6-por-minuto")]
    public async Task<IActionResult> Cadastrar([FromBody] JsonElement corpo)
    {
        var nome = NomeDaPasskey(corpo);
        await passkeys.Cadastrar(HttpContext, Eu, nome, AutenticacaoController.CredencialDo(corpo));
        return Ok(new { status = "passkey-registered" });
    }

    [HttpDelete("/user/passkeys/{id:int}")]
    public IActionResult Excluir(int id)
    {
        var passkey = Banco.Passkeys.FirstOrDefault(p => p.Id == id);
        if (passkey is null)
        {
            return NotFound();
        }
        if (passkey.UserId != Eu.Id)
        {
            return Proibido();
        }

        Banco.Passkeys.Remove(passkey);
        Banco.SaveChanges();
        return Request.QuerJson() ? Ok(new { status = "passkey-deleted" }) : Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } anterior ? anterior : "/configuracoes/passkeys");
    }

    public static string NomeDaPasskey(JsonElement corpo)
    {
        var nome = corpo.ValueKind == JsonValueKind.Object && corpo.TryGetProperty("name", out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString()!.Trim() : "";
        if (nome == "")
        {
            throw ErroDeValidacao.Com("name", "O campo nome é obrigatório.");
        }
        if (nome.Length > 255)
        {
            throw ErroDeValidacao.Com("name", "O campo nome não pode ter mais de 255 caracteres.");
        }

        return nome;
    }
}
