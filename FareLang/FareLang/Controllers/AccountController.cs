using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace FareLang.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AccountController(AdminCredentials credentials, ILogger<AccountController> logger) : Controller
{
    [AllowAnonymous]
    [HttpGet("/Admin/Account/RequestFailed")]
    [HttpGet("/Account/RequestFailed")]
    [HttpGet("/Admin/Account/RequestSubmitted")]
    [HttpGet("/Account/RequestSubmitted")]
    [HttpGet("/Admin/Account/Request")]
    [HttpGet("/Account/Request")]
    public IActionResult RequestAccount() => View("Request");

    [AllowAnonymous]
    [HttpGet("/Admin/Account/Login")]
    [HttpGet("/Account/Login")]
    public IActionResult Login() => User.IsInRole(AdminCredentials.Role)
        ? LocalRedirect("~/Admin") : View(new AdminLoginViewModel());

    [AllowAnonymous]
    [EnableRateLimiting("AdminLogin")]
    [HttpPost("/Admin/Account/Login")]
    [HttpPost("/Account/Login")]
    public async Task<IActionResult> Login([FromForm] AdminLoginViewModel model)
    {
        if (ModelState.IsValid)
        {
            var email = credentials.Authenticate(model.Email, model.Password);
            if (email != null)
            {
                var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, email),
                    new Claim(ClaimTypes.Name, email),
                    new Claim(ClaimTypes.Role, AdminCredentials.Role)
                ], CookieAuthenticationDefaults.AuthenticationScheme);
                await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
                logger.LogInformation("Administrator signed in.");
                return LocalRedirect("~/Admin");
            }
            ModelState.AddModelError(string.Empty, "The email or password is incorrect.");
        }

        logger.LogWarning("Administrator sign-in failed.");
        model.Password = string.Empty;
        ModelState.SetModelValue(nameof(model.Password), string.Empty, string.Empty);
        return View(model);
    }

    [HttpGet("/Admin")]
    public IActionResult Index() => View();

    [HttpPost("/Admin/Account/Logout")]
    [HttpPost("/Account/Logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return LocalRedirect("~/Admin/Account/Login");
    }
}
