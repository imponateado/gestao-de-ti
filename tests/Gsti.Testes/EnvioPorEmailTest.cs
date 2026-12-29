using System.Buffers.Text;
using System.Text.Json.Nodes;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;

namespace Gsti.Testes;

public class EnvioPorEmailTest : TesteBase
{
    private const string Gmail = "https://gmail.googleapis.com/gmail/v1/users/me";

    private Tarefa TarefaComConexao()
    {
        var eu = EntrarComo();
        Banco.Conexoes.Add(new Conexao
        {
            PessoaId = eu.Id, Provedor = "google", IdExterno = "c-1", Email = "eu@gmail.com", Nome = "Eu",
            Token = "token", ExpiraEm = Relogio.Agora.AddHours(1), EscoposConcedidos = [.. Conexao.Escopos["google"]], Pasta = "Label_1",
        });
        Banco.SaveChanges();
        var tarefa = CriarTarefa("Impressora do 2º andar", extra: t => (t.Tags, t.Checklist) = (["infra"], ["[x] Trocar toner", "[ ] Testar"]));
        Banco.RegistrarEvento(tarefa.Id, "Status: A fazer → Em andamento");
        return tarefa;
    }

    [Fact]
    public void Card_envia_a_tarefa_e_o_historico_e_registra_na_conversa()
    {
        var tarefa = TarefaComConexao();
        Http.Fingir(Gmail + "/messages/send", new { id = "s1", threadId = "t9" });

        Get("/kanban").AssertSee($"data-enviar-email=\"{tarefa.Id}\"", false).AssertSee("id=\"enviar-email\"", false);
        PostJson($"/tarefas/{tarefa.Id}/envios", new { para = "joao@cliente.com, ana@cliente.com" })
            .AssertCreated().AssertJsonPath("mensagem", $"Tarefa #{tarefa.Numero()} enviada para joao@cliente.com, ana@cliente.com.");

        var raw = JsonNode.Parse(Http.Pedidos.Single(p => p.Url == Gmail + "/messages/send").Corpo)!["raw"]!.GetValue<string>();
        var email = new LeitorDeEml().Ler(Base64Url.DecodeFromChars(raw));
        Assert.Equal($"[#{tarefa.Numero()}] Impressora do 2º andar", email.Assunto);
        Assert.Equal("joao@cliente.com, ana@cliente.com", email.Para);
        Assert.Contains("Checklist: 1 de 2 feitos", email.Corpo);
        Assert.Contains("Status: A fazer → Em andamento", email.Corpo);
        Assert.Contains(Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).Select(m => m.Texto).ToList(),
            t => t == "Enviada por e-mail para joao@cliente.com, ana@cliente.com.");
    }

    [Fact]
    public void Recusa_endereco_invalido_e_quem_nao_conectou_uma_caixa()
    {
        var tarefa = TarefaComConexao();
        PostJson($"/tarefas/{tarefa.Id}/envios", new { para = "joao@cliente.com, nao-e-email" }).AssertUnprocessable().AssertJsonValidationErrors("para");
        PostJson($"/tarefas/{tarefa.Id}/envios", new { para = "" }).AssertUnprocessable().AssertJsonValidationErrors("para");

        Banco.Conexoes.RemoveRange(Banco.Conexoes);
        Banco.SaveChanges();
        PostJson($"/tarefas/{tarefa.Id}/envios", new { para = "joao@cliente.com" }).AssertUnprocessable()
            .AssertJsonPath("message", "Conecte uma conta de e-mail em Configurações → Conexões para enviar.");
        Assert.False(Http.FoiPedido(p => p.Url == Gmail + "/messages/send"));
    }

    [Fact]
    public void Ao_mover_card_de_email_avisa_na_conversa_de_origem()
    {
        var tarefa = TarefaComConexao();
        var conexao = Banco.Conexoes.Single();
        Banco.EmailsRecebidos.Add(new EmailRecebido
        {
            ConexaoId = conexao.Id, IdExterno = "m1", ThreadId = "t1", MessageId = "m1@cliente", Impressao = EmailRecebido.ImpressaoDoId("m1@cliente"),
            Assunto = "Impressora parou", De = "João <joao@cliente.com>", DeEmail = "joao@cliente.com", Para = "Eu <eu@gmail.com>",
            RecebidoEm = Relogio.Agora.AddHours(-1), Corpo = "Não liga.", Situacao = EmailRecebido.Aprovado, TarefaId = tarefa.Id,
        });
        Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = "Não liga.", AutorNome = "João", Impressao = EmailRecebido.ImpressaoDoId("m1@cliente") });
        Banco.SaveChanges();
        Http.Fingir(Gmail + "/messages/send", new { id = "s2", threadId = "t1" });

        // O card sabe que veio de e-mail, e a folha "Mover para…" tem a opção.
        Get("/kanban").AssertSee("data-de-email", false).AssertSee("data-avisar-email", false);
        PutJson($"/tarefas/{tarefa.Id}", new { status = "Em andamento" }).AssertOk();
        PostJson($"/tarefas/{tarefa.Id}/envios", new { na_conversa = "1" }).AssertCreated()
            .AssertJsonPath("mensagem", $"Tarefa #{tarefa.Numero()} avisada por e-mail na conversa: joao@cliente.com.");

        var corpo = JsonNode.Parse(Http.Pedidos.Single(p => p.Url == Gmail + "/messages/send").Corpo)!;
        Assert.Equal("t1", corpo["threadId"]!.GetValue<string>());
        var email = new LeitorDeEml().Ler(Base64Url.DecodeFromChars(corpo["raw"]!.GetValue<string>()));
        Assert.Equal("Re: Impressora parou", email.Assunto);
        Assert.Equal(["m1@cliente"], email.Referencias);
        Assert.Contains("Status: Em andamento", email.Corpo);
        Assert.Contains("Não liga.", email.Corpo);
        // O registro leva a impressão do envio: a cópia nos Enviados não volta como mensagem nova.
        Assert.NotNull(Banco.Mensagens.Single(m => m.TarefaId == tarefa.Id && m.Texto.StartsWith("Avisado por e-mail na conversa")).Impressao);
    }

    [Fact]
    public void Avisar_na_conversa_so_para_tarefa_que_veio_de_email()
    {
        var tarefa = TarefaComConexao();
        Get("/kanban").AssertDontSee("data-de-email>", false);
        PostJson($"/tarefas/{tarefa.Id}/envios", new { na_conversa = "1" }).AssertUnprocessable()
            .AssertJsonPath("message", "Esta tarefa não veio de um e-mail: use o envelope do card para escolher os destinatários.");
    }

    [Fact]
    public void Sem_a_permissao_de_email_nao_ha_botao_nem_envio()
    {
        Banco.Papeis.Add(new Papel { Nome = "Sem e-mail", Permissoes = ["tarefas.ver"] });
        Banco.SaveChanges();
        var eu = EntrarComo("Sem Email", "sem.email@exemplo.com", "Sem e-mail", admin: false);
        var tarefa = CriarTarefa("Minha", extra: t => t.ResponsavelId = eu.Id);

        Get("/kanban").AssertOk().AssertDontSee("data-enviar-email", false);
        PostJson($"/tarefas/{tarefa.Id}/envios", new { para = "a@b.com" }).AssertForbidden();
    }

    [Fact]
    public void Envio_com_copias_assunto_mensagem_variaveis_e_anexos_da_tarefa()
    {
        var tarefa = TarefaComConexao();
        tarefa.Descricao = "Toner acabou.";
        Servico<Disco>().Gravar("anexos/relatorio", "conteúdo"u8.ToArray());
        Banco.Mensagens.Add(new Mensagem
        {
            TarefaId = tarefa.Id, Texto = "Ainda não trocado.",
            Anexos = [new Anexo { Nome = "relatorio.txt", Caminho = "anexos/relatorio", Tipo = "text/plain", Tamanho = 9 }],
        });
        Banco.SaveChanges();
        Http.Fingir(Gmail + "/messages/send", new { id = "s1", threadId = "t9" });

        PostJson($"/tarefas/{tarefa.Id}/envios", new
        {
            para = "joao@cliente.com", cc = "ana@cliente.com", cco = "chefe@cliente.com",
            assunto = "Sobre {{card.titulo}} ({{card.coluna}})", mensagem = "Oi! {{card.descricao}}", incluir_anexos = true,
        }).AssertCreated();

        var raw = JsonNode.Parse(Http.Pedidos.Single(p => p.Url == Gmail + "/messages/send").Corpo)!["raw"]!.GetValue<string>();
        var bruto = Base64Url.DecodeFromChars(raw);
        var email = new LeitorDeEml().Ler(bruto);
        Assert.Equal("Sobre Impressora do 2º andar (A fazer)", email.Assunto);
        Assert.Equal(("joao@cliente.com", "ana@cliente.com"), (email.Para, email.Cc));
        Assert.StartsWith("Oi! Toner acabou.", email.Corpo);
        Assert.Equal(["relatorio.txt"], new LeitorDeEml().Arquivos(bruto).Select(a => a.Nome));
        var mime = MimeKit.MimeMessage.Load(new MemoryStream(bruto));
        Assert.Equal(["chefe@cliente.com"], mime.Bcc.Mailboxes.Select(m => m.Address));

        var evento = Banco.Mensagens.Single(m => m.TarefaId == tarefa.Id && m.Texto.StartsWith("Enviada por e-mail"));
        Assert.Equal("Enviada por e-mail para joao@cliente.com, ana@cliente.com, chefe@cliente.com, com 1 anexo(s).", evento.Texto);
        Assert.Equal(EmailRecebido.ImpressaoDoId(mime.MessageId), evento.Impressao);
    }
}
