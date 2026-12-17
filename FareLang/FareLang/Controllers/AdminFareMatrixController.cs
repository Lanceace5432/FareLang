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
public sealed class AdminFareMatrixController(FareMatrixService service) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        // Retain the draft JSON contract for administrator clients.
        var accepted = Request.GetTypedHeaders().Accept;
        if (accepted?.Any(type => type.Quality != 0 &&
            type.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)) == true)
            return Json(await service.GetEditorAsync());

        return RedirectToAction(nameof(Manage));
    }

    [HttpGet("Manage")]
    public async Task<IActionResult> Manage()
    {
        var model = await service.GetEditorAsync();
        if (!model.Revision.HasValue)
        {
            model.EffectiveDate = model.LatestPublishedDate is { } last && last >= service.Today
                ? last.AddDays(1) : service.Today;
            model.Source = model.Current?.Source;
        }
        return View(model);
    }

    [HttpGet("Edit")]
    [HttpGet("Updated")]
    [HttpGet("Traditional")]
    [HttpGet("EJeep")]
    [HttpGet("History")]
    [HttpGet("Review")]
    public IActionResult LegacyEditor() => RedirectToAction(nameof(Manage));

    [HttpPost("SaveChanges")]
    public async Task<IActionResult> SaveChanges([FromForm] FareMatrixDraftModel model,
        [FromServices] FareLang.Data.FareLangDbContext db)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (ModelState.IsValid)
        {
            try
            {
                // Keep both writes atomic so a failed publication leaves no partial edit.
                await using var transaction = await db.Database.BeginTransactionAsync();
                var revision = await service.SaveAsync(model, actor);
                await service.PublishAsync(revision, true, actor);
                await transaction.CommitAsync();
                TempData["Feedback"] = $"Changes saved. Effective {model.EffectiveDate:MMM d, yyyy}.";
                return RedirectToAction(nameof(Manage));
            }
            catch (Exception ex) when (ex is ValidationException or InvalidFareRuleException)
            {
                ModelState.AddModelError("", ex.Message);
            }
            catch (DbUpdateConcurrencyException) { return StaleDraft(); }
            catch (DbUpdateException)
            {
                ModelState.AddModelError("", "Could not save rates. Reload and try again.");
            }
        }
        return View(nameof(Manage), model);
    }

    // Older API clients still submit individual draft operations.
    [HttpPost("Publish")]
    public Task<IActionResult> Publish([FromForm] Guid revision, [FromForm] bool confirmed) =>
        ApplyAsync(actor => service.PublishAsync(revision, confirmed, actor), nameof(Manage));

    [HttpPost("Restore")]
    public Task<IActionResult> Restore([FromForm] int versionNumber, [FromForm] DateOnly effectiveDate,
        [FromForm] string note) =>
        ApplyAsync(actor => service.RestoreAsync(versionNumber, effectiveDate, note, actor), nameof(Manage));

    private async Task<IActionResult> ApplyAsync(Func<string, Task> change, string next)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            await change(actor);
            return RedirectToAction(next);
        }
        catch (DbUpdateConcurrencyException) { return StaleDraft(); }
        catch (ValidationException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost("Preview")]
    public Task<IActionResult> Preview([FromForm] FareMatrixDraftModel model) =>
        HandleFormAsync(model, save: false);

    [HttpPost("Save")]
    public Task<IActionResult> Save([FromForm] FareMatrixDraftModel model) =>
        HandleFormAsync(model, save: true);

    private async Task<IActionResult> HandleFormAsync(FareMatrixDraftModel model, bool save)
    {
        bool browser = Request.GetTypedHeaders().Accept?.Any(t =>
            t.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase) && t.Quality != 0) == true;
        if (!ModelState.IsValid)
        {
            if (!browser) return ValidationProblem(ModelState);
            await service.LoadContextAsync(model);
            return View(nameof(Manage), model);
        }

        try
        {
            if (save)
            {
                var creator = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(creator))
                    return Forbid();
                await service.SaveAsync(model, creator);
                return RedirectToAction(nameof(Manage));
            }

            await service.PreviewAsync(model);
            return browser ? View(nameof(Manage), model) : Json(model);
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
        return browser ? View(nameof(Manage), model) : ValidationProblem(ModelState);
    }

    [HttpPost("Discard")]
    public async Task<IActionResult> Discard([FromForm] Guid revision)
    {
        if (!ModelState.IsValid || revision == Guid.Empty)
            return BadRequest();
        try
        {
            await service.DiscardAsync(revision);
            return RedirectToAction(nameof(Manage));
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleDraft();
        }
    }

    private IActionResult StaleDraft()
    {
        const string message = "Rates changed. Reload before saving again.";
        if (Request.GetTypedHeaders().Accept?.Any(t => t.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase)) != true)
            return Problem(statusCode: StatusCodes.Status409Conflict, detail: "The draft changed. Reload before saving again.");

        TempData["Conflict"] = message;
        return RedirectToAction(nameof(Manage));
    }
}
