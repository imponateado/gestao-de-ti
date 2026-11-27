using System.Net;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace Gsti.Controllers;

/// <summary>
/// "Enviar por e-mail" no card do Kanban: um envio é um recurso da tarefa (POST /tarefas/{id}/envios). Manda os dados
/// da tarefa e todo o histórico (mensagens e mudanças) para os endereços escolhidos, pela caixa que a pessoa conectou
/// em Configurações → Conexões, e registra o envio na conversa. Responde em JSON (consumido pelo app.js).
/// </summary>
public class EnvioPorEmailController(Disco disco, ContasOAuth contas, RecebimentoDeEmails recebimento, RespostaPorEmail respostaPorEmail, ILogger<EnvioPorEmailController> log) : ControladorBase
{
    public const int MaximoDeDestinatarios = 10;
    /// <summary>Soma dos anexos da tarefa que vão junto (o Gmail recusa acima de 25 MB, já contando a codificação).</summary>
    public const int MaximoDeAnexosEmMb = 18;

    [HttpPost("/tarefas/{id:int}/envios"), Pode("emails.usar")]
    public async Task<IActionResult> Salvar(int id)
    {
        var tarefa = Banco.Tarefas.Include(t => t.Responsavel).Include(t => t.Projeto).Include(t => t.Triagem).FirstOrDefault(t => t.Id == id);
        if (tarefa is null) return NotFound();
        if (!Banco.TarefaVisivelPara(tarefa, Eu)) return Proibido();

        var entrada = await LerEntrada();
        // "Avisar por e-mail" ao mover o card: responde na conversa do e-mail de origem, para as pessoas dela.
        if (entrada.Booleano("na_conversa"))
        {
            var (destinatarios, falha) = await respostaPorEmail.EnviarResumo(tarefa, Eu.Nome);
            if (falha is not null) throw ErroDeValidacao.Com("na_conversa", falha);
            return Json(new { mensagem = $"Tarefa #{tarefa.Numero()} avisada por e-mail na conversa: {string.Join(", ", destinatarios!)}." }, 201);
        }

        new Validador(entrada)
            .Campo("para", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(1000))
            .Campo("cc", Validador.ComoTexto, Validador.Max(1000))
            .Campo("cco", Validador.ComoTexto, Validador.Max(1000))
            .Campo("assunto", Validador.ComoTexto, Validador.Max(250))
            .Campo("mensagem", Validador.ComoTexto, Validador.Max(EmailRecebido.MaximoDeTexto))
            .Validar();
        var (para, cc, cco) = (Enderecos(entrada, "para"), Enderecos(entrada, "cc"), Enderecos(entrada, "cco"));
        if (para.Count + cc.Count + cco.Count > MaximoDeDestinatarios)
        {
            throw ErroDeValidacao.Com("para", $"No máximo {MaximoDeDestinatarios} destinatários por envio (Para, Cc e Cco juntos).");
        }

        var anexos = entrada.Booleano("incluir_anexos") ? Banco.Anexos.Where(a => a.Mensagem!.TarefaId == tarefa.Id).OrderBy(a => a.Id).ToList() : [];
        if (anexos.Sum(a => a.Tamanho) > MaximoDeAnexosEmMb * 1024L * 1024)
        {
            throw ErroDeValidacao.Com("incluir_anexos", $"Os anexos da tarefa passam de {MaximoDeAnexosEmMb} MB juntos; envie sem eles.");
        }

        var conexao = Banco.Conexoes.Where(c => c.PessoaId == Eu.Id).ToList().FirstOrDefault(c => c.PodeUsarEmail())
            ?? throw ErroDeValidacao.Com("para", "Conecte uma conta de e-mail em Configurações → Conexões para enviar.");

        string messageId;
        try
        {
            var token = await contas.TokenDeAcesso(conexao) ?? throw new InvalidOperationException("Acesso à conta vencido.");
            var mime = Mime(tarefa, conexao, para, cc, cco, entrada.Texto("assunto"), entrada.Texto("mensagem"), anexos);
            // O provedor pode trocar o Message-ID; vale o que ele devolver.
            messageId = await recebimento.Caixa(conexao).Enviar(token, mime.Bruto, null) ?? mime.MessageId;
        }
        catch (Exception erro)
        {
            log.LogError(erro, "Não foi possível enviar a tarefa {Id} por e-mail", tarefa.Id);
            throw ErroDeValidacao.Com("para", "Não foi possível enviar pela sua conta de e-mail. Entre de novo em Configurações → Conexões e tente outra vez.");
        }

        var lista = string.Join(", ", para.Concat(cc).Concat(cco));
        // A impressão do Message-ID enviado: a resposta (References) cai nesta tarefa, como as do e-mail que abriu a tarefa.
        var evento = Banco.RegistrarEvento(tarefa.Id, $"Enviada por e-mail para {lista}" + (anexos.Count > 0 ? $", com {anexos.Count} anexo(s)." : "."));
        evento.Impressao = EmailRecebido.ImpressaoDoId(messageId);
        Banco.SaveChanges();
        return Json(new { mensagem = $"Tarefa #{tarefa.Numero()} enviada para {lista}." }, 201);
    }

