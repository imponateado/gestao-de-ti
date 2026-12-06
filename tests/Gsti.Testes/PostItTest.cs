using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class PostItTest : TesteBase
{
    [Fact]
    public void Cada_pessoa_ve_e_mexe_so_nos_proprios_post_its()
    {
        var bia = CriarPessoa("Bia", "bia@exemplo.com");
        Banco.PostIts.Add(new PostIt { PessoaId = bia.Id, Texto = "Senha do cofre" });
        Banco.SaveChanges();
        var alheio = Banco.PostIts.Single();

        EntrarComo();
        Post("/anotacoes", new { texto = "Ligar para o fornecedor", cor = "rosa" }).AssertRedirect("/anotacoes");
        var meu = Banco.PostIts.Single(p => p.Texto == "Ligar para o fornecedor");
        Assert.Equal("rosa", meu.Cor);

        Get("/anotacoes").AssertOk().AssertSee("Ligar para o fornecedor").AssertDontSee("Senha do cofre")
            .AssertSee("<a href=\"/anotacoes\" title=\"Anotações\" aria-current=\"page\">", false);
        Put($"/anotacoes/{alheio.Id}", new { texto = "Mexi" }).AssertNotFound();
        Delete($"/anotacoes/{alheio.Id}").AssertNotFound();

        Put($"/anotacoes/{meu.Id}", new { texto = "Ligado", cor = "verde" }).AssertSessionHasNoErrors();
        Delete($"/anotacoes/{meu.Id}").AssertRedirect("/anotacoes");
        Assert.False(Banco.PostIts.Any(p => p.Id == meu.Id));
        Assert.NotNull(Banco.PostIts.IgnoreQueryFilters().Single(p => p.Id == meu.Id).DeletedAt);
    }

    [Fact]
    public void Texto_obrigatorio_e_cor_da_lista()
    {
        EntrarComo();
        Post("/anotacoes", new { texto = "", cor = "roxo" }).AssertSessionHasErrors("texto", "cor");
    }

    [Fact]
    public void Cinco_cores_padrao_ou_outra_em_rgb()
    {
        EntrarComo();
        Post("/anotacoes", new { texto = "Laranja", cor = "laranja" }).AssertSessionHasNoErrors();
        Post("/anotacoes", new { texto = "Minha cor", cor = "outro", cor_rgb = "#12AB34" }).AssertSessionHasNoErrors();
        Assert.Equal(["laranja", "#12ab34"], Banco.PostIts.OrderBy(p => p.Id).Select(p => p.Cor));

        // A cor de "Outro" pinta o papel e volta como "outro" no modal de edição.
        Get("/anotacoes").AssertOk().AssertSee("<input type=\"radio\" name=\"cor\" value=\"outro\">Outro…", false)
            .AssertSee("data-cor=\"#12ab34\" data-cor-livre style=\"--papel: #12ab34\"", false)
            .AssertSee("&quot;cor&quot;:&quot;outro&quot;,&quot;cor_rgb&quot;:&quot;#12ab34&quot;", false);

        Post("/anotacoes", new { texto = "Sem rgb", cor = "outro" }).AssertSessionHasErrors("cor_rgb");
        Post("/anotacoes", new { texto = "Rgb torto", cor = "outro", cor_rgb = "red;}" }).AssertSessionHasErrors("cor_rgb");
        Post("/anotacoes", new { texto = "Rgb direto", cor = "#000000" }).AssertSessionHasErrors("cor");
        Assert.Equal(2, Banco.PostIts.Count());
    }

    [Fact]
    public void Sem_a_permissao_nao_entra()
    {
        Banco.Papeis.Add(new Papel { Nome = "Sem mural", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        EntrarComo("Caio", "caio@exemplo.com", "Sem mural", admin: false);

        Get("/anotacoes").AssertForbidden();
        Get("/inicio").AssertDontSee("href=\"/anotacoes\"", false);
    }
}
