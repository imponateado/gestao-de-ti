using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using ClosedXML.Excel;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Gsti.Servicos.Email;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;

// Os testes mexem em estado estático do app (APP_KEY, estilo padrão): um de cada vez.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Gsti.Testes;

/// <summary>
/// O app de pé para um teste, como o RefreshDatabase do Laravel: banco SQLite em memória criado do zero
/// (com os papéis padrão), disco de anexos numa pasta temporária e HTTP externo falso.
/// </summary>
public class Fabrica : WebApplicationFactory<Program>
{
    public const string ChaveDeTeste = "base64:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    private readonly SqliteConnection _conexao = new("Data Source=:memory:");
    public string PastaDoDisco { get; } = Path.Combine(Path.GetTempPath(), "gsti-testes-" + Guid.NewGuid().ToString("N"));
    /// <summary>O .env e as cópias de segurança do Backup: nunca os de verdade de quem roda os testes.</summary>
    public string PastaDoBackup => PastaDoDisco + "-backup";
    public HttpFalso Http { get; } = new();
    public Dictionary<string, string?> Configuracao { get; } = new();

    public Fabrica() => _conexao.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("APP_KEY", ChaveDeTeste);
        builder.UseSetting("APP_URL", "http://localhost");
        builder.UseSetting("STORAGE_PATH", PastaDoDisco);
        builder.UseSetting("GSTI_ESTILO", "devboard");
        foreach (var (chave, valor) in Configuracao)
        {
            builder.UseSetting(chave, valor);
        }

        builder.ConfigureTestServices(servicos =>
        {
            servicos.RemoveAll<DbContextOptions<Banco>>();
            servicos.AddDbContext<Banco>(o => o.UseSqlite(_conexao));
            servicos.RemoveAll<LugaresDoBackup>();
            servicos.AddSingleton(new LugaresDoBackup(Path.Combine(Directory.CreateDirectory(PastaDoBackup).FullName, ".env"), PastaDoBackup, Path.Combine(PastaDoBackup, "BkpGTI")));
            servicos.AddHttpClient(Provedores.ClienteHttp).ConfigurePrimaryHttpMessageHandler(() => Http);
            servicos.AddTransient<Microsoft.AspNetCore.Hosting.IStartupFilter, RotasDeTeste>();
            servicos.AddControllersWithViews().AddApplicationPart(typeof(ControladorDeTeste).Assembly);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _conexao.Dispose();
        if (Directory.Exists(PastaDoDisco))
        {
            Directory.Delete(PastaDoDisco, true);
        }
        if (Directory.Exists(PastaDoBackup))
        {
            Directory.Delete(PastaDoBackup, true);
        }
    }
}

internal static class ExtensoesDeServicos
{
    public static void RemoveAll<T>(this IServiceCollection servicos) =>
        servicos.Where(s => s.ServiceType == typeof(T)).ToList().ForEach(s => servicos.Remove(s));
}

/// <summary>
/// Só nos testes: o flash gravado em cada resposta vai num cabeçalho, para os assertSessionHas...
/// </summary>
public class RotasDeTeste : Microsoft.AspNetCore.Hosting.IStartupFilter
{
    public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> proximo) => app =>
    {
        app.Use(async (contexto, seguir) =>
        {
            contexto.Response.OnStarting(() =>
            {
                if (Flash.GravadoNesta(contexto) is { } gravado)
                {
                    contexto.Response.Headers["X-Teste-Flash"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(gravado.ToJsonString()));
                }
                return Task.CompletedTask;
            });

            await seguir();
        });
        proximo(app);
    };
}

