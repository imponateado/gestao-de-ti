using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

/// <summary>
/// O login é só por passkey. A cerimônia do WebAuthn em si (navegador + aparelho) não cabe num teste;
/// aqui ficam as regras em volta dela: quem pode o quê, links de acesso etc.
/// </summary>
public class AutenticacaoTest : TesteBase
{
    private Pessoa Pessoa(string email = "fulano@exemplo.com", string situacao = Modelos.Pessoa.Ativa, string nome = "Fulano") =>
        CriarPessoa(nome, email, situacao: situacao);

    /// <summary>Separa /acesso/{pessoa}/{codigo} de uma URL de link de acesso.</summary>
    private static string Caminho(string url) => new Uri(url).AbsolutePath;

    private string GerarConvite(Pessoa pessoa)
    {
        var rastreada = Banco.Pessoas.First(p => p.Id == pessoa.Id);
        var url = rastreada.GerarConvite("http://localhost");
        Banco.SaveChanges();
        return Caminho(url);
    }

    [Fact]
    public void Endereco_das_passkeys_segue_o_endereco_extra_permitido()
    {
        Configurar("PASSKEYS_ENDERECOS_EXTRAS", "https://*.tunel.test");

        Get("https://abc.tunel.test/entrar").AssertOk();
        GetJson("https://abc.tunel.test/passkeys/login/options").AssertOk().AssertJsonPath("options.rpId", "abc.tunel.test");

        // Endereço fora da lista (ou http no lugar de https) não muda nada.
        GetJson("https://outro.test/passkeys/login/options").AssertJsonPath("options.rpId", "localhost");
        GetJson("http://abc.tunel.test/passkeys/login/options").AssertJsonPath("options.rpId", "localhost");
    }

    [Fact]
    public void Sem_login_tudo_leva_para_a_tela_de_entrar()
    {
        foreach (var caminho in new[] { "/", "/tarefas", "/pessoas", "/configuracoes", "/papeis", "/configuracoes/aparencia", "/configuracoes/passkeys" })
        {
            Get(caminho).AssertRedirect("/entrar");
        }
        Post("/tarefas", new { titulo = "X", status = "A fazer" }).AssertRedirect("/entrar");
        GetJson("/tarefas/1/mensagens").AssertStatus(401);
        Assert.Equal(0, Banco.Tarefas.Count());
    }

    [Fact]
    public void Nao_existe_login_por_senha()
    {
        var colunas = Banco.Database.SqlQueryRaw<string>("select name as Value from pragma_table_info('pessoas')").ToList();
        Assert.DoesNotContain("senha", colunas);

        Get("/entrar").AssertOk()
            .AssertSee("Entrar com passkey").AssertSee("Pedir acesso")
            .AssertDontSee("type=\"password\"", false);
        Post("/entrar", new { email = "fulano@exemplo.com", senha = "qualquer" }).AssertStatus(405);
        Assert.Null(Logado());

        // O desafio para entrar com passkey está disponível sem login.
        var opcoes = GetJson("/passkeys/login/options").AssertOk();
        Assert.NotNull(opcoes.Json("options.challenge"));
        Assert.NotNull(opcoes.Json("options.rpId"));
    }

    [Fact]
    public void Sair_encerra_a_sessao()
    {
        EntrarComo();
        Get("/kanban?visao=tabela").AssertOk().AssertSee("Admin de Teste").AssertSee("Sair");
        Get("/entrar").AssertRedirect("/");

        Post("/sair").AssertRedirect("/entrar");
        Assert.Null(Logado());
    }

