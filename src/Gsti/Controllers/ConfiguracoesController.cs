using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos;
using Gsti.Servicos.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>
/// Configurações → Conexões: a pessoa logada entra com a conta de e-mail dela (OAuth2) e autoriza o sistema
/// a receber e enviar e-mails em seu nome. Conectar não cria login nem troca a forma de entrar.
/// </summary>
[Pode("emails.usar")]
[Route("/configuracoes/conexoes")]
public class ConexaoController(ContasOAuth contas, RecebimentoDeEmails recebimento, ILogger<ConexaoController> log) : ControladorBase
{
    private const string Provedor = "{provedor:regex(^(google|microsoft)$)}";

    public record Provedor_(string Chave, string Nome, bool Configurado, Conexao? Conexao, string Retorno);

    public record TelaDaPasta(string Provedor, string Nome, Conexao Conexao, OrderedDictionary<string, string> Pastas);

    private string Retorno(string provedor) => $"{HttpContext.EnderecoBase()}/configuracoes/conexoes/{provedor}/retorno";

    [HttpGet("")]
    public IActionResult Index()
    {
        var conexoes = Banco.Conexoes.Where(c => c.PessoaId == Eu.Id).ToList().ToDictionary(c => c.Provedor);
        return View("~/Views/Configuracoes/Conexoes.cshtml", Conexao.Provedores
            .Select(p => new Provedor_(p.Key, p.Value, contas.Configurado(p.Key), conexoes.GetValueOrDefault(p.Key), Retorno(p.Key)))
            .ToList());
    }

    /// <summary>Manda a pessoa para a tela de autorização do provedor.</summary>
    [HttpGet(Provedor + "/conectar")]
    public IActionResult Conectar(string provedor)
    {
        if (!contas.Configurado(provedor))
        {
            return Voltar($"{Conexao.Provedores[provedor]} ainda não está configurado neste sistema.");
        }

        var estado = Texto.Aleatorio(40);
        HttpContext.Session.SetString("oauth.state", estado);
        return Redirect(contas.UrlDeAutorizacao(provedor, Retorno(provedor), estado));
    }

    /// <summary>O provedor devolve a pessoa para cá, com o código que vira a conexão.</summary>
    [HttpGet(Provedor + "/retorno")]
    public async Task<IActionResult> Retorno(string provedor, string? code, string? state, string? error)
    {
        var nome = Conexao.Provedores[provedor];
        if (!contas.Configurado(provedor))
        {
            return Voltar($"{nome} ainda não está configurado neste sistema.");
        }
        if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
        {
            return Voltar($"A conexão com {nome} foi cancelada.");
        }

        var esperado = HttpContext.Session.GetString("oauth.state");
        HttpContext.Session.Remove("oauth.state");
        if (esperado is null || esperado != state)
        {
            return Voltar($"A conexão com {nome} expirou ou foi iniciada em outra aba. Tente de novo.");
        }

        ContaExterna conta;
        try
        {
            conta = await contas.Trocar(provedor, code, Retorno(provedor));
        }
        catch (Exception erro)
        {
            log.LogError(erro, "Falha ao concluir a conexão com {Provedor}", provedor);
            return Voltar($"Não foi possível concluir a conexão com {nome}.");
        }

        if (conta.Id == "")
        {
            return Voltar($"{nome} não informou qual é a conta.");
        }
        if (Banco.Conexoes.Any(c => c.Provedor == provedor && c.IdExterno == conta.Id && c.PessoaId != Eu.Id))
        {
            return Voltar($"Essa conta {nome} já está conectada a outra pessoa do sistema.");
        }

        var conexao = Banco.Conexoes.FirstOrDefault(c => c.PessoaId == Eu.Id && c.Provedor == provedor);
        if (conexao is null)
        {
            conexao = new Conexao { PessoaId = Eu.Id, Provedor = provedor };
            Banco.Conexoes.Add(conexao);
        }
        else if (conexao.IdExterno != conta.Id)
        {
            // Outra conta do mesmo provedor: a pasta e o ponto de leitura da anterior não valem nela.
            conexao.Pasta = null;
            conexao.PastaNome = null;
            conexao.Cursor = null;
        }

        conexao.IdExterno = conta.Id;
        conexao.Nome = conta.Nome ?? conexao.Nome;
        conexao.Email = conta.Email ?? conexao.Email;
        conexao.Token = conta.Token;
        conexao.TokenDeRenovacao = conta.TokenDeRenovacao ?? conexao.TokenDeRenovacao;
        conexao.ExpiraEm = conta.ExpiraEmSegundos is { } segundos ? Relogio.Agora.AddSeconds(segundos) : null;
        conexao.EscoposConcedidos = conta.Escopos;
        Banco.SaveChanges();

        return Voltar(conexao.PodeUsarEmail()
            ? $"Conta {nome} conectada."
            : $"Conta {nome} conectada, mas sem a permissão de ler e enviar e-mails. Conecte de novo e aceite as permissões pedidas.");
    }