/// <summary>Só nos testes: o actingAs() e o assertGuest() do Laravel.</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public class ControladorDeTeste : Microsoft.AspNetCore.Mvc.Controller
{
    [Microsoft.AspNetCore.Mvc.HttpGet("/_teste/entrar/{id:int}")]
    public async Task<Microsoft.AspNetCore.Mvc.IActionResult> Entrar(int id, [Microsoft.AspNetCore.Mvc.FromServices] Banco banco)
    {
        await Autenticacao.Entrar(HttpContext, banco.Pessoas.IgnoreQueryFilters().First(p => p.Id == id));
        return NoContent();
    }

    /// <summary>Um cookie de antes de ele levar a data de criação da pessoa: só o id.</summary>
    [Microsoft.AspNetCore.Mvc.HttpGet("/_teste/entrar-antigo/{id:int}")]
    public Microsoft.AspNetCore.Mvc.IActionResult EntrarAntigo(int id) => SignIn(
        new(new System.Security.Claims.ClaimsIdentity([new(System.Security.Claims.ClaimTypes.NameIdentifier, id.ToString())], "Cookies")),
        new Microsoft.AspNetCore.Authentication.AuthenticationProperties { IsPersistent = true }, "Cookies");

    [Microsoft.AspNetCore.Mvc.HttpGet("/_teste/sair")]
    public async Task<Microsoft.AspNetCore.Mvc.IActionResult> Sair()
    {
        await Autenticacao.Sair(HttpContext);
        return NoContent();
    }

    [Microsoft.AspNetCore.Mvc.HttpGet("/_teste/eu")]
    public Microsoft.AspNetCore.Mvc.IActionResult Eu() => Content(HttpContext.Eu()?.Id.ToString() ?? "");
}

/// <summary>O Http::fake do Laravel: responde pelos padrões (com *) e guarda tudo o que foi pedido.</summary>
public class HttpFalso : HttpMessageHandler
{
    public record Pedido(HttpMethod Metodo, string Url, string Corpo, HttpRequestHeaders Cabecalhos, string? TipoDoCorpo);

    private readonly List<(string Padrao, Func<Pedido, HttpResponseMessage> Resposta)> _rotas = [];
    public List<Pedido> Pedidos { get; } = [];

    /// <summary>Acrescenta respostas; o primeiro padrão que casar responde (como no Laravel).</summary>
    public void Fingir(string padrao, Func<Pedido, HttpResponseMessage> resposta) => _rotas.Add((padrao, resposta));

    public void Fingir(string padrao, object? json, int status = 200) => Fingir(padrao, _ => Responder(json, status));

    /// <summary>Esquece as respostas combinadas (para começar outra rodada de busca).</summary>
    public void Limpar() => _rotas.Clear();

    public static HttpResponseMessage Responder(object? json, int status = 200) => new((HttpStatusCode)status)
    {
        Content = json is null ? new StringContent("") : new StringContent(json as string ?? JsonSerializer.Serialize(json), Encoding.UTF8, "application/json"),
    };

    public static bool Casa(string padrao, string url)
    {
        var regex = "^" + Regex.Escape("*" + padrao).Replace(@"\*", ".*") + "$";
        return Regex.IsMatch(url, regex, RegexOptions.Singleline);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken cancelamento)
    {
        var corpo = pedido.Content is null ? "" : await pedido.Content.ReadAsStringAsync(cancelamento);
        var registro = new Pedido(pedido.Method, pedido.RequestUri!.AbsoluteUri, corpo, pedido.Headers, pedido.Content?.Headers.ContentType?.MediaType);
        lock (Pedidos)
        {
            Pedidos.Add(registro);
        }

        foreach (var (padrao, resposta) in _rotas)
        {
            if (Casa(padrao, WebUtility.UrlDecode(registro.Url)) || Casa(padrao, registro.Url))
            {
                return resposta(registro);
            }
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") };
    }

    public bool FoiPedido(Func<Pedido, bool> condicao) => Pedidos.Any(condicao);
}

/// <summary>A resposta de uma requisição, com as asserções do TestResponse do Laravel.</summary>
public class Resposta(HttpResponseMessage resposta, string corpo, TesteBase teste)
{
    /// <summary>Como o e() do Blade (htmlspecialchars), com o apóstrofo no formato do Razor.</summary>
    private static string Escapar(string texto) =>
        texto.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#x27;");

    public HttpResponseMessage Http { get; } = resposta;
    public int Status => (int)Http.StatusCode;
    public string Corpo { get; } = corpo;
    public string? Destino => Http.Headers.Location?.ToString().Replace("http://localhost", "");

