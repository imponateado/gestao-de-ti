using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Gsti.Infra;

namespace Gsti.Testes;

public class RaizesDaMozillaTest
{
    private static X509Certificate2 Emitir(string nome, X509Certificate2? emissor, bool ehCa)
    {
        using var chave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pedido = new CertificateRequest($"CN={nome}", chave, HashAlgorithmName.SHA256);
        pedido.CertificateExtensions.Add(new X509BasicConstraintsExtension(ehCa, false, 0, true));
        if (!ehCa)
        {
            pedido.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        }

        var (inicio, fim) = (DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        if (emissor is null) return pedido.CreateSelfSigned(inicio, fim);
        using var assinado = pedido.Create(emissor, inicio, fim, Guid.NewGuid().ToByteArray());
        return assinado.CopyWithPrivateKey(chave);
    }

    [Fact]
    public void A_lista_da_mozilla_vem_junto_do_programa()
    {
        Assert.True(RaizesDaMozilla.Quantas > 100);
    }

    [Fact]
    public void Aceita_cadeia_que_termina_numa_raiz_da_lista_com_o_intermediario_mandado_pelo_servidor()
    {
        using var raiz = Emitir("Raiz de Teste", null, ehCa: true);
        using var intermediario = Emitir("Intermediario de Teste", raiz, ehCa: true);
        using var servidor = Emitir("api.exemplo.com", intermediario, ehCa: false);
        // O que o SslStream entrega: o intermediário que o servidor mandou, numa cadeia que o sistema não fechou.
        using var cadeiaDoSistema = new X509Chain();
        cadeiaDoSistema.ChainPolicy.ExtraStore.Add(intermediario);

        Assert.True(RaizesDaMozilla.Confiavel(servidor, cadeiaDoSistema, [raiz]));
        // A raiz de teste não está na lista da Mozilla, e sem o intermediário a cadeia não fecha.
        Assert.False(RaizesDaMozilla.Validar(this, servidor, cadeiaDoSistema, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(RaizesDaMozilla.Confiavel(servidor, null, [raiz]));
    }

    [Fact]
    public void Nome_errado_continua_recusado_e_o_que_o_sistema_aceita_passa()
    {
        using var servidor = Emitir("api.exemplo.com", null, ehCa: false);
        Assert.False(RaizesDaMozilla.Validar(this, servidor, null, SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(RaizesDaMozilla.Validar(this, null, null, SslPolicyErrors.RemoteCertificateNotAvailable));
        Assert.True(RaizesDaMozilla.Validar(this, servidor, null, SslPolicyErrors.None));
    }
}
