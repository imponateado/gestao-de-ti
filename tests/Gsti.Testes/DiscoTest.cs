using Gsti.Servicos;

namespace Gsti.Testes;

public class DiscoTest
{
    [Fact]
    public void Caminho_nunca_sai_da_pasta_do_disco()
    {
        var raiz = Path.Combine(Path.GetTempPath(), "gsti-disco", "private");
        var disco = new Disco(raiz);

        Assert.Equal(Path.Combine(raiz, "anexos", "12", "foto.png"), disco.Caminho("anexos/12/foto.png"));
        Assert.Throws<InvalidOperationException>(() => disco.Caminho("../../.env"));
        // Pasta vizinha com o mesmo começo de nome: o texto começa igual, mas é fora do disco.
        Assert.Throws<InvalidOperationException>(() => disco.Caminho("../private-copia/segredo"));
    }
}
