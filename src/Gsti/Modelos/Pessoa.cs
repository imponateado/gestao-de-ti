using System.ComponentModel.DataAnnotations.Schema;
using Gsti.Infra;

namespace Gsti.Modelos;

/// <summary>Registro com id e timestamps (created_at/updated_at), preenchidos pelo Banco ao salvar.</summary>
public abstract class Registro
{
    public int Id { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>
/// Exclusão lógica: excluir só preenche deleted_at (quando) e excluido_por_id (quem). O registro some
/// de todas as consultas (filtro global no Banco), mas continua guardado.
/// </summary>
public interface IExclusaoLogica
{
    DateTime? DeletedAt { get; set; }
    int? ExcluidoPorId { get; set; }
}

/// <summary>
/// Pessoa é o usuário do sistema: entra com passkey ou com e-mail e senha, pode ser responsável
/// por tarefas e escrever nas conversas. Administradores têm Admin ligado.
/// </summary>
public class Pessoa : Registro, IExclusaoLogica
{
    /// <summary>Pessoa do sistema: consegue entrar, ser responsável por tarefas e escrever nas conversas.</summary>
    public const string Ativa = "ativa";

    /// <summary>Solicitação de adição: ainda não entra no sistema, aguarda aprovação.</summary>
    public const string Pendente = "pendente";

    /// <summary>Por quanto tempo um link de acesso vale depois de gerado.</summary>
    public const int HorasDoConvite = 48;

    /// <summary>Aparências fixas de Configurações → Aparência (as cores ficam no app.css).</summary>
    public static readonly OrderedDictionary<string, string> Paletas = new()
    {
        ["branco-preto"] = "Branco no preto",
        ["verde-preto"] = "Verde no preto",
        ["amarelo-preto"] = "Amarelo no preto",
        ["vermelho-preto"] = "Vermelho no preto",
        // Claras: o fundo é um branco-gelo, não o branco puro.
        ["preto-branco"] = "Preto no branco",
        ["verde-branco"] = "Verde no branco",
        ["amarelo-branco"] = "Amarelo no branco",
        ["vermelho-branco"] = "Vermelho no branco",
    };

    /// <summary>Como a conversa das tarefas é desenhada. O primeiro é o padrão.</summary>
    public static readonly OrderedDictionary<string, string> ModosDeChat = new() { ["baloes"] = "Balões", ["lista"] = "Lista" };

    /// <summary>Estilos visuais. Quem não escolheu usa o de GSTI_ESTILO.</summary>
    public static readonly OrderedDictionary<string, string> Estilos = new() { ["devboard"] = "DevBoard", ["classico"] = "Clássico" };

    /// <summary>GSTI_ESTILO do .env, lido na inicialização.</summary>
    public static string? EstiloDoSistema { get; set; }

    public string Nome { get; set; } = "";
    public string Email { get; set; } = "";
    public string Papel { get; set; } = "";
    public string Situacao { get; set; } = Ativa;
    public bool Admin { get; set; }
    public string? Paleta { get; set; }
    public string? ModoChat { get; set; }
    public string? FormatoTexto { get; set; }
    public string? Estilo { get; set; }
    /// <summary>Botão dia/noite: "claro", "escuro" ou nulo (vale a aparência, ou o sistema). Coluna `tema`.</summary>
    public string? TemaEscolhido { get; set; }
    public int? AparenciaId { get; set; }
    public Aparencia? Aparencia { get; set; }
    public string? Origem { get; set; }
    public string? RememberToken { get; set; }
    public string? ConviteHash { get; set; }
    public DateTime? ConviteExpiraEm { get; set; }
    /// <summary>Hash da senha (HashDeSenha), para quem não tem passkey; nulo = sem senha. Coluna `senha_hash`.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SenhaHash { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    public List<Time> Times { get; set; } = [];
    public List<Projeto> Projetos { get; set; } = [];
    public List<Conexao> Conexoes { get; set; } = [];
    public List<Passkey> Passkeys { get; set; } = [];

    /// <summary>
    /// O registro do papel (aba Papéis), ligado pelo nome guardado em pessoas.papel. Não é uma relação do
    /// EF porque o nome só é único entre os papéis não excluídos; quem precisa carrega com Banco.CarregarPapeis().
    /// </summary>
    [NotMapped]
    public Papel? PapelCadastrado { get; set; }

    /// <summary>O que a pessoa pode fazer: tudo, se for administradora; senão, o que o papel dela marca.</summary>
    public IReadOnlyList<string> Permissoes() =>
        Admin ? Modelos.Papel.TodasAsPermissoes() : PapelCadastrado?.ListaDePermissoes() ?? [];

    /// <summary>Chave "recurso.ação" de Papel.Permissoes. Administrador pode tudo (o Gate::before do Laravel).</summary>
    public bool TemPermissao(string permissao) => Admin || Permissoes().Contains(permissao);

    /// <summary>
    /// Só dá um papel a alguém quem já tem tudo o que esse papel permite. Sem isso, quem cria pessoas
    /// poderia criar uma com um papel mais forte, pegar o link de acesso dela e entrar como ela.
    /// </summary>
    public bool PodeAtribuir(Papel papel) => Admin || papel.ListaDePermissoes().All(Permissoes().Contains);

    /// <summary>
    /// Editar, excluir, aprovar ou gerar o link de acesso de outra pessoa: quem não é administrador
    /// só mexe em quem não é administrador e não tem papel mais forte que o seu.
    /// </summary>
    public bool PodeGerenciar(Pessoa alvo) => Admin || (!alvo.Admin && (alvo.PapelCadastrado is null || PodeAtribuir(alvo.PapelCadastrado)));

    /// <summary>Quem não vê todas as tarefas só exclui as suas (responsável ou quem abriu), não as dos colegas de projeto.</summary>
    public bool PodeExcluir(Tarefa tarefa) => TemPermissao("tarefas.excluir")
        && (TemPermissao("tarefas.ver_todas") || tarefa.ResponsavelId == Id || tarefa.CriadorId == Id);

    public string ModoDeChat() => ModoChat is not null && ModosDeChat.ContainsKey(ModoChat) ? ModoChat : ModosDeChat.GetAt(0).Key;

    /// <summary>Markdown para quem nunca escolheu: é o formato da barra de formatação do chat.</summary>
    public string FormatoDeTexto() => FormatoTexto is not null && Mensagem.Formatos.ContainsKey(FormatoTexto) ? FormatoTexto : "markdown";

    /// <summary>O estilo padrão do sistema; um valor inválido no .env cai no primeiro da lista.</summary>
    public static string EstiloPadrao() =>
        EstiloDoSistema is not null && Estilos.ContainsKey(EstiloDoSistema) ? EstiloDoSistema : Estilos.GetAt(0).Key;

    public string EstiloEscolhido() => Estilo is not null && Estilos.ContainsKey(Estilo) ? Estilo : EstiloPadrao();

    public static readonly string[] Temas = ["claro", "escuro"];

    /// <summary>Claro ou escuro: o do botão dia/noite, senão o da aparência escolhida; nulo na automática (segue o sistema).</summary>
    public string? Tema() =>
        TemaEscolhido is not null ? TemaEscolhido
        : Aparencia is not null ? (Aparencia.Clara() ? "claro" : "escuro")
        : Paleta is not null ? (Paleta.EndsWith("-branco") ? "claro" : "escuro")
        : null;

    /// <summary>Estilo do DiceBear usado por todos, trocado de tempos em tempos (EstiloDosAvatares).</summary>
    public static string EstiloDoAvatar { get; set; } = "notionists";

    /// <summary>
    /// Foto de perfil gerada pelo DiceBear, a mesma para a mesma pessoa enquanto o estilo não muda. A semente
    /// deriva do id e da APP_KEY, para nenhum dado pessoal sair do sistema (e é a mesma do sistema em PHP).
    /// </summary>
    public string AvatarUrl() =>
        $"https://api.dicebear.com/10.x/{EstiloDoAvatar}/svg?backgroundColor=ececed&inkColor=3b3d42&paperColor=fafafa&seed="
        + Texto.Hmac("avatar-" + Id, CifraLaravel.ChaveTexto)[..16];

    /// <summary>A primeira aba que a pessoa pode ver, para onde vai quem abre o endereço raiz.</summary>
    public string TelaInicial()
    {
        foreach (var (permissao, caminho) in new[] { ("tarefas.ver", "/inicio"), ("emails.usar", "/emails"), ("sprints.ver", "/sprints"), ("pessoas.ver", "/pessoas") })
        {
            if (TemPermissao(permissao))
            {
                return caminho;
            }
        }

        return "/configuracoes/aparencia";
    }

    /// <summary>
    /// Gera um link de acesso novo (o anterior deixa de valer) e devolve a URL. O código só existe na
    /// URL: no banco fica o hash dele. Quem chama salva.
    /// </summary>
    public string GerarConvite(string enderecoBase)
    {
        var codigo = Texto.Aleatorio(48);
        ConviteHash = Texto.Sha256(codigo);
        ConviteExpiraEm = Relogio.Agora.AddHours(HorasDoConvite);
        return $"{enderecoBase.TrimEnd('/')}/acesso/{Id}/{codigo}";
    }

    public bool ConviteValido(string codigo) =>
        ConviteHash is not null
        && ConviteExpiraEm > Relogio.Agora
        && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(ConviteHash), System.Text.Encoding.ASCII.GetBytes(Texto.Sha256(codigo)));

    public bool TemSenha => SenhaHash is not null;

    /// <summary>Guarda só o hash da senha. Quem chama salva.</summary>
    public void DefinirSenha(string senha) => SenhaHash = HashDeSenha.Gerar(senha);

    /// <summary>O link é de uso único: depois de usado, some. Quem chama salva.</summary>
    public void EncerrarConvite()
    {
        ConviteHash = null;
        ConviteExpiraEm = null;
    }

    /// <summary>O "user handle" do WebAuthn, igual ao do pacote laravel/passkeys: HMAC de "pessoas|id".</summary>
    public byte[] PasskeyUserHandle() => System.Text.Encoding.UTF8.GetBytes(Texto.Hmac("pessoas|" + Id, CifraLaravel.ChaveTexto));
}
