-- SSMS, acceptance copy only. Record output after each UI action and restart.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF @@TRANCOUNT<>0 OR ISNULL(CONVERT(nvarchar(64),CONNECTIONPROPERTY('net_transport')),'')<>N'Shared memory'
 OR ISNULL(IS_MEMBER('db_owner'),1)<>0 OR ISNULL(IS_SRVROLEMEMBER('sysadmin'),1)<>0
 THROW 51401,'Require a fresh local read-only session',1;
IF DB_NAME()<>N'FareLang99_Acceptance' OR @@SERVICENAME<>N'SQLEXPRESS'
 THROW 51400,'Check acceptance database and instance',1;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;
SELECT (SELECT COUNT_BIG(*) FROM farelang.FareMatrixVersions) AS versions,
 (SELECT COUNT_BIG(*) FROM farelang.FareRules) AS rules,
 (SELECT COUNT_BIG(*) FROM farelang.FarePublications) AS publications,
 (SELECT COUNT_BIG(*) FROM farelang.Routes) AS routes,
 (SELECT COUNT_BIG(*) FROM farelang.Trips) AS trips,
 (SELECT COUNT_BIG(*) FROM farelang.Stops) AS stops,
 (SELECT COUNT_BIG(*) FROM farelang.StopTimes) AS visits,
 (SELECT COUNT_BIG(*) FROM farelang.TripDistanceReadings) AS readings,
 (SELECT COUNT_BIG(*) FROM farelang.TripServiceReviews) AS reviews,
 (SELECT COUNT_BIG(*) FROM farelang.route_stops) AS pilot,
 (SELECT COUNT_BIG(*) FROM farelang.reviewed_route_stops) AS reviewed;
SELECT COUNT_BIG(*) AS orphan_trips FROM farelang.Trips t
 WHERE NOT EXISTS(SELECT 1 FROM farelang.Routes r WHERE r.route_id=t.route_id);
SELECT COUNT_BIG(*) AS reviewed_readings FROM farelang.TripDistanceReadings
 WHERE reviewed_at IS NOT NULL OR reviewed_by IS NOT NULL;
SELECT COUNT_BIG(*) AS invalid_readings FROM farelang.TripDistanceReadings d
 WHERE NOT EXISTS(SELECT 1 FROM farelang.StopTimes s JOIN farelang.Trips t ON t.trip_id=s.trip_id
 WHERE s.trip_id=d.trip_id AND s.stop_sequence=d.stop_sequence AND s.stop_id=d.stop_id AND t.route_id=d.route_id);
SELECT v.VersionNumber,v.Status,v.EffectiveDate,
 CASE WHEN v.Revision IS NULL THEN 0 ELSE 1 END AS revision_present,
 COUNT_BIG(r.Id) AS rules,COUNT(DISTINCT r.JeepneyType) AS types,
 SUM(r.BaseFare) AS base_sum,SUM(r.RatePerKm) AS rate_sum,
 CASE WHEN p.VersionId IS NULL THEN 0 ELSE 1 END AS has_audit
FROM farelang.FareMatrixVersions v
LEFT JOIN farelang.FareRules r ON r.FareMatrixVersionEntityId=v.Id
LEFT JOIN farelang.FarePublications p ON p.VersionId=v.Id
GROUP BY v.VersionNumber,v.Status,v.EffectiveDate,v.Revision,p.VersionId ORDER BY v.VersionNumber;
SELECT COUNT_BIG(*) AS orphan_rules FROM farelang.FareRules r
 WHERE NOT EXISTS(SELECT 1 FROM farelang.FareMatrixVersions v WHERE v.Id=r.FareMatrixVersionEntityId);
SELECT COUNT_BIG(*) AS orphan_audits FROM farelang.FarePublications p
 WHERE NOT EXISTS(SELECT 1 FROM farelang.FareMatrixVersions v WHERE v.Id=p.VersionId);
SELECT COUNT_BIG(*) AS invalid_visits FROM farelang.StopTimes s
 LEFT JOIN farelang.Trips t ON t.trip_id=s.trip_id
 LEFT JOIN farelang.Routes r ON r.route_id=t.route_id
 LEFT JOIN farelang.Stops x ON x.stop_id=s.stop_id
 WHERE t.trip_id IS NULL OR r.route_id IS NULL OR x.stop_id IS NULL;
SELECT COUNT_BIG(*) AS pilot_visits,SUM(CASE WHEN fare_eligible=0 AND confidence=N'Not verified' AND cumulative_km IS NULL THEN 1 ELSE 0 END) AS withheld
FROM farelang.reviewed_route_stops;
ROLLBACK TRANSACTION;
