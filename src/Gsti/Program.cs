using System.Threading.RateLimiting;
using Gsti;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Servicos;
using Gsti.Servicos.Email;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;

// Comandos de terminal (os "php artisan gsti:..."): dotnet run -- gsti:admin email@exemplo.com
var comando = args.FirstOrDefault(a => a.StartsWith("gsti:"));
var builder = WebApplication.CreateBuilder(args.Where(a => a != comando).ToArray());

// O .env (mesmo formato do Laravel) por baixo das variáveis de ambiente de verdade.
var caminhoDoEnv = Path.Combine(builder.Environment.ContentRootPath, ".env");
if (!builder.Environment.IsEnvironment("Testing")) // os testes não leem o .env de quem roda, como o phpunit.xml
{
    builder.Configuration.AddInMemoryCollection(ArquivoEnv.Ler(caminhoDoEnv));
    builder.Configuration.AddEnvironmentVariables();
}
var config = builder.Configuration;

if (string.IsNullOrEmpty(config["APP_KEY"]) && !builder.Environment.IsEnvironment("Testing"))
{
    // Como o key:generate do Laravel na instalação: gera uma vez e guarda no .env.
    var chave = CifraLaravel.NovaChave();
    File.AppendAllText(caminhoDoEnv, $"{Environment.NewLine}APP_KEY={chave}{Environment.NewLine}");
    config["APP_KEY"] = chave;
}
CifraLaravel.Configurar(config["APP_KEY"] ?? CifraLaravel.NovaChave());
Relogio.Fuso = config["APP_TIMEZONE"] is { Length: > 0 } fuso ? TimeZoneInfo.FindSystemTimeZoneById(fuso)
    : TimeZoneInfo.TryFindSystemTimeZoneById("America/Sao_Paulo", out var saoPaulo) ? saoPaulo
    : TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time"); // Windows sem ICU (8.1 e anteriores) só conhece os IDs do Windows
Gsti.Modelos.Pessoa.EstiloDoSistema = config["GSTI_ESTILO"] ?? "devboard";

var caminhoDoBanco = Path.Combine(builder.Environment.ContentRootPath, config["DB_DATABASE"] ?? "database/database.sqlite");
Directory.CreateDirectory(Path.GetDirectoryName(caminhoDoBanco)!);
builder.Services.AddDbContext<Banco>(o => o.UseSqlite($"Data Source={caminhoDoBanco}"));
builder.Services.AddSingleton(new Disco(Path.Combine(builder.Environment.ContentRootPath, config["STORAGE_PATH"] ?? "storage/app/private")));
builder.Services.AddSingleton(new LugaresDoBackup(caminhoDoEnv, Path.GetDirectoryName(caminhoDoBanco)!,
    Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "BkpGTI"))));

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromMinutes(120);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.ExpireTimeSpan = TimeSpan.FromMinutes(120);
    o.SlidingExpiration = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Events.OnRedirectToLogin = contexto =>
    {
        // Sem login: JSON recebe 401; tela vai para /entrar e volta para onde ia depois de entrar.
        if (contexto.Request.QuerJson())
        {
            contexto.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        if (HttpMethods.IsGet(contexto.Request.Method))
        {
            contexto.HttpContext.Session.SetString("url.intended", contexto.Request.Path + contexto.Request.QueryString);
        }
        contexto.Response.Redirect("/entrar");
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = contexto =>
    {
        contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o =>
{
    o.FormFieldName = "_token";
    o.HeaderName = "X-CSRF-TOKEN";
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // throttle:N,1 do Laravel: N requisições por minuto, por pessoa logada ou por endereço.
    foreach (var limite in new[] { 6, 10 })
    {
        o.AddPolicy($"{limite}-por-minuto", contexto => RateLimitPartition.GetFixedWindowLimiter(
            contexto.Eu()?.Id.ToString() ?? contexto.Connection.RemoteIpAddress?.ToString() ?? "",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limite, Window = TimeSpan.FromMinutes(1) }));
    }
});

// O launchSettings.json (porta 8000) só vale no dotnet run; publicado, escuta no APP_URL se não vier --urls/ASPNETCORE_URLS.
// shortcut: atrás de um proxy com APP_URL https público isso não serve, então passe --urls nesse caso.
if (string.IsNullOrEmpty(config["urls"]) && !string.IsNullOrEmpty(config["APP_URL"]))
{
    builder.WebHost.UseUrls(config["APP_URL"]!);
}

// Anexos: até 5 arquivos de 10 MB por mensagem, e o e-mail aprovado com prints colados.
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 64 * 1024 * 1024);
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 64 * 1024 * 1024);

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add<TratarErroDeValidacao>();
    if (!builder.Environment.IsEnvironment("Testing"))
    {
        // Como no Laravel, os testes não enviam o token CSRF.
        o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    }
}).AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = null);

// Acentos saem como estão no HTML (o Blade só escapa os caracteres especiais).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Atrás de um túnel ou proxy na própria máquina (cloudflared, nginx), é ele quem sabe o endereço e o https.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
});

builder.Services.AddHttpClient(Provedores.ClienteHttp, c => c.Timeout = TimeSpan.FromSeconds(30))
    // Raízes da Mozilla embutidas: num Windows desatualizado (8.1) faltam as novas e as chamadas para fora falham.
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { SslOptions = { RemoteCertificateValidationCallback = RaizesDaMozilla.Validar } });
builder.Services.AddScoped<ContasOAuth>();
builder.Services.AddScoped<LeitorDeEml>();
builder.Services.AddScoped<RecebimentoDeEmails>();
builder.Services.AddScoped<RespostaPorEmail>();
builder.Services.AddScoped<Gmail>();
builder.Services.AddScoped<Outlook>();
builder.Services.AddScoped<Passkeys>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<Assistente>();
builder.Services.AddScoped<Backup>();
builder.Services.AddSingleton<SiteInterno>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<BuscaAgendada>();
    builder.Services.AddHostedService<EstiloDosAvatares>();
    builder.Services.AddHostedService<BackupAgendado>();
}

var app = builder.Build();

using (var escopo = app.Services.CreateScope())
{
    escopo.ServiceProvider.GetRequiredService<Banco>().CriarSeNaoExistir();
}

if (comando is not null)
{
    Environment.ExitCode = await Comandos.Executar(app.Services, comando, args.Where(a => a != comando).ToArray());
    return;
}

// O Assistente chama as rotas do site por dentro, pelo mesmo pipeline daqui para baixo.
app.Use(proximo => app.Services.GetRequiredService<SiteInterno>().Guardar(proximo));
app.UseForwardedHeaders();
app.UseStatusCodePages("text/plain; charset=utf-8", "Erro {0}");
app.UseStaticFiles();
app.UseSession();
app.Use(async (contexto, proximo) =>
{
    await Flash.Envelhecer(contexto);
    await proximo();
});
app.UseHttpMethodOverride(new HttpMethodOverrideOptions { FormFieldName = "_method" });
app.UseRouting();
app.UseAuthentication();
app.Use(async (contexto, proximo) =>
{
    await Autenticacao.CarregarUsuario(contexto);
    await proximo();
});
app.UseRateLimiter();
app.UseAuthorization();
app.MapControllers();
app.Run();

/// <summary>Para os testes (WebApplicationFactory) acharem o ponto de entrada.</summary>
public partial class Program;
