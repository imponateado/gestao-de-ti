using System.Text.Json;
using Gsti.Dados;
using Gsti.Modelos;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Razor;

namespace Gsti.Infra;

/// <summary>
/// O "can:recurso.acao" das rotas do Laravel: sem a permissão do papel, 403. Administrador passa por
/// todas; "administrar" é só deles.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class PodeAttribute(string permissao) : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext contexto)
    {
        var eu = contexto.HttpContext.Eu();
        if (eu is null)
        {
            contexto.Result = new ChallengeResult();
        }
        else if (!eu.TemPermissao(permissao))
        {
            contexto.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
        }
    }
}

/// <summary>O middleware "guest": quem já entrou e abre a tela de login vai direto para a tela inicial.</summary>
public class SomenteVisitanteAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext contexto)
    {
        if (contexto.HttpContext.Eu() is not null)
        {
            contexto.Result = new RedirectResult("/");
        }
    }
}

/// <summary>
/// O token CSRF em toda escrita, como o AutoValidateAntiforgeryToken, menos com chave de acesso: ela vai num cabeçalho
/// que nenhum outro site consegue fazer o navegador mandar, e a IA não tem de onde tirar o token.
/// </summary>
public class ConferirCsrf(IAntiforgery csrf) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext contexto)
    {
        var http = contexto.HttpContext;
        var metodo = http.Request.Method;
        if (http.EntrouPelaChave() || HttpMethods.IsGet(metodo) || HttpMethods.IsHead(metodo) || HttpMethods.IsOptions(metodo) || HttpMethods.IsTrace(metodo))
        {
            return;
        }

        try
        {
            await csrf.ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            contexto.Result = new AntiforgeryValidationFailedResult();
        }
    }
}

/// <summary>O registro pedido não existe (ou foi excluído): vira 404, como o findOrFail() do Laravel.</summary>
public class NaoEncontrado : Exception;

public static class Busca
{
    public static T AcharOu404<T>(this IQueryable<T> registros, int id) where T : Registro =>
        registros.FirstOrDefault(r => r.Id == id) ?? throw new NaoEncontrado();
}

/// <summary>
/// AcharOu404 que não achou: 404. Validação que falhou: em JSON, 422 com os erros; senão, volta para a página
/// anterior com os erros e o formulário no flash (o old() e o $errors das telas).
/// </summary>
public class TratarErroDeValidacao : IExceptionFilter
{
    public void OnException(ExceptionContext contexto)
    {
        if (contexto.Exception is NaoEncontrado)
        {
            contexto.Result = new NotFoundResult();
            return;
        }
        if (contexto.Exception is not ErroDeValidacao erro)
        {
            return;
        }

        var http = contexto.HttpContext;
        contexto.ExceptionHandled = true;
        if (http.Request.QuerJson())
        {
            var primeiro = erro.Erros.Values.First()[0];
            var outros = erro.Erros.Values.Sum(l => l.Count) - 1;
            contexto.Result = new JsonResult(new { message = outros > 0 ? $"{primeiro} (e mais {outros} erro{(outros > 1 ? "s" : "")})" : primeiro, errors = erro.Erros })
            {
                StatusCode = StatusCodes.Status422UnprocessableEntity,
            };
            return;
        }

        Flash.Gravar(http, "errors", erro.Erros);
        Flash.Gravar(http, "_old_input", (http.Items[ControladorBase.ChaveDaEntrada] as Entrada)?.ParaOld() ?? new());
        var anterior = http.Request.Headers.Referer.ToString();
        contexto.Result = new RedirectResult(string.IsNullOrEmpty(anterior) ? "/" : anterior);
    }
}

/// <summary>
/// Base dos controllers: banco, quem está logado, os campos enviados e o redirect com aviso. Tudo pede login
/// (o grupo "auth" das rotas do Laravel); as telas de visitante usam [AllowAnonymous].
/// </summary>
[Microsoft.AspNetCore.Authorization.Authorize]
public abstract class ControladorBase : Controller
{
    public const string ChaveDaEntrada = "_entrada";

    protected Banco Banco => HttpContext.RequestServices.GetRequiredService<Banco>();

    protected Pessoa Eu => HttpContext.EuLogado();

    /// <summary>Os campos enviados (lidos uma vez e guardados para o old() se a validação falhar).</summary>
    protected async Task<Entrada> LerEntrada()
    {
        if (HttpContext.Items[ChaveDaEntrada] is not Entrada entrada)
        {
            HttpContext.Items[ChaveDaEntrada] = entrada = await Entrada.Ler(Request);
        }

        return entrada;
    }

