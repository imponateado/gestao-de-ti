using System.Web;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

/// <summary>
/// No Laravel, o Socialite::fake pulava o OAuth inteiro. Aqui o OAuth de verdade roda, com o provedor
/// falso no HTTP: o teste passa por /conectar (que guarda o "state") e volta pelo /retorno com ele.
/// </summary>
public class ConexoesTest : TesteBase
{
    private const string Token = "https://login.microsoftonline.com/common/oauth2/v2.0/token";
    private static readonly string[] EscoposMicrosoft = ["openid", "profile", "email", "User.Read", "Mail.Read", "Mail.Send"];

    public ConexoesTest()
    {
        Configurar("MICROSOFT_CLIENT_ID", "id");
        Configurar("MICROSOFT_CLIENT_SECRET", "segredo");
    }

    /// <summary>O provedor falso: troca o código por tokens e diz de quem é a conta.</summary>
    private void Conta(string id, string email, string[]? escopos = null)
    {
        Http.Limpar();
        Http.Fingir(Token, new { access_token = "token-de-acesso", refresh_token = "token-de-renovacao", expires_in = 3600, scope = string.Join(' ', escopos ?? EscoposMicrosoft) });
        Http.Fingir("graph.microsoft.com/v1.0/me", new { id, displayName = "Fulano", mail = email });
    }

    /// <summary>Vai até o provedor e volta com o código (e o state que o sistema guardou na sessão).</summary>
    private Resposta Retorno(string consulta = "code=abc")
    {
        var destino = Get("/configuracoes/conexoes/microsoft/conectar").AssertRedirect().Http.Headers.Location!.ToString();
        var estado = HttpUtility.ParseQueryString(new Uri(destino).Query)["state"];
        return Get($"/configuracoes/conexoes/microsoft/retorno?{consulta}&state={estado}");
    }

    [Fact]
    public void Tela_lista_os_provedores_de_email_e_so_oferece_os_configurados()
    {
        EntrarComo();

        Get("/configuracoes/conexoes").AssertOk()
            .AssertSeeInOrder("Google", "Microsoft")
            .AssertSee("Entrar com a conta Microsoft")
            .AssertDontSee("Entrar com a conta Google")
            // Administrador vê o endereço de retorno dos que faltam configurar.
            .AssertSee("Provedores não configurados")
            .AssertSee("/configuracoes/conexoes/google/retorno");

        Get("/configuracoes/conexoes/google/conectar").Seguir().AssertSee("Google ainda não está configurado");
        Get("/configuracoes/conexoes/github/conectar").AssertNotFound();

        Sair();
        Get("/configuracoes/conexoes").AssertRedirect("/entrar");
        Get("/configuracoes/conexoes/microsoft/retorno?code=x").AssertRedirect("/entrar");
    }

    [Fact]
    public void Entrar_manda_para_o_provedor_pedindo_as_permissoes_de_email()
    {
        EntrarComo();
        Configurar("GOOGLE_CLIENT_ID", "id");
        Configurar("GOOGLE_CLIENT_SECRET", "s");

        var microsoft = Uri.UnescapeDataString(Get("/configuracoes/conexoes/microsoft/conectar").AssertRedirect().Http.Headers.Location!.ToString()).Replace('+', ' ');
        Assert.StartsWith("https://login.microsoftonline.com/common/oauth2/v2.0/authorize?", microsoft);
        Assert.Contains("/configuracoes/conexoes/microsoft/retorno", microsoft);
        foreach (var trecho in new[] { "Mail.Read", "Mail.Send", "offline_access", "state=" })
        {
            Assert.Contains(trecho, microsoft);
        }

        var google = Uri.UnescapeDataString(Get("/configuracoes/conexoes/google/conectar").AssertRedirect().Http.Headers.Location!.ToString());
        Assert.StartsWith("https://accounts.google.com/o/oauth2/auth?", google);
        Assert.Contains("/configuracoes/conexoes/google/retorno", google);
        foreach (var trecho in new[] { "gmail.readonly", "gmail.send", "access_type=offline", "prompt=consent", "state=" })
        {
            Assert.Contains(trecho, google);
        }
    }

