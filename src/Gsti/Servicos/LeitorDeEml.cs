using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Gsti.Infra;
using MimeKit;

namespace Gsti.Servicos;

/// <summary>O disco privado dos anexos (o disco "local" do Laravel, em storage/app/private).</summary>
public class Disco(string raiz)
{
    public string Raiz { get; } = raiz;

    private string Caminho(string relativo)
    {
        var completo = Path.GetFullPath(Path.Combine(Raiz, relativo));
        // O caminho vem do banco, mas nunca sai da pasta do disco.
        return completo.StartsWith(Path.GetFullPath(Raiz)) ? completo : throw new InvalidOperationException("Caminho fora do disco.");
    }

    public void Gravar(string relativo, byte[] conteudo)
    {
        var completo = Caminho(relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(completo)!);
        File.WriteAllBytes(completo, conteudo);
    }

    public async Task Gravar(string relativo, Stream conteudo)
    {
        var completo = Caminho(relativo);
        Directory.CreateDirectory(Path.GetDirectoryName(completo)!);
        await using var arquivo = File.Create(completo);
        await conteudo.CopyToAsync(arquivo);
    }

    public bool Existe(string relativo) => File.Exists(Caminho(relativo));

    public byte[] Ler(string relativo) => File.ReadAllBytes(Caminho(relativo));

    public string CaminhoCompleto(string relativo) => Caminho(relativo);
}

public record EmailLido(
    string Assunto, string De, string? DeEmail, string Para, string Cc, string? Data, string? MessageId,
    List<string> Referencias, string Corpo, List<string> Anexos);

public record ArquivoDoEmail(string Nome, string Tipo, byte[] Conteudo);

/// <summary>
/// Lê um e-mail no formato bruto (MIME, o mesmo de um .eml, que é o que o Gmail e a Microsoft entregam)
/// e extrai o que interessa para virar tarefa: cabeçalhos, identificadores da conversa, corpo em texto e
/// nomes dos anexos.
/// </summary>
public class LeitorDeEml
{
    public EmailLido Ler(byte[] conteudo)
    {
        var email = Carregar(conteudo);

        var corpo = (email.TextBody ?? "").Trim();
        if (corpo == "")
        {
            corpo = HtmlParaTexto(email.HtmlBody ?? "");
        }

        var de = email.From.Mailboxes.ToList();
        return new EmailLido(
            Assunto: (email.Subject ?? "").Trim(),
            De: Enderecos(email.From),
            DeEmail: de.FirstOrDefault()?.Address,
            Para: Enderecos(email.To),
            Cc: Enderecos(email.Cc),
            Data: email.Headers.Contains(HeaderId.Date)
                ? Relogio.ParaFuso(email.Date).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                : null,
            MessageId: Ids(email.Headers[HeaderId.MessageId]).FirstOrDefault(),
            // A que mensagens este e-mail responde: In-Reply-To e References, sem repetir.
            Referencias: Ids(email.Headers[HeaderId.InReplyTo]).Concat(Ids(email.Headers[HeaderId.References])).Distinct().ToList(),
            Corpo: corpo,
            Anexos: PartesAnexadas(email).Where(p => !string.IsNullOrEmpty(p.FileName)).Select(p => p.FileName!).ToList());
    }

    /// <summary>Os arquivos anexados (inclusive as imagens coladas no corpo), já decodificados.</summary>
    public List<ArquivoDoEmail> Arquivos(byte[] conteudo)
    {
        var arquivos = new List<ArquivoDoEmail>();
        foreach (var parte in PartesAnexadas(Carregar(conteudo)))
        {
            using var memoria = new MemoryStream();
            parte.Content?.DecodeTo(memoria);
            if (memoria.Length == 0)
            {
                continue;
            }

            arquivos.Add(new ArquivoDoEmail(
                string.IsNullOrWhiteSpace(parte.FileName) ? "anexo" : parte.FileName.Trim(),
                parte.ContentType.MimeType.ToLowerInvariant(),
                memoria.ToArray()));
        }

        return arquivos;
    }

    private static readonly Regex[] Marcadores =
    [
        new(@"^(Em|On)\s.{0,300}?(escreveu|wrote)\s*:\s*$", RegexOptions.Multiline | RegexOptions.Singleline),
        new(@"^-{2,}\s*(Original Message|Mensagem original|Forwarded message|Mensagem encaminhada)", RegexOptions.Multiline | RegexOptions.IgnoreCase),
        new(@"^_{10,}\s*$", RegexOptions.Multiline),
        new(@"^\*?(De|From)\s*:\*?\s.+(?:\r\n|[\n\r\u000B\f\u0085  ])\*?(Enviad[oa]|Sent|Data|Date)\s*:", RegexOptions.Multiline | RegexOptions.IgnoreCase),
        new(@"^>", RegexOptions.Multiline),
    ];

    /// <summary>
    /// Só o que foi escrito nesta resposta: corta o trecho citado da anterior ("Em ..., Fulano escreveu:",
    /// "De: ... Enviado: ...", linhas com "&gt;"). Se não sobrar nada, devolve tudo: melhor repetir que perder.
    /// </summary>
    public string TextoNovo(string corpo)
    {
        var corte = corpo.Length;
        foreach (var marcador in Marcadores)
        {
            var achado = marcador.Match(corpo);
            if (achado.Success)
            {
                corte = Math.Min(corte, achado.Index);
            }
        }

        var novo = corpo[..corte].Trim();
        return novo != "" ? novo : corpo.Trim();
    }

    private static MimeMessage Carregar(byte[] conteudo) => MimeMessage.Load(new MemoryStream(conteudo));

    /// <summary>Tudo o que não é o corpo do e-mail: anexos e imagens coladas (o getAllAttachmentParts do zbateson).</summary>
    private static IEnumerable<MimePart> PartesAnexadas(MimeMessage email) =>
        email.BodyParts.OfType<MimePart>().Where(p => !(p is TextPart texto && !texto.IsAttachment && (texto.IsPlain || texto.IsHtml)));

    /// <summary>Os identificadores entre &lt; e &gt; de um cabeçalho (Message-ID, References...).</summary>
    private static List<string> Ids(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return [];
        }

        var achados = Regex.Matches(valor, @"<([^<>\s]+)>").Select(m => m.Groups[1].Value).ToList();
        // Há quem mande o Message-ID sem os sinais de < e >.
        return achados.Count > 0 ? achados : [valor.Trim()];
    }

    private static string Enderecos(InternetAddressList lista) => string.Join(", ", lista.Mailboxes.Select(e =>
        string.IsNullOrWhiteSpace(e.Name) ? e.Address : $"{e.Name.Trim()} <{e.Address}>"));

    private static string HtmlParaTexto(string html)
    {
        html = Regex.Replace(html, @"<(style|script|head)\b.*?</\1>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<br\s*/?>|</(p|div|tr|li|h[1-6]|blockquote)>", "\n", RegexOptions.IgnoreCase);
        var texto = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", ""));
        texto = Regex.Replace(texto, "[ \t ]+", " ");
        texto = Regex.Replace(texto, @"\n\s*\n\s*\n+", "\n\n");
        return texto.Trim();
    }
}
