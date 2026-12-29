using Gsti.Infra;
using Gsti.Servicos;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>Configurações → Backup (só administradores): baixar o sistema inteiro ou trocá-lo por um backup.</summary>
[Pode("administrar")]
public class BackupController(Backup backup) : ControladorBase
{
    [HttpGet("/configuracoes/backup")]
    public IActionResult Index() => View("~/Views/Configuracoes/Backup.cshtml");

    [HttpGet("/configuracoes/backup.tar.zst")]
    public async Task<IActionResult> Exportar()
    {
        var arquivo = new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);
        Response.RegisterForDisposeAsync(arquivo);
        await backup.Exportar(arquivo);
        arquivo.Position = 0;
        return File(arquivo, "application/zstd", $"gsti-{Relogio.Agora:yyyy-MM-dd-HHmm}.tar.zst");
    }

    /// <summary>
    /// O corpo é o próprio arquivo, e não um formulário: o UseHttpMethodOverride lê formulários antes do login, com o
    /// limite de 64 MB, e um backup com anexos passa disso.
    /// </summary>
    [HttpPut("/configuracoes/backup"), DisableRequestSizeLimit]
    public async Task<IActionResult> Importar()
    {
        var seguranca = await backup.Importar(Request.Body);
        Flash.Gravar(HttpContext, "aviso", $"Backup importado. Reinicie o sistema para o .env valer por completo. O que havia antes está em {seguranca}.");
        return NoContent();
    }
}
