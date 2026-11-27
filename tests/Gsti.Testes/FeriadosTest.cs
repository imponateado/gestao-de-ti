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
}
