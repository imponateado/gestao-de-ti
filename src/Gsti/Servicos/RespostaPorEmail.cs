using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace Gsti.Servicos;

/// <summary>
/// Manda por e-mail o que foi escrito na conversa de uma tarefa que veio de e-mail: responde a todos na
/// mesma conversa, pela caixa que trouxe o último e-mail, se o dono dela ligou isso na conexão.
/// </summary>
public class RespostaPorEmail(Banco banco, Disco disco, ContasOAuth contas, RecebimentoDeEmails recebimento, ILogger<RespostaPorEmail> log)
{
    /// <summary>Falso só quando tentou e não conseguiu (fica uma linha automática na tarefa).</summary>
    public async Task<bool> Enviar(Mensagem mensagem)
    {
        var ultimo = UltimoEmail(mensagem.TarefaId);
        var conexao = ultimo?.Conexao;
        if (conexao is null || !conexao.ResponderPorEmail || !conexao.PodeUsarEmail())
        {
            return true;
        }

        var para = Destinatarios(ultimo!, conexao);
        if (para.Count == 0)
        {
            return true;
        }

        string? messageId;
        var proprio = NovoMessageId(conexao);
        try
        {
            messageId = await EnviarNaConversa(ultimo!, conexao, Mime(ultimo!, conexao, para, proprio, Corpo(mensagem)));
        }
        catch (Exception erro)
        {
            log.LogError(erro, "Não foi possível enviar a mensagem {Id} por e-mail", mensagem.Id);
            banco.RegistrarEvento(mensagem.TarefaId, "Não foi possível enviar a mensagem acima por e-mail. Responda pela sua caixa ou tente de novo.");
            return false;
        }

        // Com a impressão, a cópia que a busca vai achar nos Enviados não entra de novo na tarefa.
        mensagem.Impressao = EmailRecebido.ImpressaoDoId(messageId ?? proprio);
        banco.SaveChanges();
        return true;
    }

    /// <summary>
    /// "Avisar por e-mail" ao mover o card: responde a todos na conversa do e-mail que originou a tarefa, com a tarefa
    /// inteira (ResumoDaTarefa). Vale mesmo sem "Responder por e-mail" ligado: a pessoa pediu este envio.
    /// Devolve os destinatários, ou o motivo de não ter enviado.
    /// </summary>
    public async Task<(List<string>? Para, string? Erro)> EnviarResumo(Tarefa tarefa, string remetente)
    {
        var ultimo = UltimoEmail(tarefa.Id);
        if (ultimo?.Conexao is not { } conexao) return (null, "Esta tarefa não veio de um e-mail: use o envelope do card para escolher os destinatários.");
        if (!conexao.PodeUsarEmail()) return (null, "A caixa de e-mail desta tarefa está desconectada. Entre de novo em Configurações → Conexões.");

        var para = Destinatarios(ultimo, conexao);
        if (para.Count == 0) return (null, "Não há ninguém na conversa do e-mail para avisar.");

        var (texto, html) = ResumoDaTarefa.Montar(banco, tarefa, remetente);
        string? messageId;
        var proprio = NovoMessageId(conexao);
        try
        {
            messageId = await EnviarNaConversa(ultimo, conexao, Mime(ultimo, conexao, para, proprio, new BodyBuilder { TextBody = texto, HtmlBody = html }));
        }
        catch (Exception erro)
        {
            log.LogError(erro, "Não foi possível avisar por e-mail a tarefa {Id}", tarefa.Id);
            return (null, "Não foi possível enviar pela caixa de e-mail desta tarefa. Entre de novo em Configurações → Conexões e tente outra vez.");
        }

        // O registro na conversa leva a impressão do e-mail: a cópia que a busca vai achar nos Enviados não entra de novo.
        var evento = banco.RegistrarEvento(tarefa.Id, $"Avisado por e-mail na conversa: {string.Join(", ", para)}.");
        evento.Impressao = EmailRecebido.ImpressaoDoId(messageId ?? proprio);
        banco.SaveChanges();
        return (para, null);
    }

