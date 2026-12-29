using System.IO.Compression;
using System.Text;
using ClosedXML.Excel;
using Gsti.Servicos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Gsti.Testes;

public class LeitorDeArquivosTest
{
    static LeitorDeArquivosTest() => QuestPDF.Settings.License = LicenseType.Community;

    private static byte[] Zip(params (string Nome, string Conteudo)[] partes)
    {
        var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create))
        {
            foreach (var (nome, conteudo) in partes)
            {
                using var escrita = new StreamWriter(zip.CreateEntry(nome).Open());
                escrita.Write(conteudo);
            }
        }

        return memoria.ToArray();
    }

    private static string Texto(string nome, byte[] conteudo) => LeitorDeArquivos.Ler(nome, conteudo).Texto;

    [Fact]
    public void Texto_em_qualquer_codificacao()
    {
        Assert.Contains("Ação;1", Texto("a.csv", Encoding.UTF8.GetBytes("Ação;1")));
        Assert.Contains("Ação;1", Texto("a.csv", Encoding.Latin1.GetBytes("Ação;1")));
        Assert.Contains("Ação;1", Texto("a.csv", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Ação;1")]));
        Assert.EndsWith("aaa …(cortado)", LeitorDeArquivos.Ler("a.txt", Encoding.UTF8.GetBytes("aaaaaa"), 3).Texto);
    }

    [Fact]
    public void Office_LibreOffice_e_zip()
    {
        const string w = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";
        var docx = Texto("a.docx", Zip(("word/document.xml", $"<w:document {w}><w:body><w:p><w:r><w:t>Olá </w:t></w:r><w:r><w:t>mundo</w:t></w:r></w:p>"
            + "<w:p><w:r><w:instrText>PAGE</w:instrText></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>A1</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>B1</w:t></w:r></w:p></w:tc></w:tr></w:tbl><w:p><w:r><w:t>Fim</w:t></w:r></w:p></w:body></w:document>")));
        Assert.Contains("Olá mundo\n", docx);
        Assert.Contains("A1 | B1 | \nFim", docx);
        Assert.DoesNotContain("PAGE", docx);

        static string Slide(string texto) => $"<p:sld xmlns:p=\"p\" xmlns:a=\"a\"><a:p><a:r><a:t>{texto}</a:t></a:r></a:p></p:sld>";
        var pptx = Texto("a.pptx", Zip(("ppt/slides/slide10.xml", Slide("Décimo")), ("ppt/slides/slide2.xml", Slide("Segundo"))));
        Assert.True(pptx.IndexOf("Segundo", StringComparison.Ordinal) < pptx.IndexOf("Décimo", StringComparison.Ordinal), pptx);

        Assert.Contains("Um texto só\n", Texto("a.odt", Zip(("content.xml", "<o:document-content xmlns:o=\"o\" xmlns:t=\"t\"><t:p>Um <t:span>texto</t:span> só</t:p></o:document-content>"))));
        Assert.Contains("fotos/praia.jpg", Texto("a.zip", Zip(("fotos/praia.jpg", "x"))));

        using var livro = new XLWorkbook();
        var aba = livro.AddWorksheet("Gastos");
        aba.Cell(1, 1).Value = "Café";
        aba.Cell(1, 3).Value = 12.5;
        var xlsx = new MemoryStream();
        livro.SaveAs(xlsx);
        Assert.Matches(@"--- Aba Gastos\nCafé \|  \| 12[.,]5\n", Texto("a.xlsx", xlsx.ToArray()));
    }

    [Fact]
    public void Pdf_com_texto_e_pdf_digitalizado()
    {
        var comTexto = Document.Create(d => d.Page(p => p.Content().Text("Contrato número 42"))).GeneratePdf();
        var lido = LeitorDeArquivos.Ler("a.pdf", comTexto);
        Assert.Contains("--- Página 1\nContrato número 42", lido.Texto);
        Assert.Empty(lido.Imagens);

        var foto = Placeholders.Image(200, 200);
        var digitalizado = Document.Create(d =>
        {
            for (var i = 0; i <= LeitorDeArquivos.MaximoDeImagens; i++) d.Page(p => p.Content().Image(foto));
        }).GeneratePdf();
        lido = LeitorDeArquivos.Ler("b.pdf", digitalizado);
        Assert.Equal(LeitorDeArquivos.MaximoDeImagens, lido.Imagens.Count);
        Assert.Equal("b.pdf, página 1", lido.Imagens[0].Nome);
        Assert.Contains(TipoDeArquivo.Detectar(lido.Imagens[0].Conteudo), new[] { "image/jpeg", "image/png" });
        Assert.Contains("digitalizada, não lida", lido.Texto);
    }

    [Fact]
    public void Email_formato_antigo_binario_e_arquivo_quebrado()
    {
        Assert.Contains("Assunto: Oi\n", Texto("a.eml", Encoding.UTF8.GetBytes("From: a@b.com\r\nSubject: Oi\r\n\r\nCorpo aqui")));
        byte[] doc = [0xD0, 0xCF, 0x11, 0xE0, 0, 1, 2, .. Encoding.Unicode.GetBytes("Relatório antigo"), 0, 0, 3];
        Assert.Contains("Relatório antigo", Texto("a.doc", doc));
        Assert.Contains("binário", Texto("a.bin", [1, 0, 2]));
        Assert.Contains("Não foi possível ler", Texto("a.pdf", Encoding.ASCII.GetBytes("%PDF-1.7 quebrado")));
        Assert.Contains("Não foi possível ler", Texto("a.docx", [0x50, 0x4B, 3, 4, 9, 9]));
    }
}
