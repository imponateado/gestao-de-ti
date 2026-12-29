using System.Buffers.Text;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class EmailsTest : TesteBase
{
    private const string Gmail = "https://gmail.googleapis.com/gmail/v1/users/me";
    private const string Graph = "https://graph.microsoft.com/v1.0/me";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    /// <summary>Mensagens que a caixa falsa do Gmail entrega em formato bruto, por id.</summary>
    private Dictionary<string, byte[]> _brutos = new();

    /// <summary>Ids cujo download foi pedido.</summary>
    private List<string> _baixados = [];

    /// <summary>Conversas (threads) da caixa falsa do Gmail: id da conversa → mensagens dela.</summary>
    private readonly Dictionary<string, object[]> _conversas = new();

    /// <summary>Conversas pedidas à caixa falsa.</summary>
    private List<string> _conversasPedidas = [];

    private (object[] Listagem, object? Historico, string HistoryId) _gmailFalso;
    private bool _gmailFingido;
    private readonly Pessoa _eu;

    public EmailsTest() => _eu = EntrarComo();

    public record Anexo(string Nome, string Tipo, byte[] Conteudo);

    private static byte[] Eml(string messageId, string assunto, string corpo, string? from = null, string? to = null, string? date = null,
        string? cc = null, string? responde = null, string[]? referencias = null, Anexo[]? anexos = null)
    {
        var cabecalhos = new List<(string, string)>
        {
            ("From", from ?? "=?UTF-8?Q?Jo=C3=A3o_Cliente?= <joao@cliente.com>"),
            ("To", to ?? "Admin <admin@teste.com>"),
            ("Subject", assunto),
            ("Date", date ?? "Thu, 12 Nov 2026 12:30:00 +0000"),
            ("Message-ID", $"<{messageId}>"),
        };
        if (cc is not null)
        {
            cabecalhos.Add(("Cc", cc));
        }
        if (responde is not null)
        {
            cabecalhos.Add(("In-Reply-To", $"<{responde}>"));
            cabecalhos.Add(("References", string.Join(' ', (referencias ?? [responde]).Select(id => $"<{id}>"))));
        }

        var texto = string.Concat(cabecalhos.Select(c => $"{c.Item1}: {c.Item2}\r\n"));
        corpo = corpo.Replace("\n", "\r\n");
        if (anexos is null or { Length: 0 })
        {
            return Encoding.UTF8.GetBytes(texto + $"MIME-Version: 1.0\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n{corpo}\r\n");
        }

        // Com anexos: multipart/mixed, cada arquivo em base64.
        var mime = new StringBuilder(texto + "MIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=\"limite\"\r\n\r\n"
            + $"--limite\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n{corpo}\r\n");
        foreach (var anexo in anexos)
        {
            var base64 = Convert.ToBase64String(anexo.Conteudo);
            var linhas = string.Concat(Enumerable.Range(0, (base64.Length + 75) / 76).Select(i => base64.Substring(i * 76, Math.Min(76, base64.Length - i * 76)) + "\r\n"));
            mime.Append($"--limite\r\nContent-Type: {anexo.Tipo}; name=\"{anexo.Nome}\"\r\nContent-Disposition: attachment; filename=\"{anexo.Nome}\"\r\n"
                + $"Content-Transfer-Encoding: base64\r\n\r\n{linhas}\r\n");
        }

        return Encoding.UTF8.GetBytes(mime + "--limite--\r\n");
    }

    private Conexao CriarGmail(string? pasta = "Label_1", string? pastaNome = "GSTI", string? cursor = null)
    {
        var conexao = new Conexao
        {
            PessoaId = _eu.Id, Provedor = "google", IdExterno = "g-1", Email = "eu@gmail.com",
            Token = "token", ExpiraEm = Relogio.Agora.AddHours(1), EscoposConcedidos = [.. Conexao.Escopos["google"]],
            Pasta = pasta, PastaNome = pastaNome, Cursor = cursor,
        };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();
        return conexao;
    }

    private Conexao CriarOutlook(string? cursor = null)
    {
        var conexao = new Conexao
        {
            PessoaId = _eu.Id, Provedor = "microsoft", IdExterno = "ms-1", Email = "eu@outlook.com", Token = "token",
            ExpiraEm = Relogio.Agora.AddHours(1), EscoposConcedidos = [.. Conexao.Escopos["microsoft"]], Pasta = "PASTA-1", PastaNome = "GSTI", Cursor = cursor,
        };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();
        return conexao;
    }

    /// <summary>Caixa do Gmail falsa: listagem responde à primeira busca e historico ao histórico. Chamar de novo troca as respostas.</summary>
    private void FingirGmail(object[]? listagem = null, object? historico = null, string historyId = "500")
    {
        _gmailFalso = (listagem ?? [], historico, historyId);
        if (_gmailFingido)
        {
            return;
        }
        _gmailFingido = true;

        Http.Fingir("*", pedido =>
        {
            var (lista, hist, id) = _gmailFalso;
            var url = pedido.Url;
            if (url.StartsWith(Gmail + "/profile"))
            {
                return HttpFalso.Responder(new { historyId = id });
            }
            if (url.StartsWith(Gmail + "/labels"))
            {
                return HttpFalso.Responder(new
                {
                    labels = new[]
                    {
                        new { id = "INBOX", name = "INBOX", type = "system" },
                        new { id = "Label_2", name = "Pessoal", type = "user" },
                        new { id = "Label_1", name = "GSTI", type = "user" },
                    },
                });
            }
            if (Regex.Match(url, "/threads/([^/?]+)") is { Success: true } conversa)
            {
                var thread = Uri.UnescapeDataString(conversa.Groups[1].Value);
                _conversasPedidas.Add(thread);
                return HttpFalso.Responder(new { messages = _conversas.GetValueOrDefault(thread) ?? [] });
            }
            if (url.StartsWith(Gmail + "/history"))
            {
                if (hist is null)
                {
                    return HttpFalso.Responder(new { }, 404);
                }
                var resposta = JsonSerializer.SerializeToNode(hist)!.AsObject();
                resposta["historyId"] = id;
                return HttpFalso.Responder(resposta.ToJsonString());
            }
            if (Regex.Match(url, @"/messages/([^/?]+)\?format=raw") is { Success: true } mensagem)
            {
                var idDaMensagem = Uri.UnescapeDataString(mensagem.Groups[1].Value);
                _baixados.Add(idDaMensagem);
                return _brutos.TryGetValue(idDaMensagem, out var bruto)
                    ? HttpFalso.Responder(new { raw = Base64Url.EncodeToString(bruto) })
                    : HttpFalso.Responder(new { }, 404);
            }
            if (url.StartsWith(Gmail + "/messages"))
            {
                return HttpFalso.Responder(new { messages = lista });
            }

            return HttpFalso.Responder(new { }, 500);
        });
    }

    private async Task<int> Buscar(Conexao conexao)
    {
        Banco.ChangeTracker.Clear();
        var novos = await Servico<RecebimentoDeEmails>().Buscar(Banco.Conexoes.Single(c => c.Id == conexao.Id));
        Banco.ChangeTracker.Clear();
        return novos;
    }

    private void TrocarCursor(Conexao conexao, string? cursor) =>
        Banco.Conexoes.Where(c => c.Id == conexao.Id).ExecuteUpdate(s => s.SetProperty(c => c.Cursor, cursor));

    private static object Msg(string id, string threadId, params string[] marcadores) =>
        marcadores.Length == 0 ? new { id, threadId } : new { id, threadId, labelIds = marcadores };

    private List<Mensagem> MensagensDa(Tarefa tarefa) => Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).OrderBy(m => m.Id).ToList();

    [Fact]
    public void Leitor_extrai_ids_da_conversa_e_corta_o_texto_citado()
    {
        var leitor = new LeitorDeEml();
        var email = leitor.Ler(Eml("b@x", "RE: Impressora", "Já troquei o toner.\n\nEm qui., 12 de nov. de 2026 às 09:30, Fulano <\nfulano@x.com> escreveu:\n> A impressora parou.",
            responde: "a@x", referencias: ["raiz@x", "a@x"]));

        Assert.Equal("b@x", email.MessageId);
        Assert.Equal(["a@x", "raiz@x"], email.Referencias);
        Assert.Equal("joao@cliente.com", email.DeEmail);
        Assert.Equal("João Cliente <joao@cliente.com>", email.De);
        Assert.Equal("2026-11-12 09:30:00", email.Data); // no fuso do app

        Assert.Equal("Já troquei o toner.", leitor.TextoNovo(email.Corpo));
        Assert.Equal("Pode fechar.", leitor.TextoNovo("Pode fechar.\r\n\r\n________________________________\r\nDe: Fulano\r\nEnviado: quinta-feira\r\n\r\nTexto antigo"));
        Assert.Equal("Ok", leitor.TextoNovo("Ok\n> citado\n> mais citado"));
        // Sem nada novo, devolve o texto inteiro em vez de uma mensagem vazia.
        Assert.Equal("> só citação", leitor.TextoNovo("> só citação"));
    }

    [Fact]
    public void Impressao_e_o_sha256_do_message_id_e_sem_ele_vem_do_conteudo()
    {
        Assert.Equal(Texto.Sha256("id:abc@x"), EmailRecebido.CalcularImpressao("<abc@x>", "a@b", null, "corpo"));
        Assert.Equal(EmailRecebido.CalcularImpressao("abc@x", "outro@b", "2020-01-01", "outro"), EmailRecebido.ImpressaoDoId("<abc@x>"));

        var semId = EmailRecebido.CalcularImpressao(null, "A@B.com", "2026-11-12 09:30:00", "Olá,\n  tudo bem?");
        Assert.Equal(semId, EmailRecebido.CalcularImpressao(null, "a@b.com", "2026-11-12 09:30:00", "Olá, tudo bem?"));
        Assert.NotEqual(semId, EmailRecebido.CalcularImpressao(null, "a@b.com", "2026-11-12 09:31:00", "Olá, tudo bem?"));
    }

    [Fact]
    public async Task Primeira_busca_traz_os_emails_da_pasta_para_revisao()
    {
        var conexao = CriarGmail();
        _brutos["m1"] = Eml("m1@cliente", "Impressora parou", "A impressora do 3º andar não liga.");
        FingirGmail([Msg("m1", "t1")], historyId: "777");

        Assert.Equal(1, await Buscar(conexao));

        var email = Banco.EmailsRecebidos.Single();
        Assert.Equal((EmailRecebido.Pendente, "m1", "t1", "Impressora parou", "joao@cliente.com"), (email.Situacao, email.IdExterno, email.ThreadId, email.Assunto, email.DeEmail));
        Assert.Equal(Texto.Sha256("id:m1@cliente"), email.Impressao);
        var atual = Banco.Conexoes.Single();
        Assert.Equal(("777", (string?)null), (atual.Cursor, atual.ErroDeBusca));
        Assert.NotNull(atual.BuscadoEm);

        // Sem limite de data nem de quantidade: tudo o que tem o marcador.
        Assert.True(Http.FoiPedido(p => p.Url.Contains("labelIds=Label_1") && !p.Url.Contains("q=") && p.Cabecalhos.Authorization?.ToString() == "Bearer token"));

        // Buscar de novo não duplica.
        TrocarCursor(conexao, null);
        Assert.Equal(0, await Buscar(conexao));
        Assert.Equal(1, Banco.EmailsRecebidos.Count());
    }

    [Fact]
    public async Task Historico_traz_o_que_ganhou_o_marcador_e_respostas_de_conversas_que_ja_sao_tarefa()
    {
        var conexao = CriarGmail(cursor: "100");
        var tarefa = CriarTarefa("Impressora");
        Banco.EmailsRecebidos.Add(new EmailRecebido
        {
            ConexaoId = conexao.Id, IdExterno = "m1", ThreadId = "t1", Impressao = EmailRecebido.ImpressaoDoId("m1@cliente"),
            Corpo = "x", Situacao = EmailRecebido.Aprovado, TarefaId = tarefa.Id,
        });
        Banco.SaveChanges();

        _brutos["m2"] = Eml("m2@eu", "RE: Impressora parou", "Troquei o toner, testa aí.\n\nEm qui., 12 de nov. de 2026 às 09:30, João <joao@cliente.com> escreveu:\n> A impressora não liga.",
            from: "Eu <eu@gmail.com>", responde: "m1@cliente", date: "Thu, 12 Nov 2026 14:00:00 +0000");
        _brutos["m3"] = Eml("m3@cliente", "Acesso à VPN", "Não consigo entrar na VPN.");

        FingirGmail(historico: new
        {
            history = new object[]
            {
                new { messagesAdded = new[] { new { message = Msg("m2", "t1", "SENT") } } },
                new { messagesAdded = new[] { new { message = Msg("m4", "t9", "INBOX") } } },   // fora da pasta, conversa sem tarefa
                new { messagesAdded = new[] { new { message = Msg("m5", "t1", "DRAFT") } } },   // rascunho
                new { labelsAdded = new[] { new { message = Msg("m3", "t3", "INBOX", "Label_1"), labelIds = new[] { "Label_1" } } } },
                new { labelsAdded = new[] { new { message = Msg("m6", "t6", "INBOX", "Label_2"), labelIds = new[] { "Label_2" } } } },
            },
        }, historyId: "200");

        Assert.Equal(2, await Buscar(conexao));
        Assert.Equal(["m2", "m3"], _baixados); // o resto nem é baixado
        Assert.Equal("200", Banco.Conexoes.Single().Cursor);

        // A resposta entrou direto na tarefa, só com o texto novo, com o autor e a data do e-mail.
        var resposta = Banco.EmailsRecebidos.Single(e => e.IdExterno == "m2");
        Assert.Equal((EmailRecebido.Adicionado, (int?)tarefa.Id), (resposta.Situacao, resposta.TarefaId));
        var mensagem = Assert.Single(MensagensDa(tarefa));
        Assert.Equal(("Troquei o toner, testa aí.", (int?)_eu.Id, resposta.Impressao), (mensagem.Texto, mensagem.AutorId, mensagem.Impressao));
        Assert.Equal("2026-11-12 11:00", mensagem.CreatedAt?.ToString("yyyy-MM-dd HH:mm"));

        // O e-mail novo que ganhou o marcador espera revisão.
        Assert.Equal(EmailRecebido.Pendente, Banco.EmailsRecebidos.Single(e => e.IdExterno == "m3").Situacao);
    }

    [Fact]
    public async Task Historico_vencido_recomeca_como_primeira_busca()
    {
        var conexao = CriarGmail(cursor: "1");
        _brutos["m1"] = Eml("m1@cliente", "Oi", "Texto");
        FingirGmail([Msg("m1", "t1")], historico: null, historyId: "900");

        Assert.Equal(1, await Buscar(conexao));
        Assert.Equal("900", Banco.Conexoes.Single().Cursor);
    }

    [Fact]
    public async Task Acesso_recusado_marca_a_conexao_e_nao_anda_o_cursor()
    {
        var conexao = CriarGmail(cursor: "100");
        Http.Fingir("*", new { error = "invalid_grant" }, 401);

        Assert.Equal(0, await Buscar(conexao));
        var atual = Banco.Conexoes.Single();
        Assert.Equal(("100", "O provedor recusou o acesso. Conecte a conta de novo."), (atual.Cursor, atual.ErroDeBusca));

        Get("/emails").AssertSee("O provedor recusou o acesso");
        Get("/configuracoes/conexoes").AssertSee("O provedor recusou o acesso");
    }

    [Fact]
    public async Task Aprovar_cria_a_tarefa_e_puxa_o_resto_da_conversa()
    {
        var conexao = CriarGmail();
        _brutos = new()
        {
            ["m1"] = Eml("m1@cliente", "Impressora parou", "A impressora não liga.", date: "Thu, 12 Nov 2026 12:00:00 +0000"),
            ["m2"] = Eml("m2@cliente", "RE: Impressora parou", "Esqueci: é a do 3º andar.\n\n> A impressora não liga.", responde: "m1@cliente", date: "Thu, 12 Nov 2026 12:10:00 +0000"),
        };
        FingirGmail([Msg("m1", "t1"), Msg("m2", "t1")]);
        await Buscar(conexao);
        Assert.Equal(2, Banco.EmailsRecebidos.Count(e => e.Situacao == EmailRecebido.Pendente));

        // A mesma mensagem chegou também na caixa de outra pessoa.
        var outra = CriarPessoa("Colega", "colega@teste.com");
        var conexaoDaOutra = new Conexao { PessoaId = outra.Id, Provedor = "google", IdExterno = "g-2" };
        Banco.Conexoes.Add(conexaoDaOutra);
        Banco.SaveChanges();
        var copia = new EmailRecebido { ConexaoId = conexaoDaOutra.Id, IdExterno = "x1", Impressao = EmailRecebido.ImpressaoDoId("m1@cliente"), Corpo = "A impressora não liga." };
        Banco.EmailsRecebidos.Add(copia);
        Banco.SaveChanges();

        var primeiro = Banco.EmailsRecebidos.Single(e => e.IdExterno == "m1");
        Get("/emails").AssertOk().AssertSee("Impressora parou").AssertSee("Revisar")
            .AssertSee("1 conversa (2 e-mails)") // a cópia na caixa da outra pessoa não aparece
            // Na linha só há "Revisar"; reprovar fica no modal, num formulário que o script aponta para a conversa.
            .AssertSee("form=\"reprovar-conversa\"", false)
            .AssertDontSee($"/emails/{primeiro.Id}/reprovar", false);

        Put($"/emails/{primeiro.Id}", new { titulo = "Impressora do 3º andar", status = "A fazer", responsavel_id = _eu.Id, prazo = "20/11/2026" })
            .Seguir().AssertSee("criada a partir do e-mail");

        var tarefa = Banco.Tarefas.Single();
        Assert.Equal(("Impressora do 3º andar", (int?)_eu.Id, (DateOnly?)new DateOnly(2026, 11, 20), _eu.Id), (tarefa.Titulo, tarefa.ResponsavelId, tarefa.Prazo, tarefa.CriadorId));

        var conversa = GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertOk()
            .AssertJsonPath("0.autor", "João Cliente <joao@cliente.com>")
            .AssertJsonPath("0.texto", "A impressora não liga.")
            .AssertJsonPath("0.quando", "12/11/2026 09:00")
            .AssertJsonPath("1.texto", "Esqueci: é a do 3º andar.")
            .AssertJsonPath("2.texto", "Tarefa aberta a partir de um e-mail.");
        Assert.Equal(3, conversa.Json()!.AsArray().Count);

        Assert.Equal(
            [EmailRecebido.Aprovado, EmailRecebido.Adicionado, EmailRecebido.Adicionado],
            new[] { "m1", "m2", "x1" }.Select(id => Banco.EmailsRecebidos.Single(e => e.IdExterno == id).Situacao));
        Assert.Equal(tarefa.Id, Banco.EmailsRecebidos.Single(e => e.IdExterno == "x1").TarefaId);
        // A cópia não repetiu a mensagem na conversa.
        Assert.Equal(2, Banco.Mensagens.Count(m => m.TarefaId == tarefa.Id && m.Impressao != null));

        // Aprovar de novo não cria outra tarefa.
        Put($"/emails/{primeiro.Id}", new { titulo = "De novo", status = "A fazer" }).Seguir().AssertSee("já foi revisado");
        Assert.Equal(1, Banco.Tarefas.Count());
    }

    [Fact]
    public async Task Email_que_responde_a_mensagem_de_uma_tarefa_entra_nela_mesmo_vindo_de_outra_caixa()
    {
        var tarefa = CriarTarefa("VPN");
        Banco.Mensagens.Add(new Mensagem { TarefaId = tarefa.Id, Texto = "Sem VPN", Impressao = EmailRecebido.ImpressaoDoId("raiz@cliente") });
        Banco.SaveChanges();

        var conexao = CriarGmail();
        _brutos["m9"] = Eml("m9@colega", "RE: VPN", "Resolvido, era o certificado.\n\n> Sem VPN", from: "Colega <colega@teste.com>", responde: "raiz@cliente");
        FingirGmail([Msg("m9", "outra-conversa")]);

        await Buscar(conexao);

        var email = Banco.EmailsRecebidos.Single();
        Assert.Equal((EmailRecebido.Adicionado, (int?)tarefa.Id), (email.Situacao, email.TarefaId));
        Assert.Equal("Resolvido, era o certificado.", MensagensDa(tarefa).Last().Texto);
    }

    [Fact]
    public async Task Reprovar_deixa_a_conversa_de_fora_e_pode_ser_desfeito()
    {
        var conexao = CriarGmail(cursor: "100");
        var email = new EmailRecebido
        {
            ConexaoId = conexao.Id, IdExterno = "m1", ThreadId = "t1", Impressao = EmailRecebido.ImpressaoDoId("m1@spam"),
            Assunto = "Promoção imperdível", Corpo = "Compre já", RecebidoEm = Relogio.Agora,
        };
        Banco.EmailsRecebidos.Add(email);
        Banco.SaveChanges();

        Post($"/emails/{email.Id}/reprovar").Seguir().AssertSee("Conversa reprovada");
        Assert.Equal(EmailRecebido.Reprovado, Banco.EmailsRecebidos.Single(e => e.Id == email.Id).Situacao);

        // Outro e-mail da mesma conversa, com o marcador, já chega reprovado.
        _brutos["m2"] = Eml("m2@spam", "RE: Promoção imperdível", "Última chance");
        FingirGmail(historico: new { history = new[] { new { messagesAdded = new[] { new { message = Msg("m2", "t1", "INBOX", "Label_1") } } } } });
        await Buscar(conexao);
        Assert.Equal(EmailRecebido.Reprovado, Banco.EmailsRecebidos.Single(e => e.IdExterno == "m2").Situacao);

        // Voltar para revisão vale para a conversa toda.
        Post($"/emails/{email.Id}/restaurar").Seguir().AssertSee("voltou para a revisão");
        Assert.Equal([EmailRecebido.Pendente, EmailRecebido.Pendente], Banco.EmailsRecebidos.OrderBy(e => e.Id).Select(e => e.Situacao));
        Post($"/emails/{email.Id}/restaurar").Seguir().AssertSee("Só um e-mail reprovado");
        Assert.Equal(0, Banco.Tarefas.Count());
    }

    [Fact]
    public void So_o_dono_da_caixa_revisa_os_emails_dela()
    {
        var conexao = CriarGmail();
        var email = new EmailRecebido { ConexaoId = conexao.Id, IdExterno = "m1", Impressao = new string('a', 64), Corpo = "x" };
        Banco.EmailsRecebidos.Add(email);
        Banco.SaveChanges();

        EntrarComo("Outra", "outra@teste.com", admin: false);
        Get("/emails").AssertOk().AssertSee("Nenhum e-mail recebido");
        Put($"/emails/{email.Id}", new { titulo = "x", status = "A fazer" }).AssertForbidden();
        Post($"/emails/{email.Id}/reprovar").AssertForbidden();
        Assert.Equal(EmailRecebido.Pendente, Banco.EmailsRecebidos.Single().Situacao);
    }

    [Fact]
    public async Task Titulo_vem_do_assunto_e_aprovar_valida_os_campos()
    {
        var conexao = CriarGmail();
        _brutos["m1"] = Eml("m1@cliente", "RE: ENC: Impressora parou", "A impressora não liga.\n\n> Texto citado");
        FingirGmail([Msg("m1", "t1")]);
        await Buscar(conexao);

        var email = Banco.EmailsRecebidos.Single();
        Assert.Equal("Impressora parou", email.TituloSugerido());
        Assert.Equal("A preencher", new EmailRecebido { Assunto = " RE: " }.TituloSugerido());
        Get("/emails").AssertSee("Impressora parou").AssertSee("Revisar");

        Cliente.DefaultRequestHeaders.Referrer = new Uri("http://localhost/emails");
        Put($"/emails/{email.Id}", new { titulo = "", status = "A fazer" }).AssertRedirect("/emails").AssertSessionHasErrors("titulo");
        Put($"/emails/{email.Id}", new { titulo = "x", status = "Inventado" }).AssertSessionHasErrors("status");
        Assert.Equal((0, EmailRecebido.Pendente), (Banco.Tarefas.Count(), Banco.EmailsRecebidos.Single().Situacao));

        // Aprovado, o primeiro e-mail entra inteiro na conversa, com o trecho citado (é o contexto).
        Put($"/emails/{email.Id}", new { titulo = "Impressora", status = "A fazer" }).AssertRedirect("/emails");
        var mensagem = MensagensDa(Banco.Tarefas.Single()).First();
        Assert.Equal(("A impressora não liga.\n\n> Texto citado", (string?)email.Impressao), (mensagem.Texto.Replace("\r\n", "\n"), mensagem.Impressao));
    }

    [Fact]
    public async Task Microsoft_acompanha_a_pasta_a_caixa_de_entrada_e_os_enviados()
    {
        var conexao = CriarOutlook();
        var brutos = new Dictionary<string, byte[]> { ["A"] = Eml("a@cliente", "Monitor piscando", "O monitor pisca.") };

        Http.Fingir("*", pedido =>
        {
            var url = WebUtility.UrlDecode(pedido.Url);
            if (Regex.Match(url, @"/messages/([^/]+)/\$value") is { Success: true } id)
            {
                return brutos.TryGetValue(id.Groups[1].Value, out var bruto)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bruto) }
                    : HttpFalso.Responder(new { }, 404);
            }
            if (url.Contains("/me/messages?$filter=conversationId eq "))
            {
                return HttpFalso.Responder(new { value = Array.Empty<object>() });
            }
            if (url.Contains("/mailFolders/PASTA-1/messages/delta"))
            {
                Assert.Equal("odata.maxpagesize=50", pedido.Cabecalhos.GetValues("Prefer").First());
                return HttpFalso.Responder(new Dictionary<string, object> { ["value"] = new[] { new { id = "A", conversationId = "c1" } }, ["@odata.nextLink"] = Graph + "/pagina-2" });
            }
            if (url.Contains("/pagina-2"))
            {
                return HttpFalso.Responder(new Dictionary<string, object>
                {
                    ["value"] = new object[] { new Dictionary<string, object> { ["id"] = "R", ["@removed"] = new { reason = "deleted" } }, new { id = "D", isDraft = true } },
                    ["@odata.deltaLink"] = Graph + "/delta-pasta",
                });
            }
            if (url.Contains("/mailFolders/inbox/messages/delta"))
            {
                return HttpFalso.Responder(new Dictionary<string, object> { ["value"] = new[] { new { id = "B", conversationId = "c-sem-tarefa" } }, ["@odata.deltaLink"] = Graph + "/delta-inbox" });
            }
            if (url.Contains("/mailFolders/sentitems/messages/delta"))
            {
                return HttpFalso.Responder(new Dictionary<string, object> { ["value"] = Array.Empty<object>(), ["@odata.deltaLink"] = Graph + "/delta-enviados" });
            }

            return HttpFalso.Responder(new { }, 500);
        });

        Assert.Equal(1, await Buscar(conexao));
        var email = Banco.EmailsRecebidos.Single();
        Assert.Equal(("A", "c1", EmailRecebido.Pendente), (email.IdExterno, email.ThreadId, email.Situacao));
        var cursor = JsonNode.Parse(Banco.Conexoes.Single().Cursor!)!["links"]!;
        Assert.Equal((Graph + "/delta-pasta", Graph + "/delta-inbox", Graph + "/delta-enviados"),
            (cursor["pasta"]!.GetValue<string>(), cursor["inbox"]!.GetValue<string>(), cursor["sentitems"]!.GetValue<string>()));
        // A pasta escolhida vem inteira; a Caixa de Entrada só daqui para frente.
        Assert.True(Http.FoiPedido(p => WebUtility.UrlDecode(p.Url).EndsWith("/mailFolders/PASTA-1/messages/delta?$select=id,conversationId,isDraft")));
        Assert.True(Http.FoiPedido(p => WebUtility.UrlDecode(p.Url).Contains("/mailFolders/inbox/messages/delta?$select=id,conversationId,isDraft&$filter=receivedDateTime ge ")));
    }

    [Fact]
    public void Escolher_a_pasta_lista_os_marcadores_e_recomeca_a_leitura()
    {
        var conexao = CriarGmail(pasta: null, pastaNome: null, cursor: "123");
        FingirGmail();

        Get("/configuracoes/conexoes").AssertSee("nenhuma pasta").AssertSee("Escolher marcador");
        Get("/configuracoes/conexoes/google/pasta").AssertOk().AssertSeeInOrder("GSTI", "Pessoal").AssertDontSee("INBOX");

        Cliente.DefaultRequestHeaders.Referrer = new Uri("http://localhost/configuracoes/conexoes/google/pasta");
        Put("/configuracoes/conexoes/google/pasta", new { pasta = "INBOX" }).AssertSessionHasErrors("pasta");

        Put("/configuracoes/conexoes/google/pasta", new { pasta = "Label_1" }).Seguir().AssertSee("Os e-mails de «GSTI» vão aparecer na aba E-mails.");
        var atual = Banco.Conexoes.Single();
        Assert.Equal(("Label_1", "GSTI", (string?)null), (atual.Pasta, atual.PastaNome, atual.Cursor));

        Put("/configuracoes/conexoes/google/pasta", new { pasta = "" }).Seguir().AssertSee("Busca de e-mails desligada");
        Assert.Null(Banco.Conexoes.Single().Pasta);

        // Sem conexão (ou sem a permissão de e-mail) não há pasta para escolher.
        Get("/configuracoes/conexoes/microsoft/pasta").Seguir().AssertSee("Conecte a conta Microsoft primeiro.");
        var semPermissao = Banco.Conexoes.Single();
        semPermissao.EscoposConcedidos = ["openid"];
        Banco.SaveChanges();
        Get("/configuracoes/conexoes/google/pasta").Seguir().AssertSee("sem a permissão de e-mail");
    }

    [Fact]
    public async Task Buscar_agora_e_o_comando_agendado_leem_as_caixas()
    {
        Post("/emails/buscar").Seguir().AssertSee("Nenhuma conta busca e-mails ainda");

        var conexao = CriarGmail();
        _brutos["m1"] = Eml("m1@cliente", "Impressora parou", "Não liga.");
        FingirGmail([Msg("m1", "t1")]);

        Post("/emails/buscar").Seguir().AssertSee("1 e-mail novo.").AssertSee("Impressora parou");

        TrocarCursor(conexao, null);
        var saida = new StringWriter();
        Assert.Equal(0, await Comandos.Executar(Fabrica.Services, "gsti:buscar-emails", [], saida));
        Assert.Contains("Google de Admin de Teste: 0 e-mail(s) novo(s).", saida.ToString());
    }

    [Fact]
    public async Task A_conversa_vem_inteira_com_as_respostas_enviadas_e_vira_uma_tarefa_so()
    {
        var conexao = CriarGmail();
        _brutos = new()
        {
            ["n1"] = Eml("nf1@eu", "Nota fiscal prestação de serviço.", "Segue a nota de julho.", from: "Eu <eu@gmail.com>", date: "Thu, 02 Jul 2026 12:00:00 +0000"),
            ["n2"] = Eml("nf2@luis", "Re: Nota fiscal prestação de serviço.", "O valor está errado.\n\n> Segue a nota de julho.", from: "Luis <luis@cliente.com>", responde: "nf1@eu", date: "Thu, 02 Jul 2026 12:30:00 +0000"),
            ["n3"] = Eml("nf3@eu", "Re: Nota fiscal prestação de serviço.", "Desculpe, segue a certa.\n\nEm qui., 2 de jul. de 2026 às 09:30, Luis <luis@cliente.com> escreveu:\n> O valor está errado.",
                from: "Eu <eu@gmail.com>", responde: "nf2@luis", referencias: ["nf1@eu", "nf2@luis"], date: "Thu, 02 Jul 2026 13:00:00 +0000"),
            ["n4"] = Eml("nf4@luis", "Re: Nota fiscal prestação de serviço.", "Agora sim, obrigado.\n\n> Desculpe, segue a certa.",
                from: "Luis <luis@cliente.com>", responde: "nf3@eu", referencias: ["nf1@eu", "nf2@luis", "nf3@eu"], date: "Thu, 02 Jul 2026 13:30:00 +0000"),
            ["outra"] = Eml("vpn@cliente", "VPN", "Sem VPN."),
        };
        // Na pasta só estão as respostas do Luis; as minhas ficam nos Enviados.
        _conversas["t-nf"] = [Msg("n1", "t-nf", "SENT"), Msg("n2", "t-nf", "INBOX", "Label_1"), Msg("n3", "t-nf", "SENT"), Msg("n4", "t-nf", "INBOX", "Label_1"), Msg("rascunho", "t-nf", "DRAFT")];
        FingirGmail([Msg("n2", "t-nf"), Msg("n4", "t-nf"), Msg("outra", "t-vpn")]);

        Assert.Equal(5, await Buscar(conexao));
        Assert.Equal(["t-nf", "t-vpn"], _conversasPedidas.Order());
        Assert.DoesNotContain("rascunho", _baixados);
        Assert.Equal(4, Banco.EmailsRecebidos.Count(e => e.ThreadId == "t-nf" && e.Situacao == EmailRecebido.Pendente));
        Assert.All(Banco.EmailsRecebidos.Where(e => e.ThreadId == "t-nf"), e => Assert.True(e.ConversaCompleta));

        // Cada conversa é completada uma vez só.
        _conversasPedidas = [];
        TrocarCursor(conexao, null);
        await Buscar(conexao);
        Assert.Empty(_conversasPedidas);

        // Uma linha por conversa.
        Get("/emails").AssertOk().AssertSee("2 conversas (5 e-mails)")
            .AssertSeeInOrder("Nota fiscal prestação de serviço.", "Admin de Teste, Luis <luis@cliente.com>", "4")
            // A revisão segue o modo do chat e marca as mensagens de quem está logado, como nas tarefas.
            .AssertSee("data-chat=\"baloes\"", false)
            .AssertSee($"data-usuario=\"{_eu.Id}\"", false)
            .AssertSee($"&quot;autor_id&quot;:{_eu.Id},&quot;autor_avatar&quot;:&quot;https:", false)
            .AssertSee("&quot;autor_id&quot;:null,&quot;autor_avatar&quot;:null", false);

        // Aprovar a partir de qualquer e-mail da conversa cria uma tarefa só, com ela inteira e em ordem.
        var resposta = Banco.EmailsRecebidos.Single(e => e.IdExterno == "n4");
        Put($"/emails/{resposta.Id}", new { titulo = "Nota fiscal de julho", status = "A fazer" }).AssertRedirect("/emails");

        var tarefa = Banco.Tarefas.Single();
        Assert.Equal(
            ["Segue a nota de julho.", "O valor está errado.", "Desculpe, segue a certa.", "Agora sim, obrigado.", "Tarefa aberta a partir de um e-mail."],
            MensagensDa(tarefa).Select(m => m.Texto.Replace("\r\n", "\n").Trim()));
        Assert.Equal([_eu.Id, null, _eu.Id, null], MensagensDa(tarefa).Where(m => m.Tipo == Mensagem.TipoMensagem).Select(m => m.AutorId));
        Assert.Equal(EmailRecebido.Aprovado, Banco.EmailsRecebidos.Single(e => e.IdExterno == "n1").Situacao);
        Assert.Equal(0, Banco.EmailsRecebidos.Count(e => e.ThreadId == "t-nf" && e.Situacao == EmailRecebido.Pendente));
        Assert.Equal(EmailRecebido.Pendente, Banco.EmailsRecebidos.Single(e => e.IdExterno == "outra").Situacao);
    }

    [Fact]
    public async Task Copia_da_mesma_mensagem_na_caixa_entra_uma_vez_so()
    {
        var conexao = CriarGmail();
        _brutos["a"] = Eml("mesma@cliente", "Impressora", "Não liga.");
        _brutos["a-copia"] = _brutos["a"];
        FingirGmail([Msg("a", "t1"), Msg("a-copia", "t1")]);

        Assert.Equal(1, await Buscar(conexao));
        Assert.Equal(["a"], Banco.EmailsRecebidos.Select(e => e.IdExterno));
    }

    [Fact]
    public async Task Microsoft_busca_a_conversa_inteira_pelo_conversation_id()
    {
        var conexao = CriarOutlook(new JsonObject
        {
            ["links"] = new JsonObject { ["pasta"] = Graph + "/d-pasta", ["inbox"] = Graph + "/d-inbox", ["sentitems"] = Graph + "/d-env" },
        }.ToJsonString());
        var brutos = new Dictionary<string, byte[]>
        {
            ["L"] = Eml("l@luis", "Re: Nota", "Recebido.\n\n> Segue a nota", from: "Luis <luis@cliente.com>", responde: "e@eu"),
            ["E"] = Eml("e@eu", "Nota", "Segue a nota", from: "Eu <eu@outlook.com>", date: "Thu, 12 Nov 2026 10:00:00 +0000"),
        };

        Http.Fingir("*", pedido =>
        {
            var url = WebUtility.UrlDecode(pedido.Url);
            if (Regex.Match(url, @"/messages/([^/]+)/\$value") is { Success: true } id)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(brutos[id.Groups[1].Value]) };
            }
            if (url.Contains("/me/messages?$filter=conversationId eq 'conv''1'"))
            {
                return HttpFalso.Responder(new
                {
                    value = new object[] { new { id = "E", conversationId = "conv'1" }, new { id = "L", conversationId = "conv'1" }, new { id = "R", conversationId = "conv'1", isDraft = true } },
                });
            }
            if (url.Contains("/d-pasta"))
            {
                return HttpFalso.Responder(new Dictionary<string, object> { ["value"] = new[] { new { id = "L", conversationId = "conv'1" } }, ["@odata.deltaLink"] = Graph + "/d-pasta" });
            }

            return HttpFalso.Responder(new Dictionary<string, object> { ["value"] = Array.Empty<object>(), ["@odata.deltaLink"] = pedido.Url });
        });

        Assert.Equal(2, await Buscar(conexao));
        Assert.Equal(["E", "L"], Banco.EmailsRecebidos.OrderBy(e => e.RecebidoEm).Select(e => e.IdExterno));
        Assert.Equal(_eu.Id, Banco.AutorIdDoEmail(Banco.EmailsRecebidos.OrderBy(e => e.RecebidoEm).First()));
    }

    [Fact]
    public async Task Participantes_de_fora_viram_solicitacao_de_adicao_quando_a_conversa_e_aprovada()
    {
        var colega = CriarPessoa("Colega", "Colega@Teste.com");

        var conexao = CriarGmail();
        _brutos = new()
        {
            ["m1"] = Eml("m1@luis", "Nota fiscal", "Segue a nota.",
                from: "Luis Cruz <Luis@Cliente.com>",
                to: "Eu <eu@gmail.com>, financeiro@cliente.com",
                cc: "\"Colega\" <colega@teste.com>, Admin <admin@teste.com>",
                date: "Thu, 12 Nov 2026 10:00:00 +0000"),
        };
        FingirGmail([Msg("m1", "t1")]);
        await Buscar(conexao);

        // Na busca, ninguém vira solicitação: só ao aprovar.
        Assert.Equal(0, Banco.Pessoas.Count(p => p.Situacao == Pessoa.Pendente));

        var email = Banco.EmailsRecebidos.Single();
        Put($"/emails/{email.Id}", new { titulo = "Nota", status = "A fazer" }).AssertRedirect("/emails");
        var tarefa = Banco.Tarefas.Single();

        // Entram o remetente e quem estava em Para/Cc; o dono da caixa e quem já existe, não.
        var solicitacoes = Banco.Pessoas.Where(p => p.Situacao == Pessoa.Pendente).OrderBy(p => p.Email).ToList();
        Assert.Equal(["financeiro@cliente.com", "luis@cliente.com"], solicitacoes.Select(p => p.Email));
        Assert.Equal(["financeiro", "Luis Cruz"], solicitacoes.Select(p => p.Nome));
        Assert.Equal(["Analista"], solicitacoes.Select(p => p.Papel).Distinct());
        var origem = "E-mail da tarefa " + tarefa.Numero();
        Assert.Equal([origem], solicitacoes.Select(p => p.Origem).Distinct());
        Assert.Equal(Pessoa.Ativa, Banco.Pessoas.Single(p => p.Id == colega.Id).Situacao);
        Get("/pessoas").AssertSee("Luis Cruz").AssertSee(origem);

        // Aprovada a solicitação, a mensagem antiga dele passa a ser dele.
        var luis = solicitacoes.Single(p => p.Email == "luis@cliente.com");
        Post($"/pessoas/{luis.Id}/aprovar").AssertRedirect();
        Assert.Equal(luis.Id, MensagensDa(tarefa).First(m => m.Tipo == Mensagem.TipoMensagem).AutorId);

        // Recusada, a solicitação volta quando a pessoa aparece de novo numa tarefa.
        var financeiro = solicitacoes.Single(p => p.Email == "financeiro@cliente.com");
        Delete($"/pessoas/{financeiro.Id}").AssertRedirect();
        _brutos["m2"] = Eml("m2@luis", "Re: Nota fiscal", "Corrigida.\n\n> Segue a nota.", from: "Luis Cruz <luis@cliente.com>", to: "financeiro@cliente.com", responde: "m1@luis");
        FingirGmail(historico: new { history = new[] { new { messagesAdded = new[] { new { message = Msg("m2", "t1", "INBOX") } } } } });
        TrocarCursor(conexao, "100");
        await Buscar(conexao);
        Assert.Equal(["financeiro@cliente.com"], Banco.Pessoas.Where(p => p.Situacao == Pessoa.Pendente).Select(p => p.Email));
        // A resposta do Luis, já aprovado, entra com ele como autor.
        Assert.Equal(luis.Id, MensagensDa(tarefa).Last(m => m.Tipo == Mensagem.TipoMensagem).AutorId);
    }

    [Fact]
    public void Participantes_sao_lidos_de_de_para_e_cc()
    {
        var email = new EmailRecebido
        {
            De = "Luis Cruz <Luis@Cliente.com>",
            Para = "Eu <eu@gmail.com>, solto@x.com, quebrado",
            Cc = "\"Ana, do RH\" <ana@x.com>, luis@cliente.com",
        };

        Assert.Equal(
            [KeyValuePair.Create("luis@cliente.com", (string?)"Luis Cruz"), KeyValuePair.Create("eu@gmail.com", (string?)"Eu"),
             KeyValuePair.Create("solto@x.com", (string?)null), KeyValuePair.Create("ana@x.com", (string?)"do RH")],
            email.Participantes().ToList());
    }

    [Fact]
    public async Task Anexos_dos_emails_aprovados_entram_na_conversa_da_tarefa()
    {
        var print = Convert.FromBase64String(Png);
        var outroPrint = print.Append((byte)0).ToArray(); // outro arquivo (bytes diferentes)

        var conexao = CriarGmail();
        _brutos = new()
        {
            ["m1"] = Eml("m1@cliente", "Nota fiscal", "Segue a nota e o print.", date: "Thu, 12 Nov 2026 10:00:00 +0000", anexos:
            [
                new Anexo("image.png", "image/png", print),
                new Anexo("nota.pdf", "application/octet-stream", Encoding.ASCII.GetBytes("%PDF-1.4\n%nota\n")), // tipo declarado errado
            ]),
            // A resposta reanexa o mesmo print (histórico citado) e traz um novo.
            ["m2"] = Eml("m2@cliente", "Re: Nota fiscal", "Mais um print.\n\n> Segue a nota e o print.", responde: "m1@cliente", date: "Thu, 12 Nov 2026 11:00:00 +0000", anexos:
            [
                new Anexo("image.png", "image/png", print),
                new Anexo("image.png", "image/png", outroPrint),
            ]),
        };
        FingirGmail([Msg("m1", "t1"), Msg("m2", "t1")]);
        await Buscar(conexao);
        Assert.Equal(["image.png", "nota.pdf"], Banco.EmailsRecebidos.Single(e => e.IdExterno == "m1").Anexos!);

        _baixados = [];
        var primeiro = Banco.EmailsRecebidos.Single(e => e.IdExterno == "m1");
        Put($"/emails/{primeiro.Id}", new { titulo = "Nota", status = "A fazer" }).AssertRedirect("/emails");

        // Na aprovação, só os e-mails com anexo são baixados de novo, uma vez cada.
        Assert.Equal(["m1", "m2"], _baixados.Order());

        var tarefa = Banco.Tarefas.Single();
        var mensagens = Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id && m.Tipo == Mensagem.TipoMensagem).OrderBy(m => m.Id)
            .Include(m => m.Anexos.OrderBy(a => a.Id)).ToList();
        Assert.Equal([("image.png", "image/png"), ("nota.pdf", "application/pdf")], mensagens[0].Anexos.Select(a => (a.Nome, a.Tipo)));
        Assert.Equal(["image.png"], mensagens[1].Anexos.Select(a => a.Nome)); // o print repetido ficou de fora
        Assert.Equal(outroPrint, File.ReadAllBytes(Path.Combine(Disco, mensagens[1].Anexos[0].Caminho)));
        Assert.StartsWith($"anexos/{tarefa.Id}/", mensagens[0].Anexos[0].Caminho);

        // E aparecem no chat da tarefa, como os anexos enviados por lá.
        GetJson($"/tarefas/{tarefa.Id}/mensagens").AssertJsonPath("0.anexos.1.nome", "nota.pdf").AssertJsonPath("0.anexos.0.imagem", true);

        // Resposta que chega depois entra com os anexos do próprio download da busca.
        _brutos["m3"] = Eml("m3@cliente", "Re: Nota fiscal", "Corrigida.", responde: "m2@cliente", anexos: [new Anexo("nota-corrigida.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4\n%corrigida\n"))]);
        FingirGmail(historico: new { history = new[] { new { messagesAdded = new[] { new { message = Msg("m3", "t1", "INBOX") } } } } });
        TrocarCursor(conexao, "100");
        _baixados = [];
        await Buscar(conexao);
        Assert.Equal(["m3"], _baixados);
        var ultima = Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id).OrderByDescending(m => m.Id).Include(m => m.Anexos).First();
        Assert.Equal(["nota-corrigida.pdf"], ultima.Anexos.Select(a => a.Nome));
    }

    [Fact]
    public async Task Falha_ao_baixar_os_anexos_fica_registrada_na_tarefa()
    {
        var conexao = CriarGmail();
        _brutos["m1"] = Eml("m1@cliente", "Print", "Veja o print.", anexos: [new Anexo("image.png", "image/png", Convert.FromBase64String(Png))]);
        FingirGmail([Msg("m1", "t1")]);
        await Buscar(conexao);

        _brutos.Remove("m1"); // apagado da caixa antes da aprovação
        var email = Banco.EmailsRecebidos.Single();
        Put($"/emails/{email.Id}", new { titulo = "Print", status = "A fazer" }).AssertRedirect("/emails");

        var tarefa = Banco.Tarefas.Single();
        Assert.Equal(0, Banco.Anexos.Count());
        Assert.Contains(MensagensDa(tarefa), m => m.Tipo == Mensagem.TipoEvento
            && m.Texto.StartsWith("Os anexos do e-mail de João Cliente") && m.Texto.EndsWith("não puderam ser baixados."));
        Assert.Equal("Veja o print.", MensagensDa(tarefa).Single(m => m.Tipo == Mensagem.TipoMensagem).Texto.Trim());
    }

    [Fact]
    public async Task Email_para_o_endereco_de_um_quadro_vira_tarefa_nele_sem_revisao()
    {
        var conexao = CriarGmail();
        var ana = CriarPessoa("Ana", "ana@teste.com");
        CriarTarefa("Tarefa com tag", extra: t => t.Tags = ["portal"]);
        var projeto = new Projeto { Nome = "Portal" };
        Banco.Projetos.Add(projeto);
        Banco.SaveChanges();
        var quadro = Quadro.Novo(projeto.Id, "Principal");
        (quadro.TokenDeEmail, quadro.StatusDoEmail) = ("tok123", "Backlog");
        Banco.Quadros.Add(quadro);
        Banco.SaveChanges();

        _brutos["m1"] = Eml("m1@cliente", "RE: Login quebrado #Portal #nova @ana", "Não entra.", to: "eu+TOK123@gmail.com");
        _brutos["m2"] = Eml("m2@cliente", "Endereço antigo", "Texto.", to: "eu+revogado@gmail.com");
        FingirGmail([Msg("m1", "t1"), Msg("m2", "t2")]);
        await Buscar(conexao);

        var tarefa = Banco.Tarefas.Single(t => t.ProjetoId == projeto.Id);
        Assert.Equal(("Login quebrado #nova", "Backlog", ana.Id, _eu.Id), (tarefa.Titulo, tarefa.Status, tarefa.ResponsavelId, tarefa.CriadorId));
        Assert.Equal(["portal"], tarefa.Tags);
        Assert.Contains(MensagensDa(tarefa), m => m.Texto.Trim() == "Não entra.");
        Assert.Equal(EmailRecebido.Aprovado, Banco.EmailsRecebidos.Single(e => e.IdExterno == "m1").Situacao);
        Assert.Equal(EmailRecebido.Pendente, Banco.EmailsRecebidos.Single(e => e.IdExterno == "m2").Situacao);
    }

    [Fact]
    public async Task Resposta_a_um_envio_do_card_entra_na_tarefa()
    {
        var conexao = CriarGmail();
        var tarefa = CriarTarefa("Impressora");
        Banco.RegistrarEvento(tarefa.Id, "Enviada por e-mail para joao@cliente.com.").Impressao = EmailRecebido.ImpressaoDoId("envio@gsti");
        Banco.SaveChanges();

        _brutos["m1"] = Eml("r1@cliente", "Re: [#1] Impressora", "Resolvido aqui.", responde: "envio@gsti");
        FingirGmail([Msg("m1", "t1")]);
        await Buscar(conexao);

        Assert.Equal(EmailRecebido.Adicionado, Banco.EmailsRecebidos.Single().Situacao);
        Assert.Contains(MensagensDa(tarefa), m => m.Texto.Trim() == "Resolvido aqui.");
    }
}
