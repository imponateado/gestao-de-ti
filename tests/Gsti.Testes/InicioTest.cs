using Gsti.Controllers;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class InicioTest : TesteBase
{
    private static readonly DateTime Quarta = new(2026, 11, 18, 10, 0, 0);

    /// <summary>Tarefa concluída no momento dado (o evento "→ Concluída" com essa data).</summary>
    private Tarefa Concluida(string titulo, DateTime quando, DateOnly abertura, DateOnly? prazo = null, int? responsavel = null)
    {
        var tarefa = CriarTarefa(titulo, "Concluída", t => (t.Abertura, t.Prazo, t.ResponsavelId) = (abertura, prazo, responsavel));
        Banco.RegistrarEvento(tarefa.Id, "Status: Em andamento → Concluída");
        Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).ExecuteUpdate(s => s.SetProperty(m => m.CreatedAt, quando));
        return tarefa;
    }

    private static void Indicador(Resposta resposta, string chave, string valor) =>
        resposta.AssertSee($"data-indicador=\"{chave}\">{valor}<", false);

    [Fact]
    public void Indicadores_de_entrega_da_semana()
    {
        EntrarComo();
        Concluida("No prazo", Quarta, new(2026, 11, 10), prazo: new(2026, 11, 20));
        Concluida("Atrasada", Quarta.AddDays(1), new(2026, 11, 12), prazo: new(2026, 11, 15));
        Concluida("Da semana passada", Quarta.AddDays(-8), new(2026, 11, 1));

        var resposta = Get("/inicio?semana=2026-11-18").AssertOk().AssertSee("16/11 – 22/11");
        Indicador(resposta, "concluidos", "2");
        resposta.AssertSee("1 a mais que a semana anterior");
        Indicador(resposta, "no-prazo", "50%");
        // (8 + 7) / 2 dias da abertura à conclusão
        Indicador(resposta, "lead-time", "7,5 d");
    }

    [Fact]
    public void Plano_horas_e_reunioes_vem_do_planner()
    {
        var eu = EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        Banco.BlocosDoPlanner.AddRange(
            new BlocoDoPlanner { PessoaId = eu.Id, Titulo = "Reunião de produtos", Data = new(2026, 11, 16), DuracaoMinutos = 90, ConcluidoEm = ["2026-11-16"] },
            new BlocoDoPlanner { PessoaId = eu.Id, Titulo = "Codar", Data = new(2026, 11, 17), DuracaoMinutos = 30 },
            new BlocoDoPlanner { PessoaId = bruno.Id, Titulo = "Reunião do Bruno", Data = new(2026, 11, 16), DuracaoMinutos = 600 });
        Banco.SaveChanges();

        var resposta = Get("/inicio?semana=2026-11-16").AssertOk();
        Indicador(resposta, "plano", "50%");
        resposta.AssertSee("1 de 2 blocos feitos");
        // 1,5 h de reunião numa semana de 40 h
        Indicador(resposta, "reunioes", "4%");
        resposta.AssertSee("1,5 h · ideal até 30%");
        resposta.AssertSee("data-horas=\"1,5\" title=\"Seg 16: 1,5 h\"", false).AssertSee("data-horas=\"0,5\" title=\"Ter 17: 0,5 h\"", false);
    }

    [Fact]
    public void Wip_parados_e_insights()
    {
        EntrarComo();
        var parada = CriarTarefa("Parada", "Em andamento");
        Banco.Tarefas.Where(t => t.Id == parada.Id).ExecuteUpdate(s => s.SetProperty(t => t.UpdatedAt, Relogio.Agora.AddDays(-10)));
        CriarTarefa("Andando", "Em andamento");
        CriarTarefa("Vencida", extra: t => t.Prazo = new DateOnly(2020, 1, 1));
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        Banco.Ausencias.Add(new Ausencia { PessoaId = bruno.Id, Tipo = "Férias", Inicio = new(2026, 11, 10), Dias = 10 });
        Banco.SaveChanges();

        var resposta = Get("/inicio?semana=2026-11-16").AssertOk();
        Indicador(resposta, "wip", "2 / 1");
        resposta.AssertSee("1 card atrasado. O mais antigo: #").AssertSee("Vencida")
            .AssertSee("1 card em andamento sem movimento há 7 dias ou mais")
            .AssertSee("Dia Nacional de Zumbi e da Consciência Negra (sex 20/11)")
            .AssertSee("Ausentes nesta semana: Bruno (Férias)");
    }

    [Fact]
    public void Entregas_por_semana_cobrem_as_ultimas_8()
    {
        EntrarComo();
        Concluida("Agora", Quarta, new(2026, 11, 1));
        Concluida("Três semanas antes", Quarta.AddDays(-21), new(2026, 10, 1));
        Concluida("Fora da faixa", Quarta.AddDays(-70), new(2026, 9, 1));

        Get("/inicio?semana=2026-11-16").AssertOk()
            .AssertSee("data-entregas=\"1\" title=\"Semana de 16/11: 1\"", false)
            .AssertSee("data-entregas=\"1\" title=\"Semana de 26/10: 1\"", false)
            .AssertSee("title=\"Semana de 28/09: 0\"", false)
            .AssertDontSee("Semana de 21/09", false);
    }

    [Fact]
    public void So_conta_as_tarefas_que_a_pessoa_ve_e_navega_entre_semanas()
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        var eu = EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);
        Concluida("Minha", Quarta, new(2026, 11, 10), responsavel: eu.Id);
        Concluida("De outro", Quarta, new(2026, 11, 10));

        var resposta = Get("/inicio?semana=2026-11-19").AssertOk()
            .AssertSee("href=\"/inicio?semana=2026-11-09\"", false).AssertSee("href=\"/inicio?semana=2026-11-23\"", false);
        Indicador(resposta, "concluidos", "1");
    }

    [Fact]
    public void Sem_tarefas_ver_e_proibido_e_o_menu_mostra_o_inicio()
    {
        EntrarComo();
        Get("/kanban?visao=tabela").AssertOk().AssertSee("href=\"/inicio\"", false);

        Sair();
        Banco.Papeis.Add(new Papel { Nome = "Nada", Permissoes = ["wiki.ver"] });
        Banco.SaveChanges();
        EntrarComo("Caio", "caio@exemplo.com", "Nada", admin: false);
        Get("/inicio").AssertForbidden();
    }

    [Fact]
    public void Entrega_no_dia_do_prazo_conta_como_no_prazo()
    {
        EntrarComo();
        Concluida("No limite", Quarta, new(2026, 11, 10), prazo: DateOnly.FromDateTime(Quarta));

        Indicador(Get("/inicio?semana=2026-11-18").AssertOk(), "no-prazo", "100%");
    }

    [Fact]
    public void Reunioes_acima_do_ideal_e_wip_alto_viram_alerta()
    {
        var eu = EntrarComo();
        // 13 h de reunião numa semana de 40 h = 33%, acima dos 30%.
        Banco.BlocosDoPlanner.Add(new BlocoDoPlanner { PessoaId = eu.Id, Titulo = "Reunião geral", Data = new(2026, 11, 24), DuracaoMinutos = 13 * 60 });
        Banco.SaveChanges();
        for (var i = 1; i <= InicioController.WipLimite + 1; i++) CriarTarefa($"Fazendo {i}", "Em andamento");

        var corpo = Get("/inicio?semana=2026-11-23").AssertOk()
            .AssertSee($"WIP alto: {InicioController.WipLimite + 1} cards em andamento.").Corpo;
        Assert.Matches(@"class=""inicio-indicador alerta"" data-tipo=""reunioes""", corpo);
        Assert.Matches(@"class=""inicio-indicador alerta"" data-tipo=""wip""", corpo);
    }

    [Fact]
    public void Semana_tranquila_nao_tem_alerta_e_diz_que_esta_tudo_em_ordem()
    {
        var eu = EntrarComo();
        Banco.BlocosDoPlanner.AddRange(
            new BlocoDoPlanner { PessoaId = eu.Id, Titulo = "Codar", Data = new(2026, 11, 23), DuracaoMinutos = 120 },
            new BlocoDoPlanner { PessoaId = eu.Id, Titulo = "Revisar", Data = new(2026, 11, 24), DuracaoMinutos = 60 });
        Banco.SaveChanges();

        // Semana sem feriado, sem atrasos, sem ausências.
        var corpo = Get("/inicio?semana=2026-11-23").AssertOk().AssertSee("Tudo em ordem nesta semana.").Corpo;
        Assert.DoesNotContain("inicio-indicador alerta", corpo);
        // A barra do dia mais cheio ocupa a altura toda; as outras, proporcionais.
        Assert.Contains("style=\"height: 100%\" data-horas=\"2\"", corpo);
        Assert.Contains("style=\"height: 50%\" data-horas=\"1\"", corpo);
    }
}
