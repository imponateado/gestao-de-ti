using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gsti.Infra;

namespace Gsti.Servicos.Email;

public record MensagemNaCaixa(string Id, string? ThreadId, bool NaPasta);

public record Novidades(string Cursor, List<MensagemNaCaixa> Mensagens);

/// <summary>O provedor respondeu com erro (o RequestException do cliente HTTP do Laravel).</summary>
public class ErroDoProvedor(int status, string corpo) : Exception($"O provedor respondeu {status}: {corpo}")
{
    public int Status { get; } = status;
}

/// <summary>
/// O que o sistema precisa de uma caixa de e-mail, seja qual for o provedor. Erros HTTP sobem como
/// ErroDoProvedor; falha de rede, como HttpRequestException.
/// </summary>
public interface ICaixaDeEmail
{
    /// <summary>id da pasta → nome que a pessoa vê.</summary>
    Task<OrderedDictionary<string, string>> Pastas(string token);

    /// <summary>
    /// Mensagens novas desde o cursor e o cursor para a próxima vez. Na primeira leitura (cursor nulo) vem
    /// tudo o que está na pasta. Traz também o que entrou no resto da caixa (NaPasta falso), inclusive as enviadas.
    /// </summary>
    Task<Novidades> NovidadesDesde(string token, string pasta, string? cursor);

    /// <summary>Todas as mensagens de uma conversa, em qualquer pasta (sem rascunhos, spam e lixeira).</summary>
    Task<List<MensagemNaCaixa>> Conversa(string token, string threadId);

    /// <summary>A mensagem em MIME, ou null se ela não existe mais.</summary>
    Task<byte[]?> Bruto(string token, string id);

    /// <summary>Envia o MIME (na conversa, se houver) e devolve o Message-ID com que saiu, se souber.</summary>
    Task<string?> Enviar(string token, byte[] mime, string? threadId);
}

/// <summary>Nome do cliente HTTP dos provedores (Gmail, Graph, OAuth); os testes trocam o handler dele.</summary>
public static class Provedores
{
    public const string ClienteHttp = "provedores";

    /// <summary>http_build_query do PHP: só os valores não nulos, codificados como num formulário.</summary>
    public static string Consulta(params (string Chave, object? Valor)[] campos) => string.Join("&", campos
        .Where(c => c.Valor is not null && c.Valor.ToString() != "")
        .Select(c => WebUtility.UrlEncode(c.Chave) + "=" + WebUtility.UrlEncode(c.Valor!.ToString())));
}

/// <summary>Base dos dois clientes: token no cabeçalho, JSON e o throw() do Laravel.</summary>
public abstract class ApiDoProvedor(IHttpClientFactory fabrica)
{
    protected async Task<HttpResponseMessage> Pedir(string token, HttpMethod metodo, string url, HttpContent? corpo = null, bool json = true, (string, string)? cabecalho = null)
    {
        var pedido = new HttpRequestMessage(metodo, url) { Content = corpo };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (json)
        {
            pedido.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }
        if (cabecalho is var (nome, valor))
        {
            pedido.Headers.TryAddWithoutValidation(nome, valor);
        }

        return await fabrica.CreateClient(Provedores.ClienteHttp).SendAsync(pedido);
    }

    protected static async Task<JsonNode?> Garantir(HttpResponseMessage resposta)
    {
        var texto = await resposta.Content.ReadAsStringAsync();
        if (!resposta.IsSuccessStatusCode)
        {
            throw new ErroDoProvedor((int)resposta.StatusCode, texto);
        }

        return string.IsNullOrWhiteSpace(texto) ? null : JsonNode.Parse(texto);
    }

    protected async Task<JsonNode?> Obter(string token, string url) => await Garantir(await Pedir(token, HttpMethod.Get, url));

    protected static IEnumerable<JsonNode> Itens(JsonNode? lista) => lista?.AsArray().Where(i => i is not null).Select(i => i!) ?? [];

    protected static string? Texto(JsonNode? no, string chave) => no?[chave]?.GetValueKind() == JsonValueKind.String ? no[chave]!.GetValue<string>() : no?[chave]?.ToJsonString();
}

