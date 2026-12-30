using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Gsti.Controllers;

/// <summary>Chat interno de uma tarefa. Responde em JSON: é consumido pelo public/js/chat.js.</summary>
public class MensagemController(Disco disco, RespostaPorEmail respostaPorEmail) : ControladorBase
{
    [HttpGet("/tarefas/{id:int}/mensagens"), Pode("tarefas.ver")]
    public IActionResult Index(int id)
    {
        if (TarefaAcessivel(id, out var falha) is not { } tarefa)
        {
            return falha!;
        }

        return Json(Conversa(tarefa.Id).Select(Formatar).ToList());
    }

    /// <summary>A tarefa com todos os campos do modal e a conversa inteira em JSON, um item por mensagem, para guardar ou levar a outro lugar. Anexos só pelo nome.</summary>
    [HttpGet("/tarefas/{id:int}/mensagens/exportar"), Pode("tarefas.ver")]
    public IActionResult Exportar(int id)
    {
        if (TarefaAcessivel(id, out var falha) is not { } tarefa)
        {
            return falha!;
        }

        foreach (var ligacao in new[] { "Responsavel", "Criador", "Projeto", "Sprint" })
        {
            Banco.Entry(tarefa).Reference(ligacao).Load();
        }
        // Só as relacionadas que a pessoa enxerga, como no modal.
        var relacionadas = Banco.IdsRelacionadas(tarefa.Id);

        var mensagens = Conversa(tarefa.Id).Select(m =>
        {
            var dados = Formatar(m);
            return new Dictionary<string, object?>
            {
                ["tipo"] = dados["tipo"], ["quando"] = dados["quando"], ["autor"] = dados["autor"], ["texto"] = dados["texto"],
                ["formato"] = m.Formato, ["anexos"] = m.Anexos.Select(a => a.Nome).ToList(),
            };
        }).ToList();

        Response.Headers[HeaderNames.ContentDisposition] = $"attachment; filename=\"tarefa-{tarefa.Numero()}.json\"";
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            // Campo novo na tarefa entra aqui também.
            ["tarefa"] = new Dictionary<string, object?>
            {
                ["numero"] = tarefa.Numero(),
                ["titulo"] = tarefa.Titulo,
                ["descricao"] = tarefa.Descricao,
                ["status"] = tarefa.Status,
                ["triagem"] = tarefa.Triagem,
                ["responsavel"] = tarefa.Responsavel?.Nome,
                ["criador"] = tarefa.Criador?.Nome,
                ["projeto"] = tarefa.Projeto?.Nome,
                ["quadro"] = Banco.Quadros.Where(q => q.Id == tarefa.QuadroId).Select(q => q.Nome).FirstOrDefault(),
                ["coluna"] = Banco.Colunas.Where(c => c.Id == tarefa.ColunaId).Select(c => c.Titulo).FirstOrDefault(),
                ["sprint"] = tarefa.Sprint?.Nome,
                ["abertura"] = Texto.Data(tarefa.Abertura),
                ["prazo"] = Texto.Data(tarefa.Prazo),
                ["atrasada"] = tarefa.Atrasada(),
                ["tags"] = tarefa.Tags,
                ["checklist"] = tarefa.Checklist,
                ["relacionadas"] = Banco.TarefasVisiveisPara(Eu).Where(t => relacionadas.Contains(t.Id)).OrderBy(t => t.Id).ToList()
                    .Select(t => new Dictionary<string, object?> { ["numero"] = t.Numero(), ["titulo"] = t.Titulo, ["status"] = t.Status }).ToList(),
                ["criada_em"] = Momento(tarefa.CreatedAt),
                ["atualizada_em"] = Momento(tarefa.UpdatedAt),
            },
            ["exportada_em"] = Momento(Relogio.Agora),
            ["mensagens"] = mensagens,
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return Content(json, "application/json; charset=utf-8");
    }

