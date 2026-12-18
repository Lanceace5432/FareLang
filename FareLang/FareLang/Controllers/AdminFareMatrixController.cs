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
        return model.Revision.HasValue ? View("Draft", model) : View(model);
    }

    [HttpPost("SaveChanges")]
    public async Task<IActionResult> SaveChanges([FromForm] FareMatrixDraftModel model,
        [FromForm] bool confirmed, [FromForm] DateOnly? expectedDate,
        [FromServices] FareLang.Data.ApplicationDbContext db)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (!confirmed) ModelState.AddModelError("", "Confirm publication before saving changes.");
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await service.LoadContextAsync(model);
            if (model.LatestPublishedDate != expectedDate || model.Revision.HasValue)
                return StaleDraft();
            if (!ModelState.IsValid) return View(nameof(Manage), model);

            var revision = await service.SaveAsync(model, actor);
            await service.PublishAsync(revision, confirmed, actor);
            await transaction.CommitAsync();
            TempData["Feedback"] = $"Changes saved. Effective {model.EffectiveDate:d MMM yyyy}.";
            return RedirectToAction(nameof(Manage));
        }
        catch (FareDraftConflictException) { return StaleDraft(); }
        catch (Exception ex) when (ex is ValidationException or InvalidFareRuleException)
        {
            ModelState.AddModelError("", ex.Message);
            return View(nameof(Manage), model);
        }
    }

    [HttpGet("History")]
    public async Task<IActionResult> History()
    {
        return View(await service.GetHistoryPageAsync());
    }

    [HttpGet("Review")]
    public async Task<IActionResult> Review()
    {
        var model = await service.GetEditorAsync();
        if (model.Revision == null) return RedirectToAction(nameof(Manage));
        try
        {
            await service.PreviewAsync(model);
            return View(model);
        }
        catch (FareDraftConflictException) { return StaleDraft(); }
        catch (ValidationException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost("Publish")]
    public Task<IActionResult> Publish([FromForm] Guid revision, [FromForm] bool confirmed) =>
        ApplyAsync(actor => service.PublishAsync(revision, confirmed, actor), nameof(History));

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
            TempData["Feedback"] = next == nameof(History)
                ? "Fare matrix published." : "Version restored as a draft. Review it before publishing.";
            return RedirectToAction(next);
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
            return View("Draft", model);
        }

        try
        {
            if (save)
            {
                var creator = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(creator))
                    return Forbid();
                await service.SaveAsync(model, creator);
                TempData["Feedback"] = "Draft saved. Review it before publishing.";
                return RedirectToAction(nameof(Manage));
            }

            await service.PreviewAsync(model);
            return browser ? View("Draft", model) : Json(model);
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
        return browser ? View("Draft", model) : ValidationProblem(ModelState);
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
