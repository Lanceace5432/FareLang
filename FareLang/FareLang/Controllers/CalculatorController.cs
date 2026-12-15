using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers
{
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public class CalculatorController(IWebHostEnvironment environment) : Controller
    {
        [HttpGet]
        public IActionResult Index() => Calculator(offline: false);

        // The service worker fetches this shell without cookies. It contains no form token.
        [HttpGet]
        public IActionResult Offline() => Calculator(offline: true);

        private IActionResult Calculator(bool offline)
        {
            ViewData["RouteSource"] = environment.IsEnvironment("Frontend") ? "demo" : "database";
            ViewData["Offline"] = offline;
            return View("Index");
        }
    }
}