/// <summary>
/// Caixa do Gmail pela API REST. As novidades vêm do histórico (users.history), que cobre a caixa inteira:
/// e-mails que chegaram, que a pessoa enviou e que ganharam o marcador escolhido depois de chegar.
/// </summary>
public class Gmail(IHttpClientFactory fabrica) : ApiDoProvedor(fabrica), ICaixaDeEmail
{
    public const string Api = "https://gmail.googleapis.com/gmail/v1/users/me";

    /// <summary>Mensagens com estes marcadores nunca viram tarefa.</summary>
    private static readonly string[] Ignorados = ["DRAFT", "SPAM", "TRASH"];

    public async Task<OrderedDictionary<string, string>> Pastas(string token)
    {
        var marcadores = Itens((await Obter(token, Api + "/labels"))?["labels"])
            .Where(m => Texto(m, "type") == "user")
            .OrderBy(m => Texto(m, "name"), Infra.Texto.Alfabetico);
        return new OrderedDictionary<string, string>(marcadores.Select(m => KeyValuePair.Create(Texto(m, "id")!, Texto(m, "name")!)));
    }

    public async Task<Novidades> NovidadesDesde(string token, string pasta, string? cursor) =>
        (cursor is not null ? await Historico(token, pasta, cursor) : null) ?? await PrimeiraBusca(token, pasta);

    public async Task<List<MensagemNaCaixa>> Conversa(string token, string threadId)
    {
        var resposta = await Pedir(token, HttpMethod.Get, $"{Api}/threads/{Uri.EscapeDataString(threadId)}?{Provedores.Consulta(("format", "minimal"))}");
        if (resposta.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }

        return Itens((await Garantir(resposta))?["messages"])
            .Where(m => !Marcadores(m).Intersect(Ignorados).Any())
            .Select(m => new MensagemNaCaixa(Texto(m, "id")!, Texto(m, "threadId") ?? threadId, false))
            .ToList();
    }

