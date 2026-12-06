using System.Globalization;
using ClosedXML.Excel;
using Gsti.Controllers;
using Gsti.Infra;
using Gsti.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Gsti.Servicos;

/// <summary>As tarefas de um relatório: o filtro em texto ("Projeto: Portal · Sprint: 7"), quem gerou e quando.</summary>
public record RelatorioDeTarefas(string? Filtro, string GeradoPor, DateTime GeradoEm, List<Tarefa> Tarefas, IReadOnlyDictionary<int, string> Quadros);

/// <summary>
/// Os arquivos de Relatórios, todos gerados no servidor: a planilha (XLSX, ClosedXML) e o PDF (QuestPDF) das tarefas
/// do Kanban e da página da sprint. Status e triagem levam as mesmas cores nos dois formatos.
/// </summary>
public static class Exportacao
{
    public const string TipoXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string Sistema = "Gestão de Serviços de TI";

    private static readonly Dictionary<string, string> CorDoStatus = new()
    {
        ["Backlog"] = "#78909c", ["A fazer"] = "#546e7a", ["Em andamento"] = "#1976d2",
        ["Em revisão"] = "#7b1fa2", ["Pausada"] = "#ef6c00", ["Concluída"] = "#2e7d32",
    };

    private static string Cor(string status) => CorDoStatus.GetValueOrDefault(status, "#546e7a");

    /// <summary>A cor misturada com branco (fator 0 = a cor, 1 = branco): o fundo claro das células e dos selos.</summary>
    private static string Clarear(string hex, double fator)
    {
        int Canal(int i) => (int)Math.Round(Convert.ToInt32(hex.Substring(i, 2), 16) * (1 - fator) + 255 * fator);
        return $"#{Canal(1):x2}{Canal(3):x2}{Canal(5):x2}";
    }

