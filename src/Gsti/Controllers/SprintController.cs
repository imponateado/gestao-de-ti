using System.Globalization;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Sprints: o cadastro (nome, objetivo e datas livres; as tarefas do Kanban entram pelo campo Sprint da tarefa) e a
/// página de cada sprint, feita para apresentar (/sprints/{id}): uma linha por pessoa, com as tarefas dela nesta sprint
/// e na próxima, mais os itens da sprint (anotações que não são tarefa do Kanban, com status próprio).
/// Quem monta (sprints.editar) vê todos os itens; quem só vê, os itens das sprints em que foi mencionado. As tarefas
/// seguem a visibilidade de sempre (Banco.TarefasVisiveisPara).
/// </summary>
public class SprintController : ControladorBase
{
    public record Linha(Sprint Sprint, int Tarefas, int Concluidas);

    public record Lista(List<Linha> Sprints, Sprint? Atual);

    /// <summary>Uma das duas colunas da página: a sprint (null = não há próxima) e, por pessoa, as tarefas e os itens.</summary>
    public record Coluna(string Titulo, Sprint? Sprint, ILookup<int?, Tarefa> Tarefas, ILookup<int?, PlanoDaSprint> Itens);

    /// <summary>Uma linha da página: a pessoa, ou "Sem responsável" (Pessoa null) para as tarefas sem ninguém.</summary>
    public record Fila(int? PessoaId, Pessoa? Pessoa);

    /// <param name="Escolhiveis">Quem pode ser escolhido no modal de item: qualquer pessoa ativa.</param>
    public record Tela(Sprint Sprint, Sprint? Anterior, Coluna Atual, Coluna Proxima, List<Fila> Filas, bool VeItens, List<Pessoa> Escolhiveis);

    /// <summary>As mais recentes primeiro, com a contagem de tarefas (total e concluídas): a lista e o campo Sprint da tarefa.</summary>
    public static List<Linha> DaMaisRecente(Dados.Banco banco) => banco.Sprints
        .OrderByDescending(s => s.Inicio).ThenByDescending(s => s.Id)
        .Select(s => new Linha(s, s.Tarefas.Count, s.Tarefas.Count(t => t.Status == "Concluída")))
        .ToList();

    /// <summary>A sprint cujas datas incluem hoje (a que começou por último, se houver mais de uma).</summary>
    public static Sprint? Atual(Dados.Banco banco)
    {
        var hoje = Relogio.Hoje;
        return banco.Sprints.Where(s => s.Inicio <= hoje && s.Fim >= hoje).OrderByDescending(s => s.Inicio).ThenByDescending(s => s.Id).FirstOrDefault();
    }

    [HttpGet("/sprints"), Pode("sprints.ver")]
    public IActionResult Index() => View(new Lista(DaMaisRecente(Banco), Atual(Banco)));

    [HttpPost("/sprints"), Pode("sprints.criar")]
    public async Task<IActionResult> Salvar()
    {
        var sprint = new Sprint();
        await Validar(sprint);
        Banco.Sprints.Add(sprint);
        Banco.SaveChanges();
        return Voltar("/sprints", "Sprint adicionada.");
    }

