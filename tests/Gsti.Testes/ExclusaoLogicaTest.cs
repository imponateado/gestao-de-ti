using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class ExclusaoLogicaTest : TesteBase
{
    private readonly Pessoa _admin;

    public ExclusaoLogicaTest() => _admin = EntrarComo();

    [Fact]
    public void Excluir_guarda_quando_e_quem_e_o_registro_some_das_telas()
    {
        var tarefa = CriarTarefa("Trocar toner");
        var urgencia = Banco.Triagens.Single(t => t.Titulo == "Urgente");

        Delete($"/tarefas/{tarefa.Id}").AssertRedirect("/kanban");
        Delete($"/triagens/{urgencia.Id}").AssertRedirect("/triagens");

        foreach (IExclusaoLogica guardado in new IExclusaoLogica[]
                 {
                     Banco.Tarefas.IgnoreQueryFilters().Single(t => t.Id == tarefa.Id),
                     Banco.Triagens.IgnoreQueryFilters().Single(t => t.Id == urgencia.Id),
                 })
        {
            Assert.NotNull(guardado.DeletedAt);
            Assert.Equal(_admin.Id, guardado.ExcluidoPorId);
        }

        Get("/kanban?visao=tabela").AssertDontSee("Trocar toner");
        Get("/triagens").AssertDontSee("Urgente").AssertSee("Emergência");

        // Restaurar (ainda sem tela) traz de volta e esquece quem excluiu.
        var excluida = Banco.Tarefas.IgnoreQueryFilters().Single(t => t.Id == tarefa.Id);
        Banco.Restaurar(excluida);
        Banco.SaveChanges();
        Assert.Null(Banco.Tarefas.Single(t => t.Id == tarefa.Id).ExcluidoPorId);
        Get("/kanban?visao=tabela").AssertSee("Trocar toner");
    }

    [Fact]
    public void Excluido_libera_o_nome_e_nao_vale_mais_nas_validacoes()
    {
        var urgencia = Banco.Triagens.Single(t => t.Titulo == "Urgente");
        Delete($"/triagens/{urgencia.Id}");

        // O título volta a poder ser usado...
        Post("/triagens", new { titulo = "Urgente", cor = "#ffa000" }).AssertSessionHasNoErrors();
        Assert.Equal(2, Banco.Triagens.IgnoreQueryFilters().Count(t => t.Titulo == "Urgente"));

        // ...e a triagem excluída não pode mais ser escolhida numa tarefa.
        Post("/tarefas", new { titulo = "X", status = "A fazer", triagem_id = urgencia.Id }).AssertSessionHasErrors("triagem_id");

        // Com pessoas também: o e-mail de quem foi excluído pode ser cadastrado de novo.
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        Delete($"/pessoas/{ana.Id}");
        Post("/pessoas", new { nome = "Ana Nova", email = "ana@exemplo.com", papel = "Analista", admin = "0" }).AssertSessionHasNoErrors();
        Assert.Equal(["Ana Nova"], Banco.Pessoas.Where(p => p.Email == "ana@exemplo.com").Select(p => p.Nome));
    }

    [Fact]
    public void Excluir_pessoa_destroi_as_credenciais_e_recusar_solicitacao_apaga_de_verdade()
    {
        var ana = CriarPessoa("Ana", "ana@exemplo.com");
        ana.GerarConvite("http://localhost");
        var conexao = new Conexao { PessoaId = ana.Id, Provedor = "google", IdExterno = "g-1", Token = "segredo", EscoposConcedidos = [.. Conexao.Escopos["google"]] };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();
        Banco.EmailsRecebidos.Add(new EmailRecebido { ConexaoId = conexao.Id, IdExterno = "m1", Impressao = new string('a', 64), Corpo = "x" });
        Banco.SaveChanges();

        Delete($"/pessoas/{ana.Id}").AssertRedirect("/pessoas");

        var guardada = Banco.Pessoas.IgnoreQueryFilters().Single(p => p.Id == ana.Id);
        Assert.NotNull(guardada.DeletedAt);
        Assert.Null(guardada.ConviteHash);
        Assert.Equal(0, Banco.Conexoes.Count());       // tokens apagados de verdade
        Assert.Equal(0, Banco.EmailsRecebidos.Count()); // os e-mails daquela caixa vão junto

        var pedido = CriarPessoa("Luis", "luis@cliente.com", situacao: Pessoa.Pendente);
        Delete($"/pessoas/{pedido.Id}").AssertRedirect("/pessoas");
        Assert.Null(Banco.Pessoas.IgnoreQueryFilters().FirstOrDefault(p => p.Id == pedido.Id));
    }

    [Fact]
    public async Task Resposta_por_email_nao_entra_em_tarefa_excluida()
    {
        var tarefa = CriarTarefa("Nota");
        Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = "Segue a nota", Impressao = EmailRecebido.ImpressaoDoId("nota@eu") });
        Banco.Excluir(Banco.Tarefas.Single(t => t.Id == tarefa.Id));
        var conexao = new Conexao { PessoaId = _admin.Id, Provedor = "google", IdExterno = "g-1" };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();

        var resposta = new EmailRecebido
        {
            ConexaoId = conexao.Id, IdExterno = "r1", Impressao = EmailRecebido.ImpressaoDoId("resposta@luis"),
            Referencias = [EmailRecebido.ImpressaoDoId("nota@eu")], Corpo = "Recebido.",
        };

        await Servico<RecebimentoDeEmails>().Destinar(resposta);

        Assert.Equal((EmailRecebido.Pendente, (int?)null), (resposta.Situacao, resposta.TarefaId));
        Assert.Equal(1, Banco.Mensagens.Count(m => m.TarefaId == tarefa.Id));
    }
}
