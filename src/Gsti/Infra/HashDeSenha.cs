using System.Security.Cryptography;

namespace Gsti.Infra;

/// <summary>
/// Hash de senha com PBKDF2-HMAC-SHA256 e sal aleatório, no formato "pbkdf2_sha256$iterações$sal$hash" (base64).
/// 600.000 iterações é o mínimo da OWASP (Password Storage Cheat Sheet) para PBKDF2-HMAC-SHA256; as iterações
/// ficam no próprio hash, então dá para subir o número depois sem invalidar as senhas antigas.
/// </summary>
public static class HashDeSenha
{
    public const int Iteracoes = 600_000;
    private const string Algoritmo = "pbkdf2_sha256";

    /// <summary>Um hash qualquer, para conferir uma senha mesmo quando o e-mail não existe (o tempo de resposta não entrega quem tem conta).</summary>
    private static readonly Lazy<string> Falso = new(() => Gerar(Texto.Aleatorio(32)));

    public static string Gerar(string senha)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(senha, sal, Iteracoes, HashAlgorithmName.SHA256, 32);
        return $"{Algoritmo}${Iteracoes}${Convert.ToBase64String(sal)}${Convert.ToBase64String(hash)}";
    }

    /// <summary>Confere a senha com o hash guardado. Sem hash (a pessoa não tem senha), confere com um falso e devolve false.</summary>
    public static bool Confere(string senha, string? guardado)
    {
        var partes = (guardado ?? Falso.Value).Split('$');
        if (partes is not [Algoritmo, var textoIteracoes, var textoSal, var textoHash] || !int.TryParse(textoIteracoes, out var iteracoes))
        {
            return false;
        }

        var esperado = Convert.FromBase64String(textoHash);
        var calculado = Rfc2898DeriveBytes.Pbkdf2(senha, Convert.FromBase64String(textoSal), iteracoes, HashAlgorithmName.SHA256, esperado.Length);
        return CryptographicOperations.FixedTimeEquals(calculado, esperado) && guardado is not null;
    }
}
