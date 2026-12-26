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
        CriarTarefa("Tarefa-agora", extra: t => t.Triagem = "Urgente + Importante");
        CriarTarefa("Tarefa-agendar", extra: t => t.Triagem = "Não urgente + Importante");
        CriarTarefa("Tarefa-delegar", extra: t => t.Triagem = "Urgente + Não importante");
        CriarTarefa("Tarefa-eliminar", extra: t => t.Triagem = "Não urgente + Não importante");
        CriarTarefa("Tarefa-sem-triagem");
        CriarTarefa("Tarefa-concluida", "Concluída", t => t.Triagem = "Urgente + Importante");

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
        Get("/kanban").AssertSee("<select name=\"triagem\">", false).AssertSee("<option>Urgente &#x2B; Importante</option>", false).AssertSee("<option>Não urgente &#x2B; Não importante</option>", false)
            .AssertDontSee("name=\"urgente\"", false).AssertDontSee("name=\"importante\"", false);

        Put($"/tarefas/{tarefa.Id}", new { titulo = "Servidor lento", status = "A fazer", triagem = "Urgente + Importante" }).AssertSessionHasNoErrors();
        var depois = Banco.Tarefas.AsNoTracking().Single();
        Assert.Equal(("Urgente + Importante", true, true), (depois.Triagem, depois.Urgente(), depois.Importante()));
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Triagem: nenhuma → Urgente + Importante");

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
        var tarefa = CriarTarefa("Ligar para o fornecedor", extra: t => t.Triagem = "Urgente + Não importante");
        Get("/kanban?visao=eisenhower").AssertSee("data-quadrante=\"agendar\" data-soltar data-nome=\"Agendar\" data-campos=\"{&quot;triagem&quot;:&quot;Não urgente &#x2B; Importante&quot;}\"", false);

        PutJson($"/tarefas/{tarefa.Id}", new { triagem = "Não urgente + Importante" }).AssertOk().AssertJsonPath("triagem", "Não urgente + Importante");

        Assert.Equal("Não urgente + Importante", Banco.Tarefas.AsNoTracking().Single().Triagem);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Triagem: Urgente + Não importante → Não urgente + Importante");
    }

    [Fact]
    public void Aba_do_kanban_mostra_a_matriz_com_os_filtros_e_so_para_quem_ve_a_matriz()
    {
        EntrarComo();
        CriarTarefa("Importante do portal", extra: t => t.Triagem = "Não urgente + Importante");
        var feita = CriarTarefa("Já feita", "Concluída", t => t.Triagem = "Não urgente + Importante");

        Get("/kanban?visao=eisenhower").AssertOk()
            .AssertSee("data-quadrante=\"agendar\"", false).AssertSee("Importante do portal").AssertDontSee($"data-url=\"/tarefas/{feita.Id}\"", false)
            .AssertSee("id=\"mover\"", false);

        EntrarComo("Ana", "ana@exemplo.com", "Analista", admin: false);
        Get("/kanban?visao=eisenhower").AssertOk().AssertDontSee("data-quadrante", false).AssertDontSee(">Eisenhower</a>", false);
    }
}
