-- Run in SSMS on the local #100 test database. Expect two rules per version.
-- V1 is effective, V2 is future-dated and V3 is a draft with a revision.
SET NOCOUNT ON;
DECLARE @AsOf date = '2030-01-01';

SELECT v.Id AS VersionId, v.VersionNumber, v.EffectiveDate,
       CASE v.Status WHEN 0 THEN 'Draft' WHEN 1 THEN 'Published' ELSE 'Unknown' END AS Status,
       CAST(CASE WHEN v.Revision IS NULL OR v.Revision = '00000000-0000-0000-0000-000000000000'
                 THEN 0 ELSE 1 END AS bit) AS HasRevision,
       CASE r.JeepneyType WHEN 0 THEN 'Traditional' WHEN 1 THEN 'Modern' END AS JeepneyType,
       r.BaseFare, r.RatePerKm
FROM farelang.FareMatrixVersions AS v
LEFT JOIN farelang.FareRules AS r ON r.FareMatrixVersionEntityId = v.Id
ORDER BY v.VersionNumber, r.JeepneyType;

SELECT TOP (1) @AsOf AS AsOfDate, Id AS VersionId, VersionNumber, EffectiveDate
FROM farelang.FareMatrixVersions
WHERE Status = 1 AND EffectiveDate <= @AsOf
ORDER BY EffectiveDate DESC, VersionNumber DESC;

-- The view evaluates review validity at query time, independently of @AsOf.
SELECT COUNT_BIG(*) AS ReviewedStops, COUNT_BIG(cumulative_km) AS StopsWithDistance,
       COUNT_BIG(CASE WHEN fare_eligible = 1 THEN 1 END) AS FareEligibleStops
FROM farelang.reviewed_route_stops;
