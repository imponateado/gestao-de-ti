using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.EntityFrameworkCore;

namespace Gsti;

/// <summary>Os comandos de terminal (os "php artisan gsti:..."), rodados com "dotnet run -- gsti:..."</summary>
public static class Comandos
{
    public static async Task<int> Executar(IServiceProvider servicos, string comando, string[] argumentos, TextWriter? saida = null, TextReader? entrada = null)
    {
        saida ??= Console.Out;
        entrada ??= Console.In;
        using var escopo = servicos.CreateScope();
        var provedor = escopo.ServiceProvider;

        switch (comando)
        {
            case "gsti:admin":
                return Admin(provedor.GetRequiredService<Banco>(), provedor.GetRequiredService<IConfiguration>(), argumentos, saida, entrada);
            case "gsti:buscar-emails":
                return await BuscarEmails(provedor.GetRequiredService<Banco>(), provedor.GetRequiredService<RecebimentoDeEmails>(), saida);
            default:
                await saida.WriteLineAsync($"Comando desconhecido: {comando}. Existem: gsti:admin e gsti:buscar-emails.");
                return 1;
        }
    }

    /// <summary>
    /// gsti:admin {email?} {--nome=}: cria um administrador (ou promove uma pessoa) e mostra um link de
    /// acesso para cadastrar a passkey. É como nasce o primeiro acesso, e a saída de emergência se o único
    /// administrador perder o aparelho.
    /// </summary>
    private static int Admin(Banco banco, IConfiguration config, string[] argumentos, TextWriter saida, TextReader entrada)
    {
        string Perguntar(string pergunta)
        {
            saida.Write($"{pergunta}: ");
            return entrada.ReadLine()?.Trim() ?? "";
        }

        var email = argumentos.FirstOrDefault(a => !a.StartsWith("--")) ?? Perguntar("E-mail");
        var pessoa = banco.Pessoas.FirstOrDefault(p => p.Email == email);
        var nome = argumentos.FirstOrDefault(a => a.StartsWith("--nome="))?[7..] ?? pessoa?.Nome ?? Perguntar("Nome");

        var formulario = new Entrada();
        formulario.Mesclar("email", email);
        formulario.Mesclar("nome", nome);
        var validador = new Validador(formulario)
            .Campo("email", Validador.Obrigatorio, Validador.Email)
            .Campo("nome", Validador.Obrigatorio, Validador.Max(120));
        if (validador.Erros.Count > 0)
        {
            foreach (var erro in validador.Erros.Values.SelectMany(l => l))
            {
                saida.WriteLine(erro);
            }

            return 1;
        }

        if (pessoa is not null)
        {
            pessoa.Nome = nome;
            pessoa.Situacao = Pessoa.Ativa;
            pessoa.Admin = true;
            saida.WriteLine($"{nome} agora é administrador.");
        }
        else
        {
            pessoa = new Pessoa
            {
                Nome = nome,
                Email = email,
                Papel = banco.PapeisEmOrdem().FirstOrDefault()?.Nome ?? "Administrador",
                Situacao = Pessoa.Ativa,
                Admin = true,
            };
            banco.Pessoas.Add(pessoa);
            saida.WriteLine($"Administrador {nome} criado.");
        }
        banco.SaveChanges();

        var link = pessoa.GerarConvite(config["APP_URL"] ?? "http://localhost:8000");
        banco.SaveChanges();
        saida.WriteLine($"Abra este link no navegador para cadastrar a passkey (uso único, vale {Pessoa.HorasDoConvite} horas):");
        saida.WriteLine(link);
        return 0;
    }

    /// <summary>
    /// gsti:buscar-emails: lê as caixas conectadas (só as que têm pasta) e registra o que chegou. E-mail novo
    /// vai para a revisão; resposta de conversa que já é tarefa entra nela.
    /// </summary>
    private static async Task<int> BuscarEmails(Banco banco, RecebimentoDeEmails recebimento, TextWriter saida)
    {
        var conexoes = banco.Conexoes.Include(c => c.Pessoa).Where(c => c.Pasta != null).ToList().Where(c => c.BuscaEmails());
        foreach (var conexao in conexoes)
        {
            var novos = await recebimento.Buscar(conexao);
            var conta = $"{Conexao.Provedores[conexao.Provedor]} de {conexao.Pessoa?.Nome}";
            await saida.WriteLineAsync(conexao.ErroDeBusca is not null ? $"{conta}: {conexao.ErroDeBusca}" : $"{conta}: {novos} e-mail(s) novo(s).");
        }

        return 0;
    }
}

/// <summary>A agenda (o schedule:work do Laravel): busca os e-mails a cada 5 minutos, dentro do próprio site.</summary>
public class BuscaAgendada(IServiceProvider servicos, ILogger<BuscaAgendada> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        using var relogio = new PeriodicTimer(TimeSpan.FromMinutes(5));
        try
        {
            while (await relogio.WaitForNextTickAsync(parar))
            {
                try
                {
                    await Comandos.Executar(servicos, "gsti:buscar-emails", [], TextWriter.Null);
                }
                catch (Exception erro) when (erro is not OperationCanceledException)
                {
                    log.LogError(erro, "A busca agendada de e-mails falhou");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // O site está desligando: não é erro.
        }
    }
}
