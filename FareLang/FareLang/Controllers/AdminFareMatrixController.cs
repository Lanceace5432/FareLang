using FareLang.Models;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[Route("Admin/FareMatrix")]
public class AdminFareMatrixController(IWebHostEnvironment environment) : Controller
{
    [HttpGet("")]
    [HttpGet("Traditional")]
    public IActionResult Traditional() => Preview(isModern: false);

    [HttpGet("EJeep")]
    public IActionResult EJeep() => Preview(isModern: true);

    private IActionResult Preview(bool isModern)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        return View("~/Views/FareMatrix/Index.cshtml", new FareMatrixPageModel(isModern, IsAdminPreview: true));
    }
}
