using Gsti.Modelos;

namespace Gsti.Testes;

public class FeriadosTest
{
    [Fact]
    public void Feriados_de_2026()
    {
        Assert.Equal("Dia Nacional de Zumbi e da Consciência Negra", Feriados.Em(new(2026, 11, 20)));
        Assert.Equal("Carnaval", Feriados.Em(new(2026, 2, 17)));
        Assert.Equal("Sexta-feira Santa", Feriados.Em(new(2026, 4, 3)));
        Assert.Equal("Corpus Christi", Feriados.Em(new(2026, 6, 4)));
        Assert.Null(Feriados.Em(new(2026, 11, 19)));
        Assert.Equal(12, Feriados.DoAno(2026).Count);
    }

    // Sexta-feira Santa = Páscoa - 2. Páscoa bem cedo (2008), bem tarde (2038) e num ano de século que não é bissexto (2100).
    [Theory]
    [InlineData(2008, 3, 21)]
    [InlineData(2019, 4, 19)]
    [InlineData(2025, 4, 18)]
    [InlineData(2038, 4, 23)]
    [InlineData(2100, 3, 26)]
    public void Pascoa_de_outros_anos(int ano, int mes, int dia) =>
        Assert.Equal("Sexta-feira Santa", Feriados.Em(new(ano, mes, dia)));
}
