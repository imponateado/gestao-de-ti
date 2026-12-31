using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class PlannerTest : TesteBase
{
    private BlocoDoPlanner Criar(Pessoa pessoa, string titulo, string data, int minutos = 30, bool repetir = false, string? hora = null)
    {
        var bloco = new BlocoDoPlanner
        {
            PessoaId = pessoa.Id, Titulo = titulo, Data = DateOnly.Parse(data), DuracaoMinutos = minutos,
            RepetirSemanalmente = repetir, Hora = hora is null ? null : TimeOnly.Parse(hora),
        };
        Banco.BlocosDoPlanner.Add(bloco);
        Banco.SaveChanges();
        return bloco;
    }

    private BlocoDoPlanner Recarregar(BlocoDoPlanner bloco) => Banco.BlocosDoPlanner.IgnoreQueryFilters().AsNoTracking().Single(b => b.Id == bloco.Id);

    [Fact]
    public void Semana_comeca_na_segunda_e_mostra_os_sete_dias()
    {
        var eu = EntrarComo();
        Criar(eu, "Daily", "2026-11-17", hora: "09:00");

        Get("/planner?semana=2026-11-18").AssertOk()
            .AssertSeeInOrder("Segunda", "16", "Terça", "17", "09:00", "Daily", "Quarta", "18", "Quinta", "19",
                "Sexta", "20", "Consciência Negra", "Sábado", "21", "Domingo", "22")
            // Não é um <nav>: as regras globais das abas (app.css) não pegam o cabeçalho da semana.
            .AssertSee("<div class=\"planner-semanas\" role=\"navigation\" aria-label=\"Semanas\">", false);
    }

    [Fact]
    public void Tarefa_concluida_ligada_ao_bloco_continua_na_lista_para_editar()
    {
        var eu = EntrarComo();
        var ligada = CriarTarefa("Ligada e concluída", "Concluída");
        var solta = CriarTarefa("Solta e concluída", "Concluída");
        Criar(eu, "Foco", "2026-11-17");
        Banco.BlocosDoPlanner.Single().TarefaId = ligada.Id;
        Banco.SaveChanges();

        // Sem a opção, salvar o bloco tiraria a ligação.
        Get("/planner?semana=2026-11-18").AssertOk()
            .AssertSee($"<option value=\"{ligada.Id}\">", false)
            .AssertDontSee($"<option value=\"{solta.Id}\">", false);
    }

    [Fact]
    public void Bloco_repetido_aparece_toda_semana_a_partir_da_data()
    {
        var bloco = new BlocoDoPlanner { Data = new(2026, 11, 16), RepetirSemanalmente = true };

        Assert.True(bloco.OcorreEm(new(2026, 11, 23)));
        Assert.True(bloco.OcorreEm(new(2026, 11, 16)));
        Assert.False(bloco.OcorreEm(new(2026, 11, 9)));
        Assert.False(bloco.OcorreEm(new(2026, 11, 17)));
        Assert.False(new BlocoDoPlanner { Data = new(2026, 11, 16) }.OcorreEm(new(2026, 11, 23)));
    }

    [Fact]
    public void Bloco_repetido_aparece_nas_semanas_seguintes()
    {
        var eu = EntrarComo();
        Criar(eu, "Reunião semanal", "2026-11-16", repetir: true);
        Criar(eu, "Só uma vez", "2026-11-16");

        Get("/planner?semana=2026-11-23").AssertOk().AssertSee("Reunião semanal").AssertDontSee("Só uma vez");
        Get("/planner?semana=2026-11-09").AssertOk().AssertDontSee("Reunião semanal");
    }

    [Fact]
    public void Bloco_criado_para_outra_semana_volta_para_a_semana_dele()
    {
        EntrarComo();

        Post("/planner/blocos", new { titulo = "Visita", data = "25/11/2026", duracao_minutos = 30, _semana = "2026-11-16" })
            .AssertRedirect("/planner?semana=2026-11-25#editar-1");
    }

    [Fact]
    public void Aplicar_na_semana_cria_um_bloco_por_dia()
    {
        EntrarComo();

        // Escolhido na quarta: vale a semana dela, da segunda em diante.
        Post("/planner/blocos", new { titulo = "Daily", data = "18/11/2026", hora = "09:00", duracao_minutos = 15, avisar_minutos_antes = 5, aplicar_em = "dias_uteis" })
            .AssertSessionHasNoErrors().AssertRedirect("/planner?semana=2026-11-16#editar-1");
        Assert.Equal(Enumerable.Range(16, 5).Select(d => new DateOnly(2026, 11, d)), Banco.BlocosDoPlanner.OrderBy(b => b.Id).Select(b => b.Data).ToList());
        Assert.Equal(5, Banco.Lembretes.Count());

        Post("/planner/blocos", new { titulo = "Ronda", data = "22/11/2026", duracao_minutos = 30, aplicar_em = "semana" }).AssertSessionHasNoErrors();
        Assert.Equal(Enumerable.Range(16, 7).Select(d => new DateOnly(2026, 11, d)),
            Banco.BlocosDoPlanner.Where(b => b.Titulo == "Ronda").OrderBy(b => b.Data).Select(b => b.Data).ToList());

        Post("/planner/blocos", new { titulo = "X", data = "18/11/2026", duracao_minutos = 15, aplicar_em = "mes" }).AssertSessionHasErrors("aplicar_em");
    }

    [Fact]
    public void Cria_e_valida_pelo_formulario()
    {
        var eu = EntrarComo();

        Post("/planner/blocos", new { titulo = "Daily", data = "16/11/2026", hora = "09:00", duracao_minutos = 15, repetir_semanalmente = 1, _semana = "2026-11-16" })
            .AssertSessionHasNoErrors().AssertRedirect("/planner?semana=2026-11-16#editar-1");
        var bloco = Banco.BlocosDoPlanner.Single();
        Assert.Equal((eu.Id, new DateOnly(2026, 11, 16), new TimeOnly(9, 0), 15, true), (bloco.PessoaId, bloco.Data, bloco.Hora, bloco.DuracaoMinutos, bloco.RepetirSemanalmente));

        Post("/planner/blocos", new { titulo = "", data = "x", hora = "25:00", duracao_minutos = 0 })
            .AssertSessionHasErrors("titulo", "data", "hora", "duracao_minutos");
        Assert.Single(Banco.BlocosDoPlanner);
    }

    [Fact]
    public void Mover_bloco_repetido_desloca_a_serie()
    {
        var eu = EntrarComo();
        var bloco = Criar(eu, "Reunião", "2026-11-16", repetir: true);

        PutJson($"/planner/blocos/{bloco.Id}", new { data = "2026-11-25", ocorrencia = "2026-11-23" }).AssertOk()
            .AssertJsonPath("ocorrencia", "2026-11-25");

        Assert.Equal(new DateOnly(2026, 11, 18), Recarregar(bloco).Data);
    }

    [Fact]
    public void Mover_de_um_dia_em_que_o_bloco_nao_acontece_e_recusado()
    {
        var eu = EntrarComo();
        var bloco = Criar(eu, "Reunião", "2026-11-16", repetir: true);

        PutJson($"/planner/blocos/{bloco.Id}", new { data = "2026-11-25", ocorrencia = "2026-11-24" }).AssertUnprocessable();

        Assert.Equal(new DateOnly(2026, 11, 16), Recarregar(bloco).Data);
    }

    [Fact]
    public void Concluir_vale_so_para_a_ocorrencia()
    {
        var eu = EntrarComo();
        var bloco = Criar(eu, "Reunião", "2026-11-16", repetir: true);

        PostJson($"/planner/blocos/{bloco.Id}/conclusoes", new { data = "2026-11-16" }).AssertOk();
        Assert.True(Recarregar(bloco).ConcluidoNo(new(2026, 11, 16)));
        Assert.False(Recarregar(bloco).ConcluidoNo(new(2026, 11, 23)));

        Delete($"/planner/blocos/{bloco.Id}/conclusoes/2026-11-16").AssertRedirect();
        Assert.False(Recarregar(bloco).ConcluidoNo(new(2026, 11, 16)));
    }

    [Fact]
    public void Resumo_soma_horas_e_concluidos()
    {
        var eu = EntrarComo();
        var feito = Criar(eu, "Curto", "2026-11-16", minutos: 10);
        Criar(eu, "Longo", "2026-11-17", minutos: 60);
        PostJson($"/planner/blocos/{feito.Id}/conclusoes", new { data = "2026-11-16" }).AssertOk();

        Get("/planner?semana=2026-11-16").AssertOk().AssertSee("1,2 h planejadas").AssertSee("1 de 2 blocos feitos");
    }

    [Fact]
    public void Bloco_de_outra_pessoa_e_proibido()
    {
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var bloco = Criar(ana, "Da Ana", "2026-11-16");
        EntrarComo(); // administrador, com planner.ver_todos

        PutJson($"/planner/blocos/{bloco.Id}", new { data = "2026-11-17", ocorrencia = "2026-11-16" }).AssertForbidden();
        Put($"/planner/blocos/{bloco.Id}", new { titulo = "Meu", data = "16/11/2026", duracao_minutos = 30 }).AssertForbidden();
        Delete($"/planner/blocos/{bloco.Id}").AssertForbidden();
        PostJson($"/planner/blocos/{bloco.Id}/conclusoes", new { data = "2026-11-16" }).AssertForbidden();
        Delete($"/planner/blocos/{bloco.Id}/conclusoes/2026-11-16").AssertForbidden();
        Assert.Equal(("Da Ana", new DateOnly(2026, 11, 16), (DateTime?)null), (Recarregar(bloco).Titulo, Recarregar(bloco).Data, Recarregar(bloco).DeletedAt));

        // Com ver_todos: só leitura
        Get($"/planner?semana=2026-11-16&pessoa_id={ana.Id}").AssertOk().AssertSee("Da Ana").AssertDontSee("data-arrastavel", false);

        // Sem ver_todos: nem ver
        Sair();
        EntrarComo("Bruno", "bruno@exemplo.com", "Analista", admin: false);
        Get($"/planner?semana=2026-11-16&pessoa_id={ana.Id}").AssertForbidden();
        Get("/planner?semana=2026-11-16").AssertOk().AssertDontSee("Da Ana");
    }

    [Fact]
    public void Sem_permissao_nao_abre()
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);

        Get("/planner").AssertForbidden();
        Post("/planner/blocos", new { titulo = "x", data = "16/11/2026", duracao_minutos = 30 }).AssertForbidden();
    }

    [Fact]
    public void Excluir_e_logico()
    {
        var eu = EntrarComo();
        var bloco = Criar(eu, "Bloco apagado", "2026-11-16");

        Delete($"/planner/blocos/{bloco.Id}").AssertRedirect();

        Assert.NotNull(Recarregar(bloco).DeletedAt);
        Get("/planner?semana=2026-11-16").AssertOk().AssertDontSee("Bloco apagado");
    }

    private Lembrete? LembreteDo(BlocoDoPlanner bloco) => Banco.Lembretes.AsNoTracking().SingleOrDefault(l => l.BlocoDoPlannerId == bloco.Id);

    [Fact]
    public void Bloco_com_aviso_tem_um_lembrete_que_segue_o_bloco()
    {
        var eu = EntrarComo();
        var dia = Relogio.Hoje.AddDays(3);
        var br = dia.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

        Post("/planner/blocos", new { titulo = "Daily", observacao = "Sala 2", data = br, hora = "09:00", duracao_minutos = 15, avisar_minutos_antes = 10 })
            .AssertSessionHasNoErrors();
        var bloco = Banco.BlocosDoPlanner.AsNoTracking().Single();
        var lembrete = LembreteDo(bloco)!;
        Assert.Equal((eu.Id, "Daily", "Sala 2", dia.ToDateTime(new TimeOnly(8, 50)), "nunca"), (lembrete.PessoaId, lembrete.Titulo, lembrete.Conteudo, lembrete.Quando, lembrete.Repetir));
        Assert.Equal(lembrete.Quando, lembrete.TocaEm());
        Get("/lembretes").AssertOk().AssertSee("Daily").AssertSee("Do planner semanal");

        // Editar refaz o mesmo lembrete; arrastar muda o dia dele junto.
        Put($"/planner/blocos/{bloco.Id}", new { titulo = "Daily do time", data = br, hora = "10:00", duracao_minutos = 15, repetir_semanalmente = 1, avisar_minutos_antes = 0 })
            .AssertSessionHasNoErrors();
        lembrete = LembreteDo(bloco)!;
        Assert.Equal(("Daily do time", dia.ToDateTime(new TimeOnly(10, 0)), "semanal"), (lembrete.Titulo, lembrete.Quando, lembrete.Repetir));
        PutJson($"/planner/blocos/{bloco.Id}", new { data = BlocoDoPlanner.Dia(dia.AddDays(1)), ocorrencia = BlocoDoPlanner.Dia(dia) }).AssertOk();
        Assert.Equal(dia.AddDays(1).ToDateTime(new TimeOnly(10, 0)), LembreteDo(bloco)!.Quando);
        Assert.Single(Banco.Lembretes);

        // Tirar o aviso exclui o lembrete; avisar de novo e excluir o bloco também.
        Put($"/planner/blocos/{bloco.Id}", new { titulo = "Daily", data = br, hora = "10:00", duracao_minutos = 15 }).AssertSessionHasNoErrors();
        Assert.Null(LembreteDo(bloco));
        Put($"/planner/blocos/{bloco.Id}", new { titulo = "Daily", data = br, hora = "10:00", duracao_minutos = 15, avisar_minutos_antes = 5 }).AssertSessionHasNoErrors();
        Assert.NotNull(LembreteDo(bloco));
        Delete($"/planner/blocos/{bloco.Id}").AssertRedirect();
        Assert.Null(LembreteDo(bloco));
        Assert.Equal(2, Banco.Lembretes.IgnoreQueryFilters().Count(l => l.DeletedAt != null));
    }

    [Fact]
    public void Bloco_repetido_antigo_com_aviso_nao_toca_na_hora_de_salvar()
    {
        EntrarComo();
        var antigo = Relogio.Hoje.AddDays(-14).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);

        Post("/planner/blocos", new { titulo = "Reunião", data = antigo, hora = "09:00", duracao_minutos = 30, repetir_semanalmente = 1, avisar_minutos_antes = 15 })
            .AssertSessionHasNoErrors();

        // A próxima ocorrência é a de hoje (se ainda não passou) ou uma das seguintes, nunca uma das semanas que já foram.
        Assert.True(LembreteDo(Banco.BlocosDoPlanner.Single())!.TocaEm() > Relogio.Agora);
    }

    [Fact]
    public void Aviso_precisa_de_hora_e_de_um_numero_valido()
    {
        EntrarComo();

        Post("/planner/blocos", new { titulo = "Sem hora", data = "16/11/2026", duracao_minutos = 30, avisar_minutos_antes = 10 })
            .AssertSessionHasErrors("avisar_minutos_antes");
        Post("/planner/blocos", new { titulo = "Negativo", data = "16/11/2026", hora = "09:00", duracao_minutos = 30, avisar_minutos_antes = -5 })
            .AssertSessionHasErrors("avisar_minutos_antes");
        Assert.Empty(Banco.BlocosDoPlanner);
        Assert.Empty(Banco.Lembretes);
    }
}
