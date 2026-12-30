using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

/// <summary>A página de cada sprint (/sprints/{id}): por pessoa, as tarefas do Kanban e os itens, ao lado da próxima sprint.</summary>
public class SprintTest : TesteBase
{
    private Sprint CriarSprint(string nome, int deHoje, int dias = 13)
    {
        var sprint = new Sprint { Nome = nome, Inicio = Relogio.Hoje.AddDays(deHoje), Fim = Relogio.Hoje.AddDays(deHoje + dias) };
        Banco.Sprints.Add(sprint);
        Banco.SaveChanges();
        return sprint;
    }

    private Resposta Incluir(Sprint sprint, Pessoa pessoa, string descricao) =>
        Post("/sprints/itens", new { sprint_id = sprint.Id, pessoa_id = pessoa.Id, descricao, _pagina = sprint.Id });

    [Fact]
    public void Mostra_por_pessoa_as_tarefas_e_os_itens_desta_sprint_e_da_proxima()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        CriarPessoa("Caio", "caio@exemplo.com");
        var atual = CriarSprint("Sprint 7", -3);
        var proxima = CriarSprint("Sprint 8", 11);
        CriarSprint("Sprint 6", -17);

        Get($"/sprints/{atual.Id}").AssertOk().AssertSee("Nada nesta sprint ainda.").AssertSee("+ Adicionar à sprint");
        CriarTarefa("Login com passkey", "Em andamento", t => (t.SprintId, t.ResponsavelId) = (atual.Id, ana.Id));
        CriarTarefa("Sem dono", extra: t => t.SprintId = atual.Id);
        Incluir(atual, ana, "Apresentar para a diretoria").AssertRedirect($"/sprints/{atual.Id}#editar-1");
        // Adicionado à próxima pela página desta: volta para esta (_pagina).
        Post("/sprints/itens", new { sprint_id = proxima.Id, pessoa_id = bruno.Id, descricao = "Tela de perfil", _pagina = atual.Id }).AssertRedirect($"/sprints/{atual.Id}#editar-2");

