using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class TagsEChecklistTest : TesteBase
{
    private Tarefa Atual(int id) => Banco.Tarefas.AsNoTracking().Single(t => t.Id == id);

    [Fact]
    public void Tags_e_checklist_sao_salvas_pelo_formulario_e_registradas()
    {
        EntrarComo();
        Post("/tarefas", new
        {
            titulo = "Trocar switch", status = "A fazer", tags = " Rede, infra ,rede",
            _checklist = "1", checklist = new[] { "[x] Comprar", "Instalar", "[ ]  " },
        }).AssertSessionHasNoErrors();
        var tarefa = Banco.Tarefas.Single();
        Assert.Equal(["Rede", "infra"], tarefa.Tags);
        Assert.Equal(["[x] Comprar", "[ ] Instalar"], tarefa.Checklist);

        Put($"/tarefas/{tarefa.Id}", new
        {
            titulo = "Trocar switch", status = "A fazer", tags = "Rede",
            _checklist = "1", checklist = new[] { "[x] Comprar", "[x] Instalar" },
        }).AssertSessionHasNoErrors();

        var eventos = Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).Select(m => m.Texto).ToList();
        Assert.Contains("Tags: Rede, infra → Rede", eventos);
        Assert.Contains("Checklist: 1 de 2 feitos → 2 de 2 feitos", eventos);
    }

    [Fact]
    public void Sem_o_marcador_a_checklist_fica_como_esta_e_o_arrastar_nao_apaga_as_tags()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Com tudo", extra: t => (t.Tags, t.Checklist) = (["infra"], ["[ ] Item"]));

        PutJson($"/tarefas/{tarefa.Id}", new { status = "Em andamento" }).AssertOk();

        Assert.Equal(["infra"], Atual(tarefa.Id).Tags);
        Assert.Equal(["[ ] Item"], Atual(tarefa.Id).Checklist);
    }

    [Fact]
    public void Card_mostra_as_tags_e_o_progresso_e_o_quadro_filtra_por_tag()
    {
        EntrarComo();
        CriarTarefa("Servidor novo", extra: t => (t.Tags, t.Checklist) = (["infra"], ["[x] A", "[ ] B"]));
        CriarTarefa("Folha de pagamento", extra: t => t.Tags = ["RH"]);

        Get("/kanban").AssertOk().AssertSee("<li>infra</li>", false).AssertSee("aria-label=\"Checklist: 1 de 2 feitos\"", false).AssertSee("#i-checklist\"/></svg>1/2", false).AssertSee("Folha de pagamento")
            .AssertSee(">RH</option>", false);
        Get("/kanban?tag=INFRA").AssertOk().AssertSee("Servidor novo").AssertDontSee("Folha de pagamento");
        var textos = Get("/kanban/tarefas.xlsx?tag=rh").AssertOk().TextosDaPlanilha();
        Assert.Contains("Folha de pagamento", textos);
        Assert.DoesNotContain("Servidor novo", textos);
    }

    [Fact]
    public void Tag_longa_demais_e_recusada_com_aviso()
    {
        EntrarComo();
        var longa = new string('x', 41);
        Cliente.DefaultRequestHeaders.Referrer = new Uri("http://localhost/kanban");

        Post("/tarefas", new { titulo = "Com tag longa", status = "A fazer", tags = $"rede, {longa}" }).AssertSessionHasErrors("tags");
        Assert.False(Banco.Tarefas.Any());
        Post("/tarefas", new { titulo = "Com tag longa", status = "A fazer", tags = $"rede, {longa}" }).Seguir()
            .AssertSee("Cada tag pode ter no máximo 40 caracteres.");

        Post("/tarefas", new { titulo = "Com tag no limite", status = "A fazer", tags = new string('x', 40) }).AssertSessionHasNoErrors();
        Assert.Equal(40, Banco.Tarefas.Single().Tags.Single().Length);
    }
}
