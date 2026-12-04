using FareLang.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    [HttpGet("/Admin/Account/RequestFailed")]
    [HttpGet("/Account/RequestFailed")]
    public IActionResult RequestFailed() => View();

    [HttpGet("/Admin/Account/RequestSubmitted")]
    [HttpGet("/Account/RequestSubmitted")]
    public IActionResult RequestSubmitted() => View();

    [HttpGet("/Admin/Account/Request")]
    [HttpGet("/Account/Request")]
    public IActionResult RequestAccount() => View("Request", new AdminRequestViewModel());

    [HttpPost("/Admin/Account/Request")]
    [HttpPost("/Account/Request")]
    [ValidateAntiForgeryToken]
    public IActionResult RequestAccount(AdminRequestViewModel model)
    {
        if (ModelState.IsValid)
        {
            return RedirectToAction(nameof(RequestSubmitted));
        }

        model.Password = string.Empty;
        ModelState.SetModelValue(nameof(model.Password), string.Empty, string.Empty);
        return View("Request", model);
    }

    [HttpGet("/Admin/Account/Login")]
    [HttpGet("/Account/Login")]
    public IActionResult Login() => View(new AdminLoginViewModel());

    [HttpPost("/Admin/Account/Login")]
    [HttpPost("/Account/Login")]
    [ValidateAntiForgeryToken]
    public IActionResult Login(AdminLoginViewModel model)
    {
        if (ModelState.IsValid)
        {
            // Replace with real administrator authentication before enabling sign-in.
            ModelState.AddModelError(string.Empty, "The email or password is incorrect.");
        }

        model.Password = string.Empty;
        ModelState.SetModelValue(nameof(model.Password), string.Empty, string.Empty);
        return View(model);
    }
}
