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
    public async Task<IActionResult> Index() => View(await service.GetEditorAsync());

    [HttpPost("Preview")]
    public Task<IActionResult> Preview([FromForm] FareMatrixDraftModel model) =>
        HandleFormAsync(model, save: false);

    [HttpPost("Save")]
    public Task<IActionResult> Save([FromForm] FareMatrixDraftModel model) =>
        HandleFormAsync(model, save: true);

    private async Task<IActionResult> HandleFormAsync(FareMatrixDraftModel model, bool save)
    {
        if (!ModelState.IsValid)
        {
            await service.LoadContextAsync(model);
            return View("Index", model);
        }

        try
        {
            if (save)
            {
                var creator = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(creator))
                    return Forbid();
                await service.SaveAsync(model, creator);
                TempData["Notice"] = "Draft saved.";
                return RedirectToAction(nameof(Index));
            }

            await service.PreviewAsync(model);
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
            return StaleDraft(model);
        }
        return View("Index", model);
    }

    [HttpPost("Discard")]
    public async Task<IActionResult> Discard([FromForm] Guid revision)
    {
        if (!ModelState.IsValid || revision == Guid.Empty)
            return BadRequest();
        try
        {
            await service.DiscardAsync(revision);
            TempData["Notice"] = "Draft discarded.";
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateConcurrencyException)
        {
            return StaleDraft(await service.GetEditorAsync());
        }
    }

    private ViewResult StaleDraft(FareMatrixDraftModel model)
    {
        model.Conflict = true;
        ModelState.AddModelError("", "The draft changed since you opened it. Reload before making another change.");
        Response.StatusCode = StatusCodes.Status409Conflict;
        return View("Index", model);
    }
}