    /// <summary>Os endereços de um campo (separados por vírgula, ponto e vírgula, espaço ou linha), sem repetir.</summary>
    private static List<string> Enderecos(Entrada entrada, string campo)
    {
        var lista = (entrada.Texto(campo) ?? "").Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (lista.Any(e => Validador.Email(new Validador(entrada), campo, e) is not null))
        {
            throw ErroDeValidacao.Com(campo, "Algum endereço não é um e-mail válido. Separe os endereços por vírgula.");
        }
        return lista;
    }

    /// <summary>{{card.titulo}}, {{card.numero}}, {{card.coluna}} (o status) e {{card.descricao}} (a primeira mensagem da conversa).</summary>
    public static string Preencher(string texto, Tarefa tarefa, string? descricao) => texto
        .Replace("{{card.titulo}}", tarefa.Titulo).Replace("{{card.numero}}", tarefa.Numero())
        .Replace("{{card.coluna}}", tarefa.Status).Replace("{{card.descricao}}", descricao ?? "");

    /// <summary>Assunto "[#0012] Título" (ou o digitado); a mensagem digitada vem antes do ResumoDaTarefa (dados, checklist e histórico).</summary>
    private (byte[] Bruto, string MessageId) Mime(Tarefa tarefa, Conexao conexao, List<string> para, List<string> cc, List<string> cco,
        string? assunto, string? mensagem, List<Anexo> anexos)
    {
        var descricao = Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id && m.Tipo == Mensagem.TipoMensagem).OrderBy(m => m.Id).Select(m => m.Texto).FirstOrDefault();
        var (texto, html) = ResumoDaTarefa.Montar(Banco, tarefa, Eu.Nome);
        var email = new MimeMessage { Subject = Preencher(assunto ?? $"[#{tarefa.Numero()}] {tarefa.Titulo}", tarefa, descricao) };
        email.From.Add(new MailboxAddress(conexao.Nome ?? "", conexao.Email ?? ""));
        email.To.AddRange(para.Select(e => MailboxAddress.Parse(e)));
        email.Cc.AddRange(cc.Select(e => MailboxAddress.Parse(e)));
        email.Bcc.AddRange(cco.Select(e => MailboxAddress.Parse(e)));
        var corpo = new BodyBuilder { TextBody = texto, HtmlBody = html };
        if (mensagem is not null)
        {
            var digitado = Preencher(mensagem, tarefa, descricao);
            corpo.TextBody = digitado + "\n\n" + texto;
            corpo.HtmlBody = $"<p>{WebUtility.HtmlEncode(digitado).Replace("\n", "<br>")}</p><hr>" + html;
        }
        foreach (var anexo in anexos.Where(a => disco.Existe(a.Caminho)))
        {
            corpo.Attachments.Add(anexo.Nome, disco.Ler(anexo.Caminho));
        }
        email.Body = corpo.ToMessageBody();
        using var saida = new MemoryStream();
        email.WriteTo(saida);
        return (saida.ToArray(), email.MessageId);
    }
}
