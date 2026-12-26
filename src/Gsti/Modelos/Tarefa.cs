using System.Linq.Expressions;
using Ganss.Xss;
using Gsti.Infra;
using Markdig;

namespace Gsti.Modelos;

public class Tarefa : Registro, IExclusaoLogica
{
    public static readonly string[] StatusPossiveis = ["Backlog", "A fazer", "Em andamento", "Em revisão", "Pausada", "Concluída"];

    /// <summary>Ordem em que os status aparecem na lista: o que está sendo feito primeiro, o que acabou por último.</summary>
    public static readonly string[] OrdemNaLista = ["Em andamento", "Em revisão", "A fazer", "Backlog", "Pausada", "Concluída"];

    /// <summary>A triagem é fixa no código, como os status: a tarefa guarda só o nome (tarefas.triagem), e ele decide o
    /// quadrante da matriz de Eisenhower. Tarefa sem triagem cai em Eliminar, como "Não urgente + Não importante".</summary>
    public static readonly NivelDeTriagem[] Triagens =
    [
        new("Urgente + Importante", "#d32f2f", Urgente: true, Importante: true),
        new("Não urgente + Importante", "#1976d2", Urgente: false, Importante: true),
        new("Urgente + Não importante", "#f9a825", Urgente: true, Importante: false),
        new("Não urgente + Não importante", "#388e3c", Urgente: false, Importante: false),
    ];

    /// <summary>Os nomes das triagens importantes, para o filtro "Só importantes" virar um "in" no SQL.</summary>
    public static readonly string[] TriagensImportantes = Triagens.Where(n => n.Importante).Select(n => n.Nome).ToArray();

    public const int MaximoDaDescricao = 2000;

    public string Titulo { get; set; } = "";
    /// <summary>Texto livre da tarefa (opcional), só dela: não entra na conversa.</summary>
    public string? Descricao { get; set; }
    public string Status { get; set; } = "A fazer";
    /// <summary>O nome de um dos níveis de Triagens, ou null (sem triagem).</summary>
    public string? Triagem { get; set; }
    public int? ResponsavelId { get; set; }
    public Pessoa? Responsavel { get; set; }
    /// <summary>Quem criou a tarefa; definido uma vez na criação e não muda depois.</summary>
    public int? CriadorId { get; set; }
    public Pessoa? Criador { get; set; }
    public DateOnly Abertura { get; set; }
    public DateOnly? Prazo { get; set; }
    public int? ProjetoId { get; set; }
    public Projeto? Projeto { get; set; }
    public int? SprintId { get; set; }
    public Sprint? Sprint { get; set; }
    /// <summary>O quadro do projeto em que a tarefa está e a coluna dele. Banco.SaveChanges mantém os dois coerentes
    /// com o projeto e o status (Banco.EncaixarNoQuadro).</summary>
    public int? QuadroId { get; set; }
    public int? ColunaId { get; set; }

    /// <summary>Etiquetas livres, digitadas no modal (coluna JSON). Comparadas sem diferenciar maiúsculas.</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>Itens da checklist (coluna JSON), na ordem: "[x] texto" feito, "[ ] texto" a fazer.</summary>
    public List<string> Checklist { get; set; } = [];

    public const string ItemFeito = "[x] ";
    public const string ItemAFazer = "[ ] ";

    public int ChecklistFeitos() => Checklist.Count(i => i.StartsWith(ItemFeito));

    /// <summary>"2 de 5 feitos" (null sem checklist): o card, o relatório e o registro de alteração.</summary>
    public string? ResumoDaChecklist() => Checklist.Count == 0 ? null : $"{ChecklistFeitos()} de {Checklist.Count} feitos";
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public List<Mensagem> Mensagens { get; set; } = [];

    /// <summary>As duas metades da relação (cada par fica uma vez só, com o id menor em tarefa_a_id). Leia com Relacionadas().</summary>
    public List<Tarefa> RelacionadasComoA { get; set; } = [];
    public List<Tarefa> RelacionadasComoB { get; set; } = [];

    /// <summary>Tarefas relacionadas a esta, nos dois sentidos, em ordem de número (as excluídas ficam de fora).</summary>
    public List<Tarefa> Relacionadas() => RelacionadasComoA.Concat(RelacionadasComoB).DistinctBy(t => t.Id).OrderBy(t => t.Id).ToList();

    /// <summary>
    /// Atrasada: o prazo já passou e a tarefa não foi concluída. O dia do prazo ainda conta como em dia.
    /// Calculado na hora, não guardado.
    /// </summary>
    public NivelDeTriagem? NivelDaTriagem() => Triagens.FirstOrDefault(n => n.Nome == Triagem);
    public bool Urgente() => NivelDaTriagem()?.Urgente == true;
    public bool Importante() => NivelDaTriagem()?.Importante == true;

    public bool Atrasada() => Prazo is not null && Status != "Concluída" && Prazo < Relogio.Hoje;


    public string Numero() => Texto.Numero(Id);
}

/// <summary>Um nível de triagem: o nome, a cor do quadradinho no card e o quadrante de Eisenhower em que a tarefa cai.</summary>
public record NivelDeTriagem(string Nome, string Cor, bool Urgente, bool Importante);

/// <summary>Uma linha de tarefas_relacionadas.</summary>
public class TarefaRelacionada : Registro
{
    public int TarefaAId { get; set; }
    public int TarefaBId { get; set; }
}

public class Mensagem : Registro
{
    public const string TipoMensagem = "mensagem";
    public const string TipoEvento = "evento";
    public const string TextoPuro = "texto";

