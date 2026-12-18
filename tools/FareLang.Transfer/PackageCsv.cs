using System.Data;
using System.Globalization;
using System.Text;

namespace FareLang.Transfer;

// PostgreSQL COPY CSV distinguishes an unquoted empty field (NULL) from "" (empty text).
// Never trim text, infer types from the first row, or collapse duplicate records.
internal static class PackageCsv
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    internal static IEnumerable<string?[]> Parse(byte[] bytes)
    {
        string csv;
        try { csv = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw new TransferException("Invalid UTF-8 in package CSV."); }
        if (csv.Contains('\0'))
            throw new TransferException("Invalid NUL in package CSV.");

        int pos = csv.StartsWith('\uFEFF') ? 1 : 0;
        int records = 0;
        while (pos < csv.Length)
        {
            // The largest approved file is StopTimes with 1,642 visits and its header.
            if (++records > 1643)
                throw new TransferException("Too many package CSV records.");
            var row = new List<string?>();
            while (true)
            {
                if (row.Count >= 32)
                    throw new TransferException("Too many package CSV fields.");
                if (pos < csv.Length && csv[pos] == '"')
                {
                    pos++;
                    var field = new StringBuilder();
                    while (true)
                    {
                        int end = csv.IndexOf('"', pos);
                        if (end < 0)
                            throw new TransferException("Unclosed package CSV quote.");
                        field.Append(csv, pos, end - pos);
                        pos = end + 1;
                        if (pos == csv.Length || csv[pos] != '"')
                            break;
                        pos++;
                        field.Append('"');
                    }
                    row.Add(field.ToString());
                }
                else
                {
                    int start = pos;
                    while (pos < csv.Length && csv[pos] is not (',' or '\r' or '\n' or '"'))
                        pos++;
                    row.Add(start == pos ? null : csv[start..pos]);
                }

                if (pos == csv.Length)
                    break;
                char separator = csv[pos++];
                if (separator == ',')
                    continue;
                if (separator is not ('\r' or '\n'))
                    throw new TransferException("Invalid package CSV quoting.");
                if (separator == '\r' && pos < csv.Length && csv[pos] == '\n')
                    pos++;
                break;
            }
            yield return row.ToArray();
        }
    }

    internal static DataTable Read(string table, byte[] bytes, string[] columns, DateTime? observedAt = null)
    {
        using var records = Parse(bytes).GetEnumerator();
        if (!records.MoveNext() || !records.Current.SequenceEqual(columns, StringComparer.Ordinal))
            throw new TransferException("Unexpected package CSV header.");

        var result = new DataTable(table) { Locale = Invariant };
        foreach (string name in columns)
        {
            var column = result.Columns.Add(name, ColumnType(name));
            if (column.DataType == typeof(DateTime))
                column.DateTimeMode = name == "EffectiveDate" ? DataSetDateTime.Unspecified : DataSetDateTime.Utc;
        }
        if (observedAt.HasValue != (table == "reviewed_route_stops"))
            throw new TransferException("Expected the observation clock for the reviewed view only.");
        if (observedAt is DateTime instant)
        {
            SourceValues.RequireUtc(instant);
            result.Columns.Add("observed_at", typeof(DateTime)).DateTimeMode = DataSetDateTime.Utc;
        }

        while (records.MoveNext())
        {
            var fields = records.Current;
            if (fields.Length != columns.Length)
                throw new TransferException("Unexpected package CSV field count.");
            var values = new object[result.Columns.Count];
            for (int i = 0; i < fields.Length; i++)
                values[i] = fields[i] is string text ? ConvertField(result.Columns[i], text) : DBNull.Value;
            if (observedAt.HasValue)
                values[^1] = observedAt.Value;
            result.Rows.Add(values);
        }
        return result;
    }

    private static Type ColumnType(string name) => name switch
    {
        "Id" or "VersionId" or "VersionNumber" or "Status" or "FareMatrixVersionEntityId" or
            "JeepneyType" or "stop_sequence" => typeof(int),
        "BaseFare" or "RatePerKm" or "cumulative_km" => typeof(decimal),
        "stop_lat" or "stop_lon" or "latitude" or "longitude" => typeof(double),
        "EffectiveDate" or "CreatedAtUtc" or "UpdatedAtUtc" or "PublishedAtUtc" or
            "reviewed_at" or "valid_until" => typeof(DateTime),
        "Revision" => typeof(Guid),
        "service_active" or "fare_eligible" => typeof(bool),
        _ => typeof(string)
    };

    private static object ConvertField(DataColumn column, string text)
    {
        var type = column.DataType;
        if (type == typeof(string))
            return text;
        if (type == typeof(decimal))
            return SourceValues.ParseNumeric(text, column.ColumnName == "cumulative_km" ? 9 : 2);
        if (type == typeof(int) && int.TryParse(text, NumberStyles.AllowLeadingSign, Invariant, out int n))
            return n;
        const NumberStyles coordinate = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint |
                                        NumberStyles.AllowExponent;
        if (type == typeof(double) && double.TryParse(text, coordinate, Invariant, out double x) && double.IsFinite(x))
            return x;
        if (type == typeof(Guid) && text.Length == 36 && Guid.TryParseExact(text, "D", out var id))
            return id;
        if (type == typeof(bool) && text is "t" or "f")
            return text == "t";
        if (type == typeof(DateTime))
        {
            if (column.ColumnName == "EffectiveDate")
            {
                if (DateTime.TryParseExact(text, "yyyy-MM-dd", Invariant, DateTimeStyles.None, out var date))
                    return date;
            }
            else if (DateTime.TryParseExact(text,
                ["yyyy-MM-dd HH:mm:ss.FFFFFF'+00'", "yyyy-MM-dd HH:mm:ss.FFFFFF'+00:00'",
                 "yyyy-MM-dd'T'HH:mm:ss.FFFFFF'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFF'+00:00'"],
                Invariant, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
                return utc;
        }
        throw new TransferException("Invalid typed field in package CSV.");
    }
}
