using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace FareLang.Tests;

// Only the local instance is configurable. Every test owns a new catalog.
internal sealed class SqlServerTestDatabase
{
    private readonly string _instance;

    public SqlServerTestDatabase()
    {
        var instance = Environment.GetEnvironmentVariable("FARELANG_TEST_SQL_INSTANCE")?.Trim();
        _instance = string.IsNullOrEmpty(instance) ? @".\SQLEXPRESS" : instance;
        if (!Regex.IsMatch(_instance, @"\A(?:\.|localhost|\(localdb\))\\[a-z0-9_-]+\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidOperationException(
                @"Set FARELANG_TEST_SQL_INSTANCE to a local instance such as .\SQLEXPRESS or (localdb)\MSSQLLocalDB.");
    }

    public string Name { get; private set; } = string.Empty;
    public string ConnectionString => Settings(Name);

    private string Settings(string name) => new SqlConnectionStringBuilder
    {
        DataSource = _instance, InitialCatalog = name, IntegratedSecurity = true,
        Encrypt = true, TrustServerCertificate = true, Pooling = false, ConnectTimeout = 60
    }.ConnectionString;

    public async Task CreateAsync(int issue)
    {
        var name = $"FareLang{issue}_Test_{Guid.NewGuid():N}";
        await ExecuteOnMasterAsync($"CREATE DATABASE [{name}]");
        Name = name;
    }

    public async Task DropAsync()
    {
        if (Name.Length == 0) return;
        await ExecuteOnMasterAsync($"DROP DATABASE [{Name}]");
        Name = string.Empty;
    }

    private async Task ExecuteOnMasterAsync(string sql)
    {
        await using var connection = new SqlConnection(Settings("master"));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 90 };
        await command.ExecuteNonQueryAsync();
    }
}
