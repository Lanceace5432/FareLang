using System.Net;
using System.Text.RegularExpressions;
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

        // Act using the editor's own hidden fields, including its anti-forgery token.
        second["TraditionalBaseFare"] = "19.75";
        using var preview = await _client.PostAsync(Editor + "/Preview", new FormUrlEncodedContent(second));
        Assert.That(preview.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var stale = EditorFields(await preview.Content.ReadAsStringAsync());
        Assert.That(stale["Revision"], Is.EqualTo(second["Revision"]));
        Assert.That(stale["TraditionalBaseFare"], Is.EqualTo("19.75"));

        first["TraditionalBaseFare"] = "16.25";
        first["ModernBaseFare"] = "21.55";
        using var saved = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(first));
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var winner = await GetDraft();
        using var conflict = await _client.PostAsync(Editor + "/Save", new FormUrlEncodedContent(stale));

        // Assert a fresh request still sees both winning prices and the rotated revision.
        Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(winner.Revision.GetValueOrDefault(), Is.Not.EqualTo(Guid.Empty));
        Assert.That(winner.Revision, Is.Not.EqualTo(original));
        var reloaded = EditorFields(await _client.GetStringAsync(Manage));
        Assert.That(Guid.Parse(reloaded["Revision"]), Is.EqualTo(winner.Revision));
        Assert.That(reloaded["TraditionalBaseFare"], Is.EqualTo("16.25"));
        Assert.That(reloaded["ModernBaseFare"], Is.EqualTo("21.55"));
    }

    private static FormFields EditorFields(string page)
    {
        // The separate discard form has its own revision and token.
        var editor = Regex.Matches(page, @"<form\b[^>]*>.*?</form>", RegexOptions.Singleline)
            .Single(form => form.Value.Contains($"action=\"{Editor}/Save\"", StringComparison.Ordinal));
        var fields = new FormFields();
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
    private sealed class FormFields : List<KeyValuePair<string, string>>
    {
        public string this[string name]
        {
            get => this.Single(field => field.Key == name).Value;
            set => this[IndexOf(this.Single(field => field.Key == name))] = new(name, value);
        }
    }
}
