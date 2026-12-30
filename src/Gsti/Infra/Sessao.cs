using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gsti.Dados;
using Gsti.Modelos;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Infra;

/// <summary>
/// Flash de sessão como o do Laravel: o que é gravado numa requisição vale só na seguinte
/// (avisos, link de acesso recém-gerado, erros de validação e o formulário enviado, para o old()).
/// </summary>
public static class Flash
{
    private const string Novo = "_flash.novo";
    private const string Atual = "_flash.atual";

    /// <summary>No começo de cada requisição: o que foi gravado na anterior passa a ser o atual, e só por esta.</summary>
    public static async Task Envelhecer(HttpContext contexto)
    {
        await contexto.Session.LoadAsync();
        var gravado = contexto.Session.GetString(Novo);
        contexto.Items[Atual] = gravado is null ? new JsonObject() : JsonNode.Parse(gravado)!.AsObject();
        contexto.Session.Remove(Novo);
    }

    public static void Gravar(HttpContext contexto, string chave, object? valor)
    {
        var novo = contexto.Items[Novo] as JsonObject ?? JsonNode.Parse(contexto.Session.GetString(Novo) ?? "{}")!.AsObject();
        novo[chave] = JsonSerializer.SerializeToNode(valor);
        contexto.Items[Novo] = novo;
        contexto.Session.SetString(Novo, novo.ToJsonString());
    }

    /// <summary>O que foi gravado na requisição anterior (ou nesta, se já foi gravado aqui).</summary>
    public static JsonNode? Ler(HttpContext contexto, string chave) =>
        (contexto.Items[Novo] as JsonObject)?[chave] ?? (contexto.Items[Atual] as JsonObject)?[chave];

    /// <summary>Tudo o que esta requisição gravou (os testes leem por aqui).</summary>
    public static JsonObject? GravadoNesta(HttpContext contexto) => contexto.Items[Novo] as JsonObject;
}

/// <summary>Quem está logado nesta requisição (o auth()->user() do Laravel).</summary>
public static class Autenticacao
{
    private const string Chave = "_eu";
    private const string Criada = "criada";
    private const string PelaChave = "_pela_chave";

    public static Pessoa? Eu(this HttpContext contexto) => contexto.Items[Chave] as Pessoa;

    public static Pessoa EuLogado(this HttpContext contexto) => contexto.Eu() ?? throw new InvalidOperationException("Ninguém logado.");

    /// <summary>Se a requisição veio com uma chave de acesso válida (Configurações → IA), e não pelo login do navegador.</summary>
    public static bool EntrouPelaChave(this HttpContext contexto) => contexto.Items.ContainsKey(PelaChave);

