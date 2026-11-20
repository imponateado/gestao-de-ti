namespace Gsti.Testes;

public class PlanejamentoMenuTest : TesteBase
{
    private static readonly string[] Ferramentas = ["/kanban", "/eisenhower", "/planner", "/ausencias", "/lembretes"];

    /// <summary>O trecho de um &lt;nav&gt; da página: o menu lateral (sem aria-label) ou a barra inferior.</summary>
    private static string Trecho(string corpo, string abertura)
    {
        var inicio = corpo.IndexOf(abertura, StringComparison.Ordinal);
        Assert.True(inicio >= 0, $"Não achou {abertura}");
        return corpo[inicio..corpo.IndexOf("</nav>", inicio, StringComparison.Ordinal)];
    }

    private static string[] Links(string trecho) =>
        Ferramentas.Where(url => trecho.Contains($"href=\"{url}\"")).ToArray();

    [Fact]
    public void Menu_planejamento_so_com_permissao()
    {
        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        var menu = Trecho(Get("/tarefas").AssertOk().Corpo, "<nav>");
        Assert.Equal(["/kanban", "/planner", "/ausencias", "/lembretes"], Links(menu));
    }

    [Fact]
    public void Gestor_ve_as_cinco_ferramentas()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        var menu = Trecho(Get("/tarefas").AssertOk().Corpo, "<nav>");
        Assert.Equal(Ferramentas, Links(menu));
    }

    [Fact]
    public void Barra_inferior_lista_as_ferramentas_permitidas()
    {
        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        var barra = Trecho(Get("/kanban").AssertOk().Corpo, "<nav class=\"barra-inferior\" aria-label=\"Planejamento\"");
        Assert.Equal(["/kanban", "/planner", "/ausencias", "/lembretes"], Links(barra));
        Assert.Contains("href=\"/kanban\" aria-current=\"page\"", barra);
        Assert.DoesNotContain("href=\"/planner\" aria-current", barra);
    }

    [Fact]
    public void Botao_flutuante_so_nas_telas_com_acao()
    {
        EntrarComo();
        Get("/lembretes").AssertSee("class=\"botao cheio flutuante\"", false).AssertSee("aria-label=\"Novo lembrete\"", false);
        Get("/eisenhower").AssertDontSee("flutuante", false);
    }
}
