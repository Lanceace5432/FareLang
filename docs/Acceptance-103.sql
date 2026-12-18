-- SSMS, acceptance copy only. Record output after each UI action and restart.
SET NOCOUNT ON;
-- Leave any caller-owned transaction usable, even with XACT_ABORT already on.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
 PRINT 'STOP. No report generated. Open a fresh window with implicit transactions off.';
 RETURN;
END;
SET XACT_ABORT ON;
IF ISNULL(CONVERT(nvarchar(64),CONNECTIONPROPERTY('net_transport')),'')<>N'Shared memory'
 OR ISNULL(IS_MEMBER('db_owner'),1)<>0 OR ISNULL(IS_SRVROLEMEMBER('sysadmin'),1)<>0
 THROW 51401,'Require a fresh local read-only session',1;
IF DB_NAME()<>N'FareLang99_Acceptance' OR @@SERVICENAME<>N'SQLEXPRESS'
 THROW 51400,'Check acceptance database and instance',1;
-- Check direct access to all nine tables and both views. Provision a separate
-- restricted Windows verifier before this report. Keep credentials out of evidence.
IF EXISTS (
 SELECT 1 FROM (VALUES
  ('farelang.FareMatrixVersions'), ('farelang.FareRules'), ('farelang.FarePublications'),
  ('farelang.Routes'), ('farelang.Trips'), ('farelang.Stops'), ('farelang.StopTimes'),
  ('farelang.TripDistanceReadings'), ('farelang.TripServiceReviews'),
  ('farelang.route_stops'), ('farelang.reviewed_route_stops')
 ) AS target(object_name)
 WHERE ISNULL(HAS_PERMS_BY_NAME(target.object_name,'OBJECT','SELECT'),0)<>1
 OR EXISTS (
   SELECT 1 FROM sys.fn_my_permissions(target.object_name,'OBJECT') AS rights
   WHERE rights.permission_name IN ('INSERT','UPDATE','DELETE','ALTER','CONTROL','TAKE OWNERSHIP')
 )
)
 THROW 51402,'Require SELECT and no direct writes on the report objects',1;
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
 CONVERT(char(64),HASHBYTES('SHA2_256',CONVERT(binary(16),v.Revision)),2) AS revision_hash,
 v.CreatedAtUtc,v.UpdatedAtUtc,p.PublishedAtUtc,
 COUNT_BIG(r.Id) AS rules,COUNT(DISTINCT r.JeepneyType) AS types,
 SUM(r.BaseFare) AS base_sum,SUM(r.RatePerKm) AS rate_sum,
 MAX(CASE WHEN r.JeepneyType=0 THEN r.BaseFare END) AS traditional_base,
 MAX(CASE WHEN r.JeepneyType=0 THEN r.RatePerKm END) AS traditional_rate,
 MAX(CASE WHEN r.JeepneyType=1 THEN r.BaseFare END) AS modern_base,
 MAX(CASE WHEN r.JeepneyType=1 THEN r.RatePerKm END) AS modern_rate,
 CASE WHEN p.VersionId IS NULL THEN 0 ELSE 1 END AS has_audit
FROM farelang.FareMatrixVersions v
LEFT JOIN farelang.FareRules r ON r.FareMatrixVersionEntityId=v.Id
LEFT JOIN farelang.FarePublications p ON p.VersionId=v.Id
GROUP BY v.VersionNumber,v.Status,v.EffectiveDate,v.Revision,v.CreatedAtUtc,v.UpdatedAtUtc,p.PublishedAtUtc,p.VersionId ORDER BY v.VersionNumber;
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