    /// <summary>redirect()->route(...)->with('aviso', ...).</summary>
    protected RedirectResult Voltar(string caminho, string? aviso = null)
    {
        if (aviso is not null)
        {
            Flash.Gravar(HttpContext, "aviso", aviso);
        }

        return Redirect(caminho);
    }

    protected StatusCodeResult Proibido() => StatusCode(StatusCodes.Status403Forbidden);

    /// <summary>Um PDF que o navegador abre na aba (inline), e não baixa direto.</summary>
    protected FileContentResult PdfNaAba(byte[] pdf, string nome)
    {
        Response.Headers.ContentDisposition = $"inline; filename=\"{nome}\"";
        return File(pdf, "application/pdf");
    }

    /// <summary>JSON com os nomes de propriedade como escritos (autor_id, não autorId).</summary>
    protected JsonResult Json(object? dados, int status) => new(dados) { StatusCode = status };
}

/// <summary>
/// Base das telas Razor: o que as telas Blade tinham à mão (auth()->user(), @can, old(), $errors,
/// session('aviso'), csrf e o asset com ?v=).
/// </summary>
public abstract class PaginaGsti<TModelo> : RazorPage<TModelo>
{
    public static readonly JsonSerializerOptions OpcoesJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public Pessoa? Eu => Context.Eu();

    public bool Pode(string permissao) => Eu?.TemPermissao(permissao) == true;

    public bool PodeAlgum(params string[] permissoes) => permissoes.Any(Pode);

    public Dictionary<string, List<string>> ErrosDaSessao =>
        Flash.Ler(Context, "errors")?.Deserialize<Dictionary<string, List<string>>>() ?? new();

    public bool TemErros => ErrosDaSessao.Count > 0;

    public IEnumerable<string> TodosOsErros => ErrosDaSessao.Values.SelectMany(l => l);

    public string? Aviso => Flash.Ler(Context, "aviso")?.GetValue<string>();

    public Dictionary<string, JsonElement> OldInput =>
        Flash.Ler(Context, "_old_input")?.Deserialize<Dictionary<string, JsonElement>>() ?? new();

