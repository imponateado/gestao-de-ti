using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class EisenhowerTest : TesteBase
{
    private int Triagem(string titulo) => Banco.Triagens.Single(t => t.Titulo == titulo).Id;

    [Fact]
    public void Quadrantes_pela_importancia_e_pela_triagem()
    {
        EntrarComo();
        CriarTarefa("Tarefa-agora", extra: t => (t.Importante, t.TriagemId) = (true, Triagem("Emergência")));
        CriarTarefa("Tarefa-agendar", extra: t => (t.Importante, t.TriagemId) = (true, Triagem("Não urgente")));
        CriarTarefa("Tarefa-delegar", extra: t => t.TriagemId = Triagem("Urgente"));
        CriarTarefa("Tarefa-eliminar");
        CriarTarefa("Tarefa-concluida", "Concluída", t => (t.Importante, t.TriagemId) = (true, Triagem("Emergência")));

        Get("/eisenhower").AssertOk()
            .AssertSeeInOrder("Fazer agora", "Tarefa-agora", "Agendar", "Tarefa-agendar", "Delegar", "Tarefa-delegar", "Eliminar", "Tarefa-eliminar")
            .AssertDontSee("Tarefa-concluida")
            .AssertSee("data-quadrante=\"fazer-agora\"", false).AssertSee("data-quadrante=\"eliminar\"", false);
    }

    [Fact]
    public void Prazo_vencendo_hoje_ou_vencido_e_urgente_seja_qual_for_a_triagem()
    {
        EntrarComo();
        CriarTarefa("Vence-hoje", extra: t => (t.Importante, t.TriagemId, t.Prazo) = (true, Triagem("Não urgente"), Relogio.Hoje));
        CriarTarefa("Venceu-ontem", extra: t => t.Prazo = Relogio.Hoje.AddDays(-1));
        CriarTarefa("Vence-amanha", extra: t => t.Prazo = Relogio.Hoje.AddDays(1));

        Get("/eisenhower").AssertOk()
            .AssertSeeInOrder("Fazer agora", "Vence-hoje", "Agendar", "Delegar", "Venceu-ontem", "Eliminar", "Vence-amanha");
    }

    [Fact]
    public void Nao_tira_a_urgencia_de_prazo_vencido_arrastando()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Venceu", extra: t => t.Prazo = Relogio.Hoje.AddDays(-1));

        PutJson($"/tarefas/{tarefa.Id}", new { importante = true, urgente = false }).AssertUnprocessable().AssertJsonValidationErrors("urgente");
        Assert.False(Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id).Importante);
    }

    [Fact]
    public void Modal_leva_relacionada_que_nao_esta_na_matriz()
    {
        EntrarComo();
        var aberta = CriarTarefa("Aberta");
        var concluida = CriarTarefa("Já concluída", "Concluída");
        Banco.Relacionar(aberta, concluida);

        Get("/eisenhower").AssertOk().AssertSee($"&quot;relacionadas&quot;:[{concluida.Id}]", false);
    }

    [Fact]
    public void Arrastar_para_agendar_muda_importante_e_triagem()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Ligar para o fornecedor", extra: t => t.TriagemId = Triagem("Urgente"));

        PutJson($"/tarefas/{tarefa.Id}", new { importante = true, urgente = false }).AssertOk().AssertJsonPath("importante", true);

        var depois = Banco.Tarefas.AsNoTracking().Single();
        Assert.True(depois.Importante);
        Assert.Equal(Triagem("Não urgente"), depois.TriagemId);
        GetJson($"/tarefas/{tarefa.Id}/mensagens")
            .AssertJsonFragment("texto", "Importante: não → sim")
            .AssertJsonFragment("texto", "Triagem: Urgente → Não urgente");
    }

    [Fact]
    public void Ja_urgente_mantem_a_triagem()
    {
        EntrarComo();
        var emergencia = Triagem("Emergência");
        var tarefa = CriarTarefa("Servidor fora do ar", extra: t => t.TriagemId = emergencia);

        PutJson($"/tarefas/{tarefa.Id}", new { importante = true, urgente = true }).AssertOk();

        Assert.Equal(emergencia, Banco.Tarefas.AsNoTracking().Single().TriagemId);
    }

    [Fact]
    public void Sem_triagem_do_tipo_responde_422()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Sem triagem urgente");
        Banco.Triagens.Where(t => t.Urgente).ToList().ForEach(t => Banco.Excluir(t));
        Banco.SaveChanges();

        PutJson($"/tarefas/{tarefa.Id}", new { importante = true, urgente = true }).AssertUnprocessable().AssertJsonValidationErrors("urgente");

        var depois = Banco.Tarefas.AsNoTracking().Single();
        Assert.False(depois.Importante);
        Assert.Null(depois.TriagemId);
    }

    [Fact]
    public void So_gestor_ve()
    {
        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        Get("/eisenhower").AssertForbidden();

        EntrarComo();
        Get("/eisenhower").AssertOk();
    }

    [Fact]
    public void Aba_do_kanban_mostra_a_matriz_com_os_filtros_e_so_para_quem_ve_a_matriz()
    {
        EntrarComo();
        CriarTarefa("Importante do portal", extra: t => t.Importante = true);
        var feita = CriarTarefa("Já feita", "Concluída", t => t.Importante = true);

        Get("/kanban?visao=eisenhower").AssertOk()
            .AssertSee("data-quadrante=\"agendar\"", false).AssertSee("Importante do portal").AssertDontSee($"data-url=\"/tarefas/{feita.Id}\"", false)
            .AssertSee("id=\"mover\"", false);

        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        Get("/kanban?visao=eisenhower").AssertOk().AssertDontSee("data-quadrante", false).AssertDontSee(">Eisenhower</a>", false);
    }
}
