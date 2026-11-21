using System.Globalization;
using Gsti.Controllers;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class SprintTest : TesteBase
{
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Br(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static DateOnly EstaSemana => SprintController.Segunda(Relogio.Hoje);

    private Resposta Incluir(DateOnly semana, Pessoa pessoa, string descricao) =>
        Post("/sprints/tarefas", new { semana = Iso(semana), pessoa_id = pessoa.Id, descricao });

    [Fact]
    public void Escolhe_as_pessoas_e_a_proxima_vira_a_da_semana_seguinte()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        CriarPessoa("Caio", "caio@exemplo.com");

        Get("/sprints").AssertOk().AssertSee("Ninguém na sprint ainda.").AssertSee("+ Adicionar à sprint");
        Incluir(EstaSemana, ana, "Login com passkey").AssertRedirect(SprintController.Endereco(EstaSemana));
        Incluir(EstaSemana.AddDays(7), bruno, "Tela de perfil").AssertSessionHasNoErrors();

        // Só da sprint: nada vai para o Kanban. As linhas são só as pessoas mencionadas.
        Assert.Equal(0, Banco.Tarefas.Count());
        // O + da última coluna não fica solto na célula (o devboard.css estreitaria a coluna como se fosse de ações).
        Assert.DoesNotMatch(@"<td data-rotulo=""Próxima sprint"" class=""sprint-proxima"">\s*(<span class=""fraco"">—</span>\s*)?<button", Get("/sprints").Corpo);
        Get("/sprints").AssertSeeInOrder("Ana", "Login com passkey", "Bruno", "Tela de perfil").AssertDontSee("<td data-rotulo=\"Pessoa\" class=\"titulo\">Caio", false);
        // Na semana seguinte, o que era a próxima é a da semana; a desta semana vai para o histórico, pela data.
        Get(SprintController.Endereco(EstaSemana.AddDays(7))).AssertOk()
            .AssertSee("Tela de perfil").AssertDontSee("Login com passkey")
            .AssertSee($"{EstaSemana:dd/MM} a {Br(EstaSemana.AddDays(6))}".Replace('-', '/'));
    }

    [Fact]
    public void Qualquer_dia_leva_a_semana_e_mostra_as_anteriores()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var antiga = EstaSemana.AddDays(-21);
        Incluir(antiga.AddDays(3), ana, "Migração antiga").AssertRedirect(SprintController.Endereco(antiga));

        Get($"/sprints?semana={Iso(antiga.AddDays(4))}").AssertOk()
            .AssertSee("Migração antiga").AssertSee("(já passou)").AssertSee($"value=\"{Iso(antiga)}\"", false);
        Get("/sprints").AssertSee("Semanas anteriores").AssertSee($"href=\"{SprintController.Endereco(antiga)}\"", false);
    }

    [Fact]
    public void Edita_tira_e_so_aceita_pessoa_ativa()
    {
        EntrarComo();
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        var pendente = CriarPessoa("Pedro", "pedro@exemplo.com", situacao: Pessoa.Pendente);

        Incluir(EstaSemana, pendente, "x").AssertSessionHasErrors("pessoa_id");
        Incluir(EstaSemana, ana, "").AssertSessionHasErrors("descricao");
        Incluir(EstaSemana, ana, "Backup");
        var plano = Banco.PlanosDaSprint.Single();

        Put($"/sprints/tarefas/{plano.Id}", new { semana = Iso(EstaSemana.AddDays(7)), pessoa_id = bruno.Id, descricao = "Backup do banco" })
            .AssertSessionHasNoErrors();
        var editado = Banco.PlanosDaSprint.AsNoTracking().Include(p => p.Sprint).Single();
        Assert.Equal((bruno.Id, "Backup do banco", EstaSemana.AddDays(7)), (editado.PessoaId, editado.Texto, editado.Sprint!.Inicio));

        Delete($"/sprints/tarefas/{plano.Id}").AssertRedirect(SprintController.Endereco(EstaSemana.AddDays(7)));
        Assert.False(Banco.PlanosDaSprint.Any());
        Assert.NotNull(Banco.PlanosDaSprint.IgnoreQueryFilters().Single().DeletedAt);
    }

    [Fact]
    public void Cada_item_e_uma_checklist_que_a_propria_pessoa_marca()
    {
        EntrarComo();
        Banco.Papeis.Add(new Papel { Nome = "Leitor", Permissoes = ["sprints.ver"] });
        Banco.SaveChanges();
        var lia = CriarPessoa("Lia", "lia@exemplo.com", "Leitor");
        var rui = CriarPessoa("Rui", "rui@exemplo.com", "Leitor");
        Incluir(EstaSemana, lia, "Inventário");
        Incluir(EstaSemana, rui, "Backup");
        var (inventario, backup) = (Banco.PlanosDaSprint.Single(p => p.Texto == "Inventário"), Banco.PlanosDaSprint.Single(p => p.Texto == "Backup"));
        Sair();

        Entrar(lia);
        Put($"/sprints/tarefas/{inventario.Id}", new { feito = "1" }).AssertRedirect(SprintController.Endereco(EstaSemana));
        Assert.True(Banco.PlanosDaSprint.AsNoTracking().Single(p => p.Id == inventario.Id).Feito);
        // O item do Rui ela só vê; e marcar não deixa editar o texto.
        Put($"/sprints/tarefas/{backup.Id}", new { feito = "1" }).AssertForbidden();
        Put($"/sprints/tarefas/{inventario.Id}", new { semana = Iso(EstaSemana), pessoa_id = lia.Id, descricao = "Outro texto" }).AssertForbidden();
        Get("/sprints").AssertSee("aria-checked=\"true\"", false).AssertSee("aria-label=\"A fazer\"", false).AssertSee("class=\"feito\"", false);

        Put($"/sprints/tarefas/{inventario.Id}", new { feito = "0" });
        Assert.False(Banco.PlanosDaSprint.AsNoTracking().Single(p => p.Id == inventario.Id).Feito);
    }

    [Fact]
    public void Quem_so_ve_enxerga_apenas_as_semanas_em_que_foi_mencionado()
    {
        EntrarComo();
        Banco.Papeis.Add(new Papel { Nome = "Leitor", Permissoes = ["sprints.ver"] });
        Banco.SaveChanges();
        var lia = CriarPessoa("Lia", "lia@exemplo.com", "Leitor");
        var rui = CriarPessoa("Rui", "rui@exemplo.com", "Leitor");
        Incluir(EstaSemana, lia, "Inventário");
        Incluir(EstaSemana.AddDays(-14), rui, "Coisa do Rui");
        Sair();

        Entrar(lia);
        Get("/sprints").AssertOk().AssertSee("Inventário").AssertDontSee("+ Adicionar à sprint").AssertSee("data-imprimir", false)
            .AssertSee("class=\"sprint-proxima\"", false);
        // Duas semanas atrás só menciona o Rui (e a próxima dela, a passada, ninguém): a Lia não vê nem no histórico.
        Get(SprintController.Endereco(EstaSemana.AddDays(-14))).AssertOk().AssertSee("Você não está na sprint desta semana.").AssertDontSee("Coisa do Rui");
        Get("/sprints").AssertDontSee($"href=\"{SprintController.Endereco(EstaSemana.AddDays(-14))}\"", false);
        Incluir(EstaSemana, lia, "x").AssertForbidden();
    }
}
