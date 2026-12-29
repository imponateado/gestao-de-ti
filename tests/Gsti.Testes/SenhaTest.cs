using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

/// <summary>Entrar com e-mail e senha, para quem não tem passkey: criar pelo link, entrar, trocar e tirar.</summary>
public class SenhaTest : TesteBase
{
    private const string SenhaBoa = "cavalo-bateria-42";

    private Pessoa ComSenha(string email = "fulano@exemplo.com", string situacao = Pessoa.Ativa) =>
        CriarPessoa("Fulano", email, situacao: situacao, extra: p => p.DefinirSenha(SenhaBoa));

    private string Convite(Pessoa pessoa)
    {
        var rastreada = Banco.Pessoas.First(p => p.Id == pessoa.Id);
        var url = rastreada.GerarConvite("http://localhost");
        Banco.SaveChanges();
        return new Uri(url).AbsolutePath;
    }

    [Fact]
    public void Guarda_so_o_hash_e_confere()
    {
        var hash = HashDeSenha.Gerar(SenhaBoa);
        Assert.StartsWith($"pbkdf2_sha256${HashDeSenha.Iteracoes}$", hash);
        Assert.DoesNotContain(SenhaBoa, hash);
        Assert.NotEqual(hash, HashDeSenha.Gerar(SenhaBoa)); // sal diferente a cada vez
        Assert.True(HashDeSenha.Confere(SenhaBoa, hash));
        Assert.False(HashDeSenha.Confere("outra-senha", hash));
        Assert.False(HashDeSenha.Confere(SenhaBoa, null));
    }

    [Fact]
    public void Entra_com_email_e_senha()
    {
        var pessoa = ComSenha();

        Post("/sessoes", new { email = "Fulano@Exemplo.com", senha = SenhaBoa }).AssertRedirect("/");
        Assert.Equal(pessoa.Id, Logado());
    }

    [Fact]
    public void Senha_errada_ou_email_desconhecido_dao_a_mesma_mensagem_e_nao_devolvem_a_senha()
    {
        ComSenha();
        CriarPessoa("Sem Senha", "semsenha@exemplo.com");

        foreach (var (email, senha) in new[] { ("fulano@exemplo.com", "errada-123"), ("ninguem@exemplo.com", SenhaBoa), ("semsenha@exemplo.com", SenhaBoa) })
        {
            Cliente.DefaultRequestHeaders.Referrer = new Uri("http://localhost/entrar");
            Post("/sessoes", new { email, senha }).AssertRedirect("/entrar").AssertSessionHasErrors("email");
            Assert.Null(Logado());
        }

        Post("/sessoes", new { email = "fulano@exemplo.com", senha = "errada-123" }).Seguir()
            .AssertSee("E-mail ou senha incorretos.").AssertSee("value=\"fulano@exemplo.com\"", false).AssertDontSee("errada-123");
    }

    [Fact]
    public void Pedido_pendente_nao_entra_mesmo_com_a_senha_certa()
    {
        ComSenha(situacao: Pessoa.Pendente);

        Post("/sessoes", new { email = "fulano@exemplo.com", senha = SenhaBoa }).AssertSessionHasErrors("email");
        Assert.Null(Logado());
    }

    [Fact]
    public void Cria_a_senha_pelo_link_de_acesso_e_entra()
    {
        var pessoa = CriarPessoa("Fulano", "fulano@exemplo.com");
        var link = Convite(pessoa);
        Get(link).AssertOk().AssertSee("Ou crie uma senha").AssertSee($"action=\"{link}/senha\"", false);

        Post($"{link}/senha", new { senha = "curta", senha_confirmation = "curta" }).AssertSessionHasErrors("senha");
        Post($"{link}/senha", new { senha = SenhaBoa, senha_confirmation = "outra-coisa" }).AssertSessionHasErrors("senha");
        Assert.Null(Logado());

        Post($"{link}/senha", new { senha = SenhaBoa, senha_confirmation = SenhaBoa }).AssertRedirect("/");
        Assert.Equal(pessoa.Id, Logado());
        Assert.True(HashDeSenha.Confere(SenhaBoa, Banco.Pessoas.AsNoTracking().Single(p => p.Id == pessoa.Id).SenhaHash));

        // O link é de uso único.
        Post("/sair");
        Post($"{link}/senha", new { senha = SenhaBoa, senha_confirmation = SenhaBoa }).AssertStatus(410);
        Post("/sessoes", new { email = "fulano@exemplo.com", senha = SenhaBoa }).AssertRedirect("/");
    }

    [Fact]
    public void Pendente_cria_a_senha_pelo_link_mas_so_entra_depois_da_aprovacao()
    {
        var pessoa = CriarPessoa("Fulano", "fulano@exemplo.com", situacao: Pessoa.Pendente);

        Post($"{Convite(pessoa)}/senha", new { senha = SenhaBoa, senha_confirmation = SenhaBoa }).AssertRedirect("/entrar");
        Assert.Null(Logado());
        Assert.True(Banco.Pessoas.AsNoTracking().Single(p => p.Id == pessoa.Id).TemSenha);
    }

    [Fact]
    public void Cria_troca_e_tira_a_senha_em_configuracoes()
    {
        var eu = EntrarComo();
        Get("/configuracoes/senha").AssertOk().AssertSee("Criar senha").AssertDontSee("name=\"senha_atual\"", false);

        Put("/configuracoes/senha", new { senha = SenhaBoa, senha_confirmation = SenhaBoa }).AssertSessionHasNoErrors();
        Get("/configuracoes/senha").AssertOk().AssertSee("Trocar senha").AssertSee("name=\"senha_atual\"", false);

        // Para trocar, a atual tem que conferir.
        Put("/configuracoes/senha", new { senha_atual = "errada-123", senha = "nova-senha-99", senha_confirmation = "nova-senha-99" }).AssertSessionHasErrors("senha_atual");
        Put("/configuracoes/senha", new { senha_atual = SenhaBoa, senha = "nova-senha-99", senha_confirmation = "nova-senha-99" }).AssertSessionHasNoErrors();
        Assert.True(HashDeSenha.Confere("nova-senha-99", Banco.Pessoas.AsNoTracking().Single(p => p.Id == eu.Id).SenhaHash));

        Delete("/configuracoes/senha").AssertSessionHasNoErrors();
        Assert.False(Banco.Pessoas.AsNoTracking().Single(p => p.Id == eu.Id).TemSenha);
    }
}
