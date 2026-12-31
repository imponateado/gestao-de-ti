using System.Globalization;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

public class TarefaController : ControladorBase
{
    public record Tela(List<Tarefa> Tarefas, List<Pessoa> Pessoas, List<Projeto> Projetos, List<Quadro> Quadros, List<SprintController.Linha> Sprints, List<Diretriz> Diretrizes,
        Dictionary<string, Pessoa> Apelidos);

    /// <summary>As tarefas e o que o modal da tarefa (Tarefa/_Modal) precisa para os campos. Também usado pelo quadro.</summary>
    public static Tela MontarTela(Banco banco, Pessoa eu, List<Tarefa> tarefas) => new(
        tarefas,
        banco.PessoasAtivasEmOrdem(),
        banco.Projetos.ToList().EmOrdemAlfabetica(p => p.Nome),
        // Por id: o primeiro de cada projeto é o mesmo que o Banco usa quando não vem quadro.
        banco.Quadros.OrderBy(q => q.Id).ToList(),
        SprintController.DaMaisRecente(banco),
        // De todos os projetos: o chat.js mostra as da tarefa aberta.
        banco.DiretrizesVisiveisPara(eu),
        // Para o autocompletar do @apelido na conversa (chat.js): os mesmos que marcam de verdade.
        banco.PessoasPorApelido());

    /// <summary>
    /// Os campos da tarefa para o data-editar do botão que abre o modal. relacionadas: só as que a pessoa
    /// enxerga (as outras ficam fora do formulário e não são tocadas ao salvar).
    /// </summary>
    public static Dictionary<string, object?> ParaEditar(Tarefa tarefa, ISet<int> visiveis, Pessoa eu) => new()
    {
        ["id"] = tarefa.Id,
        ["titulo"] = tarefa.Titulo,
        ["descricao"] = tarefa.Descricao ?? "",
        ["criador"] = tarefa.Criador?.Nome ?? "—",
        ["status"] = tarefa.Status,
        ["responsavel_id"] = tarefa.ResponsavelId,
        ["projeto_id"] = tarefa.ProjetoId,
        ["quadro_id"] = tarefa.QuadroId,
        ["coluna_id"] = tarefa.ColunaId,
        ["triagem"] = tarefa.Triagem,
        ["sprint_id"] = tarefa.SprintId,
        ["abertura"] = Texto.Data(tarefa.Abertura),
        ["prazo"] = Texto.Data(tarefa.Prazo),
        ["atrasada"] = tarefa.Atrasada(),
        ["relacionadas"] = tarefa.Relacionadas().Select(r => r.Id).Where(visiveis.Contains).ToList(),
        ["tags"] = string.Join(", ", tarefa.Tags),
        ["checklist"] = tarefa.Checklist,
        ["pode_excluir"] = eu.PodeExcluir(tarefa),
    };

    /// <summary>Para onde voltar depois de salvar ou excluir: a tela de onde o modal foi aberto (_voltar, só endereço local), senão o Kanban.</summary>
    private string Destino(Entrada entrada) => entrada.Texto("_voltar") is { } voltar && Url.IsLocalUrl(voltar) ? voltar : "/kanban";

    [HttpPost("/tarefas"), Pode("tarefas.criar")]
    public async Task<IActionResult> Salvar()
    {
        var entrada = await LerEntrada();
        ValidarCampos(Banco, entrada);
        ValidarColuna(entrada, null);
        var relacionadas = RelacionadasDoFormulario(entrada);

        using var transacao = Banco.Database.BeginTransaction();
        // A abertura e o criador são definidos na criação e nunca vêm do formulário.
        var tarefa = new Tarefa { Abertura = Relogio.Hoje, CriadorId = Eu.Id };
        PreencherCampos(tarefa, entrada);
        Banco.Tarefas.Add(tarefa);
        Banco.SaveChanges();
        Banco.RegistrarEvento(tarefa.Id, "Tarefa aberta.");
        SincronizarRelacionadas(tarefa, relacionadas ?? []);
        transacao.Commit();

        return Voltar($"{Destino(entrada)}#editar-{tarefa.Id}", "Tarefa criada.");
    }