    [HttpPut("/sprints/{id:int}"), Pode("sprints.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Sprints.FirstOrDefault(s => s.Id == id) is not { } sprint)
        {
            return NotFound();
        }

        await Validar(sprint);
        Banco.SaveChanges();
        return Voltar("/sprints", "Sprint atualizada.");
    }

    [HttpDelete("/sprints/{id:int}"), Pode("sprints.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Sprints.FirstOrDefault(s => s.Id == id) is not { } sprint)
        {
            return NotFound();
        }

        // As tarefas continuam existindo, só ficam sem sprint; os itens somem junto com a sprint.
        Banco.Excluir(sprint);
        Banco.SaveChanges();
        return Voltar("/sprints", "Sprint excluída.");
    }

    /// <summary>A página da sprint, para apresentar: esta sprint e a próxima (pelas datas), lado a lado, por pessoa.</summary>
    [HttpGet("/sprints/{id:int}"), Pode("sprints.ver")]
    public IActionResult Mostrar(int id) => Ler(id) is { } tela ? View("Detalhe", tela) : NotFound();

    /// <summary>A planilha da página da sprint (também em Relatórios): uma linha por tarefa ou item, das duas colunas.</summary>
    [HttpGet("/sprints/{id:int}/planilha.csv"), Pode("sprints.ver")]
    public IActionResult Planilha(int id)
    {
        if (Ler(id) is not { } tela)
        {
            return NotFound();
        }

        var csv = new System.Text.StringBuilder();
        KanbanController.Linha(csv, "Sprint", "Período", "Pessoa", "Tipo", "O que tem", "Status");
        foreach (var coluna in new[] { tela.Atual, tela.Proxima }.Where(c => c.Sprint is not null))
        {
            foreach (var fila in tela.Filas)
            {
                var nome = fila.Pessoa?.Nome ?? "Sem responsável";
                foreach (var tarefa in coluna.Tarefas[fila.PessoaId])
                {
                    KanbanController.Linha(csv, coluna.Sprint!.Nome, coluna.Sprint.Periodo(), nome, $"Tarefa #{tarefa.Numero()}", tarefa.Titulo, tarefa.Status);
                }
                foreach (var item in coluna.Itens[fila.PessoaId])
                {
                    KanbanController.Linha(csv, coluna.Sprint!.Nome, coluna.Sprint.Periodo(), nome, "Item", item.Texto, item.Situacao);
                }
            }
        }
        return KanbanController.Csv(csv, $"sprint-{tela.Sprint.Id}.csv");
    }

    /// <summary>"+ Adicionar à sprint": um item (o que a pessoa tem que não é tarefa do Kanban) nesta sprint ou na próxima.</summary>
    [HttpPost("/sprints/itens"), Pode("sprints.editar")]
    public async Task<IActionResult> SalvarItem()
    {
        var item = new PlanoDaSprint();
        await PreencherItem(item);
        Banco.PlanosDaSprint.Add(item);
        Banco.SaveChanges();
        return Voltar(await Pagina(item), "Incluído na sprint.");
    }

    /// <summary>
    /// Editar (quem monta a sprint) ou só trocar o status (o seletor do item manda apenas "situacao"): isso também pode
    /// a própria pessoa do item, mesmo só com a permissão de ver. "Outro…" vem como situacao vazia + situacao_outro.
    /// </summary>
    [HttpPut("/sprints/itens/{id:int}"), Pode("sprints.ver")]
    public async Task<IActionResult> AtualizarItem(int id)
    {
        if (Banco.PlanosDaSprint.FirstOrDefault(p => p.Id == id) is not { } item) return NotFound();
        var monta = Eu.TemPermissao("sprints.editar");
        var entrada = await LerEntrada();
        if (!entrada.Tem("descricao") && (entrada.Tem("situacao") || entrada.Tem("situacao_outro")))
        {
            if (!monta && item.PessoaId != Eu.Id) return Proibido();
            entrada.Mesclar("situacao", entrada.Texto("situacao") ?? entrada.Texto("situacao_outro")?.Trim());
            new Validador(entrada).Campo("situacao", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(40)).Validar();
            item.Situacao = entrada.Texto("situacao")!;
            Banco.SaveChanges();
            return Voltar(await Pagina(item), $"Status: {item.Situacao}.");
        }
        if (!monta) return Proibido();

        await PreencherItem(item);
        Banco.SaveChanges();
        return Voltar(await Pagina(item), "Item atualizado.");
    }

    [HttpDelete("/sprints/itens/{id:int}"), Pode("sprints.editar")]
    public async Task<IActionResult> ExcluirItem(int id)
    {
        if (Banco.PlanosDaSprint.FirstOrDefault(p => p.Id == id) is not { } item) return NotFound();
        Banco.Excluir(item);
        Banco.SaveChanges();
        return Voltar(await Pagina(item), "Tirado da sprint.");
    }

    /// <summary>A sprint, a anterior e a próxima pelas datas, e as duas colunas montadas; null se a sprint não existe.</summary>
    private Tela? Ler(int id)
    {
        if (Banco.Sprints.FirstOrDefault(s => s.Id == id) is not { } sprint)
        {
            return null;
        }

        var proxima = Banco.Sprints.Where(s => s.Inicio > sprint.Inicio || (s.Inicio == sprint.Inicio && s.Id > sprint.Id))
            .OrderBy(s => s.Inicio).ThenBy(s => s.Id).FirstOrDefault();
        var anterior = Banco.Sprints.Where(s => s.Inicio < sprint.Inicio || (s.Inicio == sprint.Inicio && s.Id < sprint.Id))
            .OrderByDescending(s => s.Inicio).ThenByDescending(s => s.Id).FirstOrDefault();

        var visiveis = Banco.TarefasVisiveisPara(Eu);
        List<Tarefa> Tarefas(Sprint? s) => s is null ? [] : visiveis.Where(t => t.SprintId == s.Id).ToList()
            .OrderBy(t => Array.IndexOf(Tarefa.OrdemNaLista, t.Status)).ThenBy(t => t.Id).ToList();
        List<PlanoDaSprint> Itens(Sprint? s) => s is null ? [] : Banco.PlanosDaSprint.Where(p => p.SprintId == s.Id).OrderBy(p => p.Id).ToList();

        var (tarefasAtual, tarefasProxima, itensAtual, itensProxima) = (Tarefas(sprint), Tarefas(proxima), Itens(sprint), Itens(proxima));
        var veItens = Eu.TemPermissao("sprints.editar") || itensAtual.Concat(itensProxima).Any(p => p.PessoaId == Eu.Id);
        if (!veItens)
        {
            (itensAtual, itensProxima) = ([], []);
        }

        Coluna Montar(string titulo, Sprint? s, List<Tarefa> tarefas, List<PlanoDaSprint> itens) =>
            new(titulo, s, tarefas.ToLookup(t => t.ResponsavelId), itens.ToLookup(p => (int?)p.PessoaId));
        var atual = Montar("Esta sprint", sprint, tarefasAtual, itensAtual);
        var seguinte = Montar("Próxima sprint", proxima, tarefasProxima, itensProxima);

        // Uma linha por pessoa que aparece numa das colunas, em ordem alfabética; as tarefas sem responsável por último.
        var ids = tarefasAtual.Concat(tarefasProxima).Select(t => t.ResponsavelId)
            .Concat(itensAtual.Concat(itensProxima).Select(p => (int?)p.PessoaId)).Distinct().ToList();
        var filas = Banco.Pessoas.IgnoreQueryFilters().Where(p => ids.Contains(p.Id)).ToList()
            .EmOrdemAlfabetica(p => p.Nome, p => p.Id).Select(p => new Fila(p.Id, p)).ToList();
        if (ids.Contains(null))
        {
            filas.Add(new Fila(null, null));
        }

        return new Tela(sprint, anterior, atual, seguinte, filas, veItens, Banco.PessoasAtivasEmOrdem());
    }

    /// <summary>Para onde voltar depois de mexer num item: a página de onde o modal foi aberto (_pagina), senão a do item.</summary>
    private async Task<string> Pagina(PlanoDaSprint item)
    {
        var pagina = (await LerEntrada()).Inteiro("_pagina");
        return $"/sprints/{(pagina is { } id && Banco.Sprints.Any(s => s.Id == id) ? id : item.SprintId)}";
    }

    private async Task Validar(Sprint sprint)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", entrada.Texto("nome")?.Trim());
        entrada.DatasParaOBanco("inicio", "fim");
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60), Validador.Unico(n => Banco.Sprints.Any(s => s.Nome == n && s.Id != sprint.Id)))
            .Campo("objetivo", Validador.ComoTexto, Validador.Max(500))
            .Campo("inicio", Validador.Obrigatorio, Validador.Data)
            .Campo("fim", Validador.Obrigatorio, Validador.Data, Validador.DepoisOuIgual("inicio"))
            .Validar();