        // Um item não vira tarefa do Kanban. As linhas são só as pessoas que aparecem, e as tarefas sem dono no fim.
        Assert.Equal(2, Banco.Tarefas.Count());
        var corpo = Get($"/sprints/{atual.Id}").AssertOk()
            .AssertSee("Sprint 7").AssertSee("Sprint 8")
            .AssertSeeInOrder("Ana", "Login com passkey", "Em andamento", "Apresentar para a diretoria", "Bruno", "Tela de perfil", "Sem responsável", "Sem dono")
            .AssertDontSee("<td data-rotulo=\"Pessoa\" class=\"titulo\">Caio", false).Corpo;
        // O + da última coluna não fica solto na célula (o devboard.css estreitaria a coluna como se fosse de ações).
        Assert.DoesNotMatch(@"<td data-rotulo=""Próxima sprint"" class=""sprint-proxima"">\s*(<span class=""fraco"">—</span>\s*)?<button", corpo);
        // Navega pela data: a anterior e a próxima.
        Assert.Contains("title=\"Sprint anterior: Sprint 6\"", corpo);
        Assert.Contains($"href=\"/sprints/{proxima.Id}\"", corpo);
        // Na página da próxima, ela é "esta sprint" e não há outra depois.
        Get($"/sprints/{proxima.Id}").AssertOk().AssertSee("Tela de perfil").AssertDontSee("Login com passkey").AssertSee("nenhuma cadastrada");
        Get("/sprints/999").AssertNotFound();
    }

    [Fact]
    public void Edita_tira_e_so_aceita_pessoa_ativa()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        var pendente = CriarPessoa("Pedro", "pedro@exemplo.com", situacao: Pessoa.Pendente);
        var atual = CriarSprint("Sprint 7", -3);
        var proxima = CriarSprint("Sprint 8", 11);

        Incluir(atual, pendente, "x").AssertSessionHasErrors("pessoa_id");
        Incluir(atual, ana, "").AssertSessionHasErrors("descricao");
        Post("/sprints/itens", new { sprint_id = 999, pessoa_id = ana.Id, descricao = "x" }).AssertSessionHasErrors("sprint_id");
        Incluir(atual, ana, "Backup");
        var item = Banco.PlanosDaSprint.Single();

        Put($"/sprints/itens/{item.Id}", new { sprint_id = proxima.Id, pessoa_id = bruno.Id, descricao = "Backup do banco" }).AssertSessionHasNoErrors();
        var editado = Banco.PlanosDaSprint.AsNoTracking().Single();
        Assert.Equal((bruno.Id, "Backup do banco", proxima.Id), (editado.PessoaId, editado.Texto, editado.SprintId));

        // Sem _pagina, volta para a página da sprint do item.
        Delete($"/sprints/itens/{item.Id}").AssertRedirect($"/sprints/{proxima.Id}");
        Assert.False(Banco.PlanosDaSprint.Any());
        Assert.NotNull(Banco.PlanosDaSprint.IgnoreQueryFilters().Single().DeletedAt);
    }

    [Fact]
    public void Cada_item_tem_status_que_a_propria_pessoa_troca()
    {
        EntrarComo();
        Banco.Papeis.Add(new Papel { Nome = "Leitor", Permissoes = ["sprints.ver"] });
        Banco.SaveChanges();
        var lia = CriarPessoa("Lia", "lia@exemplo.com", "Leitor");
        var rui = CriarPessoa("Rui", "rui@exemplo.com", "Leitor");
        var atual = CriarSprint("Sprint 7", -3);
        Incluir(atual, lia, "Inventário");
        Incluir(atual, rui, "Backup");
        var (inventario, backup) = (Banco.PlanosDaSprint.Single(p => p.Texto == "Inventário"), Banco.PlanosDaSprint.Single(p => p.Texto == "Backup"));
        string Status(int id) => Banco.PlanosDaSprint.AsNoTracking().Single(p => p.Id == id).Situacao;
        Assert.Equal("Parado", Status(inventario.Id));
        Sair();

        Entrar(lia);
        Put($"/sprints/itens/{inventario.Id}", new { situacao = "Em andamento", _pagina = atual.Id }).AssertRedirect($"/sprints/{atual.Id}");
        Assert.Equal("Em andamento", Status(inventario.Id));
        // "Outro…": o seletor vem vazio e o texto vem no campo de escrever.
        Put($"/sprints/itens/{inventario.Id}", new { situacao = "", situacao_outro = " Esperando fornecedor " }).AssertSessionHasNoErrors();
        Assert.Equal("Esperando fornecedor", Status(inventario.Id));
        Put($"/sprints/itens/{inventario.Id}", new { situacao = "", situacao_outro = "" }).AssertSessionHasErrors("situacao");
        // O status escrito aparece como opção marcada do seletor; o campo de escrever fica escondido, numa linha só dele.
        Get($"/sprints/{atual.Id}").AssertSee("<option selected>Esperando fornecedor</option>", false).AssertSee("<option value=\"\">Outro…</option>", false)
            .AssertSee($"form=\"status-{inventario.Id}\" name=\"situacao_outro\"", false)
            // O item do Rui ela só vê: o status aparece como texto, sem seletor.
            .AssertSee("<span class=\"status \">Parado</span>", false);

        // O item do Rui ela não troca; e trocar o status não deixa editar o texto.
        Put($"/sprints/itens/{backup.Id}", new { situacao = "Feito" }).AssertForbidden();
        Put($"/sprints/itens/{inventario.Id}", new { sprint_id = atual.Id, pessoa_id = lia.Id, descricao = "Outro texto" }).AssertForbidden();

        Put($"/sprints/itens/{inventario.Id}", new { situacao = "Feito" });
        Get($"/sprints/{atual.Id}").AssertSee("class=\"feito\"", false);
        // Na tela o status do item fica só no seletor: a cópia para o PDF não leva a classe status (que o DevBoard mostraria).
        Assert.DoesNotMatch(@"class=""status so-impressao", Get($"/sprints/{atual.Id}").Corpo);
        Assert.Contains("<span class=\"so-impressao\">Feito</span>", Get($"/sprints/{atual.Id}").Corpo);
    }

    [Fact]
    public void Quem_so_ve_enxerga_os_itens_so_das_sprints_em_que_foi_incluido_e_as_tarefas_que_ja_enxerga()
    {
        EntrarComo();
        Banco.Papeis.Add(new Papel { Nome = "Leitor", Permissoes = ["sprints.ver", "tarefas.ver"] });
        Banco.SaveChanges();
        var lia = CriarPessoa("Lia", "lia@exemplo.com", "Leitor");
        var rui = CriarPessoa("Rui", "rui@exemplo.com", "Leitor");
        var atual = CriarSprint("Sprint 7", -3);
        var antiga = CriarSprint("Sprint 5", -40);
        CriarSprint("Sprint 6", -20); // a próxima da antiga, sem a Lia: ela não aparece em nenhuma das duas colunas
        Incluir(atual, lia, "Inventário");
        Incluir(antiga, rui, "Coisa do Rui");
        CriarTarefa("Tarefa da Lia", extra: t => (t.SprintId, t.ResponsavelId) = (antiga.Id, lia.Id));
        CriarTarefa("Tarefa do Rui", extra: t => (t.SprintId, t.ResponsavelId) = (antiga.Id, rui.Id));
        Sair();

        Entrar(lia);
        Get($"/sprints/{atual.Id}").AssertOk().AssertSee("Inventário").AssertDontSee("+ Adicionar à sprint").AssertSee($"href=\"/sprints/{atual.Id}/sprint.pdf\"", false)
            .AssertSee("class=\"sprint-proxima\"", false);
        // Na sprint antiga a Lia não foi incluída: não vê os itens, e das tarefas só a dela (sem tarefas.ver_todas).
        Get($"/sprints/{antiga.Id}").AssertOk().AssertSee("Tarefa da Lia").AssertDontSee("Tarefa do Rui").AssertDontSee("Coisa do Rui")
            .AssertSee("aparecem só para quem monta a sprint");
        Incluir(atual, lia, "x").AssertForbidden();
        Post("/sprints", new { nome = "Outra", inicio = "01/01/2026", fim = "02/01/2026" }).AssertForbidden();
    }

    [Fact]
    public void Planilha_da_sprint_com_tarefas_e_itens_das_duas_colunas()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var atual = CriarSprint("Sprint 7", -3);
        var proxima = CriarSprint("Sprint 8", 11);
        var tarefa = CriarTarefa("Login", "Em andamento", t => (t.SprintId, t.ResponsavelId) = (atual.Id, ana.Id));
        Incluir(atual, ana, "Inventário");
        Incluir(proxima, ana, "=Fórmula");

        var resposta = Get($"/sprints/{atual.Id}/planilha.xlsx").AssertOk();
        Assert.Equal(Gsti.Servicos.Exportacao.TipoXlsx, resposta.Cabecalho("Content-Type"));
        using var planilha = resposta.Planilha();
        var linhas = planilha.Worksheet("Sprint").Table("Sprint").DataRange.Rows()
            .Select(l => string.Join(";", l.Cells().Select(c => c.GetFormattedString()))).ToList();
        Assert.Equal([
            $"Sprint 7;{atual.Periodo()};Ana;Tarefa;{tarefa.Numero()};Login;Em andamento",
            $"Sprint 7;{atual.Periodo()};Ana;Item;;Inventário;Parado",
            $"Sprint 8;{proxima.Periodo()};Ana;Item;;=Fórmula;Parado",
        ], linhas);
        Assert.False(planilha.Worksheet("Sprint").Search("=Fórmula").Single().HasFormula);

        var pdf = Get($"/sprints/{atual.Id}/sprint.pdf").AssertOk();
        Assert.Equal("application/pdf", pdf.Cabecalho("Content-Type"));
        Assert.StartsWith("%PDF", pdf.Corpo);
        Get("/sprints/999/sprint.pdf").AssertNotFound();
    }
}
