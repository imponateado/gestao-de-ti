using System.Text;

namespace Gsti.Testes;

public class LogoTest : TesteBase
{
    private static readonly byte[] Png = Encoding.Latin1.GetBytes("\x89PNG\r\n\x1a\nlogo");

    private Resposta Salvar(byte[] imagem) => PostMultipart("/configuracoes/logo", new { _method = "PUT" }, [("logo", "logo.png", imagem)]);

    [Fact]
    public void Logo_toma_o_lugar_do_titulo_ate_ser_excluida()
    {
        Get("/entrar").AssertSee("class=\"marca\"", false).AssertDontSee("class=\"logo\"", false);
        Get("/configuracoes/logo/imagem").AssertNotFound();

        EntrarComo();
        Salvar(Png).AssertRedirect("/configuracoes/logo");
        Get("/configuracoes/logo").AssertOk().AssertSee("class=\"logo\"", false).AssertDontSee("class=\"marca\"", false).AssertSee("Excluir logo");

        // A tela de entrada também mostra, sem login.
        Post("/sair");
        Get("/entrar").AssertSee("class=\"logo\"", false);
        var imagem = Get("/configuracoes/logo/imagem").AssertOk().AssertHeader("Content-Type", "image/png");
        Assert.Equal(Png, imagem.Http.Content.ReadAsByteArrayAsync().Result);

        EntrarComo(email: "outro@teste.com");
        Delete("/configuracoes/logo").AssertRedirect("/configuracoes/logo");
        Get("/configuracoes/logo").AssertSee("class=\"marca\"", false).AssertDontSee("Excluir logo");
    }

    [Fact]
    public void Recusa_o_que_nao_e_imagem_ou_e_grande_demais_e_mantem_a_atual()
    {
        EntrarComo();
        Salvar(Png).AssertRedirect();
        Salvar("<svg xmlns='http://www.w3.org/2000/svg'><script/></svg>"u8.ToArray()).AssertJsonValidationErrors("logo");
        Salvar([.. Png, .. new byte[1024 * 1024]]).AssertJsonValidationErrors("logo");
        Put("/configuracoes/logo").AssertSessionHasErrors("logo");
        Assert.Equal(Png, File.ReadAllBytes(Path.Combine(Disco, "logo")));
    }

    [Fact]
    public void So_administradores_trocam_a_logo()
    {
        EntrarComo(admin: false);
        Get("/configuracoes/aparencia").AssertDontSee("href=\"/configuracoes/logo\"", false);
        Get("/configuracoes/logo").AssertForbidden();
        Salvar(Png).AssertForbidden();
        Delete("/configuracoes/logo").AssertForbidden();
    }
}