    [HttpPost("/tarefas/{id:int}/mensagens"), Pode("tarefas.comentar")]
    public async Task<IActionResult> Salvar(int id)
    {
        if (TarefaAcessivel(id, out var falha) is not { } tarefa)
        {
            return falha!;
        }

        // Vale mensagem só com texto, só com anexos ou com os dois.
        var entrada = await LerEntrada();
        var arquivos = Arquivos(entrada);
        var validador = new Validador(entrada)
            .Campo("texto", Validador.ObrigatorioSemArquivos("anexos"), Validador.ComoTexto, Validador.Max(MaximoDoTexto));
        ValidarAnexos(validador, arquivos);
        validador.Validar();

        Mensagem mensagem;
        await using (var transacao = await Banco.Database.BeginTransactionAsync())
        {
            mensagem = await Gravar(Banco, disco, tarefa.Id, Eu, entrada.Texto("texto") ?? "", arquivos);
            await transacao.CommitAsync();
        }

        mensagem.Autor = Eu;
        var enviou = await respostaPorEmail.Enviar(mensagem);

        // Relacionar muda a tarefa: a menção só relaciona para quem pode editar tarefas.
        var mencionadas = Eu.TemPermissao("tarefas.editar") ? RelacionarMencionadas(Banco, Eu, tarefa, entrada.Texto("texto") ?? "") : [];

        // "relacionadas": tarefas que passaram a ser relacionadas por esta mensagem, para a tela atualizar o
        // campo; "recarregar": a conversa ganhou linhas automáticas (relação, falha no envio por e-mail).
        var resposta = Formatar(mensagem);
        resposta["relacionadas"] = mencionadas;
        resposta["recarregar"] = mencionadas.Count > 0 || !enviou;
        return Json(resposta, StatusCodes.Status201Created);
    }

    public const int MaximoDoTexto = 2000;

    public static List<IFormFile> Arquivos(Entrada entrada) => entrada.Arquivos.GetFiles("anexos").Concat(entrada.Arquivos.GetFiles("anexos[]")).ToList();

    public static void ValidarAnexos(Validador validador, List<IFormFile> arquivos)
    {
        if (arquivos.Count > Anexo.MaximoPorMensagem)
        {
            validador.Falhar("anexos", $"O campo anexos não pode ter mais de {Anexo.MaximoPorMensagem} itens.");
        }
        for (var i = 0; i < arquivos.Count; i++)
        {
            if (arquivos[i].Length / 1024d > Anexo.LimiteEmKb())
            {
                validador.Falhar($"anexos.{i}", $"O arquivo não pode ter mais de {Anexo.LimiteEmKb()} KB.");
            }
        }
    }

    /// <summary>Grava a mensagem com os anexos e notifica as pessoas marcadas; a transação é de quem chama.</summary>
    public static async Task<Mensagem> Gravar(Banco banco, Disco disco, int tarefaId, Pessoa autor, string texto, List<IFormFile> arquivos)
    {
        var mensagem = new Mensagem
        {
            TarefaId = tarefaId,
            Tipo = Mensagem.TipoMensagem,
            Texto = texto,
            Formato = autor.FormatoDeTexto(),
            // O autor é sempre quem está logado, nunca um valor vindo do formulário.
            AutorId = autor.Id,
        };
        foreach (var arquivo in arquivos)
        {
            // No disco o arquivo ganha um nome sorteado e sem extensão: o nome original nunca vira caminho.
            var caminho = Anexo.PastaDaTarefa(tarefaId) + "/" + Texto.Aleatorio(40);
            await using var conteudo = new MemoryStream();
            await arquivo.CopyToAsync(conteudo);
            disco.Gravar(caminho, conteudo.ToArray());
            mensagem.Anexos.Add(new Anexo
            {
                Nome = Texto.Limitar(arquivo.FileName, 200, ""),
                Caminho = caminho,
                Tipo = TipoDeArquivo.Detectar(conteudo.ToArray()),
                Tamanho = arquivo.Length,
            });
        }
        banco.Mensagens.Add(mensagem);
        banco.SaveChanges();
        banco.NotificarMarcadas(mensagem);
        return mensagem;
    }