    public JsonObject? Flash => Http.Headers.TryGetValues("X-Teste-Flash", out var valores)
        ? JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(valores.First())))!.AsObject()
        : null;

    public Dictionary<string, List<string>> ErrosDaSessao => Flash?["errors"]?.Deserialize<Dictionary<string, List<string>>>() ?? new();

    public string? AvisoDaSessao => Flash?["aviso"]?.GetValue<string>();

    public JsonNode? Json() => JsonNode.Parse(Corpo);

    public JsonNode? Json(string caminho)
    {
        JsonNode? no = Json();
        foreach (var parte in caminho.Split('.'))
        {
            no = int.TryParse(parte, out var i) && no is JsonArray lista ? lista[i] : no?[parte];
        }

        return no;
    }

    public Resposta AssertStatus(int status)
    {
        Assert.True(Status == status, $"Esperava {status}, veio {Status}. {Destino} {Trecho()}");
        return this;
    }

    private string Trecho() => Corpo.Length > 600 ? Corpo[..600] : Corpo;

    public Resposta AssertOk() => AssertStatus(200);
    public Resposta AssertCreated() => AssertStatus(201);
    public Resposta AssertForbidden() => AssertStatus(403);
    public Resposta AssertNotFound() => AssertStatus(404);
    public Resposta AssertUnprocessable() => AssertStatus(422);

    public Resposta AssertRedirect(string? destino = null)
    {
        Assert.True(Status is >= 300 and < 400, $"Esperava redirect, veio {Status}. {Trecho()}");
        if (destino is not null)
        {
            Assert.Equal(destino, Destino);
        }

        return this;
    }

    /// <summary>assertSee: o texto aparece na página, escapado como a tela escapa (a não ser que escapar = false).</summary>
    public Resposta AssertSee(string texto, bool escapar = true)
    {
        var procurado = escapar ? Escapar(texto) : texto;
        Assert.True(Corpo.Contains(procurado), $"Não achei «{procurado}» na página.");
        return this;
    }

    public Resposta AssertDontSee(string texto, bool escapar = true)
    {
        var procurado = escapar ? Escapar(texto) : texto;
        Assert.False(Corpo.Contains(procurado), $"Achei «{procurado}» na página, mas não devia.");
        return this;
    }

    /// <summary>assertSeeInOrder.</summary>
    public Resposta AssertSeeInOrder(params string[] textos)
    {
        var posicao = 0;
        foreach (var texto in textos)
        {
            var achado = Corpo.IndexOf(Escapar(texto), posicao, StringComparison.Ordinal);
            Assert.True(achado >= 0, $"Não achei «{texto}» depois da posição {posicao}.");
            posicao = achado + 1;
        }

        return this;
    }

    public Resposta AssertSessionHasErrors(params string[] campos)
    {
        var erros = ErrosDaSessao;
        Assert.True(erros.Count > 0, $"Esperava erros na sessão, não veio nenhum (status {Status}).");
        foreach (var campo in campos)
        {
            Assert.True(erros.ContainsKey(campo), $"Esperava erro em «{campo}»; vieram: {string.Join(", ", erros.Keys)}.");
        }

        return this;
    }

    public Resposta AssertSessionHasNoErrors()
    {
        Assert.True(ErrosDaSessao.Count == 0, "Não esperava erros: " + string.Join(" | ", ErrosDaSessao.SelectMany(e => e.Value)));
        return this;
    }

    public Resposta AssertSessionMissing(string chave)
    {
        Assert.True(Flash?[chave] is null, $"Não esperava «{chave}» na sessão.");
        return this;
    }

    public Resposta AssertSessionHas(string chave, string? valor = null)
    {
        Assert.True(Flash?[chave] is not null, $"Esperava «{chave}» na sessão.");
        if (valor is not null)
        {
            Assert.Equal(valor, Flash![chave]!.GetValue<string>());
        }

        return this;
    }

    public Resposta AssertJsonValidationErrors(params string[] campos)
    {
        var erros = Json("errors")?.AsObject();
        Assert.NotNull(erros);
        foreach (var campo in campos)
        {
            Assert.True(erros!.ContainsKey(campo), $"Esperava erro em «{campo}»; vieram: {string.Join(", ", erros.Select(e => e.Key))}.");
        }

        return this;
    }

    public Resposta AssertJsonPath(string caminho, object? esperado)
    {
        var valor = Json(caminho);
        switch (esperado)
        {
            case null:
                Assert.True(valor is null, $"Esperava null em {caminho}, veio {valor?.ToJsonString()}.");
                break;
            case bool b:
                Assert.Equal(b, valor!.GetValue<bool>());
                break;
            case int n:
                Assert.Equal(n, valor!.GetValue<int>());
                break;
            case Func<JsonNode?, bool> condicao:
                Assert.True(condicao(valor), $"A condição falhou em {caminho}: {valor?.ToJsonString()}.");
                break;
            default:
                Assert.Equal(esperado.ToString(), valor?.ToString());
                break;
        }

        return this;
    }

    /// <summary>assertJsonFragment: em algum lugar do JSON há um objeto com essa chave e esse valor.</summary>
    public Resposta AssertJsonFragment(string chave, string valor)
    {
        static IEnumerable<JsonNode> Todos(JsonNode? no) => no switch
        {
            JsonObject objeto => objeto.SelectMany(p => Todos(p.Value)).Prepend(objeto),
            JsonArray lista => lista.SelectMany(Todos),
            _ => [],
        };

        Assert.True(Todos(Json()).OfType<JsonObject>().Any(o => o[chave]?.ToString() == valor), $"Não achei {chave} = «{valor}» no JSON.");
        return this;
    }

    public Resposta AssertHeader(string nome, string valor)
    {
        var achado = Http.Headers.TryGetValues(nome, out var v) ? v.First() : Http.Content.Headers.TryGetValues(nome, out var c) ? c.First() : null;
        Assert.Equal(valor, achado);
        return this;
    }

    /// <summary>A planilha (XLSX) da resposta, aberta pelo ClosedXML.</summary>
    public XLWorkbook Planilha() => new(new MemoryStream(Http.Content.ReadAsByteArrayAsync().Result));

    /// <summary>O texto de cada célula preenchida da primeira aba, como o Excel mostra.</summary>
    public List<string> TextosDaPlanilha()
    {
        using var planilha = Planilha();
        return planilha.Worksheet(1).CellsUsed().Select(c => c.GetFormattedString()).ToList();
    }

    public string? Cabecalho(string nome) =>
        Http.Headers.TryGetValues(nome, out var v) ? string.Join(", ", v) : Http.Content.Headers.TryGetValues(nome, out var c) ? string.Join(", ", c) : null;

    /// <summary>followingRedirects: segue os redirects e devolve a página final.</summary>
    public Resposta Seguir()
    {
        var atual = this;
        while (atual.Status is >= 300 and < 400 && atual.Destino is { } destino)
        {
            atual = teste.Get(destino);
        }

        return atual;
    }
}

