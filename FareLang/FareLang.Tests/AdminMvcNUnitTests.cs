using System.Net;
using FareLang.Controllers;
using FareLang.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class AdminMvcNUnitTests : AdminTestHost
{
    private const string LoginPath = "/Admin/Account/Login";

    [SetUp]
    public Task StartServer() => StartHostAsync();

    [TearDown]
    public Task StopServer() => StopHostAsync();

    [TestCase(true)]
    [TestCase(false)]
    public async Task RejectedCredentialsDoNotGrantAccessOrWriteData(bool knownEmail)
    {
        var email = knownEmail ? Email : "unknown@example.test";
        var password = knownEmail ? "incorrect-password" : _password;
        var before = await Writes();

        using var login = await Login(email, password);
        using var dashboard = await _client.GetAsync("/Admin");

        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await login.Content.ReadAsStringAsync();
        Assert.That(page, Does.Contain("The email or password is incorrect.").And.Not.Contain(password));
        var cookies = login.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];
        Assert.That(cookies, Has.None.StartsWith("FareLang.Admin="));
        Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(dashboard.Headers.Location?.OriginalString, Is.EqualTo(LoginPath));
        Assert.That(await Writes(), Is.EqualTo(before));
    }

    [Test]
    public async Task InvalidModelPreventsSignInEvenWithConfiguredCredentials()
    {
        using var scope = _app.Services.CreateScope();
        var controller = ActivatorUtilities.CreateInstance<AccountController>(scope.ServiceProvider);
        var model = new AdminLoginViewModel { Email = Email, Password = _password };
        controller.ModelState.AddModelError(nameof(model.Email), "Invalid field");

        var result = await controller.Login(model);

        Assert.That(result, Is.TypeOf<ViewResult>());
        Assert.That(((ViewResult)result).Model, Is.SameAs(model));
        Assert.That(model.Password, Is.Empty);
        Assert.That(controller.ModelState[nameof(model.Password)]!.AttemptedValue, Is.Empty);
        Assert.That(controller.ModelState.ErrorCount, Is.EqualTo(1));
    }

    [TestCase("/Account/Request")]
    [TestCase("/Admin/Account/Request")]
    public async Task RetiredRequestRoutesStayUnavailableToAdministrators(string path)
    {
        var form = await PrepareDraftSubmission();
        var before = await Writes();

        using var get = await _client.GetAsync(path);
        using var post = await _client.PostAsync(path, new FormUrlEncodedContent(form));

        Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
        Assert.That(await Writes(), Is.EqualTo(before));
    }

    [TestCase("Save")]
    [TestCase("Discard")]
    public async Task MissingTokenPreservesExistingDraft(string action)
    {
        var form = await PrepareDraftSubmission();
        using var created = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(form));
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var saved = await GetDraft();
        form["Revision"] = saved.Revision!.Value.ToString();
        form["ModernBaseFare"] = "21";
        form.Remove("__RequestVerificationToken");
        var before = await Writes();

        using var response = await _client.PostAsync($"{Editor}/{action}", new FormUrlEncodedContent(form));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var current = await GetDraft();
        Assert.That(current.Revision, Is.EqualTo(saved.Revision));
        Assert.That(current.ModernBaseFare, Is.EqualTo(saved.ModernBaseFare));
        Assert.That(await Writes(), Is.EqualTo(before));
    }

    [TestCase("", "supplied", "Enter your email address.")]
    [TestCase("missing-domain", "supplied", "Enter a valid email address.")]
    [TestCase(Email, "", "Enter your password.")]
    public async Task InvalidLoginShowsFieldErrorWithoutStartingSession(
        string email, string password, string expectedError)
    {
        using var response = await Login(email, password);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await response.Content.ReadAsStringAsync();
        Assert.That(page, Does.Contain($">{expectedError}</span>"));
        if (password.Length > 0)
            Assert.That(page, Does.Not.Contain(password));
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];
        Assert.That(cookies, Has.None.StartsWith("FareLang.Admin="));
    }

    [Test]
    public async Task SaveChallengesAnonymousUsersAndForbidsCommuters()
    {
        using var anonymous = await _client.PostAsync(Editor + "/Save", null);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymous.Headers.Location?.OriginalString, Is.EqualTo(LoginPath));

        using var commuter = await _client.PostAsync("/test/commuter", null);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(commuter, "FareLang.Admin="));
        using var denied = await _client.PostAsync(Editor + "/Save", null);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task LoginAndLogoutRedirectAndRevokeEditorAccess()
    {
        using var login = await Login(Email, _password);
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(login.Headers.Location?.OriginalString, Is.EqualTo("/Admin"));
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        using var dashboard = await _client.GetAsync(login.Headers.Location);
        Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var logout = await _client.PostAsync("/Admin/Account/Logout",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = await Token(dashboard)
            }));

        Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(logout.Headers.Location?.OriginalString, Is.EqualTo(LoginPath));
        // Replay the original session cookie after logout.
        using var editor = await _client.GetAsync(Editor + "/Manage");
        Assert.That(editor.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(editor.Headers.Location?.OriginalString, Is.EqualTo(LoginPath));
    }

    [Test]
    public async Task SaveWithoutAntiforgeryTokenLeavesDraftEmpty()
    {
        var form = await PrepareDraftSubmission();
        form.Remove("__RequestVerificationToken");

        using var response = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(form));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await GetDraft()).Revision, Is.Null);
    }

    [Test]
    public async Task ValidEditRedirectsAndRefreshingKeepsTheSavedRevision()
    {
        var form = await PrepareDraftSubmission();
        using var created = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(form));
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var original = await GetDraft();
        Assert.That(original.Revision, Is.Not.Null);
        form["Revision"] = original.Revision!.Value.ToString();
        form["ModernBaseFare"] = "21";

        using var updated = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(form));

        Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(updated.Headers.Location?.OriginalString, Is.EqualTo(Editor + "/Manage"));
        var saved = await GetDraft();
        Assert.That(saved.Revision, Is.Not.Null.And.Not.EqualTo(original.Revision));
        Assert.That(saved.ModernBaseFare, Is.EqualTo(21m));
        for (var visit = 0; visit < 2; visit++)
        {
            using var page = await _client.GetAsync(updated.Headers.Location);
            Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That((await GetDraft()).Revision, Is.EqualTo(saved.Revision));
        }
    }
}