    /// <summary>
    /// Escrever "#0012" (ou "#12") relaciona esta tarefa à de número 12, se ela existir e a pessoa puder vê-la
    /// (senão a resposta revelaria o título de uma tarefa alheia).
    /// </summary>
    public static List<object> RelacionarMencionadas(Banco banco, Pessoa eu, Tarefa tarefa, string texto)
    {
        var ids = Regex.Matches(texto, @"(?<![\w&#])#(\d{1,9})\b")
            .Select(m => int.Parse(m.Groups[1].Value)).Distinct().Where(i => i != tarefa.Id).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var novas = new List<object>();
        foreach (var outra in banco.TarefasVisiveisPara(eu).Where(t => ids.Contains(t.Id)).OrderBy(t => t.Id).ToList())
        {
            if (banco.Relacionar(tarefa, outra, " (mencionada na conversa)"))
            {
                novas.Add(new Dictionary<string, object> { ["id"] = outra.Id, ["titulo"] = outra.Titulo });
            }
        }

        return novas;
    }

    /// <summary>A tarefa (404 se não existe) e só se a pessoa a enxerga (403): o Gate "acessar-tarefa".</summary>
    private Tarefa? TarefaAcessivel(int id, out IActionResult? falha)
    {
        var tarefa = Banco.Tarefas.FirstOrDefault(t => t.Id == id);
        falha = tarefa is null ? NotFound() : !Banco.TarefaVisivelPara(tarefa, Eu) ? Proibido() : null;
        return falha is null ? tarefa : null;
    }

    /// <summary>As mensagens em ordem, com os anexos e o autor (mesmo excluído: continua assinando).</summary>
    private List<Mensagem> Conversa(int tarefaId) => Banco.Mensagens.IgnoreQueryFilters()
        .Where(m => m.TarefaId == tarefaId)
        .Include(m => m.Autor).Include(m => m.Anexos.OrderBy(a => a.Id))
        .OrderBy(m => m.Id)
        .AsSplitQuery()
        .ToList();

    private static string? Momento(DateTime? quando) => quando?.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private Dictionary<string, object?> Formatar(Mensagem mensagem) => new()
    {
        ["id"] = mensagem.Id,
        ["tipo"] = mensagem.Tipo,
        ["texto"] = mensagem.Texto,
        // Markdown e HTML já chegam higienizados; null = texto puro, que a tela mostra como texto.
        ["html"] = mensagem.Html(),
        ["autor_id"] = mensagem.AutorId,
        // Quem escreveu: a pessoa cadastrada ou, em e-mail importado, o nome do remetente.
        ["autor"] = mensagem.Autor?.Nome ?? mensagem.AutorNome,
        ["autor_avatar"] = mensagem.Autor?.AvatarUrl(),
        ["quando"] = Momento(mensagem.CreatedAt),
        ["anexos"] = mensagem.Anexos.Select(a => new Dictionary<string, object?>
        {
            ["id"] = a.Id, ["nome"] = a.Nome, ["tamanho"] = Texto.Tamanho(a.Tamanho), ["imagem"] = a.EhImagem(),
            ["url"] = $"{HttpContext.EnderecoBase()}/anexos/{a.Id}",
        }).ToList(),
    };
}

/// <summary>Entrega um anexo da conversa. Exige login: os arquivos não ficam em pasta pública.</summary>
public class AnexoController(Disco disco) : ControladorBase
{
    [HttpGet("/anexos/{id:int}"), Pode("tarefas.ver")]
    public IActionResult Mostrar(int id)
    {
        var anexo = Banco.Anexos.Include(a => a.Mensagem).AcharOu404(id);

        // Só quem enxerga a tarefa baixa os anexos dela (com as excluídas: a tarefa excluída guarda os anexos).
        var tarefa = Banco.Tarefas.IgnoreQueryFilters().FirstOrDefault(t => t.Id == anexo.Mensagem!.TarefaId);
        if (tarefa is null || !Banco.TarefaVisivelPara(tarefa, Eu))
        {
            return Proibido();
        }
        if (!disco.Existe(anexo.Caminho))
        {
            return NotFound();
        }

        // Só imagens comuns abrem dentro do navegador; todo o resto é baixado, para que um arquivo enviado
        // por alguém (HTML, SVG...) nunca rode como página do sistema.
        var disposicao = new ContentDispositionHeaderValue(anexo.EhImagem() ? "inline" : "attachment");
        disposicao.SetHttpFileName(anexo.Nome);
        Response.Headers[HeaderNames.ContentDisposition] = disposicao.ToString();
        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        return PhysicalFile(disco.Caminho(anexo.Caminho), anexo.EhImagem() ? anexo.Tipo : "application/octet-stream");
    }
}
