namespace Gsti.Modelos;

/// <summary>Período em que alguém não está (férias, folga, viagem…), cadastrado por início e quantidade de dias.</summary>
public class Ausencia : Registro, IExclusaoLogica
{
    public static readonly string[] Tipos = ["Férias", "Folga", "Viagem", "Licença", "Outro"];

    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public string Tipo { get; set; } = "";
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
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public bool OcorreEm(DateOnly dia) => RepetirSemanalmente ? dia >= Data && (dia.DayNumber - Data.DayNumber) % 7 == 0 : dia == Data;

    public bool ConcluidoNo(DateOnly dia) => ConcluidoEm.Contains(Dia(dia));

    public static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
