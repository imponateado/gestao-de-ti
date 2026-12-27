using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Gsti.Modelos;
using Gsti.Servicos.Email;

namespace Gsti.Servicos;

/// <summary>O estilo do DiceBear das fotos de todo mundo: ao subir, um ponto sorteado da lista; a cada 20 minutos, o seguinte.</summary>
public class EstiloDosAvatares(IHttpClientFactory fabrica, ILogger<EstiloDosAvatares> log) : BackgroundService
{
    private bool _comecou;

    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        using var relogio = new PeriodicTimer(TimeSpan.FromMinutes(20));
        try
        {
            do
            {
                await Trocar(parar);
            }
            while (await relogio.WaitForNextTickAsync(parar));
        }
        catch (OperationCanceledException)
        {
            // O site está desligando: não é erro.
        }
    }

    public async Task Trocar(CancellationToken parar = default)
    {
        try
        {
            var json = await fabrica.CreateClient(Provedores.ClienteHttp).GetStringAsync("https://api.dicebear.com/10.x", parar);
            // O nome vem de fora e entra numa URL dentro do CSS: só letras, números e hífen.
            var estilos = JsonNode.Parse(json)!["styles"]!.AsArray().Select(e => e!.GetValue<string>())
                .Where(e => Regex.IsMatch(e, @"\A[a-z0-9-]+\z")).ToArray();
            var posicao = _comecou ? Array.IndexOf(estilos, Pessoa.EstiloDoAvatar) + 1 : Random.Shared.Next(estilos.Length);
            Pessoa.EstiloDoAvatar = estilos[posicao % estilos.Length];
            _comecou = true;
        }
        catch (Exception erro) when (!parar.IsCancellationRequested)
        {
            log.LogWarning("Não deu para trocar o estilo dos avatares, fica o atual: {Erro}", erro.Message);
        }
    }
}
