using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;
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
    public IActionResult RequestAccount() => View("Request", new AdminRequestModel());

    [AllowAnonymous]
    [EnableRateLimiting("AccountRequest")]
    [HttpPost("/Admin/Account/Request")]
    [HttpPost("/Account/Request")]
    public async Task<IActionResult> RequestAccount([FromForm] AdminRequestModel model)
    {
        if (!credentials.Enabled)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return View("Request");
        }
        if (ModelState.IsValid)
        {
            try
            {
                var id = await credentials.RequestAsync(model.FullName, model.Email, model.Password);
                if (id.HasValue)
                {
                    TempData["RequestReference"] = PendingAdminRequest.Reference(id.Value);
                    return LocalRedirect("~/Admin/Account/RequestSubmitted");
                }
                ModelState.AddModelError("", "Unable to create another request. If you already applied, contact the project owner.");
            }
            catch (Exception error) when (error is DbUpdateException or DbException)
            {
                logger.LogError("Could not save an administrator request.");
                Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                ModelState.AddModelError("", "We couldn't save your request. Please try again later.");
            }
        }
        model.Password = "";
        ModelState.SetModelValue(nameof(model.Password), "", "");
        return View("Request", model);
    }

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
            var email = await credentials.AuthenticateAsync(model.Email, model.Password);
            if (email != null)
            {
                var identity = new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, email),
                    new Claim(ClaimTypes.Name, email),
                    new Claim(ClaimTypes.Role, AdminCredentials.Role)
                ], CookieAuthenticationDefaults.AuthenticationScheme);
                if (credentials.IsOwner(model.Email))
                    identity.AddClaim(new Claim(ClaimTypes.Role, AdminCredentials.OwnerRole));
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
    public async Task<IActionResult> Index([FromServices] FareLangDbContext db)
    {
        if (!User.IsInRole(AdminCredentials.OwnerRole)) return View();
        var pending = await db.AdminAccounts.Where(a => a.ApprovedAtUtc == null)
            .OrderBy(a => a.RequestedAtUtc)
            .Select(a => new PendingAdminRequest(a.Id, a.FullName, a.Email, a.RequestedAtUtc))
            .ToListAsync();
        return View(pending);
    }

    [Authorize(Roles = AdminCredentials.OwnerRole)]
    [HttpPost("/Admin/Account/Requests/{id:guid}")]
    public async Task<IActionResult> Review([FromRoute] Guid id, [FromForm] string decision,
        [FromServices] FareLangDbContext db)
    {
        var pending = db.AdminAccounts.Where(a => a.Id == id && a.ApprovedAtUtc == null);
        var now = DateTime.UtcNow;
        int changed;
        switch (decision)
        {
            case "approve":
                changed = await pending.ExecuteUpdateAsync(s => s.SetProperty(a => a.ApprovedAtUtc, now));
                break;
            case "decline":
                changed = await pending.ExecuteDeleteAsync();
                break;
            default:
                return BadRequest();
        }
        if (changed == 0) return Conflict("This request has already been handled. Refresh the dashboard.");
        TempData["ReviewMessage"] = decision == "approve" ? "Account approved." : "Request declined.";
        return LocalRedirect("~/Admin");
    }

    [HttpPost("/Admin/Account/Logout")]
    [HttpPost("/Account/Logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return LocalRedirect("~/Admin/Account/Login");
    }
}
