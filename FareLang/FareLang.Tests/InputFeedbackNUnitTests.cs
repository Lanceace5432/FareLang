using System.Net;
using System.Text.Json;
using FareLang.Controllers;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Category("InputFeedback")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class InputFeedbackNUnitTests : AdminTestHost
{
    [SetUp]
    public Task Start() => StartHostAsync();

    [TearDown]
    public Task Stop() => StopHostAsync();

    // Count every write on this fixture's shared SQLite connection, including
    // updates that leave the row count and draft revision unchanged.
    private async Task<long> Writes()
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT total_changes()";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [TestCase(null, "Enter your email address.")]
    [TestCase("   ", "Enter your email address.")]
    [TestCase("two@@example.org", "Enter a valid email address.")]
    [TestCase(Email, null)]
    public async Task LoginBindsOnlySubmittedFields(string? email, string? error)
    {
        const string path = "/Admin/Account/Login";
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await GetFormToken(path),
            ["Password"] = _password
        };
        if (email != null) fields.Add("Email", email);
        var before = await Writes();

        using var response = await _client.PostAsync(path + "?Email=" + Uri.EscapeDataString(Email),
            new FormUrlEncodedContent(fields));

        Assert.That(await Writes(), Is.EqualTo(before));
        if (error == null)
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/Admin"));
            return;
        }
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain(error).And.Not.Contain(_password));
        Assert.That((await _client.GetAsync(Editor + "/Manage")).StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [TestCase("TraditionalBaseFare", "0")]
    [TestCase("TraditionalRatePerKm", "-1")]
    [TestCase("ModernRatePerKm", "1.001")]
    [TestCase("ModernBaseFare", "")]
    [TestCase("EffectiveDate", "not-a-date")]
    [TestCase("Source", "  ")]
    [TestCase("ChangeNote", "")]
    public async Task InvalidEditReportsFieldAndPreservesExistingDraft(string field, string value)
    {
        var fields = await PrepareDraftSubmission();
        using var created = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(fields));
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var original = await GetDraft();
        fields["Revision"] = original.Revision!.Value.ToString();
        fields[field] = value;
        var before = await Writes();

        using var response = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(fields));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("errors").GetProperty(field)[0].GetString(), Is.Not.Empty);
        Assert.That((await GetDraft()).Revision, Is.EqualTo(original.Revision));
        Assert.That(await Writes(), Is.EqualTo(before));
    }

    [TestCase(null, 0, 4, "Type", FareQuotePageModel.TypeError)]
    [TestCase(100, 0, 4, "Type", FareQuotePageModel.TypeError)]
    [TestCase(0, null, 4, "PassengerType", FareQuotePageModel.PassengerTypeError)]
    [TestCase(1, -1, 4, "PassengerType", FareQuotePageModel.PassengerTypeError)]
    [TestCase(0, 0, null, "DistanceKm", FareQuotePageModel.DistanceError)]
    [TestCase(0, 0, 0.99, "DistanceKm", FareQuotePageModel.DistanceError)]
    [TestCase(1, 1, 50.01, "DistanceKm", FareQuotePageModel.DistanceError)]
    public async Task InvalidQuoteClearsPreviousPrice(int? type, int? passenger, double? km, string field, string message)
    {
        using var scope = _app.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IFareQuoteService>();
        var model = new FareQuotePageModel
        {
            Type = (JeepneyType?)type, PassengerType = (PassengerType?)passenger, DistanceKm = (decimal?)km,
            Quote = await service.CalculateFareQuoteAsync(JeepneyType.Traditional, 4m, PassengerType.Regular)
        };
        var controller = new FareQuoteController(service);
        var before = await Writes();

        var result = await controller.Calculate(model);

        // Revision serves the legacy view until the inline calculator in #157 lands.
        if (result is ViewResult view)
        {
            Assert.That(view.ViewName, Is.EqualTo("Index"));
            Assert.That(view.Model, Is.SameAs(model));
        }
        else Assert.That(result, Is.TypeOf<BadRequestObjectResult>());
        Assert.That(controller.ModelState[field]!.Errors.Single().ErrorMessage, Is.EqualTo(message));
        Assert.That(model.Quote, Is.Null);
        Assert.That(await Writes(), Is.EqualTo(before));
    }

    [TestCase(JeepneyType.Traditional, PassengerType.Regular, 1, 14, 14)]
    [TestCase(JeepneyType.Traditional, PassengerType.Student, 4, 14, 11.25)]
    [TestCase(JeepneyType.Modern, PassengerType.SeniorCitizen, 4, 17, 13.50)]
    [TestCase(JeepneyType.Modern, PassengerType.Pwd, 7, 24.25, 19.25)]
    [TestCase(JeepneyType.Traditional, PassengerType.Pwd, 50, 106, 84.75)]
    [TestCase(JeepneyType.Modern, PassengerType.Student, 50, 127.50, 102)]
    public async Task QuoteShowsPublishedRegularAndFinalAmount(JeepneyType vehicle, PassengerType passenger,
        decimal km, decimal regular, decimal final)
    {
        using var scope = _app.Services.CreateScope();
        var controller = new FareQuoteController(scope.ServiceProvider.GetRequiredService<IFareQuoteService>());
        var model = new FareQuotePageModel { Type = vehicle, PassengerType = passenger, DistanceKm = km };
        var before = await Writes();

        var result = await controller.Calculate(model);

        Assert.That(controller.ModelState.IsValid, Is.True);
        if (result is ViewResult view) Assert.That(view.Model, Is.SameAs(model));
        else Assert.That((result as JsonResult)?.Value, Is.SameAs(model.Quote));
        Assert.That(model.Quote!.RegularFare, Is.EqualTo(regular));
        Assert.That(model.Quote.FinalFare, Is.EqualTo(final));
        Assert.That(await Writes(), Is.EqualTo(before));
    }

    [TestCase("Estimated", true, 4, false)]
    [TestCase("Verified", false, 4, false)]
    [TestCase("Verified", true, 4, true)]
    [TestCase("Verified", true, 4.1, false)]
    [TestCase("Verified", true, 50, true)]
    public void EstimatedOrUnapprovedAmountsCannotUseTheMatrixLabel(
        string confidence, bool eligible, decimal km, bool matrixLabel)
    {
        var trip = new PublicJourney("a", "b", "Modern", "route", confidence, km, 17m, 13.5m, eligible);

        var showMatrix = trip.IsMatrixFare;

        Assert.That(showMatrix, Is.EqualTo(matrixLabel));
    }

    [Test]
    public async Task MissingRouteViewReturnsUnavailableFeedbackWithoutWriting()
    {
        // The isolated fixture has published rules but no SQL Server transit view.
        var before = await Writes();

        using var response = await _client.GetAsync("/api/routes");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("title").GetString(),
            Is.EqualTo("Route and fare data are temporarily unavailable."));
        Assert.That(body.RootElement.TryGetProperty("estimateFares", out _), Is.False);
        Assert.That(await Writes(), Is.EqualTo(before));
    }
}