    private static string Data(DateOnly? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";

    private static int? DiasDeAtraso(Tarefa t) => t.Atrasada() ? Relogio.Hoje.DayNumber - t.Prazo!.Value.DayNumber : null;

    private static double? Progresso(Tarefa t) => t.Checklist.Count == 0 ? null : (double)t.ChecklistFeitos() / t.Checklist.Count;

    private static string Gerado(DateTime em, string por) => $"Gerado em {em:dd/MM/yyyy 'às' HH:mm} por {por}";

    private static List<Tarefa> EmOrdem(IEnumerable<Tarefa> tarefas) => tarefas
        .OrderBy(t => Array.IndexOf(Tarefa.OrdemNaLista, t.Status)).ThenBy(t => t.Prazo ?? DateOnly.MaxValue).ThenBy(t => t.Id).ToList();

    // ------------------------------------------------------------------ XLSX

    private static readonly XLColor Tinta = XLColor.FromHtml("#263238");
    private static readonly XLColor Apagado = XLColor.FromHtml("#78909c");

    /// <summary>Título e subtítulo no alto da aba; devolve a próxima linha livre.</summary>
    private static int Cabecalho(IXLWorksheet aba, string titulo, params string?[] linhas)
    {
        aba.Cell(1, 1).Value = titulo;
        aba.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(16).Font.SetFontColor(Tinta);
        var linha = 2;
        foreach (var texto in linhas.Where(l => !string.IsNullOrEmpty(l)))
        {
            aba.Cell(linha, 1).Value = texto;
            aba.Cell(linha++, 1).Style.Font.SetFontColor(Apagado).Font.SetItalic();
        }
        return linha + 1;
    }

    /// <summary>Uma tabela do Excel (filtro e linhas zebradas) com o cabeçalho na linha dada; devolve a linha seguinte à última.</summary>
    private static int Tabela(IXLWorksheet aba, string nome, int linha, string[] colunas, int linhas, XLTableTheme tema)
    {
        for (var c = 0; c < colunas.Length; c++) aba.Cell(linha, c + 1).Value = colunas[c];
        // Tabela do Excel precisa de ao menos uma linha de dados.
        var tabela = aba.Range(linha, 1, linha + Math.Max(linhas, 1), colunas.Length).CreateTable(nome);
        tabela.Theme = tema;
        return linha + Math.Max(linhas, 1) + 1;
    }

    private static void Pintar(IXLCell celula, string hex)
    {
        celula.Style.Fill.SetBackgroundColor(XLColor.FromHtml(Clarear(hex, 0.78)));
        celula.Style.Font.SetFontColor(XLColor.FromHtml(hex)).Font.SetBold();
    }

    private static byte[] Salvar(XLWorkbook livro)
    {
        using var memoria = new MemoryStream();
        livro.SaveAs(memoria);
        return memoria.ToArray();
    }

    /// <summary>Duas abas: Tarefas (a lista, com filtro em todas as colunas) e Resumo (os números por status, pessoa e triagem).</summary>
    public static byte[] Planilha(RelatorioDeTarefas r)
    {
        using var livro = new XLWorkbook();
        livro.Properties.Author = r.GeradoPor;
        livro.Properties.Title = "Relatório de tarefas";
        livro.Style.Font.FontName = "Calibri";
        livro.Style.Font.FontSize = 11;
        var tarefas = EmOrdem(r.Tarefas);

        var aba = livro.Worksheets.Add("Tarefas");
        var inicio = Cabecalho(aba, "Relatório de tarefas", r.Filtro, Gerado(r.GeradoEm, r.GeradoPor), $"{tarefas.Count} {(tarefas.Count == 1 ? "tarefa" : "tarefas")}");
        string[] colunas = ["Nº", "Título", "Status", "Triagem", "Responsável", "Projeto", "Quadro", "Sprint", "Abertura", "Prazo", "Dias de atraso", "Tags", "Checklist", "Progresso"];
        double[] larguras = [8, 48, 15, 14, 22, 22, 16, 16, 12, 12, 10, 22, 14, 12];
        Tabela(aba, "Tarefas", inicio, colunas, tarefas.Count, XLTableTheme.TableStyleLight9);
        for (var c = 0; c < larguras.Length; c++) aba.Column(c + 1).Width = larguras[c];
        aba.Row(inicio).Height = 22;
        aba.Row(inicio).Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);

        for (var i = 0; i < tarefas.Count; i++)
        {
            var t = tarefas[i];
            var linha = aba.Row(inicio + 1 + i);
            linha.Cell(1).Value = t.Id;
            linha.Cell(1).Style.NumberFormat.Format = "0000";
            linha.Cell(2).Value = t.Titulo;
            linha.Cell(3).Value = t.Status;
            Pintar(linha.Cell(3), Cor(t.Status));
            if (t.NivelDaTriagem() is { } nivel)
            {
                linha.Cell(4).Value = nivel.Nome;
                Pintar(linha.Cell(4), nivel.Cor);
            }
            linha.Cell(5).Value = t.Responsavel?.Nome ?? "";
            linha.Cell(6).Value = t.Projeto?.Nome ?? "";
            linha.Cell(7).Value = t.QuadroId is { } q ? r.Quadros.GetValueOrDefault(q, "") : "";
            linha.Cell(8).Value = t.Sprint?.Nome ?? "";
            linha.Cell(9).Value = t.Abertura.ToDateTime(TimeOnly.MinValue);
            if (t.Prazo is { } prazo) linha.Cell(10).Value = prazo.ToDateTime(TimeOnly.MinValue);
            if (DiasDeAtraso(t) is { } dias)
            {
                linha.Cell(11).Value = dias;
                foreach (var celula in new[] { linha.Cell(10), linha.Cell(11) }) Pintar(celula, "#c62828");
            }
            linha.Cell(12).Value = string.Join(", ", t.Tags);
            linha.Cell(13).Value = t.ResumoDaChecklist() ?? "";
            if (Progresso(t) is { } progresso) linha.Cell(14).Value = progresso;
            // Concluída fica apagada: continua na lista, mas não chama atenção.
            if (t.Status == "Concluída") linha.Cells(1, 2).Style.Font.SetFontColor(Apagado);
        }
        var dados = aba.Range(inicio + 1, 1, inicio + Math.Max(tarefas.Count, 1), colunas.Length);
        dados.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        aba.Column(2).Style.Alignment.SetWrapText();
        aba.Columns(9, 10).Style.NumberFormat.Format = "dd/mm/yyyy";
        aba.Column(14).Style.NumberFormat.Format = "0%";
        if (tarefas.Count > 0)
        {
            aba.Range(inicio + 1, 14, inicio + tarefas.Count, 14).AddConditionalFormat().DataBar(XLColor.FromHtml("#66bb6a")).LowestValue().HighestValue();
        }
        aba.SheetView.FreezeRows(inicio);
        aba.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        aba.PageSetup.FitToPages(1, 0);
        aba.PageSetup.SetRowsToRepeatAtTop(inicio, inicio);

        Resumo(livro.Worksheets.Add("Resumo"), r, tarefas);
        aba.SetTabActive();
        return Salvar(livro);
    }

