using Gsti.Controllers;
using Gsti.Infra;
using Gsti.Modelos;

namespace Gsti.Testes;

public class HojeTest : TesteBase
{
    [Fact]
    public void Mostra_os_indicadores_e_o_que_aconteceu_hoje()
    {
        EntrarComo();
        Post("/tarefas", new { titulo = "Trocar toner", status = "A fazer" });
        var toner = Banco.Tarefas.Single();
        PutJson($"/tarefas/{toner.Id}", new { status = "Concluída" });
        Post($"/tarefas/{toner.Id}/mensagens", new { texto = "Toner trocado no 2º andar" });
        var ssl = CriarTarefa("Renovar SSL", extra: t => t.Prazo = Relogio.Hoje);
        // Mudança de status que não é para Concluída: não pode contar em "Concluídas hoje".
        PutJson($"/tarefas/{ssl.Id}", new { status = "Em andamento" });
        CriarTarefa("Backup", "Em andamento", t => t.Prazo = Relogio.Hoje.AddDays(-2));
        // De ontem: não conta como aberta hoje.
        CriarTarefa("Antiga", extra: t => t.CreatedAt = Relogio.Agora.AddDays(-1));

        var corpo = Get("/hoje").AssertOk()
            .AssertSee("Status: A fazer → Concluída").AssertSee("Escreveu: Toner trocado no 2º andar").Corpo;

        void Indicador(int valor, string nome) => Assert.Matches($@"<strong>{valor}</strong> <span>{nome}</span>", corpo);
        Indicador(3, "Abertas hoje");
        Indicador(1, "Concluídas hoje");
        Indicador(2, "Em andamento");
        Indicador(1, "Vencem hoje");
        Indicador(1, "Atrasadas");
        Indicador(1, "Mensagens hoje");
    }

    [Fact]
    public void So_conta_as_tarefas_que_a_pessoa_ve()
    {
        Banco.Papeis.Add(new Papel { Nome = "Restrito", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        var eu = EntrarComo("Ana", "ana@exemplo.com", "Restrito", admin: false);
        CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);
        var alheia = CriarTarefa("Segredo de outro");
        Banco.Mensagens.Add(new Mensagem { TarefaId = alheia.Id, Texto = "Senha do roteador", AutorNome = "Outro" });
        Banco.SaveChanges();

        Get("/hoje").AssertOk().AssertSee("<strong>1</strong> <span>Abertas hoje</span>", false)
            .AssertDontSee("Senha do roteador").AssertDontSee("E-mails para revisar")
            // Sem kanban.ver, os indicadores não levam ao Kanban.
            .AssertDontSee("href=\"/kanban", false);
    }

    [Fact]
    public void Sem_tarefas_ver_nao_entra_e_a_raiz_leva_a_outra_tela()
    {
        Banco.Papeis.Add(new Papel { Nome = "Só e-mail", Permissoes = ["emails.usar"] });
        Banco.SaveChanges();
        EntrarComo("Bia", "bia@exemplo.com", "Só e-mail", admin: false);

        Get("/hoje").AssertForbidden();
        Get("/").AssertRedirect("/emails");
    }

    [Fact]
    public void Destaca_so_os_alertas_que_nao_estao_zerados()
    {
        EntrarComo();
        CriarTarefa("Backup", extra: t => t.Prazo = Relogio.Hoje.AddDays(-1));

        var corpo = Get("/hoje").AssertOk().Corpo;
        Assert.Matches(@"class=""hoje-indicador alerta"">\s*<a href=""/kanban\?visao=tabela""><strong>1</strong> <span>Atrasadas</span>", corpo);
        Assert.Matches(@"class=""hoje-indicador"">\s*<a href=""/kanban\?visao=calendario""><strong>0</strong> <span>Vencem hoje</span>", corpo);
    }

    [Fact]
    public void Dia_sem_nada_mostra_o_estado_vazio_e_o_menu_marca_hoje()
    {
        EntrarComo();

        Get("/hoje").AssertOk()
            .AssertSee("Nada aconteceu ainda hoje nas suas tarefas.")
            .AssertSee("<a href=\"/hoje\" title=\"Hoje\" aria-current=\"page\">", false)
            .AssertSeeInOrder("Hoje", "Tarefas", "E-mails");
    }

    [Fact]
    public void Linha_do_tempo_para_nos_registros_mais_recentes_e_avisa()
    {
        EntrarComo();
        var tarefa = CriarTarefa("Muito movimento");
        for (var i = 1; i <= HojeController.RegistrosNoDia + 2; i++)
        {
            Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = $"Registro {i:000}", AutorNome = "Robô" });
        }
        Banco.SaveChanges();

        Get("/hoje").AssertOk()
            .AssertSee("Escreveu: Registro 102").AssertDontSee("Escreveu: Registro 001")
            .AssertSee($"Mostrando os {HojeController.RegistrosNoDia} mais recentes de {HojeController.RegistrosNoDia + 2} registros de hoje.");
    }
}
