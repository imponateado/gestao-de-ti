namespace Gsti.Modelos;

/// <summary>Feriados nacionais do Brasil, calculados (os móveis saem da Páscoa).</summary>
public static class Feriados
{
    public static string? Em(DateOnly dia) => DoAno(dia.Year).Where(f => f.Dia == dia).Select(f => f.Nome).FirstOrDefault();

    public static IReadOnlyList<(DateOnly Dia, string Nome)> DoAno(int ano)
    {
        var pascoa = Pascoa(ano);
        return [
            (new(ano, 1, 1), "Confraternização Universal"),
            (pascoa.AddDays(-47), "Carnaval"),
            (pascoa.AddDays(-2), "Sexta-feira Santa"),
            (new(ano, 4, 21), "Tiradentes"),
            (new(ano, 5, 1), "Dia do Trabalho"),
            (pascoa.AddDays(60), "Corpus Christi"),
            (new(ano, 9, 7), "Independência do Brasil"),
            (new(ano, 10, 12), "Nossa Senhora Aparecida"),
            (new(ano, 11, 2), "Finados"),
            (new(ano, 11, 15), "Proclamação da República"),
            (new(ano, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra"),
            (new(ano, 12, 25), "Natal"),
        ];
    }

    /// <summary>
    /// Domingo de Páscoa no calendário gregoriano, pelo algoritmo de Meeus/Jones/Butcher: o primeiro domingo depois da
    /// lua cheia que vem depois de 21 de março. As letras são as da fórmula publicada, para dar para conferir.
    /// </summary>
    static DateOnly Pascoa(int ano)
    {
        int a = ano % 19;                              // ano no ciclo de 19 anos da lua
        int b = ano / 100, c = ano % 100;              // século e ano dentro do século
        int d = b / 4, e = b % 4;                      // correção dos anos de século que não são bissextos
        int f = (b + 8) / 25;
        int g = (b - f + 1) / 3;                       // correção da órbita da lua
        int h = (19 * a + b - d - g + 15) % 30;        // dias de 21 de março até a lua cheia
        int i = c / 4, k = c % 4;
        int l = (32 + 2 * e + 2 * i - h - k) % 7;      // dias da lua cheia até o domingo
        int m = (a + 11 * h + 22 * l) / 451;           // ajuste dos poucos anos em que a conta passaria de 25 de abril
        int mes = (h + l - 7 * m + 114) / 31;
        int dia = (h + l - 7 * m + 114) % 31 + 1;
        return new(ano, mes, dia);
    }
}
