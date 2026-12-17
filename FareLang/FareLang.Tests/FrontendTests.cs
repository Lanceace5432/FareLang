using FareLang.Data;
using FareLang.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;

namespace FareLang.Tests;

public class FrontendTests
{
    private static WebApplicationBuilder Builder(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = environment
        });
        builder.WebHost.UseTestServer();
        builder.Configuration["FARELANG_SECRETS_DIR"] = null;
        builder.Configuration["ConnectionStrings:FareLangDb"] = "";
        builder.Configuration["ConnectionStrings:FareLangSqlServer"] = "";
        return builder;
    }

    [Fact]
    public async Task FrontendRunsWithoutSecretsAndCachesOnlyAnAnonymousShell()
    {
        await using var app = Program.CreateApp(Builder("Frontend"));
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var scope = app.Services.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<FareLangDbContext>());
        Assert.Null(scope.ServiceProvider.GetService<ApplicationDbContext>());
        Assert.Null(scope.ServiceProvider.GetService<IFareMatrixDraftRepository>());
        var request = await client.GetStringAsync("/Admin/Account/Request");
        Assert.Contains("Account requests unavailable", request);
        Assert.DoesNotContain("type=\"password\"", request);
        Assert.Contains("data-route-source=\"demo\"", await client.GetStringAsync("/Calculator"));
        var data = await client.GetFromJsonAsync<RouteSnapshot>("/api/routes");
        Assert.Equal("demo", data!.Source);
        Assert.DoesNotContain(data.Journeys, j => j.Confidence == "Verified");
        Assert.Contains("Matrix version 1", await client.GetStringAsync("/FareMatrix/EJeep"));
        using var shell = await client.GetAsync("/Calculator/Offline");
        shell.EnsureSuccessStatusCode();
        Assert.False(shell.Headers.Contains("Set-Cookie"));
        Assert.DoesNotContain("__RequestVerificationToken", await shell.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FrontendIgnoresBackendSettingsEvenIfPresent()
    {
        var builder = Builder("Frontend");
        const string email = "test@example.test";
        var password = Guid.NewGuid().ToString();
        builder.Configuration["ConnectionStrings:FareLangDb"] = "Host=unused";
        builder.Configuration["ConnectionStrings:FareLangSqlServer"] = "Server=unused;Database=unused";
        builder.Configuration["Admin:Email"] = email;
        builder.Configuration["Admin:PasswordHash"] = new PasswordHasher<string>().HashPassword(email, password);
        await using var app = Program.CreateApp(builder);
        Assert.IsType<InMemoryFareMatrixRepository>(app.Services.GetRequiredService<IFareMatrixRepository>());
        using var scope = app.Services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<AdminCredentials>().AuthenticateAsync(email, password));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void BackendRequiresAConnection(string environment)
    {
        var builder = Builder(environment);
        builder.Configuration["ConnectionStrings:FareLangDb"] = "Host=localhost;Database=legacy";
        var error = Assert.Throws<InvalidOperationException>(() => Program.CreateApp(builder));
        Assert.Contains("ConnectionStrings:FareLangSqlServer", error.Message);
    }
}
