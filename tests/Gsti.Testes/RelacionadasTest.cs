using Gsti.Modelos;

namespace Gsti.Testes;

public class RelacionadasTest : TesteBase
{
    public RelacionadasTest() => EntrarComo();

    private Tarefa Tarefa(string titulo) => CriarTarefa(titulo);

    private List<string> Eventos(Tarefa tarefa) =>
        Banco.Mensagens.Where(m => m.TarefaId == tarefa.Id && m.Tipo == Mensagem.TipoEvento).OrderBy(m => m.Id).Select(m => m.Texto).ToList();

    private List<int> Relacionadas(Tarefa tarefa) => Banco.IdsRelacionadas(tarefa.Id).Order().ToList();

    [Fact]
    public void Relacionar_pelo_formulario_vale_nos_dois_sentidos_e_fica_registrado()
    {
        var (a, b, c) = (Tarefa("Nota de maio"), Tarefa("Nota de junho"), Tarefa("Nota de julho"));

        Put($"/tarefas/{a.Id}", new
        {
            titulo = "Nota de maio", status = "A fazer", _relacionadas = "1",
            relacionadas = new[] { b.Id, c.Id, a.Id, b.Id }, // a própria tarefa e repetidas são ignoradas
        }).AssertRedirect($"/kanban#editar-{a.Id}").AssertSessionHasNoErrors();

        Assert.Equal([b.Id, c.Id], Relacionadas(a));
        Assert.Equal([a.Id], Relacionadas(b));
        Assert.Equal(["Relacionada à tarefa 0002", "Relacionada à tarefa 0003"], Eventos(a));
        Assert.Equal(["Relacionada à tarefa 0001"], Eventos(b));

        // Na lista, a linha mostra quantas, e o botão leva as relacionadas para o modal.
        Get("/kanban?visao=tabela").AssertOk()
            .AssertSee("title=\"Relacionada a 0002, 0003\">↔ 2", false)
            .AssertSee($"&quot;relacionadas&quot;:[{b.Id},{c.Id}]", false)
            .AssertSee("<option value=\"#0003 · Nota de julho\">", false);

        // Tirar uma desfaz a relação, de novo nas duas pontas.
        Put($"/tarefas/{a.Id}", new { titulo = "Nota de maio", status = "A fazer", _relacionadas = "1", relacionadas = new[] { c.Id } });
        Assert.Equal([c.Id], Relacionadas(a));
        Assert.Empty(Relacionadas(b));
        Assert.Contains("Relação com a tarefa 0002 desfeita", Eventos(a));
        Assert.Contains("Relação com a tarefa 0001 desfeita", Eventos(b));

        // Formulário sem o campo (outra tela) não mexe nas relações; com o campo vazio, tira todas.
        Put($"/tarefas/{a.Id}", new { titulo = "Nota de maio", status = "Pausada" });
        Assert.Equal([c.Id], Relacionadas(a));
        Put($"/tarefas/{a.Id}", new { titulo = "Nota de maio", status = "Pausada", _relacionadas = "1" });
        Assert.Empty(Relacionadas(a));
    }

    [Fact]
    public void Relacionada_inexistente_e_recusada_sem_salvar_nada()
    {
        var a = Tarefa("Nota de maio");

        Cliente.DefaultRequestHeaders.Referrer = new Uri("http://localhost/kanban");
        Put($"/tarefas/{a.Id}", new { titulo = "Outro título", status = "A fazer", _relacionadas = "1", relacionadas = new[] { 999 } })
            .AssertRedirect("/kanban").AssertSessionHasErrors("relacionadas.0");

        Assert.Equal("Nota de maio", Banco.Tarefas.Single(t => t.Id == a.Id).Titulo);
    }

    [Fact]
    public void Nova_tarefa_ja_nasce_relacionada()
    {
        var a = Tarefa("Nota de maio");

        Post("/tarefas", new { titulo = "Nota de junho", status = "A fazer", _relacionadas = "1", relacionadas = new[] { a.Id } })
            .AssertRedirect("/kanban#editar-2").AssertSessionHasNoErrors();

        var nova = Banco.Tarefas.Single(t => t.Titulo == "Nota de junho");
        Assert.Equal([a.Id], Relacionadas(nova));
        Assert.Equal(["Tarefa aberta.", "Relacionada à tarefa 0001"], Eventos(nova));
    }

    [Fact]
    public void Mencionar_numero_na_conversa_relaciona()
    {
        var (a, b) = (Tarefa("Nota de maio"), Tarefa("Nota de junho"));

        var resposta = PostJson($"/tarefas/{a.Id}/mensagens", new { texto = "Igual à #0002 (ou #2), não à #999 nem a esta, #1. NF&#38; não conta." })
            .AssertCreated()
            .AssertJsonPath("texto", "Igual à #0002 (ou #2), não à #999 nem a esta, #1. NF&#38; não conta.");
        Assert.Equal($"[{{\"id\":{b.Id},\"titulo\":\"Nota de junho\"}}]", resposta.Json("relacionadas")!.ToJsonString());

        Assert.Equal([b.Id], Relacionadas(a));
        Assert.Equal(["Relacionada à tarefa 0002 (mencionada na conversa)"], Eventos(a));
        Assert.Equal(["Relacionada à tarefa 0001 (mencionada na conversa)"], Eventos(b));

        // Mencionar de novo não duplica nem registra outra vez.
        Assert.Empty(PostJson($"/tarefas/{a.Id}/mensagens", new { texto = "De novo #0002" }).Json("relacionadas")!.AsArray());
        Assert.Single(Eventos(a));
    }

    [Fact]
    public void Excluir_uma_tarefa_desfaz_as_relacoes_dela()
    {
        var (a, b) = (Tarefa("Nota de maio"), Tarefa("Nota de junho"));
        Banco.Relacionar(a, b);

        Delete($"/tarefas/{b.Id}").AssertRedirect("/kanban");

        Assert.Empty(Relacionadas(a));
        Get("/kanban?visao=tabela").AssertOk().AssertDontSee("↔");
    }
}
