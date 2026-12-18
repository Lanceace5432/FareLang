
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Mvc;

namespace FareLang.Controllers
{
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public class FareQuoteController : Controller
    {
        private readonly IFareQuoteService _service;

        public FareQuoteController(
            IFareQuoteService service)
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
        public async Task<IActionResult> Calculate(
            [FromForm, Bind("Type,PassengerType,DistanceKm")] FareQuotePageModel model)
        {
            model.Quote = null;
            if (!ModelState.IsValid)
                return View("Index", model);

            if (model.Type is not JeepneyType type || !Enum.IsDefined(type))
            {
                ModelState.AddModelError(nameof(model.Type), FareQuotePageModel.TypeError);
                return View("Index", model);
            }

            if (model.PassengerType is not PassengerType passengerType || !Enum.IsDefined(passengerType))
            {
                ModelState.AddModelError(nameof(model.PassengerType), FareQuotePageModel.PassengerTypeError);
                return View("Index", model);
            }

            if (model.DistanceKm is not decimal distanceKm)
            {
                ModelState.AddModelError(nameof(model.DistanceKm), FareQuotePageModel.DistanceError);
                return View("Index", model);
            }

            try
            {
                model.Quote = await _service.CalculateFareQuoteAsync(type, distanceKm, passengerType);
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
