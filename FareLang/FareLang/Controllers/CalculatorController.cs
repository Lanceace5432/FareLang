using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers
{
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public class CalculatorController : Controller
    {
        public IActionResult Index()
        {
            return View();   
        }
    }
}
