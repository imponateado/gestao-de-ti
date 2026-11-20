using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>Aba Times. Ver, criar, editar e excluir têm cada um a sua permissão.</summary>
public class TimeController : ControladorBase
{
    public record Linha(Time Time, int Pessoas);

    [HttpGet("/times"), Pode("times.ver")]
    public IActionResult Index() => View(Banco.Times.Select(t => new Linha(t, t.Pessoas.Count)).ToList().EmOrdemAlfabetica(l => l.Time.Nome));

    [HttpPost("/times"), Pode("times.criar")]
    public async Task<IActionResult> Salvar()
    {
        Banco.Times.Add(new Time { Nome = await Validar(0) });
        Banco.SaveChanges();
        return Voltar("/times", "Time adicionado.");
    }

    [HttpPut("/times/{id:int}"), Pode("times.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Times.FirstOrDefault(t => t.Id == id) is not { } time)
        {
            return NotFound();
        }

        time.Nome = await Validar(id);
        Banco.SaveChanges();
        return Voltar("/times", "Time atualizado.");
    }

    [HttpDelete("/times/{id:int}"), Pode("times.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Times.FirstOrDefault(t => t.Id == id) is not { } time)
        {
            return NotFound();
        }

        // As pessoas continuam existindo, só deixam de estar neste time.
        Banco.Excluir(time);
        Banco.SaveChanges();
        return Voltar("/times", "Time excluído.");
    }

    private async Task<string> Validar(int id)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", entrada.Texto("nome")?.Trim());
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60), Validador.Unico(n => Banco.Times.Any(t => t.Nome == n && t.Id != id)))
            .Validar();
        return entrada.Texto("nome")!;
    }
}

/// <summary>Aba Projetos.</summary>
public class ProjetoController : ControladorBase
{
    public record Linha(Projeto Projeto, int Pessoas, int Tarefas);

    [HttpGet("/projetos"), Pode("projetos.ver")]
    public IActionResult Index() => View(Banco.Projetos.Select(p => new Linha(p, p.Pessoas.Count, p.Tarefas.Count)).ToList().EmOrdemAlfabetica(l => l.Projeto.Nome));

    [HttpPost("/projetos"), Pode("projetos.criar")]
    public async Task<IActionResult> Salvar()
    {
        Banco.Projetos.Add(new Projeto { Nome = await Validar(0) });
        Banco.SaveChanges();
        return Voltar("/projetos", "Projeto adicionado.");
    }

    [HttpPut("/projetos/{id:int}"), Pode("projetos.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Projetos.FirstOrDefault(p => p.Id == id) is not { } projeto)
        {
            return NotFound();
        }

        projeto.Nome = await Validar(id);
        Banco.SaveChanges();
        return Voltar("/projetos", "Projeto atualizado.");
    }

    [HttpDelete("/projetos/{id:int}"), Pode("projetos.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Projetos.FirstOrDefault(p => p.Id == id) is not { } projeto)
        {
            return NotFound();
        }

        // As pessoas continuam existindo, só deixam de estar neste projeto.
        Banco.Excluir(projeto);
        Banco.SaveChanges();
        return Voltar("/projetos", "Projeto excluído.");
    }

    private async Task<string> Validar(int id)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", entrada.Texto("nome")?.Trim());
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60), Validador.Unico(n => Banco.Projetos.Any(p => p.Nome == n && p.Id != id)))
            .Validar();
        return entrada.Texto("nome")!;
    }
}

/// <summary>Aba Triagem.</summary>
public class TriagemController : ControladorBase
{
    public record Linha(Triagem Triagem, int Tarefas);

    [HttpGet("/triagens"), Pode("triagens.ver")]
    public IActionResult Index() => View(Banco.Triagens.Select(t => new Linha(t, t.Tarefas.Count)).ToList().EmOrdemAlfabetica(l => l.Triagem.Titulo));

    [HttpPost("/triagens"), Pode("triagens.criar")]
    public async Task<IActionResult> Salvar()
    {
        var (titulo, cor, urgente) = await Validar(0);
        Banco.Triagens.Add(new Triagem { Titulo = titulo, Cor = cor, Urgente = urgente });
        Banco.SaveChanges();
        return Voltar("/triagens", "Triagem adicionada.");
    }

