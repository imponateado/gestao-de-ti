using Microsoft.EntityFrameworkCore;
using Gsti.Modelos;

namespace Gsti.Testes;

public class AusenciaTest : TesteBase
{
    private Ausencia Criar(Pessoa pessoa, string inicio, int dias)
    {
        var ausencia = new Ausencia { PessoaId = pessoa.Id, Inicio = DateOnly.Parse(inicio), Dias = dias };
        Banco.Ausencias.Add(ausencia);
        Banco.SaveChanges();
        return ausencia;
    }

    [Fact]
    public void Cadastra_por_quantidade_de_dias()
    {
        var eu = EntrarComo();

        Post("/ausencias", new { pessoa_id = eu.Id, inicio = "16/11/2026", dias = 15 }).AssertSessionHasNoErrors();

        var ausencia = Banco.Ausencias.Single();
        Assert.Equal(new DateOnly(2026, 11, 30), ausencia.Fim());
        Get("/ausencias").AssertOk().AssertSee("16/11/2026 a 30/11/2026");
    }

    [Fact]
    public void Editar_com_observacao_vazia_apaga_a_observacao()
    {
        var eu = EntrarComo();
        var ausencia = Criar(eu, "2026-11-16", 5);
        Banco.Ausencias.Single().Observacao = "Praia";
        Banco.SaveChanges();

        Put($"/ausencias/{ausencia.Id}", new { pessoa_id = eu.Id, inicio = "16/11/2026", dias = 5, observacao = "" }).AssertSessionHasNoErrors();

        Assert.Null(Banco.Ausencias.AsNoTracking().Single().Observacao);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("367")]
    [InlineData("x")]
    public void Dias_entre_1_e_366(string dias)
    {
        var eu = EntrarComo();

        Post("/ausencias", new { pessoa_id = eu.Id, inicio = "16/11/2026", dias }).AssertSessionHasErrors("dias");
        Assert.Empty(Banco.Ausencias);
    }

    [Fact]
    public void Pessoa_precisa_ser_valida_e_nao_ha_mais_tipo()
    {
        EntrarComo();

        Post("/ausencias", new { pessoa_id = 999, inicio = "16/11/2026", dias = 3 }).AssertSessionHasErrors("pessoa_id");
        Get("/ausencias").AssertOk().AssertDontSee("name=\"tipo\"", false).AssertDontSee("Férias");
    }

    [Fact]
    public void Banco_antigo_perde_a_coluna_tipo()
    {
        var eu = EntrarComo();
        Banco.Database.ExecuteSqlRaw("alter table ausencias add column tipo text not null default 'Férias'");

        Banco.CriarSeNaoExistir();

        Assert.False(Banco.TemColuna("ausencias", "tipo"));
        Post("/ausencias", new { pessoa_id = eu.Id, inicio = "16/11/2026", dias = 3 }).AssertSessionHasNoErrors();
        Assert.Single(Banco.Ausencias);
    }

    [Fact]
    public void Ausencias_entre_pega_as_que_cobrem_a_semana()
    {
        var eu = EntrarComo();
        Criar(eu, "2026-11-10", 10);
        Criar(eu, "2026-11-01", 5);

        var achadas = Banco.AusenciasEntre(new(2026, 11, 16), new(2026, 11, 22));

        Assert.Single(achadas);
        Assert.Equal(new DateOnly(2026, 11, 10), achadas[0].Inicio);
        Assert.NotNull(achadas[0].Pessoa);
    }

    [Fact]
    public void So_administradores_cadastram_e_a_pessoa_ve_as_suas_no_planner()
    {
        var ana = EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        var ausencia = Criar(ana, "2026-11-16", 3);
        Get("/ausencias").AssertForbidden();
        Post("/ausencias", new { pessoa_id = ana.Id, inicio = "16/11/2026", dias = 3 }).AssertForbidden();
        Put($"/ausencias/{ausencia.Id}", new { pessoa_id = ana.Id, inicio = "16/11/2026", dias = 5 }).AssertForbidden();
        Delete($"/ausencias/{ausencia.Id}").AssertForbidden();
        // A própria ausência continua no planner dela.
        Get("/planner?semana=2026-11-16").AssertOk().AssertSee("<p class=\"planner-etiqueta ausencia\">Ausente</p>", false);
        Assert.DoesNotContain(Banco.Papeis.AsNoTracking().ToList(), p => p.Permissoes!.Any(c => c.StartsWith("ausencias.")));

        Sair();
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        Get("/ausencias").AssertForbidden();
    }

    [Fact]
    public void Excluir_e_logico()
    {
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        EntrarComo();
        var ausencia = Criar(ana, "2026-11-16", 3);
        Delete($"/ausencias/{ausencia.Id}").AssertRedirect();

        Get("/ausencias").AssertOk().AssertDontSee("16/11/2026 a 18/11/2026");
        Assert.NotNull(Banco.Ausencias.IgnoreQueryFilters().Single().DeletedAt);
    }
}
