using FareLang.Models;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace FareLang.Controllers
{
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public class HomeController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }

        [HttpGet("/Report/Create")]
        public IActionResult Report()
        {
            Response.Headers["Referrer-Policy"] = "no-referrer";
            return Redirect(ExternalLinks.LtfrbComplaints);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
