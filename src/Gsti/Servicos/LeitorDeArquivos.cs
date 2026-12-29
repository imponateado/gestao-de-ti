using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using ClosedXML.Excel;
using Gsti.Infra;
using Gsti.Modelos;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace Gsti.Servicos;

/// <summary>Um arquivo e o que uma LLM consegue ver dele: o texto e as imagens (a própria, ou as páginas digitalizadas de um PDF).</summary>
public record ArquivoLido(string Nome, byte[] Conteudo, string Texto, List<(string Nome, byte[] Conteudo)> Imagens);

/// <summary>
/// Tira o texto de um arquivo pelo conteúdo, não pela extensão: PDF, Office e LibreOffice, e-mail, texto em qualquer
/// codificação e imagens. Do que não tem texto (vídeo, áudio, executável) diz só o que é.
/// </summary>
public static class LeitorDeArquivos
{
    // shortcut: o que passar disto é cortado (com aviso à LLM); ler em partes quando documentos longos forem comuns.
    public const int MaximoDeCaracteres = 100_000;
    public const int MaximoDeImagens = 10;
    private const long MaximoDescompactado = 200 * 1024 * 1024;

    /// <summary>O texto sai com o nome do arquivo na frente e no máximo tantos caracteres.</summary>
    public static ArquivoLido Ler(string nome, byte[] conteudo, int maximo = MaximoDeCaracteres)
    {
        var (texto, imagens) = LerPeloTipo(nome, conteudo);
        return new(nome, conteudo, $"\n\nArquivo \"{nome}\":\n{Assistente.Cortar(texto, maximo)}", imagens);
    }

    private static (string Texto, List<(string, byte[])> Imagens) LerPeloTipo(string nome, byte[] conteudo)
    {
        try
        {
            var tipo = TipoDeArquivo.Detectar(conteudo);
            if (Anexo.Imagens.Contains(tipo)) return ("Imagem.", [(nome, conteudo)]);
            if (tipo == "application/pdf") return LerPdf(nome, conteudo);
            return (LerTexto(nome, tipo, conteudo), []);
        }
        catch (Exception erro) // arquivo de terceiros, quebrado ou com senha: cada leitor falha do seu jeito, e a conversa continua
        {
            return ($"Não foi possível ler o arquivo: {erro.Message}", []);
        }
    }

