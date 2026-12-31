using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Primitives;

namespace Gsti.Infra;

/// <summary>Falha de validação: vira redirect de volta com os erros (ou 422 em JSON), como no Laravel.</summary>
public class ErroDeValidacao(Dictionary<string, List<string>> erros) : Exception("Os dados enviados são inválidos.")
{
    public Dictionary<string, List<string>> Erros { get; } = erros;

    public static ErroDeValidacao Com(string campo, string mensagem) => new(new() { [campo] = [mensagem] });
}

/// <summary>
/// Os campos enviados (formulário, query ou JSON), com o merge() do Laravel para normalizar valores antes
/// de validar. Valores vazios contam como ausentes, como faz o ConvertEmptyStringsToNull.
/// </summary>
public class Entrada
{
    private readonly Dictionary<string, StringValues> _valores = new();
    private readonly HashSet<string> _listas = [];

    public IFormFileCollection Arquivos { get; private set; } = new FormFileCollection();

    public static async Task<Entrada> Ler(HttpRequest requisicao)
    {
        var entrada = new Entrada();
        foreach (var (chave, valor) in requisicao.Query)
        {
            entrada._valores[chave] = valor;
        }

        if (requisicao.HasFormContentType)
        {
            var formulario = await requisicao.ReadFormAsync();
            foreach (var (chave, valor) in formulario)
            {
                if (chave.EndsWith("[]"))
                {
                    entrada._listas.Add(chave[..^2]);
                }
                entrada._valores[chave.EndsWith("[]") ? chave[..^2] : chave] = valor;
            }
            entrada.Arquivos = formulario.Files;
        }
        else if (requisicao.ContentType?.Contains("json") == true)
        {
            requisicao.EnableBuffering();
            using var json = await JsonDocument.ParseAsync(requisicao.Body);
            requisicao.Body.Position = 0;
            if (json.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var propriedade in json.RootElement.EnumerateObject())
                {
                    entrada._valores[propriedade.Name] = propriedade.Value.ValueKind switch
                    {
                        JsonValueKind.Array => entrada.ListaJson(propriedade.Name, propriedade.Value.EnumerateArray().Select(Texto).ToArray()),
                        JsonValueKind.Null => StringValues.Empty,
                        _ => Texto(propriedade.Value),
                    };
                }
            }
        }

        return entrada;

        static string? Texto(JsonElement valor) => valor.ValueKind switch
        {
            JsonValueKind.String => valor.GetString(),
            JsonValueKind.True => "1",
            JsonValueKind.False => "0",
            JsonValueKind.Null => null,
            _ => valor.GetRawText(),
        };
    }

    private StringValues ListaJson(string campo, string?[] itens)
    {
        _listas.Add(campo);
        return new StringValues(itens);
    }

    public bool Tem(string campo) => _valores.ContainsKey(campo);

    /// <summary>O valor, ou null se vazio ou ausente.</summary>
    public string? Texto(string campo) => _valores.TryGetValue(campo, out var valor) && !string.IsNullOrEmpty(valor.ToString()) ? valor.ToString() : null;

    public List<string> Lista(string campo) =>
        _valores.TryGetValue(campo, out var valor) ? valor.Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList() : [];

    public bool EhLista(string campo) => _listas.Contains(campo) || _valores.TryGetValue(campo, out var valor) && valor.Count > 1;

    /// <summary>O boolean() do Laravel: "1", "true", "on" e "yes" são verdadeiros.</summary>
    public bool Booleano(string campo) => Texto(campo)?.ToLowerInvariant() is "1" or "true" or "on" or "yes";

    public int? Inteiro(string campo) => int.TryParse(Texto(campo), out var numero) ? numero : null;

    public void Mesclar(string campo, string? valor) => _valores[campo] = valor;

    /// <summary>Os campos para o old() depois de uma falha (sem token, método e arquivos).</summary>
    public Dictionary<string, object?> ParaOld() => _valores
        // Senhas e chaves de API nunca voltam no formulário (o dontFlash do Laravel).
        .Where(p => p.Key is not ("_token" or "_method" or "senha" or "senha_confirmation" or "senha_atual" or "chave"))
        .ToDictionary(p => p.Key, p => EhLista(p.Key) ? (object?)p.Value.ToArray() : p.Value.ToString());

    /// <summary>"dd/mm/aaaa" vira "aaaa-mm-dd" (o datasParaOBanco() do Controller do Laravel); o resto fica para a validação recusar.</summary>
    public void DatasParaOBanco(params string[] campos)
    {
        foreach (var campo in campos)
        {
            if (Texto(campo) is { } valor && Regex.Match(valor, @"^(\d{2})/(\d{2})/(\d{4})$") is { Success: true } partes)
            {
                Mesclar(campo, $"{partes.Groups[3]}-{partes.Groups[2]}-{partes.Groups[1]}");
            }
        }
    }
}

