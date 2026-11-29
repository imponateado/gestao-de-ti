using System.Text.Json;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Link de acesso: deixa uma pessoa cadastrar uma passkey ou criar uma senha sem estar logada. É como alguém ganha
/// o primeiro acesso (ou um novo, se perdeu o aparelho ou esqueceu a senha). Uso único e expira.
/// </summary>
public class ConviteController(Passkeys passkeys) : ControladorBase
{
    public record Tela(Pessoa Pessoa, string Codigo);

    /// <summary>
    /// Gera (ou troca) o link de acesso de uma pessoa. Quem tem o link entra como ela, por isso, além de
    /// pessoas.gerar_link, só vale para quem a pessoa logada pode gerenciar.
    /// </summary>
    [HttpPost("/pessoas/{id:int}/convite"), Pode("pessoas.gerar_link")]
    public IActionResult Gerar(int id)
    {
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Id == id);
        if (pessoa is null)
        {
            return NotFound();
        }

        Banco.CarregarPapeis([pessoa]);
        if (!Eu.PodeGerenciar(pessoa))
        {
            return Proibido();
        }

        var url = pessoa.GerarConvite(HttpContext.EnderecoBase());
        Banco.SaveChanges();
        Flash.Gravar(HttpContext, "convite", new { nome = pessoa.Nome, url });
        return Redirect("/pessoas");
    }

    [HttpGet("/acesso/{id:int}/{codigo}"), AllowAnonymous, SomenteVisitante]
    public IActionResult Formulario(int id, string codigo)
    {
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Id == id);
        if (pessoa is null)
        {
            return NotFound();
        }
        if (!pessoa.ConviteValido(codigo))
        {
            Response.StatusCode = StatusCodes.Status410Gone;
            return View("~/Views/Auth/ConviteInvalido.cshtml");
        }

        return View("~/Views/Auth/Convite.cshtml", new Tela(pessoa, codigo));
    }

    /// <summary>Entra pelo link sem cadastrar passkey, para navegadores que não suportam. Vale uma vez, como o cadastro.</summary>
    [HttpPost("/acesso/{id:int}/{codigo}/entrar"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("10-por-minuto")]
    public async Task<IActionResult> Entrar(int id, string codigo)
    {
        var pessoa = PessoaComConvite(id, codigo, out var falha);
        if (pessoa is null)
        {
            return falha!;
        }
        if (pessoa.Situacao != Pessoa.Ativa)
        {
            return Voltar("/entrar", "O seu acesso ainda aguarda a aprovação de um administrador.");
        }

        pessoa.EncerrarConvite();
        Banco.SaveChanges();
        // Lembrado no navegador: sem passkey, sair significaria pedir outro link.
        await Autenticacao.Entrar(HttpContext, pessoa, lembrar: true);
        return Redirect("/");
    }

    /// <summary>Cria a senha pelo link, para quem não tem passkey, e já entra. Vale uma vez, como o cadastro da passkey.</summary>
    [HttpPost("/acesso/{id:int}/{codigo}/senha"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("10-por-minuto")]
    public async Task<IActionResult> CriarSenha(int id, string codigo)
    {
        var pessoa = PessoaComConvite(id, codigo, out var falha);
        if (pessoa is null)
        {
            return falha!;
        }

        var entrada = await LerEntrada();
        SenhaController.ValidarNova(entrada);
        pessoa.DefinirSenha(entrada.Texto("senha")!);
        pessoa.EncerrarConvite();
        Banco.SaveChanges();

        // Quem ainda aguarda aprovação fica com a senha pronta, mas não entra.
        if (pessoa.Situacao != Pessoa.Ativa)
        {
            return Voltar("/entrar", "Senha criada. Você poderá entrar assim que um administrador aprovar o seu acesso.");
        }

        await Autenticacao.Entrar(HttpContext, pessoa);
        return Redirect("/");
    }

    /// <summary>Desafio do WebAuthn para criar a passkey, guardado na sessão até a resposta voltar.</summary>
    [HttpGet("/acesso/{id:int}/{codigo}/opcoes"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("10-por-minuto")]
    public IActionResult Opcoes(int id, string codigo)
    {
        var pessoa = PessoaComConvite(id, codigo, out var falha);
        return pessoa is null ? falha! : Ok(new { options = passkeys.OpcoesDeCadastro(HttpContext, pessoa) });
    }

    [HttpPost("/acesso/{id:int}/{codigo}"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("10-por-minuto")]
    public async Task<IActionResult> Cadastrar(int id, string codigo, [FromBody] JsonElement corpo)
    {
        var pessoa = PessoaComConvite(id, codigo, out var falha);
        if (pessoa is null)
        {
            return falha!;
        }

        await passkeys.Cadastrar(HttpContext, pessoa, PasskeyController.NomeDaPasskey(corpo), AutenticacaoController.CredencialDo(corpo));
        pessoa.EncerrarConvite();
        Banco.SaveChanges();

        // Quem ainda aguarda aprovação fica com a passkey pronta, mas não entra.
        if (pessoa.Situacao != Pessoa.Ativa)
        {
            Flash.Gravar(HttpContext, "aviso", "Passkey cadastrada. Você poderá entrar assim que um administrador aprovar o seu acesso.");
            return Ok(new { redirect = "/entrar" });
        }

        await Autenticacao.Entrar(HttpContext, pessoa);
        return Ok(new { redirect = "/" });
    }

    private Pessoa? PessoaComConvite(int id, string codigo, out IActionResult? falha)
    {
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Id == id);
        falha = pessoa is null ? NotFound()
            : !pessoa.ConviteValido(codigo) ? StatusCode(StatusCodes.Status410Gone, "Este link de acesso não vale mais.")
            : null;
        return falha is null ? pessoa : null;
    }
}

/// <summary>
/// Pedido de acesso feito na tela de login, por quem ainda não tem conta. Vira uma solicitação pendente,
/// e a pessoa já segue para cadastrar a passkey (que só abre a porta depois da aprovação).
/// </summary>
public class PedidoDeAcessoController : ControladorBase
{
    public record Tela(List<Papel> Papeis, List<Time> Times, List<Projeto> Projetos);

    [HttpGet("/pedir-acesso"), AllowAnonymous, SomenteVisitante]
    public IActionResult Formulario() => View("~/Views/Auth/PedirAcesso.cshtml", new Tela(
        Banco.PapeisEmOrdem(),
        Banco.Times.ToList().EmOrdemAlfabetica(t => t.Nome),
        Banco.Projetos.ToList().EmOrdemAlfabetica(p => p.Nome)));

    [HttpPost("/pedir-acesso"), AllowAnonymous, SomenteVisitante, EnableRateLimiting("10-por-minuto")]
    public async Task<IActionResult> Salvar()
    {
        var v = new Validador(await LerEntrada());
        v.Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(120))
         .Campo("email", Validador.Obrigatorio, Validador.ComoTexto, Validador.Email, Validador.Max(255), Validador.Unico(e => Banco.Pessoas.Any(p => p.Email == e)))
         .Lista("times", [], [Validador.Inteiro, Validador.Distinto, Validador.Existe(t => Banco.Times.Any(x => x.Id.ToString() == t))])
         .Lista("projetos", [], [Validador.Inteiro, Validador.Distinto, Validador.Existe(t => Banco.Projetos.Any(x => x.Id.ToString() == t))])
         .Campo("papel", Validador.Obrigatorio, Validador.ComoTexto, Validador.Existe(n => Banco.Papeis.Any(p => p.Nome == n)));
        v.Validar();

        var entrada = v.Entrada;
        var pessoa = new Pessoa
        {
            Nome = entrada.Texto("nome")!,
            Email = entrada.Texto("email")!,
            Papel = entrada.Texto("papel")!,
            Situacao = Pessoa.Pendente,
            Admin = false,
        };
        PessoaController.SincronizarVinculos(Banco, pessoa, entrada);
        Banco.Pessoas.Add(pessoa);
        Banco.SaveChanges();

        var link = pessoa.GerarConvite(HttpContext.EnderecoBase());
        Banco.SaveChanges();
        return Voltar(link, "Pedido enviado. Agora cadastre a passkey que você vai usar para entrar.");
    }
}