    [Fact]
    public void Pedido_de_acesso_cria_pendente_e_leva_ao_cadastro_da_passkey()
    {
        var resposta = Post("/pedir-acesso", new { nome = "Nova", email = "nova@exemplo.com", papel = "Analista", admin = "1" });

        var pessoa = Banco.Pessoas.Single();
        Assert.Equal(Modelos.Pessoa.Pendente, pessoa.Situacao);
        Assert.False(pessoa.Admin);

        // Vai direto para o link de acesso dela, onde cadastra a passkey.
        var link = Caminho(resposta.Http.Headers.Location!.ToString());
        Assert.StartsWith($"/acesso/{pessoa.Id}/", link);
        Get(link).AssertOk().AssertSee("Cadastrar passkey").AssertSee("Nova");
        GetJson($"{link}/opcoes").AssertOk()
            .AssertJsonPath("options.user.name", "nova@exemplo.com")
            .AssertJsonPath("options.user.displayName", "Nova")
            .AssertJsonPath("options.rp.id", "localhost");

        Post("/pedir-acesso", new { nome = "Outra", email = "nova@exemplo.com", papel = "Analista" })
            .AssertSessionHasErrors("email");
    }

    [Fact]
    public void Link_de_acesso_e_de_uso_unico_expira_e_e_substituido()
    {
        var pessoa = Pessoa();

        // Sem link gerado, nada abre; o banco guarda só o hash do código.
        Get($"/acesso/{pessoa.Id}/qualquer-coisa").AssertStatus(410).AssertSee("Link de acesso inválido");

        var primeiro = GerarConvite(pessoa);
        var codigo = primeiro.Split('/').Last();
        Assert.NotEqual(codigo, Banco.Pessoas.Find(pessoa.Id)!.ConviteHash);
        Get(primeiro).AssertOk();

        // Código errado ou de outra pessoa não vale.
        var outra = Pessoa("outra@exemplo.com");
        Get($"/acesso/{pessoa.Id}/errado").AssertStatus(410);
        Get($"/acesso/{outra.Id}/{codigo}").AssertStatus(410);

        // Credencial inventada não cadastra passkey nem gasta o link.
        GetJson($"{primeiro}/opcoes").AssertOk();
        PostJson(primeiro, new { name = "Falsa", credential = new { id = "x", rawId = "x", type = "public-key", response = new { a = "b" } } })
            .AssertUnprocessable();
        Assert.Equal(0, Banco.Passkeys.Count(p => p.UserId == pessoa.Id));
        Assert.Null(Logado());
        Get(primeiro).AssertOk();

        // Gerar outro invalida o anterior.
        var segundo = GerarConvite(pessoa);
        Get(primeiro).AssertStatus(410);
        Get(segundo).AssertOk();

        // Depois de usado (ou vencido), acabou.
        Banco.Pessoas.Where(p => p.Id == pessoa.Id).ExecuteUpdate(s => s.SetProperty(p => p.ConviteExpiraEm, Relogio.Agora.AddHours(-1)));
        Get(segundo).AssertStatus(410);
        GetJson($"{segundo}/opcoes").AssertStatus(410);

        var terceiro = GerarConvite(pessoa);
        var rastreada = Banco.Pessoas.First(p => p.Id == pessoa.Id);
        rastreada.EncerrarConvite();
        Banco.SaveChanges();
        Get(terceiro).AssertStatus(410);
    }

    [Fact]
    public void Link_de_acesso_entra_sem_passkey_uma_vez_e_so_para_quem_esta_ativo()
    {
        var pendente = Pessoa("pendente@exemplo.com", Modelos.Pessoa.Pendente);
        var link = GerarConvite(pendente);
        Post($"{link}/entrar").AssertRedirect("/entrar");
        Assert.Null(Logado());
        Get(link).AssertOk(); // não gastou o link

        var pessoa = Pessoa();
        link = GerarConvite(pessoa);
        Get(link).AssertSee("Entrar sem passkey");
        Post($"{link}/entrar").AssertRedirect("/");
        Assert.Equal(pessoa.Id, Logado());
        Assert.Equal(0, Banco.Passkeys.Count(p => p.UserId == pessoa.Id));

        Post("/sair");
        Post($"{link}/entrar").AssertStatus(410);
        Assert.Null(Logado());
    }