    [HttpPut("/triagens/{id:int}"), Pode("triagens.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Triagens.FirstOrDefault(t => t.Id == id) is not { } triagem)
        {
            return NotFound();
        }

        (triagem.Titulo, triagem.Cor, triagem.Urgente) = await Validar(id);
        Banco.SaveChanges();
        return Voltar("/triagens", "Triagem atualizada.");
    }

    [HttpDelete("/triagens/{id:int}"), Pode("triagens.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Triagens.FirstOrDefault(t => t.Id == id) is not { } triagem)
        {
            return NotFound();
        }

        // As tarefas continuam existindo, só ficam sem triagem.
        Banco.Excluir(triagem);
        Banco.SaveChanges();
        return Voltar("/triagens", "Triagem excluída.");
    }

    private async Task<(string, string, bool)> Validar(int id)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("titulo", entrada.Texto("titulo")?.Trim());
        entrada.Mesclar("cor", entrada.Texto("cor")?.ToLowerInvariant());
        new Validador(entrada)
            .Campo("titulo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60), Validador.Unico(n => Banco.Triagens.Any(t => t.Titulo == n && t.Id != id)))
            .Campo("cor", Validador.Obrigatorio, Validador.ComoTexto, Validador.Formato("^#[0-9a-f]{6}$"))
            .Campo("urgente", Validador.Booleano)
            .Validar();
        return (entrada.Texto("titulo")!, entrada.Texto("cor")!, entrada.Booleano("urgente"));
    }
}

/// <summary>Aba Sprints.</summary>
public class SprintController : ControladorBase
{
    public record Linha(Sprint Sprint, int Tarefas, int Concluidas);

    [HttpGet("/sprints"), Pode("sprints.ver")]
    public IActionResult Index() => View(DaMaisRecente(Banco));

    /// <summary>As mais recentes primeiro, com a contagem de tarefas (total e concluídas).</summary>
    public static List<Linha> DaMaisRecente(Dados.Banco banco) => banco.Sprints
        .OrderByDescending(s => s.Inicio).ThenByDescending(s => s.Id)
        .Select(s => new Linha(s, s.Tarefas.Count, s.Tarefas.Count(t => t.Status == "Concluída")))
        .ToList();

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

        // As tarefas continuam existindo, só ficam sem sprint.
        Banco.Excluir(sprint);
        Banco.SaveChanges();
        return Voltar("/sprints", "Sprint excluída.");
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
        sprint.Inicio = DateOnly.Parse(entrada.Texto("inicio")!);
        sprint.Fim = DateOnly.Parse(entrada.Texto("fim")!);
    }
}

/// <summary>
/// Aba Diretrizes: só listar, adicionar e excluir (errou, exclui e cria de novo). Quem lê no dia a dia é o
/// modal da tarefa, que não pede permissão nenhuma.
/// </summary>
public class DiretrizController : ControladorBase
{
    public record Tela(List<Diretriz> Diretrizes, List<Projeto> Projetos);

    /// <summary>Todas, das mais novas para as mais antigas, com os projetos (inclusive os excluídos).</summary>
    public static List<Diretriz> Todas(Dados.Banco banco) => banco.Diretrizes
        .IgnoreQueryFilters().Where(d => d.DeletedAt == null)
        .Include(d => d.Projetos)
        .OrderByDescending(d => d.Id)
        .ToList();

    [HttpGet("/diretrizes"), Pode("diretrizes.ver")]
    public IActionResult Index() => View(new Tela(Todas(Banco), Banco.Projetos.ToList().EmOrdemAlfabetica(p => p.Nome)));

    [HttpPost("/diretrizes"), Pode("diretrizes.criar")]
    public async Task<IActionResult> Salvar()
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("titulo", entrada.Texto("titulo")?.Trim());
        new Validador(entrada)
            .Campo("titulo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(120))
            .Campo("descricao", Validador.ComoTexto, Validador.Max(5000))
            .Lista("projetos", [], [Validador.Inteiro, Validador.Distinto, Validador.Existe(p => Banco.Projetos.Any(x => x.Id.ToString() == p))])
            .Validar();

        var projetos = entrada.Lista("projetos").Select(int.Parse).ToList();
        Banco.Diretrizes.Add(new Diretriz
        {
            Titulo = entrada.Texto("titulo")!,
            Descricao = entrada.Texto("descricao"),
            Projetos = Banco.Projetos.Where(p => projetos.Contains(p.Id)).ToList(),
        });
        Banco.SaveChanges();
        return Voltar("/diretrizes", "Diretriz adicionada.");
    }

    [HttpDelete("/diretrizes/{id:int}"), Pode("diretrizes.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Diretrizes.FirstOrDefault(d => d.Id == id) is not { } diretriz)
        {
            return NotFound();
        }

        Banco.Excluir(diretriz);
        Banco.SaveChanges();
        return Voltar("/diretrizes", "Diretriz excluída.");
    }
}

/// <summary>Aba Wiki: páginas em Markdown, em ordem alfabética.</summary>
public class WikiController : ControladorBase
{
    [HttpGet("/wiki"), Pode("wiki.ver")]
    public IActionResult Index() => View(Banco.PaginasWiki.ToList().EmOrdemAlfabetica(p => p.Titulo));

    [HttpPost("/wiki"), Pode("wiki.criar")]
    public async Task<IActionResult> Salvar()
    {
        var pagina = new PaginaWiki();
        await Validar(pagina);
        Banco.PaginasWiki.Add(pagina);
        Banco.SaveChanges();
        return Voltar("/wiki", "Página adicionada.");
    }

