using System.Text.Json;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// O Assistente (só administradores): conversas com a LLM, que usa o sistema pelas rotas dele. Cada alteração
/// que ela pede fica pendente até a pessoa autorizar ou recusar (PUT na mensagem).
/// </summary>
[Pode("administrar")]
public class AssistenteController(Assistente assistente) : ControladorBase
{
    public record Tela(List<ConversaDoAssistente> Conversas, ConversaDoAssistente? Atual, bool Configurada);

    [HttpGet("/assistente")]
    public IActionResult Index() => Mostrar(null);

    [HttpGet("/assistente/conversas/{id:int}")]
    public IActionResult Conversa(int id) => Dono(id) is { } conversa ? Mostrar(conversa) : NotFound();

    [HttpPost("/assistente/conversas")]
    public async Task<IActionResult> Criar()
    {
        var (mensagem, arquivos) = await LerMensagem();
        var texto = mensagem.Conteudo!;
        var conversa = new ConversaDoAssistente { PessoaId = Eu.Id, Titulo = texto.Length > 60 ? texto[..60] + "…" : texto };
        conversa.Mensagens.Add(mensagem);
        Banco.ConversasDoAssistente.Add(conversa);
        Banco.SaveChanges();
        assistente.Lembrar(mensagem, arquivos);
        return await Continuar(conversa, () => assistente.Responder(conversa, Eu, HttpContext));
    }

    [HttpPost("/assistente/conversas/{id:int}/mensagens")]
    public async Task<IActionResult> Escrever(int id)
    {
        if (Dono(id) is not { } conversa) return NotFound();
        if (conversa.TemPendente())
        {
            throw ErroDeValidacao.Com("texto", "Autorize ou recuse a alteração pendente antes de continuar.");
        }

        var (mensagem, arquivos) = await LerMensagem();
        conversa.Mensagens.Add(mensagem);
        Banco.SaveChanges();
        assistente.Lembrar(mensagem, arquivos);
        return await Continuar(conversa, () => assistente.Responder(conversa, Eu, HttpContext));
    }

    /// <summary>Autorizar ou recusar a alteração que a LLM pediu.</summary>
    [HttpPut("/assistente/mensagens/{id:int}")]
    public async Task<IActionResult> Decidir(int id)
    {
        var entrada = await LerEntrada();
        new Validador(entrada)
            .Campo("situacao", Validador.Obrigatorio, Validador.Em([MensagemDoAssistente.Autorizada, MensagemDoAssistente.Recusada]))
            .Validar();
        var pedido = Banco.MensagensDoAssistente.FirstOrDefault(m => m.Id == id);
        if (pedido is null || Dono(pedido.ConversaId) is not { } conversa) return NotFound();
        if (pedido.Situacao != MensagemDoAssistente.Pendente) return Voltar(Endereco(conversa), "Esta alteração já foi decidida.");

        return await Continuar(conversa, () => assistente.Decidir(conversa, pedido, entrada.Texto("situacao") == MensagemDoAssistente.Autorizada, Eu, HttpContext));
    }

    [HttpDelete("/assistente/conversas/{id:int}")]
    public IActionResult Excluir(int id)
    {
        if (Dono(id) is not { } conversa) return NotFound();
        Banco.Excluir(conversa);
        Banco.SaveChanges();
        return Voltar("/assistente", "Conversa excluída.");
    }

