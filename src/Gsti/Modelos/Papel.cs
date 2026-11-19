namespace Gsti.Modelos;

/// <summary>
/// Papel que uma pessoa pode ter (Analista, Gestor...). A pessoa guarda o nome do papel em pessoas.papel;
/// renomear um papel atualiza quem o usa. Permissoes guarda as chaves marcadas ("tarefas.editar").
/// </summary>
public class Papel : Registro, IExclusaoLogica
{
    public record Grupo(string Recurso, string Rotulo, (string Acao, string Rotulo)[] Acoes);

    /// <summary>
    /// Todas as permissões que existem, por recurso. Fixas no código porque cada uma só vale se uma
    /// rota ou uma tela perguntar por ela; a aba Papéis só escolhe quais cada papel tem.
    /// </summary>
    public static readonly Grupo[] PermissoesExistentes =
    [
        new("tarefas", "Tarefas", [
            ("ver", "Ver"),
            // Sem esta, a pessoa só vê as suas: as de que é responsável ou em que já escreveu ou mexeu.
            ("ver_todas", "Ver as de todos"),
            ("criar", "Criar"), ("editar", "Editar"), ("excluir", "Excluir"),
            ("comentar", "Escrever na conversa"),
        ]),
        new("emails", "E-mails", [("usar", "Conectar contas e revisar os e-mails")]),
        new("pessoas", "Pessoas", [
            ("ver", "Ver"), ("solicitar", "Solicitar adição"), ("criar", "Criar"), ("editar", "Editar"),
            ("excluir", "Excluir"), ("aprovar", "Aprovar e recusar solicitações"), ("gerar_link", "Gerar link de acesso"),
        ]),
        new("sprints", "Sprints", [("ver", "Ver"), ("criar", "Criar"), ("editar", "Editar"), ("excluir", "Excluir")]),
        new("times", "Times", [("ver", "Ver"), ("criar", "Criar"), ("editar", "Editar"), ("excluir", "Excluir")]),
        new("projetos", "Projetos", [("ver", "Ver"), ("criar", "Criar"), ("editar", "Editar"), ("excluir", "Excluir")]),
        new("triagens", "Triagem", [("ver", "Ver"), ("criar", "Criar"), ("editar", "Editar"), ("excluir", "Excluir")]),
        // Sem edição: errou, exclui e cria de novo. Ler no modal da tarefa não pede permissão.
        new("diretrizes", "Diretrizes", [("ver", "Ver"), ("criar", "Criar"), ("excluir", "Excluir")]),
        new("wiki", "Wiki", [("ver", "Ver"), ("criar", "Criar"), ("editar", "Editar"), ("excluir", "Excluir")]),
        // Criar, editar e excluir papéis é só para administradores: quem mexe aqui decide as próprias permissões.
        new("papeis", "Papéis", [("ver", "Ver")]),
        new("aparencias", "Aparências dos usuários", [("moderar", "Editar e excluir as de outras pessoas")]),
    ];

    /// <summary>Com o que um papel novo começa marcado: o dia a dia, sem mexer em cadastros.</summary>
    public static readonly string[] Padrao =
    [
        "tarefas.ver", "tarefas.criar", "tarefas.editar", "tarefas.excluir", "tarefas.comentar",
        "emails.usar",
        "pessoas.ver", "pessoas.solicitar",
        "sprints.ver", "times.ver", "projetos.ver", "triagens.ver",
        // Wiki é de todos: ler, escrever e corrigir. Excluir fica com quem cuida dos cadastros.
        "wiki.ver", "wiki.criar", "wiki.editar",
        "papeis.ver",
    ];

    private static readonly string[] Todas = PermissoesExistentes.SelectMany(g => g.Acoes.Select(a => $"{g.Recurso}.{a.Acao}")).ToArray();

    public string Nome { get; set; } = "";
    public List<string>? Permissoes { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? ExcluidoPorId { get; set; }

    /// <summary>Todas as chaves "recurso.ação", na ordem da matriz.</summary>
    public static IReadOnlyList<string> TodasAsPermissoes() => Todas;

    /// <summary>As marcadas que ainda existem no código (uma removida do código deixa de contar).</summary>
    public IReadOnlyList<string> ListaDePermissoes() => Todas.Where(p => Permissoes?.Contains(p) == true).ToList();
}
