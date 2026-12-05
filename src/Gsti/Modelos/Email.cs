using System.Text.Json;
using System.Text.RegularExpressions;
using Gsti.Infra;

namespace Gsti.Modelos;

/// <summary>
/// Conta de e-mail que uma pessoa conectou (OAuth2), autorizando o sistema a receber e enviar e-mails
/// em nome dela. Não é forma de login: entra-se com passkey ou com e-mail e senha.
/// </summary>
public class Conexao : Registro
{
    /// <summary>Provedores oferecidos, na ordem em que aparecem na tela.</summary>
    public static readonly OrderedDictionary<string, string> Provedores = new() { ["google"] = "Google", ["microsoft"] = "Microsoft" };

    /// <summary>Permissões pedidas: identificar a conta, ler e enviar e-mails, e valer sem a pessoa presente.</summary>
    public static readonly Dictionary<string, string[]> Escopos = new()
    {
        ["google"] = ["openid", "profile", "email", "https://www.googleapis.com/auth/gmail.readonly", "https://www.googleapis.com/auth/gmail.send"],
        ["microsoft"] = ["openid", "profile", "email", "offline_access", "User.Read", "Mail.Read", "Mail.Send"],
    };

    /// <summary>O que cada provedor chama de permissão de ler e de enviar e-mail.</summary>
    private static readonly Dictionary<string, string[]> EscoposDeEmail = new()
    {
        ["google"] = ["gmail.readonly", "gmail.send"],
        ["microsoft"] = ["Mail.Read", "Mail.Send"],
    };

    public int PessoaId { get; set; }
    public Pessoa? Pessoa { get; set; }
    public string Provedor { get; set; } = "";
    public string IdExterno { get; set; } = "";
    public string? Nome { get; set; }
    public string? Email { get; set; }

    /// <summary>Cifrado no banco, no formato do Laravel (ver CifraLaravel).</summary>
    public string? Token { get; set; }
    public string? TokenDeRenovacao { get; set; }
    public DateTime? ExpiraEm { get; set; }
    public List<string>? EscoposConcedidos { get; set; } // coluna "escopos"
    public string? Pasta { get; set; }
    public string? PastaNome { get; set; }
    public bool ResponderPorEmail { get; set; }
    public string? Cursor { get; set; }
    public DateTime? BuscadoEm { get; set; }
    public string? ErroDeBusca { get; set; }
    public List<EmailRecebido> EmailsRecebidos { get; set; } = [];

    /// <summary>Só busca e-mails a conexão com permissão de leitura e com uma pasta escolhida.</summary>
    public bool BuscaEmails() => PodeUsarEmail() && !string.IsNullOrEmpty(Pasta);

    /// <summary>A pessoa pode desmarcar permissões na tela do provedor; sem as de e-mail a conexão não serve.</summary>
    public bool PodeUsarEmail()
    {
        var concedidos = string.Join(' ', EscoposConcedidos ?? []);
        return EscoposDeEmail.TryGetValue(Provedor, out var escopos) && escopos.All(concedidos.Contains);
    }
}

/// <summary>
/// E-mail trazido da caixa de uma pessoa (aba E-mails). Chega pendente e espera revisão: aprovado vira
/// tarefa, reprovado fica de fora. Resposta de conversa que já tem tarefa entra direto nela ("adicionado").
/// </summary>
public class EmailRecebido : Registro
{
    public const string Pendente = "pendente";
    public const string Aprovado = "aprovado";
    public const string Adicionado = "adicionado";
    public const string Reprovado = "reprovado";

    /// <summary>Como cada situação aparece na lista, na ordem das abas.</summary>
    public static readonly OrderedDictionary<string, string> Situacoes = new()
    {
        [Pendente] = "Pendente", [Aprovado] = "Aprovado", [Adicionado] = "Entrou na tarefa", [Reprovado] = "Reprovado",
    };

    /// <summary>Tamanho máximo do texto que um e-mail leva para a conversa da tarefa.</summary>
    public const int MaximoDeTexto = 5000;

    public const string TituloAPreencher = "A preencher";

    public int ConexaoId { get; set; }
    public Conexao? Conexao { get; set; }
    public string IdExterno { get; set; } = "";
    public string? ThreadId { get; set; }
    public string? MessageId { get; set; }
    public string Impressao { get; set; } = "";

