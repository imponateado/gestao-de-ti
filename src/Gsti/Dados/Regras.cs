using System.Text.RegularExpressions;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Dados;

/// <summary>As regras do domínio que precisam consultar o banco (no Laravel, ficavam nos models).</summary>
public partial class Banco
{
    /// <summary>
    /// Só as tarefas que a pessoa enxerga. Quem tem tarefas.ver_todas (e administrador) vê todas; os demais,
    /// as dos projetos do seu cadastro e as suas: aquelas de que são responsáveis, em cuja conversa aparecem
    /// (inclui as que abriram ou editaram) ou em que foram marcadas (@apelido).
    /// </summary>
    public IQueryable<Tarefa> TarefasVisiveisPara(Pessoa pessoa) =>
        pessoa.TemPermissao("tarefas.ver_todas")
            ? Tarefas
            : Tarefas.Where(t => t.ResponsavelId == pessoa.Id || t.Mensagens.Any(m => m.AutorId == pessoa.Id)
                || Notificacoes.Any(n => n.TarefaId == t.Id && n.PessoaId == pessoa.Id)
                || Projetos.Any(p => p.Id == t.ProjetoId && p.Pessoas.Any(x => x.Id == pessoa.Id)));

    /// <summary>A mesma regra, para uma tarefa só (o Gate "acessar-tarefa").</summary>
    public bool TarefaVisivelPara(Tarefa tarefa, Pessoa pessoa) =>
        pessoa.TemPermissao("tarefas.ver_todas")
        || tarefa.ResponsavelId == pessoa.Id
        || Mensagens.Any(m => m.TarefaId == tarefa.Id && m.AutorId == pessoa.Id)
        || Notificacoes.Any(n => n.TarefaId == tarefa.Id && n.PessoaId == pessoa.Id)
        || Projetos.Any(p => p.Id == tarefa.ProjetoId && p.Pessoas.Any(x => x.Id == pessoa.Id));

    /// <summary>
    /// Os quadros que o Kanban mostra: sem tarefas.ver_todas, os dos projetos do cadastro e os que têm alguma tarefa que a
    /// pessoa enxerga. Quem edita projetos vê todos, porque é no Kanban que se mexe nos quadros.
    /// </summary>
    public IQueryable<Quadro> QuadrosVisiveisPara(Pessoa pessoa)
    {
        if (pessoa.TemPermissao("tarefas.ver_todas") || pessoa.TemPermissao("projetos.editar")) return Quadros;
        var tarefas = TarefasVisiveisPara(pessoa);
        return Quadros.Where(q => tarefas.Any(t => t.QuadroId == q.Id)
            || Projetos.Any(p => p.Id == q.ProjetoId && p.Pessoas.Any(x => x.Id == pessoa.Id)));
    }

    /// <summary>Pessoas ativas pelo apelido (o que vem antes do @ no e-mail, sem diferenciar maiúsculas); apelido repetido não vale.</summary>
    public Dictionary<string, Pessoa> PessoasPorApelido() =>
        Pessoas.Where(p => p.Situacao == Pessoa.Ativa).ToList()
            .GroupBy(p => p.Email.Split('@')[0], StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single(), StringComparer.OrdinalIgnoreCase);

    // Não pega o meio de um e-mail (ana@x.com) e pega depois de uma tag (<p>@ana), no formato HTML.
    private static readonly Regex Marcacao = new(@"(?<![\p{L}\p{N}._@-])@([\p{L}\p{N}._-]+)");

    /// <summary>Cada pessoa marcada (@apelido) na mensagem ganha uma notificação (e, com ela, acesso à tarefa); quem escreveu, não.</summary>
    public void NotificarMarcadas(Mensagem mensagem)
    {
        var apelidos = Marcacao.Matches(mensagem.Texto).Select(m => m.Groups[1].Value.TrimEnd('.')).ToList();
        if (apelidos.Count == 0)
        {
            return;
        }

        var pessoas = PessoasPorApelido();
        Notificacoes.AddRange(apelidos.Where(pessoas.ContainsKey).Select(a => pessoas[a]).Where(p => p.Id != mensagem.AutorId)
            .DistinctBy(p => p.Id).Select(p => new Notificacao { PessoaId = p.Id, TarefaId = mensagem.TarefaId, MensagemId = mensagem.Id }));
        SaveChanges();
    }

    /// <summary>As notificações da pessoa, sem as de tarefas excluídas.</summary>
    public IQueryable<Notificacao> NotificacoesDe(int pessoaId) =>
        Notificacoes.Where(n => n.PessoaId == pessoaId && Tarefas.Any(t => t.Id == n.TarefaId));

