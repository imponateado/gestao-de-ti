using System.Formats.Tar;
using System.Text;
using System.Text.RegularExpressions;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ZstdSharp;

namespace Gsti.Servicos;

/// <summary>O .env, a pasta que recebe a cópia de segurança feita antes de importar e a dos backups automáticos.</summary>
public record LugaresDoBackup(string Env, string Copias, string Diarios);

/// <summary>
/// O sistema inteiro num .tar.zst: o banco, os anexos e o .env, nos caminhos padrão de src/Gsti (extrair o
/// arquivo lá dentro também restaura). O resto do sistema vem do repositório.
/// </summary>
public partial class Backup(Banco banco, Disco disco, IConfiguration config, LugaresDoBackup lugares, ILogger<Backup> log)
{
    private const string NoBanco = "database/database.sqlite";
    private const string NosAnexos = "storage/app/private";

    /// <summary>Onde ficam o banco e os anexos é de cada máquina: ao importar, valem os daqui, não os do backup.</summary>
    [GeneratedRegex(@"^\s*(DB_DATABASE|STORAGE_PATH)\s*=")]
    private static partial Regex LinhaDestaMaquina();

    public async Task Exportar(Stream destino)
    {
        var copia = Path.GetTempFileName(); // no Linux, só o dono lê
        try
        {
            // O banco antes dos anexos: assim todo anexo que ele cita já está na pasta.
            using (var arquivo = Abrir(copia))
            {
                Conexao().BackupDatabase(arquivo);
            }

            await using var zstd = new CompressionStream(destino);
            await using var tar = new TarWriter(zstd);
            await tar.WriteEntryAsync(copia, NoBanco);

            var env = File.Exists(lugares.Env) ? await File.ReadAllTextAsync(lugares.Env) : "";
            if (ArquivoEnv.Ler(lugares.Env).GetValueOrDefault("APP_KEY") != CifraLaravel.ChaveTexto)
            {
                // A chave veio de uma variável de ambiente: sem ela, os tokens do banco não abrem em outro lugar.
                env += $"\nAPP_KEY={CifraLaravel.ChaveTexto}\n";
            }
            await tar.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, ".env")
            {
                Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(env)),
            });

            if (Directory.Exists(disco.Raiz))
            {
                foreach (var anexo in Directory.EnumerateFiles(disco.Raiz, "*", SearchOption.AllDirectories))
                {
                    await tar.WriteEntryAsync(anexo, $"{NosAnexos}/{Path.GetRelativePath(disco.Raiz, anexo).Replace('\\', '/')}");
                }
            }
        }
        finally
        {
            File.Delete(copia);
        }
    }

    /// <summary>O backup automático de hoje, se ainda não foi feito.</summary>
    public async Task ExportarODoDia()
    {
        var destino = Path.Combine(lugares.Diarios, $"gsti-{Relogio.Hoje:yyyy-MM-dd}.tar.zst");
        if (File.Exists(destino))
        {
            return;
        }

        // shortcut: nenhum backup antigo é apagado; se o disco apertar, guardar só os últimos N dias.
        Directory.CreateDirectory(lugares.Diarios);
        var parcial = destino + ".parcial"; // só ganha o nome final inteiro: se cair no meio, não passa por backup pronto
        await using (var saida = File.Create(parcial))
        {
            await Exportar(saida);
        }
        File.Move(parcial, destino);
    }

    /// <summary>
    /// Troca tudo pelo que está no backup. O arquivo é conferido inteiro antes de qualquer mudança, e o estado
    /// atual é guardado num backup; devolve o caminho dele.
    /// </summary>
    public async Task<string> Importar(Stream arquivo)
    {
        // Ao lado da pasta dos anexos, no mesmo volume: a troca é só renomear.
        var palco = $"{disco.Raiz}-importando-{Guid.NewGuid():N}";
        Directory.CreateDirectory(palco);
        try
        {
            var (bancoNovo, envNovo) = await Conferir(arquivo, palco);

            var seguranca = Path.Combine(lugares.Copias, $"antes-de-importar-{Relogio.Agora:yyyy-MM-dd-HHmmss}.tar.zst");
            await using (var saida = new FileStream(seguranca, FileMode.CreateNew))
            {
                await Exportar(saida);
            }

            await Trocar(palco, bancoNovo, envNovo);
            return seguranca;
        }
        finally
        {
            Directory.Delete(palco, true);
        }
    }

    /// <summary>Extrai e confere: banco que abre e tem administrador (senão ninguém entra depois) e a APP_KEY que decifra os tokens.</summary>
    private async Task<(string Banco, string Env)> Conferir(Stream arquivo, string palco)
    {
        try
        {
            await using (var zstd = new DecompressionStream(arquivo))
            {
                await TarFile.ExtractToDirectoryAsync(zstd, palco, overwriteFiles: false); // recusa caminho fora do palco
            }

            var caminhoDoEnv = Path.Combine(palco, ".env");
            CifraLaravel.Bytes(ArquivoEnv.Ler(caminhoDoEnv).GetValueOrDefault("APP_KEY") ?? "");
            var daqui = File.Exists(lugares.Env) ? await File.ReadAllLinesAsync(lugares.Env) : [];
            var env = (await File.ReadAllLinesAsync(caminhoDoEnv)).Where(l => !LinhaDestaMaquina().IsMatch(l))
                .Concat(daqui.Where(l => LinhaDestaMaquina().IsMatch(l)));

            var caminhoDoBanco = Path.Combine(palco, NoBanco);
            if (!File.Exists(caminhoDoBanco))
            {
                throw new InvalidDataException($"Falta o {NoBanco}.");
            }
            await using var conexao = Abrir(caminhoDoBanco);
            await using var novo = new Banco(new DbContextOptionsBuilder<Banco>().UseSqlite(conexao).Options);
            novo.CriarSeNaoExistir(); // backup de uma versão anterior: atualiza as tabelas
            if (!novo.Pessoas.Any(p => p.Admin && p.Situacao == Pessoa.Ativa))
            {
                throw new InvalidDataException("O banco não tem administrador ativo.");
            }

            return (caminhoDoBanco, string.Join('\n', env) + "\n");
        }
        catch (Exception erro) when (erro is not (OperationCanceledException or BadHttpRequestException))
        {
            log.LogError(erro, "O arquivo enviado não pôde ser lido como backup");
            throw ErroDeValidacao.Com("arquivo", "Este arquivo não pôde ser lido como um backup do sistema. Nada foi alterado.");
        }
    }

    private async Task Trocar(string palco, string bancoNovo, string envNovo)
    {
        var anexosNovos = Path.Combine(palco, NosAnexos);
        var anexosAntigos = Path.Combine(palco, "antigos");
        Directory.CreateDirectory(anexosNovos); // backup sem nenhum anexo
        var envAntigo = File.Exists(lugares.Env) ? await File.ReadAllTextAsync(lugares.Env) : "";
        try
        {
            await File.WriteAllTextAsync(lugares.Env, envNovo);
            if (Directory.Exists(disco.Raiz))
            {
                Directory.Move(disco.Raiz, anexosAntigos);
            }
            Directory.Move(anexosNovos, disco.Raiz);

            // O banco por último: é uma transação só, então ou troca inteiro ou não muda nada.
            using var origem = Abrir(bancoNovo);
            await banco.Database.ExecuteSqlRawAsync("pragma busy_timeout = 5000"); // espera quem estiver gravando
            origem.BackupDatabase(Conexao());
        }
        catch
        {
            if (Directory.Exists(anexosAntigos))
            {
                if (Directory.Exists(disco.Raiz))
                {
                    Directory.Delete(disco.Raiz, true);
                }
                Directory.Move(anexosAntigos, disco.Raiz);
            }
            await File.WriteAllTextAsync(lugares.Env, envAntigo);
            throw;
        }

        banco.ChangeTracker.Clear();
        // Como na subida, variável de ambiente de verdade vale mais que o .env.
        foreach (var (chave, valor) in ArquivoEnv.Ler(lugares.Env).Where(p => Environment.GetEnvironmentVariable(p.Key) is null))
        {
            config[chave] = valor;
        }
        CifraLaravel.Configurar(config["APP_KEY"]!);
    }

    private SqliteConnection Conexao()
    {
        banco.Database.OpenConnection();
        return (SqliteConnection)banco.Database.GetDbConnection();
    }

    // Sem pool: no Windows, a conexão guardada impediria de apagar o arquivo.
    private static SqliteConnection Abrir(string caminho)
    {
        var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = caminho, Pooling = false }.ToString());
        conexao.Open();
        return conexao;
    }
}

/// <summary>
/// O backup automático: à meia-noite, dentro do próprio site. Com o sistema desligado nessa hora, sai quando ele subir.
/// </summary>
public class BackupAgendado(IServiceProvider servicos, ILogger<BackupAgendado> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        // Olha a cada minuto em vez de dormir até a meia-noite: assim vale também se a máquina suspender ou o relógio mudar.
        using var relogio = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            do
            {
                try
                {
                    using var escopo = servicos.CreateScope();
                    await escopo.ServiceProvider.GetRequiredService<Backup>().ExportarODoDia();
                }
                catch (Exception erro) when (erro is not OperationCanceledException)
                {
                    log.LogError(erro, "O backup automático falhou; nova tentativa em uma hora");
                    await Task.Delay(TimeSpan.FromHours(1), parar);
                }
            }
            while (await relogio.WaitForNextTickAsync(parar));
        }
        catch (OperationCanceledException)
        {
            // O site está desligando: não é erro.
        }
    }
}
