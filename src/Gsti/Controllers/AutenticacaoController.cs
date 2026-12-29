using System.Text.Json;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Gsti.Controllers;

/// <summary>
/// A entrada é por passkey (as rotas /passkeys/..., as mesmas do pacote laravel/passkeys, que o passkeys.js chama)
/// ou, para quem não tem passkey, por e-mail e senha (POST /sessoes).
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
        var destino = HttpContext.Session.GetString("url.intended") ?? "/";
        await Autenticacao.Entrar(HttpContext, pessoa, lembrar);
        return Ok(new { redirect = destino });
    }

    /// <summary>
    /// Entrar com e-mail e senha: cria a sessão. A mensagem de erro é a mesma para e-mail que não existe e senha
    /// errada, e a senha é conferida nos dois casos, para não entregar quem tem conta.
    /// </summary>
    [HttpPost("/sessoes"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("6-por-minuto")]
    public async Task<IActionResult> EntrarComSenha()
    {
        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("email", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(255))
            .Campo("senha", Validador.Obrigatorio, Validador.ComoTexto)
            .Validar();

        var email = entrada.Texto("email")!.Trim().ToLowerInvariant();
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Email.ToLower() == email);
        if (!HashDeSenha.Confere(entrada.Texto("senha")!, pessoa?.SenhaHash) || pessoa is null)
        {
            throw ErroDeValidacao.Com("email", "E-mail ou senha incorretos.");
        }
        if (pessoa.Situacao != Pessoa.Ativa)
        {
            throw ErroDeValidacao.Com("email", "Seu pedido de acesso ainda aguarda a aprovação de um administrador.");
        }

        var destino = HttpContext.Session.GetString("url.intended") ?? "/";
        await Autenticacao.Entrar(HttpContext, pessoa, entrada.Booleano("lembrar"));
        return Redirect(destino);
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

/// <summary>
/// Senha de quem está logado (Configurações → Senha): criar, trocar e tirar. Quem já tem senha confirma a atual para
/// trocar. Esqueceu a senha? Um administrador gera um novo link de acesso, e por ele se cria outra.
/// </summary>
public class SenhaController : ControladorBase
{
    public const int Minimo = 8;

    public record Tela(bool TemSenha, int Passkeys);

    /// <summary>As regras da senha nova, também usadas ao criar a senha pelo link de acesso.</summary>
    public static void ValidarNova(Entrada entrada) => new Validador(entrada)
        .Campo("senha", Validador.Obrigatorio, Validador.ComoTexto, Validador.Min(Minimo), Validador.Max(200), Validador.Confirmado)
        .Validar();

    [HttpGet("/configuracoes/senha")]
    public IActionResult Index() => View("~/Views/Configuracoes/Senha.cshtml", new Tela(Eu.TemSenha, Banco.Passkeys.Count(p => p.UserId == Eu.Id)));

    [HttpPut("/configuracoes/senha"), EnableRateLimiting("6-por-minuto")]
    public async Task<IActionResult> Atualizar()
    {
        var entrada = await LerEntrada();
        var tinha = Eu.TemSenha;
        if (tinha && !HashDeSenha.Confere(entrada.Texto("senha_atual") ?? "", Eu.SenhaHash))
        {
            throw ErroDeValidacao.Com("senha_atual", "A senha atual não confere.");
        }
        ValidarNova(entrada);

        Eu.DefinirSenha(entrada.Texto("senha")!);
        Banco.SaveChanges();
        return Voltar("/configuracoes/senha", tinha ? "Senha alterada." : "Senha criada: agora você também pode entrar com e-mail e senha.");
    }

    [HttpDelete("/configuracoes/senha")]
    public IActionResult Excluir()
    {
        Eu.SenhaHash = null;
        Banco.SaveChanges();
        return Voltar("/configuracoes/senha", "Senha removida: a entrada com e-mail e senha não vale mais para você.");
    }
}