/// <summary>Base dos testes (o Tests\TestCase do Laravel).</summary>
public abstract class TesteBase : IDisposable
{
    protected Fabrica Fabrica { get; }
    private HttpClient? _cliente;
    private IServiceScope? _escopo;

    protected TesteBase()
    {
        Fabrica = new Fabrica();
    }

    /// <summary>Configuração antes de o app subir (o config() do Laravel).</summary>
    protected void Configurar(string chave, string? valor)
    {
        if (_cliente is null)
        {
            Fabrica.Configuracao[chave] = valor;
        }
        else
        {
            Fabrica.Services.GetRequiredService<IConfiguration>()[chave] = valor;
        }
    }

    protected HttpClient Cliente => _cliente ??= Fabrica.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri("http://localhost") });

    /// <summary>O banco, visto pelo teste. Depois de cada requisição ele esquece o que tinha carregado.</summary>
    protected Banco Banco
    {
        get
        {
            _ = Cliente;
            _escopo ??= Fabrica.Services.CreateScope();
            return _escopo.ServiceProvider.GetRequiredService<Banco>();
        }
    }

    protected HttpFalso Http => Fabrica.Http;

    protected T Servico<T>() where T : notnull
    {
        _ = Banco;
        return _escopo!.ServiceProvider.GetRequiredService<T>();
    }

    protected string Disco => Fabrica.PastaDoDisco;

    public void Dispose()
    {
        _escopo?.Dispose();
        _cliente?.Dispose();
        Fabrica.Dispose();
        GC.SuppressFinalize(this);
    }

    // --- Dados

    protected Pessoa CriarPessoa(string nome, string email, string papel = "Analista", bool admin = false, string situacao = Pessoa.Ativa, Action<Pessoa>? extra = null)
    {
        var pessoa = new Pessoa { Nome = nome, Email = email, Papel = papel, Admin = admin, Situacao = situacao };
        extra?.Invoke(pessoa);
        Banco.Pessoas.Add(pessoa);
        Banco.SaveChanges();
        return pessoa;
    }

    protected Tarefa CriarTarefa(string titulo, string status = "A fazer", Action<Tarefa>? extra = null)
    {
        var tarefa = new Tarefa { Titulo = titulo, Status = status, Abertura = Relogio.Hoje };
        extra?.Invoke(tarefa);
        Banco.Tarefas.Add(tarefa);
        Banco.SaveChanges();
        return tarefa;
    }

    /// <summary>Cria uma pessoa ativa e entra como ela. Por padrão é administradora ("Admin de Teste", papel Gestor).</summary>
    protected Pessoa EntrarComo(string nome = "Admin de Teste", string email = "admin@teste.com", string papel = "Gestor", bool admin = true, Action<Pessoa>? extra = null)
    {
        var pessoa = CriarPessoa(nome, email, papel, admin, extra: extra);
        Entrar(pessoa);
        return pessoa;
    }

    protected void Entrar(Pessoa pessoa) => Assert.Equal(204, Get($"/_teste/entrar/{pessoa.Id}").Status);

    protected void Sair() => Assert.Equal(204, Get("/_teste/sair").Status);

    /// <summary>Quem está logado (null = ninguém): o assertGuest / assertAuthenticatedAs do Laravel.</summary>
    protected int? Logado() => int.TryParse(Get("/_teste/eu").Corpo, out var id) ? id : null;

    // --- Requisições

    public Resposta Get(string url, string? aceita = null) => Enviar(HttpMethod.Get, url, null, aceita);

    public Resposta GetJson(string url) => Get(url, "application/json");

    public Resposta Post(string url, object? campos = null, string? aceita = null) => Enviar(HttpMethod.Post, url, Formulario(campos), aceita);

    public Resposta Put(string url, object? campos = null, string? aceita = null) => Enviar(HttpMethod.Put, url, Formulario(campos), aceita);

    public Resposta Delete(string url, object? campos = null) => Enviar(HttpMethod.Delete, url, Formulario(campos), null);

    public Resposta PostJson(string url, object? corpo = null) =>
        Enviar(HttpMethod.Post, url, new StringContent(JsonSerializer.Serialize(corpo ?? new { }), Encoding.UTF8, "application/json"), "application/json");

    public Resposta PutJson(string url, object corpo) =>
        Enviar(HttpMethod.Put, url, new StringContent(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json"), "application/json");

    public Resposta PostMultipart(string url, object? campos, IEnumerable<(string Campo, string Nome, byte[] Conteudo)> arquivos)
    {
        var corpo = new MultipartFormDataContent();
        foreach (var (chave, valor) in Pares(campos))
        {
            corpo.Add(new StringContent(valor), chave);
        }
        foreach (var (campo, nome, conteudo) in arquivos)
        {
            var arquivo = new ByteArrayContent(conteudo);
            arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            corpo.Add(arquivo, campo, nome);
        }

        return Enviar(HttpMethod.Post, url, corpo, "application/json");
    }

    private Resposta Enviar(HttpMethod metodo, string url, HttpContent? corpo, string? aceita)
    {
        var pedido = new HttpRequestMessage(metodo, url) { Content = corpo };
        if (aceita is not null)
        {
            pedido.Headers.Accept.ParseAdd(aceita);
        }

        var resposta = Cliente.SendAsync(pedido).GetAwaiter().GetResult();
        var texto = resposta.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (_escopo is not null)
        {
            Banco.ChangeTracker.Clear();
        }

        return new Resposta(resposta, texto, this);
    }

    private static FormUrlEncodedContent? Formulario(object? campos) => campos is null ? null : new FormUrlEncodedContent(Pares(campos));

    /// <summary>Campos do formulário: listas viram "campo[]" repetido, null vira vazio, bool vira 1/0.</summary>
    private static List<KeyValuePair<string, string>> Pares(object? campos)
    {
        var pares = new List<KeyValuePair<string, string>>();
        if (campos is null)
        {
            return pares;
        }

        IEnumerable<KeyValuePair<string, object?>> itens = campos is IDictionary<string, object?> dicionario
            ? dicionario
            : campos.GetType().GetProperties().Select(p => KeyValuePair.Create(p.Name, p.GetValue(campos)));
        foreach (var (chave, valor) in itens)
        {
            switch (valor)
            {
                case string texto:
                    pares.Add(new(chave, texto));
                    break;
                case System.Collections.IEnumerable lista:
                    foreach (var item in lista)
                    {
                        pares.Add(new(chave + "[]", Convert.ToString(item, System.Globalization.CultureInfo.InvariantCulture) ?? ""));
                    }
                    break;
                case bool b:
                    pares.Add(new(chave, b ? "1" : "0"));
                    break;
                default:
                    pares.Add(new(chave, Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture) ?? ""));
                    break;
            }
        }

        return pares;
    }
}
