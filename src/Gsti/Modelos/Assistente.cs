using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gsti.Modelos;

/// <summary>
/// A LLM do Assistente: uma só para o sistema, escolhida pelos administradores em Configurações → LLM.
/// Todos os provedores falam o formato da API do OpenAI (/chat/completions com tools).
/// </summary>
public class ConfiguracaoDaLlm : Registro
{
    public const string Outro = "outro";

    /// <summary>Provedores oferecidos, com o endereço base da API compatível com o OpenAI; "outro" usa o endereço digitado.</summary>
    public static readonly OrderedDictionary<string, (string Nome, string Endereco)> Provedores = new()
    {
        ["openai"] = ("OpenAI", "https://api.openai.com/v1"),
        ["deepseek"] = ("DeepSeek", "https://api.deepseek.com"),
        ["qwen"] = ("Qwen (Alibaba Cloud)", "https://dashscope-intl.aliyuncs.com/compatible-mode/v1"),
        ["kimi"] = ("Kimi (Moonshot)", "https://api.moonshot.ai/v1"),
        ["glm"] = ("GLM (Z.ai)", "https://api.z.ai/api/paas/v4"),
        [Outro] = ("Outro (endereço próprio)", ""),
    };

    public string Provedor { get; set; } = "openai";
    /// <summary>Só vale com o provedor "outro".</summary>
    public string? Endereco { get; set; }
    public string Modelo { get; set; } = "";
    /// <summary>Cifrada no banco com a APP_KEY (como os tokens das conexões); nunca volta para a tela.</summary>
    public string? Chave { get; set; }

    public string EnderecoDaApi() => (Provedor == Outro ? Endereco ?? "" : Provedores[Provedor].Endereco).TrimEnd('/');
}

/// <summary>Uma conversa com o Assistente: de um administrador, só ele vê.</summary>
public class ConversaDoAssistente : Registro, IExclusaoLogica
{
    public int PessoaId { get; set; }
    public string Titulo { get; set; } = "";
    public List<MensagemDoAssistente> Mensagens { get; set; } = [];
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public bool TemPendente() => Mensagens.Any(m => m.Situacao == MensagemDoAssistente.Pendente);
}

/// <summary>
/// Uma mensagem da conversa, no formato da API: "user", "assistant" (texto e/ou pedidos de ferramenta em Chamadas)
/// ou "tool" (o resultado de um pedido). Alterações (ferramenta "alterar") esperam o usuário: Situacao pendente,
/// e depois autorizada ou recusada.
/// </summary>
public class MensagemDoAssistente : Registro
{
    public const string Pendente = "pendente";
    public const string Autorizada = "autorizada";
    public const string Recusada = "recusada";

    public int ConversaId { get; set; }
    public string Papel { get; set; } = "user";
    public string? Conteudo { get; set; }
    /// <summary>O tool_calls da resposta, em JSON, como veio.</summary>
    public string? Chamadas { get; set; }
    public string? ChamadaId { get; set; }
    public string? Ferramenta { get; set; }
    /// <summary>Os argumentos do pedido, em JSON, como vieram.</summary>
    public string? Argumentos { get; set; }
    public string? Situacao { get; set; }
    /// <summary>Arquivos que a pessoa mandou junto (só em mensagens "user").</summary>
    public List<AnexoDoAssistente> Anexos { get; set; } = [];

    /// <summary>Um argumento do pedido de ferramenta, em texto (null se faltar ou o JSON vier quebrado).</summary>
    public string? Argumento(string nome) => Lidos()?[nome] switch
    {
        JsonValue valor when valor.GetValueKind() == JsonValueKind.String => valor.GetValue<string>(),
        { } outro => outro.ToJsonString(),
        null => null,
    };

    /// <summary>Os campos que a alteração vai enviar.</summary>
    public JsonObject? Campos() => Lidos()?["campos"] as JsonObject;

    /// <summary>Os arquivos da conversa que a alteração vai enviar, por campo do formulário: {"anexos[]": [3, 4]}.</summary>
    public List<(string Campo, int Id)> Arquivos() => (Lidos()?["arquivos"] as JsonObject ?? [])
        .SelectMany(p => (p.Value is JsonArray lista ? lista.ToList() : [p.Value]).Select(id => (p.Key, Id: int.TryParse(id?.ToString(), out var n) ? n : 0)))
        .ToList();

    public string CamposFormatados() => Campos()?.ToJsonString(Legivel) ?? "";

    private static readonly JsonSerializerOptions Legivel = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private JsonObject? Lidos()
    {
        try
        {
            return JsonNode.Parse(Argumentos ?? "{}") as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Um arquivo que a pessoa mandou ao Assistente: vai para a LLM e pode ser anexado numa tarefa (com autorização).</summary>
public class AnexoDoAssistente : Registro
{
    public int MensagemId { get; set; }
    public string Nome { get; set; } = "";
    public string Caminho { get; set; } = "";
    public string Tipo { get; set; } = "";
    public long Tamanho { get; set; }

    public static string PastaDaConversa(int conversaId) => $"assistente/{conversaId}";
}
