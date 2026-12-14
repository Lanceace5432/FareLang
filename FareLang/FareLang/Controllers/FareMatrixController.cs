using FareLang.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[AllowAnonymous]
[Route("FareMatrix")]
public class FareMatrixController : Controller
{
    [HttpGet("")]
    [HttpGet("Traditional")]
    public IActionResult Index() => View(new FareMatrixPageModel(IsModern: false));

    [HttpGet("EJeep")]
    public IActionResult EJeep() => View("Index", new FareMatrixPageModel(IsModern: true));
}