    /// <summary>Grava na conversa da tarefa uma linha automática, assinada por quem está logado (se houver).</summary>
    public Mensagem RegistrarEvento(int tarefaId, string texto)
    {
        var evento = Mensagens.Add(new Mensagem { TarefaId = tarefaId, Tipo = Mensagem.TipoEvento, Texto = texto, AutorId = UsuarioAtualId }).Entity;
        SaveChanges();
        return evento;
    }

    /// <summary>
    /// Relaciona duas tarefas e registra na conversa das duas. Falso quando já estavam relacionadas
    /// (ou é a mesma tarefa).
    /// </summary>
    public bool Relacionar(Tarefa tarefa, Tarefa outra, string complemento = "")
    {
        if (tarefa.Id == outra.Id)
        {
            return false;
        }

        var (a, b) = tarefa.Id < outra.Id ? (tarefa.Id, outra.Id) : (outra.Id, tarefa.Id);
        var agora = Relogio.Agora.ToString("yyyy-MM-dd HH:mm:ss");
        var criada = Database.ExecuteSql(
            $"insert or ignore into tarefas_relacionadas (tarefa_a_id, tarefa_b_id, created_at, updated_at) values ({a}, {b}, {agora}, {agora})") > 0;

        if (criada)
        {
            RegistrarEvento(tarefa.Id, "Relacionada à tarefa " + outra.Numero() + complemento);
            RegistrarEvento(outra.Id, "Relacionada à tarefa " + tarefa.Numero() + complemento);
        }

        return criada;
    }

    /// <summary>Desfaz a relação e registra na conversa das duas.</summary>
    public bool Desrelacionar(Tarefa tarefa, Tarefa outra)
    {
        var (a, b) = tarefa.Id < outra.Id ? (tarefa.Id, outra.Id) : (outra.Id, tarefa.Id);
        var desfeita = TarefasRelacionadas.Where(r => r.TarefaAId == a && r.TarefaBId == b).ExecuteDelete() > 0;

        if (desfeita)
        {
            RegistrarEvento(tarefa.Id, "Relação com a tarefa " + outra.Numero() + " desfeita");
            RegistrarEvento(outra.Id, "Relação com a tarefa " + tarefa.Numero() + " desfeita");
        }

        return desfeita;
    }

    /// <summary>Ids das tarefas relacionadas (nos dois sentidos, sem as excluídas).</summary>
    public List<int> IdsRelacionadas(int tarefaId) =>
        TarefasRelacionadas.Where(r => r.TarefaAId == tarefaId).Select(r => r.TarefaBId)
            .Concat(TarefasRelacionadas.Where(r => r.TarefaBId == tarefaId).Select(r => r.TarefaAId))
            .Where(id => Tarefas.Any(t => t.Id == id))
            .ToList();

    /// <summary>Preenche PapelCadastrado (ligado pelo nome do papel, entre os não excluídos).</summary>
    public void CarregarPapeis(IEnumerable<Pessoa> pessoas)
    {
        var papeis = Papeis.ToList().ToDictionary(p => p.Nome);
        foreach (var pessoa in pessoas)
        {
            pessoa.PapelCadastrado = papeis.GetValueOrDefault(pessoa.Papel);
        }
    }

    /// <summary>Nomes dos papéis que a pessoa pode dar a alguém (Pessoa.PodeAtribuir()).</summary>
    public List<string> PapeisQuePodeAtribuir(Pessoa pessoa) =>
        Papeis.ToList().Where(pessoa.PodeAtribuir).Select(p => p.Nome).ToList();

    /// <summary>Papéis em ordem alfabética.</summary>
    public List<Papel> PapeisEmOrdem() => Papeis.ToList().EmOrdemAlfabetica(p => p.Nome);

    /// <summary>
    /// As diretrizes que a pessoa pode ler: as sem time e as dos times dela; admin lê todas. Time excluído não
    /// libera ninguém. Vêm com os projetos e times (inclusive os excluídos), das mais novas para as mais antigas.
    /// </summary>
    public List<Diretriz> DiretrizesVisiveisPara(Pessoa pessoa, bool todas = false) => Diretrizes
        .IgnoreQueryFilters().Where(d => d.DeletedAt == null)
        .Where(d => todas || pessoa.Admin || !d.Times.Any() || d.Times.Any(t => t.DeletedAt == null && t.Pessoas.Any(p => p.Id == pessoa.Id)))
        .Include(d => d.Projetos).Include(d => d.Times)
        .AsSplitQuery()
        .OrderByDescending(d => d.Id)
        .ToList();

