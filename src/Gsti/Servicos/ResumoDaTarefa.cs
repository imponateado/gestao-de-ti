using System.Globalization;
using System.Net;
using System.Text;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Servicos;

/// <summary>
/// O corpo dos e-mails que levam uma tarefa inteira (o envelope do card e o "Avisar por e-mail" ao mover): os dados da
/// tarefa, a checklist e todo o histórico (mensagens e mudanças) em ordem, em texto e em HTML.
/// </summary>
public static class ResumoDaTarefa
{
    public static (string Texto, string Html) Montar(Banco banco, Tarefa tarefa, string remetente)
    {
        string Data(DateOnly? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "—";
        var dados = new (string Nome, string Valor)[]
        {
            ("Descrição", tarefa.Descricao ?? "—"),
            ("Status", tarefa.Status + (tarefa.Atrasada() ? " (atrasada)" : "")),
            ("Responsável", tarefa.Responsavel?.Nome ?? "—"),
            ("Projeto", tarefa.Projeto?.Nome ?? "—"),
            ("Triagem", tarefa.Triagem ?? "—"),
            ("Abertura", Data(tarefa.Abertura)),
            ("Prazo", Data(tarefa.Prazo)),
            ("Tags", tarefa.Tags.Count == 0 ? "—" : string.Join(", ", tarefa.Tags)),
            ("Checklist", tarefa.ResumoDaChecklist() ?? "—"),
        };
        var historico = banco.Mensagens.Include(m => m.Autor).Where(m => m.TarefaId == tarefa.Id)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).ToList();
        string Quem(Mensagem m) => m.Autor?.Nome ?? m.AutorNome ?? "Sistema";
        string Quando(Mensagem m) => m.CreatedAt?.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) ?? "";
        var assinatura = $"Enviado por {remetente} pela Gestão de Serviços de TI.";

        var texto = new StringBuilder($"Tarefa #{tarefa.Numero()}: {tarefa.Titulo}\n\n");
        foreach (var (nome, valor) in dados) texto.Append($"{nome}: {valor}\n");
        foreach (var item in tarefa.Checklist) texto.Append($"  {(item.StartsWith(Tarefa.ItemFeito) ? "[x]" : "[ ]")} {item[Tarefa.ItemFeito.Length..]}\n");
        texto.Append("\nHistórico\n");
        foreach (var m in historico)
        {
            texto.Append($"\n{Quando(m)} · {Quem(m)}\n{(m.Formato == "html" ? Texto.SemTags(m.Texto) : m.Texto)}\n");
        }
        texto.Append($"\n-- \n{assinatura}");

        string E(string s) => WebUtility.HtmlEncode(s);
        var html = new StringBuilder($"<h2>Tarefa #{tarefa.Numero()}: {E(tarefa.Titulo)}</h2><table>");
        foreach (var (nome, valor) in dados) html.Append($"<tr><th align=\"left\">{E(nome)}</th><td>{E(valor)}</td></tr>");
        html.Append("</table>");
        if (tarefa.Checklist.Count > 0)
        {
            html.Append("<ul>");
            foreach (var item in tarefa.Checklist)
            {
                var feito = item.StartsWith(Tarefa.ItemFeito);
                html.Append($"<li>{(feito ? "<s>" : "")}{E(item[Tarefa.ItemFeito.Length..])}{(feito ? "</s> (feito)" : "")}</li>");
            }
            html.Append("</ul>");
        }
        html.Append("<h3>Histórico</h3>");
        foreach (var m in historico)
        {
            html.Append($"<p><small>{E(Quando(m))} · {E(Quem(m))}</small><br>{m.Html() ?? E(m.Texto).Replace("\n", "<br>")}</p>");
        }
        html.Append($"<p>-- <br>{E(assinatura)}</p>");
        return (texto.ToString(), html.ToString());
    }
}
