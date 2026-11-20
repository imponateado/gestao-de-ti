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

    // Meeus/Jones/Butcher
    static DateOnly Pascoa(int y){int a=y%19,b=y/100,c=y%100,d=b/4,e=b%4,f=(b+8)/25,g=(b-f+1)/3,h=(19*a+b-d-g+15)%30,i=c/4,k=c%4,l=(32+2*e+2*i-h-k)%7,m=(a+11*h+22*l)/451,mes=(h+l-7*m+114)/31,dia=(h+l-7*m+114)%31+1;return new(y,mes,dia);}
}
