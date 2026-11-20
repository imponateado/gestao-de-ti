using Gsti.Dados;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class TarefaPlanejamentoTest : TesteBase
{
    public TarefaPlanejamentoTest() => EntrarComo();

    [Fact]
    public void Status_sao_as_seis_colunas_e_a_tarefa_nova_comeca_em_a_fazer()
    {
        Assert.Equal(["Backlog", "A fazer", "Em andamento", "Em revisão", "Pausada", "Concluída"], Tarefa.StatusPossiveis);
        Assert.Equal("A fazer", new Tarefa().Status);

        Post("/tarefas", new { titulo = "X", status = "Aberta" }).AssertSessionHasErrors("status");
        Post("/tarefas", new { titulo = "X", status = "Backlog" }).AssertSessionHasNoErrors();
        Assert.Equal("Backlog", Banco.Tarefas.Single().Status);
    }

    [Fact]
    public void Put_json_parcial_muda_so_o_status_e_registra_evento()
    {
        var tarefa = CriarTarefa("Trocar toner", "A fazer");

        PutJson($"/tarefas/{tarefa.Id}", new { status = "Em andamento" }).AssertOk()
            .AssertJsonPath("status", "Em andamento").AssertJsonPath("id", tarefa.Id).AssertJsonPath("importante", false);

        Assert.Equal("Trocar toner", Banco.Tarefas.Single().Titulo);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Status: A fazer → Em andamento");
    }

    [Fact]
    public void Put_json_marca_importante_e_registra_evento()
    {
        var tarefa = CriarTarefa("Trocar toner");

        PutJson($"/tarefas/{tarefa.Id}", new { importante = true }).AssertOk().AssertJsonPath("importante", true);

        Assert.True(Banco.Tarefas.Single().Importante);
        Assert.Equal("A fazer", Banco.Tarefas.Single().Status);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Importante: não → sim");
    }

    [Fact]
    public void Put_json_em_tarefa_invisivel_e_proibido()
    {
        var alheia = CriarTarefa("Alheia");
        var comum = CriarPessoa("Comum", "comum@teste.com", "Analista");
        Entrar(comum);

        PutJson($"/tarefas/{alheia.Id}", new { status = "Pausada" }).AssertForbidden();
        Assert.Equal("A fazer", Banco.Tarefas.Single().Status);
    }

    [Fact]
    public void Banco_antigo_troca_aberta_por_a_fazer_e_ganha_colunas_novas()
    {
        var tarefa = CriarTarefa("Velha");
        Banco.Database.ExecuteSqlRaw("update tarefas set status = 'Aberta'");
        Banco.Database.ExecuteSqlRaw("alter table tarefas drop column importante");
        Banco.Database.ExecuteSqlRaw("alter table triagens drop column urgente");
        Assert.False(Banco.TemColuna("tarefas", "importante"));

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Assert.Equal("A fazer", Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id).Status);
        Assert.True(Banco.TemColuna("tarefas", "importante"));
        Assert.True(Banco.TemColuna("triagens", "urgente"));
        Assert.True(Banco.TemTabela("paginas_wiki"));
        Assert.Equal(["Emergência", "Muito urgente", "Urgente"], Banco.Triagens.Where(t => t.Urgente).Select(t => t.Titulo).ToList().Order());
    }

    [Fact]
    public void Banco_antigo_ganha_as_tabelas_e_a_coluna_do_planejamento()
    {
        Banco.Database.ExecuteSqlRaw("drop table ausencias; drop table blocos_planner; drop table lembretes; alter table pessoas drop column tema");
        Banco.Database.ExecuteSqlRaw("pragma user_version = 0");
        Assert.False(Banco.TemColuna("pessoas", "tema"));

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Banco.ChangeTracker.Clear();
        var pessoa = Banco.Pessoas.First();
        pessoa.TemaEscolhido = "escuro";
        var tarefa = CriarTarefa("Ligada");
        Banco.Ausencias.Add(new Ausencia { PessoaId = pessoa.Id, Tipo = "Férias", Inicio = new DateOnly(2026, 12, 1), Dias = 5, Observacao = "Praia" });
        Banco.BlocosDoPlanner.Add(new BlocoDoPlanner { PessoaId = pessoa.Id, Titulo = "Foco", Data = new DateOnly(2026, 11, 23), Hora = new TimeOnly(9, 30),
            DuracaoMinutos = 60, RepetirSemanalmente = true, ConcluidoEm = ["2026-11-23"], TarefaId = tarefa.Id });
        Banco.Lembretes.Add(new Lembrete { PessoaId = pessoa.Id, Titulo = "Água", Quando = new DateTime(2026, 11, 20, 9, 5, 0), Repetir = "diario",
            TocadoAte = new DateTime(2026, 11, 20, 9, 5, 0), AdiadoAte = new DateTime(2026, 11, 20, 9, 15, 0) });
        Banco.SaveChanges();

        Banco.ChangeTracker.Clear();
        Assert.Equal("escuro", Banco.Pessoas.Single(p => p.Id == pessoa.Id).TemaEscolhido);
        var ausencia = Banco.Ausencias.Single();
        Assert.Equal((new DateOnly(2026, 12, 1), 5, "Praia"), (ausencia.Inicio, ausencia.Dias, ausencia.Observacao));
        var bloco = Banco.BlocosDoPlanner.Single();
        Assert.Equal((new TimeOnly(9, 30), 60, true, tarefa.Id), (bloco.Hora!.Value, bloco.DuracaoMinutos, bloco.RepetirSemanalmente, bloco.TarefaId!.Value));
        Assert.Equal(["2026-11-23"], bloco.ConcluidoEm);
        var lembrete = Banco.Lembretes.Single();
        Assert.Equal((new DateTime(2026, 11, 20, 9, 5, 0), new DateTime(2026, 11, 20, 9, 15, 0)), (lembrete.TocadoAte!.Value, lembrete.AdiadoAte!.Value));
    }
}