    [HttpDelete(Provedor)]
    public IActionResult Desconectar(string provedor)
    {
        // Exclusão de verdade (é credencial); os e-mails trazidos por ela vão junto (cascade no banco).
        var conexao = Banco.Conexoes.FirstOrDefault(c => c.PessoaId == Eu.Id && c.Provedor == provedor);
        if (conexao is not null)
        {
            Banco.Conexoes.Remove(conexao);
            Banco.SaveChanges();
        }

        return Voltar($"Conta {Conexao.Provedores[provedor]} desconectada.");
    }

    /// <summary>Escolher a pasta (marcador, no Gmail) de onde os e-mails vão para a aba E-mails.</summary>
    [HttpGet(Provedor + "/pasta")]
    public async Task<IActionResult> Pasta(string provedor)
    {
        var conexao = Banco.Conexoes.FirstOrDefault(c => c.PessoaId == Eu.Id && c.Provedor == provedor);
        var (pastas, motivo) = conexao is null ? (null, $"Conecte a conta {Conexao.Provedores[provedor]} primeiro.") : await PastasDa(conexao);
        return pastas is null
            ? Voltar(motivo!)
            : View("~/Views/Configuracoes/Pasta.cshtml", new TelaDaPasta(provedor, Conexao.Provedores[provedor], conexao!, pastas));
    }

    [HttpPut(Provedor + "/pasta")]
    public async Task<IActionResult> SalvarPasta(string provedor)
    {
        var conexao = Banco.Conexoes.FirstOrDefault(c => c.PessoaId == Eu.Id && c.Provedor == provedor);
        var (pastas, motivo) = conexao is null ? (null, $"Conecte a conta {Conexao.Provedores[provedor]} primeiro.") : await PastasDa(conexao);
        if (pastas is null)
        {
            return Voltar(motivo!);
        }

        var entrada = await LerEntrada();
        new Validador(entrada).Campo("pasta", Validador.ComoTexto, Validador.Em(pastas.Keys)).Validar();
        var pasta = entrada.Texto("pasta");

        // Pasta nova: a próxima busca começa do zero e traz tudo o que já está nela.
        if (pasta != conexao!.Pasta)
        {
            conexao.Pasta = pasta;
            conexao.PastaNome = pasta is null ? null : pastas[pasta];
            conexao.Cursor = null;
            conexao.ErroDeBusca = null;
        }
        conexao.ResponderPorEmail = entrada.Booleano("responder_por_email");
        Banco.SaveChanges();

        return Voltar(pasta is not null
            ? $"Os e-mails de «{pastas[pasta]}» vão aparecer na aba E-mails."
            : $"Busca de e-mails desligada para a conta {Conexao.Provedores[provedor]}.");
    }

    /// <summary>As pastas da conta, ou o motivo de não dar para listar.</summary>
    private async Task<(OrderedDictionary<string, string>?, string?)> PastasDa(Conexao conexao)
    {
        var nome = Conexao.Provedores[conexao.Provedor];
        if (!conexao.PodeUsarEmail())
        {
            return (null, $"A conta {nome} está conectada sem a permissão de e-mail. Conecte de novo e aceite as permissões pedidas.");
        }

        var token = await contas.TokenDeAcesso(conexao);
        if (token is null)
        {
            return (null, $"O acesso à conta {nome} venceu. Conecte a conta de novo.");
        }

        try
        {
            return (await recebimento.Caixa(conexao).Pastas(token), null);
        }
        catch (Exception erro) when (erro is ErroDoProvedor or HttpRequestException or TaskCanceledException)
        {
            log.LogError(erro, "Não foi possível listar as pastas da conexão {Id}", conexao.Id);
            return (null, $"Não foi possível listar as pastas da conta {nome}. Tente de novo em instantes.");
        }
    }

    private RedirectResult Voltar(string aviso) => Voltar("/configuracoes/conexoes", aviso);
}