    [HttpPut("/tarefas/{id:int}"), Pode("tarefas.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        var tarefa = Banco.Tarefas.AcharOu404(id);
        if (!Banco.TarefaVisivelPara(tarefa, Eu))
        {
            return Proibido();
        }

        var (tituloAntes, descricaoAntes, statusAntes, prazoAntes, triagemAntes) = (tarefa.Titulo, tarefa.Descricao, tarefa.Status, tarefa.Prazo, tarefa.Triagem);
        var (tagsAntes, checklistAntes) = (string.Join(", ", tarefa.Tags), tarefa.Checklist);
        var (responsavelAntes, projetoAntes, quadroAntes, sprintAntes) = (tarefa.ResponsavelId, tarefa.ProjetoId, tarefa.QuadroId, tarefa.SprintId);
        // Com os excluídos: se o responsável, o projeto ou a sprint foram excluídos, o registro
        // de alteração ainda mostra de onde a tarefa saiu.
        string? NomeDaPessoa(int? id) => Banco.Pessoas.IgnoreQueryFilters().Where(p => p.Id == id).Select(p => p.Nome).FirstOrDefault();
        string? NomeDoProjeto(int? id) => Banco.Projetos.IgnoreQueryFilters().Where(p => p.Id == id).Select(p => p.Nome).FirstOrDefault();
        string? NomeDoQuadro(int? id) => Banco.Quadros.IgnoreQueryFilters().Where(q => q.Id == id).Select(q => q.Nome).FirstOrDefault();
        string? NomeDaSprint(int? id) => Banco.Sprints.IgnoreQueryFilters().Where(s => s.Id == id).Select(s => s.Nome).FirstOrDefault();

        // Corpo JSON = edição parcial (o quadro, a matriz): só as chaves que vieram mudam. O formulário manda tudo.
        var parcial = Request.HasJsonContentType();
        var entrada = await LerEntrada();
        ValidarCampos(Banco, entrada, parcial);
        ValidarColuna(entrada, tarefa.ProjetoId);
        var relacionadas = RelacionadasDoFormulario(entrada);
        PreencherCampos(tarefa, entrada, parcial);
        Banco.SaveChanges();
        if (relacionadas is not null)
        {
            SincronizarRelacionadas(tarefa, relacionadas);
        }

        // Uma linha automática por campo alterado (mantenha ao criar campos novos).
        if (tarefa.Titulo != tituloAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Título: «{tituloAntes}» → «{tarefa.Titulo}»");
        }
        if (tarefa.Descricao != descricaoAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, "Descrição alterada.");
        }
        if (tarefa.Status != statusAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, Mensagem.EventoDeStatus(statusAntes, tarefa.Status));
        }
        if (tarefa.ResponsavelId != responsavelAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Responsável: {NomeDaPessoa(responsavelAntes) ?? "ninguém"} → {NomeDaPessoa(tarefa.ResponsavelId) ?? "ninguém"}");
        }
        if (tarefa.SprintId != sprintAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Sprint: {NomeDaSprint(sprintAntes) ?? "nenhuma"} → {NomeDaSprint(tarefa.SprintId) ?? "nenhuma"}");
        }
        if (tarefa.Triagem != triagemAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Triagem: {triagemAntes ?? "nenhuma"} → {tarefa.Triagem ?? "nenhuma"}");
        }
        if (tarefa.ProjetoId != projetoAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Projeto: {NomeDoProjeto(projetoAntes) ?? "nenhum"} → {NomeDoProjeto(tarefa.ProjetoId) ?? "nenhum"}");
        }
        // Mudou de projeto: o quadro muda junto e o evento acima já conta.
        else if (tarefa.QuadroId != quadroAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Quadro: {NomeDoQuadro(quadroAntes) ?? "nenhum"} → {NomeDoQuadro(tarefa.QuadroId) ?? "nenhum"}");
        }
        if (tarefa.Prazo != prazoAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Prazo: {Texto.Data(prazoAntes) ?? "sem prazo"} → {Texto.Data(tarefa.Prazo) ?? "sem prazo"}");
        }
        if (string.Join(", ", tarefa.Tags) is var tags && tags != tagsAntes)
        {
            Banco.RegistrarEvento(tarefa.Id, $"Tags: {(tagsAntes == "" ? "nenhuma" : tagsAntes)} → {(tags == "" ? "nenhuma" : tags)}");
        }
        if (!tarefa.Checklist.SequenceEqual(checklistAntes))
        {
            var antes = new Tarefa { Checklist = checklistAntes }.ResumoDaChecklist() ?? "vazia";
            Banco.RegistrarEvento(tarefa.Id, $"Checklist: {antes} → {tarefa.ResumoDaChecklist() ?? "vazia"}");
        }

        if (Request.QuerJson())
        {
            foreach (var ligacao in new[] { "Projeto", "Sprint", "Responsavel" })
            {
                Banco.Entry(tarefa).Reference(ligacao).Load();
            }
            var filtro = KanbanController.Tela.ValoresDoFiltro(tarefa, Banco.Quadros.FirstOrDefault(q => q.Id == tarefa.QuadroId));
            return Json(new { id = tarefa.Id, status = tarefa.Status, triagem = tarefa.Triagem, filtro }, 200);
        }