    public async Task<byte[]?> Bruto(string token, string id)
    {
        var resposta = await Pedir(token, HttpMethod.Get, $"{Api}/messages/{Uri.EscapeDataString(id)}?{Provedores.Consulta(("format", "raw"))}");
        if (resposta.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        return Infra.Texto.DeBase64Url(Texto(await Garantir(resposta), "raw") ?? "");
    }

    public async Task<string?> Enviar(string token, byte[] mime, string? threadId)
    {
        var corpo = new JsonObject { ["raw"] = Infra.Texto.Base64Url(mime) };
        if (!string.IsNullOrEmpty(threadId))
        {
            corpo["threadId"] = threadId;
        }

        var enviado = await Garantir(await Pedir(token, HttpMethod.Post, Api + "/messages/send", new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json")));
        var id = Texto(enviado, "id") ?? "";

        // O Gmail pode trocar o Message-ID. Sem Garantir: a mensagem já saiu, falha aqui não é falha de envio.
        var resposta = await Pedir(token, HttpMethod.Get, $"{Api}/messages/{Uri.EscapeDataString(id)}?{Provedores.Consulta(("format", "metadata"), ("metadataHeaders", "Message-ID"))}");
        try
        {
            var dados = JsonNode.Parse(await resposta.Content.ReadAsStringAsync());
            return Itens(dados?["payload"]?["headers"])
                .FirstOrDefault(c => string.Equals(Texto(c, "name"), "Message-ID", StringComparison.OrdinalIgnoreCase)) is { } cabecalho
                ? Texto(cabecalho, "value") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Tudo o que tem o marcador, de qualquer data (a listagem já deixa de fora spam e lixeira).</summary>
    private async Task<Novidades> PrimeiraBusca(string token, string pasta)
    {
        // O ponto de partida é pego antes de listar, para não perder o que chegar no meio.
        var cursor = Texto(await Obter(token, Api + "/profile"), "historyId") ?? "";

        var mensagens = new List<MensagemNaCaixa>();
        string? pagina = null;
        do
        {
            var resposta = await Obter(token, $"{Api}/messages?{Provedores.Consulta(("labelIds", pasta), ("maxResults", 500), ("pageToken", pagina))}");
            mensagens.AddRange(Itens(resposta?["messages"]).Select(m => new MensagemNaCaixa(Texto(m, "id")!, Texto(m, "threadId"), true)));
            pagina = Texto(resposta, "nextPageToken");
        } while (!string.IsNullOrEmpty(pagina));

        return new Novidades(cursor, mensagens);
    }

    /// <summary>Null quando o Gmail não tem mais o histórico desde o cursor (guarda ~1 semana): recomeça do zero.</summary>
    private async Task<Novidades?> Historico(string token, string pasta, string cursor)
    {
        var mensagens = new OrderedDictionary<string, MensagemNaCaixa>();
        string? pagina = null;
        var novoCursor = cursor;

        void Anotar(JsonNode? mensagem)
        {
            var marcadores = Marcadores(mensagem);
            if (mensagem is null || marcadores.Intersect(Ignorados).Any())
            {
                return;
            }

            var id = Texto(mensagem, "id")!;
            mensagens[id] = new MensagemNaCaixa(id, Texto(mensagem, "threadId"),
                (mensagens.TryGetValue(id, out var anterior) && anterior.NaPasta) || marcadores.Contains(pasta));
        }

        do
        {
            var resposta = await Pedir(token, HttpMethod.Get, $"{Api}/history?{Provedores.Consulta(("startHistoryId", cursor), ("maxResults", 500), ("pageToken", pagina))}");
            if (resposta.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            var dados = await Garantir(resposta);
            foreach (var registro in Itens(dados?["history"]))
            {
                foreach (var item in Itens(registro["messagesAdded"]))
                {
                    Anotar(item["message"]);
                }
                // Marcador posto depois: é o jeito mais comum de mandar um e-mail antigo para a pasta.
                foreach (var item in Itens(registro["labelsAdded"]))
                {
                    if (Itens(item["labelIds"]).Select(m => m.GetValue<string>()).Contains(pasta))
                    {
                        Anotar(item["message"]);
                    }
                }
            }

            novoCursor = Texto(dados, "historyId") ?? novoCursor;
            pagina = Texto(dados, "nextPageToken");
        } while (!string.IsNullOrEmpty(pagina));

        return new Novidades(novoCursor, mensagens.Values.ToList());
    }

    private static List<string> Marcadores(JsonNode? mensagem) => Itens(mensagem?["labelIds"]).Select(m => m.GetValue<string>()).ToList();
}

/// <summary>
/// Caixa da Microsoft (Outlook, Hotmail, Microsoft 365) pelo Graph. As novidades vêm de consultas delta,
/// que são por pasta: além da escolhida, acompanha a Caixa de Entrada e os Itens Enviados.
/// </summary>
public class Outlook(IHttpClientFactory fabrica) : ApiDoProvedor(fabrica), ICaixaDeEmail
{
    public const string Api = "https://graph.microsoft.com/v1.0/me";

    public async Task<OrderedDictionary<string, string>> Pastas(string token)
    {
        var pastas = new Dictionary<string, string>();
        foreach (var pasta in await Listar(token, Api + "/mailFolders?$top=100"))
        {
            var nome = Texto(pasta, "displayName")!;
            pastas[Texto(pasta, "id")!] = nome;
            // Um nível abaixo: pastas criadas dentro da Caixa de Entrada são o caso comum.
            if ((pasta["childFolderCount"]?.GetValue<int>() ?? 0) > 0)
            {
                foreach (var filha in await Listar(token, $"{Api}/mailFolders/{Uri.EscapeDataString(Texto(pasta, "id")!)}/childFolders?$top=100"))
                {
                    pastas[Texto(filha, "id")!] = nome + " / " + Texto(filha, "displayName");
                }
            }
        }

        return new OrderedDictionary<string, string>(pastas.OrderBy(p => p.Value, Infra.Texto.Alfabetico));
    }

    public async Task<Novidades> NovidadesDesde(string token, string pasta, string? cursor)
    {
        var links = cursor is null ? null : JsonNode.Parse(cursor)?["links"];
        var acompanhadas = new[] { ("pasta", pasta), ("inbox", "inbox"), ("sentitems", "sentitems") };

        var mensagens = new OrderedDictionary<string, MensagemNaCaixa>();
        var novosLinks = new JsonObject();
        foreach (var (chave, idDaPasta) in acompanhadas)
        {
            // Na pasta escolhida a primeira leitura traz tudo; na Caixa de Entrada e nos Enviados, só o que chegar daqui para frente.
            DateTime? desde = chave == "pasta" ? null : DateTime.UtcNow;
            var (itens, link) = await Delta(token, idDaPasta, Texto(links, chave), desde);
            novosLinks[chave] = link;

            foreach (var item in itens)
            {
                if (item["@removed"] is not null || item["isDraft"]?.GetValue<bool>() == true || string.IsNullOrEmpty(Texto(item, "id")))
                {
                    continue;
                }

                var id = Texto(item, "id")!;
                mensagens[id] = new MensagemNaCaixa(id, Texto(item, "conversationId"),
                    (mensagens.TryGetValue(id, out var anterior) && anterior.NaPasta) || chave == "pasta");
            }
        }

        return new Novidades(new JsonObject { ["links"] = novosLinks }.ToJsonString(), mensagens.Values.ToList());
    }

    public async Task<List<MensagemNaCaixa>> Conversa(string token, string threadId)
    {
        var url = $"{Api}/messages?" + Provedores.Consulta(
            ("$filter", $"conversationId eq '{threadId.Replace("'", "''")}'"),
            ("$select", "id,conversationId,isDraft"),
            ("$top", 50));

        return (await Listar(token, url))
            .Where(i => i["isDraft"]?.GetValue<bool>() != true && !string.IsNullOrEmpty(Texto(i, "id")))
            .Select(i => new MensagemNaCaixa(Texto(i, "id")!, Texto(i, "conversationId") ?? threadId, false))
            .ToList();
    }

    public async Task<byte[]?> Bruto(string token, string id)
    {
        var resposta = await Pedir(token, HttpMethod.Get, $"{Api}/messages/{Uri.EscapeDataString(id)}/$value", json: false);
        if (resposta.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        if (!resposta.IsSuccessStatusCode)
        {
            throw new ErroDoProvedor((int)resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
        }

        return await resposta.Content.ReadAsByteArrayAsync();
    }

    public async Task<string?> Enviar(string token, byte[] mime, string? threadId)
    {
        // sendMail aceita o MIME em base64 (text/plain) e só pede Mail.Send. Não devolve nada: vale o
        // Message-ID que já vai no MIME.
        await Garantir(await Pedir(token, HttpMethod.Post, Api + "/sendMail", new StringContent(Convert.ToBase64String(mime), Encoding.UTF8, "text/plain"), json: false));
        return null;
    }

    /// <summary>Segue as páginas de uma consulta delta até o deltaLink (o ponto de partida da próxima). Link vencido (410) recomeça.</summary>
    private async Task<(List<JsonNode> Itens, string Link)> Delta(string token, string pasta, string? link, DateTime? desde)
    {
        link = string.IsNullOrEmpty(link) ? null : link;
        var url = link ?? $"{Api}/mailFolders/{Uri.EscapeDataString(pasta)}/messages/delta?" + Provedores.Consulta(
            ("$select", "id,conversationId,isDraft"),
            ("$filter", desde is null ? null : "receivedDateTime ge " + desde.Value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")));

        var itens = new List<JsonNode>();
        while (true)
        {
            var resposta = await Pedir(token, HttpMethod.Get, url, cabecalho: ("Prefer", "odata.maxpagesize=50"));
            if (resposta.StatusCode == HttpStatusCode.Gone && link is not null)
            {
                return await Delta(token, pasta, null, desde);
            }

            var dados = await Garantir(resposta);
            itens.AddRange(Itens(dados?["value"]));

            if (Texto(dados, "@odata.nextLink") is { } proxima)
            {
                url = proxima;
                continue;
            }

            return (itens, Texto(dados, "@odata.deltaLink") ?? "");
        }
    }

    private async Task<List<JsonNode>> Listar(string token, string url)
    {
        var itens = new List<JsonNode>();
        string? proxima = url;
        while (!string.IsNullOrEmpty(proxima))
        {
            var dados = await Obter(token, proxima);
            itens.AddRange(Itens(dados?["value"]));
            proxima = Texto(dados, "@odata.nextLink");
        }

        return itens;
    }
}
