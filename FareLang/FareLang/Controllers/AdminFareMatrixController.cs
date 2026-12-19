using Microsoft.EntityFrameworkCore;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace FareLang.Controllers;

[Authorize(Policy = "AdminOnly")]
[Route("Admin/FareMatrix")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminFareMatrixController(IFareMatrixManagementService service, IWebHostEnvironment environment,
    IAdminFareGuideService guides) : Controller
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
        var model = await service.GetManagementAsync();
        return View(model);
    }

    [HttpPost("SaveChanges")]
    public async Task<IActionResult> SaveChanges([FromForm] FareMatrixDraftModel model,
        [FromForm] bool confirmed, [FromForm] DateOnly? expectedDate,
        [FromForm] int? expectedVersion,
        [FromServices] FareLang.Data.FareLangDbContext db)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (!confirmed) ModelState.AddModelError("", "Confirm publication before saving changes.");
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Serialize publications before checking the editor snapshot.
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlRawAsync(
                    """LOCK TABLE farelang."FareMatrixVersions" IN SHARE ROW EXCLUSIVE MODE""");
            await service.LoadContextAsync(model);
            if (model.LatestPublishedDate != expectedDate || model.Current?.VersionNumber != expectedVersion)
                return StaleDraft();
            // Use the Manila date at save time, even if the editor was opened yesterday.
            model.EffectiveDate = service.Today;
            ModelState.Remove(nameof(model.EffectiveDate));
            if (!ModelState.IsValid) return View(nameof(Manage), model);

            var revision = await service.SaveAsync(model, actor);
            await service.PublishAsync(revision, confirmed, actor);
            await transaction.CommitAsync();
            TempData["Feedback"] = $"Changes saved. Rates are now effective ({model.EffectiveDate:d MMM yyyy}).";
            return RedirectToAction(nameof(Manage));
        }
        catch (FareDraftConflictException) { return StaleDraft(); }
        catch (Exception ex) when (ex is ValidationException or InvalidFareRuleException)
        {
            ModelState.AddModelError("", ex.Message);
            return View(nameof(Manage), model);
        }
    }

    [HttpPost("Publish")]
    public Task<IActionResult> Publish([FromForm] Guid revision, [FromForm] bool confirmed) =>
        ApplyAsync(actor => service.PublishAsync(revision, confirmed, actor));

    [HttpPost("Restore")]
    public Task<IActionResult> Restore([FromForm] int versionNumber, [FromForm] DateOnly effectiveDate,
        [FromForm] string note) =>
        ApplyAsync(actor => service.RestoreAsync(versionNumber, effectiveDate, note, actor));

    private async Task<IActionResult> ApplyAsync(Func<string, Task> change)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            await change(actor);
            return RedirectToAction(nameof(Manage));
        }
        catch (FareDraftConflictException) { return StaleDraft(); }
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
        catch (FareDraftConflictException)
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
            TempData["Feedback"] = "Draft discarded. Published rates are unchanged.";
            return RedirectToAction(nameof(Manage));
        }
        catch (FareDraftConflictException)
        {
            return StaleDraft();
        }
    }

    private IActionResult StaleDraft()
    {
        if (Request.GetTypedHeaders().Accept?.Any(t =>
            t.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase) && t.Quality != 0) == true)
        {
            Response.StatusCode = StatusCodes.Status409Conflict;
            return View("Conflict");
        }
        return Problem(statusCode: StatusCodes.Status409Conflict,
            detail: "The draft changed since you opened it. Reload before making another change.");
    }

    // These development-only screens do not write to the shared draft.
    [HttpGet("Traditional")]
    public Task<IActionResult> Traditional() => Guide(isModern: false);

    [HttpGet("EJeep")]
    public Task<IActionResult> EJeep() => Guide(isModern: true);

    [HttpGet("Edit")]
    public async Task<IActionResult> Edit(string? category)
    {
        if (!environment.IsDevelopment()) return NotFound();

        var model = await guides.GetEditAsync(category == "EJeep");
        return model is null
            ? StatusCode(StatusCodes.Status503ServiceUnavailable, "Published fares are unavailable.")
            : View(model);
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

    private async Task<IActionResult> Guide(bool isModern)
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        return View("~/Views/FareMatrix/Index.cshtml", await guides.LoadAdminAsync(isModern));
    }
}