    private IActionResult Mostrar(ConversaDoAssistente? atual) => View("~/Views/Assistente/Index.cshtml", new Tela(
        Banco.ConversasDoAssistente.Where(c => c.PessoaId == Eu.Id).OrderByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id).ToList(),
        atual,
        Banco.ConfiguracoesDaLlm.Any(c => c.Chave != null)));

    /// <summary>A conversa, se for da pessoa (com as mensagens); a de outra pessoa responde 404, como se não existisse.</summary>
    private ConversaDoAssistente? Dono(int id) =>
        Banco.ConversasDoAssistente.Include(c => c.Mensagens).FirstOrDefault(c => c.Id == id && c.PessoaId == Eu.Id);

    /// <summary>
    /// A mensagem da pessoa: texto, arquivos ou os dois. No banco ficam só o texto e os nomes; o conteúdo dos
    /// arquivos vai para a memória (Assistente.Lembrar) depois de gravada a mensagem.
    /// </summary>
    private async Task<(MensagemDoAssistente Mensagem, List<ArquivoLido> Arquivos)> LerMensagem()
    {
        var entrada = await LerEntrada();
        var arquivos = MensagemController.Arquivos(entrada);
        var validador = new Validador(entrada).Campo("texto", Validador.ObrigatorioSemArquivos("anexos"), Validador.ComoTexto, Validador.Max(20000));
        MensagemController.ValidarAnexos(validador, arquivos);
        validador.Validar();

        var lidos = new List<ArquivoLido>();
        foreach (var arquivo in arquivos)
        {
            using var conteudo = new MemoryStream();
            await arquivo.CopyToAsync(conteudo);
            lidos.Add(LeitorDeArquivos.Ler(arquivo.FileName, conteudo.ToArray(), LeitorDeArquivos.MaximoDeCaracteres / arquivos.Count));
        }

        var texto = entrada.Texto("texto")?.Trim() ?? "";
        if (arquivos.Count > 0) texto = $"{texto}\n\nAnexos: {string.Join(", ", arquivos.Select(a => a.FileName))}".Trim();
        return (new() { Papel = "user", Conteudo = texto }, lidos);
    }

    private static string Endereco(ConversaDoAssistente conversa) => $"/assistente/conversas/{conversa.Id}#fim";

    /// <summary>Roda a LLM; se ela falhar, o que já foi gravado fica e a pessoa vê o erro (e pode mandar de novo).</summary>
    private async Task<IActionResult> Continuar(ConversaDoAssistente conversa, Func<Task> passo)
    {
        string? aviso = null;
        try
        {
            await passo();
        }
        catch (Exception erro) when (erro is ErroDaLlm or HttpRequestException or TaskCanceledException or JsonException)
        {
            aviso = erro is TaskCanceledException ? "A LLM demorou demais para responder." : erro.Message;
        }

        conversa.UpdatedAt = Relogio.Agora;
        Banco.SaveChanges();
        return Voltar(Endereco(conversa), aviso);
    }
}

/// <summary>Configurações → LLM (só administradores): provedor, modelo e chave de API, uma para o sistema todo.</summary>
[Pode("administrar")]
public class ConfiguracaoDaLlmController : ControladorBase
{
    [HttpGet("/configuracoes/llm")]
    public IActionResult Editar() => View("~/Views/Configuracoes/Llm.cshtml", Banco.ConfiguracoesDaLlm.FirstOrDefault() ?? new ConfiguracaoDaLlm());

    [HttpPut("/configuracoes/llm")]
    public async Task<IActionResult> Atualizar()
    {
        var entrada = await LerEntrada();
        var config = Banco.ConfiguracoesDaLlm.FirstOrDefault() ?? Banco.ConfiguracoesDaLlm.Add(new ConfiguracaoDaLlm()).Entity;
        var outro = entrada.Texto("provedor") == ConfiguracaoDaLlm.Outro;
        var validador = new Validador(entrada)
            .Campo("provedor", Validador.Obrigatorio, Validador.Em(ConfiguracaoDaLlm.Provedores.Keys))
            .Campo("endereco", outro ? [Validador.Obrigatorio, Validador.Formato(@"^https?://[^\s]+$"), Validador.Max(500)] : [Validador.Max(500)])
            .Campo("modelo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(200))
            // Chave em branco mantém a que já está salva.
            .Campo("chave", config.Chave is null ? [Validador.Obrigatorio, Validador.Max(500)] : [Validador.Max(500)]);
        // Senão a chave de um provedor seria enviada a outro.
        if (config.Chave is not null && entrada.Texto("chave") is null
            && (entrada.Texto("provedor") != config.Provedor || outro && entrada.Texto("endereco") != config.Endereco))
        {
            validador.Falhar("chave", "Para trocar o provedor ou o endereço, digite também a chave de API dele.");
        }
        validador.Validar();

        config.Provedor = entrada.Texto("provedor")!;
        config.Endereco = outro ? entrada.Texto("endereco") : null;
        config.Modelo = entrada.Texto("modelo")!.Trim();
        config.Chave = entrada.Texto("chave")?.Trim() ?? config.Chave;
        Banco.SaveChanges();
        return Voltar("/configuracoes/llm", "LLM salva.");
    }

    /// <summary>Apaga só a chave: o provedor e o modelo ficam, e o Assistente para até alguém salvar outra.</summary>
    [HttpDelete("/configuracoes/llm")]
    public IActionResult Excluir()
    {
        if (Banco.ConfiguracoesDaLlm.FirstOrDefault() is { } config)
        {
            config.Chave = null;
            Banco.SaveChanges();
        }
        return Voltar("/configuracoes/llm", "Chave de API excluída.");
    }
}
