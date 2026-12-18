using System.Data;
using System.Globalization;
using System.Data.Common;

namespace FareLang.Transfer;

internal static class SourceValues
{
    // PostgreSQL numeric can exceed decimal's scale. Inspect the exact text before
    // the driver or decimal parser can round an otherwise invisible fraction.
    internal static decimal ParseNumeric(string text, int scale)
    {
        var point = text.IndexOf('.');
        if (point >= 0 && text.Length - point - 1 > scale &&
            text.AsSpan(point + 1 + scale).ContainsAnyExcept('0'))
            throw new TransferException("Numeric conversion would lose fractional digits.");

        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value))
            throw new TransferException("Non-finite or unrepresentable source numeric.");
        RequirePrecision(value, scale);
        return value;
    }

    internal static void RequirePrecision(decimal value, int scale)
    {
        var limit = scale switch
        {
            2 => 10_000_000_000_000_000m,
            9 => 1_000_000_000m,
            _ => throw new ArgumentOutOfRangeException(nameof(scale))
        };
        if (value <= -limit || value >= limit || decimal.Round(value, scale) != value)
            throw new TransferException($"Value does not fit decimal(18,{scale}) exactly.");
    }

    // No inferred keys or Load/merge semantics. Keep every row for duplicate checks.
    public static async Task<DataTable> ReadAsync(string table, DbDataReader reader)
    {
        var rows = new DataTable(table);
        for (int i = 0; i < reader.FieldCount; i++)
        {
            var name = reader.GetName(i);
            var type = reader.GetFieldType(i);
            if (name is "BaseFare" or "RatePerKm" or "cumulative_km")
                type = typeof(decimal);
            var column = rows.Columns.Add(name, type);
            if (type == typeof(DateTime))
                column.DateTimeMode = name == "EffectiveDate" ? DataSetDateTime.Unspecified : DataSetDateTime.Utc;
        }

        while (await reader.ReadAsync())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            for (int i = 0; i < values.Length; i++)
            {
                var name = rows.Columns[i].ColumnName;
                if (values[i] is DateTime instant && name != "EffectiveDate")
                    RequireUtc(instant);
                if (values[i] is string text && rows.Columns[i].DataType == typeof(decimal))
                    values[i] = ParseNumeric(text, name == "cumulative_km" ? 9 : 2);
            }
            rows.Rows.Add(values);
        }
        return rows;
    }

    public static void RequireUtc(DateTime instant)
    {
        if (instant.Kind != DateTimeKind.Utc || instant.Ticks % 10 != 0)
            throw new TransferException("A timestamp must be UTC and fit datetime2(6) exactly.");
    }

    // Latin1_General_100_BIN2 keys compare case-sensitively, but SQL Server
    // pads strings with spaces. Never trim, case-fold or normalize source keys.
    public static bool ValidId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= 200 && id == id.Trim() &&
        !id.Any(char.IsControl) &&
        !id.Any(c => c == '\uFEFF') && id.EnumerateRunes().All(r => r.Value != 0xFFFD);
}
