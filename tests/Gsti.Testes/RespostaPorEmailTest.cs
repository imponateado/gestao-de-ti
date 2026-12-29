using System.Buffers.Text;
using System.Text;
using System.Text.Json.Nodes;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using MimeKit;

namespace Gsti.Testes;

public class RespostaPorEmailTest : TesteBase
{
    private const string Gmail = "https://gmail.googleapis.com/gmail/v1/users/me";
    private const string Graph = "https://graph.microsoft.com/v1.0/me";

    private Tarefa _tarefa = null!;

    /// <summary>Tarefa que veio de um e-mail do João, com a Ana em cópia, recebido na caixa conectada.</summary>
    private Conexao TarefaDeEmail(string provedor = "google", bool responder = true)
    {
        var eu = EntrarComo();
        var conexao = new Conexao
        {
            PessoaId = eu.Id, Provedor = provedor, IdExterno = "c-1", Email = "eu@gmail.com", Nome = "Eu",
            Token = "token", ExpiraEm = Relogio.Agora.AddHours(1), EscoposConcedidos = [.. Conexao.Escopos[provedor]],
            Pasta = "Label_1", ResponderPorEmail = responder,
        };
        Banco.Conexoes.Add(conexao);
        _tarefa = CriarTarefa("Impressora");
        Banco.EmailsRecebidos.Add(new EmailRecebido
        {
            ConexaoId = conexao.Id, IdExterno = "m1", ThreadId = "t1", MessageId = "m1@cliente", Impressao = EmailRecebido.ImpressaoDoId("m1@cliente"),
            Assunto = "Impressora parou", De = "João <joao@cliente.com>", DeEmail = "joao@cliente.com",
            Para = "Eu <eu@gmail.com>", Cc = "Ana <ana@cliente.com>", RecebidoEm = Relogio.Agora.AddHours(-1),
            Corpo = "A impressora não liga.", Situacao = EmailRecebido.Aprovado, TarefaId = _tarefa.Id,
        });
        Banco.SaveChanges();
        return conexao;
    }

    private static MimeMessage Mime(byte[] bruto) => MimeMessage.Load(new MemoryStream(bruto));

    [Fact]
    public async Task Mensagem_da_conversa_sai_como_resposta_pelo_gmail_e_a_copia_nao_volta_para_a_tarefa()
    {
        TarefaDeEmail();
        Http.Fingir(Gmail + "/messages/send", new { id = "s1", threadId = "t1" });
        Http.Fingir(Gmail + "/messages/s1*", new { payload = new { headers = new[] { new { name = "Message-Id", value = "<saiu@mail.gmail.com>" } } } });

        PostMultipart($"/tarefas/{_tarefa.Id}/mensagens", new { texto = "Já troquei o cabo." }, [("anexos[]", "foto.txt", Encoding.UTF8.GetBytes("conteudo"))])
            .AssertCreated().AssertJsonPath("recarregar", false);

        var envio = Http.Pedidos.Single(p => p.Url == Gmail + "/messages/send");
        var corpo = JsonNode.Parse(envio.Corpo)!;
        var email = new LeitorDeEml().Ler(Base64Url.DecodeFromChars(corpo["raw"]!.GetValue<string>()));
        Assert.Equal("t1", corpo["threadId"]!.GetValue<string>());
        Assert.Equal(["m1@cliente"], email.Referencias);
        Assert.Equal("Re: Impressora parou", email.Assunto);
        Assert.Equal("joao@cliente.com, ana@cliente.com", email.Para); // sem a própria caixa
        Assert.StartsWith("Já troquei o cabo.", email.Corpo);
        Assert.EndsWith("Admin de Teste", email.Corpo); // quem escreveu assina
        Assert.Equal(["foto.txt"], email.Anexos);

        var mensagem = Banco.Mensagens.Single(m => m.Tipo == Mensagem.TipoMensagem);
        Assert.Equal(EmailRecebido.ImpressaoDoId("saiu@mail.gmail.com"), mensagem.Impressao);

        // A busca acha a resposta nos Enviados: ela é reconhecida e não se repete na conversa.
        var copia = new EmailRecebido { ConexaoId = Banco.Conexoes.Single().Id, IdExterno = "s1", ThreadId = "t1", Impressao = mensagem.Impressao!, Corpo = "Já troquei o cabo." };
        await Servico<RecebimentoDeEmails>().Destinar(copia);
        Assert.Equal((EmailRecebido.Adicionado, 1), (copia.Situacao, Banco.Mensagens.Count(m => m.Tipo == Mensagem.TipoMensagem)));
    }

