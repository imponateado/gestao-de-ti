using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gsti.Testes;

/// <summary>Configurações → IA: a chave de acesso que uma IA de terceiros usa no lugar do login.</summary>
public class ChaveDeAcessoTest : TesteBase
{
    private string CriarChave()
    {
        var resposta = Post("/configuracoes/ia/chaves", new { nome = "Claude Code" }).AssertRedirect("/configuracoes/ia");
        return resposta.Flash!["chave"]!.GetValue<string>();
    }

    /// <summary>Daqui em diante as requisições vão com a chave.</summary>
    private void UsarChave(string? chave)
    {
        Cliente.DefaultRequestHeaders.Remove("Authorization");
        if (chave is not null) Cliente.DefaultRequestHeaders.Add("Authorization", $"Bearer {chave}");
    }

    [Fact]
    public void A_chave_aparece_uma_vez_com_o_prompt_e_no_banco_fica_so_o_hash()
    {
        EntrarComo(admin: false, papel: "Analista");
        Get("/configuracoes/ia").AssertOk().AssertSee("O Assistente foi removido").AssertSee("http://localhost/rotas").AssertSee("Bearer SUA_CHAVE");
        Post("/configuracoes/ia/chaves", new { nome = "" }).AssertSessionHasErrors("nome");

        var chave = CriarChave();
        Get("/configuracoes/ia").AssertSee($"Bearer {chave}").AssertSee("Claude Code");
        Get("/configuracoes/ia").AssertDontSee(chave);
        Assert.Equal(Texto.Sha256(chave), Banco.ChavesDeAcesso.Single().Hash);
    }

    [Fact]
    public void Age_como_a_pessoa_com_as_permissoes_dela_e_recebe_os_erros_em_json()
    {
        var eu = EntrarComo(admin: false, papel: "Analista");
        var chave = CriarChave();
        Sair();
        UsarChave(chave);

        Post("/tarefas", new { titulo = "" }).AssertUnprocessable().AssertJsonValidationErrors("titulo");
        Post("/tarefas", new { titulo = "Da IA", status = "A fazer" }).AssertRedirect("/kanban#editar-1");
        var tarefa = Banco.Tarefas.Single();
        Assert.Equal(eu.Id, tarefa.CriadorId);
        Get("/kanban?visao=tabela").AssertOk().AssertSee("Da IA");
        PutJson($"/tarefas/{tarefa.Id}", new { status = "Concluída" }).AssertOk();
        Assert.Equal("Da IA", Banco.Tarefas.Single(t => t.Status == "Concluída").Titulo);
        Get("/configuracoes/logo").AssertForbidden(); // só administradores

        // A chave vale por requisição: sem ela, ninguém está logado.
        UsarChave(null);
        Assert.Null(Logado());
    }

    [Fact]
    public void Nem_a_de_um_administrador_alcanca_credenciais_backup_ou_quem_entra_no_sistema()
    {
        var eu = EntrarComo();
        var outra = CriarPessoa("Outra", "outra@exemplo.com");
        var chave = CriarChave();
        UsarChave(chave);

        foreach (var caminho in new[] { "/configuracoes/ia", "/configuracoes/senha", "/configuracoes/passkeys", "/configuracoes/conexoes", "/Configuracoes/Backup.tar.zst", "/configuracoes/backup/", "/user/passkeys/options" })
        {
            Get(caminho).AssertForbidden();
        }
        Post("/configuracoes/ia/chaves", new { nome = "Outra chave" }).AssertForbidden();
        Put("/configuracoes/senha", new { senha = "cavalo-bateria-42", senha_confirmation = "cavalo-bateria-42" }).AssertForbidden();
        Post($"/pessoas/{outra.Id}/convite").AssertForbidden();
        Post("/pessoas", new { nome = "Nova", email = "nova@exemplo.com", papel = "Gestor", admin = true }).AssertForbidden();
        Put($"/pessoas/{outra.Id}", new { nome = "Outra", email = "outra@exemplo.com", papel = "Gestor", admin = true }).AssertForbidden();
        Post($"/pessoas/{outra.Id}", new { _method = "PUT", nome = "Outra", email = "outra@exemplo.com", papel = "Gestor", admin = true }).AssertForbidden();
        Post("/papeis", new { nome = "Novo" }).AssertForbidden();
        Get("/pessoas").AssertOk().AssertSee("outra@exemplo.com");
        Assert.Equal(eu.Id, Banco.Pessoas.Single(p => p.Admin).Id);

        Get("/rotas").AssertOk().AssertSee("POST /tarefas\n", false).AssertSee("PUT /tarefas/{id:int}", false).AssertSee("GET /pessoas", false)
            .AssertDontSee("POST /pessoas", false).AssertDontSee("/convite", false).AssertDontSee("/configuracoes/backup", false)
            .AssertDontSee("/configuracoes/ia", false).AssertDontSee("/passkeys", false).AssertDontSee("/entrar", false);
    }