        sprint.Nome = entrada.Texto("nome")!;
        if (entrada.Tem("objetivo"))
        {
            sprint.Objetivo = entrada.Texto("objetivo");
        }
        sprint.Inicio = DateOnly.Parse(entrada.Texto("inicio")!, CultureInfo.InvariantCulture);
        sprint.Fim = DateOnly.Parse(entrada.Texto("fim")!, CultureInfo.InvariantCulture);
    }

    /// <summary>Valida a sprint (qualquer uma), a pessoa (qualquer pessoa ativa) e a descrição.</summary>
    private async Task PreencherItem(PlanoDaSprint item)
    {
        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("sprint_id", Validador.Obrigatorio, Validador.Inteiro, Validador.Existe(v => int.TryParse(v, out var id) && Banco.Sprints.Any(s => s.Id == id)))
            .Campo("pessoa_id", Validador.Obrigatorio, Validador.Inteiro,
                Validador.Existe(v => int.TryParse(v, out var id) && Banco.Pessoas.Any(p => p.Id == id && p.Situacao == Pessoa.Ativa)))
            .Campo("descricao", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(2000))
            .Validar();

        item.SprintId = entrada.Inteiro("sprint_id")!.Value;
        item.PessoaId = entrada.Inteiro("pessoa_id")!.Value;
        item.Texto = entrada.Texto("descricao")!;
    }
}