/// <summary>
/// As regras de validação usadas nos controllers, com as mensagens de lang/pt_BR/validation.php.
/// Campo vazio e não obrigatório pula as demais regras (todos os opcionais daqui são "nullable").
/// Depois de falhar o "obrigatório", o campo não é mais validado (como no Laravel).
/// </summary>
public class Validador(Entrada entrada)
{
    public delegate string? Regra(Validador validador, string campo, string valor);

    /// <summary>Regras que valem também com o campo vazio (required_without).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Regra, object> Implicitas = new();

    private static readonly Dictionary<string, string> Atributos = new()
    {
        ["titulo"] = "título", ["status"] = "status", ["responsavel_id"] = "responsável", ["abertura"] = "abertura",
        ["prazo"] = "prazo", ["nome"] = "nome", ["email"] = "e-mail", ["times"] = "times", ["times.*"] = "time",
        ["projeto_id"] = "projeto", ["triagem"] = "triagem", ["sprint_id"] = "sprint", ["objetivo"] = "objetivo",
        ["inicio"] = "início", ["fim"] = "fim", ["cor"] = "cor", ["cor_rgb"] = "cor personalizada", ["texto"] = "mensagem", ["descricao"] = "descrição", ["conteudo"] = "conteúdo",
        ["anexos"] = "anexos", ["anexos.*"] = "anexo", ["modo_chat"] = "modo do chat", ["tema"] = "tema", ["formato_texto"] = "formato do texto",
        ["estilo"] = "estilo", ["paleta"] = "paleta", ["cor_fundo"] = "cor do fundo", ["cor_texto"] = "cor do texto",
        ["projetos"] = "projetos", ["projetos.*"] = "projeto", ["papel"] = "perfil", ["autor_id"] = "autor",
        ["admin"] = "administrador", ["pasta"] = "pasta", ["permissoes"] = "permissões", ["permissoes.*"] = "permissão",
        ["pessoa_id"] = "pessoa", ["observacao"] = "observação", ["relacionadas"] = "tarefas relacionadas", ["relacionadas.*"] = "tarefa relacionada",
        ["data"] = "data", ["hora"] = "hora", ["duracao_minutos"] = "duração", ["repetir_semanalmente"] = "repetir toda semana", ["tarefa_id"] = "tarefa", ["avisar_minutos_antes"] = "aviso", ["ocorrencia"] = "dia de origem", ["aplicar_em"] = "aplicar em",
        ["quando"] = "quando", ["repetir"] = "repetição", ["tocado_ate"] = "toque dispensado", ["adiado_ate"] = "adiamento",
        ["tags"] = "tags", ["checklist"] = "checklist", ["semana"] = "semana", ["para"] = "destinatários", ["na_conversa"] = "aviso por e-mail", ["situacao"] = "status", ["situacao_outro"] = "status", ["checklist.*"] = "item da checklist",
        ["status_do_email"] = "coluna do e-mail", ["quadro_id"] = "quadro", ["coluna_id"] = "coluna", ["mover_para"] = "coluna de destino", ["ordem"] = "ordem", ["quadro"] = "quadro", ["coluna"] = "coluna",
        ["senha"] = "senha", ["senha_atual"] = "senha atual", ["cc"] = "cópia", ["cco"] = "cópia oculta", ["assunto"] = "assunto", ["mensagem"] = "mensagem", ["incluir_anexos"] = "anexos da tarefa",
        ["provedor"] = "provedor", ["endereco"] = "endereço da API", ["modelo"] = "modelo", ["chave"] = "chave de API",
    };

    public Entrada Entrada { get; } = entrada;
    public Dictionary<string, List<string>> Erros { get; } = new();

    public static string Atributo(string campo)
    {
        var generico = Regex.Replace(campo, @"\.\d+$", ".*");
        return Atributos.GetValueOrDefault(campo) ?? Atributos.GetValueOrDefault(generico) ?? campo.Replace('_', ' ');
    }

    /// <summary>Um campo de valor único.</summary>
    public Validador Campo(string campo, params Regra[] regras)
    {
        var valor = Entrada.EhLista(campo) ? null : Entrada.Texto(campo);
        if (Entrada.EhLista(campo) && regras.Contains(ComoTexto))
        {
            Falhar(campo, $"O campo {Atributo(campo)} deve ser um texto.");
            return this;
        }

        Aplicar(campo, valor, regras);
        return this;
    }

    /// <summary>Um campo lista (times[]): as regras da lista e as de cada item ("times.*").</summary>
    public Validador Lista(string campo, Regra[] regrasDaLista, Regra[] regrasDosItens)
    {
        var itens = Entrada.Lista(campo);
        Aplicar(campo, itens.Count == 0 ? null : string.Join(",", itens), regrasDaLista);
        for (var i = 0; i < itens.Count; i++)
        {
            Aplicar($"{campo}.{i}", itens[i], regrasDosItens);
        }

        return this;
    }

    private void Aplicar(string campo, string? valor, Regra[] regras)
    {
        if (valor is null)
        {
            if (regras.Contains(Obrigatorio))
            {
                Falhar(campo, $"O campo {Atributo(campo)} é obrigatório.");
            }
            foreach (var regra in regras.Where(r => Implicitas.TryGetValue(r, out _)))
            {
                Adicionar(campo, regra(this, campo, ""));
            }

            return;
        }

        foreach (var regra in regras)
        {
            Adicionar(campo, regra(this, campo, valor));
        }
    }

