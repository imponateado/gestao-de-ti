using Gsti.Infra;
using Microsoft.AspNetCore.Mvc;

namespace Gsti.Controllers;

/// <summary>
/// Relatórios: só a tela de exportar. CSV e PDF do quadro Kanban e da Sprint semanal; cada bloco aparece para quem pode
/// ver aquela tela. O PDF é a própria tela aberta com ?imprimir=1 (o app.js chama a impressão do navegador).
/// </summary>
public class RelatorioController : ControladorBase
{
    [HttpGet("/relatorios")]
    public IActionResult Index() => View();
}
