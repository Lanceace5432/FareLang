using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers
{
    public class CalculatorController : Controller
    {
        public IActionResult Index()
        {
            return View();   
        }
    }
}