/// <summary>
/// Configurações → Aparência: cada pessoa escolhe a própria aparência (uma das fixas, a automática ou uma
/// das criadas pelos usuários), o estilo visual, o modo do chat e o formato do texto.
/// </summary>
public class AparenciaController : ControladorBase
{
    /// <summary>Como o formulário identifica uma aparência de usuário entre as opções: "usuario-12".</summary>
    public const string Prefixo = "usuario-";

    public record Tela(List<(Aparencia Aparencia, int Usuarios)> Aparencias, string? Atual, string Estilo, string ModoDeChat, string Formato);

    [HttpGet("/configuracoes")]
    public IActionResult Configuracoes() => Redirect("/configuracoes/aparencia");

    [HttpGet("/configuracoes/aparencia")]
    public IActionResult Editar()
    {
        var aparencias = Banco.Aparencias.Select(a => new { Aparencia = a, a.Autor, Usuarios = Banco.Pessoas.Count(p => p.AparenciaId == a.Id) }).ToList()
            .EmOrdemAlfabetica(a => a.Aparencia.Nome, a => a.Aparencia.Id)
            .Select(a => (a.Aparencia, a.Usuarios)).ToList();
        return View("~/Views/Configuracoes/Aparencia.cshtml", new Tela(aparencias,
            Eu.AparenciaId is { } id ? Prefixo + id : Eu.Paleta, Eu.EstiloEscolhido(), Eu.ModoDeChat(), Eu.FormatoDeTexto()));
    }

    [HttpPut("/configuracoes/aparencia")]
    public async Task<IActionResult> Atualizar()
    {
        var entrada = await LerEntrada();
        var permitidas = Pessoa.Paletas.Keys.Concat(Banco.Aparencias.Select(a => a.Id).ToList().Select(id => Prefixo + id));
        new Validador(entrada)
            .Campo("paleta", Validador.ComoTexto, Validador.Em(permitidas))
            .Campo("modo_chat", Validador.ComoTexto, Validador.Em(Pessoa.ModosDeChat.Keys))
            .Campo("estilo", Validador.ComoTexto, Validador.Em(Pessoa.Estilos.Keys))
            .Campo("formato_texto", Validador.ComoTexto, Validador.Em(Mensagem.Formatos.Keys))
            .Campo("tema", Validador.ComoTexto, Validador.Em(Pessoa.Temas))
            .Validar();

        var escolha = entrada.Texto("paleta");
        var deUsuario = escolha?.StartsWith(Prefixo) == true;
        // Só o botão dia/noite (sem paleta no pedido) não zera a aparência.
        if (escolha is not null || entrada.Tem("paleta") || entrada.Texto("tema") is null)
        {
            Eu.Paleta = deUsuario ? null : escolha;
            Eu.AparenciaId = deUsuario ? int.Parse(escolha![Prefixo.Length..]) : null;
            // Escolher aparência no formulário (inclusive "Automática") devolve o claro/escuro a ela.
            if (entrada.Texto("tema") is null) Eu.TemaEscolhido = null;
        }
        // Formulário antigo ou incompleto não apaga as outras escolhas.
        Eu.ModoChat = entrada.Texto("modo_chat") ?? Eu.ModoChat;
        Eu.Estilo = entrada.Texto("estilo") ?? Eu.Estilo;
        Eu.FormatoTexto = entrada.Texto("formato_texto") ?? Eu.FormatoTexto;
        Eu.TemaEscolhido = entrada.Texto("tema") ?? Eu.TemaEscolhido;
        Banco.SaveChanges();

        if (Request.QuerJson()) return Ok(new { tema = Eu.Tema() });
        return Voltar("/configuracoes/aparencia", "Aparência atualizada.");
    }

    /// <summary>Aparências dos usuários: qualquer pessoa adiciona (e já passa a usar a sua).</summary>
    [HttpPost("/configuracoes/aparencias")]
    public async Task<IActionResult> Adicionar()
    {
        var aparencia = new Aparencia { PessoaId = Eu.Id };
        await ValidarAparencia(aparencia);
        Banco.Aparencias.Add(aparencia);
        Banco.SaveChanges();

        // Quem cria uma aparência quer vê-la: já passa a usá-la.
        Eu.Paleta = null;
        Eu.AparenciaId = aparencia.Id;
        Banco.SaveChanges();
        return Voltar($"/configuracoes/aparencia#editar-{aparencia.Id}", "Aparência adicionada e aplicada para você.");
    }

