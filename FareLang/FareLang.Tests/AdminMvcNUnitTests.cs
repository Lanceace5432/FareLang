using System.Net;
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
