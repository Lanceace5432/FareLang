
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers
{
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public class FareQuoteController : Controller
    {
        private readonly FareCalculationService _service;

        public FareQuoteController(
            FareCalculationService service)
        {
            _service = service;
        }

        [HttpGet]
        public IActionResult Index()
        {
            return View(new FareQuotePageModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Calculate(
            [Bind("Type,DistanceKm")] FareQuotePageModel model)
        {
            if (!ModelState.IsValid)
                return View("Index", model);

            try
            {
                DateOnly today = DateOnly.FromDateTime(
                    DateTime.UtcNow.AddHours(8));

                model.Quote = _service.CalculateFareQuote(
                    model.Type,
                    model.DistanceKm,
                    today
                );
            }
            catch (InvalidOperationException)
            {
                ModelState.AddModelError(
                    "",
                    "No applicable fare matrix is available.");
            }
            catch (ArgumentException ex)
            {
                ModelState.AddModelError(
                    nameof(model.DistanceKm),
                    ex.Message);
            }
            return View("Index", model);
        }
    }
}
