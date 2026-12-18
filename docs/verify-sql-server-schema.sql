-- Snapshot: MigrationHistory
-- Select the local test database in SSMS. Run after each setup and compare all results.
-- Each Snapshot header starts a query that the migration tests also run separately.
-- On separate fresh databases, --schema-only leaves all counts at zero except history.
-- --migrate adds one version and two rules. Repeating either command must add no rows.
SET NOCOUNT ON;

SELECT MigrationId, ProductVersion FROM farelang.__EFMigrationsHistory ORDER BY MigrationId;

-- Snapshot: RowCounts
SELECT DB_NAME() AS DatabaseName,
       (SELECT COUNT_BIG(*) FROM farelang.__EFMigrationsHistory) AS Migrations,
       (SELECT COUNT_BIG(*) FROM farelang.FareMatrixVersions) AS Versions,
       (SELECT COUNT_BIG(*) FROM farelang.FareRules) AS Rules,
       (SELECT COUNT_BIG(*) FROM farelang.FarePublications) AS Publications,
       (SELECT COUNT_BIG(*) FROM farelang.Routes) AS Routes,
       (SELECT COUNT_BIG(*) FROM farelang.Trips) AS Trips,
       (SELECT COUNT_BIG(*) FROM farelang.Stops) AS Stops,
       (SELECT COUNT_BIG(*) FROM farelang.StopTimes) AS Visits,
       (SELECT COUNT_BIG(*) FROM farelang.TripDistanceReadings) AS DistanceReadings,
       (SELECT COUNT_BIG(*) FROM farelang.TripServiceReviews) AS ServiceReviews,
       (SELECT COUNT_BIG(*) FROM farelang.route_stops) AS RouteStops,
       (SELECT COUNT_BIG(*) FROM farelang.reviewed_route_stops) AS ReviewedStops;

-- Snapshot: Objects
-- Expect nine application tables plus EF history. Both stop projections must be views.
SELECT name, type_desc FROM sys.objects
WHERE schema_id = SCHEMA_ID(N'farelang') AND type IN ('U', 'V')
ORDER BY type, name;

-- Snapshot: Columns
SELECT o.name AS ObjectName, c.name AS ColumnName, TYPE_NAME(c.user_type_id) AS SqlType,
       c.max_length AS MaxBytes, c.precision, c.scale, c.is_nullable, c.is_identity,
       c.collation_name, OBJECT_DEFINITION(c.default_object_id) AS DefaultExpression
FROM sys.objects AS o
JOIN sys.columns AS c ON c.object_id = o.object_id
WHERE o.schema_id = SCHEMA_ID(N'farelang') AND o.type IN ('U', 'V')
ORDER BY o.name, c.column_id;

-- Snapshot: IndexKeys
-- Order the small set of FareLang keys without sorting a wide join of catalog views.
DECLARE @IndexKeys TABLE (
    TableName sysname, IndexName sysname, is_primary_key bit, is_unique bit,
    key_ordinal tinyint, ColumnName sysname, filter_definition nvarchar(max), is_disabled bit,
    PRIMARY KEY CLUSTERED (TableName, IndexName, key_ordinal)
);
INSERT INTO @IndexKeys
SELECT t.name, i.name, i.is_primary_key, i.is_unique,
       ic.key_ordinal, COL_NAME(ic.object_id, ic.column_id), i.filter_definition, i.is_disabled
FROM sys.tables AS t
JOIN sys.indexes AS i ON i.object_id = t.object_id
JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
WHERE t.schema_id = SCHEMA_ID(N'farelang') AND ic.key_ordinal > 0;

SELECT TableName, IndexName, is_primary_key, is_unique,
       key_ordinal, ColumnName, filter_definition, is_disabled
FROM @IndexKeys
ORDER BY TableName, IndexName, key_ordinal;

-- Snapshot: ForeignKeys
-- Only the fare rules FK should cascade on delete. All constraints should be enabled and trusted.
SELECT fk.name, OBJECT_NAME(fk.parent_object_id) AS ChildTable,
       COL_NAME(fk.parent_object_id, fc.parent_column_id) AS ChildColumn,
       OBJECT_NAME(fk.referenced_object_id) AS ParentTable,
       COL_NAME(fk.referenced_object_id, fc.referenced_column_id) AS ParentColumn,
       fk.delete_referential_action_desc, fk.update_referential_action_desc,
       fk.is_disabled, fk.is_not_trusted
FROM sys.foreign_keys AS fk
JOIN sys.foreign_key_columns AS fc ON fc.constraint_object_id = fk.object_id
WHERE fk.schema_id = SCHEMA_ID(N'farelang')
ORDER BY fk.name, fc.constraint_column_id;

-- Snapshot: CheckConstraints
SELECT OBJECT_NAME(parent_object_id) AS TableName, name, definition, is_disabled, is_not_trusted
FROM sys.check_constraints
WHERE schema_id = SCHEMA_ID(N'farelang')
ORDER BY TableName, name;