    private static void Resumo(IXLWorksheet aba, RelatorioDeTarefas r, List<Tarefa> tarefas)
    {
        var linha = Cabecalho(aba, "Resumo", r.Filtro, Gerado(r.GeradoEm, r.GeradoPor));

        // Os quatro números grandes, lado a lado.
        (string Nome, int Valor, string Cor)[] numeros =
        [
            ("Tarefas", tarefas.Count, "#263238"),
            ("Em aberto", tarefas.Count(t => t.Status != "Concluída"), "#1976d2"),
            ("Atrasadas", tarefas.Count(t => t.Atrasada()), "#c62828"),
            ("Concluídas", tarefas.Count(t => t.Status == "Concluída"), "#2e7d32"),
        ];
        for (var i = 0; i < numeros.Length; i++)
        {
            var (nome, valor, cor) = numeros[i];
            var numero = aba.Cell(linha, i * 2 + 1);
            numero.Value = valor;
            numero.Style.Font.SetFontSize(24).Font.SetBold().Font.SetFontColor(XLColor.FromHtml(cor)).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
            aba.Cell(linha + 1, i * 2 + 1).Value = nome;
            aba.Cell(linha + 1, i * 2 + 1).Style.Font.SetFontColor(Apagado);
        }
        aba.Row(linha).Height = 32;
        linha += 3;

        int Bloco(string titulo, string nome, string[] colunas, List<(string Rotulo, string? Cor, int[] Valores)> linhas)
        {
            aba.Cell(linha, 1).Value = titulo;
            aba.Cell(linha, 1).Style.Font.SetBold().Font.SetFontSize(13).Font.SetFontColor(Tinta);
            var cabecalho = linha + 1;
            var fim = Tabela(aba, nome, cabecalho, colunas, linhas.Count, XLTableTheme.TableStyleLight9);
            for (var i = 0; i < linhas.Count; i++)
            {
                var (rotulo, cor, valores) = linhas[i];
                aba.Cell(cabecalho + 1 + i, 1).Value = rotulo;
                if (cor is not null) Pintar(aba.Cell(cabecalho + 1 + i, 1), cor);
                for (var v = 0; v < valores.Length; v++) aba.Cell(cabecalho + 1 + i, v + 2).Value = valores[v];
            }
            if (linhas.Count > 0)
            {
                aba.Range(cabecalho + 1, 2, cabecalho + linhas.Count, 2).AddConditionalFormat().DataBar(XLColor.FromHtml("#64b5f6")).LowestValue().HighestValue();
            }
            return fim + 1;
        }

        int[] Contar(IEnumerable<Tarefa> grupo)
        {
            var lista = grupo.ToList();
            return [lista.Count, lista.Count(t => t.Status != "Concluída"), lista.Count(t => t.Atrasada()), lista.Count(t => t.Status == "Concluída")];
        }
        string[] colunasDeContagem = ["Tarefas", "Em aberto", "Atrasadas", "Concluídas"];

        linha = Bloco("Por status", "PorStatus", ["Status", "Tarefas"],
            Tarefa.OrdemNaLista.Select(s => (s, (string?)Cor(s), new[] { tarefas.Count(t => t.Status == s) })).ToList());
        linha = Bloco("Por responsável", "PorResponsavel", ["Responsável", .. colunasDeContagem],
            tarefas.GroupBy(t => t.Responsavel?.Nome ?? "Sem responsável").OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                .Select(g => (g.Key, (string?)null, Contar(g))).ToList());
        Bloco("Por triagem", "PorTriagem", ["Triagem", .. colunasDeContagem],
            [.. Tarefa.Triagens.Select(n => (n.Nome, (string?)n.Cor, Contar(tarefas.Where(t => t.Triagem == n.Nome)))),
             ("Sem triagem", null, Contar(tarefas.Where(t => t.NivelDaTriagem() is null)))]);

        aba.Column(1).Width = 26;
        for (var c = 2; c <= 8; c++) aba.Column(c).Width = 13;
    }

