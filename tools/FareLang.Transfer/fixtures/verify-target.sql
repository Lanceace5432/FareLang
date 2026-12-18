-- sqlcmd from repository root only. Pass -b -v Phase="before" or "rollback"
-- or "committed". Save each output outside Git for independent comparison.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @phase nvarchar(20) = N'$(Phase)';
IF @phase NOT IN (N'before',N'rollback',N'committed') OR
   DB_NAME() COLLATE Latin1_General_100_BIN2 NOT IN (N'FareLang99_Rehearsal',N'FareLang99_CommitTest') OR
   (@phase = N'rollback' AND DB_NAME() <> N'FareLang99_Rehearsal') OR
   (@phase = N'committed' AND DB_NAME() <> N'FareLang99_CommitTest')
    THROW 51000, 'Specify a valid phase and disposable fixture database.', 1;

SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;
DECLARE @loaded bit = CASE WHEN @phase = N'committed' THEN 1 ELSE 0 END;
-- No table writes. Return counts and schema descriptions only.
DECLARE @v bigint = (SELECT COUNT_BIG(*) FROM farelang.FareMatrixVersions),
        @r bigint = (SELECT COUNT_BIG(*) FROM farelang.FareRules),
        @p bigint = (SELECT COUNT_BIG(*) FROM farelang.FarePublications),
        @routes bigint = (SELECT COUNT_BIG(*) FROM farelang.Routes),
        @trips bigint = (SELECT COUNT_BIG(*) FROM farelang.Trips),
        @stops bigint = (SELECT COUNT_BIG(*) FROM farelang.Stops),
        @visits bigint = (SELECT COUNT_BIG(*) FROM farelang.StopTimes),
        @distance bigint = (SELECT COUNT_BIG(*) FROM farelang.TripDistanceReadings),
        @service bigint = (SELECT COUNT_BIG(*) FROM farelang.TripServiceReviews),
        @base bigint = (SELECT COUNT_BIG(*) FROM farelang.route_stops),
        @reviewed bigint = (SELECT COUNT_BIG(*) FROM farelang.reviewed_route_stops);

SELECT @v AS versions, @r AS rules, @p AS publications, @routes AS routes, @trips AS trips,
       @stops AS stops, @visits AS visits, @distance AS readings, @service AS services,
       @base AS base_visits, @reviewed AS reviewed_visits;
SELECT MigrationId, ProductVersion FROM farelang.__EFMigrationsHistory ORDER BY MigrationId;

DECLARE @schema int = SCHEMA_ID(N'farelang');
SELECT t.name AS table_name, i.name AS column_name, CONVERT(bigint,i.seed_value) AS seed_value,
       CONVERT(bigint,i.increment_value) AS increment_value, CONVERT(bigint,i.last_value) AS last_value,
       IDENT_CURRENT(N'farelang.' + QUOTENAME(t.name)) AS ident_current
FROM sys.identity_columns i JOIN sys.tables t ON t.object_id = i.object_id
WHERE t.schema_id = @schema ORDER BY t.name, i.name;

SELECT o.name, o.type_desc, c.column_id, c.name AS column_name, TYPE_NAME(c.user_type_id) AS data_type,
       c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.collation_name,
       dc.definition AS column_default
FROM sys.objects o JOIN sys.columns c ON c.object_id = o.object_id
LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
WHERE o.schema_id = @schema AND o.type IN ('U','V') ORDER BY o.name,c.column_id;

SELECT t.name AS table_name, i.name AS index_name, i.is_primary_key, i.is_unique, i.is_disabled,
       i.filter_definition, k.key_ordinal, c.name AS column_name
FROM sys.tables t JOIN sys.indexes i ON i.object_id = t.object_id
JOIN sys.index_columns k ON k.object_id = i.object_id AND k.index_id = i.index_id
JOIN sys.columns c ON c.object_id = k.object_id AND c.column_id = k.column_id
WHERE t.schema_id = @schema AND k.key_ordinal > 0 ORDER BY t.name,i.name,k.key_ordinal;

SELECT f.name, OBJECT_NAME(f.parent_object_id) AS child_table,
       COL_NAME(k.parent_object_id,k.parent_column_id) AS child_column,
       OBJECT_NAME(f.referenced_object_id) AS parent_table,
       COL_NAME(k.referenced_object_id,k.referenced_column_id) AS parent_column,
       f.delete_referential_action_desc, f.update_referential_action_desc, f.is_disabled, f.is_not_trusted