    /// <summary>Editar e excluir, só o autor ou quem tem aparencias.moderar.</summary>
    [HttpPut("/configuracoes/aparencias/{id:int}")]
    public async Task<IActionResult> AtualizarAparencia(int id)
    {
        var aparencia = Banco.Aparencias.AcharOu404(id);
        if (!aparencia.PodeSerAlteradaPor(Eu))
        {
            return Proibido();
        }

        await ValidarAparencia(aparencia);
        Banco.SaveChanges();
        return Voltar("/configuracoes/aparencia", "Aparência atualizada.");
    }

    [HttpDelete("/configuracoes/aparencias/{id:int}")]
    public IActionResult ExcluirAparencia(int id)
    {
        var aparencia = Banco.Aparencias.AcharOu404(id);
        if (!aparencia.PodeSerAlteradaPor(Eu))
        {
            return Proibido();
        }

        // Quem a estava usando volta para a automática (a aparência excluída deixa de ser encontrada).
        Banco.Excluir(aparencia);
        Banco.SaveChanges();
        return Voltar("/configuracoes/aparencia", "Aparência excluída.");
    }

    private async Task ValidarAparencia(Aparencia aparencia)
    {
        var entrada = await LerEntrada();
        entrada.Mesclar("nome", (entrada.Texto("nome") ?? "").Trim());
        entrada.Mesclar("cor_fundo", (entrada.Texto("cor_fundo") ?? "").ToLowerInvariant());
        entrada.Mesclar("cor_texto", (entrada.Texto("cor_texto") ?? "").ToLowerInvariant());
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(40))
            .Campo("cor_fundo", Validador.Obrigatorio, Validador.ComoTexto, Validador.Formato("^#[0-9a-f]{6}$"))
            .Campo("cor_texto", Validador.Obrigatorio, Validador.ComoTexto, Validador.Formato("^#[0-9a-f]{6}$"))
            .Validar();

        if (Aparencia.Contraste(entrada.Texto("cor_fundo")!, entrada.Texto("cor_texto")!) < Aparencia.ContrasteMinimo)
        {
            throw ErroDeValidacao.Com("cor_texto", "As duas cores são quase iguais: o texto sumiria no fundo. Escolha cores mais diferentes entre si.");
        }

        aparencia.Nome = entrada.Texto("nome")!;
        aparencia.CorFundo = entrada.Texto("cor_fundo")!;
        aparencia.CorTexto = entrada.Texto("cor_texto")!;
    }
}

/// <summary>Configurações → Logo (só administradores): a logo da empresa, uma para o sistema todo, no lugar do título.</summary>
public class LogoController(Disco disco) : ControladorBase
{
    public const int MaximoEmMb = 1;
    private const string Arquivo = "logo";

    /// <summary>Onde a logo é servida, com ?v= para a troca aparecer na hora; null sem logo.</summary>
    public static string? Endereco(Disco disco) =>
        disco.Existe(Arquivo) ? $"/configuracoes/logo/imagem?v={System.IO.File.GetLastWriteTimeUtc(disco.Caminho(Arquivo)).Ticks}" : null;

    [HttpGet("/configuracoes/logo"), Pode("administrar")]
    public IActionResult Editar() => View("~/Views/Configuracoes/Logo.cshtml", Endereco(disco));

    /// <summary>Sem login: a logo também aparece na tela de entrada.</summary>
    [HttpGet("/configuracoes/logo/imagem"), AllowAnonymous]
    public IActionResult Mostrar()
    {
        if (!disco.Existe(Arquivo))
        {
            return NotFound();
        }

        var imagem = disco.Ler(Arquivo);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(imagem, TipoDeArquivo.Detectar(imagem));
    }

    [HttpPut("/configuracoes/logo"), Pode("administrar")]
    public async Task<IActionResult> Atualizar()
    {
        using var imagem = new MemoryStream();
        if ((await LerEntrada()).Arquivos.GetFile("logo") is { Length: <= MaximoEmMb * 1024 * 1024 } enviado)
        {
            await enviado.CopyToAsync(imagem);
        }
        if (!Anexo.Imagens.Contains(TipoDeArquivo.Detectar(imagem.ToArray())))
        {
            throw ErroDeValidacao.Com("logo", $"Envie uma imagem PNG, JPG, GIF ou WebP de até {MaximoEmMb} MB.");
        }

        disco.Gravar(Arquivo, imagem.ToArray());
        return Voltar("/configuracoes/logo", "Logo salva.");
    }

    [HttpDelete("/configuracoes/logo"), Pode("administrar")]
    public IActionResult Excluir()
    {
        System.IO.File.Delete(disco.Caminho(Arquivo));
        return Voltar("/configuracoes/logo", "Logo excluída.");
    }
}