    /// <summary>
    /// O lembrete do bloco segue o bloco: criado, refeito ou excluído conforme o aviso, a hora e a repetição.
    /// Chamar depois de mexer no bloco (também ao excluir) e antes do SaveChanges.
    /// </summary>
    public void AjustarLembreteDoBloco(BlocoDoPlanner bloco)
    {
        var lembrete = bloco.Id == 0 ? null : Lembretes.FirstOrDefault(l => l.BlocoDoPlannerId == bloco.Id);
        if (bloco.DeletedAt is not null || bloco.AvisarMinutosAntes is not { } minutos || bloco.Hora is not { } hora)
        {
            if (lembrete is not null)
            {
                Excluir(lembrete);
            }
            return;
        }

        if (lembrete is null)
        {
            lembrete = new Lembrete { PessoaId = bloco.PessoaId, BlocoDoPlanner = bloco };
            Lembretes.Add(lembrete);
        }
        var quando = bloco.Data.ToDateTime(hora).AddMinutes(-minutos);
        var repetir = bloco.RepetirSemanalmente ? "semanal" : "nunca";
        if (quando != lembrete.Quando || repetir != lembrete.Repetir)
        {
            // Outra série: o que já passou conta como tocado, senão um bloco repetido de semanas atrás tocaria agora.
            lembrete.Quando = quando;
            lembrete.Repetir = repetir;
            lembrete.TocadoAte = Relogio.Agora;
            lembrete.AdiadoAte = null;
        }
        lembrete.Titulo = bloco.Titulo;
        lembrete.Conteudo = bloco.Observacao;
    }

    /// <summary>Quantos lembretes da pessoa tocam hoje ou já deviam ter tocado (o número do sino).</summary>
    public int LembretesDeHoje(int pessoaId)
    {
        var fim = Relogio.Hoje.AddDays(1).ToDateTime(TimeOnly.MinValue);
        return Lembretes.Where(l => l.PessoaId == pessoaId).ToList().Count(l => l.TocaEm() < fim);
    }

    /// <summary>Pessoas ativas em ordem alfabética (sem as solicitações pendentes).</summary>
    public List<Pessoa> PessoasAtivasEmOrdem() => Pessoas.Where(p => p.Situacao == Pessoa.Ativa).ToList().EmOrdemAlfabetica(p => p.Nome, p => p.Id);

    /// <summary>
    /// Mensagens que vieram de e-mails escritos por esta pessoa antes de ela estar no sistema (gravadas
    /// só com o remetente) passam a ser dela. Devolve quantas mudaram.
    /// </summary>
    public int AssumirMensagensDeEmail(Pessoa pessoa)
    {
        var email = pessoa.Email.Trim().ToLowerInvariant();
        if (email == "" || pessoa.Situacao != Pessoa.Ativa)
        {
            return 0;
        }

        var contido = "%<" + email + ">%";
        return Mensagens
            .Where(m => m.AutorId == null && m.Tipo == Mensagem.TipoMensagem && m.Impressao != null)
            .Where(m => m.AutorNome!.ToLower() == email || EF.Functions.Like(m.AutorNome!.ToLower(), contido))
            .ExecuteUpdate(s => s.SetProperty(m => m.AutorId, pessoa.Id));
    }

    /// <summary>A caixa que recebeu o e-mail: a já carregada ou, se não, a do banco.</summary>
    public Conexao? ConexaoDe(EmailRecebido email) => email.Conexao ?? Conexoes.Find(email.ConexaoId);

    /// <summary>
    /// Quem mandou o e-mail, se for alguém do sistema: o dono da caixa (resposta que ele mesmo enviou) ou
    /// uma pessoa ativa com aquele e-mail.
    /// </summary>
    public int? AutorIdDoEmail(EmailRecebido email)
    {
        if (string.IsNullOrWhiteSpace(email.DeEmail))
        {
            return null;
        }

        var endereco = email.DeEmail.ToLowerInvariant();
        var conexao = ConexaoDe(email);
        if (conexao is not null && (conexao.Email ?? "").ToLowerInvariant() == endereco)
        {
            return conexao.PessoaId;
        }

        return Pessoas.Where(p => p.Situacao == Pessoa.Ativa && p.Email.ToLower() == endereco).Select(p => (int?)p.Id).FirstOrDefault();
    }
}
