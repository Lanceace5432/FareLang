-- #99. Before granting writes, confirm the local instance independently.
-- Use the restricted verifier in a fresh SSMS window. In an unsaved copy,
-- replace NULL below with the approved N'...' database name and run the full batch.
-- Require one result row and no errors. This observation does not authorize a load.
SET NOCOUNT ON;
IF @@TRANCOUNT <> 0 OR (@@OPTIONS & 2) <> 0
BEGIN
    RAISERROR('Use a fresh session with implicit transactions off.', 16, 1);
    RETURN;
END;

DECLARE @expectedDatabase nvarchar(4000) = NULL;
IF NULLIF(TRIM(@expectedDatabase), N'') IS NULL OR DB_ID() <= 4
    OR DATALENGTH(DB_NAME()) <> DATALENGTH(@expectedDatabase)
    OR DB_NAME() COLLATE Latin1_General_100_BIN2 <> @expectedDatabase
    OR TRIM(DB_NAME()) COLLATE Latin1_General_100_CI_AS IN
       (N'FareLang99_Rehearsal', N'FareLang99_CommitTest', N'FareLang99_Acceptance',
        N'FareLang119_Demo', N'FareLang99_LocalDemo')
    THROW 51880, 'Confirm the designated operational database privately.', 1;

IF ISNULL(CONVERT(int, SERVERPROPERTY('ProductMajorVersion')), 0) < 15
    OR NOT EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID()
                   AND compatibility_level >= 130 AND is_read_only = 0 AND state = 0)
    THROW 51881, 'Verify SQL Server version, compatibility and database status.', 1;

IF ISNULL(IS_SRVROLEMEMBER('sysadmin'), 1) <> 0 OR ISNULL(IS_MEMBER('db_owner'), 1) <> 0
    OR ORIGINAL_LOGIN() <> SUSER_SNAME()
    OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'VIEW DEFINITION'), 0) <> 1
    OR EXISTS (SELECT 1 FROM sys.security_predicates p
               JOIN sys.security_policies s ON p.object_id = s.object_id
               WHERE s.is_enabled = 1 AND OBJECT_SCHEMA_NAME(p.target_object_id) = N'farelang')
    THROW 51882, 'Check the restricted verifier, metadata visibility and row filtering.', 1;

-- Include EF history in the ten tables. Check indirect access and account isolation separately.
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'farelang')) <> 10
    OR (SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID(N'farelang')) <> 2
    OR OBJECT_ID(N'farelang.route_stops', N'V') IS NULL
    OR OBJECT_ID(N'farelang.reviewed_route_stops', N'V') IS NULL
    OR EXISTS (
        SELECT 1 FROM sys.objects o
        CROSS APPLY (VALUES (N'farelang.' + QUOTENAME(o.name))) AS obj(full_name)
        WHERE o.schema_id = SCHEMA_ID(N'farelang') AND o.type IN ('U', 'V')
          AND (ISNULL(HAS_PERMS_BY_NAME(obj.full_name, 'OBJECT', 'SELECT'), 0) <> 1
               OR EXISTS (SELECT 1 FROM sys.fn_my_permissions(obj.full_name, 'OBJECT')
                          WHERE permission_name IN ('ALTER', 'CONTROL', 'TAKE OWNERSHIP', 'INSERT', 'UPDATE', 'DELETE')))
    )
    THROW 51883, 'Check the object inventory and direct read-only permissions.', 1;

-- Compare the observed version to the provisioning build before release.
DECLARE @history bigint, @migration nvarchar(150), @product nvarchar(32);
SELECT @history = COUNT_BIG(*), @migration = MIN(MigrationId), @product = MIN(ProductVersion)
FROM farelang.__EFMigrationsHistory;
IF @history <> 1 OR @migration IS NULL
    OR @migration COLLATE Latin1_General_100_BIN2 <> N'20261217190243_InitialSqlServer'
    OR NULLIF(TRIM(@product), N'') IS NULL
    THROW 51884, 'Unexpected EF migration history.', 1;

-- A rollback can leave both tables empty with allocated identity values.
IF (SELECT COUNT(*) FROM sys.identity_columns WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang') <> 2
    OR (SELECT COUNT(*) FROM sys.identity_columns WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang'
        AND OBJECT_NAME(object_id) IN (N'FareMatrixVersions', N'FareRules') AND name = N'Id'
        AND CONVERT(int, seed_value) = 1 AND CONVERT(int, increment_value) = 1 AND last_value IS NULL) <> 2
    THROW 51885, 'Expected two visible, unused fare identity counters. Never reseed.', 1;

IF EXISTS (SELECT 1 FROM farelang.FareMatrixVersions)
    OR EXISTS (SELECT 1 FROM farelang.FareRules)
    OR EXISTS (SELECT 1 FROM farelang.FarePublications)
    OR EXISTS (SELECT 1 FROM farelang.Routes)
    OR EXISTS (SELECT 1 FROM farelang.Trips)
    OR EXISTS (SELECT 1 FROM farelang.Stops)
    OR EXISTS (SELECT 1 FROM farelang.StopTimes)
    OR EXISTS (SELECT 1 FROM farelang.TripDistanceReadings)
    OR EXISTS (SELECT 1 FROM farelang.TripServiceReviews)
    OR EXISTS (SELECT 1 FROM farelang.route_stops)
    OR EXISTS (SELECT 1 FROM farelang.reviewed_route_stops)
    THROW 51886, 'Destination contains data. Stop and reconcile independently.', 1;

SELECT SYSUTCDATETIME() AS ObservedUtc, @migration AS MigrationId, @product AS ProductVersion,
       9 AS EmptyTables, 2 AS EmptyViews, 2 AS UnusedIdentities;
