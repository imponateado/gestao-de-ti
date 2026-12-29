using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Gsti.Infra;

/// <summary>Os equivalentes dos helpers de texto do Laravel (Str::limit, Str::random, hash...).</summary>
public static class Texto
{
    /// <summary>
    /// Ordem alfabética sem diferenciar maiúsculas nem acentos ("Álvaro" antes de "Bruno") e com os
    /// números em ordem natural, como o Str::ascii + SORT_NATURAL do PHP.
    /// </summary>
    public static readonly StringComparer Alfabetico = StringComparer.Create(
        CultureInfo.GetCultureInfo("pt-BR"),
        CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.NumericOrdering);

    public static List<T> EmOrdemAlfabetica<T>(this IEnumerable<T> itens, Func<T, string> nome, Func<T, int>? desempate = null)
    {
        var ordenados = itens.OrderBy(nome, Alfabetico);
        return (desempate is null ? ordenados : ordenados.ThenBy(desempate)).ToList();
    }

    /// <summary>Str::limit: corta em <paramref name="limite"/> caracteres e acrescenta o fim.</summary>
    public static string Limitar(string? valor, int limite, string fim = "...")
    {
        valor ??= "";
        var elementos = new StringInfo(valor);
        return elementos.LengthInTextElements <= limite
            ? valor
            : elementos.SubstringByTextElements(0, limite).TrimEnd() + fim;
    }

    /// <summary>O número como aparece na tela: 0012.</summary>
    public static string Numero(int id) => id.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0');

    /// <summary>A data como aparece na tela: 31/12/2026 (sem data = null).</summary>
    public static string? Data(DateOnly? data) => data?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string Aleatorio(int tamanho)
    {
        const string letras = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        return RandomNumberGenerator.GetString(letras, tamanho);
    }

    public static string Sha256(string texto) => Sha256(Encoding.UTF8.GetBytes(texto));

    public static string Sha256(byte[] dados) => Convert.ToHexStringLower(SHA256.HashData(dados));

    public static string Hmac(string dados, string chave) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave), Encoding.UTF8.GetBytes(dados)));

    /// <summary>Base64 "url safe" sem o = do final, como o WebAuthn usa.</summary>
    public static string Base64Url(byte[] dados) => Convert.ToBase64String(dados).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] DeBase64Url(string texto)
    {
        var base64 = texto.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }

    /// <summary>"1,5 MB" ou "12 KB", como na tela do chat.</summary>
    public static string Tamanho(long bytes) => bytes >= 1024 * 1024
        ? (bytes / 1024d / 1024d).ToString("N1", CultureInfo.GetCultureInfo("pt-BR")) + " MB"
        : Math.Max(1, (long)Math.Round(bytes / 1024d, MidpointRounding.AwayFromZero)) + " KB";

    /// <summary>Tira as tags e decodifica as entidades (strip_tags + html_entity_decode).</summary>
    public static string SemTags(string html) =>
        System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(html, "<[^>]*>", ""));
}

/// <summary>Data e hora no fuso do sistema (APP_TIMEZONE), como o now() e o today() do Laravel.</summary>
public static class Relogio
{
    public static TimeZoneInfo Fuso { get; set; } = TimeZoneInfo.Local; // o Program.cs troca pelo APP_TIMEZONE

    /// <summary>Até o segundo, como o banco guarda.</summary>
    public static DateTime Agora
    {
        get
        {
            var agora = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Fuso);
            return new DateTime(agora.Ticks - agora.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        }
    }

    public static DateOnly Hoje => DateOnly.FromDateTime(Agora);

    /// <summary>A segunda-feira da semana do dia (a semana vai de segunda a domingo): Planner, Sprint semanal e Início.</summary>
    public static DateOnly Segunda(DateOnly dia) => dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));

    public static DateTime ParaFuso(DateTimeOffset momento) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(momento, Fuso).DateTime, DateTimeKind.Unspecified);
}
