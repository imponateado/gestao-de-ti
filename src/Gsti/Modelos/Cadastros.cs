using System.Text.RegularExpressions;
using System.Globalization;
using Gsti.Infra;

namespace Gsti.Modelos;

/// <summary>Time de pessoas (aba Times). Uma pessoa pode estar em vários.</summary>
public class Time : Registro, IExclusaoLogica
{
    public string Nome { get; set; } = "";
    public List<Pessoa> Pessoas { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }
}

/// <summary>Projeto (aba Projetos). Uma pessoa pode estar em vários; uma tarefa pertence a no máximo um.</summary>
public class Projeto : Registro, IExclusaoLogica
{
    public string Nome { get; set; } = "";
    public List<Pessoa> Pessoas { get; set; } = [];
    public List<Tarefa> Tarefas { get; set; } = [];
    public List<Quadro> Quadros { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }
}

/// <summary>
/// Quadro de um projeto: um nome, as colunas e as tarefas dele (tarefas.quadro_id). Cada coluna é livre (título e ordem)
/// e "conta como" um dos status fixos, que Concluída, atraso, sprint e relatórios usam.
/// </summary>
public class Quadro : Registro, IExclusaoLogica
{
    public int ProjetoId { get; set; }
    public Projeto? Projeto { get; set; }
    public string Nome { get; set; } = "";
    public List<Coluna> Colunas { get; set; } = [];
    /// <summary>O que vem depois do "+" no endereço de e-mail do quadro (voce+token@...); null = sem endereço.</summary>
    public string? TokenDeEmail { get; set; }
    /// <summary>Em que status (coluna) nasce a tarefa que chega pelo endereço do quadro.</summary>
    public string StatusDoEmail { get; set; } = "A fazer";
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    /// <param name="status">Os status que viram coluna, na ordem; null = os seis.</param>
    public static Quadro Novo(int projetoId, string nome, IEnumerable<string>? status = null) => new()
    {
        ProjetoId = projetoId, Nome = nome,
        Colunas = (status ?? Tarefa.StatusPossiveis).Select((s, i) => new Coluna { Titulo = s, Status = s, Ordem = i }).ToList(),
    };

    /// <summary>Onde a tarefa aparece: a coluna dela; sem (ou de outro quadro), a primeira do status dela; senão a primeira.</summary>
    public Coluna? ColunaDe(Tarefa tarefa)
    {
        var colunas = Colunas.OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToList();
        return colunas.FirstOrDefault(c => c.Id == tarefa.ColunaId) ?? colunas.FirstOrDefault(c => c.Status == tarefa.Status) ?? colunas.FirstOrDefault();
    }

    /// <summary>O endereço do quadro numa caixa conectada: o "+" chega na mesma caixa (Gmail e Outlook), que o sistema já lê.</summary>
    public string? Endereco(string? caixa) =>
        TokenDeEmail is null || caixa?.Split('@') is not [var local, var dominio] ? null : $"{local.Split('+')[0]}+{TokenDeEmail}@{dominio}";

    private static readonly Regex Atalho = new(@"(?<=^|\s)([#@])([\p{L}\p{N}._-]+)");

    /// <summary>"Erro no login #portal @ana" → título sem os atalhos, as #tags e os @apelidos (o que vem antes do @ no e-mail da pessoa).
    /// Só os que existem saem do título; o resto fica como estava.</summary>
    public static (string Titulo, List<string> Tags, List<string> Apelidos) LerAtalhos(string assunto, ICollection<string> tags, ICollection<string> apelidos)
    {
        var achadas = new List<string>();
        var pessoas = new List<string>();
        var titulo = Atalho.Replace(assunto, m =>
        {
            var nome = m.Groups[2].Value;
            var (lista, achados) = m.Groups[1].Value == "#" ? (tags, achadas) : (apelidos, pessoas);
            if (lista.FirstOrDefault(t => string.Equals(t, nome, StringComparison.OrdinalIgnoreCase)) is not { } existente) return m.Value;
            achados.Add(existente);
            return "";
        });
        return (Regex.Replace(titulo, @"\s+", " ").Trim(), achadas.Distinct().ToList(), pessoas);
    }
}

/// <summary>Coluna de um quadro: título livre, ordem e o status fixo que as tarefas nela têm ("conta como").</summary>
public class Coluna : Registro, IExclusaoLogica
{
    public int QuadroId { get; set; }
    public Quadro? Quadro { get; set; }
    public string Titulo { get; set; } = "";
    public string Status { get; set; } = "";
    public int Ordem { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }
}

/// <summary>Classificação de triagem: um título e uma cor. Na lista de tarefas aparece só a cor.</summary>
public class Triagem : Registro, IExclusaoLogica
{
    public string Titulo { get; set; } = "";
    public string Cor { get; set; } = "";
    /// <summary>Sem efeito: a matriz de Eisenhower usa só tarefas.urgente/importante. A coluna fica pelo esquema do Laravel.</summary>
    public bool Urgente { get; set; }
    public List<Tarefa> Tarefas { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }
}