    /// <summary>Texto JSON da coluna referencias, mapeado assim para dar para usar LIKE nas consultas.</summary>
    public string? ReferenciasJson { get; set; }
    public string? Assunto { get; set; }
    public string? De { get; set; }
    public string? DeEmail { get; set; }
    public string? Para { get; set; }
    public string? Cc { get; set; }
    public DateTime? RecebidoEm { get; set; }
    public string Corpo { get; set; } = "";
    public List<string>? Anexos { get; set; }
    public string Situacao { get; set; } = Pendente;
    public int? TarefaId { get; set; }
    public Tarefa? Tarefa { get; set; }
    public bool ConversaCompleta { get; set; }

    /// <summary>Impressões das mensagens a que esta responde.</summary>
    public List<string> Referencias
    {
        get => ReferenciasJson is null ? [] : JsonSerializer.Deserialize<List<string>>(ReferenciasJson) ?? [];
        set => ReferenciasJson = JsonSerializer.Serialize(value);
    }

    /// <summary>
    /// Impressão digital: sha256 do Message-ID, que é o mesmo em todas as caixas. Sem Message-ID (raro),
    /// sha256 do remetente, da data e do corpo (normalizado só nos espaços).
    /// </summary>
    public static string CalcularImpressao(string? messageId, string? deEmail, string? data, string corpo)
    {
        if (!string.IsNullOrWhiteSpace(messageId))
        {
            return ImpressaoDoId(messageId);
        }

        var normalizado = Regex.Replace(corpo.Trim(), @"\s+", " ");
        return Texto.Sha256("conteudo:" + (deEmail ?? "").ToLowerInvariant() + "\n" + data + "\n" + normalizado);
    }

    public static string ImpressaoDoId(string messageId) => Texto.Sha256("id:" + messageId.Trim('<', '>', ' ', '\t', '\r', '\n'));

    /// <summary>
    /// A que conversa o e-mail pertence: a conversa do provedor dentro da mesma caixa; sem ela, o e-mail sozinho.
    /// A aba Recebidos mostra uma linha por conversa, e aprovar uma conversa cria uma tarefa só.
    /// </summary>
    public string ChaveDaConversa() => !string.IsNullOrEmpty(ThreadId) ? $"{ConexaoId}|{ThreadId}" : $"email-{Id}";

    /// <summary>Título inicial do formulário: o assunto sem "RE:", "ENC:" e afins.</summary>
    public string TituloSugerido()
    {
        var assunto = Regex.Replace(Assunto ?? "", @"^\s*((re|res|enc|fw|fwd|tr)\s*:\s*)+", "", RegexOptions.IgnoreCase);
        var titulo = Texto.Limitar(assunto.Trim(), 197);
        return titulo == "" ? TituloAPreencher : titulo;
    }

    private static readonly Regex Endereco = new(@"(?:([^,<>]*?)\s*<([^<>\s]+)>)|([^\s,<>]+@[^\s,<>]+)");

    /// <summary>Todos os endereços (De, Para e Cc), sem repetir: e-mail em minúsculas → nome no e-mail (ou null).</summary>
    public OrderedDictionary<string, string?> Participantes()
    {
        var participantes = new OrderedDictionary<string, string?>();
        foreach (var campo in new[] { De, Para, Cc })
        {
            foreach (Match achado in Endereco.Matches(campo ?? ""))
            {
                var email = (achado.Groups[2].Value.Trim() is { Length: > 0 } entre ? entre : achado.Groups[3].Value.Trim()).ToLowerInvariant();
                if (EmailValido(email) && !participantes.ContainsKey(email))
                {
                    var nome = achado.Groups[1].Value.Trim(' ', '\t', '"', '\'');
                    participantes[email] = nome == "" ? null : nome;
                }
            }
        }

        return participantes;
    }

    /// <summary>A mesma ideia do FILTER_VALIDATE_EMAIL do PHP, no que importa aqui.</summary>
    public static bool EmailValido(string email) =>
        Regex.IsMatch(email, @"^[^@\s""(),:;<>\[\\\]]+@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$");
}
