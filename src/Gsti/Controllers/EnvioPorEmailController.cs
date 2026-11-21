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
public class EnvioPorEmailController(ContasOAuth contas, RecebimentoDeEmails recebimento, RespostaPorEmail respostaPorEmail, ILogger<EnvioPorEmailController> log) : ControladorBase
{
    public const int MaximoDeDestinatarios = 10;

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

        new Validador(entrada).Campo("para", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(1000)).Validar();
        var para = entrada.Texto("para")!.Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (para.Any(e => Validador.Email(new Validador(entrada), "para", e) is not null))
        {
            throw ErroDeValidacao.Com("para", "Algum endereço não é um e-mail válido. Separe os endereços por vírgula.");
        }
        if (para.Count > MaximoDeDestinatarios)
        {
            throw ErroDeValidacao.Com("para", $"No máximo {MaximoDeDestinatarios} destinatários por envio.");
        }

        var conexao = Banco.Conexoes.Where(c => c.PessoaId == Eu.Id).ToList().FirstOrDefault(c => c.PodeUsarEmail())
            ?? throw ErroDeValidacao.Com("para", "Conecte uma conta de e-mail em Configurações → Conexões para enviar.");

        try
        {
            var token = await contas.TokenDeAcesso(conexao) ?? throw new InvalidOperationException("Acesso à conta vencido.");
            await recebimento.Caixa(conexao).Enviar(token, Mime(tarefa, conexao, para), null);
        }
        catch (Exception erro)
        {
            log.LogError(erro, "Não foi possível enviar a tarefa {Id} por e-mail", tarefa.Id);
            throw ErroDeValidacao.Com("para", "Não foi possível enviar pela sua conta de e-mail. Entre de novo em Configurações → Conexões e tente outra vez.");
        }

        var lista = string.Join(", ", para);
        Banco.RegistrarEvento(tarefa.Id, $"Enviada por e-mail para {lista}.");
        return Json(new { mensagem = $"Tarefa #{tarefa.Numero()} enviada para {lista}." }, 201);
    }

    /// <summary>Assunto "[#0012] Título"; o corpo é o ResumoDaTarefa (dados, checklist e histórico, em texto e HTML).</summary>
    private byte[] Mime(Tarefa tarefa, Conexao conexao, List<string> para)
    {
        var (texto, html) = ResumoDaTarefa.Montar(Banco, tarefa, Eu.Nome);
        var email = new MimeMessage { Subject = $"[#{tarefa.Numero()}] {tarefa.Titulo}" };
        email.From.Add(new MailboxAddress(conexao.Nome ?? "", conexao.Email ?? ""));
        email.To.AddRange(para.Select(e => MailboxAddress.Parse(e)));
        email.Body = new BodyBuilder { TextBody = texto, HtmlBody = html }.ToMessageBody();
        using var saida = new MemoryStream();
        email.WriteTo(saida);
        return saida.ToArray();
    }
}
