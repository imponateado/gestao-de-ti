using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class KanbanTest : TesteBase
{
    /// <summary>Papel com exatamente estas permissões e uma pessoa (não admin) que entra com ele.</summary>
    private Pessoa EntrarComPapel(params string[] permissoes)
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = [.. permissoes] });
        Banco.SaveChanges();
        return EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);
    }

    [Fact]
    public void Mostra_uma_coluna_por_status_com_contador()
    {
        EntrarComo();
        CriarTarefa("Trocar toner");
        CriarTarefa("Instalar VPN");
        CriarTarefa("Revisar backup", "Em revisão");

        Get("/kanban").AssertOk()
            .AssertSeeInOrder("Backlog", "A fazer", "Em andamento", "Em revisão", "Pausada", "Concluída")
            .AssertSee("data-contador=\"2\"", false)
            .AssertSee("data-contador=\"1\"", false)
            .AssertSee("Trocar toner").AssertSee("Revisar backup");
    }

    [Fact]
    public void Concluida_mostra_so_os_ultimos_14_dias()
    {
        EntrarComo();
        var antiga = CriarTarefa("Antiga concluída", "Concluída");
        var recente = CriarTarefa("Recente concluída", "Concluída");
        Banco.RegistrarEvento(antiga.Id, "Status: Em andamento → Concluída");
        Banco.RegistrarEvento(recente.Id, "Status: Em revisão → Concluída");
        Banco.Mensagens.Where(m => m.TarefaId == antiga.Id).ExecuteUpdate(s => s.SetProperty(m => m.CreatedAt, Relogio.Agora.AddDays(-20)));
        Banco.Mensagens.Where(m => m.TarefaId == recente.Id).ExecuteUpdate(s => s.SetProperty(m => m.CreatedAt, Relogio.Agora.AddDays(-1)));

        Get("/kanban").AssertOk().AssertSee("Recente concluída").AssertDontSee("Antiga concluída");
    }

    [Fact]
    public void Modal_leva_relacionada_que_nao_esta_no_quadro()
    {
        EntrarComo();
        var aberta = CriarTarefa("Aberta");
        var antiga = CriarTarefa("Antiga concluída", "Concluída");
        Banco.Relacionar(aberta, antiga);
        Banco.Tarefas.Where(t => t.Id == antiga.Id).ExecuteUpdate(s => s.SetProperty(t => t.UpdatedAt, Relogio.Agora.AddDays(-20)));

        // Sem ela no data-editar, salvar o modal desfaria a relação.
        Get("/kanban").AssertOk().AssertDontSee("Antiga concluída")
            .AssertSee($"&quot;relacionadas&quot;:[{antiga.Id}]", false);
    }

    [Fact]
    public void So_tarefas_visiveis()
    {
        var eu = EntrarComPapel("kanban.ver", "tarefas.ver", "tarefas.editar");
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);
        CriarTarefa("De outro");

        Get("/kanban").AssertOk().AssertSee("Minha").AssertDontSee("De outro");
    }

    [Fact]
    public void Filtra_por_responsavel_e_importantes()
    {
        EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        CriarTarefa("Do Bruno", extra: t => t.ResponsavelId = bruno.Id);
        CriarTarefa("Importante sem dono", extra: t => t.Importante = true);

        Get($"/kanban?responsavel_id={bruno.Id}").AssertOk().AssertSee("Do Bruno").AssertDontSee("Importante sem dono");
        Get("/kanban?importantes=1").AssertOk().AssertSee("Importante sem dono").AssertDontSee("Do Bruno");
    }

    [Fact]
    public void Cards_arrastaveis_apontam_para_a_tarefa()
    {
        EntrarComo();
        var bruno = CriarPessoa("Bruno", "bruno@exemplo.com");
        var triagem = Banco.Triagens.First();
        var tarefa = CriarTarefa("Trocar toner", extra: t => (t.ResponsavelId, t.TriagemId) = (bruno.Id, triagem.Id));
        Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = "Oi" });
        Banco.SaveChanges();

        Get("/kanban").AssertOk()
            .AssertSee("title=\"Bruno\"", false).AssertSee("Triagem: " + triagem.Titulo).AssertSee("title=\"1 mensagem\"", false)
            .AssertSee($"data-arrastavel data-url=\"/tarefas/{tarefa.Id}\"", false)
            .AssertSee("data-soltar data-campo=\"status\" data-valor=\"Em andamento\"", false)
            .AssertSee("<dialog id=\"mover\"", false);
    }

    [Fact]
    public void Sem_editar_os_cards_nao_sao_arrastaveis()
    {
        var eu = EntrarComPapel("kanban.ver", "tarefas.ver");
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);

        Get("/kanban").AssertOk().AssertSee("Minha").AssertDontSee("data-arrastavel", false).AssertDontSee("Mover para");
    }

    [Fact]
    public void Sem_permissao_e_proibido()
    {
        EntrarComPapel("tarefas.ver");

        Get("/kanban").AssertForbidden();
        Get("/tarefas").AssertOk().AssertDontSee("href=\"/kanban\"", false);
    }

    [Fact]
    public void Menu_mostra_o_kanban_no_grupo_planejamento()
    {
        EntrarComo();

        Get("/tarefas").AssertOk().AssertSeeInOrder("Planejamento", "Kanban").AssertSee("href=\"/kanban\"", false);
    }

    [Fact]
    public void Criar_pelo_kanban_volta_para_o_kanban()
    {
        EntrarComo();

        Post("/tarefas", new { titulo = "Nova", status = "Backlog", _voltar = "/kanban?importantes=1" }).AssertRedirect("/kanban?importantes=1");
        Post("/tarefas", new { titulo = "Outra", status = "Backlog", _voltar = "https://exemplo.com/" }).AssertRedirect("/tarefas");
    }
}