FROM sys.foreign_keys f JOIN sys.foreign_key_columns k ON k.constraint_object_id = f.object_id
WHERE f.schema_id = @schema ORDER BY f.name,k.constraint_column_id;
SELECT name, is_disabled, is_not_trusted, CONVERT(varchar(64),HASHBYTES('SHA2_256',definition),2) AS check_hash
FROM sys.check_constraints WHERE schema_id = @schema ORDER BY name;
SELECT name, CONVERT(varchar(64),HASHBYTES('SHA2_256',OBJECT_DEFINITION(object_id)),2) AS view_hash
FROM sys.views WHERE schema_id = @schema ORDER BY name;

IF (SELECT COUNT(*) FROM farelang.__EFMigrationsHistory) <> 1 OR
   NOT EXISTS (SELECT 1 FROM farelang.__EFMigrationsHistory WHERE MigrationId = N'20261217190243_InitialSqlServer') OR
   (SELECT COUNT(*) FROM sys.tables WHERE schema_id = @schema AND name <> N'__EFMigrationsHistory') <> 9 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id = @schema AND OBJECT_DEFINITION(object_id) IS NOT NULL) <> 2 OR
   (SELECT COUNT(*) FROM sys.objects o JOIN sys.columns c ON o.object_id = c.object_id
    WHERE o.schema_id = @schema AND o.type IN ('U','V') AND o.name <> N'__EFMigrationsHistory') <> 75 OR
   (SELECT COUNT(*) FROM sys.key_constraints WHERE schema_id = @schema AND type = 'PK'
    AND OBJECT_NAME(parent_object_id) <> N'__EFMigrationsHistory') <> 9 OR
   (SELECT COUNT(*) FROM sys.foreign_keys WHERE schema_id = @schema AND is_disabled = 0 AND is_not_trusted = 0) <> 5 OR
   (SELECT COUNT(*) FROM sys.check_constraints WHERE schema_id = @schema AND definition IS NOT NULL
    AND is_disabled = 0 AND is_not_trusted = 0) <> 22
    THROW 51001, 'Unexpected migration, schema or metadata visibility.', 1;

IF @v <> 3*@loaded OR @r <> 6*@loaded OR @p <> @loaded OR @routes <> 65*@loaded OR @trips <> 65*@loaded OR
   @stops <> 151*@loaded OR @visits <> 215*@loaded OR @distance <> 27*@loaded OR @service <> 2*@loaded OR
   @base <> 26*@loaded OR @reviewed <> 26*@loaded
    THROW 51002, 'Unexpected table or view counts.', 1;

IF (SELECT COUNT(*) FROM sys.identity_columns WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang' AND name = N'Id'
    AND OBJECT_NAME(object_id) IN (N'FareMatrixVersions',N'FareRules')
    AND CONVERT(bigint,seed_value) = 1 AND CONVERT(bigint,increment_value) = 1) <> 2
    THROW 51003, 'Identity metadata is missing or incompatible.', 1;

IF @loaded = 0 AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang' AND last_value IS NOT NULL)
    THROW 51004, 'Identity drift detected. Empty rows do not establish an unchanged target.', 1;

IF @loaded = 1 AND (
    (SELECT COUNT(*) FROM sys.identity_columns WHERE OBJECT_SCHEMA_NAME(object_id) = N'farelang' AND CONVERT(bigint,last_value) BETWEEN
        CASE OBJECT_NAME(object_id) WHEN N'FareMatrixVersions' THEN 309 WHEN N'FareRules' THEN 3091 END
        AND 2147483646) <> 2 OR
    EXISTS (SELECT 1 FROM farelang.Routes WHERE route_id = N'FL99_TEST_R_064') OR
    (SELECT COUNT(*) FROM farelang.reviewed_route_stops WHERE fare_eligible = 1 AND confidence = N'Estimated'
        AND cumulative_km IS NOT NULL) <> 14 OR
    (SELECT COUNT(*) FROM farelang.reviewed_route_stops WHERE fare_eligible = 0 AND confidence = N'Not verified'
        AND cumulative_km IS NULL) <> 12)
    THROW 51005, 'Check committed fixture identity state, selection and review logic.', 1;
ROLLBACK TRANSACTION;
