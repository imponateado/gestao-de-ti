using Microsoft.Data.Sqlite;

namespace Gsti.Testes;

public class BackupTest : TesteBase
{
    [Fact]
    public async Task Admin_baixa_uma_copia_do_banco_com_os_dados()
    {
        EntrarComo();
        CriarTarefa("Tarefa do backup");
        Get("/configuracoes/aparencia").AssertSee("href=\"/configuracoes/backup\"", false);
        Get("/configuracoes/backup").AssertOk().AssertSee("Baixar backup do banco");

        var resposta = Get("/configuracoes/backup/banco.sqlite").AssertOk();
        Assert.StartsWith("attachment", resposta.Http.Content.Headers.ContentDisposition?.ToString());
        var arquivo = Path.Combine(Path.GetTempPath(), $"teste-backup-{Guid.NewGuid():N}.sqlite");
        await File.WriteAllBytesAsync(arquivo, await resposta.Http.Content.ReadAsByteArrayAsync());
        try
        {
            await using var conexao = new SqliteConnection($"Data Source={arquivo};Pooling=False");
            conexao.Open();
            var comando = conexao.CreateCommand();
            comando.CommandText = "select titulo from tarefas";
            Assert.Equal("Tarefa do backup", comando.ExecuteScalar());
        }
        finally
        {
            File.Delete(arquivo);
        }
    }

    [Fact]
    public void So_administrador_faz_backup()
    {
        EntrarComo("Gil", "gil@exemplo.com", "Gestor", admin: false);
        Get("/configuracoes/aparencia").AssertDontSee("href=\"/configuracoes/backup\"", false);
        Get("/configuracoes/backup").AssertForbidden();
        Get("/configuracoes/backup/banco.sqlite").AssertForbidden();
    }
}