    /// <summary>A página da sprint numa aba: uma linha por tarefa ou item, desta sprint e da próxima, por pessoa.</summary>
    public static byte[] Planilha(SprintController.Tela tela, string geradoPor, DateTime geradoEm)
    {
        using var livro = new XLWorkbook();
        livro.Properties.Author = geradoPor;
        livro.Properties.Title = tela.Sprint.Nome;
        livro.Style.Font.FontName = "Calibri";
        var aba = livro.Worksheets.Add("Sprint");
        var inicio = Cabecalho(aba, $"{tela.Sprint.Nome} · {tela.Sprint.Periodo()}", tela.Sprint.Objetivo is { } objetivo ? "Objetivo: " + objetivo : null,
            $"{tela.Sprint.Situacao()} · {Gerado(geradoEm, geradoPor)}");

        var linhas = Linhas(tela).ToList();
        Tabela(aba, "Sprint", inicio, ["Sprint", "Período", "Pessoa", "Tipo", "Nº", "O que tem", "Status"], linhas.Count, XLTableTheme.TableStyleLight9);
        for (var i = 0; i < linhas.Count; i++)
        {
            var (sprint, pessoa, tarefa, texto, status) = linhas[i];
            var linha = aba.Row(inicio + 1 + i);
            linha.Cell(1).Value = sprint.Nome;
            linha.Cell(2).Value = sprint.Periodo();
            linha.Cell(3).Value = pessoa;
            linha.Cell(4).Value = tarefa is null ? "Item" : "Tarefa";
            if (tarefa is not null)
            {
                linha.Cell(5).Value = tarefa.Id;
                linha.Cell(5).Style.NumberFormat.Format = "0000";
            }
            linha.Cell(6).Value = texto;
            linha.Cell(7).Value = status;
            Pintar(linha.Cell(7), CorDoStatus.TryGetValue(status, out var cor) ? cor : status == "Feito" ? CorDoStatus["Concluída"] : "#546e7a");
        }
        double[] larguras = [16, 18, 22, 10, 8, 60, 16];
        for (var c = 0; c < larguras.Length; c++) aba.Column(c + 1).Width = larguras[c];
        aba.Column(6).Style.Alignment.SetWrapText();
        aba.SheetView.FreezeRows(inicio);
        aba.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        aba.PageSetup.FitToPages(1, 0);
        return Salvar(livro);
    }

    /// <summary>As linhas da página da sprint, na ordem da tela: coluna (esta, próxima), pessoa, tarefas e depois itens.</summary>
    private static IEnumerable<(Sprint Sprint, string Pessoa, Tarefa? Tarefa, string Texto, string Status)> Linhas(SprintController.Tela tela)
    {
        foreach (var coluna in new[] { tela.Atual, tela.Proxima }.Where(c => c.Sprint is not null))
        {
            foreach (var fila in tela.Filas)
            {
                var nome = fila.Pessoa?.Nome ?? "Sem responsável";
                foreach (var t in coluna.Tarefas[fila.PessoaId]) yield return (coluna.Sprint!, nome, t, t.Titulo, t.Status);
                foreach (var item in coluna.Itens[fila.PessoaId]) yield return (coluna.Sprint!, nome, null, item.Texto, item.Situacao);
            }
        }
    }

