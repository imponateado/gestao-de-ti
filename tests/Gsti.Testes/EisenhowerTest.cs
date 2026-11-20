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
}
