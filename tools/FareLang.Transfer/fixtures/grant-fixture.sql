-- Run only through the documented setup on a newly migrated, isolated target.
-- Machine, Instance, Scenario and Writer come from the PowerShell allowlist.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @scenario sysname = N'$(Scenario)', @writer sysname = N'$(Writer)';
IF @@SERVICENAME <> N'$(Instance)' OR CONVERT(sysname,SERVERPROPERTY('MachineName')) <> N'$(Machine)'
   OR ISNULL(IS_SRVROLEMEMBER('sysadmin'),0) <> 1 OR DB_ID() <= 4
   OR DB_NAME() <> N'$(Target)' OR @scenario NOT IN ('Transit','Identity','Full','Commit')
   OR DB_NAME() <> CASE WHEN @scenario='Commit' THEN 'FareLang99_CommitTest' ELSE 'FareLang99_Rehearsal' END
   OR @writer <> CASE WHEN @scenario='Commit' THEN 'FL99_Commit' ELSE 'FL99_Rehearsal' END
    THROW 51100,'Wrong instance, target, scenario or setup identity.',1;
IF EXISTS (SELECT 1 FROM sys.database_principals WHERE principal_id>4 AND is_fixed_role=0 AND name<>'public')
   OR EXISTS (SELECT 1 FROM sys.triggers WHERE is_ms_shipped=0)
   OR EXISTS (SELECT 1 FROM sys.security_policies)
   OR EXISTS (SELECT 1 FROM sys.server_principals WHERE name=N'$(Machine)\$(Writer)')
   OR EXISTS (SELECT 1 FROM sys.database_permissions WHERE grantee_principal_id=DATABASE_PRINCIPAL_ID('guest')
              AND permission_name='CONNECT' AND state IN ('G','W'))
   OR EXISTS (SELECT 1 FROM sys.identity_columns WHERE OBJECT_SCHEMA_NAME(object_id)='farelang' AND last_value IS NOT NULL)
   OR (SELECT COUNT(*) FROM farelang.__EFMigrationsHistory)<>1
   OR NOT EXISTS (SELECT 1 FROM farelang.__EFMigrationsHistory WHERE MigrationId='20261217190243_InitialSqlServer')
    THROW 51101,'Unexpected target state or writer collision.',1;

BEGIN TRY
    BEGIN TRANSACTION;
    CREATE LOGIN [$(Machine)\$(Writer)] FROM WINDOWS WITH DEFAULT_DATABASE=[$(Target)];
    DENY VIEW ANY DATABASE TO [$(Machine)\$(Writer)];
    -- CommitTest may share the verifier created for Transit on this instance.
    IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name=N'$(Machine)\FL99_Verifier')
    BEGIN
        CREATE LOGIN [$(Machine)\FL99_Verifier] FROM WINDOWS WITH DEFAULT_DATABASE=[$(Target)];
        DENY VIEW ANY DATABASE TO [$(Machine)\FL99_Verifier];
    END
    ELSE IF @scenario <> 'Commit' OR NOT EXISTS (
        SELECT 1 FROM sys.server_principals WHERE name=N'$(Machine)\FL99_Verifier'
          AND type='U' AND is_disabled=0 AND default_database_name='FareLang99_Rehearsal'
          AND IS_SRVROLEMEMBER('sysadmin',name)=0)
        THROW 51102,'Unexpected verifier login. Stop.',1;

    CREATE USER [$(Writer)] FOR LOGIN [$(Machine)\$(Writer)] WITH DEFAULT_SCHEMA=farelang;
    CREATE USER FL99_Verifier FOR LOGIN [$(Machine)\FL99_Verifier] WITH DEFAULT_SCHEMA=farelang;
    GRANT CONNECT, VIEW DEFINITION TO [$(Writer)], FL99_Verifier;
    DENY INSERT, UPDATE, DELETE, ALTER ON SCHEMA::farelang TO FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.__EFMigrationsHistory TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.route_stops TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.reviewed_route_stops TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.FareMatrixVersions TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.FareRules TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.FarePublications TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.Routes TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.Trips TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.Stops TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.StopTimes TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.TripDistanceReadings TO [$(Writer)], FL99_Verifier;
    GRANT SELECT ON OBJECT::farelang.TripServiceReviews TO [$(Writer)], FL99_Verifier;

    IF @scenario <> 'Identity'
    BEGIN
        GRANT INSERT ON OBJECT::farelang.Routes TO [$(Writer)];
        GRANT INSERT ON OBJECT::farelang.Trips TO [$(Writer)];
    END
    IF @scenario <> 'Transit'
    BEGIN
        GRANT INSERT, ALTER ON OBJECT::farelang.FareMatrixVersions TO [$(Writer)];
        GRANT INSERT, ALTER ON OBJECT::farelang.FareRules TO [$(Writer)];
    END
    IF @scenario IN ('Full','Commit')
    BEGIN
        GRANT INSERT ON OBJECT::farelang.FarePublications TO [$(Writer)];
        GRANT INSERT ON OBJECT::farelang.Stops TO [$(Writer)];
        GRANT INSERT ON OBJECT::farelang.StopTimes TO [$(Writer)];
        GRANT INSERT ON OBJECT::farelang.TripDistanceReadings TO [$(Writer)];
        GRANT INSERT ON OBJECT::farelang.TripServiceReviews TO [$(Writer)];
    END
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