    [Fact]
    public void Pelo_outlook_envia_o_mime_pelo_send_mail()
    {
        TarefaDeEmail("microsoft");
        Http.Fingir(Graph + "/sendMail", _ => HttpFalso.Responder(null, 202));

        PostJson($"/tarefas/{_tarefa.Id}/mensagens", new { texto = "Oi" }).AssertCreated();

        var envio = Assert.Single(Http.Pedidos); // nada de rascunho, que pediria Mail.ReadWrite
        Assert.Equal(Graph + "/sendMail", envio.Url);
        var mime = Convert.FromBase64String(envio.Corpo);
        Assert.Contains("In-Reply-To: <m1@cliente>", Encoding.UTF8.GetString(mime));
        // Sem resposta do Graph, vale o Message-ID gerado aqui: é ele que a cópia dos Enviados vai trazer.
        Assert.Equal(EmailRecebido.ImpressaoDoId(new LeitorDeEml().Ler(mime).MessageId!), Banco.Mensagens.Single(m => m.Tipo == Mensagem.TipoMensagem).Impressao);
    }

    [Fact]
    public void Mensagem_em_markdown_sai_formatada_e_tambem_em_texto()
    {
        var conexao = TarefaDeEmail("microsoft");
        var eu = Banco.Pessoas.Single(p => p.Id == conexao.PessoaId);
        eu.FormatoTexto = "markdown";
        Banco.SaveChanges();
        Http.Fingir(Graph + "/sendMail", _ => HttpFalso.Responder(null, 202));

        PostJson($"/tarefas/{_tarefa.Id}/mensagens", new { texto = "Troquei o **cabo**" }).AssertCreated();

        var mime = Mime(Convert.FromBase64String(Http.Pedidos.Single().Corpo));
        Assert.Contains("Troquei o <strong>cabo</strong>", mime.HtmlBody);
        Assert.Contains("Troquei o **cabo**", mime.TextBody);
    }

    [Fact]
    public void Falha_no_envio_fica_registrada_e_a_mensagem_continua_na_conversa()
    {
        TarefaDeEmail();
        Http.Fingir(Gmail + "/*", new { error = "x" }, 500);

        PostJson($"/tarefas/{_tarefa.Id}/mensagens", new { texto = "Oi" }).AssertCreated().AssertJsonPath("recarregar", true);

        Assert.Null(Banco.Mensagens.Single(m => m.Tipo == Mensagem.TipoMensagem).Impressao);
        Assert.Contains("Não foi possível enviar", Banco.Mensagens.Single(m => m.Tipo == Mensagem.TipoEvento).Texto);
    }

    [Fact]
    public void Sem_a_opcao_ligada_ou_sem_email_na_tarefa_nada_e_enviado()
    {
        TarefaDeEmail(responder: false);

        PostJson($"/tarefas/{_tarefa.Id}/mensagens", new { texto = "Só aqui" }).AssertCreated();
        var outra = CriarTarefa("Sem e-mail");
        Banco.Conexoes.Single().ResponderPorEmail = true;
        Banco.SaveChanges();
        PostJson($"/tarefas/{outra.Id}/mensagens", new { texto = "Também" }).AssertCreated();

        Assert.Empty(Http.Pedidos);
    }

    [Fact]
    public void A_opcao_e_ligada_na_tela_da_pasta()
    {
        var conexao = TarefaDeEmail(responder: false);
        Http.Fingir(Gmail + "/labels", new { labels = new[] { new { id = "Label_1", name = "GSTI", type = "user" } } });

        Get("/configuracoes/conexoes/google/pasta").AssertOk().AssertSee("Responder por e-mail");
        Put("/configuracoes/conexoes/google/pasta", new { pasta = "Label_1", responder_por_email = "1" }).AssertRedirect();
        Assert.True(Banco.Conexoes.Single(c => c.Id == conexao.Id).ResponderPorEmail);
        Put("/configuracoes/conexoes/google/pasta", new { pasta = "Label_1" }).AssertRedirect();
        Assert.False(Banco.Conexoes.Single(c => c.Id == conexao.Id).ResponderPorEmail);
    }
}