    [Fact]
    public void Administrador_gera_link_ao_criar_aprovar_e_sob_demanda()
    {
        EntrarComo();

        // Criar direto já mostra o link da pessoa nova.
        var pagina = Post("/pessoas", new { nome = "Ciclano", email = "ciclano@exemplo.com", papel = "Analista" }).Seguir();
        pagina.AssertSee("Link de acesso de").AssertSee("/acesso/" + Banco.Pessoas.Single(p => p.Email == "ciclano@exemplo.com").Id + "/");

        // Aprovar quem não tem passkey também; quem já tem, não precisa.
        var semPasskey = Pessoa(situacao: Modelos.Pessoa.Pendente);
        Post($"/pessoas/{semPasskey.Id}/aprovar").AssertSessionHas("convite");

        var comPasskey = Pessoa("com@exemplo.com", Modelos.Pessoa.Pendente);
        Banco.Passkeys.Add(new Passkey { UserId = comPasskey.Id, Name = "Celular", CredentialId = "abc", Credential = "[]" });
        Banco.SaveChanges();
        Post($"/pessoas/{comPasskey.Id}/aprovar").AssertSessionMissing("convite");

        // Sob demanda (aparelho perdido): o link gerado funciona.
        var resposta = Post($"/pessoas/{comPasskey.Id}/convite").AssertRedirect("/pessoas");
        var link = Caminho(resposta.Flash!["convite"]!["url"]!.GetValue<string>());
        Sair();
        Get(link).AssertOk().AssertSee("Cadastrar passkey");
    }

    [Fact]
    public void Quem_nao_e_administrador_nao_administra()
    {
        var comum = EntrarComo("Comum", "comum@exemplo.com", "Analista", admin: false);
        var outra = Pessoa();
        var pendente = Pessoa("pendente@exemplo.com", Modelos.Pessoa.Pendente, "Pendente");

        // Vê pessoas, mas sem os botões de administrador, e vê os papéis sem poder mexer neles.
        Get("/pessoas").AssertOk().AssertSee("Solicitar adição de pessoa")
            .AssertDontSee("+ Nova pessoa").AssertDontSee("Aprovar").AssertDontSee("Excluir").AssertDontSee("Link de acesso");
        Get("/configuracoes").AssertRedirect("/configuracoes/aparencia");
        Get("/configuracoes/aparencia").AssertOk();

        Get("/papeis").AssertOk().AssertSee("Analista").AssertDontSee("Adicionar perfil");
        Post("/papeis", new { nome = "Chefe" }).AssertForbidden();
        Put($"/pessoas/{outra.Id}", new { nome = "Hackeado", email = outra.Email, papel = "Analista" }).AssertForbidden();
        Delete($"/pessoas/{outra.Id}").AssertForbidden();
        Post($"/pessoas/{pendente.Id}/aprovar").AssertForbidden();
        Post($"/pessoas/{outra.Id}/convite").AssertForbidden();
        Assert.Equal(Modelos.Pessoa.Pendente, Banco.Pessoas.Find(pendente.Id)!.Situacao);
        Assert.Null(Banco.Pessoas.Find(outra.Id)!.ConviteHash);

        // Tentar criar direto vira solicitação, sem poder de administrador e sem link de acesso.
        Post("/pessoas", new { nome = "Amiga", email = "amiga@exemplo.com", papel = "Analista", admin = "1" })
            .AssertRedirect("/pessoas").AssertSessionMissing("convite");
        var amiga = Banco.Pessoas.Single(p => p.Email == "amiga@exemplo.com");
        Assert.Equal(Modelos.Pessoa.Pendente, amiga.Situacao);
        Assert.False(amiga.Admin);

        // O dia a dia continua liberado: tarefas e conversa.
        Post("/tarefas", new { titulo = "Do comum", status = "A fazer", responsavel_id = comum.Id }).AssertRedirect("/kanban");
        PostJson($"/tarefas/{Banco.Tarefas.Single().Id}/mensagens", new { texto = "Oi" }).AssertCreated().AssertJsonPath("autor", "Comum");
    }

    [Fact]
    public void Administrador_nao_se_exclui_nem_se_rebaixa()
    {
        var admin = EntrarComo();

        Delete($"/pessoas/{admin.Id}").Seguir().AssertSee("Você não pode excluir a si mesmo.");
        Put($"/pessoas/{admin.Id}", new { nome = admin.Nome, email = admin.Email, papel = "Gestor", admin = "0" })
            .AssertSessionHasErrors("admin");

        Assert.True(Banco.Pessoas.Find(admin.Id)!.Admin);
    }

