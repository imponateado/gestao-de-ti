using Gsti.Modelos;

namespace Gsti.Testes;

public class TemaTest : TesteBase
{
    /// <summary>Depois do login o Banco do teste é outro: altera a pessoa buscando-a de novo.</summary>
    private void Ajustar(Pessoa eu, Action<Pessoa> mudar)
    {
        var pessoa = Banco.Pessoas.Find(eu.Id)!;
        mudar(pessoa);
        Banco.SaveChanges();
    }

    private static string Raiz(Resposta resposta) => resposta.Corpo[..resposta.Corpo.IndexOf("<head")];

    [Fact]
    public void Tema_escolhido_vence_a_paleta()
    {
        var eu = EntrarComo();
        Ajustar(eu, p => { p.Paleta = "preto-branco"; p.TemaEscolhido = "escuro"; });

        Assert.Contains("data-tema=\"escuro\"", Raiz(Get("/kanban?visao=tabela").AssertOk()));
    }

    [Fact]
    public void Trocar_tema_nao_apaga_outras_escolhas()
    {
        var eu = EntrarComo();
        Ajustar(eu, p => { p.Estilo = "classico"; p.Paleta = "verde-preto"; });

        PutJson("/configuracoes/aparencia", new { tema = "claro" }).AssertOk().AssertJsonPath("tema", "claro");

        var pessoa = Banco.Pessoas.Find(eu.Id)!;
        Assert.Equal("claro", pessoa.TemaEscolhido);
        Assert.Equal("classico", pessoa.Estilo);
        Assert.Equal("verde-preto", pessoa.Paleta);
    }

    [Fact]
    public void Tema_invalido_e_erro()
    {
        EntrarComo();
        Put("/configuracoes/aparencia", new { tema = "azul" }).AssertSessionHasErrors("tema");
    }

    [Fact]
    public void Botao_diz_para_onde_vai()
    {
        var eu = EntrarComo();
        Ajustar(eu, p => p.TemaEscolhido = "claro");

        Get("/kanban?visao=tabela").AssertSee("id=\"tema\"", false).AssertSee("aria-label=\"Mudar para o tema escuro\"", false);

        Ajustar(eu, p => p.TemaEscolhido = "escuro");
        Get("/kanban?visao=tabela").AssertSee("aria-label=\"Mudar para o tema claro\"", false);
    }

    [Fact]
    public void Visitante_ve_o_botao()
    {
        Get("/entrar").AssertOk().AssertSee("id=\"tema\"", false);
    }

    [Fact]
    public void Automatica_devolve_o_tema_ao_sistema()
    {
        var eu = EntrarComo();
        Ajustar(eu, p => p.TemaEscolhido = "escuro");

        Put("/configuracoes/aparencia", new { paleta = "" }).AssertRedirect("/configuracoes/aparencia");

        Assert.Null(Banco.Pessoas.Find(eu.Id)!.TemaEscolhido);
        Assert.DoesNotContain("data-tema=", Raiz(Get("/kanban?visao=tabela").AssertOk()));
    }
}
