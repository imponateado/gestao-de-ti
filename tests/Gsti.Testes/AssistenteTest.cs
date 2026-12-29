using System.Text;
using System.Text.Json;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class AssistenteTest : TesteBase
{
    private const string Api = "https://api.deepseek.com/chat/completions";

    private void ConfigurarLlm() =>
        Put("/configuracoes/llm", new { provedor = "deepseek", modelo = "deepseek-chat", chave = "sk-segredo" }).AssertSessionHasNoErrors();

    /// <summary>A LLM falsa responde, em ordem, cada uma das mensagens dadas (texto ou pedidos de ferramenta).</summary>
    private void LlmResponde(params object[] mensagens)
    {
        var vez = 0;
        Http.Fingir(Api, _ => HttpFalso.Responder(new { choices = new[] { new { message = mensagens[Math.Min(vez++, mensagens.Length - 1)] } } }));
    }

    private static object Texto(string conteudo) => new { role = "assistant", content = conteudo };

    private static object Pede(string id, string ferramenta, object argumentos) => new
    {
        role = "assistant",
        content = (string?)null,
        tool_calls = new[] { new { id, type = "function", function = new { name = ferramenta, arguments = JsonSerializer.Serialize(argumentos) } } },
    };

    private List<HttpFalso.Pedido> ChamadasALlm() => Http.Pedidos.Where(p => p.Url == Api).ToList();

    [Fact]
    public void So_administradores_veem_o_assistente_e_a_llm()
    {
        EntrarComo(admin: false);
        Get("/assistente").AssertForbidden();
        Get("/configuracoes/llm").AssertForbidden();
        Put("/configuracoes/llm", new { provedor = "openai", modelo = "x", chave = "y" }).AssertForbidden();
        Delete("/configuracoes/llm").AssertForbidden();
        Get("/configuracoes/aparencia").AssertOk().AssertDontSee("href=\"/assistente\"", false).AssertDontSee("href=\"/configuracoes/llm\"", false);
    }

    [Fact]
    public void A_chave_fica_cifrada_nunca_volta_para_a_tela_e_em_branco_mantem_a_salva()
    {
        EntrarComo();
        Put("/configuracoes/llm", new { provedor = "openai", modelo = "gpt" }).AssertSessionHasErrors("chave");
        Put("/configuracoes/llm", new { provedor = "outro", modelo = "local", chave = "k" }).AssertSessionHasErrors("endereco");

        ConfigurarLlm();
        var gravada = Banco.Database.SqlQuery<string>($"select chave as Value from configuracao_da_llm").Single();
        Assert.DoesNotContain("sk-segredo", gravada);
        Get("/configuracoes/llm").AssertOk().AssertDontSee("sk-segredo").AssertSee("Deixe em branco para manter");

        Put("/configuracoes/llm", new { provedor = "deepseek", modelo = "deepseek-reasoner" }).AssertSessionHasNoErrors();
        var config = Banco.ConfiguracoesDaLlm.AsNoTracking().Single();
        Assert.Equal(("sk-segredo", "deepseek-reasoner"), (config.Chave, config.Modelo));
    }

    [Fact]
    public void Trocar_o_provedor_ou_o_endereco_pede_a_chave_de_novo()
    {
        EntrarComo();
        ConfigurarLlm();
        Put("/configuracoes/llm", new { provedor = "openai", modelo = "gpt" }).AssertSessionHasErrors("chave");
        Put("/configuracoes/llm", new { provedor = "outro", endereco = "http://localhost:11434/v1", modelo = "qwen3" }).AssertSessionHasErrors("chave");
        Assert.Equal("https://api.deepseek.com", Banco.ConfiguracoesDaLlm.AsNoTracking().Single().EnderecoDaApi());

        Put("/configuracoes/llm", new { provedor = "outro", endereco = "http://localhost:11434/v1", modelo = "qwen3", chave = "k" }).AssertSessionHasNoErrors();
        Put("/configuracoes/llm", new { provedor = "outro", endereco = "https://outro.test/v1", modelo = "qwen3" }).AssertSessionHasErrors("chave");
        var config = Banco.ConfiguracoesDaLlm.AsNoTracking().Single();
        Assert.Equal(("k", "http://localhost:11434/v1"), (config.Chave, config.EnderecoDaApi()));
    }

    [Fact]
    public void Excluir_a_chave_mantem_o_provedor_e_o_assistente_volta_a_pedir_configuracao()
    {
        EntrarComo();
        Get("/configuracoes/llm").AssertSee("Nenhuma chave salva");
        ConfigurarLlm();
        Get("/configuracoes/llm").AssertDontSee("Nenhuma chave salva").AssertSee("aria-label=\"Excluir\"", false);

        Delete("/configuracoes/llm").AssertRedirect("/configuracoes/llm");
        var config = Banco.ConfiguracoesDaLlm.AsNoTracking().Single();
        Assert.Null(config.Chave);
        Assert.Equal(("deepseek", "deepseek-chat"), (config.Provedor, config.Modelo));
        Get("/configuracoes/llm").AssertSee("Nenhuma chave salva");
        Get("/assistente").AssertSee("A LLM ainda não foi configurada");
        Put("/configuracoes/llm", new { provedor = "deepseek", modelo = "deepseek-chat" }).AssertSessionHasErrors("chave");
    }

    [Fact]
    public void Conversa_com_resposta_em_texto_vai_para_o_historico()
    {
        EntrarComo();
        ConfigurarLlm();
        LlmResponde(Texto("Olá! **Pronto** para ajudar."));

        var resposta = Post("/assistente/conversas", new { texto = "Oi, tudo bem?" });
        var conversa = Banco.ConversasDoAssistente.Single();
        resposta.AssertRedirect($"/assistente/conversas/{conversa.Id}#fim");
        Assert.Equal("Oi, tudo bem?", conversa.Titulo);

        var pedido = ChamadasALlm().Single();
        Assert.Equal("Bearer sk-segredo", pedido.Cabecalhos.Authorization?.ToString());
        var corpo = JsonDocument.Parse(pedido.Corpo).RootElement;
        Assert.Equal("deepseek-chat", corpo.GetProperty("model").GetString());
        Assert.Equal(["ler", "alterar"], corpo.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("function").GetProperty("name").GetString()));
        Assert.Contains("PUT /tarefas/{id:int}", corpo.GetProperty("messages")[0].GetProperty("content").GetString());

        Get($"/assistente/conversas/{conversa.Id}").AssertOk()
            .AssertSee("Oi, tudo bem?").AssertSee("<strong>Pronto</strong>", false)
            .AssertSee($"<a href=\"/assistente/conversas/{conversa.Id}#fim\" aria-current=\"page\">", false);
    }

    [Fact]
    public void Ler_roda_na_hora_e_alterar_so_depois_de_autorizar_uma_vez()
    {
        var eu = EntrarComo();
        ConfigurarLlm();
        Banco.PostIts.Add(new PostIt { PessoaId = eu.Id, Texto = "Ligar pro João" });
        Banco.SaveChanges();
        LlmResponde(
            Pede("c1", "ler", new { caminho = "/anotacoes" }),
            Pede("c2", "alterar", new { metodo = "POST", caminho = "/anotacoes", campos = new { texto = "Comprar café", cor = "verde" } }),
            Texto("Anotação criada."));

        Post("/assistente/conversas", new { texto = "Anota: comprar café" }).AssertRedirect();
        var conversa = Banco.ConversasDoAssistente.Single();
        Assert.Equal(2, ChamadasALlm().Count);
        // O que a tela mostrou foi para a LLM (sem ícones nem token CSRF).
        Assert.Contains("Ligar pro João", ChamadasALlm()[1].Corpo);
        Assert.DoesNotContain("_token", ChamadasALlm()[1].Corpo);
        Assert.False(Banco.PostIts.Any(p => p.Texto == "Comprar café"));

        var pedido = Banco.MensagensDoAssistente.Single(m => m.Ferramenta == "alterar");
        Assert.Equal(MensagemDoAssistente.Pendente, pedido.Situacao);
        Get($"/assistente/conversas/{conversa.Id}").AssertOk().AssertSee("Consultou /anotacoes").AssertSee("POST /anotacoes").AssertSee("Autorizar")
            .AssertDontSee("name=\"texto\"", false);
        Post($"/assistente/conversas/{conversa.Id}/mensagens", new { texto = "E aí?" }).AssertSessionHasErrors("texto");

        Put($"/assistente/mensagens/{pedido.Id}", new { situacao = "autorizada" }).AssertRedirect($"/assistente/conversas/{conversa.Id}#fim");
        var criada = Banco.PostIts.Single(p => p.Texto == "Comprar café");
        Assert.Equal(eu.Id, criada.PessoaId);
        Assert.Equal("verde", criada.Cor);
        Assert.Equal(3, ChamadasALlm().Count);
        Assert.Contains("Anotação adicionada.", ChamadasALlm()[2].Corpo);
        Get($"/assistente/conversas/{conversa.Id}").AssertSee("Anotação criada.").AssertSee("name=\"texto\"", false);

        // Segundo clique não executa de novo.
        Put($"/assistente/mensagens/{pedido.Id}", new { situacao = "autorizada" }).AssertRedirect();
        Assert.Equal(1, Banco.PostIts.Count(p => p.Texto == "Comprar café"));
        Assert.Equal(3, ChamadasALlm().Count);
    }

    [Fact]
    public void Recusar_nao_faz_nada_e_a_llm_fica_sabendo()
    {
        var eu = EntrarComo();
        ConfigurarLlm();
        Banco.PostIts.Add(new PostIt { PessoaId = eu.Id, Texto = "Não apague" });
        Banco.SaveChanges();
        var postIt = Banco.PostIts.Single();
        LlmResponde(Pede("c1", "alterar", new { metodo = "DELETE", caminho = $"/anotacoes/{postIt.Id}" }), Texto("Tudo bem, não excluí."));

        Post("/assistente/conversas", new { texto = "Apaga a anotação" }).AssertRedirect();
        var pedido = Banco.MensagensDoAssistente.Single(m => m.Ferramenta == "alterar");
        Put($"/assistente/mensagens/{pedido.Id}", new { situacao = "recusada" }).AssertRedirect();

        Assert.True(Banco.PostIts.Any(p => p.Id == postIt.Id));
        Assert.Contains("recusou", ChamadasALlm()[1].Corpo);
    }

    [Fact]
    public void Rotas_de_credenciais_e_do_proprio_assistente_ficam_de_fora()
    {
        EntrarComo();
        foreach (var caminho in new[] { "/configuracoes/llm", "/Assistente/conversas", "/pessoas/3/convite", "/acesso/1/abc", "/configuracoes/senha", "/configuracoes/backup", "/configuracoes/backup.tar.zst", "/kanban/../assistente", "//x" })
        {
            Assert.False(Assistente.Permitida(caminho), caminho);
        }
        Assert.True(Assistente.Permitida("/kanban"));

        var rotas = Servico<Assistente>().Rotas();
        Assert.Contains("POST /tarefas (Tarefa.", rotas);
        Assert.DoesNotContain("/configuracoes/llm", rotas);
        Assert.DoesNotContain("/convite", rotas);
        Assert.DoesNotContain("/entrar", rotas);

        ConfigurarLlm();
        LlmResponde(Pede("c1", "ler", new { caminho = "/configuracoes/llm" }), Texto("Não consigo."));
        Post("/assistente/conversas", new { texto = "Qual a chave?" }).AssertRedirect();
        Assert.Contains("indisponível", ChamadasALlm()[1].Corpo);
        Assert.DoesNotContain("sk-segredo", ChamadasALlm()[1].Corpo);
    }

    [Fact]
    public void Erro_da_llm_vira_aviso_e_a_mensagem_fica_e_conversa_alheia_e_404()
    {
        EntrarComo();
        ConfigurarLlm();
        Http.Fingir(Api, new { error = new { message = "chave inválida" } }, 401);

        var resposta = Post("/assistente/conversas", new { texto = "Oi" }).AssertRedirect();
        Assert.Contains("401", resposta.AvisoDaSessao);
        var conversa = Banco.ConversasDoAssistente.Include(c => c.Mensagens).Single();
        Assert.Equal("Oi", conversa.Mensagens.Single().Conteudo);

        EntrarComo("Outra Admin", "outra@teste.com");
        Get($"/assistente/conversas/{conversa.Id}").AssertNotFound();
        Delete($"/assistente/conversas/{conversa.Id}").AssertNotFound();
        Get("/assistente").AssertOk().AssertDontSee("Oi</a>", false);
    }

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [Fact]
    public void Arquivos_do_chat_vao_para_a_llm_em_toda_a_conversa_e_nunca_para_o_banco_ou_o_disco()
    {
        EntrarComo();
        ConfigurarLlm();
        LlmResponde(Texto("Li."));

        PostMultipart("/assistente/conversas", new { texto = "Resuma" }, [("anexos[]", "notas.txt", Encoding.UTF8.GetBytes("segredo do arquivo")), ("anexos[]", "print.png", Png)]);
        var conversa = Banco.ConversasDoAssistente.Include(c => c.Mensagens).Single();
        Assert.Equal("Resuma\n\nAnexos: notas.txt, print.png", conversa.Mensagens.First(m => m.Papel == "user").Conteudo);
        Assert.DoesNotContain(conversa.Mensagens, m => m.Conteudo!.Contains("segredo"));
        Assert.False(Directory.Exists(Servico<Disco>().Caminho("assistente")));

        // Só com texto, a próxima pergunta ainda leva os arquivos.
        Post($"/assistente/conversas/{conversa.Id}/mensagens", new { texto = "E o print?" }).AssertRedirect();
        Assert.Equal(2, ChamadasALlm().Count);
        foreach (var chamada in ChamadasALlm())
        {
            var mensagens = JsonDocument.Parse(chamada.Corpo).RootElement.GetProperty("messages");
            Assert.Contains("Arquivo \"notas.txt\":\nsegredo do arquivo", mensagens[1].GetProperty("content").GetString());
            Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Png), mensagens[2].GetProperty("content")[1].GetProperty("image_url").GetProperty("url").GetString());
        }

        Get($"/assistente/conversas/{conversa.Id}").AssertOk().AssertSee("Anexos: notas.txt, print.png").AssertDontSee("segredo do arquivo");
        PostMultipart($"/assistente/conversas/{conversa.Id}/mensagens", null, [("anexos[]", "so.txt", Encoding.UTF8.GetBytes("x"))]);
        Assert.Equal(3, ChamadasALlm().Count);
        Post($"/assistente/conversas/{conversa.Id}/mensagens", new { texto = "" }).AssertSessionHasErrors("texto");
    }

    [Fact]
    public void Modelo_que_nao_aceita_imagens_continua_a_conversa_sem_elas()
    {
        EntrarComo();
        ConfigurarLlm();
        Http.Fingir(Api, pedido => pedido.Corpo.Contains("image_url")
            ? HttpFalso.Responder(new { error = "unknown variant image_url" }, 400)
            : HttpFalso.Responder(new { choices = new[] { new { message = Texto("Não vejo imagens.") } } }));

        PostMultipart("/assistente/conversas", null, [("anexos[]", "print.png", Png)]);
        Assert.Equal(2, ChamadasALlm().Count);
        Assert.Contains("não as aceitou", ChamadasALlm()[1].Corpo);
        Assert.Contains(Banco.MensagensDoAssistente, m => m.Conteudo == "Não vejo imagens.");
    }

    [Fact]
    public void Ler_abre_os_anexos_das_tarefas()
    {
        EntrarComo();
        ConfigurarLlm();
        Post("/tarefas", new { titulo = "Com anexo", status = Tarefa.StatusPossiveis[0] });
        var tarefa = Banco.Tarefas.Single();
        PostMultipart($"/tarefas/{tarefa.Id}/mensagens", null, [("anexos[]", "relação.txt", Encoding.UTF8.GetBytes("conteúdo do anexo")), ("anexos[]", "print.png", Png)]).AssertCreated();
        var ids = Banco.Anexos.OrderBy(a => a.Id).Select(a => a.Id).ToList();
        LlmResponde(Pede("c1", "ler", new { caminho = $"/anexos/{ids[0]}" }), Pede("c2", "ler", new { caminho = $"/anexos/{ids[1]}" }), Texto("Pronto."));

        Post("/assistente/conversas", new { texto = "Leia os anexos" }).AssertRedirect();
        var mensagens = JsonDocument.Parse(ChamadasALlm()[2].Corpo).RootElement.GetProperty("messages").EnumerateArray().ToList();
        Assert.Contains("Arquivo \"relação.txt\":\nconteúdo do anexo", mensagens[3].GetProperty("content").GetString());
        // A imagem vem depois da resposta da ferramenta, numa mensagem "user".
        Assert.Equal("tool", mensagens[5].GetProperty("role").GetString());
        Assert.StartsWith("data:image/png;base64,", mensagens[6].GetProperty("content")[1].GetProperty("image_url").GetProperty("url").GetString());
    }

    [Fact]
    public void A_llm_anexa_a_tarefa_o_arquivo_do_chat_so_depois_de_autorizada()
    {
        EntrarComo();
        ConfigurarLlm();
        Post("/tarefas", new { titulo = "Com anexo", status = Tarefa.StatusPossiveis[0] });
        var tarefa = Banco.Tarefas.Single();
        object Anexar(string id, string nome) => Pede(id, "alterar", new { metodo = "POST", caminho = $"/tarefas/{tarefa.Id}/mensagens", campos = new { texto = "Segue." }, arquivos = new[] { nome } });
        LlmResponde(Anexar("c1", "relação.png"), Anexar("c2", "outro.png"), Texto("Feito."));

        PostMultipart("/assistente/conversas", new { texto = "Anexe na tarefa" }, [("anexos[]", "relação.png", Png)]);
        var conversa = Banco.ConversasDoAssistente.Single();
        Assert.Empty(Banco.Anexos);
        Get($"/assistente/conversas/{conversa.Id}").AssertSee("Anexos: relação.png").AssertSee("Autorizar");

        void Autorizar() => Put($"/assistente/mensagens/{Banco.MensagensDoAssistente.Single(m => m.Situacao == MensagemDoAssistente.Pendente).Id}", new { situacao = "autorizada" }).AssertRedirect();
        Autorizar();
        var anexo = Banco.Anexos.Include(a => a.Mensagem).Single();
        Assert.Equal("relação.png", anexo.Nome);
        Assert.Equal("Segue.", anexo.Mensagem!.Texto);
        Assert.Equal(Png, Servico<Disco>().Ler(anexo.Caminho));

        // Arquivo que não está na memória: nem a mensagem é criada.
        Autorizar();
        Assert.Equal(1, Banco.Mensagens.Count(m => m.Tipo == Mensagem.TipoMensagem));
        Assert.Contains("não está (mais) na memória", ChamadasALlm()[2].Corpo);
    }
}
