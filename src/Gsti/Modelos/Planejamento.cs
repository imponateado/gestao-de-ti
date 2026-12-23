namespace Gsti.Modelos;

/// <summary>Período em que alguém não está (férias, folga, viagem…), cadastrado por início e quantidade de dias.</summary>
public class Ausencia : Registro, IExclusaoLogica
{
    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public DateOnly Inicio { get; set; }
    public int Dias { get; set; }
    public string? Observacao { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    /// <summary>Último dia da ausência (inclusive).</summary>
    public DateOnly Fim() => Inicio.AddDays(Dias - 1);
}

/// <summary>
/// Um bloco do planner semanal de uma pessoa. Repetido, é uma série só: Data é a primeira ocorrência,
/// não tem fim, e mover/editar/excluir vale para a série; concluir é por ocorrência (ConcluidoEm).
/// </summary>
public class BlocoDoPlanner : Registro, IExclusaoLogica
{
    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public string Titulo { get; set; } = "";
    public string? Observacao { get; set; }
    public DateOnly Data { get; set; }
    public TimeOnly? Hora { get; set; }
    public int DuracaoMinutos { get; set; }
    public bool RepetirSemanalmente { get; set; }
    /// <summary>Dias ("yyyy-MM-dd") em que a ocorrência foi feita.</summary>
    public List<string> ConcluidoEm { get; set; } = [];
    public int? TarefaId { get; set; }
    public Tarefa? Tarefa { get; set; }
    /// <summary>null = não avisa; senão o bloco tem um Lembrete que toca esses minutos antes da hora (Banco.AjustarLembreteDoBloco).</summary>
    public int? AvisarMinutosAntes { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public bool OcorreEm(DateOnly dia) => RepetirSemanalmente ? dia >= Data && (dia.DayNumber - Data.DayNumber) % 7 == 0 : dia == Data;

    public bool ConcluidoNo(DateOnly dia) => ConcluidoEm.Contains(Dia(dia));

    public static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Lembrete pessoal com alarme. É uma série só: Quando é a primeira ocorrência, e dispensar grava em TocadoAte a
/// última ocorrência feita (sem tabela de toques); adiar grava só AdiadoAte, sem mudar o horário da série.
/// </summary>
public class Lembrete : Registro, IExclusaoLogica
{
    public static readonly Dictionary<string, string> Repeticoes = new()
    {
        ["nunca"] = "Não repete", ["diario"] = "Todo dia", ["dias_uteis"] = "Dias úteis", ["semanal"] = "Toda semana",
    };

    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public string Titulo { get; set; } = "";
    public string? Conteudo { get; set; }
    public DateTime Quando { get; set; }
    public string Repetir { get; set; } = "nunca";
    public DateTime? TocadoAte { get; set; }
    public DateTime? AdiadoAte { get; set; }
    /// <summary>O bloco do planner que este lembrete acompanha: mudar o bloco refaz o lembrete.</summary>
    public int? BlocoDoPlannerId { get; set; }
    public BlocoDoPlanner? BlocoDoPlanner { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    /// <summary>A primeira ocorrência a partir de Quando que vem depois de TocadoAte; null se a série acabou (não repete e já tocou).</summary>
    public DateTime? Proxima()
    {
        var ocorrencia = Repetir == "dias_uteis" ? PularFimDeSemana(Quando) : Quando;
        while (TocadoAte is { } tocado && ocorrencia <= tocado)
        {
            if (!Repeticoes.ContainsKey(Repetir) || Repetir == "nunca")
            {
                return null;
            }
            ocorrencia = Repetir switch
            {
                "semanal" => ocorrencia.AddDays(7),
                "dias_uteis" => PularFimDeSemana(ocorrencia.AddDays(1)),
                _ => ocorrencia.AddDays(1),
            };
        }

        return ocorrencia;
    }

    /// <summary>Quando o alarme toca: o adiamento, se houver, senão a próxima ocorrência.</summary>
    public DateTime? TocaEm() => AdiadoAte ?? Proxima();

    private static DateTime PularFimDeSemana(DateTime dia) =>
        dia.DayOfWeek switch { DayOfWeek.Saturday => dia.AddDays(2), DayOfWeek.Sunday => dia.AddDays(1), _ => dia };
}

/// <summary>Uma anotação solta do mural de anotações. Cada pessoa vê e mexe só nos próprios.</summary>
public class PostIt : Registro, IExclusaoLogica
{
    /// <summary>As cores de post-it de sempre. Fora delas, a pessoa escolhe "Outro" e a cor fica gravada como #rrggbb.</summary>
    public static readonly Dictionary<string, string> Cores = new()
    {
        ["amarelo"] = "Amarelo", ["rosa"] = "Rosa", ["verde"] = "Verde", ["azul"] = "Azul", ["laranja"] = "Laranja",
    };

    public const string FormatoDaCor = "^#[0-9a-f]{6}$";

    /// <summary>Uma cor escolhida em "Outro" (#rrggbb), e não uma das Cores.</summary>
    public bool CorPersonalizada() => System.Text.RegularExpressions.Regex.IsMatch(Cor, FormatoDaCor);

    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public string Texto { get; set; } = "";
    public string Cor { get; set; } = "amarelo";
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }
}
