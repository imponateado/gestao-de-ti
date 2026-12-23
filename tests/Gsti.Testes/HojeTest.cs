using Gsti.Controllers;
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
    public void O_que_mudou_hoje_vem_em_paginas()
    {
        EntrarComo();
        for (var i = 1; i <= RelatorioDoDia.PorPagina; i++)
        {
            Post("/tarefas", new { titulo = $"Tarefa {i:00}", status = "A fazer" });
        }
        // Uma página cheia não precisa de navegação.
        Get("/inicio").AssertOk().AssertSee("<strong>Tarefa 01</strong>", false).AssertDontSee("Página 1 de");

        Post("/tarefas", new { titulo = "Tarefa 11", status = "A fazer" });

        Get("/inicio?semana=2026-11-02").AssertOk().AssertSee("<strong>Tarefa 11</strong>", false).AssertDontSee("<strong>Tarefa 01</strong>", false)
            .AssertSee("Página 1 de 2").AssertDontSee("Página anterior")
            .AssertSee("/inicio?semana=2026-11-02&amp;pagina=2#mudou-hoje", false);
        Get("/inicio?pagina=2").AssertOk().AssertSee("<strong>Tarefa 01</strong>", false).AssertDontSee("<strong>Tarefa 11</strong>", false)
            .AssertSee("Página 2 de 2").AssertDontSee("Próxima página");
        // Fora do intervalo cai na página mais próxima.
        Get("/inicio?pagina=99").AssertOk().AssertSee("Página 2 de 2");
        Get("/inicio?pagina=-1").AssertOk().AssertSee("Página 1 de 2");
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

    [Fact]
    public void Emails_para_revisar_conta_conversas_como_a_aba_recebidos()
    {
        var eu = EntrarComo();
        var conexao = new Conexao
        {
            PessoaId = eu.Id, Provedor = "google", IdExterno = "g-1", Email = "eu@gmail.com",
            EscoposConcedidos = [.. Conexao.Escopos["google"]], Pasta = "Label_1",
        };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();
        EmailRecebido Email(string id, string? thread, string situacao = EmailRecebido.Pendente) => new()
        {
            ConexaoId = conexao.Id, IdExterno = id, ThreadId = thread, Impressao = EmailRecebido.ImpressaoDoId(id), Corpo = "x", Situacao = situacao,
        };
        // Uma conversa com três e-mails, um e-mail sem conversa e uma conversa já aprovada: duas para revisar.
        Banco.EmailsRecebidos.AddRange(Email("a1", "t-a"), Email("a2", "t-a"), Email("a3", "t-a"), Email("b1", null), Email("c1", "t-c", EmailRecebido.Aprovado));
        Banco.SaveChanges();

        Assert.Matches(@"<strong>2</strong> <span>E-mails para revisar</span>", Get("/inicio").AssertOk().AssertSee("conversas esperando aprovação").Corpo);
    }
}
