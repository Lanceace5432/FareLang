using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FareLang.Data;
using FareLang.Models;
using FareLang.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FareLang.Tests;

public abstract class AdminTestHost
{
    protected readonly string _password = Guid.NewGuid().ToString();
    protected const string Email = "approved@example.test";
    protected const string Editor = "/Admin/FareMatrix";
    protected SqliteConnection _connection = null!;
    protected WebApplication _app = null!;
    protected HttpClient _client = null!;

    protected async Task StartHostAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseStaticWebAssets();
        builder.WebHost.UseTestServer();
        // Quotes and draft edits use the same isolated database across HTTP requests.
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<FareLangDbContext>().UseSqlite(_connection).Options;
        await using var db = new FareLangDbContext(options);
        await db.Database.EnsureCreatedAsync();
        await FareMatrixSeeder.SeedAsync(db);
        (await db.FareMatrixVersions.SingleAsync()).EffectiveDate = new DateOnly(2020, 1, 1);
        await db.SaveChangesAsync();
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) =>
            services.Replace(ServiceDescriptor.Singleton(options)));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FARELANG_SECRETS_DIR"] = null,
            ["ConnectionStrings:FareLangDb"] = "Host=localhost;Database=unused",
            ["Admin:Email"] = Email,
            ["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(Email, _password)
        });
        _app = Program.CreateApp(builder);
        // Issue a real session cookie without the Administrator role in this test host only.
        _app.MapPost("/test/commuter", (HttpContext context) =>
            context.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "commuter")], "Cookies"))));
        await _app.StartAsync();
        _client = _app.GetTestClient();
        _client.BaseAddress = new Uri("https://localhost");
    }

    protected async Task StopHostAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        await _connection.DisposeAsync();
    }

    protected static string Cookie(HttpResponseMessage response, string prefix) =>
        response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(prefix)).Split(';')[0];

    private static void RequireOk(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException(
                $"Expected HTTP 200 from {response.RequestMessage?.RequestUri?.AbsolutePath}, got {(int)response.StatusCode}.");
    }

    protected static async Task<string> Token(HttpResponseMessage page)
    {
        var html = await page.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!match.Success) throw new InvalidOperationException("Missing anti-forgery token in the HTML form.");
        return match.Groups[1].Value;
    }

    protected async Task<string> GetFormToken(string path)
    {
        _client.DefaultRequestHeaders.Remove("Cookie");
        using var page = await _client.GetAsync(path);
        RequireOk(page);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(page, ".AspNetCore.Antiforgery"));
        return await Token(page);
    }

    protected async Task<HttpResponseMessage> Login(string email, string password)
    {
        const string path = "/Admin/Account/Login";
        return await _client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = password,
            ["__RequestVerificationToken"] = await GetFormToken(path)
        }));
    }

    // Count every write on this fixture's shared SQLite connection, including
    // updates that leave the row count and draft revision unchanged.
    protected async Task<long> Writes()
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT total_changes()";
        return (long)(await command.ExecuteScalarAsync())!;
    }

    protected async Task<FareMatrixDraftModel> GetDraft()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Editor);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await _client.SendAsync(request);
        RequireOk(response);
        return await response.Content.ReadFromJsonAsync<FareMatrixDraftModel>()
            ?? throw new InvalidOperationException("The editor returned an empty draft response.");
    }

    protected async Task<Dictionary<string, string>> PrepareDraftSubmission()
    {
        using var login = await Login(Email, _password);
        _client.DefaultRequestHeaders.Add("Cookie", Cookie(login, "FareLang.Admin="));
        using var account = await _client.GetAsync("/Admin");
        RequireOk(account);
        return new()
        {
            ["__RequestVerificationToken"] = await Token(account),
            ["TraditionalBaseFare"] = "16",
            ["TraditionalRatePerKm"] = "2",
            ["ModernBaseFare"] = "20",
            ["ModernRatePerKm"] = "3",
            ["EffectiveDate"] = "2021-01-01",
            ["Source"] = "Test fare guide",
            ["ChangeNote"] = "Proposed increase"
        };
    }
}
