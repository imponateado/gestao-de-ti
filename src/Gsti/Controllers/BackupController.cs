using Gsti.Infra;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Configurações → Backup (só administradores): baixa uma cópia do banco SQLite. A cópia sai de "vacuum into", que é
/// consistente mesmo com o sistema em uso (WAL incluído). Os arquivos anexados ficam no disco e não vão junto.
/// </summary>
public class BackupController : ControladorBase
{
    [HttpGet("/configuracoes/backup"), Pode("administrar")]
    public IActionResult Index() => View("~/Views/Configuracoes/Backup.cshtml");

    [HttpGet("/configuracoes/backup/banco.sqlite"), Pode("administrar")]
    public IActionResult Baixar()
    {
        var copia = Path.Combine(Path.GetTempPath(), $"gsti-backup-{Guid.NewGuid():N}.sqlite");
        try
        {
            Banco.Database.ExecuteSql($"vacuum into {copia}");
            var conteudo = System.IO.File.ReadAllBytes(copia);
            return File(conteudo, "application/vnd.sqlite3", $"gsti-backup-{Relogio.Agora:yyyy-MM-dd-HHmm}.sqlite");
        }
        finally
        {
            if (System.IO.File.Exists(copia)) System.IO.File.Delete(copia);
        }
    }
}