    [Fact]
    public void Cada_pessoa_escolhe_a_propria_paleta()
    {
        var eu = EntrarComo();
        var outra = Pessoa();

        Get("/configuracoes/aparencia").AssertOk()
            .AssertSeeInOrder("Branco no preto", "Verde no preto", "Amarelo no preto", "Vermelho no preto", "Preto no branco", "Verde no branco", "Amarelo no branco", "Vermelho no branco", "Automática");
        Get("/kanban?visao=tabela").AssertDontSee("data-paleta=\"verde-preto\"", false);

        Put("/configuracoes/aparencia", new { paleta = "rosa-choque" }).AssertSessionHasErrors("paleta");
        Put("/configuracoes/aparencia", new { paleta = "verde-preto" }).AssertRedirect("/configuracoes/aparencia");
        Assert.Equal("verde-preto", Banco.Pessoas.Find(eu.Id)!.Paleta);
        Assert.Null(Banco.Pessoas.Find(outra.Id)!.Paleta);
        Get("/kanban?visao=tabela").AssertSee("data-paleta=\"verde-preto\"", false);

        // As claras ("X no branco") também valem.
        Put("/configuracoes/aparencia", new { paleta = "amarelo-branco" }).AssertSessionHasNoErrors();
        Get("/kanban?visao=tabela").AssertSee("data-paleta=\"amarelo-branco\"", false);
        Put("/configuracoes/aparencia", new { paleta = "verde-preto" });

        // Voltar para a automática limpa a escolha.
        Put("/configuracoes/aparencia", new { paleta = "" }).AssertSessionHasNoErrors();
        Assert.Null(Banco.Pessoas.Find(eu.Id)!.Paleta);
    }

    [Fact]
    public void Estilo_vem_do_sistema_ate_a_pessoa_escolher()
    {
        Get("/entrar").AssertOk().AssertSee("data-estilo=\"devboard\"", false).AssertSee("css/devboard.css", false);

        var eu = EntrarComo();
        Get("/kanban?visao=tabela").AssertSee("data-estilo=\"devboard\"", false).AssertSee("fonts.googleapis.com", false);
        Get("/configuracoes/aparencia").AssertOk().AssertSeeInOrder("Estilo", "DevBoard", "Clássico", "Aparências fixas");

        Put("/configuracoes/aparencia", new { estilo = "neon" }).AssertSessionHasErrors("estilo");
        Put("/configuracoes/aparencia", new { estilo = "classico" }).AssertRedirect("/configuracoes/aparencia");
        Assert.Equal("classico", Banco.Pessoas.Find(eu.Id)!.Estilo);
        Get("/kanban?visao=tabela").AssertSee("data-estilo=\"classico\"", false).AssertDontSee("fonts.googleapis.com", false);

        // Formulário sem o campo não apaga a escolha.
        Put("/configuracoes/aparencia", new { paleta = "verde-preto" });
        Assert.Equal("classico", Banco.Pessoas.Find(eu.Id)!.Estilo);

        // Quem não escolheu segue o padrão do .env; um valor inválido lá cai no primeiro estilo.
        var outra = Pessoa();
        try
        {
            Modelos.Pessoa.EstiloDoSistema = "classico";
            Assert.Equal("classico", outra.EstiloEscolhido());
            Modelos.Pessoa.EstiloDoSistema = "inexistente";
            Assert.Equal("devboard", outra.EstiloEscolhido());
        }
        finally
        {
            Modelos.Pessoa.EstiloDoSistema = "devboard";
        }
    }