    // ------------------------------------------------------------------ PDF

    private const string TintaPdf = "#263238";
    private const string ApagadoPdf = "#78909c";
    private const string Linha = "#e0e4e8";

    /// <summary>A licença comunitária do QuestPDF (gratuita para pessoas e empresas pequenas), uma vez só.</summary>
    static Exportacao() => QuestPDF.Settings.License = LicenseType.Community;

    /// <summary>A folha deitada, com cabeçalho (título e filtro) e rodapé (quem gerou e a página) em todas as páginas.</summary>
    private static byte[] Pdf(string titulo, string? subtitulo, string gerado, Action<ColumnDescriptor> conteudo) => Document.Create(doc => doc.Page(pagina =>
    {
        pagina.Size(PageSizes.A4.Landscape());
        pagina.Margin(1.2f, Unit.Centimetre);
        pagina.DefaultTextStyle(x => x.FontSize(9).FontColor(TintaPdf));
        pagina.Header().PaddingBottom(10).BorderBottom(1.5f).BorderColor(TintaPdf).PaddingBottom(6).Row(linha =>
        {
            linha.RelativeItem().Column(c =>
            {
                c.Item().Text(titulo).FontSize(18).Bold();
                if (subtitulo is not null) c.Item().Text(subtitulo).FontSize(10).FontColor(ApagadoPdf);
            });
            linha.ConstantItem(220).AlignRight().AlignBottom().Text(Sistema).FontSize(9).FontColor(ApagadoPdf);
        });
        pagina.Content().Column(c => { c.Spacing(12); conteudo(c); });
        pagina.Footer().PaddingTop(6).BorderTop(0.5f).BorderColor(Linha).PaddingTop(4).Row(linha =>
        {
            linha.RelativeItem().Text(gerado).FontSize(8).FontColor(ApagadoPdf);
            linha.ConstantItem(120).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(8).FontColor(ApagadoPdf));
                t.Span("Página ");
                t.CurrentPageNumber();
                t.Span(" de ");
                t.TotalPages();
            });
        });
    })).GeneratePdf();

    /// <summary>Um selo colorido (status, "Atrasada").</summary>
    private static void Selo(IContainer c, string texto, string cor) =>
        c.AlignLeft().AlignTop().Background(Clarear(cor, 0.85)).PaddingVertical(1).PaddingHorizontal(5).Text(texto).FontSize(7.5f).Bold().FontColor(cor);

    // ShowEntire: a linha não se parte entre duas páginas.
    private static IContainer Celula(IContainer c) => c.ShowEntire().BorderBottom(0.5f).BorderColor(Linha).PaddingVertical(5).PaddingHorizontal(4);

    /// <summary>Os números grandes do topo.</summary>
    private static void Numeros(ColumnDescriptor coluna, params (string Nome, int Valor, string Cor)[] numeros) => coluna.Item().Row(linha =>
    {
        linha.Spacing(10);
        foreach (var (nome, valor, cor) in numeros)
        {
            linha.RelativeItem().Border(0.5f).BorderColor(Linha).Background("#fafbfc").Padding(10).Column(c =>
            {
                c.Item().Text(valor.ToString(CultureInfo.InvariantCulture)).FontSize(22).Bold().FontColor(cor);
                c.Item().Text(nome).FontColor(ApagadoPdf);
            });
        }
    });

    /// <summary>Resumo no topo e, depois, uma tabela por status (o cabeçalho dela se repete quando a tabela vira a página).</summary>
    public static byte[] Pdf(RelatorioDeTarefas r)
    {
        var tarefas = EmOrdem(r.Tarefas);
        return Pdf("Relatório de tarefas", r.Filtro ?? "Todas as tarefas que você vê", Gerado(r.GeradoEm, r.GeradoPor), coluna =>
        {
            Numeros(coluna,
                ("Tarefas", tarefas.Count, TintaPdf),
                ("Em aberto", tarefas.Count(t => t.Status != "Concluída"), "#1976d2"),
                ("Atrasadas", tarefas.Count(t => t.Atrasada()), "#c62828"),
                ("Concluídas", tarefas.Count(t => t.Status == "Concluída"), "#2e7d32"));

            if (tarefas.Count == 0)
            {
                coluna.Item().PaddingTop(20).AlignCenter().Text("Nenhuma tarefa com estes filtros.").FontColor(ApagadoPdf);
                return;
            }

            foreach (var grupo in tarefas.GroupBy(t => t.Status))
            {
                // EnsureSpace: o título do status não fica sozinho no pé da página.
                coluna.Item().EnsureSpace(90).Column(secao =>
                {
                    secao.Item().PaddingBottom(4).Row(titulo =>
                    {
                        titulo.ConstantItem(4).Background(Cor(grupo.Key));
                        titulo.ConstantItem(8);
                        titulo.RelativeItem().Text(t =>
                        {
                            t.Span(grupo.Key).FontSize(12).Bold();
                            t.Span($"  {grupo.Count()}").FontSize(10).FontColor(ApagadoPdf);
                        });
                    });
                    secao.Item().Table(tabela =>
                    {
                        tabela.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(38);   // Nº
                            c.RelativeColumn(5);    // Título
                            c.RelativeColumn(1.6f); // Triagem
                            c.RelativeColumn(2);    // Responsável
                            c.RelativeColumn(2);    // Projeto · quadro
                            c.RelativeColumn(1.4f); // Sprint
                            c.RelativeColumn(1.6f); // Prazo
                            c.RelativeColumn(1.2f); // Checklist
                            c.RelativeColumn(1.8f); // Tags
                        });
                        tabela.Header(h =>
                        {
                            foreach (var nome in new[] { "Nº", "Título", "Triagem", "Responsável", "Projeto", "Sprint", "Prazo", "Checklist", "Tags" })
                            {
                                h.Cell().Background("#f1f3f5").PaddingVertical(4).PaddingHorizontal(4).Text(nome).FontSize(8).Bold().FontColor(ApagadoPdf);
                            }
                        });
                        foreach (var t in grupo)
                        {
                            var apagada = t.Status == "Concluída";
                            tabela.Cell().Element(Celula).Text(t.Numero()).FontColor(ApagadoPdf);
                            tabela.Cell().Element(Celula).Text(t.Titulo).FontColor(apagada ? ApagadoPdf : TintaPdf);
                            tabela.Cell().Element(Celula).Element(c =>
                            {
                                if (t.NivelDaTriagem() is not { } nivel) { c.Text("—").FontColor(ApagadoPdf); return; }
                                c.Row(linha =>
                                {
                                    linha.Spacing(4);
                                    linha.ConstantItem(7).PaddingTop(2.5f).Height(7).Background(nivel.Cor);
                                    linha.RelativeItem().Text(nivel.Nome);
                                });
                            });
                            tabela.Cell().Element(Celula).Text(t.Responsavel?.Nome ?? "—");
                            var quadro = t.QuadroId is { } q ? r.Quadros.GetValueOrDefault(q) : null;
                            tabela.Cell().Element(Celula).Text(t.Projeto is null ? "—" : quadro is null ? t.Projeto.Nome : $"{t.Projeto.Nome} · {quadro}");
                            tabela.Cell().Element(Celula).Text(t.Sprint?.Nome ?? "—");
                            tabela.Cell().Element(Celula).Column(c =>
                            {
                                c.Item().Text(Data(t.Prazo)).FontColor(t.Atrasada() ? "#c62828" : TintaPdf).SemiBold();
                                if (DiasDeAtraso(t) is { } dias) c.Item().Text($"atrasada há {dias} {(dias == 1 ? "dia" : "dias")}").FontSize(7.5f).FontColor("#c62828");
                            });
                            tabela.Cell().Element(Celula).Text(t.Checklist.Count == 0 ? "—" : $"{t.ChecklistFeitos()}/{t.Checklist.Count}");
                            tabela.Cell().Element(Celula).Text(t.Tags.Count == 0 ? "—" : string.Join(", ", t.Tags)).FontColor(ApagadoPdf);
                        }
                    });
                });
            }
        });
    }

    /// <summary>A página da sprint: uma linha por pessoa, com o que ela tem nesta sprint e na próxima.</summary>
    public static byte[] Pdf(SprintController.Tela tela, string geradoPor, DateTime geradoEm)
    {
        var sprint = tela.Sprint;
        var subtitulo = $"{sprint.Periodo()} · {sprint.Situacao()}" + (sprint.Objetivo is { } objetivo ? $" · Objetivo: {objetivo}" : "");
        var todas = tela.Atual.Tarefas.SelectMany(g => g).ToList();
        return Pdf(sprint.Nome, subtitulo, Gerado(geradoEm, geradoPor), coluna =>
        {
            Numeros(coluna,
                ("Tarefas nesta sprint", todas.Count, TintaPdf),
                ("Em aberto", todas.Count(t => t.Status != "Concluída"), "#1976d2"),
                ("Atrasadas", todas.Count(t => t.Atrasada()), "#c62828"),
                ("Concluídas", todas.Count(t => t.Status == "Concluída"), "#2e7d32"));

            if (tela.Filas.Count == 0)
            {
                coluna.Item().PaddingTop(20).AlignCenter().Text("Nada nesta sprint nem na próxima ainda.").FontColor(ApagadoPdf);
                return;
            }

            coluna.Item().Table(tabela =>
            {
                tabela.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(1.3f);
                    c.RelativeColumn(3);
                    c.RelativeColumn(3);
                });
                tabela.Header(h =>
                {
                    h.Cell().Background("#f1f3f5").Padding(5).Text("Pessoa").Bold().FontColor(ApagadoPdf);
                    foreach (var c in new[] { tela.Atual, tela.Proxima })
                    {
                        h.Cell().Background("#f1f3f5").Padding(5).Text(c.Sprint is null ? $"{c.Titulo} (não há)" : $"{c.Titulo} · {c.Sprint.Nome} ({c.Sprint.Periodo()})").Bold().FontColor(ApagadoPdf);
                    }
                });
                foreach (var fila in tela.Filas)
                {
                    tabela.Cell().Element(Celula).Text(fila.Pessoa?.Nome ?? "Sem responsável").SemiBold();
                    foreach (var c in new[] { tela.Atual, tela.Proxima })
                    {
                        tabela.Cell().Element(Celula).Column(lista =>
                        {
                            lista.Spacing(3);
                            var tarefas = c.Tarefas[fila.PessoaId].ToList();
                            var itens = c.Itens[fila.PessoaId].ToList();
                            if (tarefas.Count + itens.Count == 0) lista.Item().Text("—").FontColor(ApagadoPdf);
                            foreach (var t in tarefas)
                            {
                                lista.Item().Row(linha =>
                                {
                                    linha.Spacing(6);
                                    linha.RelativeItem().Text(texto =>
                                    {
                                        texto.Span($"#{t.Numero()} ").FontColor(ApagadoPdf);
                                        texto.Span(t.Titulo);
                                    });
                                    linha.AutoItem().Element(s => Selo(s, t.Status.ToUpperInvariant(), Cor(t.Status)));
                                });
                            }
                            foreach (var item in itens)
                            {
                                lista.Item().Row(linha =>
                                {
                                    linha.Spacing(6);
                                    linha.RelativeItem().Text("• " + item.Texto);
                                    linha.AutoItem().Element(s => Selo(s, item.Situacao.ToUpperInvariant(), item.Feito ? CorDoStatus["Concluída"] : "#546e7a"));
                                });
                            }
                        });
                    }
                }
            });
        });
    }
}
