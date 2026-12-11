using Gsti.Modelos;

namespace Gsti.Testes;

public class NotificacaoTest : TesteBase
{
    [Fact]
    public void Marcar_na_conversa_notifica_a_pessoa_e_da_acesso_a_tarefa()
    {
        var ana = CriarPessoa("Ana", "ana@teste.com");
        var bia = CriarPessoa("Bia", "bia@teste.com");
        EntrarComo();
        var tarefa = CriarTarefa("Servidor fora do ar");

        // Sem ver_todas, a Ana ainda não enxerga a tarefa.
        Entrar(ana);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertForbidden();

        // Marca a Ana; quem escreve (@gestor), apelido que não existe e o meio de um e-mail não contam.
        EntrarComo("Gestor", "gestor@teste.com");
        PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "@ana, olha isso. @gestor @ninguem bia@teste.com @Ana." }).AssertCreated();
        var notificacao = Assert.Single(Banco.Notificacoes.ToList());
        Assert.Equal((ana.Id, tarefa.Id), (notificacao.PessoaId, notificacao.TarefaId));

        // A Ana passa a ver a tarefa e a notificação, nova, com o contador no menu.
        Entrar(ana);
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertOk();
        Get("/kanban?visao=tabela").AssertSee("Servidor fora do ar");
        Get("/notificacoes").AssertOk().AssertSee("#0001 Servidor fora do ar").AssertSee("Nova")
            .AssertSee("title=\"Notificações não lidas: 1\"", false);

        // Abrir marca como lida e leva à tarefa.
        Put($"/notificacoes/{notificacao.Id}").AssertRedirect($"/kanban?visao=tabela#editar-{tarefa.Id}");
        Banco.ChangeTracker.Clear();
        Assert.NotNull(Banco.Notificacoes.Single().LidaEm);
        Get("/notificacoes").AssertSee("Lida").AssertDontSee("Notificações não lidas", false);

        // A notificação é só da Ana.
        Entrar(bia);
        Get("/notificacoes").AssertDontSee("Servidor fora do ar");
        Put($"/notificacoes/{notificacao.Id}").AssertNotFound();
    }

    [Fact]
    public void A_conversa_traz_os_apelidos_para_o_autocompletar()
    {
        CriarPessoa("Ana", "ana@teste.com");
        CriarPessoa("Rui Um", "rui@um.com");
        CriarPessoa("Rui Dois", "rui@dois.com");
        CriarPessoa("Pedro", "pedro@teste.com", situacao: Pessoa.Pendente);
        EntrarComo("Gestor", "gestor@teste.com");
        CriarTarefa("Servidor fora do ar");

        // Só quem uma marcação alcança: sem apelido repetido, sem pendente e sem quem está escrevendo.
        Get("/kanban").AssertOk().AssertSee("{\"apelido\":\"ana\",\"nome\":\"Ana\"}")
            .AssertDontSee("\"rui\"").AssertDontSee("\"pedro\"").AssertDontSee("\"gestor\"");
    }

    [Fact]
    public void Tarefa_excluida_some_das_notificacoes()
    {
        var ana = CriarPessoa("Ana", "ana@teste.com");
        EntrarComo();
        var tarefa = CriarTarefa("Servidor fora do ar");
        PostJson($"/tarefas/{tarefa.Id}/mensagens", new { texto = "@ana" }).AssertCreated();
        Delete($"/tarefas/{tarefa.Id}").AssertRedirect();

        Entrar(ana);
        Get("/notificacoes").AssertOk().AssertDontSee("Servidor fora do ar");
        Put($"/notificacoes/{Banco.Notificacoes.Single().Id}").AssertNotFound();
    }
}