    private static string LerTexto(string nome, string tipo, byte[] conteudo)
    {
        if (tipo == "application/zip") return LerZip(conteudo);
        if (nome.EndsWith(".eml", StringComparison.OrdinalIgnoreCase))
        {
            var email = new LeitorDeEml().Ler(conteudo);
            return $"De: {email.De}\nPara: {email.Para}\nCc: {email.Cc}\nData: {email.Data}\nAssunto: {email.Assunto}\nAnexos: {string.Join(", ", email.Anexos)}\n\n{email.Corpo}";
        }
        if (conteudo.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0])) return LerOfficeAntigo(conteudo);
        return Decodificar(conteudo) ?? $"Arquivo binário de {Texto.Tamanho(conteudo.Length)}, sem texto para ler.";
    }

    private static (string Texto, List<(string, byte[])> Imagens) LerPdf(string nome, byte[] conteudo)
    {
        using var pdf = PdfDocument.Open(conteudo);
        var texto = new StringBuilder($"PDF de {pdf.NumberOfPages} página(s).\n");
        var imagens = new List<(string, byte[])>();
        foreach (var pagina in pdf.GetPages())
        {
            if (texto.Length > MaximoDeCaracteres) break;
            var daPagina = ContentOrderTextExtractor.GetText(pagina).Trim();
            texto.Append($"\n--- Página {pagina.Number}\n");
            if (daPagina != "")
            {
                texto.Append(daPagina);
                continue;
            }

            // Página digitalizada: não tem texto, só a foto dela.
            var foto = pagina.GetImages().MaxBy(i => (long)i.WidthInSamples * i.HeightInSamples);
            var bytes = foto is null ? null
                : foto.RawBytes.ToArray() is var bruta && TipoDeArquivo.Detectar(bruta) == "image/jpeg" ? bruta
                : foto.TryGetPng(out var png) ? png : null;
            if (bytes is not null && imagens.Count < MaximoDeImagens)
            {
                imagens.Add(($"{nome}, página {pagina.Number}", bytes));
                texto.Append("(sem texto: a página vai como imagem)");
            }
            else
            {
                texto.Append(bytes is null ? "(sem texto)" : $"(digitalizada, não lida: passa de {MaximoDeImagens} imagens)");
            }
        }

        return (texto.ToString(), imagens);
    }

    /// <summary>Word, PowerPoint, Excel e LibreOffice são um zip de XML; de um zip comum, a lista do que tem dentro.</summary>
    private static string LerZip(byte[] conteudo)
    {
        using var zip = new ZipArchive(new MemoryStream(conteudo));
        if (zip.Entries.Sum(e => e.Length) > MaximoDescompactado) throw new InvalidDataException("descompactado, é grande demais.");
        if (zip.GetEntry("xl/workbook.xml") is not null) return LerPlanilha(conteudo);

        var texto = new StringBuilder();
        foreach (var parte in zip.Entries
            .Where(e => Regex.IsMatch(e.FullName, @"^(word/(document|header|footer|footnotes|endnotes|comments)\d*\.xml|ppt/(slides|notesSlides)/\w+\.xml|content\.xml)$"))
            .EmOrdemAlfabetica(e => e.FullName))
        {
            texto.Append($"--- {parte.FullName}\n");
            using var xml = parte.Open();
            LerXml(xml, texto);
        }

        return texto.Length > 0 ? texto.ToString()
            : "Arquivo compactado (só a lista, o conteúdo não foi aberto):\n" + string.Join("\n", zip.Entries.Select(e => $"{e.FullName} ({Texto.Tamanho(e.Length)})"));
    }

    private static void LerXml(Stream xml, StringBuilder texto)
    {
        using var leitor = XmlReader.Create(xml);
        var elemento = "";
        var celulas = 0;
        var openDocument = false;
        while (texto.Length <= MaximoDeCaracteres && leitor.Read())
        {
            switch (leitor.NodeType)
            {
                case XmlNodeType.Element:
                    elemento = leitor.LocalName;
                    openDocument |= elemento == "document-content";
                    if (elemento is "tab" or "s") texto.Append(' ');
                    else if (elemento is "br" or "line-break") texto.Append('\n');
                    else if (elemento is "tc" or "table-cell" && !leitor.IsEmptyElement) celulas++;
                    break;
                // No Office só o que está em <t> é texto do documento (o resto é código de campo, trecho excluído...).
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace when openDocument || elemento == "t":
                    texto.Append(leitor.Value);
                    break;
                case XmlNodeType.EndElement:
                    elemento = "";
                    if (leitor.LocalName is "p" or "h") texto.Append(celulas > 0 ? ' ' : '\n');
                    else if (leitor.LocalName is "tr" or "table-row") texto.Append('\n');
                    else if (leitor.LocalName is "tc" or "table-cell")
                    {
                        celulas--;
                        texto.Append("| ");
                    }
                    break;
            }
        }
    }

    private static string LerPlanilha(byte[] conteudo)
    {
        using var livro = new XLWorkbook(new MemoryStream(conteudo));
        var texto = new StringBuilder();
        foreach (var aba in livro.Worksheets)
        {
            texto.Append($"--- Aba {aba.Name}\n");
            foreach (var linha in aba.RowsUsed())
            {
                if (texto.Length > MaximoDeCaracteres) break;
                texto.AppendJoin(" | ", linha.Cells(1, linha.LastCellUsed()!.Address.ColumnNumber).Select(c => c.GetFormattedString())).Append('\n');
            }
        }

        return texto.ToString();
    }

    // shortcut: .doc, .xls, .ppt e .msg pelos trechos legíveis do binário (números de planilha se perdem); um leitor próprio se forem comuns.
    private static string LerOfficeAntigo(byte[] conteudo)
    {
        const string legivel = @"[\x20-\x7EáàâãéêíóôõúüçÁÀÂÃÉÊÍÓÔÕÚÜÇºª\r\n\t]";
        var trechos = Regex.Matches(Encoding.Latin1.GetString(conteudo), $@"(?:{legivel}\x00){{6,}}|{legivel}{{8,}}").Select(m => m.Value.Replace("\0", "").Trim());
        return "Formato antigo do Office: só os trechos de texto encontrados, talvez incompletos.\n" + string.Join("\n", trechos.Where(t => t != ""));
    }

    /// <summary>UTF-8, UTF-16 com BOM ou, se não for nenhum, Latin-1 (os CSV do Excel em português); null se for binário.</summary>
    private static string? Decodificar(byte[] conteudo)
    {
        var utf16 = conteudo is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..];
        if (!utf16 && conteudo.Contains((byte)0)) return null;
        try
        {
            return new StreamReader(new MemoryStream(conteudo), new UTF8Encoding(false, true)).ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(conteudo);
        }
    }
}
