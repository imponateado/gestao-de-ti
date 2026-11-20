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