    /// <summary>
    /// O evento de mudança de status ("Status: A fazer → Concluída"). Quem grava e quem procura (a coluna Concluída do
    /// Kanban, o relatório do dia, o Início) usam estes, para o texto não mudar só de um lado.
    /// </summary>
    public const string InicioDoEventoDeStatus = "Status: ";
    public const string Seta = " → ";
    public const string FimDoEventoDeConcluida = Seta + "Concluída";

    public static string EventoDeStatus(string antes, string depois) => InicioDoEventoDeStatus + antes + Seta + depois;

    /// <summary>É um evento "Status: … → Concluída". Expressão, para o EF traduzir para SQL.</summary>
    public static readonly Expression<Func<Mensagem, bool>> EventoDeConcluida =
        m => m.Tipo == TipoEvento && m.Texto.StartsWith(InicioDoEventoDeStatus) && m.Texto.EndsWith(FimDoEventoDeConcluida);

    /// <summary>Como o texto de uma mensagem é lido. E-mails e eventos são sempre texto puro.</summary>
    public static readonly OrderedDictionary<string, string> Formatos = new() { [TextoPuro] = "Texto puro", ["markdown"] = "Markdown", ["html"] = "HTML" };

    public int TarefaId { get; set; }
    public Tarefa? Tarefa { get; set; }
    public int? AutorId { get; set; }
    public Pessoa? Autor { get; set; }
    public string? AutorNome { get; set; }
    public string Tipo { get; set; } = TipoMensagem;
    public string Texto { get; set; } = "";
    public string Formato { get; set; } = TextoPuro;
    public string? Impressao { get; set; }
    public List<Anexo> Anexos { get; set; } = [];

    /// <summary>O texto em HTML já higienizado; null em texto puro.</summary>
    public string? Html() => ParaHtml(Texto, Formato);

    private static readonly MarkdownPipeline Markdown = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .UseSoftlineBreakAsHardlineBreak() // Enter no chat é quebra de linha também no Markdown.
        .Build();

    private static readonly HtmlSanitizer Higienizador = CriarHigienizador();

    /// <summary>Markdown ou HTML convertido e higienizado; null em texto puro. Também usado pelas diretrizes.</summary>
    public static string? ParaHtml(string texto, string? formato)
    {
        if (formato is not ("markdown" or "html"))
        {
            return null;
        }

        var html = formato == "markdown" ? Markdig.Markdown.ToHtml(texto, Markdown) : texto;
        return Higienizador.Sanitize(html);
    }

    /// <summary>Só passam marcações de formatação, sem scripts, estilos nem imagens; links só http, https e mailto.</summary>
    private static HtmlSanitizer CriarHigienizador()
    {
        var opcoes = new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "p", "br", "hr", "strong", "b", "em", "i", "u", "s", "del", "code", "pre", "blockquote", "ul", "ol", "li",
                "h1", "h2", "h3", "h4", "h5", "h6", "table", "thead", "tbody", "tr", "th", "td", "a",
            },
            AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href" },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto" },
            UriAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href" },
        };
        var higienizador = new HtmlSanitizer(opcoes);
        higienizador.PostProcessNode += (_, evento) =>
        {
            if (evento.Node is not AngleSharp.Dom.IElement elemento || elemento.LocalName != "a")
            {
                return;
            }

            // Link relativo não passa (o Symfony também recusa), e todo link abre fora, sem acesso a esta janela.
            var href = elemento.GetAttribute("href");
            if (href is not null && !System.Text.RegularExpressions.Regex.IsMatch(href, "^(https?|mailto):", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                elemento.RemoveAttribute("href");
            }
            elemento.SetAttribute("target", "_blank");
            elemento.SetAttribute("rel", "noopener noreferrer");
        };
        return higienizador;
    }
}

/// <summary>
/// Arquivo anexado a uma mensagem. Fica no disco privado (storage/app/private) e só sai pelo
/// AnexoController, para quem enxerga a tarefa.
/// </summary>
public class Anexo : Registro
{
    public const int MaximoPorMensagem = 5;

    /// <summary>Limite de cada arquivo, em MB (o Kestrel é configurado para aceitar 5 deles por envio).</summary>
    public const int MaximoEmMb = 10;

    /// <summary>Imagens que o navegador mostra direto no chat. SVG fica de fora: pode carregar script.</summary>
    public static readonly string[] Imagens = ["image/png", "image/jpeg", "image/gif", "image/webp"];

    public int MensagemId { get; set; }
    public Mensagem? Mensagem { get; set; }
    public string Nome { get; set; } = "";
    public string Caminho { get; set; } = "";
    public string Tipo { get; set; } = "";
    public long Tamanho { get; set; }
    public string? Impressao { get; set; }

    public bool EhImagem() => Imagens.Contains(Tipo);

    public static string PastaDaTarefa(int tarefaId) => $"anexos/{tarefaId}";

    public static int LimiteEmKb() => MaximoEmMb * 1024;

    public string TamanhoLegivel() => Infra.Texto.Tamanho(Tamanho);
}

/// <summary>
/// Alguém foi marcado (@apelido) numa mensagem da conversa de uma tarefa. Ser marcado também dá acesso à tarefa
/// (TarefasVisiveisPara); por isso a notificação não é excluída, só fica lida.
/// </summary>
public class Notificacao : Registro
{
    public int PessoaId { get; set; }
    public int TarefaId { get; set; }
    public Tarefa? Tarefa { get; set; }
    public int MensagemId { get; set; }
    public Mensagem? Mensagem { get; set; }
    public DateTime? LidaEm { get; set; }
}
