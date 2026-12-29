using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gsti.Infra;

/// <summary>
/// O cast "encrypted" do Laravel (Crypt::encryptString), no mesmo formato: base64 de um JSON com
/// iv, value e mac (AES-256-CBC + HMAC-SHA256 com a APP_KEY). Assim os tokens das conexões gravados
/// pelo sistema em PHP continuam legíveis aqui, e vice-versa.
/// </summary>
public static class CifraLaravel
{
    private static byte[]? _chave;

    /// <summary>A APP_KEY como está no .env ("base64:...").</summary>
    public static string ChaveTexto { get; private set; } = "";

    public static void Configurar(string appKey)
    {
        _chave = Bytes(appKey);
        ChaveTexto = appKey;
    }

    /// <summary>Os 32 bytes da APP_KEY; se ela não serve, exceção.</summary>
    public static byte[] Bytes(string appKey)
    {
        var bytes = appKey.StartsWith("base64:") ? Convert.FromBase64String(appKey[7..]) : Encoding.UTF8.GetBytes(appKey);
        return bytes.Length == 32 ? bytes : throw new InvalidOperationException("A APP_KEY precisa ter 32 bytes (AES-256).");
    }

    public static string NovaChave() => "base64:" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static byte[] Chave => _chave ?? throw new InvalidOperationException("APP_KEY não configurada.");

    public static string Cifrar(string texto)
    {
        using var aes = Aes.Create();
        aes.Key = Chave;
        aes.GenerateIV();
        var iv = Convert.ToBase64String(aes.IV);
        var valor = Convert.ToBase64String(aes.EncryptCbc(Encoding.UTF8.GetBytes(texto), aes.IV));
        var json = JsonSerializer.Serialize(new { iv, value = valor, mac = Mac(iv, valor), tag = "" });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    public static string Decifrar(string cifrado)
    {
        using var json = JsonDocument.Parse(Convert.FromBase64String(cifrado));
        var iv = json.RootElement.GetProperty("iv").GetString()!;
        var valor = json.RootElement.GetProperty("value").GetString()!;
        var mac = json.RootElement.GetProperty("mac").GetString()!;
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Mac(iv, valor)), Encoding.ASCII.GetBytes(mac)))
        {
            throw new CryptographicException("O MAC não confere: o valor foi alterado ou a APP_KEY é outra.");
        }

        using var aes = Aes.Create();
        aes.Key = Chave;
        return Encoding.UTF8.GetString(aes.DecryptCbc(Convert.FromBase64String(valor), Convert.FromBase64String(iv)));
    }

    private static string Mac(string iv, string valor) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Chave, Encoding.UTF8.GetBytes(iv + valor)));
}
