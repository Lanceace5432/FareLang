-- Acceptance copy only. Use a fresh restricted session after each action and restart.
SET NOCOUNT ON;
-- Leave any caller-owned transaction usable, even with XACT_ABORT already on.
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) = 2
BEGIN
 PRINT 'STOP. No report generated. Open a fresh window with implicit transactions off.';
 RETURN;
END;
SET XACT_ABORT ON;
-- LocalDB uses a per-instance named pipe. Retain the shared-memory check for Express.
DECLARE @transport nvarchar(64) = COALESCE(CONVERT(nvarchar(64), CONNECTIONPROPERTY('net_transport')), N'');
DECLARE @localdb int = COALESCE(CONVERT(int, SERVERPROPERTY('IsLocalDB')), 0);
IF DB_NAME() <> N'FareLang99_Acceptance' OR NOT (
    (@localdb = 1 AND @transport = N'Named pipe') OR
    (@localdb = 0 AND @@SERVICENAME = N'SQLEXPRESS' AND @transport = N'Shared memory'))
 THROW 51400,'Check acceptance database, instance and local connection',1;
IF ORIGINAL_LOGIN() <> SUSER_SNAME()
 OR ISNULL(IS_MEMBER('db_owner'),1)<>0 OR ISNULL(IS_SRVROLEMEMBER('sysadmin'),1)<>0
 OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),0)<>1
 OR EXISTS (SELECT 1 FROM sys.security_policies WHERE is_enabled=1)
 THROW 51401,'Require a fresh local read-only session with unfiltered visibility',1;
-- Check direct access to all nine tables and both views.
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
-- Drafts and later publications may change totals. The original v1, its
-- missing audit entry and the approved transit data must survive every step.
IF NOT EXISTS (
 SELECT v.Id
 FROM farelang.FareMatrixVersions v
 JOIN farelang.FareRules r ON r.FareMatrixVersionEntityId=v.Id
 LEFT JOIN farelang.FarePublications p ON p.VersionId=v.Id
 WHERE v.VersionNumber=1 AND v.Status=1 AND v.EffectiveDate='20260928'
   AND v.Revision IS NULL AND v.CreatedBy IS NULL
   AND v.CreatedAtUtc IS NULL AND v.UpdatedAtUtc IS NULL AND p.VersionId IS NULL
 GROUP BY v.Id
 HAVING COUNT_BIG(*)=2
    AND COUNT(CASE WHEN r.JeepneyType=0 AND r.BaseFare=14.00 AND r.RatePerKm=2.00 THEN 1 END)=1
    AND COUNT(CASE WHEN r.JeepneyType=1 AND r.BaseFare=17.00 AND r.RatePerKm=2.40 THEN 1 END)=1
)
 THROW 51403,'The original published v1, vehicle rules or audit gap changed',1;

-- Count repeat stops and retain trips with zero visits. Sequence gaps are valid.
IF NOT EXISTS (
 SELECT 1 FROM (
   SELECT t.route_id,t.trip_id,COUNT_BIG(s.stop_sequence) AS n
   FROM farelang.Trips t LEFT JOIN farelang.StopTimes s ON s.trip_id=t.trip_id
   GROUP BY t.route_id,t.trip_id
 ) AS coverage
 HAVING COUNT_BIG(*)=65 AND COUNT(DISTINCT route_id)=65
    AND MIN(n)>=2 AND SUM(n)=1642 AND SUM(n*(n-1)/2)=26971
)
 OR (SELECT COUNT_BIG(*) FROM farelang.Routes)<>65
 OR (SELECT COUNT_BIG(*) FROM farelang.Stops)<>1152
 OR (SELECT COUNT(DISTINCT s.stop_id) FROM farelang.Stops s
     JOIN farelang.StopTimes v ON v.stop_id=s.stop_id)<>1152
 THROW 51404,'Route, trip, stop or forward visit coverage changed',1;

IF EXISTS (SELECT 1 FROM farelang.TripServiceReviews)
 OR NOT EXISTS (
   SELECT 1 FROM farelang.TripDistanceReadings
   HAVING COUNT_BIG(*)=26 AND COUNT(CASE WHEN confidence=N'Estimated' AND independent_source IS NULL
     AND reviewed_at IS NULL AND reviewed_by IS NULL AND valid_until IS NULL THEN 1 END)=26
 )
 THROW 51405,'Expected 26 unreviewed estimates and no service reviews',1;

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
