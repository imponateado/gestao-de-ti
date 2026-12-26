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
            .AssertJsonPath("status", "Em andamento").AssertJsonPath("id", tarefa.Id);

        Assert.Equal("Trocar toner", Banco.Tarefas.Single().Titulo);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonFragment("texto", "Status: A fazer → Em andamento");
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
    public void Banco_antigo_troca_aberta_por_a_fazer()
    {
        var tarefa = CriarTarefa("Velha");
        Banco.Database.ExecuteSqlRaw("update tarefas set status = 'Aberta'");

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Assert.Equal("A fazer", Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id).Status);
        Assert.True(Banco.TemTabela("paginas_wiki"));
    }

    [Fact]
    public void Banco_antigo_renomeia_as_triagens_para_o_nome_do_quadrante()
    {
        var ids = new[] { "Emergência", "Urgência", "Importante", "Não urgente" }.Select(n => CriarTarefa(n, extra: t => t.Triagem = n).Id).ToArray();

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Assert.Equal(
            ["Urgente + Importante", "Urgente + Não importante", "Não urgente + Importante", "Não urgente + Não importante"],
            ids.Select(id => Banco.Tarefas.AsNoTracking().Single(t => t.Id == id).Triagem));
    }

    [Fact]
    public void Banco_antigo_ganha_a_coluna_descricao_da_tarefa()
    {
        var tarefa = CriarTarefa("Antiga");
        Banco.Database.ExecuteSqlRaw("alter table tarefas drop column descricao");
        Assert.False(Banco.TemColuna("tarefas", "descricao"));
        Banco.ChangeTracker.Clear();

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Assert.True(Banco.TemColuna("tarefas", "descricao"));
        var salva = Banco.Tarefas.AsNoTracking().Single(t => t.Id == tarefa.Id);
        Assert.Equal("Antiga", salva.Titulo);
        Assert.Null(salva.Descricao);
    }

    [Fact]
    public void Banco_antigo_troca_a_tabela_de_triagens_pelo_nome_na_tarefa()
    {
        var ids = new[] { "Emergência", "Pouco urgente", "Só urgente", "Pouco e nada", "Nada" }.Select(t => CriarTarefa(t).Id).ToArray();
        Banco.Mensagens.Add(new Mensagem { TarefaId = ids[0], Texto = "Continua aqui" });
        var gestor = Banco.Papeis.Single(p => p.Nome == "Gestor");
        gestor.Permissoes = [.. gestor.Permissoes!, "triagens.ver", "triagens.editar"];
        Banco.SaveChanges();
        // O esquema de antes: a tabela triagens e, na tarefa, triagem_id com as caixas urgente e importante.
        Banco.Database.ExecuteSqlRaw($"""
            create table triagens ("id" integer primary key autoincrement not null, "titulo" text not null, "cor" text not null,
                "urgente" integer not null default 0, "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer);
            insert into triagens (id, titulo, cor) values (1, 'Emergência', '#d32f2f'), (2, 'Pouco urgente', '#388e3c');
            alter table tarefas drop column triagem;
            alter table tarefas add column triagem_id integer null references triagens ("id") on delete set null;
            alter table tarefas add column urgente integer not null default 0;
            alter table tarefas add column importante integer not null default 0;
            create index "IX_tarefas_triagem_id" on tarefas ("triagem_id");
            update tarefas set triagem_id = 1, urgente = 1 where id = {ids[0]};
            update tarefas set triagem_id = 2, importante = 1 where id = {ids[1]};
            update tarefas set urgente = 1 where id = {ids[2]};
            update tarefas set triagem_id = 2 where id = {ids[3]};
            """);
        Banco.ChangeTracker.Clear();

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        // O título que está na lista fica; senão vale o quadrante das caixas.
        Assert.Equal(["Urgente + Importante", "Não urgente + Importante", "Urgente + Não importante", "Não urgente + Não importante", null],
            ids.Select(id => Banco.Tarefas.AsNoTracking().Single(t => t.Id == id).Triagem));
        Assert.False(Banco.TemTabela("triagens"));
        foreach (var coluna in new[] { "triagem_id", "urgente", "importante" }) Assert.False(Banco.TemColuna("tarefas", coluna), coluna);
        Assert.Equal(1, Banco.Mensagens.Count(m => m.TarefaId == ids[0]));
        Assert.Equal(1, Banco.Database.SqlQuery<int>($"select count(*) as Value from sqlite_master where name = 'IX_tarefas_quadro_id'").Single());
        Assert.Equal(1, Banco.Database.SqlQuery<int>($"select foreign_keys as Value from pragma_foreign_keys").Single());
        Assert.DoesNotContain(Banco.Papeis.AsNoTracking().Single(p => p.Nome == "Gestor").Permissoes!, p => p.StartsWith("triagens."));
    }

    [Fact]
    public void Banco_antigo_ganha_as_tabelas_e_a_coluna_do_planejamento()
    {
        Banco.Database.ExecuteSqlRaw("drop table blocos_planner; drop table lembretes; alter table pessoas drop column tema");
        Banco.Database.ExecuteSqlRaw("pragma user_version = 0");
        Assert.False(Banco.TemColuna("pessoas", "tema"));

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        Banco.ChangeTracker.Clear();
        var pessoa = Banco.Pessoas.First();
        pessoa.TemaEscolhido = "escuro";
        var tarefa = CriarTarefa("Ligada");
        Banco.BlocosDoPlanner.Add(new BlocoDoPlanner { PessoaId = pessoa.Id, Titulo = "Foco", Data = new DateOnly(2026, 11, 23), Hora = new TimeOnly(9, 30),
            DuracaoMinutos = 60, RepetirSemanalmente = true, ConcluidoEm = ["2026-11-23"], TarefaId = tarefa.Id });
        Banco.Lembretes.Add(new Lembrete { PessoaId = pessoa.Id, Titulo = "Água", Quando = new DateTime(2026, 11, 20, 9, 5, 0), Repetir = "diario",
            TocadoAte = new DateTime(2026, 11, 20, 9, 5, 0), AdiadoAte = new DateTime(2026, 11, 20, 9, 15, 0) });
        Banco.SaveChanges();

        Banco.ChangeTracker.Clear();
        Assert.Equal("escuro", Banco.Pessoas.Single(p => p.Id == pessoa.Id).TemaEscolhido);
        var bloco = Banco.BlocosDoPlanner.Single();
        Assert.Equal((new TimeOnly(9, 30), 60, true, tarefa.Id), (bloco.Hora!.Value, bloco.DuracaoMinutos, bloco.RepetirSemanalmente, bloco.TarefaId!.Value));
        Assert.Equal(["2026-11-23"], bloco.ConcluidoEm);
        var lembrete = Banco.Lembretes.Single();
        Assert.Equal((new DateTime(2026, 11, 20, 9, 5, 0), new DateTime(2026, 11, 20, 9, 15, 0)), (lembrete.TocadoAte!.Value, lembrete.AdiadoAte!.Value));
    }
}
