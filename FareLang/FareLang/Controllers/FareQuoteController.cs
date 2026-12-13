
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers
{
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
            [FromForm, Bind("Type,DistanceKm")] FareQuotePageModel model)
        {
            model.Quote = null;
            if (!ModelState.IsValid)
                return View("Index", model);

            if (model.Type is not JeepneyType type || !Enum.IsDefined(type))
            {
                ModelState.AddModelError(nameof(model.Type), FareQuotePageModel.TypeError);
                return View("Index", model);
            }

            if (model.DistanceKm is not decimal distanceKm)
            {
                ModelState.AddModelError(nameof(model.DistanceKm), FareQuotePageModel.DistanceError);
                return View("Index", model);
            }

            try
            {
                model.Quote = _service.CalculateFareQuote(type, distanceKm);
            }
            catch (InvalidOperationException ex) when (
                ex is FareMatrixUnavailableException or InvalidFareRuleException)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
            catch (ArgumentOutOfRangeException ex) when (ex.ParamName == nameof(distanceKm))
            {
                ModelState.AddModelError(nameof(model.DistanceKm), FareQuotePageModel.DistanceError);
            }

            return View("Index", model);
        }
    }
}
