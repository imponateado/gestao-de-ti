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

        Put("/configuracoes/llm", new { provedor = "outro", endereco = "http://localhost:11434/v1", modelo = "qwen3" }).AssertSessionHasNoErrors();
        var config = Banco.ConfiguracoesDaLlm.Single();
        Assert.Equal("sk-segredo", config.Chave);
        Assert.Equal("http://localhost:11434/v1", config.EnderecoDaApi());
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
}