        // Salvar não fecha o modal: o app.js reabre a tarefa pelo #editar- (e, em toda criação, abre o registro novo).
        return Voltar($"{Destino(entrada)}#editar-{tarefa.Id}", "Tarefa atualizada.");
    }

    [HttpDelete("/tarefas/{id:int}"), Pode("tarefas.excluir")]
    public async Task<IActionResult> Excluir(int id)
    {
        var tarefa = Banco.Tarefas.AcharOu404(id);
        if (!Banco.TarefaVisivelPara(tarefa, Eu) || !Eu.PodeExcluir(tarefa))
        {
            return Proibido();
        }

        // Exclusão lógica: a tarefa some da lista, mas a conversa, os anexos e as relações ficam guardados.
        Banco.RegistrarEvento(tarefa.Id, "Tarefa excluída.");
        Banco.Excluir(tarefa);
        Banco.SaveChanges();
        return Voltar(Destino(await LerEntrada()), "Tarefa excluída.");
    }

    /// <summary>A coluna (do arrastar ou do "+ Criar tarefa") tem de ser de um quadro do projeto da tarefa; senão o Banco a
    /// descartaria em silêncio e o card voltaria ao recarregar.</summary>
    private void ValidarColuna(Entrada entrada, int? projetoAtual)
    {
        if (entrada.Inteiro("coluna_id") is not { } colunaId) return;
        var projeto = entrada.Tem("projeto_id") ? entrada.Inteiro("projeto_id") : projetoAtual;
        if (!Banco.Colunas.Any(c => c.Id == colunaId && c.Quadro!.ProjetoId == projeto))
        {
            throw ErroDeValidacao.Com("coluna_id", "Esta coluna é de um quadro de outro projeto. Mude o projeto da tarefa antes.");
        }
    }

    /// <summary>
    /// Regras dos campos da tarefa. Valem também ao aprovar um e-mail, que cria a tarefa por outra tela.
    /// O prazo chega em dd/mm/aaaa e é convertido aqui.
    /// </summary>
    public static void ValidarCampos(Banco banco, Entrada entrada, bool parcial = false)
    {
        entrada.DatasParaOBanco("prazo");
        Validador.Regra Existe<T>(IQueryable<T> tabela) where T : Registro => Validador.Existe(v => int.TryParse(v, out var id) && tabela.Any(x => x.Id == id));

        // Parcial: título e status só são exigidos se a chave veio (e então não podem ser esvaziados).
        Validador.Regra[] Exigido(string campo, params Validador.Regra[] regras) => parcial && !entrada.Tem(campo) ? regras : [Validador.Obrigatorio, .. regras];

        new Validador(entrada)
            .Campo("titulo", Exigido("titulo", Validador.ComoTexto, Validador.Max(200)))
            .Campo("descricao", Validador.ComoTexto, Validador.Max(Tarefa.MaximoDaDescricao))
            .Campo("status", Exigido("status", Validador.Em(Tarefa.StatusPossiveis)))
            .Campo("responsavel_id", Validador.Inteiro, Existe(banco.Pessoas.Where(p => p.Situacao == Pessoa.Ativa)))
            .Campo("projeto_id", Validador.Inteiro, Existe(banco.Projetos))
            .Campo("quadro_id", Validador.Inteiro, Existe(banco.Quadros))
            .Campo("coluna_id", Validador.Inteiro, Existe(banco.Colunas))
            .Campo("triagem", Validador.Em(Tarefa.Triagens.Select(n => n.Nome)))
            .Campo("sprint_id", Validador.Inteiro, Existe(banco.Sprints))
            .Campo("prazo", Validador.Data)
            .Campo("tags", Validador.ComoTexto, Validador.Max(500), TagsCurtas)
            .Lista("checklist", [Validador.MaxItens(MaximoNaChecklist)], [Validador.Max(300)])
            .Validar();
    }

    /// <summary>Grava os campos validados. Campo que não veio fica como está (como o update() do Laravel); vazio vira nulo.</summary>
    public static void PreencherCampos(Tarefa tarefa, Entrada entrada, bool parcial = false)
    {
        if (!parcial || entrada.Tem("titulo")) tarefa.Titulo = entrada.Texto("titulo")!;
        if (entrada.Tem("descricao")) tarefa.Descricao = entrada.Texto("descricao")?.Trim() is { Length: > 0 } descricao ? descricao : null;
        if (!parcial || entrada.Tem("status")) tarefa.Status = entrada.Texto("status")!;
        if (entrada.Tem("responsavel_id")) tarefa.ResponsavelId = entrada.Inteiro("responsavel_id");
        if (entrada.Tem("projeto_id")) tarefa.ProjetoId = entrada.Inteiro("projeto_id");
        // Quadro e coluna: o Banco.SaveChanges confere com o projeto e, se só a coluna mudou (arrastar), põe o status dela.
        if (entrada.Tem("quadro_id")) tarefa.QuadroId = entrada.Inteiro("quadro_id");
        if (entrada.Tem("coluna_id")) tarefa.ColunaId = entrada.Inteiro("coluna_id");
        if (entrada.Tem("triagem")) tarefa.Triagem = entrada.Texto("triagem");
        if (entrada.Tem("sprint_id")) tarefa.SprintId = entrada.Inteiro("sprint_id");
        if (entrada.Tem("prazo")) tarefa.Prazo = entrada.Texto("prazo") is { } prazo ? DateOnly.Parse(prazo, CultureInfo.InvariantCulture) : null;
        // O formulário sempre manda tags (vazio = nenhuma); a checklist, só com o marcador _checklist.
        if (!parcial || entrada.Tem("tags")) tarefa.Tags = Tags(entrada.Texto("tags"));
        if (entrada.Tem("_checklist")) tarefa.Checklist = Checklist(entrada.Lista("checklist"));
    }

    public const int MaximoNaChecklist = 50;
    public const int MaximoDaTag = 40;

    /// <summary>Tag longa demais é recusada com aviso, em vez de ser cortada em silêncio.</summary>
    private static string? TagsCurtas(Validador v, string campo, string valor) =>
        valor.Split(',').Any(t => t.Trim().Length > MaximoDaTag) ? $"Cada tag pode ter no máximo {MaximoDaTag} caracteres." : null;

    /// <summary>"Infra, rede ,infra" → ["Infra", "rede"]: separadas por vírgula, sem repetir (sem olhar maiúsculas).</summary>
    public static List<string> Tags(string? texto) => (texto ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .DistinctBy(t => t.ToLowerInvariant()).ToList();

    /// <summary>Itens vindos do formulário: sem o prefixo vira "a fazer"; item vazio some.</summary>
    public static List<string> Checklist(IEnumerable<string> itens) => itens
        .Select(i => i.StartsWith(Tarefa.ItemFeito) || i.StartsWith(Tarefa.ItemAFazer) ? i : Tarefa.ItemAFazer + i)
        .Where(i => i[Tarefa.ItemFeito.Length..].Trim() != "").ToList();

    /// <summary>
    /// Tarefas relacionadas escolhidas no formulário (relacionadas[]). Null quando o formulário não tem o
    /// marcador _relacionadas: aí as relações ficam como estão.
    /// </summary>
    private List<int>? RelacionadasDoFormulario(Entrada entrada)
    {
        if (!entrada.Tem("_relacionadas"))
        {
            return null;
        }

        new Validador(entrada)
            .Lista("relacionadas", [], [Validador.Inteiro, Validador.Existe(v => int.TryParse(v, out var id) && Banco.Tarefas.Any(t => t.Id == id))])
            .Validar();
        return entrada.Lista("relacionadas").Select(int.Parse).Distinct().ToList();
    }

    /// <summary>
    /// Deixa a tarefa relacionada exatamente às da lista, registrando o que mudou nas duas pontas. Só mexe
    /// nas relações com tarefas que a pessoa enxerga: as outras nem chegam ao formulário.
    /// </summary>
    private void SincronizarRelacionadas(Tarefa tarefa, List<int> ids)
    {
        List<int> Visiveis(List<int> lista) => Banco.TarefasVisiveisPara(Eu).Where(t => lista.Contains(t.Id)).Select(t => t.Id).ToList();
        var atuais = Visiveis(Banco.IdsRelacionadas(tarefa.Id));
        var desejadas = Visiveis(ids.Where(id => id != tarefa.Id).ToList());

        var novas = desejadas.Except(atuais).ToList();
        foreach (var outra in Banco.Tarefas.Where(t => novas.Contains(t.Id)).OrderBy(t => t.Id).ToList())
        {
            Banco.Relacionar(tarefa, outra);
        }

        var desfeitas = atuais.Except(desejadas).ToList();
        foreach (var outra in Banco.Tarefas.Where(t => desfeitas.Contains(t.Id)).OrderBy(t => t.Id).ToList())
        {
            Banco.Desrelacionar(tarefa, outra);
        }
    }
}
