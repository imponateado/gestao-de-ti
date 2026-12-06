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
    public void Sem_a_permissao_nao_entra()
    {
        Banco.Papeis.Add(new Papel { Nome = "Sem mural", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        EntrarComo("Caio", "caio@exemplo.com", "Sem mural", admin: false);

        Get("/anotacoes").AssertForbidden();
        Get("/inicio").AssertDontSee("href=\"/anotacoes\"", false);
    }
}
