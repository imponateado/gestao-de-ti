using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Quadros de um projeto e as colunas de cada um. Mexer na estrutura do projeto pede projetos.editar; a tela é o
/// próprio /kanban (painel "Quadro"), então tudo volta para lá.
/// </summary>
public class QuadroController : ControladorBase
{
    private static string Kanban(Quadro quadro) => $"/kanban?projeto_id={quadro.ProjetoId}&quadro_id={quadro.Id}";

    /// <summary>Quadro novo num projeto, com as colunas dos status marcados (status[]; nenhum marcado = os seis).</summary>
    [HttpPost("/quadros"), Pode("projetos.editar")]
    public async Task<IActionResult> Salvar()
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", entrada.Texto("nome")?.Trim());
        new Validador(entrada)
            .Campo("projeto_id", Validador.Obrigatorio, Validador.Inteiro, Validador.Existe(id => Banco.Projetos.Any(p => p.Id.ToString() == id)))
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60))
            .Lista("status", [], [Validador.Em(Tarefa.StatusPossiveis)])
            .Validar();
        var marcados = entrada.Lista("status");
        var quadro = Quadro.Novo(entrada.Inteiro("projeto_id")!.Value, entrada.Texto("nome")!,
            marcados.Count == 0 ? null : Tarefa.StatusPossiveis.Where(marcados.Contains));
        Banco.Quadros.Add(quadro);
        Banco.SaveChanges();
        // Primeiro quadro de um projeto antigo: as tarefas que o projeto já tinha entram nele.
        Banco.EncaixarTarefasSemQuadro(quadro.ProjetoId);
        return Voltar(Kanban(quadro), "Quadro criado.");
    }

    [HttpPut("/quadros/{id:int}"), Pode("projetos.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        if (Banco.Quadros.Include(q => q.Colunas).FirstOrDefault(q => q.Id == id) is not { } quadro) return NotFound();
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", entrada.Texto("nome")?.Trim());
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60))
            .Campo("status_do_email", Validador.Obrigatorio, Validador.Em(quadro.Colunas.Select(c => c.Status)))
            .Validar();
        quadro.Nome = entrada.Texto("nome")!;
        quadro.StatusDoEmail = entrada.Texto("status_do_email")!;
        Banco.SaveChanges();
        return Voltar(Kanban(quadro), "Quadro atualizado.");
    }

    [HttpDelete("/quadros/{id:int}"), Pode("projetos.editar")]
    public IActionResult Excluir(int id)
    {
        if (Banco.Quadros.FirstOrDefault(q => q.Id == id) is not { } quadro) return NotFound();
        if (Banco.Quadros.Count(q => q.ProjetoId == quadro.ProjetoId) == 1)
        {
            throw ErroDeValidacao.Com("quadro", "O projeto precisa de ao menos um quadro.");
        }

        // Só vazio: as tarefas (inclusive as concluídas que o quadro já não mostra) saem antes, arrastando para outro quadro.
        if (Banco.Tarefas.Count(t => t.QuadroId == quadro.Id) is var total and > 0)
        {
            throw ErroDeValidacao.Com("quadro", $"O quadro tem {total} tarefa(s). Mova ou exclua as tarefas antes de excluir o quadro.");
        }

        Banco.Excluir(quadro);
        Banco.SaveChanges();
        return Voltar($"/kanban?projeto_id={quadro.ProjetoId}", "Quadro excluído.");
    }

    /// <summary>O endereço de e-mail do quadro: criar de novo troca o token (o endereço antigo para de funcionar).</summary>
    [HttpPost("/quadros/{id:int}/endereco"), Pode("projetos.editar")]
    public IActionResult SalvarEndereco(int id)
    {
        if (Banco.Quadros.FirstOrDefault(q => q.Id == id) is not { } quadro) return NotFound();
        quadro.TokenDeEmail = Texto.Aleatorio(12).ToLowerInvariant();
        Banco.SaveChanges();
        return Voltar(Kanban(quadro), "Endereço de e-mail do quadro gerado.");
    }

    [HttpDelete("/quadros/{id:int}/endereco"), Pode("projetos.editar")]
    public IActionResult ExcluirEndereco(int id)
    {
        if (Banco.Quadros.FirstOrDefault(q => q.Id == id) is not { } quadro) return NotFound();
        quadro.TokenDeEmail = null;
        Banco.SaveChanges();
        return Voltar(Kanban(quadro), "Endereço de e-mail do quadro desativado.");
    }

    [HttpPost("/quadros/{id:int}/colunas"), Pode("projetos.editar")]
    public async Task<IActionResult> SalvarColuna(int id)
    {
        if (Banco.Quadros.Include(q => q.Colunas).FirstOrDefault(q => q.Id == id) is not { } quadro) return NotFound();
        var entrada = await LerEntrada();
        entrada.Mesclar("titulo", entrada.Texto("titulo")?.Trim());
        new Validador(entrada)
            .Campo("titulo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(60))
            .Campo("status", Validador.Obrigatorio, Validador.Em(Tarefa.StatusPossiveis))
            .Validar();
        quadro.Colunas.Add(new Coluna { Titulo = entrada.Texto("titulo")!, Status = entrada.Texto("status")!, Ordem = quadro.Colunas.Count });
        Banco.SaveChanges();
        return Voltar(Kanban(quadro), "Coluna adicionada.");
    }

    /// <summary>Renomeia e/ou muda de posição (ordem = a posição nova, a partir de 0; as outras se ajeitam).</summary>
    [HttpPut("/colunas/{id:int}"), Pode("projetos.editar")]
    public async Task<IActionResult> AtualizarColuna(int id)
    {
        if (Banco.Colunas.Include(c => c.Quadro).ThenInclude(q => q!.Colunas).FirstOrDefault(c => c.Id == id) is not { } coluna) return NotFound();
        var entrada = await LerEntrada();
        entrada.Mesclar("titulo", entrada.Texto("titulo")?.Trim());
        new Validador(entrada)
            .Campo("titulo", Validador.ComoTexto, Validador.Max(60))
            .Campo("ordem", Validador.Inteiro)
            .Validar();
        if (entrada.Texto("titulo") is { } titulo) coluna.Titulo = titulo;
        if (entrada.Inteiro("ordem") is { } ordem)
        {
            var colunas = coluna.Quadro!.Colunas.OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToList();
            colunas.Remove(coluna);
            colunas.Insert(Math.Clamp(ordem, 0, colunas.Count), coluna);
            for (var i = 0; i < colunas.Count; i++) colunas[i].Ordem = i;
        }
        Banco.SaveChanges();
        return Voltar(Kanban(coluna.Quadro!), "Coluna atualizada.");
    }

    /// <summary>Só coluna vazia sai: com tarefas (inclusive concluídas que não aparecem mais), arraste-as antes para outra coluna.</summary>
    [HttpDelete("/colunas/{id:int}"), Pode("projetos.editar")]
    public IActionResult ExcluirColuna(int id)
    {
        if (Banco.Colunas.Include(c => c.Quadro).ThenInclude(q => q!.Colunas).FirstOrDefault(c => c.Id == id) is not { } coluna) return NotFound();
        var quadro = coluna.Quadro!;
        if (quadro.Colunas.Count == 1) throw ErroDeValidacao.Com("coluna", "O quadro precisa de ao menos uma coluna.");

        var tarefas = Banco.Tarefas.Where(t => t.QuadroId == quadro.Id).ToList().Count(t => quadro.ColunaDe(t) == coluna);
        if (tarefas > 0)
        {
            throw ErroDeValidacao.Com("coluna", $"A coluna {coluna.Titulo} tem {tarefas} tarefa(s). Mova as tarefas para outra coluna antes de excluí-la.");
        }

        if (quadro.Colunas.All(c => c.Id == coluna.Id || c.Status != quadro.StatusDoEmail))
        {
            quadro.StatusDoEmail = quadro.Colunas.First(c => c.Id != coluna.Id).Status;
        }
        Banco.Excluir(coluna);
        Banco.SaveChanges();
        return Voltar(Kanban(quadro), "Coluna excluída.");
    }

}
