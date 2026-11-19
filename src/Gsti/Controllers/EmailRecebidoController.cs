using System.Globalization;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Aba E-mails: os e-mails trazidos das caixas conectadas esperando revisão. Aprovar cria a tarefa com os
/// campos revisados no modal; reprovar deixa a conversa de fora. Cada pessoa vê só os das próprias contas.
/// </summary>
[Pode("emails.usar")]
public class EmailRecebidoController(LeitorDeEml leitor, RecebimentoDeEmails recebimento) : ControladorBase
{
    public record MensagemDaConversa(string Autor, int? AutorId, string? AutorAvatar, List<string> Anexos, string? Quando, string Texto);

    public record Conversa(
        EmailRecebido Email, string Situacao, string Assunto, List<string> Participantes, int Quantidade,
        DateTime? Ultima, Tarefa? Tarefa, string Conta, string Titulo, List<MensagemDaConversa> Mensagens);

    public record Tela(List<Conversa> Conversas, int TotalDeEmails, List<Conexao> Conexoes, List<Pessoa> Pessoas,
        List<Projeto> Projetos, List<Triagem> Triagens, List<SprintController.Linha> Sprints);

    [HttpGet("/emails")]
    public IActionResult Index()
    {
        var conexoes = Banco.Conexoes.Where(c => c.PessoaId == Eu.Id).ToList();
        var ids = conexoes.Select(c => c.Id).ToList();
        var pessoas = Banco.PessoasAtivasEmOrdem();
        var emails = Banco.EmailsRecebidos.Where(e => ids.Contains(e.ConexaoId)).Include(e => e.Conexao).Include(e => e.Tarefa).ToList();

        return View(new Tela(Conversas(emails, pessoas.ToDictionary(p => p.Id)), emails.Count, conexoes, pessoas,
            Banco.Projetos.ToList().EmOrdemAlfabetica(p => p.Nome), Banco.Triagens.ToList().EmOrdemAlfabetica(t => t.Titulo),
            SprintController.DaMaisRecente(Banco)));
    }

    /// <summary>Aprovar: cria a tarefa com os campos revisados no modal e a conversa do e-mail. Pede também tarefas.criar.</summary>
    [HttpPut("/emails/{id:int}"), Pode("tarefas.criar")]
    public async Task<IActionResult> Aprovar(int id)
    {
        if (EmailDoDono(id, out var falha) is not { } email)
        {
            return falha!;
        }
        if (email.Situacao != EmailRecebido.Pendente)
        {
            return Voltar("/emails", "Esse e-mail já foi revisado.");
        }

        var entrada = await LerEntrada();
        TarefaController.ValidarCampos(Banco, entrada);
        var tarefa = await recebimento.Aprovar(email, t => TarefaController.PreencherCampos(t, entrada));
        return Voltar("/emails", $"Tarefa {tarefa.Numero()} criada a partir do e-mail.");
    }

    [HttpPost("/emails/{id:int}/reprovar")]
    public IActionResult Reprovar(int id)
    {
        if (EmailDoDono(id, out var falha) is not { } email)
        {
            return falha!;
        }
        if (email.Situacao != EmailRecebido.Pendente)
        {
            return Voltar("/emails", "Esse e-mail já foi revisado.");
        }

        recebimento.Reprovar(email);
        return Voltar("/emails", "Conversa reprovada. As próximas mensagens dela também ficam de fora.");
    }

    [HttpPost("/emails/{id:int}/restaurar")]
    public IActionResult Restaurar(int id)
    {
        if (EmailDoDono(id, out var falha) is not { } email)
        {
            return falha!;
        }
        if (email.Situacao != EmailRecebido.Reprovado)
        {
            return Voltar("/emails", "Só um e-mail reprovado pode voltar para a revisão.");
        }

        recebimento.Restaurar(email);
        return Voltar("/emails", "A conversa voltou para a revisão.");
    }

