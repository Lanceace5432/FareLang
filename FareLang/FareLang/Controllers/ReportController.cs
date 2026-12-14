using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace FareLang.Controllers;

[AllowAnonymous]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ReportController(ReportTicketService service, TicketRepository repository) : Controller
{
    [HttpGet]
    public IActionResult Create() => View(new ReportFormModel());

    [HttpPost]
    public IActionResult FromQuote([FromForm] string? tripDetails) =>
        View("Create", new ReportFormModel { TripDetails = tripDetails });

    [HttpPost]
    [EnableRateLimiting("ReportSubmission")]
    public async Task<IActionResult> Create([FromForm] ReportFormModel form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(form);

        try
        {
            var reference = await service.SubmitAsync(form, cancellationToken);
            return RedirectToAction(nameof(Status), new { reference });
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException or TimeoutException)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            ModelState.AddModelError("", "We couldn’t confirm that your report was saved. Please try again later.");
            return View(form);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Status(Guid reference, CancellationToken cancellationToken)
    {
        var status = await repository.GetStatusAsync(reference, cancellationToken);
        if (status == null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("Status", null);
        }

        return View(new ReportReceipt(reference, status.Value));
    }
}
