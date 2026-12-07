using Gsti.Modelos;

namespace Gsti.Testes;

public class PlanejamentoMenuTest : TesteBase
{
    private static readonly string[] Ferramentas = ["/planner", "/ausencias", "/kanban", "/lembretes"];

    /// <summary>Ausências são só de administradores.</summary>
    private static readonly string[] SemAusencias = ["/planner", "/kanban", "/lembretes"];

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
        var menu = Trecho(Get("/kanban?visao=tabela").AssertOk().Corpo, "<nav aria-label=\"Principal\">");
        Assert.Equal(SemAusencias, Links(menu));
    }

    [Fact]
    public void Gestor_acha_o_eisenhower_numa_aba_do_kanban_e_nao_no_menu()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        var corpo = Get("/kanban?visao=tabela").AssertOk().Corpo;
        Assert.Equal(SemAusencias, Links(Trecho(corpo, "<nav aria-label=\"Principal\">")));
        Assert.DoesNotContain("href=\"/eisenhower\"", corpo);
        Assert.Contains("visao=eisenhower", corpo);
    }

    [Fact]
    public void Barra_inferior_lista_as_ferramentas_permitidas()
    {
        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        var barra = Trecho(Get("/kanban").AssertOk().Corpo, "<nav class=\"barra-inferior\" aria-label=\"Planejamento\"");
        Assert.Equal(SemAusencias, Links(barra));
        Assert.Contains("href=\"/kanban\" aria-current=\"page\"", barra);
        Assert.DoesNotContain("href=\"/planner\" aria-current", barra);
    }

    [Fact]
    public void Ausencias_tem_aba_propria_so_para_administradores_e_nao_tem_botao_no_planner()
    {
        EntrarComo();
        var corpo = Get("/planner").AssertOk().Corpo;
        Assert.Equal(Ferramentas, Links(Trecho(corpo, "<nav aria-label=\"Principal\">")));
        Assert.Contains("href=\"/ausencias\"", Trecho(corpo, "<nav aria-label=\"Principal\">"));
        Assert.DoesNotContain("<a class=\"botao\" href=\"/ausencias\">", corpo);
        Get("/ausencias").AssertOk().AssertSee("<a href=\"/ausencias\" title=\"Ausências\" aria-current=\"page\">", false);
    }

    [Fact]
    public void Aba_de_ausencias_so_com_permissao()
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = ["planner.ver"] });
        Banco.SaveChanges();
        EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);

        Assert.DoesNotContain("href=\"/ausencias\"", Trecho(Get("/planner").AssertOk().Corpo, "<nav aria-label=\"Principal\">"));
    }

    [Fact]
    public void Times_marcam_a_aba_de_que_fazem_parte()
    {
        EntrarComo();
        var times = Get("/times").AssertOk().AssertSee("<a href=\"/pessoas\" title=\"Pessoas\" aria-current=\"page\">", false).Corpo;
        Assert.Contains("<a href=\"/times\" aria-current=\"page\">Times (Squads)</a>", Trecho(times, "<nav class=\"sub\""));
        Assert.DoesNotContain("title=\"Times\"", Trecho(times, "<nav aria-label=\"Principal\">"));
    }

    [Fact]
    public void Perfis_ficam_em_configuracoes()
    {
        EntrarComo();
        foreach (var (url, nome) in new[] { ("/papeis", "Perfis") })
        {
            var corpo = Get(url).AssertOk().AssertSee("<a href=\"/configuracoes\" title=\"Configurações\" aria-current=\"page\">", false).Corpo;
            Assert.Contains($"<a href=\"{url}\" aria-current=\"page\">{nome}</a>", Trecho(corpo, "<nav class=\"sub\""));
            Assert.DoesNotContain($"title=\"{nome}\"", Trecho(corpo, "<nav aria-label=\"Principal\">"));
        }
    }

    [Fact]
    public void Emails_recebidos_sao_uma_aba_do_kanban_e_nao_do_menu()
    {
        EntrarComo();
        Assert.DoesNotContain("href=\"/emails\"", Trecho(Get("/kanban").Corpo, "<nav aria-label=\"Principal\">"));
        Get("/kanban").AssertSeeInOrder("Atividade", "Recebidos").AssertSee("href=\"/emails\">", false);
        // Na revisão, as abas do Kanban continuam no topo e o Kanban fica marcado no menu.
        Get("/emails").AssertOk().AssertSee("aria-current=\"page\" href=\"/emails\"", false)
            .AssertSee("<a href=\"/kanban\" title=\"Kanban\" aria-current=\"page\">", false);
    }

    [Fact]
    public void Botao_flutuante_so_nas_telas_com_acao()
    {
        EntrarComo();
        Get("/lembretes").AssertSee("class=\"botao cheio flutuante\"", false).AssertSee("aria-label=\"Novo lembrete\"", false);
        Get("/relatorios").AssertDontSee("flutuante", false);
    }
}