    /// <summary>
    /// "Authorization: Bearer" com uma chave de acesso: a requisição passa a ser da pessoa da chave, no lugar do cookie.
    /// Devolve o status da recusa (401: chave que não existe; 403: rota que não aceita chave) ou null para seguir.
    /// </summary>
    public static int? LerChave(HttpContext contexto)
    {
        const string prefixo = "Bearer ";
        var cabecalho = contexto.Request.Headers.Authorization.ToString();
        if (!cabecalho.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var hash = Texto.Sha256(cabecalho[prefixo.Length..].Trim());
        var banco = contexto.RequestServices.GetRequiredService<Banco>();
        var pessoa = banco.Pessoas.FirstOrDefault(p => banco.ChavesDeAcesso.Any(c => c.Hash == hash && c.PessoaId == p.Id));
        if (pessoa is null)
        {
            return StatusCodes.Status401Unauthorized;
        }
        // Pela rota escolhida, e não pelo caminho digitado: não há outro jeito de escrever o endereço que escape da lista.
        if (contexto.GetEndpoint() is RouteEndpoint rota
            && !ChaveDeAcesso.Alcanca(contexto.Request.Method, "/" + rota.RoutePattern.RawText?.TrimStart('/')))
        {
            return StatusCodes.Status403Forbidden;
        }

        contexto.User = new ClaimsPrincipal(Identidade(pessoa));
        contexto.Items[PelaChave] = true;
        return null;
    }

    /// <summary>
    /// Depois do cookie de login: carrega a pessoa (com papel e aparência). Pessoa excluída ou que não
    /// está mais ativa perde a sessão, como acontece no Laravel quando o model some.
    /// </summary>
    public static async Task CarregarUsuario(HttpContext contexto)
    {
        var id = contexto.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is null)
        {
            return;
        }

        var banco = contexto.RequestServices.GetRequiredService<Banco>();
        var pessoa = banco.Pessoas.Include(p => p.Aparencia).FirstOrDefault(p => p.Id == int.Parse(id));
        var criada = contexto.User.FindFirstValue(Criada);
        if (pessoa is null || pessoa.Situacao != Pessoa.Ativa || criada is not null && criada != QuandoCriada(pessoa))
        {
            await contexto.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            contexto.User = new ClaimsPrincipal(new ClaimsIdentity());
            return;
        }

        banco.CarregarPapeis([pessoa]);
        banco.UsuarioAtualId = pessoa.Id;
        contexto.Items[Chave] = pessoa;
        if (criada is null)
        {
            // Login de antes de o cookie levar a data: ganha um novo, com a mesma duração, em vez de cair.
            await Entrar(contexto, pessoa, (await contexto.AuthenticateAsync()).Properties?.IsPersistent == true);
        }
    }

    private static string QuandoCriada(Pessoa pessoa) => pessoa.CreatedAt?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "";

    /// <summary>
    /// Quem está no cookie: o id e quando a pessoa foi criada. Depois de importar um backup, o mesmo id pode ser de
    /// outra pessoa, e a data impede que um login antigo entre como ela.
    /// </summary>
    public static ClaimsIdentity Identidade(Pessoa pessoa) => new(
        [new Claim(ClaimTypes.NameIdentifier, pessoa.Id.ToString()), new Claim(Criada, QuandoCriada(pessoa))],
        CookieAuthenticationDefaults.AuthenticationScheme);

    /// <summary>Entra como a pessoa. "Lembrar" mantém o login por 400 dias, como o remember me do Laravel.</summary>
    public static async Task Entrar(HttpContext contexto, Pessoa pessoa, bool lembrar = false)
    {
        var identidade = Identidade(pessoa);
        // Sessão nova a cada login (o session()->regenerate() do Laravel), sem perder o flash.
        var flash = contexto.Session.GetString("_flash.novo");
        contexto.Session.Clear();
        if (flash is not null)
        {
            contexto.Session.SetString("_flash.novo", flash);
        }

        await contexto.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identidade),
            new AuthenticationProperties { IsPersistent = lembrar, ExpiresUtc = lembrar ? DateTimeOffset.UtcNow.AddDays(400) : null });
        contexto.User = new ClaimsPrincipal(identidade);
        contexto.Items[Chave] = pessoa;
    }

    public static async Task Sair(HttpContext contexto)
    {
        await contexto.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        contexto.Session.Clear();
        contexto.Items.Remove(Chave);
    }

    /// <summary>Endereço por onde a requisição chegou ("https://exemplo.com"), para montar links absolutos.</summary>
    public static string EnderecoBase(this HttpContext contexto) => $"{contexto.Request.Scheme}://{contexto.Request.Host}";

    /// <summary>Se a requisição espera JSON de volta (o expectsJson do Laravel); com chave de acesso, sempre: sem sessão, o flash dos erros se perderia.</summary>
    public static bool QuerJson(this HttpRequest requisicao) =>
        requisicao.Headers.Accept.ToString().Contains("json", StringComparison.OrdinalIgnoreCase)
        || requisicao.Headers.XRequestedWith == "XMLHttpRequest"
        || requisicao.HttpContext.EntrouPelaChave();
}