    [Fact]
    public void Chave_revogada_ou_errada_da_401_mesmo_com_login_e_a_de_outra_pessoa_nao_se_revoga()
    {
        EntrarComo();
        var chave = CriarChave();
        var id = Banco.ChavesDeAcesso.Single().Id;

        Entrar(CriarPessoa("Outra", "outra@exemplo.com"));
        Get("/configuracoes/ia").AssertDontSee("Claude Code</td>", false);
        Delete($"/configuracoes/ia/chaves/{id}").AssertNotFound();

        UsarChave("errada");
        Get("/kanban").AssertStatus(401);
        UsarChave(chave);
        Get("/kanban").AssertOk();

        UsarChave(null);
        Entrar(Banco.Pessoas.Single(p => p.Admin));
        Delete($"/configuracoes/ia/chaves/{id}").AssertRedirect("/configuracoes/ia");
        UsarChave(chave);
        Get("/kanban").AssertStatus(401);
    }

    [Fact]
    public void Excluir_a_pessoa_destroi_as_chaves_e_inativa_nao_entra()
    {
        var dona = EntrarComo("Dona", "dona@exemplo.com", admin: false);
        var chave = CriarChave();
        Banco.Pessoas.Where(p => p.Id == dona.Id).ExecuteUpdate(s => s.SetProperty(p => p.Situacao, Pessoa.Pendente));
        UsarChave(chave);
        Get("/kanban").AssertStatus(401);

        UsarChave(null);
        Banco.Pessoas.Where(p => p.Id == dona.Id).ExecuteUpdate(s => s.SetProperty(p => p.Situacao, Pessoa.Ativa));
        EntrarComo();
        Delete($"/pessoas/{dona.Id}").AssertRedirect("/pessoas");
        Assert.Empty(Banco.ChavesDeAcesso);
    }

    /// <summary>Os testes rodam sem o filtro de CSRF; aqui ele é chamado à mão.</summary>
    [Fact]
    public async Task O_csrf_so_e_dispensado_com_uma_chave_valida()
    {
        EntrarComo();
        var chave = CriarChave();

        async Task<IActionResult?> Conferir(string metodo, string? autorizacao)
        {
            var http = new DefaultHttpContext { RequestServices = Fabrica.Services.CreateScope().ServiceProvider };
            http.Request.Method = metodo;
            http.Request.Headers.Authorization = autorizacao;
            Autenticacao.LerChave(http);
            var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
            await new ConferirCsrf(Servico<IAntiforgery>()).OnAuthorizationAsync(contexto);
            return contexto.Result;
        }

        Assert.Null(await Conferir("GET", null));
        Assert.IsType<AntiforgeryValidationFailedResult>(await Conferir("POST", null));
        Assert.IsType<AntiforgeryValidationFailedResult>(await Conferir("POST", "Bearer errada"));
        Assert.Null(await Conferir("POST", $"Bearer {chave}"));
    }

    [Fact]
    public void Banco_antigo_perde_as_tabelas_do_assistente_e_ganha_a_das_chaves()
    {
        EntrarComo();
        CriarTarefa("Continua aqui");
        Banco.Database.ExecuteSqlRaw("""
            drop table chaves_de_acesso;
            create table configuracao_da_llm ("id" integer primary key, "chave" text);
            create table conversas_do_assistente ("id" integer primary key, "pessoa_id" integer references pessoas ("id") on delete cascade);
            create table mensagens_do_assistente ("id" integer primary key, "conversa_id" integer references conversas_do_assistente ("id") on delete cascade);
            insert into configuracao_da_llm values (1, 'x');
            insert into conversas_do_assistente select 1, id from pessoas limit 1;
            insert into mensagens_do_assistente values (1, 1);
            """);

        Banco.CriarSeNaoExistir();
        Banco.CriarSeNaoExistir();

        foreach (var tabela in new[] { "configuracao_da_llm", "conversas_do_assistente", "mensagens_do_assistente" })
        {
            Assert.False(Banco.TemTabela(tabela));
        }
        Assert.Equal("Continua aqui", Banco.Tarefas.Single().Titulo);
        CriarChave();
        Assert.Throws<DbUpdateException>(() =>
        {
            var igual = Banco.ChavesDeAcesso.AsNoTracking().Single();
            Banco.ChavesDeAcesso.Add(new ChaveDeAcesso { PessoaId = igual.PessoaId, Nome = "Repetida", Hash = igual.Hash });
            Banco.SaveChanges();
        });
    }
}
