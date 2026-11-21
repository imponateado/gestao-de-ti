using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class EisenhowerTest : TesteBase
{
    private int Triagem(string titulo) => Banco.Triagens.Single(t => t.Titulo == titulo).Id;

    [Fact]
    public void Quadrantes_pelas_caixas_importante_e_urgente()
    {
        EntrarComo();
        CriarTarefa("Tarefa-agora", extra: t => (t.Importante, t.Urgente) = (true, true));
        CriarTarefa("Tarefa-agendar", extra: t => t.Importante = true);
        CriarTarefa("Tarefa-delegar", extra: t => t.Urgente = true);
        CriarTarefa("Tarefa-eliminar");
        CriarTarefa("Tarefa-concluida", "Concluída", t => (t.Importante, t.Urgente) = (true, true));

        Get("/eisenhower").AssertOk()
            .AssertSeeInOrder("Fazer agora", "Tarefa-agora", "Agendar", "Tarefa-agendar", "Delegar", "Tarefa-delegar", "Eliminar", "Tarefa-eliminar")
            .AssertDontSee("Tarefa-concluida")
            .AssertSee("data-quadrante=\"fazer-agora\"", false).AssertSee("data-quadrante=\"eliminar\"", false);
    }

    [Fact]
    public void Modal_tem_as_caixas_e_salvar_registra_a_mudanca()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Servidor lento");
        Get("/kanban").AssertSee("name=\"urgente\"", false).AssertSee("name=\"importante\"", false);

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Servidor lento", status = "A fazer", importante = 1, urgente = 1 }).AssertSessionHasNoErrors();
        var depois = Banco.Tarefas.AsNoTracking().Single();
        Assert.Equal((true, true), (depois.Importante, depois.Urgente));
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Urgente: não → sim");

        // Formulário sem a caixa marcada = não urgente; a triagem não interfere.
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Servidor lento", status = "A fazer", importante = 1, triagem_id = Triagem("Emergência") });
        Assert.False(Banco.Tarefas.AsNoTracking().Single().Urgente);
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
    public void Arrastar_entre_quadrantes_muda_as_duas_caixas_e_nao_a_triagem()
    {
        EntrarComo();
        var urgente = Triagem("Urgente");
        var tarefa = CriarTarefa("Ligar para o fornecedor", extra: t => (t.TriagemId, t.Urgente) = (urgente, true));

        PutJson($"/tarefas/{tarefa.Id}", new { importante = true, urgente = false }).AssertOk().AssertJsonPath("importante", true);

        var depois = Banco.Tarefas.AsNoTracking().Single();
        Assert.Equal((true, false, (int?)urgente), (depois.Importante, depois.Urgente, depois.TriagemId));
        GetJson($"/tarefas/{tarefa.Id}/mensagens")
            .AssertJsonFragment("texto", "Importante: não → sim")
            .AssertJsonFragment("texto", "Urgente: sim → não");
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