    /// <summary>O último e-mail da tarefa, com a caixa que o trouxe: é a conversa em que se responde.</summary>
    private EmailRecebido? UltimoEmail(int tarefaId) => banco.EmailsRecebidos.Include(e => e.Conexao).Where(e => e.TarefaId == tarefaId)
        .OrderByDescending(e => e.RecebidoEm).ThenByDescending(e => e.Id).FirstOrDefault();

    /// <summary>Todos da conversa menos a própria caixa.</summary>
    // shortcut: todos vão no Para (não separa Para de Cc), melhorar se alguém reclamar.
    private static List<string> Destinatarios(EmailRecebido ultimo, Conexao conexao)
    {
        var proprioEmail = (conexao.Email ?? "").ToLowerInvariant();
        return ultimo.Participantes().Keys.Where(e => e != proprioEmail).ToList();
    }

    /// <summary>Message-ID novo, no domínio da caixa (vale se o provedor não devolver outro).</summary>
    private static string NovoMessageId(Conexao conexao)
    {
        var proprioEmail = (conexao.Email ?? "").ToLowerInvariant();
        return Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)) + "@" + proprioEmail[(proprioEmail.IndexOf('@') + 1)..];
    }

    /// <summary>Envia o MIME pela caixa, na conversa do provedor. Devolve o Message-ID com que saiu, se o provedor souber.</summary>
    private async Task<string?> EnviarNaConversa(EmailRecebido ultimo, Conexao conexao, byte[] mime)
    {
        var token = await contas.TokenDeAcesso(conexao) ?? throw new InvalidOperationException("Acesso à conta vencido.");
        return await recebimento.Caixa(conexao).Enviar(token, mime, ultimo.ThreadId);
    }

    /// <summary>O que foi escrito na conversa, com a assinatura de quem escreveu e os anexos.</summary>
    private BodyBuilder Corpo(Mensagem mensagem)
    {
        var autor = mensagem.Autor?.Nome ?? "";

        // O remetente é sempre a caixa conectada: quem escreveu assina embaixo. Markdown e HTML seguem
        // formatados também, ao lado da versão em texto.
        var corpo = new BodyBuilder
        {
            TextBody = ((mensagem.Formato == "html" ? Texto.SemTags(mensagem.Texto) : mensagem.Texto) + "\n\n-- \n" + autor).Trim(),
        };
        if (mensagem.Html() is { } html)
        {
            corpo.HtmlBody = html + "<p>-- <br>" + WebUtility.HtmlEncode(autor) + "</p>";
        }
        foreach (var anexo in mensagem.Anexos)
        {
            corpo.Attachments.Add(anexo.Nome, disco.Ler(anexo.Caminho), ContentType.Parse(anexo.Tipo));
        }

        return corpo;
    }

    /// <summary>Resposta a todos na conversa do último e-mail: "Re: assunto", da caixa conectada, com In-Reply-To e References.</summary>
    private static byte[] Mime(EmailRecebido ultimo, Conexao conexao, List<string> para, string messageId, BodyBuilder corpo)
    {
        var assunto = ultimo.Assunto ?? "";
        var email = new MimeMessage { Subject = Regex.IsMatch(assunto, @"^\s*re\s*:", RegexOptions.IgnoreCase) ? assunto : "Re: " + assunto };
        email.From.Add(new MailboxAddress(conexao.Nome ?? "", conexao.Email ?? ""));
        email.To.AddRange(para.Select(e => MailboxAddress.Parse(e)));
        email.MessageId = messageId;
        if (!string.IsNullOrEmpty(ultimo.MessageId))
        {
            email.InReplyTo = ultimo.MessageId;
            email.References.Add(ultimo.MessageId);
        }
        email.Body = corpo.ToMessageBody();

        using var saida = new MemoryStream();
        email.WriteTo(saida);
        return saida.ToArray();
    }
}
