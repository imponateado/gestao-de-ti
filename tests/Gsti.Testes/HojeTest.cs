using Gsti.Infra;
using Gsti.Modelos;

namespace Gsti.Testes;

public class HojeTest : TesteBase
{
    /// <summary>A linha de uma tarefa no resumo do dia (do número até o fim do item).</summary>
    private static string Linha(string corpo, string titulo)
    {
        var inicio = corpo.IndexOf($"<strong>{titulo}</strong>", StringComparison.Ordinal);
        Assert.True(inicio >= 0, $"«{titulo}» não está no resumo do dia");
        return corpo[inicio..corpo.IndexOf("</li>", inicio, StringComparison.Ordinal)];
    }

    [Fact]
    public void Mostra_so_os_indicadores_que_pedem_acao()
    {
        EntrarComo();
        Post("/tarefas", new { titulo = "Trocar toner", status = "A fazer" });
        var toner = Banco.Tarefas.Single();
        PutJson($"/tarefas/{toner.Id}", new { status = "Concluída" });
        var ssl = CriarTarefa("Renovar SSL", extra: t => t.Prazo = Relogio.Hoje);
        // Mudança de status que não é para Concluída: não pode contar em "Concluídas hoje".
        PutJson($"/tarefas/{ssl.Id}", new { status = "Em andamento" });
        CriarTarefa("Backup", "Em andamento", t => t.Prazo = Relogio.Hoje.AddDays(-2));
        // De ontem: não conta como aberta hoje.
        CriarTarefa("Antiga", extra: t => t.CreatedAt = Relogio.Agora.AddDays(-1));

        var corpo = Get("/inicio").AssertOk().AssertDontSee("<span>Em andamento</span>", false).AssertDontSee("Mensagens hoje").Corpo;

        void Indicador(int valor, string nome) => Assert.Matches($@"<strong>{valor}</strong> <span>{nome}</span>", corpo);
        Indicador(3, "Abertas hoje");
        Indicador(1, "Concluídas hoje");
        Indicador(1, "Vencem hoje");
        Indicador(1, "Atrasadas");
    }

    [Fact]
    public void Resume_o_dia_em_uma_linha_por_tarefa()
    {
        EntrarComo();
        Post("/tarefas", new { titulo = "Trocar toner", status = "A fazer" });
        var toner = Banco.Tarefas.Single();
        PutJson($"/tarefas/{toner.Id}", new { status = "Em andamento" });
        PutJson($"/tarefas/{toner.Id}", new { status = "Concluída" });
        Post($"/tarefas/{toner.Id}/mensagens", new { texto = "Trocado" });
        Post($"/tarefas/{toner.Id}/mensagens", new { texto = "Testado" });
        var antiga = CriarTarefa("Antiga com conversa", extra: t => t.CreatedAt = Relogio.Agora.AddDays(-3));
        Post($"/tarefas/{antiga.Id}/mensagens", new { texto = "Alguma novidade?" });

        var corpo = Get("/inicio").AssertOk()
            // Os eventos soltos não aparecem: só o saldo de cada tarefa.
            .AssertDontSee("Status: A fazer → Em andamento").AssertDontSee("Tarefa aberta.").Corpo;

        var linha = Linha(corpo, "Trocar toner");
        Assert.Contains("A fazer → Concluída", linha);
        Assert.Contains("aberta hoje", linha);
        Assert.Contains("2 mensagens", linha);

        var outra = Linha(corpo, "Antiga com conversa");
        Assert.Contains("1 mensagem", outra);
        Assert.DoesNotContain("→", outra);
        Assert.DoesNotContain("aberta hoje", outra);
    }

    [Fact]
    public void Ida_e_volta_de_status_sem_conversa_nao_e_importante()
    {
        EntrarComo();
        var vaivem = CriarTarefa("Vai e volta", extra: t => t.CreatedAt = Relogio.Agora.AddDays(-1));
        PutJson($"/tarefas/{vaivem.Id}", new { status = "Em andamento" });
        PutJson($"/tarefas/{vaivem.Id}", new { status = "A fazer" });

        Get("/inicio").AssertOk().AssertDontSee("Vai e volta").AssertSee("Nada importante mudou hoje nas suas tarefas.");
    }

    [Fact]
    public void So_conta_as_tarefas_que_a_pessoa_ve()
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        var eu = EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);
        var alheia = CriarTarefa("Segredo de outro");
        Banco.Mensagens.Add(new Mensagem { TarefaId = alheia.Id, Texto = "Senha do roteador", AutorNome = "Outro" });
        Banco.SaveChanges();

        Get("/inicio").AssertOk().AssertSee("<strong>1</strong> <span>Abertas hoje</span>", false)
            .AssertDontSee("Segredo de outro").AssertDontSee("E-mails para revisar");
    }

    [Fact]
    public void Sem_tarefas_ver_nao_entra_e_a_raiz_leva_a_outra_tela()
    {
        Banco.Papeis.Add(new Papel { Nome = "Só e-mail", Permissoes = ["emails.usar"] });
        Banco.SaveChanges();
        EntrarComo("Bia", "bia@exemplo.com", "Só e-mail", admin: false);

        Get("/inicio").AssertForbidden();
        Get("/").AssertRedirect("/emails");
    }

    [Fact]
    public void Destaca_so_os_alertas_que_nao_estao_zerados()
    {
        EntrarComo();
        CriarTarefa("Backup", extra: t => t.Prazo = Relogio.Hoje.AddDays(-1));

        var corpo = Get("/inicio").AssertOk().Corpo;
        Assert.Matches(@"class=""hoje-indicador alerta"">\s*<a href=""/kanban\?visao=tabela""><strong>1</strong> <span>Atrasadas</span>", corpo);
        Assert.Matches(@"class=""hoje-indicador"">\s*<a href=""/kanban\?visao=calendario""><strong>0</strong> <span>Vencem hoje</span>", corpo);
    }

    [Fact]
    public void Dia_sem_nada_mostra_o_estado_vazio_num_card_do_inicio()
    {
        EntrarComo();

        Get("/inicio").AssertOk()
            .AssertSee("Nada importante mudou hoje nas suas tarefas.")
            .AssertSee("<a href=\"/inicio\" title=\"Início\" aria-current=\"page\">", false)
            .AssertSeeInOrder("O que mudou hoje", "Indicadores da semana");
        Get("/hoje").AssertNotFound();
    }
}