    private void Adicionar(string campo, string? erro)
    {
        if (erro is not null)
        {
            Falhar(campo, erro);
        }
    }

    public void Falhar(string campo, string mensagem)
    {
        if (!Erros.TryGetValue(campo, out var lista))
        {
            Erros[campo] = lista = [];
        }
        lista.Add(mensagem);
    }

    /// <summary>Lança ErroDeValidacao se algo falhou.</summary>
    public void Validar()
    {
        if (Erros.Count > 0)
        {
            throw new ErroDeValidacao(Erros);
        }
    }

    // --- Regras (as mesmas chaves do Laravel)

    public static string? Obrigatorio(Validador v, string campo, string valor) => null;

    public static Regra ObrigatorioSemArquivos(string outro)
    {
        Regra regra = (v, campo, valor) =>
            valor == "" && v.Entrada.Arquivos.GetFiles(outro).Count == 0 && v.Entrada.Arquivos.GetFiles(outro + "[]").Count == 0
                ? "Escreva uma mensagem ou anexe um arquivo." : null;
        Implicitas.Add(regra, true);
        return regra;
    }

    public static string? ComoTexto(Validador v, string campo, string valor) => null;

    public static Regra Max(int maximo) => (v, campo, valor) =>
        new StringInfo(valor).LengthInTextElements > maximo ? $"O campo {Atributo(campo)} não pode ter mais de {maximo} caracteres." : null;

    public static Regra Min(int minimo) => (v, campo, valor) =>
        new StringInfo(valor).LengthInTextElements < minimo ? $"O campo {Atributo(campo)} deve ter pelo menos {minimo} caracteres." : null;

    /// <summary>confirmed: o campo {campo}_confirmation tem que ser igual.</summary>
    public static string? Confirmado(Validador v, string campo, string valor) =>
        v.Entrada.Texto(campo + "_confirmation") == valor ? null : $"A confirmação do campo {Atributo(campo)} não confere.";

    public static Regra MaxItens(int maximo) => (v, campo, valor) =>
        valor.Split(',').Length > maximo ? $"O campo {Atributo(campo)} não pode ter mais de {maximo} itens." : null;

    public static string? Inteiro(Validador v, string campo, string valor) =>
        Regex.IsMatch(valor, @"^[+-]?\d+$") && int.TryParse(valor, out _) ? null : $"O campo {Atributo(campo)} deve ser um número inteiro.";

    public static string? Email(Validador v, string campo, string valor) =>
        System.Net.Mail.MailAddress.TryCreate(valor, out var endereco) && endereco.Address == valor && !valor.Contains(' ')
            ? null : $"O campo {Atributo(campo)} deve ser um e-mail válido.";

    public static string? Data(Validador v, string campo, string valor) =>
        DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? null : $"O campo {Atributo(campo)} deve ser uma data válida, no formato dia/mês/ano.";

    public static Regra DepoisOuIgual(string outro) => (v, campo, valor) =>
        DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
        && DateOnly.TryParseExact(v.Entrada.Texto(outro), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var limite)
        && data < limite
            ? $"O {Atributo(campo)} não pode ser antes do {Atributo(outro)}." : null;

    public static Regra Em(IEnumerable<string> permitidos, string? mensagem = null)
    {
        var lista = permitidos.ToHashSet();
        return (v, campo, valor) => lista.Contains(valor) ? null : mensagem ?? $"O valor escolhido para {Atributo(campo)} é inválido.";
    }

    public static Regra Formato(string padrao) => (v, campo, valor) =>
        Regex.IsMatch(valor, padrao) ? null : $"O campo {Atributo(campo)} está em formato inválido.";

    /// <summary>exists: a consulta recebe o valor e diz se ele existe (entre os não excluídos).</summary>
    public static Regra Existe(Func<string, bool> existe) => (v, campo, valor) =>
        existe(valor) ? null : $"O valor escolhido para {Atributo(campo)} não existe mais.";

    /// <summary>unique: a consulta recebe o valor e diz se já existe outro registro com ele.</summary>
    public static Regra Unico(Func<string, bool> jaExiste) => (v, campo, valor) =>
        jaExiste(valor) ? $"Já existe um registro com esse {Atributo(campo)}." : null;

    public static string? Booleano(Validador v, string campo, string valor) =>
        valor is "0" or "1" or "true" or "false" or "on" ? null : $"O campo {Atributo(campo)} deve ser sim ou não.";

    /// <summary>distinct: o item não se repete na lista.</summary>
    public static string? Distinto(Validador v, string campo, string valor)
    {
        var lista = campo[..campo.LastIndexOf('.')];
        return v.Entrada.Lista(lista).Count(item => item == valor) > 1 ? $"O campo {Atributo(campo)} tem um valor duplicado." : null;
    }
}
