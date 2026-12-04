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

    [HttpGet("Edit")]
    public IActionResult Edit(string? category)
    {
        if (!environment.IsDevelopment()) return NotFound();

        var isModern = category == "EJeep";
        var model = new FareMatrixEditModel
        {
            Category = isModern ? "EJeep" : "Traditional",
            EffectiveDate = new DateOnly(2026, 9, 28),
            MinimumFare = isModern ? 17m : 14m,
            BaseDistance = 4m,
            ExtraPerKilometer = isModern ? 2.5m : 2m
        };

        return View(model);
    }

    [HttpPost("Edit")]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(FareMatrixEditModel model)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (!ModelState.IsValid) return View(model);

        return RedirectToAction(nameof(Updated));
    }

    [HttpGet("Updated")]
    public IActionResult Updated() => environment.IsDevelopment() ? View() : NotFound();

    private IActionResult Preview(bool isModern)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        return View("~/Views/FareMatrix/Index.cshtml", new FareMatrixPageModel(isModern, IsAdminPreview: true));
    }
}