    /// <summary>"Buscar agora": lê as caixas de quem está logado sem esperar a busca automática.</summary>
    [HttpPost("/emails/buscar"), EnableRateLimiting("6-por-minuto")]
    public async Task<IActionResult> Buscar()
    {
        var conexoes = Banco.Conexoes.Where(c => c.PessoaId == Eu.Id).ToList().Where(c => c.BuscaEmails()).ToList();
        if (conexoes.Count == 0)
        {
            return Voltar("/emails", "Nenhuma conta busca e-mails ainda: conecte uma e escolha a pasta em Configurações → Conexões.");
        }

        var novos = 0;
        var erros = new List<string>();
        foreach (var conexao in conexoes)
        {
            novos += await recebimento.Buscar(conexao);
            if (conexao.ErroDeBusca is not null)
            {
                erros.Add(conexao.ErroDeBusca);
            }
        }

        var aviso = novos switch { 0 => "Nenhum e-mail novo.", 1 => "1 e-mail novo.", _ => $"{novos} e-mails novos." };
        return Voltar("/emails", string.Join(' ', [aviso, .. erros]));
    }

    /// <summary>
    /// Agrupa os e-mails em conversas (a conversa do provedor, dentro da mesma caixa): uma linha por
    /// conversa, e aprovar cria uma tarefa com ela inteira.
    /// </summary>
    private List<Conversa> Conversas(List<EmailRecebido> emails, Dictionary<int, Pessoa> pessoas)
    {
        return emails
            .GroupBy(e => e.ThreadId is not null and not "" ? $"{e.ConexaoId}|{e.ThreadId}" : $"email-{e.Id}")
            .Select(grupo =>
            {
                var lista = grupo.OrderBy(e => e.RecebidoEm ?? DateTime.MaxValue).ThenBy(e => e.Id).ToList();
                var pendentes = lista.Where(e => e.Situacao == EmailRecebido.Pendente).ToList();
                var situacao = pendentes.Count > 0 ? EmailRecebido.Pendente
                    : lista.Any(e => e.Situacao == EmailRecebido.Aprovado) ? EmailRecebido.Aprovado
                    : lista.Any(e => e.Situacao == EmailRecebido.Adicionado) ? EmailRecebido.Adicionado
                    : EmailRecebido.Reprovado;

                // Quem escreveu: a pessoa do sistema (pelo e-mail) ou, se não for ninguém daqui, o remetente.
                Pessoa? PessoaDo(EmailRecebido email) => pessoas.GetValueOrDefault(Banco.AutorIdDoEmail(email) ?? 0);
                string AutorDo(EmailRecebido email) => PessoaDo(email)?.Nome ?? (string.IsNullOrEmpty(email.De) ? "Remetente desconhecido" : email.De);
                var primeiro = pendentes.FirstOrDefault() ?? lista[0];

                return new Conversa(
                    // Aprovar, reprovar e restaurar agem sobre a conversa a partir deste e-mail.
                    Email: situacao == EmailRecebido.Reprovado ? lista.First(e => e.Situacao == EmailRecebido.Reprovado) : primeiro,
                    Situacao: situacao,
                    Assunto: string.IsNullOrEmpty(lista[0].Assunto) ? "(sem assunto)" : lista[0].Assunto!,
                    Participantes: lista.Select(AutorDo).Distinct().ToList(),
                    Quantidade: lista.Count,
                    Ultima: lista.Max(e => e.RecebidoEm),
                    Tarefa: lista.FirstOrDefault(e => e.TarefaId is not null)?.Tarefa,
                    Conta: Conexao.Provedores[primeiro.Conexao!.Provedor],
                    Titulo: primeiro.TituloSugerido(),
                    // O que entra na tarefa ao aprovar: o primeiro e-mail inteiro e, das respostas, só o texto novo.
                    Mensagens: pendentes.Select((email, posicao) =>
                    {
                        var texto = (posicao == 0 ? email.Corpo : leitor.TextoNovo(email.Corpo)).Trim();
                        return new MensagemDaConversa(
                            AutorDo(email),
                            // Como no chat das tarefas: as mensagens de quem está logado aparecem como "minhas".
                            PessoaDo(email)?.Id,
                            PessoaDo(email)?.AvatarUrl(),
                            (email.Anexos ?? []).Distinct().ToList(),
                            email.RecebidoEm?.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                            Texto.Limitar(texto == "" ? "(e-mail sem texto)" : texto, EmailRecebido.MaximoDeTexto - 3));
                    }).ToList());
            })
            .OrderByDescending(c => c.Ultima ?? DateTime.MinValue)
            .ToList();
    }

    private EmailRecebido? EmailDoDono(int id, out IActionResult? falha)
    {
        var email = Banco.EmailsRecebidos.Include(e => e.Conexao).FirstOrDefault(e => e.Id == id);
        falha = email is null ? NotFound() : email.Conexao!.PessoaId != Eu.Id ? Proibido() : null;
        return falha is null ? email : null;
    }
}
