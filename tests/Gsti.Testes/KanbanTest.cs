using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class KanbanTest : TesteBase
{
    /// <summary>Papel com exatamente estas permissões e uma pessoa (não admin) que entra com ele.</summary>
    private Pessoa EntrarComPapel(params string[] permissoes)
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = [.. permissoes] });
        Banco.SaveChanges();
        return EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);
    }

    [Fact]
    public void Mostra_uma_coluna_por_status_com_contador()
    {
        EntrarComo();
        CriarTarefa("Trocar toner");
        CriarTarefa("Instalar VPN");
        CriarTarefa("Revisar backup", "Em revisão");

        Get("/kanban").AssertOk()
            .AssertSeeInOrder("Backlog", "A fazer", "Em andamento", "Em revisão", "Pausada", "Concluída")
            .AssertSee("data-contador=\"2\"", false)
            .AssertSee("data-contador=\"1\"", false)
            .AssertSee("Trocar toner").AssertSee("Revisar backup");
    }

    [Fact]
    public void Concluida_mostra_so_os_ultimos_14_dias()
    {
        EntrarComo();
        var antiga = CriarTarefa("Antiga concluída", "Concluída");
        var recente = CriarTarefa("Recente concluída", "Concluída");
        Banco.RegistrarEvento(antiga.Id, "Status: Em andamento → Concluída");
        Banco.RegistrarEvento(recente.Id, "Status: Em revisão → Concluída");
        Banco.Mensagens.Where(m => m.TarefaId == antiga.Id).ExecuteUpdate(s => s.SetProperty(m => m.CreatedAt, Relogio.Agora.AddDays(-20)));
        Banco.Mensagens.Where(m => m.TarefaId == recente.Id).ExecuteUpdate(s => s.SetProperty(m => m.CreatedAt, Relogio.Agora.AddDays(-1)));

        Get("/kanban").AssertOk().AssertSee("Recente concluída").AssertDontSee("Antiga concluída");
    }

    [Fact]
    public void Modal_leva_relacionada_que_nao_esta_no_quadro()
    {
        EntrarComo();
        var aberta = CriarTarefa("Aberta");
        var antiga = CriarTarefa("Antiga concluída", "Concluída");
        Banco.Relacionar(aberta, antiga);
        Banco.Tarefas.Where(t => t.Id == antiga.Id).ExecuteUpdate(s => s.SetProperty(t => t.UpdatedAt, Relogio.Agora.AddDays(-20)));

        // Sem ela no data-editar, salvar o modal desfaria a relação.
        Get("/kanban").AssertOk().AssertDontSee("Antiga concluída")
            .AssertSee($"&quot;relacionadas&quot;:[{antiga.Id}]", false);
    }

    [Fact]
    public void So_tarefas_visiveis()
    {
        var eu = EntrarComPapel("tarefas.ver", "tarefas.editar");
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);
        CriarTarefa("De outro");

        Get("/kanban").AssertOk().AssertSee("Minha").AssertDontSee("De outro");
    }

    [Fact]
    public void Filtra_por_responsavel_e_importantes()
    {
        EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        CriarTarefa("Do Bruno", extra: t => t.ResponsavelId = bruno.Id);
        CriarTarefa("Importante sem dono", extra: t => t.Importante = true);

        Get($"/kanban?responsavel_id={bruno.Id}").AssertOk().AssertSee("Do Bruno").AssertDontSee("Importante sem dono");
        Get("/kanban?importantes=1").AssertOk().AssertSee("Importante sem dono").AssertDontSee("Do Bruno");
    }

    [Fact]
    public void Cards_arrastaveis_apontam_para_a_tarefa()
    {
        EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        var triagem = Banco.Triagens.First();
        var tarefa = CriarTarefa("Trocar toner", extra: t => (t.ResponsavelId, t.TriagemId) = (bruno.Id, triagem.Id));
        Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = "Oi" });
        Banco.SaveChanges();

        Get("/kanban").AssertOk()
            .AssertSee("title=\"Bruno\"", false).AssertSee("Triagem: " + triagem.Titulo).AssertSee("title=\"1 mensagem\"", false)
            .AssertSee($"data-arrastavel data-url=\"/tarefas/{tarefa.Id}\"", false)
            .AssertSee("data-soltar data-campo=\"status\" data-valor=\"Em andamento\"", false)
            .AssertSee("<dialog id=\"mover\"", false);
    }

    [Fact]
    public void Sem_editar_os_cards_nao_sao_arrastaveis()
    {
        var eu = EntrarComPapel("tarefas.ver");
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);

        Get("/kanban").AssertOk().AssertSee("Minha").AssertDontSee("data-arrastavel", false).AssertDontSee("Mover para");
    }

    [Fact]
    public void Sem_tarefas_ver_e_proibido()
    {
        EntrarComPapel("planner.ver");

        Get("/kanban").AssertForbidden();
        Get("/kanban/tarefas.csv").AssertForbidden();
    }

    [Fact]
    public void Tabela_do_kanban_mostra_as_concluidas_antigas()
    {
        EntrarComo();
        CriarTarefa("Concluída faz tempo", "Concluída", t => t.UpdatedAt = Relogio.Agora.AddDays(-60));

        Get("/kanban?visao=tabela").AssertOk().AssertSee("Concluída faz tempo").AssertDontSee("title=\"Tarefas\"", false);
        Get("/kanban").AssertDontSee("Concluída faz tempo");
    }

    [Fact]
    public void Menu_mostra_o_kanban_no_grupo_planejamento()
    {
        EntrarComo();

        Get("/kanban?visao=tabela").AssertOk().AssertSeeInOrder("Planejamento", "Kanban").AssertSee("href=\"/kanban\"", false);
    }

    [Fact]
    public void Abas_das_visoes_levam_os_filtros()
    {
        EntrarComo();

        Get("/kanban?importantes=1&visao=gantt").AssertOk()
            .AssertSeeInOrder("Quadro", "Lista", "Tabela", "Calendário", "Gantt", "Atividade")
            .AssertSee("href=\"/kanban?visao=tabela&amp;importantes=1\"", false)
            .AssertSee("aria-current=\"page\" href=\"/kanban?visao=gantt&amp;importantes=1\"", false)
            .AssertDontSee("tarefas.csv", false);
    }

    [Theory]
    [InlineData("lista")]
    [InlineData("tabela")]
    public void Lista_e_tabela_mostram_as_tarefas_com_o_status(string visao)
    {
        EntrarComo();
        CriarTarefa("Trocar toner", "Em revisão");

        Get($"/kanban?visao={visao}").AssertOk().AssertSee("Trocar toner").AssertSee("Em revisão").AssertDontSee("class=\"quadro-coluna\"", false);
    }

    [Fact]
    public void Calendario_poe_a_tarefa_no_dia_do_prazo()
    {
        EntrarComo();
        CriarTarefa("Renovar SSL", extra: t => t.Prazo = new DateOnly(2026, 11, 24));
        CriarTarefa("Backup mensal");

        var corpo = Get("/kanban?visao=calendario&mes=2026-11").AssertOk()
            .AssertSee("Novembro de 2026").AssertSeeInOrder("Renovar SSL", "Sem prazo:", "Backup mensal").Corpo;
        // Uma no dia do prazo e a sem prazo na linha embaixo do mês.
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(corpo, "class=\"visao-evento").Count);
        var dia24 = corpo.IndexOf("data-dia=\"2026-11-24\"");
        Assert.InRange(corpo.IndexOf("Renovar SSL"), dia24, corpo.IndexOf("data-dia=\"2026-11-25\""));
    }

    [Fact]
    public void Gantt_desenha_da_abertura_ao_prazo()
    {
        EntrarComo();
        var hoje = Relogio.Hoje;
        CriarTarefa("Migrar wiki", extra: t => (t.Abertura, t.Prazo) = (hoje.AddDays(-3), hoje.AddDays(1)));
        CriarTarefa("Sem prazo");

        // Começa no dia 1 da faixa (a primeira abertura) e ocupa 5 dias, na primeira linha de tarefas.
        Get("/kanban?visao=gantt").AssertOk()
            .AssertSee("Migrar wiki").AssertSee("grid-row: 2; grid-column: 2 / span 5", false)
            // Hoje é a quarta coluna de dias: faixa da altura toda (cabeçalho + 2 linhas).
            .AssertSee("class=\"gantt-faixa hoje\" style=\"grid-column: 5; grid-row: 1 / span 3\"", false)
            // A sem prazo também aparece, tracejada, da abertura até hoje.
            .AssertSee("Sem prazo").AssertSee("sem-prazo", false).AssertSee("· sem prazo");
    }

    [Fact]
    public void Gantt_sempre_mostra_hoje_mesmo_com_tarefa_antiga()
    {
        EntrarComo();
        var hoje = Relogio.Hoje;
        // Aberta há 90 dias e vencida há 30: antes, a janela começava lá atrás e hoje sumia da tela.
        CriarTarefa("Antiga atrasada", extra: t => (t.Abertura, t.Prazo) = (hoje.AddDays(-90), hoje.AddDays(-30)));
        CriarTarefa("Entrega próxima", extra: t => (t.Abertura, t.Prazo) = (hoje, hoje.AddDays(10)));

        var corpo = Get("/kanban?visao=gantt").AssertOk()
            // Vai até a entrega, mas mostra no mínimo as próximas duas semanas.
            .AssertSee($"De {hoje.AddDays(-14):dd/MM/yyyy} a {hoje.AddDays(13):dd/MM/yyyy}".Replace('-', '/'))
            .AssertSee("class=\"gantt-faixa hoje\"", false)
            // A antiga fica como um toco atrasado no primeiro dia, com a seta de que vem de antes.
            .AssertSee("grid-row: 2; grid-column: 2 / span 1", false).Corpo;
        Assert.Matches(@"gantt-barra vencendo[^>]*grid-row: 2; grid-column: 2 / span 1[^>]*><svg class=""icone"" aria-hidden=""true""><use href=""#i-antes""/></svg>", corpo);
        // A próxima começa hoje (coluna 16) e vai até a entrega, 10 dias depois.
        Assert.Contains("grid-row: 3; grid-column: 16 / span 11", corpo);
    }

    [Fact]
    public void Atividade_mostra_os_eventos_mais_recentes_das_tarefas_do_quadro()
    {
        EntrarComo();
        Post("/tarefas", new { titulo = "Trocar toner", status = "A fazer" });
        var tarefa = Banco.Tarefas.Single();
        PutJson($"/tarefas/{tarefa.Id}", new { status = "Em andamento" });

        Get("/kanban?visao=atividade").AssertOk()
            .AssertSeeInOrder("Status: A fazer → Em andamento", "Tarefa aberta.")
            .AssertSee("Trocar toner");
    }

    [Fact]
    public void Csv_exporta_as_tarefas_filtradas_para_a_planilha()
    {
        EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        CriarTarefa("Trocar toner; 2º andar", extra: t => (t.ResponsavelId, t.Prazo) = (bruno.Id, new DateOnly(2026, 11, 24)));
        CriarTarefa("=HYPERLINK(\"x\")", extra: t => t.ResponsavelId = bruno.Id);
        CriarTarefa("De outro");

        var resposta = Get($"/kanban/tarefas.csv?responsavel_id={bruno.Id}").AssertOk();
        Assert.StartsWith("text/csv", resposta.Cabecalho("Content-Type"));
        Assert.Contains("attachment", resposta.Cabecalho("Content-Disposition"));
        var linhas = resposta.Corpo.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Número;Título;Status;Triagem;Importante;Responsável;Projeto;Sprint;Abertura;Prazo;Atrasada;Tags;Checklist", linhas[0]);
        Assert.Equal(3, linhas.Length);
        Assert.Contains(linhas, l => l.Contains("\"Trocar toner; 2º andar\";A fazer;;Não;Bruno;;;") && l.Contains(";24/11/2026;"));
        // Fórmula não vira fórmula no Excel.
        Assert.Contains(linhas, l => l.Contains("\"'=HYPERLINK(\"\"x\"\")\""));
        Assert.DoesNotContain(linhas, l => l.Contains("De outro"));
    }

    [Fact]
    public void Csv_so_com_as_tarefas_visiveis_e_com_permissao()
    {
        var eu = EntrarComPapel("tarefas.ver");
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);
        CriarTarefa("De outro");

        Get("/kanban/tarefas.csv").AssertOk().AssertSee("Minha").AssertDontSee("De outro");
    }

    [Fact]
    public void Criar_pelo_kanban_volta_para_o_kanban()
    {
        EntrarComo();

        Post("/tarefas", new { titulo = "Nova", status = "Backlog", _voltar = "/kanban?importantes=1" }).AssertRedirect("/kanban?importantes=1");
        Post("/tarefas", new { titulo = "Outra", status = "Backlog", _voltar = "https://exemplo.com/" }).AssertRedirect("/kanban");
    }

    [Fact]
    public void Excluir_pelo_kanban_volta_para_a_mesma_tela()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Duplicada");
        var outra = CriarTarefa("Outra duplicada");

        Delete($"/tarefas/{tarefa.Id}", new { _voltar = "/kanban?visao=calendario" }).AssertRedirect("/kanban?visao=calendario");
        Delete($"/tarefas/{outra.Id}", new { _voltar = "https://exemplo.com/" }).AssertRedirect("/kanban");
    }

    [Fact]
    public void Csv_traz_as_concluidas_antigas_como_a_tabela()
    {
        EntrarComo();
        CriarTarefa("Concluída faz tempo", "Concluída", t => t.UpdatedAt = Relogio.Agora.AddDays(-60));

        Get("/kanban/tarefas.csv").AssertOk().AssertSee("Concluída faz tempo");
        Get("/kanban?visao=tabela").AssertOk().AssertSee("Concluída faz tempo");
    }
}
