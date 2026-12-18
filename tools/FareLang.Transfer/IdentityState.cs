using System.Data;
using Microsoft.Data.SqlClient;

namespace FareLang.Transfer;

// last_value distinguishes a never-used identity from an allocated 1.
// IDENT_CURRENT alone can report the seed for either case.
internal readonly record struct IdentityState(int? Versions, int? Rules)
{
    public static async Task<IdentityState> ReadAsync(SqlConnection db, SqlTransaction tx)
    {
        const string sql = """
            SELECT t.name, CONVERT(int, i.last_value)
            FROM sys.identity_columns i JOIN sys.tables t ON t.object_id = i.object_id
            WHERE t.schema_id = SCHEMA_ID(N'farelang') AND i.name = N'Id'
              AND CONVERT(int, i.seed_value) = 1 AND CONVERT(int, i.increment_value) = 1
              AND t.name IN (N'FareMatrixVersions', N'FareRules')
            """;
        await using var command = new SqlCommand(sql, db, tx);
        await using var reader = await command.ExecuteReaderAsync();
        var counters = new Dictionary<string, int?>(StringComparer.Ordinal);
        while (await reader.ReadAsync())
            counters.Add(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetInt32(1));
        if (!counters.TryGetValue("FareMatrixVersions", out var versions) || !counters.TryGetValue("FareRules", out var rules))
            throw new TransferException("Expected two visible fare IDENTITY(1,1) counters.");
        return new(versions, rules);
    }

    public void RequireFresh()
    {
        if (Versions.HasValue || Rules.HasValue)
            throw new TransferException("Identity allocation detected. Use a fresh schema-only database.");
    }

    public void CheckHeadroom(IReadOnlyDictionary<TransferMapping, DataTable> tables)
    {
        Check(Versions, tables[TransferMapping.Versions]);
        Check(Rules, tables[TransferMapping.Rules]);
    }

    private static void Check(int? counter, DataTable rows)
    {
        var max = rows.AsEnumerable().Max(row => row.Field<int>("Id"));
        if (counter == int.MaxValue || (counter ?? 0) < max)
            throw new TransferException("Unsafe next identity value. Stop and inspect allocation. Do not replay the import.");
    }
}
