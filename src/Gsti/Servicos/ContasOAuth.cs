using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos.Email;

namespace Gsti.Servicos;

public record ContaExterna(string Id, string? Nome, string? Email, string? Token, string? TokenDeRenovacao, int? ExpiraEmSegundos, List<string>? Escopos);

/// <summary>
/// OAuth2 com o Google e a Microsoft (o que o Socialite fazia): mandar para a tela de autorização, trocar
/// o código pelos tokens, saber de quem é a conta e renovar o token sem a pessoa presente.
/// Não é login: só autoriza o sistema a ler e enviar e-mails pela conta.
/// </summary>
public class ContasOAuth(IHttpClientFactory fabrica, IConfiguration config, Banco banco, ILogger<ContasOAuth> log)
{
    private string? ClientId(string provedor) => config[$"{provedor.ToUpperInvariant()}_CLIENT_ID"];

    private string? ClientSecret(string provedor) => config[$"{provedor.ToUpperInvariant()}_CLIENT_SECRET"];

    private string Tenant => config["MICROSOFT_TENANT"] ?? "common";

    /// <summary>O provedor só aparece como conectável quando as credenciais do aplicativo estão no .env.</summary>
    public bool Configurado(string provedor) => !string.IsNullOrEmpty(ClientId(provedor)) && !string.IsNullOrEmpty(ClientSecret(provedor));

    private string EnderecoDoToken(string provedor) => provedor == "google"
        ? "https://www.googleapis.com/oauth2/v4/token"
        : $"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/token";

    public string UrlDeAutorizacao(string provedor, string retorno, string estado)
    {
        var comuns = new (string, object?)[]
        {
            ("client_id", ClientId(provedor)), ("redirect_uri", retorno), ("scope", string.Join(' ', Conexao.Escopos[provedor])),
            ("response_type", "code"), ("state", estado),
        };

        // O Google só entrega o token de renovação (acesso sem a pessoa presente) quando pedido assim.
        return provedor == "google"
            ? "https://accounts.google.com/o/oauth2/auth?" + Provedores.Consulta([.. comuns, ("access_type", "offline"), ("prompt", "consent")])
            : $"https://login.microsoftonline.com/{Tenant}/oauth2/v2.0/authorize?" + Provedores.Consulta([.. comuns, ("response_mode", "query")]);
    }

    /// <summary>Troca o código devolvido pelo provedor pelos tokens e pelos dados da conta.</summary>
    public async Task<ContaExterna> Trocar(string provedor, string codigo, string retorno)
    {
        var tokens = await PedirToken(provedor, new()
        {
            ["grant_type"] = "authorization_code", ["code"] = codigo, ["redirect_uri"] = retorno,
            ["client_id"] = ClientId(provedor)!, ["client_secret"] = ClientSecret(provedor)!,
        });
        var token = tokens["access_token"]?.GetValue<string>();

        var pedido = new HttpRequestMessage(HttpMethod.Get, provedor == "google"
            ? "https://www.googleapis.com/oauth2/v3/userinfo"
            : "https://graph.microsoft.com/v1.0/me");
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        pedido.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var resposta = await fabrica.CreateClient(Provedores.ClienteHttp).SendAsync(pedido);
        var corpo = await resposta.Content.ReadAsStringAsync();
        if (!resposta.IsSuccessStatusCode)
        {
            throw new ErroDoProvedor((int)resposta.StatusCode, corpo);
        }

        var usuario = JsonNode.Parse(corpo)!;
        string? Ler(string chave) => usuario[chave]?.ToString();
        return new ContaExterna(
            Id: (provedor == "google" ? Ler("sub") ?? Ler("id") : Ler("id")) ?? "",
            Nome: provedor == "google" ? Ler("name") ?? Ler("nickname") : Ler("displayName"),
            Email: provedor == "google" ? Ler("email") : Ler("mail") ?? Ler("userPrincipalName"),
            Token: token,
            TokenDeRenovacao: tokens["refresh_token"]?.GetValue<string>(),
            ExpiraEmSegundos: tokens["expires_in"] is { } expira ? int.Parse(expira.ToString()) : null,
            Escopos: tokens["scope"]?.GetValue<string>().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList());
    }

    /// <summary>
    /// Token pronto para usar na API do provedor. Ele dura cerca de uma hora; vencido (ou vencendo em menos
    /// de um minuto), é trocado por um novo com o token de renovação. Null quando não dá mais para renovar.
    /// </summary>
    public async Task<string?> TokenDeAcesso(Conexao conexao)
    {
        if (conexao.Token is not null && (conexao.ExpiraEm is null || conexao.ExpiraEm > Relogio.Agora.AddMinutes(1)))
        {
            return conexao.Token;
        }
        if (conexao.TokenDeRenovacao is null)
        {
            return null;
        }

        JsonNode novo;
        try
        {
            novo = await PedirToken(conexao.Provedor, new()
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = conexao.TokenDeRenovacao,
                ["client_id"] = ClientId(conexao.Provedor) ?? "", ["client_secret"] = ClientSecret(conexao.Provedor) ?? "",
            });
        }
        catch (Exception erro) when (erro is ErroDoProvedor or HttpRequestException or TaskCanceledException)
        {
            log.LogWarning(erro, "Não foi possível renovar o token da conexão {Id}", conexao.Id);
            return null;
        }

        conexao.Token = novo["access_token"]?.GetValue<string>();
        // Alguns provedores trocam também o token de renovação a cada uso.
        conexao.TokenDeRenovacao = novo["refresh_token"]?.GetValue<string>() is { Length: > 0 } renovacao ? renovacao : conexao.TokenDeRenovacao;
        conexao.ExpiraEm = novo["expires_in"] is { } expira ? Relogio.Agora.AddSeconds(int.Parse(expira.ToString())) : null;
        banco.SaveChanges();

        return conexao.Token;
    }

    private async Task<JsonNode> PedirToken(string provedor, Dictionary<string, string> campos)
    {
        var pedido = new HttpRequestMessage(HttpMethod.Post, EnderecoDoToken(provedor)) { Content = new FormUrlEncodedContent(campos) };
        pedido.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        var resposta = await fabrica.CreateClient(Provedores.ClienteHttp).SendAsync(pedido);
        var corpo = await resposta.Content.ReadAsStringAsync();
        if (!resposta.IsSuccessStatusCode)
        {
            throw new ErroDoProvedor((int)resposta.StatusCode, corpo);
        }

        return JsonNode.Parse(corpo)!;
    }
}
