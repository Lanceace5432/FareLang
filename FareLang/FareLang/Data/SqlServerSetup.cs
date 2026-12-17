using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FareLang.Data;

internal static class SqlServerSetup
{
    private const string ConnectionName = "FareLangSqlServer";
    private const string SetupMessage =
        "Set ConnectionStrings:FareLangSqlServer with a SQL Server instance and database " +
        "(PowerShell variable ConnectionStrings__FareLangSqlServer), or use the frontend profile for demo data.";

    public static void AddFareLangDatabase(
        this IServiceCollection services, IConfiguration configuration, bool seedSampleFares)
    {
        var connectionString = configuration.GetConnectionString(ConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(SetupMessage);

        try
        {
            var settings = new SqlConnectionStringBuilder(connectionString);
            if (string.IsNullOrWhiteSpace(settings.DataSource) || string.IsNullOrWhiteSpace(settings.InitialCatalog))
                throw new InvalidOperationException(SetupMessage);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or NotSupportedException)
        {
            // Provider parse errors can include parts of a malformed connection string.
            throw new InvalidOperationException(SetupMessage);
        }

        services.AddDbContext<ApplicationDbContext>(options =>
        {
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "farelang"));
            if (seedSampleFares)
            {
                options.UseAsyncSeeding((context, _, _) => FareMatrixSeeder.SeedAsync((ApplicationDbContext)context))
                    .UseSeeding((context, _) => FareMatrixSeeder.Seed((ApplicationDbContext)context));
            }
        });

        // Repositories and account services share the same scoped SQL Server connection.
        services.AddScoped<FareLangDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
    }

    public static async Task CheckDatabaseAsync(ApplicationDbContext db)
    {
        var target = await db.Database.SqlQuery<DatabaseTarget>($"""
            SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) AS ServerName,
                   DB_NAME() AS DatabaseName
            """).SingleAsync();
        Console.WriteLine($"SQL Server {target.ServerName} | Database {target.DatabaseName}");
    }

    private sealed record DatabaseTarget(string ServerName, string DatabaseName);
}
