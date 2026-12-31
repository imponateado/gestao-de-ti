using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gsti.Testes;

public class AvatarTest : TesteBase
{
    private EstiloDosAvatares Servico() => new(Servico<IHttpClientFactory>(), NullLogger<EstiloDosAvatares>.Instance);

    [Fact]
    public async Task Segue_a_ordem_da_lista_e_volta_ao_inicio_sem_os_nomes_invalidos()
    {
        string[] estilos = ["adventurer", "bottts", "micah"];
        Http.Fingir("api.dicebear.com/10.x", new { styles = estilos.Append("x');}") });
        var servico = Servico();
        await servico.Trocar();
        var inicio = Array.IndexOf(estilos, Pessoa.EstiloDoAvatar);
        Assert.True(inicio >= 0);

        for (var i = 1; i <= 3; i++)
        {
            await servico.Trocar();
            Assert.Equal(estilos[(inicio + i) % 3], Pessoa.EstiloDoAvatar);
        }

        EntrarComo();
        Get("/pessoas").AssertOk().AssertSee($"https://api.dicebear.com/10.x/{estilos[inicio]}/svg?", false);
        Get("/configuracoes/aparencia").AssertOk().AssertSee($"https://www.dicebear.com/styles/{estilos[inicio]}/", false);
    }

    [Theory]
    [InlineData("{\"styles\":[]}", 200)]
    [InlineData("fora do ar", 503)]
    public async Task Sem_a_lista_fica_o_estilo_atual(string corpo, int status)
    {
        Pessoa.EstiloDoAvatar = "notionists";
        Http.Fingir("api.dicebear.com/10.x", corpo, status);
        await Servico().Trocar();

        Assert.Equal("notionists", Pessoa.EstiloDoAvatar);
    }

    [Fact]
    public void A_semente_e_o_nome_sem_escapar_da_url_do_css()
    {
        EntrarComo();
        CriarPessoa("João d'Ávila');}", "joao@exemplo.com");

        Get("/pessoas").AssertOk().AssertSee("&amp;seed=Jo%C3%A3o%20d%27%C3%81vila%27%29%3B%7D')", false);
    }
}
