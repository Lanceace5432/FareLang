using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("FareMatrix")]
public class FareMatrixController(IFareGuideService guides) : Controller
{
    [HttpGet("")]
    [HttpGet("Traditional")]
    public Task<IActionResult> Index() => Guide(false);

    [HttpGet("EJeep")]
    public Task<IActionResult> EJeep() => Guide(true);

    private async Task<IActionResult> Guide(bool modern)
    {
        var model = await guides.LoadAsync(modern);
        if (model.Version is null)
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return View("Index", model);
    }
}