    [HttpPut("/wiki/{id:int}"), Pode("wiki.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.PaginasWiki.FirstOrDefault(p => p.Id == id) is not { } pagina)
        {
            return NotFound();
        }

        await Validar(pagina);
        Banco.SaveChanges();
        return Voltar("/wiki", "Página atualizada.");
    }

    [HttpDelete("/wiki/{id:int}"), Pode("wiki.excluir")]
    public IActionResult Excluir(int id)
    {
        if (Banco.PaginasWiki.FirstOrDefault(p => p.Id == id) is not { } pagina)
        {
            return NotFound();
        }

        Banco.Excluir(pagina);
        Banco.SaveChanges();
        return Voltar("/wiki", "Página excluída.");
    }

    private async Task Validar(PaginaWiki pagina)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("titulo", entrada.Texto("titulo")?.Trim());
        new Validador(entrada)
            .Campo("titulo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(120), Validador.Unico(t => Banco.PaginasWiki.Any(p => p.Titulo == t && p.Id != pagina.Id)))
            .Campo("conteudo", Validador.ComoTexto, Validador.Max(50000))
            .Validar();

        pagina.Titulo = entrada.Texto("titulo")!;
        pagina.Conteudo = entrada.Texto("conteudo");
    }
}

/// <summary>
/// Aba Papéis. Ver pede papeis.ver; adicionar e editar pedem papeis.editar (quem não é administrador só marca
/// o que o próprio papel tem e não edita o próprio papel); excluir é só dos administradores.
/// </summary>
public class PapelController : ControladorBase
{
    public record Tela(List<Papel> Papeis, Dictionary<string, int> Usos);

    [HttpGet("/papeis"), Pode("papeis.ver")]
    public IActionResult Index() => View(new Tela(
        Banco.PapeisEmOrdem(),
        // Quantas pessoas (ativas ou pendentes) usam cada papel, pelo nome.
        Banco.Pessoas.GroupBy(p => p.Papel).Select(g => new { g.Key, Total = g.Count() }).ToDictionary(g => g.Key, g => g.Total)));

    [HttpPost("/papeis"), Pode("papeis.editar")]
    public async Task<IActionResult> Salvar()
    {
        var papel = new Papel();
        await Validar(papel);
        // Sem a grade de permissões no envio, o papel começa com o padrão.
        // Quem não é administrador só dá o que o próprio papel tem.
        papel.Permissoes ??= [.. Papel.Padrao.Where(Eu.Permissoes().Contains)];
        Banco.Papeis.Add(papel);
        Banco.SaveChanges();
        return Voltar("/papeis", "Papel adicionado.");
    }

    [HttpPut("/papeis/{id:int}"), Pode("papeis.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Papeis.FirstOrDefault(p => p.Id == id) is not { } papel)
        {
            return NotFound();
        }

        // Quem não é administrador não mexe no próprio papel nem em um mais forte que o seu.
        if (!Eu.Admin && (Eu.Papel == papel.Nome || !Eu.PodeAtribuir(papel)))
        {
            return Proibido();
        }

        var antigo = papel.Nome;
        await Validar(papel);
        using var transacao = Banco.Database.BeginTransaction();
        Banco.SaveChanges();
        // Quem tinha o papel continua com ele, agora com o nome novo.
        Banco.Pessoas.Where(p => p.Papel == antigo)
            .ExecuteUpdate(s => s.SetProperty(p => p.Papel, papel.Nome).SetProperty(p => p.UpdatedAt, Relogio.Agora));
        transacao.Commit();
        return Voltar("/papeis", "Papel atualizado.");
    }

    [HttpDelete("/papeis/{id:int}"), Pode("administrar")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Papeis.FirstOrDefault(p => p.Id == id) is not { } papel)
        {
            return NotFound();
        }

        var emUso = Banco.Pessoas.Count(p => p.Papel == papel.Nome);
        if (emUso > 0)
        {
            var quem = emUso == 1 ? "1 pessoa tem" : $"{emUso} pessoas têm";
            return Voltar("/papeis", $"Não dá para excluir \"{papel.Nome}\": {quem} esse papel. Troque o papel delas antes.");
        }

        Banco.Excluir(papel);
        Banco.SaveChanges();
        return Voltar("/papeis", "Papel excluído.");
    }

    /// <summary>
    /// O formulário manda permissoes[] com as caixas marcadas e o marcador _permissoes; sem o marcador, as
    /// permissões ficam como estão (nenhuma caixa marcada = nenhuma permissão).
    /// </summary>
    private async Task Validar(Papel papel)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", entrada.Texto("nome")?.Trim());
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60), Validador.Unico(n => Banco.Papeis.Any(p => p.Nome == n && p.Id != papel.Id)))
            .Lista("permissoes",
                [(v, campo, valor) => valor.Split(',').All(Eu.Permissoes().Contains)
                    ? null : "Você só pode marcar permissões que o seu papel tem."],
                [Validador.ComoTexto, Validador.Em(Papel.TodasAsPermissoes())])
            .Validar();

        papel.Nome = entrada.Texto("nome")!;
        if (entrada.Tem("_permissoes"))
        {
            // Guardadas na ordem de Papel.PermissoesExistentes, sem repetir.
            var marcadas = entrada.Lista("permissoes");
            papel.Permissoes = Papel.TodasAsPermissoes().Where(marcadas.Contains).ToList();
        }
    }
}