    public string? Old(string campo, string? padrao = null) =>
        OldInput.TryGetValue(campo, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : padrao;

    public List<string> OldLista(string campo) =>
        OldInput.TryGetValue(campo, out var valor) && valor.ValueKind == JsonValueKind.Array
            ? valor.EnumerateArray().Select(v => v.GetString() ?? "").ToList()
            : [];

    /// <summary>O formulário enviado, em JSON, para o modal reabrir com ele (data-reabrir).</summary>
    public string OldJson() => JsonSerializer.Serialize(OldInput, OpcoesJson);

    public string ParaJson(object? valor) => JsonSerializer.Serialize(valor, OpcoesJson);

    public string CsrfToken() => Context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(Context).RequestToken ?? "";

    public IHtmlContent Csrf() => new HtmlString($"<input type=\"hidden\" name=\"_token\" value=\"{CsrfToken()}\">");

    public IHtmlContent Metodo(string metodo) => new HtmlString($"<input type=\"hidden\" name=\"_method\" value=\"{metodo}\">");

    /// <summary>Endereço do arquivo de wwwroot com ?v=data de modificação, para o navegador não usar a cópia velha.</summary>
    public string Asset(string caminho)
    {
        var arquivo = Context.RequestServices.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider.GetFileInfo(caminho);
        return $"/{caminho}?v={arquivo.LastModified.ToUnixTimeSeconds()}";
    }

    public bool RotaAtual(string prefixos) => prefixos.Split('|').Any(p => Context.Request.Path.StartsWithSegments(p));

    // --- Os componentes do Blade (resources/views/components)

    private string Codificar(string? texto) => HtmlEncoder.Encode(texto ?? "");

    /// <summary>x-icone: ícone da folha do layout. Num botão só com ícone, o nome vai em title e aria-label do botão.</summary>
    public IHtmlContent Icone(string nome) => new HtmlString($"<svg class=\"icone\" aria-hidden=\"true\"><use href=\"#i-{nome}\"/></svg>");

    /// <summary>x-avatar: foto de perfil gerada. Só enfeite (leitores de tela ignoram); "ampliar" mostra maior ao passar o mouse.</summary>
    public IHtmlContent Avatar(Pessoa? pessoa, bool ampliar = false) => pessoa is null ? HtmlString.Empty
        : new HtmlString($"<span class=\"avatar{(ampliar ? " ampliavel" : "")}\" style=\"--avatar: url('{Codificar(pessoa.AvatarUrl())}')\" aria-hidden=\"true\"></span>");

    /// <summary>x-triagem: a cor como um quadradinho; o título aparece ao passar o mouse e para leitores de tela.</summary>
    public IHtmlContent CorDaTriagem(NivelDeTriagem? triagem) => triagem is null ? HtmlString.Empty
        : new HtmlString($"<span class=\"triagem-cor\" style=\"background: {Codificar(triagem.Cor)}\" title=\"{Codificar(triagem.Nome)}\" role=\"img\" aria-label=\"Triagem: {Codificar(triagem.Nome)}\"></span>");

    /// <summary>
    /// x-campo-data: sempre em dia/mês/ano (o campo nativo segue o idioma do navegador), com o calendário
    /// aberto pelo botão (public/js/app.js). No controller, Entrada.DatasParaOBanco() antes de validar.
    /// </summary>
    public IHtmlContent CampoData(string nome, bool obrigatorio = false) => new HtmlString(
        "<span class=\"campo-data\">"
        + $"<input name=\"{Codificar(nome)}\" data-data inputmode=\"numeric\" placeholder=\"dd/mm/aaaa\" maxlength=\"10\" pattern=\"\\d{{2}}/\\d{{2}}/\\d{{4}}\" "
        + $"title=\"Use dia/mês/ano, por exemplo 31/12/2026\" autocomplete=\"off\"{(obrigatorio ? " required" : "")}>"
        + "<button class=\"botao\" type=\"button\" data-data-abrir aria-label=\"Escolher a data no calendário\" title=\"Calendário\">▦</button>"
        + "<input type=\"date\" data-data-calendario tabindex=\"-1\" aria-hidden=\"true\">"
        + "</span>");

    /// <summary>
    /// Barra de formatação de um campo de texto em Markdown ou HTML; vai logo antes do textarea, onde o app.js
    /// põe a marcação do formato (envolvendo o trecho selecionado, ou um exemplo para digitar por cima).
    /// </summary>
    public IHtmlContent Ferramentas(string formato)
    {
        (string Nome, string Rotulo, string Conteudo)[] botoes =
        [
            ("titulo", "Título", "H"), ("negrito", "Negrito", "<b>B</b>"), ("italico", "Itálico", "<i>I</i>"),
            ("riscado", "Riscado", "<s>S</s>"), ("codigo", "Código", "&lt;/&gt;"), ("link", "Link", Icone("link").ToString()!),
            ("lista", "Lista", "•"), ("numerada", "Lista numerada", "1."), ("citacao", "Citação", "❝"),
        ];
        return new HtmlString(
            $"<div class=\"ferramentas\" role=\"toolbar\" aria-label=\"Formatação ({Codificar(Mensagem.Formatos[formato])})\" data-ferramentas=\"{Codificar(formato)}\">"
            + string.Concat(botoes.Select(b => $"<button class=\"botao so-icone\" type=\"button\" data-ferramenta=\"{b.Nome}\" title=\"{b.Rotulo}\" aria-label=\"{b.Rotulo}\">{b.Conteudo}</button>"))
            + "</div>");
    }

    /// <summary>
    /// x-filtros: barra de filtros da tabela logo abaixo (coluna, busca e abas de valores). Quem monta e
    /// filtra é o public/js/listas.js, lendo a própria tabela. "padrao" é a coluna que vem escolhida.
    /// </summary>
    public IHtmlContent Filtros(string? padrao = null) => new HtmlString(
        $"<div class=\"barra filtros\" data-filtros{(padrao is null ? "" : $" data-coluna-padrao=\"{Codificar(padrao)}\"")} hidden>"
        + "<select data-filtro-coluna aria-label=\"Coluna do filtro\"></select>"
        + "<input type=\"search\" data-filtro-busca placeholder=\"Buscar…\" aria-label=\"Buscar nesta lista\" autocomplete=\"off\">"
        + "<div class=\"filtro-abas\" role=\"group\" aria-label=\"Valores da coluna\"></div>"
        + "<div class=\"filtros-ativos\" data-filtros-ativos aria-label=\"Filtros ativos\" aria-live=\"polite\" hidden></div>"
        + "</div>");

    /// <summary>A lista de erros de validação do formulário (o @if ($errors->any()) das telas).</summary>
    public IHtmlContent ListaDeErros() => !TemErros ? HtmlString.Empty
        : new HtmlString("<ul class=\"erros\">" + string.Concat(TodosOsErros.Select(e => $"<li>{Codificar(e)}</li>")) + "</ul>");

    /// <summary>data-reabrir do modal: com erros de validação, reabre com o formulário enviado.</summary>
    public IHtmlContent Reabrir(bool condicao = true) => TemErros && condicao
        ? new HtmlString($"data-reabrir=\"{Codificar(OldJson())}\"") : HtmlString.Empty;

    /// <summary>Atributo condicional (o @class / @checked / @selected do Blade).</summary>
    public IHtmlContent Se(bool condicao, string atributo) => condicao ? new HtmlString(atributo) : HtmlString.Empty;
}
