using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Gsti.Infra;

/// <summary>
/// Os certificados raiz da Mozilla (o Dados/cacert.pem que o curl publica, a lista do Firefox), embutidos no programa,
/// como o Firefox faz. Num Windows desatualizado (8.1) faltam raízes novas e o sistema recusa sites que estão certos;
/// aí a cadeia é refeita contra esta lista. Só a cadeia: nome errado ou falta de certificado continua recusado.
/// Atualizar: baixar https://curl.se/ca/cacert.pem e conferir com https://curl.se/ca/cacert.pem.sha256.
/// </summary>
public static class RaizesDaMozilla
{
    private static readonly Lazy<X509Certificate2Collection> Raizes = new(() =>
    {
        var raizes = new X509Certificate2Collection();
        raizes.ImportFromPemFile(Path.Combine(AppContext.BaseDirectory, "Dados", "cacert.pem"));
        return raizes;
    });

    public static int Quantas => Raizes.Value.Count;

    /// <summary>O RemoteCertificateValidationCallback das chamadas que o servidor faz (LLM, Gmail, Outlook, OAuth).</summary>
    public static bool Validar(object remetente, X509Certificate? certificado, X509Chain? cadeia, SslPolicyErrors erros) =>
        erros == SslPolicyErrors.None
        || erros == SslPolicyErrors.RemoteCertificateChainErrors && certificado is not null && Confiavel(certificado, cadeia, Raizes.Value);

    /// <summary>A cadeia do servidor, com os intermediários que ele mandou, termina numa destas raízes e serve para site (TLS)?</summary>
    public static bool Confiavel(X509Certificate certificado, X509Chain? cadeia, X509Certificate2Collection raizes)
    {
        using var nova = new X509Chain();
        nova.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        nova.ChainPolicy.CustomTrustStore.AddRange(raizes);
        // Como o SslStream faz por padrão: sem consulta de revogação, e o certificado precisa ser de servidor.
        nova.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        nova.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
        if (cadeia is not null)
        {
            nova.ChainPolicy.ExtraStore.AddRange(cadeia.ChainPolicy.ExtraStore);
            foreach (var elemento in cadeia.ChainElements)
            {
                nova.ChainPolicy.ExtraStore.Add(elemento.Certificate);
            }
        }

        using var folha = X509CertificateLoader.LoadCertificate(certificado.GetRawCertData());
        return nova.Build(folha);
    }
}
