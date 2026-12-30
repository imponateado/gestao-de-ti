using System.Text.RegularExpressions;

namespace Gsti.Modelos;

/// <summary>
/// Chave de uma pessoa para uma IA de terceiros (Configurações → IA) usar o sistema em nome dela, com as permissões
/// dela, pelo cabeçalho "Authorization: Bearer". O segredo aparece uma vez só: aqui fica o hash.
/// </summary>
public class ChaveDeAcesso : Registro
{
    public int PessoaId { get; set; }
    public string Nome { get; set; } = "";
    public string Hash { get; set; } = "";

    /// <summary>Rotas de credenciais, sessão e backup: uma chave vazada não pode render outro jeito de entrar.</summary>
    private static readonly Regex Bloqueadas = new(
        @"^/(acesso|entrar|sair|sessoes|passkeys|user/|pedir-acesso|configuracoes/(passkeys|senha|conexoes|ia|backup)|pessoas/[^/]+/convite)",
        RegexOptions.IgnoreCase);

    /// <summary>Quem entra e o que pode: criar ou aprovar alguém gera link de acesso, e um administrador novo sobraria depois de revogar a chave.</summary>
    private static readonly Regex SoLeitura = new(@"^/(pessoas|papeis)(/|$)", RegexOptions.IgnoreCase);

    /// <summary>Se a chave serve para esta rota ("/tarefas/{id:int}", como está no controller).</summary>
    public static bool Alcanca(string metodo, string rota) =>
        !Bloqueadas.IsMatch(rota) && (HttpMethods.IsGet(metodo) || !SoLeitura.IsMatch(rota));
}