    [Fact]
    public void Aparencia_decide_claro_ou_escuro_no_estilo_devboard()
    {
        var eu = EntrarComo();
        Get("/kanban?visao=tabela").AssertDontSee("data-tema=", false);

        Put("/configuracoes/aparencia", new { paleta = "verde-branco" });
        Get("/kanban?visao=tabela").AssertSee("data-tema=\"claro\"", false);

        Put("/configuracoes/aparencia", new { paleta = "amarelo-preto" });
        Get("/kanban?visao=tabela").AssertSee("data-tema=\"escuro\"", false);

        var clara = new Aparencia { Nome = "Papel", CorFundo = "#fdf6e3", CorTexto = "#073642", PessoaId = eu.Id };
        Banco.Aparencias.Add(clara);
        Banco.SaveChanges();
        Put("/configuracoes/aparencia", new { paleta = "usuario-" + clara.Id });
        Get("/kanban?visao=tabela").AssertSee("data-tema=\"claro\"", false);
    }

    [Fact]
    public void Passkeys_de_quem_esta_logado()
    {
        GetJson("/user/passkeys/options").AssertStatus(401);

        var eu = EntrarComo();
        Get("/configuracoes/passkeys").AssertOk().AssertSee("Nenhuma passkey cadastrada");
        GetJson("/user/passkeys/options").AssertOk().AssertJsonPath("options.user.displayName", eu.Nome);

        // Uma passkey só pode ser excluída pelo dono.
        var passkey = new Passkey { UserId = eu.Id, Name = "Notebook", CredentialId = "abc", Credential = "[]" };
        Banco.Passkeys.Add(passkey);
        Banco.SaveChanges();
        Get("/configuracoes/passkeys").AssertSee("Notebook").AssertSee("É a sua única passkey");
        var outra = Pessoa();
        Entrar(outra);
        Delete($"/user/passkeys/{passkey.Id}").AssertForbidden();
        Entrar(eu);
        Delete($"/user/passkeys/{passkey.Id}").AssertRedirect();
        Assert.Equal(0, Banco.Passkeys.Count(p => p.UserId == eu.Id));
    }

    [Fact]
    public async Task Comando_cria_ou_promove_administrador_e_mostra_o_link()
    {
        async Task<(int, string)> Rodar(params string[] argumentos)
        {
            var saida = new StringWriter();
            var codigo = await Comandos.Executar(Fabrica.Services, "gsti:admin", argumentos, saida, new StringReader(""));
            return (codigo, saida.ToString());
        }

        _ = Banco;
        var (codigo, saida) = await Rodar("chefe@exemplo.com", "--nome=Chefe");
        Assert.Equal(0, codigo);
        Assert.Contains("/acesso/", saida);
        var chefe = Banco.Pessoas.Single();
        Assert.True(chefe.Admin);
        Assert.Equal(Modelos.Pessoa.Ativa, chefe.Situacao);
        Assert.NotNull(chefe.ConviteHash);

        // Pessoa existente (até pendente) é promovida.
        var pendente = Pessoa(situacao: Modelos.Pessoa.Pendente);
        Assert.Equal(0, (await Rodar(pendente.Email)).Item1);
        Banco.ChangeTracker.Clear();
        var promovida = Banco.Pessoas.Find(pendente.Id)!;
        Assert.True(promovida.Admin);
        Assert.Equal(Modelos.Pessoa.Ativa, promovida.Situacao);

        Assert.Equal(1, (await Rodar("isso-nao-e-email", "--nome=X")).Item1);
    }

    [Theory]
    [InlineData("127.0.0.1", "localhost", null, true)]
    [InlineData("::1", "localhost", null, true)]
    [InlineData("192.168.0.10", "localhost", null, false)]          // outra máquina da rede
    [InlineData("127.0.0.1", "abc.trycloudflare.com", null, false)]  // túnel: chega por loopback com outro Host
    [InlineData("127.0.0.1", "localhost", "203.0.113.5", false)]     // proxy na frente
    public void Entrada_sem_passkey_do_desenvolvimento_so_vale_nesta_maquina(string ip, string host, string? encaminhado, bool local)
    {
        var contexto = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        contexto.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(ip);
        contexto.Request.Host = new Microsoft.AspNetCore.Http.HostString(host, 8000);
        if (encaminhado is not null) contexto.Request.Headers["X-Forwarded-For"] = encaminhado;

        Assert.Equal(local, Autenticacao.PedidoLocal(contexto));
    }
}