/// <summary>Sprint: um período de trabalho com início, fim e, opcionalmente, um objetivo.</summary>
public class Sprint : Registro, IExclusaoLogica
{
    public string Nome { get; set; } = "";
    public string? Objetivo { get; set; }
    public DateOnly Inicio { get; set; }
    public DateOnly Fim { get; set; }
    public List<Tarefa> Tarefas { get; set; } = [];
    public List<PlanoDaSprint> Planos { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    /// <summary>Planejada, Em andamento ou Encerrada: sai das datas e é calculada na hora.</summary>
    public string Situacao() => Relogio.Hoje < Inicio ? "Planejada" : Relogio.Hoje > Fim ? "Encerrada" : "Em andamento";

    /// <summary>Período para listas e seleções: "03/11 a 14/11/2026".</summary>
    public string Periodo() => Inicio.ToString(Inicio.Year == Fim.Year ? "dd/MM" : "dd/MM/yyyy", CultureInfo.InvariantCulture)
        + " a " + Fim.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}

/// <summary>Uma tarefa de uma pessoa na Sprint semanal. Só da sprint (a tela de apresentação), não é uma tarefa do Kanban.</summary>
public class PlanoDaSprint : Registro, IExclusaoLogica
{
    public int SprintId { get; set; }
    public Sprint? Sprint { get; set; }
    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public string Texto { get; set; } = "";
    /// <summary>Os status prontos do item; qualquer outro texto é um status escrito à mão ("Outro…").</summary>
    public static readonly string[] Status = ["Parado", "Pausado", "Em andamento", "Feito"];

    /// <summary>Item da checklist da pessoa na sprint: um dos Status ou um texto livre.</summary>
    public string Situacao { get; set; } = "Parado";

    public bool Feito => Situacao == "Feito";
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }
}

/// <summary>
/// Regra de trabalho (aba Diretrizes). Sem projeto vale para todas as tarefas; com projetos, só para as
/// tarefas deles. Aparece no topo da conversa da tarefa.
/// </summary>
public class Diretriz : Registro, IExclusaoLogica
{
    public string Titulo { get; set; } = "";
    public string? Descricao { get; set; }

    /// <summary>Carregue com IgnoreQueryFilters: a diretriz de um projeto excluído não pode virar "para todos".</summary>
    public List<Projeto> Projetos { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public string? Html() => Mensagem.ParaHtml(Descricao ?? "", "markdown");
}

/// <summary>Página da aba Wiki: o que a equipe precisa saber, em Markdown. Título único entre as não excluídas.</summary>
public class PaginaWiki : Registro, IExclusaoLogica
{
    public string Titulo { get; set; } = "";
    public string? Conteudo { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public string? Html() => Mensagem.ParaHtml(Conteudo ?? "", "markdown");
}

/// <summary>
/// Aparência criada por uma pessoa: um nome e duas cores (fundo e texto). Qualquer pessoa pode usar;
/// só quem criou ou quem tem aparencias.moderar altera.
/// </summary>
public class Aparencia : Registro, IExclusaoLogica
{
    /// <summary>Só uma trava contra cores quase iguais, que deixariam a tela em branco.</summary>
    public const double ContrasteMinimo = 1.5;

    public string Nome { get; set; } = "";
    public string CorFundo { get; set; } = "";
    public string CorTexto { get; set; } = "";
    public int? PessoaId { get; set; }
    public Pessoa? Autor { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public bool PodeSerAlteradaPor(Pessoa pessoa) => PessoaId == pessoa.Id || pessoa.TemPermissao("aparencias.moderar");

    /// <summary>As duas cores como variáveis de CSS, para o &lt;html&gt; ou para um cartão de amostra.</summary>
    public string Estilo() => $"--cor-fundo: {CorFundo}; --cor-texto: {CorTexto}; color-scheme: {(Clara() ? "light" : "dark")};";

    public bool Clara() => Luminancia(CorFundo) > 0.4;

    /// <summary>Contraste entre duas cores #rrggbb, de 1 (iguais) a 21 (preto e branco), pela fórmula da WCAG.</summary>
    public static double Contraste(string corA, string corB)
    {
        var (a, b) = (Luminancia(corA), Luminancia(corB));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminancia(string cor)
    {
        var hex = cor.TrimStart('#');
        double Canal(int i)
        {
            var valor = Convert.ToInt32(hex.Substring(i * 2, 2), 16) / 255d;
            return valor <= 0.03928 ? valor / 12.92 : Math.Pow((valor + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(0) + 0.7152 * Canal(1) + 0.0722 * Canal(2);
    }
}

/// <summary>Passkey (credencial WebAuthn), na tabela do pacote laravel/passkeys e no mesmo formato.</summary>
public class Passkey : Registro
{
    public int UserId { get; set; }
    public string Name { get; set; } = "";
    public string CredentialId { get; set; } = "";

    /// <summary>JSON no formato do web-auth/webauthn-lib (publicKeyCredentialId, credentialPublicKey, counter...).</summary>
    public string Credential { get; set; } = "{}";
    public DateTime? LastUsedAt { get; set; }
}
