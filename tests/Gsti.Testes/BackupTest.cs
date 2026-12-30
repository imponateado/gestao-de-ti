using System.Net.Http.Headers;
using System.Text;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class BackupTest : TesteBase
{
    private const string OutraChave = "base64:HxwdHhsaGRgXFhUUExIREA8ODQwLCgkIBwYFBAMCAQA=";

    private string Env => Path.Combine(Fabrica.PastaDoBackup, ".env");
    private string Anexo => Path.Combine(Disco, "anexos", "1", "foto.png");

    public BackupTest() => _ = Cliente; // sobe o app, que cria a pasta do backup

    private byte[] Exportar()
    {
        var resposta = Get("/configuracoes/backup.tar.zst").AssertOk().AssertHeader("Content-Type", "application/zstd");
        return resposta.Http.Content.ReadAsByteArrayAsync().Result;
    }

    private HttpResponseMessage Importar(byte[] arquivo)
    {
        var pedido = new HttpRequestMessage(HttpMethod.Put, "/configuracoes/backup") { Content = new ByteArrayContent(arquivo) };
        pedido.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zstd");
        pedido.Headers.Accept.ParseAdd("application/json");
        var resposta = Cliente.SendAsync(pedido).GetAwaiter().GetResult();
        Banco.ChangeTracker.Clear();
        return resposta;
    }

    private void GravarAnexo(string conteudo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Anexo)!);
        File.WriteAllText(Anexo, conteudo);
    }

    [Fact]
    public void Importar_devolve_banco_anexos_e_env_como_estavam_no_backup()
    {
        var eu = EntrarComo();
        File.WriteAllText(Env, $"APP_KEY={Fabrica.ChaveDeTeste}\nGOOGLE_CLIENT_ID=do-backup\nDB_DATABASE=/de/outra/maquina.sqlite\n");
        GravarAnexo("original");
        CriarTarefa("Do backup");
        Banco.Conexoes.Add(new Conexao { PessoaId = eu.Id, Provedor = "google", IdExterno = "g-1", Token = "segredo" });
        Banco.SaveChanges();
        var backup = Exportar();

        // Depois do backup, tudo muda, inclusive a APP_KEY.
        CriarTarefa("Depois do backup");
        GravarAnexo("trocado");
        File.WriteAllText(Path.Combine(Disco, "sobra.txt"), "x");
        File.WriteAllText(Env, $"APP_KEY={OutraChave}\nSTORAGE_PATH=/daqui\n");
        CifraLaravel.Configurar(OutraChave);

        Assert.Equal(204, (int)Importar(backup).StatusCode);

        Assert.Equal(["Do backup"], Banco.Tarefas.Select(t => t.Titulo).ToList());
        Assert.Equal("original", File.ReadAllText(Anexo));
        Assert.False(File.Exists(Path.Combine(Disco, "sobra.txt")));
        var env = ArquivoEnv.Ler(Env);
        Assert.Equal("do-backup", env["GOOGLE_CLIENT_ID"]);
        Assert.Equal("/daqui", env["STORAGE_PATH"]);
        Assert.False(env.ContainsKey("DB_DATABASE"));
        // A chave do backup já vale, sem reiniciar.
        Assert.Equal("segredo", Banco.Conexoes.Single().Token);
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(Disco)!, Path.GetFileName(Disco) + "-importando-*"));

        // O que havia antes ficou guardado, e também é um backup que se importa.
        var antes = Directory.GetFiles(Fabrica.PastaDoBackup, "antes-de-importar-*.tar.zst").Single();
        var copia = File.ReadAllBytes(antes);
        File.Delete(antes); // o nome vai até o segundo: a segunda importação pode cair no mesmo
        Assert.Equal(204, (int)Importar(copia).StatusCode);
        Assert.Equal(2, Banco.Tarefas.Count());
        Assert.Equal("trocado", File.ReadAllText(Anexo));
        Assert.Equal(OutraChave, CifraLaravel.ChaveTexto);
    }

    [Fact]
    public void Arquivo_que_nao_e_backup_e_recusado_sem_mudar_nada()
    {
        EntrarComo();
        File.WriteAllText(Env, $"APP_KEY={Fabrica.ChaveDeTeste}\n");
        GravarAnexo("original");
        CriarTarefa("Fica");
        var backup = Exportar();

        foreach (var ruim in new[] { [], Encoding.UTF8.GetBytes("não é zstd"), backup[..(backup.Length / 2)] })
        {
            var resposta = Importar(ruim);
            Assert.Equal(422, (int)resposta.StatusCode);
            Assert.Contains("arquivo", resposta.Content.ReadAsStringAsync().Result);
        }

        Assert.Equal("Fica", Banco.Tarefas.Single().Titulo);
        Assert.Equal("original", File.ReadAllText(Anexo));
        Assert.Empty(Directory.GetFiles(Fabrica.PastaDoBackup, "antes-de-importar-*"));
    }

    [Fact]
    public void Backup_sem_administrador_ativo_e_recusado()
    {
        var eu = EntrarComo();
        Banco.Pessoas.Where(p => p.Id == eu.Id).ExecuteUpdate(p => p.SetProperty(x => x.Situacao, Pessoa.Pendente));
        using var arquivo = new MemoryStream();
        Servico<Gsti.Servicos.Backup>().Exportar(arquivo).GetAwaiter().GetResult();
        Banco.Pessoas.Where(p => p.Id == eu.Id).ExecuteUpdate(p => p.SetProperty(x => x.Situacao, Pessoa.Ativa));

        Assert.Equal(422, (int)Importar(arquivo.ToArray()).StatusCode);
    }

    [Fact]
    public void Se_o_banco_nao_troca_anexos_e_env_voltam()
    {
        EntrarComo();
        File.WriteAllText(Env, $"APP_KEY={Fabrica.ChaveDeTeste}\n");
        GravarAnexo("do backup");
        var backup = Exportar();
        GravarAnexo("atual");
        var envAtual = $"APP_KEY={Fabrica.ChaveDeTeste}\nGSTI_ESTILO=classico\n";
        File.WriteAllText(Env, envAtual);

        // Com uma transação aberta na mesma conexão, o SQLite se recusa a trocar o banco.
        Banco.Database.OpenConnection();
        Banco.Database.ExecuteSqlRaw("begin");
        Assert.ThrowsAny<Exception>(() => Importar(backup));
        Banco.Database.ExecuteSqlRaw("rollback");

        Assert.Equal("atual", File.ReadAllText(Anexo));
        Assert.Equal(envAtual, File.ReadAllText(Env));
    }

    [Fact]
    public async Task Backup_do_dia_e_feito_uma_vez_so_e_da_para_importar()
    {
        EntrarComo();
        CriarTarefa("De ontem para hoje");
        var pasta = Directory.CreateDirectory(Path.Combine(Fabrica.PastaDoBackup, "BkpGTI")).FullName;
        var destino = Path.Combine(pasta, $"gsti-{Relogio.Hoje:yyyy-MM-dd}.tar.zst");
        File.WriteAllText(destino + ".parcial", "sobra de uma queda no meio");
        var servico = Servico<Gsti.Servicos.Backup>();

        await servico.ExportarODoDia();
        Assert.Equal([destino], Directory.GetFiles(pasta));
        var backup = File.ReadAllBytes(destino);

        CriarTarefa("Depois do backup");
        await servico.ExportarODoDia();
        Assert.Equal(backup, File.ReadAllBytes(destino));

        Assert.Equal(204, (int)Importar(backup).StatusCode);
        Assert.Equal("De ontem para hoje", Banco.Tarefas.Single().Titulo);
    }

    [Fact]
    public void So_administradores_veem_exportam_e_importam()
    {
        EntrarComo(admin: false);
        Get("/configuracoes/aparencia").AssertDontSee("href=\"/configuracoes/backup\"", false);
        Get("/configuracoes/backup").AssertForbidden();
        Get("/configuracoes/backup.tar.zst").AssertForbidden();
        Assert.Equal(403, (int)Importar([]).StatusCode);

        EntrarComo(email: "outro@teste.com");
        Get("/configuracoes/aparencia").AssertSee("href=\"/configuracoes/backup\"", false);
        Get("/configuracoes/backup").AssertOk().AssertSee("Exportar backup");
    }

    [Fact]
    public void Login_antigo_nao_vira_a_pessoa_que_tem_o_mesmo_id_no_backup()
    {
        var eu = EntrarComo();
        var backup = Exportar();
        Banco.Pessoas.Where(p => p.Id == eu.Id).ExecuteUpdate(p => p.SetProperty(x => x.CreatedAt, new DateTime(2020, 1, 2)));
        Entrar(eu = Banco.Pessoas.Single(p => p.Id == eu.Id));
        Assert.Equal(eu.Id, Logado());

        Assert.Equal(204, (int)Importar(backup).StatusCode);

        Assert.Null(Logado());
    }

    [Fact]
    public void Cookie_de_antes_da_data_de_criacao_continua_valendo_e_e_renovado()
    {
        var pessoa = CriarPessoa("Ana", "ana@teste.com");
        Get($"/_teste/entrar-antigo/{pessoa.Id}");

        var resposta = Get("/_teste/eu");
        Assert.Equal(pessoa.Id.ToString(), resposta.Corpo);
        Assert.Contains("expires=", resposta.Cabecalho("Set-Cookie")); // continua "lembrado"
        Assert.Equal(pessoa.Id, Logado());
        Assert.Null(Get("/_teste/eu").Cabecalho("Set-Cookie"));
    }
}
