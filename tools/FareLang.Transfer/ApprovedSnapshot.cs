using System.Data;
using FareLang.Services;

namespace FareLang.Transfer;

// The reviewed 18 December snapshot is narrower than the general schema.
// Check it after key, relationship and pilot validation, before opening SQL Server.
internal static class ApprovedSnapshot
{
    public static void Validate(IReadOnlyDictionary<TransferMapping, DataTable> tables, FareMatrixVersion current)
    {
        var version = tables[TransferMapping.Versions].Rows[0];
        if (current.VersionNumber != 1 || current.EffectiveDate != new DateOnly(2026, 9, 28) ||
            !version.IsNull("CreatedBy") || !version.IsNull("CreatedAtUtc") || !version.IsNull("UpdatedAtUtc") ||
            current.Rules[JeepneyType.Traditional] != new FareRule(14m, 2m) ||
            current.Rules[JeepneyType.Modern] != new FareRule(17m, 2.40m))
            throw new TransferException("Published fares differ from the approved version 1.");

        // SnapshotValidation already rejects trips without visits. Match SQL 51993
        // even when changes on other trips preserve the overall pair count.
        var visits = tables[TransferMapping.Visits].AsEnumerable();
        int pairs = 0;
        foreach (var (_, count) in visits.CountBy(row => row.Field<string>("trip_id")!))
        {
            if (count < 2)
                throw new TransferException("Each approved trip must have at least two visits.");
            pairs += count * (count - 1) / 2;
        }
        if (pairs != 26971)
            throw new TransferException("Forward visit pairs differ from the approved route coverage.");

        var distances = tables[TransferMapping.Distances].AsEnumerable();
        foreach (var reading in distances)
        {
            if (!PilotComparison.IsPinned(reading.Field<string>("route_id")!, reading.Field<string>("trip_id")!,
                    reading.Field<string>("trip_fingerprint")!) ||
                reading.Field<string>("confidence") != "Estimated" ||
                !reading.IsNull("independent_source") || !reading.IsNull("reviewed_by") ||
                !reading.IsNull("reviewed_at") || !reading.IsNull("valid_until"))
                throw new TransferException("Expected only the 26 unreviewed pilot estimates.");
        }
        foreach (var trip in distances.GroupBy(row => row.Field<string>("trip_id")))
        {
            decimal previous = -1;
            foreach (var reading in trip.OrderBy(row => row.Field<int>("stop_sequence")))
            {
                var km = reading.Field<decimal>("cumulative_km");
                if (km <= previous)
                    throw new TransferException("Pilot estimates must increase in visit order.");
                previous = km;
            }
            var endpoint = trip.Key == "MJ_TR_9279677" ? 11.997m : 11.473m;
            if (previous != endpoint)
                throw new TransferException("Pilot endpoint differs from the approved distance.");
        }
    }
}
