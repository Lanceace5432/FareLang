using System.Data;
using System.Text;
using FareLang.Transfer;

internal static class PackageCsvChecks
{
    public static void Run()
    {
        int passed = 0;
        void Expect(bool valid)
        {
            if (!valid) throw new Exception("Incorrect package CSV conversion.");
            passed++;
        }
        void Reject(Action parse)
        {
            try { parse(); }
            catch (TransferException) { passed++; return; }
            throw new Exception("Unexpectedly accepted malformed package CSV.");
        }

        static DataTable Read(string text, params string[] columns) =>
            PackageCsv.Read("test", Encoding.UTF8.GetBytes(text), columns);

        var routes = Read("\uFEFFroute_id,route_long_name,route_desc\r\n" +
            "A,\"X, \"\"Y\"\"\r\nZ\",\r\nA, Café ,\"\"", TransferMapping.Routes.Columns);
        Expect(routes.Rows.Count == 2 && routes.Rows[0].IsNull("route_desc") &&
            routes.Rows[0].Field<string>("route_long_name") == "X, \"Y\"\r\nZ" &&
            routes.Rows[1].Field<string>("route_long_name") == " Café " &&
            routes.Rows[1].Field<string>("route_desc") == "");
        Expect(Read("VersionId,PublishedBy,PublishedAtUtc\n", TransferMapping.Publications.Columns).Rows.Count == 0);
        var values = Read("Id,BaseFare,cumulative_km,latitude,EffectiveDate,CreatedAtUtc,service_active\n" +
            "23,14.5000,0.123456789,1.45e1,2024-02-29,2026-12-18 00:00:00.123456+00,t\n",
            "Id", "BaseFare", "cumulative_km", "latitude", "EffectiveDate", "CreatedAtUtc", "service_active").Rows[0];
        var utc = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);
        Expect(values.Field<int>("Id") == 23 && values.Field<decimal>("BaseFare") == 14.5m &&
            values.Field<decimal>("cumulative_km") == 0.123456789m && values.Field<double>("latitude") == 14.5 &&
            values.Field<DateTime>("EffectiveDate").Kind == DateTimeKind.Unspecified &&
            values.Field<DateTime>("CreatedAtUtc").Kind == DateTimeKind.Utc &&
            values.Field<DateTime>("CreatedAtUtc") == utc.AddTicks(1234560) && values.Field<bool>("service_active"));
        var view = PackageCsv.Read("reviewed_route_stops", "fare_eligible\nf\n"u8.ToArray(), ["fare_eligible"], utc);
        Expect(!view.Rows[0].Field<bool>("fare_eligible") && view.Rows[0].Field<DateTime>("observed_at") == utc &&
            view.Rows[0].Field<DateTime>("observed_at").Kind == DateTimeKind.Utc);

        Reject(() => PackageCsv.Parse([0xc3, 0x28]).ToArray());
        foreach (var csv in new[] { "", "id\n1", "Id\n1,2", "Id\n\"x", "Id\nx\"y", "Id\n\"1\"x", "Id\n1\0" })
            Reject(() => Read(csv, "Id"));
        Reject(() => Read("Status,Id\n1,2", "Id", "Status"));
        Reject(() => Read("Id,Status\n1", "Id", "Status"));
        Reject(() => Read("Id\n2147483648", "Id"));
        Reject(() => Read("BaseFare\n1.00000000000000000000000000000001", "BaseFare"));
        Reject(() => Read("cumulative_km\n0.0000000001", "cumulative_km"));
        Reject(() => Read("stop_lat\nNaN", "stop_lat"));
        Reject(() => Read("longitude\n1e900", "longitude"));
        Reject(() => Read("EffectiveDate\n2025-02-29", "EffectiveDate"));
        Reject(() => Read("CreatedAtUtc\n2026-12-18 00:00:00", "CreatedAtUtc"));
        Reject(() => Read("valid_until\n2026-12-18 00:00:00.0000001+00", "valid_until"));
        Reject(() => Read("Revision\nnot-a-guid", "Revision"));
        Reject(() => Read("fare_eligible\nfalse", "fare_eligible"));
        Reject(() => PackageCsv.Read("reviewed_route_stops", "fare_eligible\nf"u8.ToArray(),
            ["fare_eligible"], utc.AddTicks(1)));
        Console.WriteLine($"Package CSV checks passed: {passed}");
    }
}
