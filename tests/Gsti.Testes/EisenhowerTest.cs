using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class EisenhowerTest : TesteBase
{
    [Fact]
    public void Quadrantes_pela_triagem()
    {
        EntrarComo();
        CriarTarefa("Tarefa-agora", extra: t => t.Triagem = "Emergência");
        CriarTarefa("Tarefa-agendar", extra: t => t.Triagem = "Importante");
        CriarTarefa("Tarefa-delegar", extra: t => t.Triagem = "Urgência");
        CriarTarefa("Tarefa-eliminar", extra: t => t.Triagem = "Não urgente");
        CriarTarefa("Tarefa-sem-triagem");
        CriarTarefa("Tarefa-concluida", "Concluída", t => t.Triagem = "Emergência");

        var concluida = Banco.Tarefas.Single(t => t.Titulo == "Tarefa-concluida");
        Get("/kanban?visao=eisenhower").AssertOk()
            .AssertSeeInOrder("Fazer agora", "Tarefa-agora", "Agendar", "Tarefa-agendar", "Delegar", "Tarefa-delegar", "Eliminar", "Tarefa-eliminar", "Tarefa-sem-triagem")
            .AssertDontSee($"data-url=\"/tarefas/{concluida.Id}\"", false)
            .AssertSee("data-quadrante=\"fazer-agora\"", false).AssertSee("data-quadrante=\"eliminar\"", false);
    }

    [Fact]
    public void Modal_tem_a_triagem_da_lista_e_salvar_registra_a_mudanca()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Servidor lento");
        Get("/kanban").AssertSee("<select name=\"triagem\">", false).AssertSee("<option>Emergência</option>", false).AssertSee("<option>Não urgente</option>", false)
            .AssertDontSee("name=\"urgente\"", false).AssertDontSee("name=\"importante\"", false);

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Servidor lento", status = "A fazer", triagem = "Emergência" }).AssertSessionHasNoErrors();
        var depois = Banco.Tarefas.AsNoTracking().Single();
        Assert.Equal(("Emergência", true, true), (depois.Triagem, depois.Urgente(), depois.Importante()));
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Triagem: nenhuma → Emergência");

        // Só os nomes da lista; vazio tira a triagem.
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Servidor lento", status = "A fazer", triagem = "Muito urgente" }).AssertSessionHasErrors("triagem");
        Put($"/tarefas/{tarefa.Id}", new { titulo = "Servidor lento", status = "A fazer", triagem = "" }).AssertSessionHasNoErrors();
        Assert.Null(Banco.Tarefas.AsNoTracking().Single().Triagem);
    }

    [Fact]
    public void Modal_leva_relacionada_que_nao_esta_na_matriz()
    {
        EntrarComo();
        var aberta = CriarTarefa("Aberta");
        var concluida = CriarTarefa("Já concluída", "Concluída");
        Banco.Relacionar(aberta, concluida);

        Get("/kanban?visao=eisenhower").AssertOk().AssertSee($"&quot;relacionadas&quot;:[{concluida.Id}]", false);
    }

    [Fact]
    public void Arrastar_entre_quadrantes_troca_a_triagem()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Ligar para o fornecedor", extra: t => t.Triagem = "Urgência");
        Get("/kanban?visao=eisenhower").AssertSee("data-quadrante=\"agendar\" data-soltar data-nome=\"Agendar\" data-campos=\"{&quot;triagem&quot;:&quot;Importante&quot;}\"", false);

        PutJson($"/tarefas/{tarefa.Id}", new { triagem = "Importante" }).AssertOk().AssertJsonPath("triagem", "Importante");

        Assert.Equal("Importante", Banco.Tarefas.AsNoTracking().Single().Triagem);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Triagem: Urgência → Importante");
    }

    [Fact]
    public void Aba_do_kanban_mostra_a_matriz_com_os_filtros_e_so_para_quem_ve_a_matriz()
    {
        EntrarComo();
        CriarTarefa("Importante do portal", extra: t => t.Triagem = "Importante");
        var feita = CriarTarefa("Já feita", "Concluída", t => t.Triagem = "Importante");

        Get("/kanban?visao=eisenhower").AssertOk()
            .AssertSee("data-quadrante=\"agendar\"", false).AssertSee("Importante do portal").AssertDontSee($"data-url=\"/tarefas/{feita.Id}\"", false)
            .AssertSee("id=\"mover\"", false);

        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        Get("/kanban?visao=eisenhower").AssertOk().AssertDontSee("data-quadrante", false).AssertDontSee(">Eisenhower</a>", false);
    }
}
