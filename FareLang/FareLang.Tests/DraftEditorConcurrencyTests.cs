using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FareLang.Models;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace FareLang.Tests;

[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class DraftEditorConcurrencyTests : AdminTestHost
{
    private const string Manage = Editor + "/Manage";

    [SetUp]
    public Task StartServer() => StartHostAsync();

    [TearDown]
    public Task StopServer() => StopHostAsync();

    [Test]
    public async Task PreviewPreservesTheRenderedRevisionAndAStaleSaveCannotOverwriteTheWinner()
    {
        // Arrange two tabs on the same saved draft.
        var proposal = await PrepareDraftSubmission();
        _client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        using var created = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(proposal));
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var original = (await GetDraft()).Revision;
        Assert.That(original.GetValueOrDefault(), Is.Not.EqualTo(Guid.Empty));
        var first = EditorFields(await _client.GetStringAsync(Manage));
        var second = EditorFields(await _client.GetStringAsync(Manage));
        Assert.That(Guid.Parse(first["Revision"]), Is.EqualTo(original));
        Assert.That(second["Revision"], Is.EqualTo(first["Revision"]));
        Assert.That(second.Action, Is.EqualTo(first.Action));

        // Act using the editor's own hidden fields, including its anti-forgery token.
        second["TraditionalBaseFare"] = "19.75";
        using var preview = await _client.PostAsync(Editor + "/Preview", second.Post());
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var stale = second;
        if (second.Action == Editor + "/SaveChanges")
        {
            // The single publication form stays open. Preview now returns JSON.
            var result = await preview.Content.ReadFromJsonAsync<FareMatrixDraftModel>();
            Assert.That(result!.Revision, Is.EqualTo(original));
            Assert.That(result.TraditionalBaseFare, Is.EqualTo(19.75m));
            Assert.That(second["confirmed"], Is.EqualTo("true"));
        }
        else
        {
            stale = EditorFields(await preview.Content.ReadAsStringAsync());
        }
        Assert.That(stale["Revision"], Is.EqualTo(second["Revision"]));
        Assert.That(stale["TraditionalBaseFare"], Is.EqualTo("19.75"));

        // A competing draft save rotates the revision without changing the published date.
        first["TraditionalBaseFare"] = "16.25";
        first["TraditionalRatePerKm"] = "2.15";
        first["ModernBaseFare"] = "21.55";
        first["ModernRatePerKm"] = "2.65";
        using var saved = await _client.PostAsync(Editor + "/Save", first.Post());
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var winner = await GetDraft();
        using var conflict = await _client.PostAsync(stale.Action, stale.Post(confirm: true));

        // Assert a fresh request still sees both winning prices and the rotated revision.
        Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(winner.Revision.GetValueOrDefault(), Is.Not.EqualTo(Guid.Empty));
        Assert.That(winner.Revision, Is.Not.EqualTo(original));
        var reload = Manage;
        if (stale.Action == Editor + "/SaveChanges")
        {
            Assert.That(conflict.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/html"));
            var html = await conflict.Content.ReadAsStringAsync();
            reload = Regex.Match(html, @"href=""([^""]+)"">\s*Reload latest rates\s*</a>").Groups[1].Value;
            Assert.That(reload, Is.EqualTo(Manage));
        }
        var reloaded = EditorFields(await _client.GetStringAsync(reload));
        Assert.That(Guid.Parse(reloaded["Revision"]), Is.EqualTo(winner.Revision));
        Assert.That(reloaded["TraditionalBaseFare"], Is.EqualTo("16.25"));
        Assert.That(reloaded["TraditionalRatePerKm"], Is.EqualTo("2.15"));
        Assert.That(reloaded["ModernBaseFare"], Is.EqualTo("21.55"));
        Assert.That(reloaded["ModernRatePerKm"], Is.EqualTo("2.65"));
        Assert.That((await GetDraft()).LatestPublishedDate, Is.EqualTo(new DateOnly(2020, 1, 1)));
    }

    private static FormFields EditorFields(string page)
    {
        // Match the editor, excluding logout and discard forms with their own tokens.
        var editor = Regex.Matches(page, @"<form\b[^>]*>.*?</form>", RegexOptions.Singleline)
            .Single(form => form.Value.Contains("matrix-editor-form", StringComparison.Ordinal));
        var action = Regex.Match(editor.Value, @"<form\b[^>]*\saction=""([^""]+)""").Groups[1].Value;
        Assert.That(action, Is.AnyOf(Editor + "/Save", Editor + "/SaveChanges"));
        var fields = new FormFields(action);
        foreach (Match input in Regex.Matches(editor.Value, @"<input\b[^>]*>"))
        {
            var name = Regex.Match(input.Value, @"\bname=""([^""]+)""");
            if (!name.Success) continue;
            var value = Regex.Match(input.Value, @"\bvalue=""([^""]*)""");
            fields.Add(new(name.Groups[1].Value, WebUtility.HtmlDecode(value.Groups[1].Value)));
        }
        return fields;
    }

    // Preserve repeated MVC __Invariant markers while requiring a single input for each edited value.
    private sealed class FormFields(string action) : List<KeyValuePair<string, string>>
    {
        public string Action { get; } = action;

        public FormUrlEncodedContent Post(bool confirm = false) =>
            new(this.Where(field => field.Key != "confirmed" || confirm));

        public string this[string name]
        {
            get => this.Single(field => field.Key == name).Value;
            set => this[IndexOf(this.Single(field => field.Key == name))] = new(name, value);
        }
    }
}