    [Fact]
    public void Conectar_guarda_a_conta_com_os_tokens_cifrados()
    {
        var pessoa = EntrarComo();
        Conta("123", "fulano@outlook.test");

        Retorno("code=abc").Seguir()
            .AssertSee("Conta Microsoft conectada.").AssertSee("fulano@outlook.test")
            .AssertSee("Desconectar").AssertDontSee("Sem permissão de e-mail");
        Assert.True(Http.FoiPedido(p => p.Url == Token && p.Corpo.Contains("code=abc")));

        var conexao = Banco.Conexoes.Single(c => c.PessoaId == pessoa.Id);
        Assert.Equal(("microsoft", "123", "token-de-acesso", "token-de-renovacao"), (conexao.Provedor, conexao.IdExterno, conexao.Token, conexao.TokenDeRenovacao));
        Assert.True(conexao.ExpiraEm > Relogio.Agora);
        Assert.True(conexao.PodeUsarEmail());
        // No banco os tokens não ficam legíveis.
        var gravado = Banco.Database.SqlQueryRaw<string>("select token as Value from conexoes").Single();
        Assert.DoesNotContain("token-de-acesso", gravado);

        // Entrar de novo troca a conta daquele provedor, sem duplicar.
        Conta("456", "outra@outlook.test");
        Retorno("code=abc");
        Assert.Equal("456", Banco.Conexoes.Single(c => c.PessoaId == pessoa.Id).IdExterno);

        // O login continua sendo só por passkey: a conexão não mudou nada na pessoa.
        Assert.Equal(0, Banco.Passkeys.Count(p => p.UserId == pessoa.Id));

        Delete("/configuracoes/conexoes/microsoft").AssertRedirect("/configuracoes/conexoes");
        Assert.Equal(0, Banco.Conexoes.Count());
    }

    [Fact]
    public void Conexao_sem_a_permissao_de_email_fica_marcada()
    {
        var pessoa = EntrarComo();
        Conta("123", "fulano@outlook.test", ["openid", "profile", "User.Read"]);

        Retorno("code=abc").Seguir()
            .AssertSee("sem a permissão de ler e enviar e-mails")
            .AssertSee("Sem permissão de e-mail").AssertSee("Entrar de novo");
        Assert.False(Banco.Conexoes.Single(c => c.PessoaId == pessoa.Id).PodeUsarEmail());
    }

    [Fact]
    public void Conta_ja_ligada_a_outra_pessoa_e_cancelamento_sao_recusados()
    {
        var outra = CriarPessoa("Outra", "outra@exemplo.com");
        Banco.Conexoes.Add(new Conexao { PessoaId = outra.Id, Provedor = "microsoft", IdExterno = "123" });
        Banco.SaveChanges();

        EntrarComo();
        Conta("123", "fulano@outlook.test");

        Retorno("code=abc").Seguir().AssertSee("já está conectada a outra pessoa");
        Retorno("error=access_denied").Seguir().AssertSee("A conexão com Microsoft foi cancelada.");
        Assert.Equal(1, Banco.Conexoes.Count());

        // Voltar sem o state certo (outra aba, link velho) é recusado.
        Get("/configuracoes/conexoes/microsoft/retorno?code=abc&state=inventado").Seguir().AssertSee("expirou ou foi iniciada em outra aba");

        // Desconectar só mexe na conexão de quem está logado.
        Delete("/configuracoes/conexoes/microsoft");
        Assert.Equal(1, Banco.Conexoes.Count(c => c.PessoaId == outra.Id));
    }

    [Fact]
    public async Task Token_vencido_e_renovado_sem_a_pessoa_presente()
    {
        var eu = EntrarComo();
        var conexao = new Conexao
        {
            PessoaId = eu.Id, Provedor = "microsoft", IdExterno = "123",
            Token = "velho", TokenDeRenovacao = "renova-1", ExpiraEm = Relogio.Agora.AddHours(1),
        };
        Banco.Conexoes.Add(conexao);
        Banco.SaveChanges();
        var contas = Servico<ContasOAuth>();

        // Ainda válido: usa o que tem, sem falar com o provedor.
        Assert.Equal("velho", await contas.TokenDeAcesso(conexao));
        Assert.Empty(Http.Pedidos);

        conexao.ExpiraEm = Relogio.Agora.AddMinutes(-1);
        Banco.SaveChanges();
        Http.Fingir(Token, new { access_token = "novo", refresh_token = "renova-2", expires_in = 3600 });

        Assert.Equal("novo", await contas.TokenDeAcesso(conexao));
        Assert.Single(Http.Pedidos, p => p.Url == Token && p.Corpo.Contains("refresh_token=renova-1"));
        Banco.ChangeTracker.Clear();
        conexao = Banco.Conexoes.Single();
        Assert.Equal(("novo", "renova-2"), (conexao.Token, conexao.TokenDeRenovacao));
        Assert.True(conexao.ExpiraEm > Relogio.Agora);

        // Sem token de renovação não há o que fazer: a pessoa precisa entrar de novo.
        conexao.ExpiraEm = Relogio.Agora.AddMinutes(-1);
        conexao.TokenDeRenovacao = null;
        Banco.SaveChanges();
        Assert.Null(await Servico<ContasOAuth>().TokenDeAcesso(conexao));
    }
}
