using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("FareMatrix")]
public class FareMatrixController(IFareMatrixRepository repository) : Controller
{
    [HttpGet("")]
    [HttpGet("Traditional")]
    public IActionResult Index() => Guide(false);

    [HttpGet("EJeep")]
    public IActionResult EJeep() => Guide(true);

    private IActionResult Guide(bool modern)
    {
        var model = FareMatrixPageModel.Load(repository, modern);
        if (model.Version is null)
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return View("Index", model);
    }
}
