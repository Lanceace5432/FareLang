using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace FareLang.Controllers;

[Authorize(Policy = "AdminOnly")]
[Route("Admin/FareMatrix")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminFareMatrixController(FareMatrixService service, IWebHostEnvironment environment,
    IFareMatrixRepository repository) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        // Keep draft data available to admin clients without exposing a second editor in the browser.
        var accepted = Request.GetTypedHeaders().Accept;
        if (accepted?.Any(type => type.Quality != 0 &&
            type.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)) == true)
            return Json(await service.GetEditorAsync());

        return environment.IsDevelopment()
            ? RedirectToAction(nameof(Traditional))
            : RedirectToAction(nameof(AccountController.Index), "Account");
    }

    [HttpPost("Preview")]
    public Task<IActionResult> Preview([FromForm] FareMatrixDraftModel model) =>
        HandleFormAsync(model, save: false);

    [HttpPost("Save")]
    public Task<IActionResult> Save([FromForm] FareMatrixDraftModel model) =>
        HandleFormAsync(model, save: true);

    private async Task<IActionResult> HandleFormAsync(FareMatrixDraftModel model, bool save)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        try
        {
            if (save)
            {
                var creator = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(creator))
                    return Forbid();
                await service.SaveAsync(model, creator);
                return RedirectToAction(nameof(Index));
            }

            await service.PreviewAsync(model);
            return Json(model);
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError("", ex.Message);
        }
        catch (InvalidFareRuleException ex)
        {
            ModelState.AddModelError("", ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleDraft();
        }
        return ValidationProblem(ModelState);
    }

    [HttpPost("Discard")]
    public async Task<IActionResult> Discard([FromForm] Guid revision)
    {
        if (!ModelState.IsValid || revision == Guid.Empty)
            return BadRequest();
        try
        {
            await service.DiscardAsync(revision);
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleDraft();
        }
    }

    private IActionResult StaleDraft() =>
        Problem(statusCode: StatusCodes.Status409Conflict,
            detail: "The draft changed since you opened it. Reload before making another change.");

    // These development-only screens do not write to the shared draft.
    [HttpGet("Traditional")]
    public IActionResult Traditional() => Guide(isModern: false);

    [HttpGet("EJeep")]
    public IActionResult EJeep() => Guide(isModern: true);

    [HttpGet("Edit")]
    public IActionResult Edit(string? category)
    {
        if (!environment.IsDevelopment()) return NotFound();

        var isModern = category == "EJeep";
        var published = FareMatrixPageModel.Load(repository, isModern, admin: true).Version;
        if (published is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "Published fares are unavailable.");
        var rule = published.Rules[isModern ? JeepneyType.Modern : JeepneyType.Traditional];
        var model = new FareMatrixEditModel
        {
            Category = isModern ? "EJeep" : "Traditional",
            EffectiveDate = published.EffectiveDate,
            MinimumFare = rule.BaseFare,
            BaseDistance = FareCalculationService.BaseDistanceKm,
            ExtraPerKilometer = rule.RatePerKm
        };

        return View(model);
    }

    [HttpPost("Edit")]
    [ValidateAntiForgeryToken]
    public IActionResult Edit(FareMatrixEditModel model)
    {
        if (!environment.IsDevelopment()) return NotFound();
        if (!ModelState.IsValid) return View(model);

        return View(nameof(Updated), model);
    }

    [HttpGet("Updated")]
    public IActionResult Updated() => environment.IsDevelopment() ? View() : NotFound();

    private IActionResult Guide(bool isModern)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        return View("~/Views/FareMatrix/Index.cshtml", FareMatrixPageModel.Load(repository, isModern, admin: true));
    }
}
