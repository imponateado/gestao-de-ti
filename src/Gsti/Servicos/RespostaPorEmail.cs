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
        var ultimo = banco.EmailsRecebidos.Include(e => e.Conexao).Where(e => e.TarefaId == mensagem.TarefaId)
            .OrderByDescending(e => e.RecebidoEm).ThenByDescending(e => e.Id).FirstOrDefault();
        var conexao = ultimo?.Conexao;
        if (conexao is null || !conexao.ResponderPorEmail || !conexao.PodeUsarEmail())
        {
            return true;
        }

        // shortcut: todos vão no Para (não separa Para de Cc), melhorar se alguém reclamar.
        var proprioEmail = (conexao.Email ?? "").ToLowerInvariant();
        var para = ultimo!.Participantes().Keys.Where(e => e != proprioEmail).ToList();
        if (para.Count == 0)
        {
            return true;
        }

        string? messageId;
        var proprio = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)) + "@" + proprioEmail[(proprioEmail.IndexOf('@') + 1)..];
        try
        {
            var token = await contas.TokenDeAcesso(conexao) ?? throw new InvalidOperationException("Acesso à conta vencido.");
            messageId = await recebimento.Caixa(conexao).Enviar(token, Mime(mensagem, ultimo, conexao, para, proprio), ultimo.ThreadId);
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
        var ultimo = banco.EmailsRecebidos.Include(e => e.Conexao).Where(e => e.TarefaId == tarefa.Id)
            .OrderByDescending(e => e.RecebidoEm).ThenByDescending(e => e.Id).FirstOrDefault();
        if (ultimo?.Conexao is not { } conexao) return (null, "Esta tarefa não veio de um e-mail: use o envelope do card para escolher os destinatários.");
        if (!conexao.PodeUsarEmail()) return (null, "A caixa de e-mail desta tarefa está desconectada. Entre de novo em Configurações → Conexões.");

        var proprioEmail = (conexao.Email ?? "").ToLowerInvariant();
        var para = ultimo.Participantes().Keys.Where(e => e != proprioEmail).ToList();
        if (para.Count == 0) return (null, "Não há ninguém na conversa do e-mail para avisar.");

        var (texto, html) = ResumoDaTarefa.Montar(banco, tarefa, remetente);
        var assunto = ultimo.Assunto ?? tarefa.Titulo;
        var proprio = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)) + "@" + proprioEmail[(proprioEmail.IndexOf('@') + 1)..];
        var email = new MimeMessage { Subject = Regex.IsMatch(assunto, @"^\s*re\s*:", RegexOptions.IgnoreCase) ? assunto : "Re: " + assunto, MessageId = proprio };
        email.From.Add(new MailboxAddress(conexao.Nome ?? "", conexao.Email ?? ""));
        email.To.AddRange(para.Select(e => MailboxAddress.Parse(e)));
        if (!string.IsNullOrEmpty(ultimo.MessageId))
        {
            email.InReplyTo = ultimo.MessageId;
            email.References.Add(ultimo.MessageId);
        }
        email.Body = new BodyBuilder { TextBody = texto, HtmlBody = html }.ToMessageBody();
        using var saida = new MemoryStream();
        email.WriteTo(saida);

        string? messageId;
        try
        {
            var token = await contas.TokenDeAcesso(conexao) ?? throw new InvalidOperationException("Acesso à conta vencido.");
            messageId = await recebimento.Caixa(conexao).Enviar(token, saida.ToArray(), ultimo.ThreadId);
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

    private byte[] Mime(Mensagem mensagem, EmailRecebido ultimo, Conexao conexao, List<string> para, string messageId)
    {
        var assunto = ultimo.Assunto ?? "";
        var autor = mensagem.Autor?.Nome ?? "";
        var email = new MimeMessage { Subject = Regex.IsMatch(assunto, @"^\s*re\s*:", RegexOptions.IgnoreCase) ? assunto : "Re: " + assunto };
        email.From.Add(new MailboxAddress(conexao.Nome ?? "", conexao.Email ?? ""));
        email.To.AddRange(para.Select(e => MailboxAddress.Parse(e)));
        email.MessageId = messageId;
        if (!string.IsNullOrEmpty(ultimo.MessageId))
        {
            email.InReplyTo = ultimo.MessageId;
            email.References.Add(ultimo.MessageId);
        }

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
        email.Body = corpo.ToMessageBody();

        using var saida = new MemoryStream();
        email.WriteTo(saida);
        return saida.ToArray();
    }
}
