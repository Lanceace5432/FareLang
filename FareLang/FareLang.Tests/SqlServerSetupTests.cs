using System.Data;
using FareLang.Data;
using FareLang.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FareLang.Tests;

public sealed class SqlServerSetupTests
{
    [Theory]
    [InlineData("--check-database", "--migrate")]
    [InlineData("--schema-only", "--check-database")]
    [InlineData("--urls", "http://localhost:0", "--migrate")]
    [InlineData("--check-database=true")]
    public async Task InvalidDatabaseCommandsExitBeforeCreatingAHost(params string[] args)
    {
        var exitCode = await Program.Main(args);

        Assert.Equal(2, exitCode);
    }

    private static WebApplicationBuilder Backend(string? connection)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            EnvironmentName = "Testing"
        });
        builder.WebHost.UseTestServer();
        builder.Configuration["FARELANG_SECRETS_DIR"] = null;
        builder.Configuration["ConnectionStrings:FareLangDb"] = "Host=unused;Database=legacy";
        builder.Configuration["ConnectionStrings:FareLangSqlServer"] = connection;
        return builder;
    }

    [Fact]
    public async Task BackendUsesOneSqlServerContextPerScopeWithoutOpeningTheDatabase()
    {
        var builder = Backend(@"Server=.\OTHERINSTANCE;Database=FareLangTest;Integrated Security=True");

        await using var app = Program.CreateApp(builder);
        await using var first = app.Services.CreateAsyncScope();
        await using var second = app.Services.CreateAsyncScope();
        var db = first.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var connection = db.Database.GetDbConnection();

        Assert.True(db.Database.IsSqlServer());
        Assert.Equal(@".\OTHERINSTANCE", connection.DataSource);
        Assert.Equal("FareLangTest", connection.Database);
        Assert.Same(db, first.ServiceProvider.GetRequiredService<FareLangDbContext>());
        Assert.NotSame(db, second.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        var reader = first.ServiceProvider.GetRequiredService<IFareMatrixReader>();
        Assert.IsType<FareMatrixRepository>(reader);
        Assert.Same(reader, first.ServiceProvider.GetRequiredService<IFareMatrixRepository>());
        Assert.Same(reader, first.ServiceProvider.GetRequiredService<IFareMatrixDraftRepository>());
        Assert.NotSame(reader, second.ServiceProvider.GetRequiredService<IFareMatrixReader>());
        Assert.IsType<FareMatrixService>(first.ServiceProvider.GetRequiredService<IFareMatrixManagementService>());
        Assert.IsType<FareCalculationService>(first.ServiceProvider.GetRequiredService<IFareQuoteService>());
        Assert.Equal("database", first.ServiceProvider.GetRequiredService<IRouteData>().Source);
        Assert.DoesNotContain("20261213025100_InitialPostgresFareMatrix", db.Database.GetMigrations());
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("Server=localhost")]
    [InlineData("Database=FareLangTest")]
    [InlineData("Host=localhost;Database=legacy;Password=private-marker")]
    [InlineData("Server=localhost;Database=unused;Connect Timeout=private-marker")]
    [InlineData("Server=localhost;Database=unused;Network Library=private-marker")]
    public void MissingOrInvalidSqlServerSettingsFailWithoutDisclosingValues(string? connection)
    {
        var builder = Backend(connection);

        var error = Assert.Throws<InvalidOperationException>(() => Program.CreateApp(builder));

        Assert.Contains("ConnectionStrings:FareLangSqlServer", error.Message);
        Assert.DoesNotContain("private-marker", error.ToString());
    }
}
