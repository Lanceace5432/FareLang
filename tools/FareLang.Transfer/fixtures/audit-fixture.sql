-- Read-only. Use a real Windows-authenticated connection for each mapped pair.
SET NOCOUNT ON;
DECLARE @login sysname = ORIGINAL_LOGIN(), @db sysname=DB_NAME(), @user sysname=USER_NAME();
DECLARE @scenario sysname=N'$(Scenario)';
IF @scenario NOT IN ('Transit','Identity','Full','Commit','Duplicate')
 OR @db<>CASE WHEN @scenario IN ('Commit','Duplicate') THEN 'FareLang99_CommitTest' ELSE 'FareLang99_Rehearsal' END
 OR @@SERVICENAME<>N'$(Instance)' OR CONVERT(sysname,SERVERPROPERTY('MachineName'))<>'$(Machine)'
 OR @db NOT IN ('FareLang99_Rehearsal','FareLang99_CommitTest')
 OR @login<>N'$(Machine)\'+@user OR SUSER_SNAME()<>@login
 OR @user NOT IN ('FL99_Rehearsal','FL99_Commit','FL99_Verifier')
 OR (@user='FL99_Rehearsal' AND @db<>'FareLang99_Rehearsal')
 OR (@user='FL99_Commit' AND @db<>'FareLang99_CommitTest')
 THROW 51200,'Unexpected session.',1;
SELECT @login AS login_name,@user AS database_identity,@db AS target;
SELECT name,type,usage FROM sys.login_token ORDER BY name;
SELECT name,type,usage FROM sys.user_token ORDER BY name;
SELECT permission_name FROM sys.fn_my_permissions(NULL,'SERVER') ORDER BY permission_name;
SELECT permission_name FROM sys.fn_my_permissions(NULL,'DATABASE') ORDER BY permission_name;
IF ISNULL(IS_SRVROLEMEMBER('sysadmin'),1)<>0 OR ISNULL(IS_MEMBER('db_owner'),1)<>0
 OR EXISTS(SELECT 1 FROM sys.login_token WHERE type='SERVER ROLE' AND name<>'public')
 OR EXISTS(SELECT 1 FROM sys.user_token WHERE type='ROLE' AND name<>'public')
 OR EXISTS(SELECT 1 FROM sys.fn_my_permissions(NULL,'SERVER') WHERE permission_name NOT IN ('CONNECT SQL'))
 OR EXISTS(SELECT 1 FROM sys.fn_my_permissions(NULL,'DATABASE') WHERE permission_name NOT IN
 ('CONNECT','VIEW DEFINITION','VIEW SECURITY DEFINITION','VIEW PERFORMANCE DEFINITION',
 'VIEW ANY COLUMN MASTER KEY DEFINITION','VIEW ANY COLUMN ENCRYPTION KEY DEFINITION'))
 OR ISNULL(HAS_PERMS_BY_NAME(@db,'DATABASE','VIEW DEFINITION'),0)<>1
 OR ISNULL(HAS_PERMS_BY_NAME('farelang','SCHEMA','ALTER'),1)<>0
 THROW 51201,'Unexpected role or effective permission. Review tokens.',1;
IF @user<>'FL99_Verifier' AND ISNULL(HAS_DBACCESS(CASE @db WHEN 'FareLang99_Rehearsal'
 THEN 'FareLang99_CommitTest' ELSE 'FareLang99_Rehearsal' END),0)<>0
 THROW 51202,'Cross-target access detected.',1;
IF (SELECT COUNT(*) FROM sys.objects WHERE schema_id=SCHEMA_ID('farelang') AND type IN ('U','V'))<>12
 THROW 51203,'Object visibility mismatch.',1;
SELECT o.name, p.permission_name, p.subentity_name
FROM sys.objects o CROSS APPLY sys.fn_my_permissions(N'farelang.'+QUOTENAME(o.name),'OBJECT') p
WHERE o.schema_id=SCHEMA_ID('farelang') AND o.type IN ('U','V') AND p.subentity_name=''
ORDER BY o.name,p.permission_name;
IF EXISTS(
 SELECT 1 FROM sys.objects o CROSS APPLY (VALUES (N'farelang.'+QUOTENAME(o.name))) n(obj)
 WHERE o.schema_id=SCHEMA_ID('farelang') AND o.type IN ('U','V')
 AND (ISNULL(HAS_PERMS_BY_NAME(n.obj,'OBJECT','SELECT'),0)<>1
 OR ISNULL(HAS_PERMS_BY_NAME(n.obj,'OBJECT','INSERT'),-1)<>
 CASE WHEN @user='FL99_Verifier' OR o.type='V' OR o.name='__EFMigrationsHistory' THEN 0
      WHEN @scenario='Transit' THEN CASE WHEN o.name IN ('Routes','Trips') THEN 1 ELSE 0 END
      WHEN @scenario='Identity' THEN CASE WHEN o.name IN ('FareMatrixVersions','FareRules') THEN 1 ELSE 0 END
      ELSE 1 END
 OR ISNULL(HAS_PERMS_BY_NAME(n.obj,'OBJECT','ALTER'),-1)<>
 CASE WHEN @user<>'FL99_Verifier' AND @scenario<>'Transit' AND o.name IN ('FareMatrixVersions','FareRules')
      THEN 1 ELSE 0 END
 OR EXISTS(SELECT 1 FROM sys.fn_my_permissions(n.obj,'OBJECT')
 WHERE permission_name IN ('UPDATE','DELETE','CONTROL','TAKE OWNERSHIP','REFERENCES','EXECUTE'))))
 THROW 51204,'Unexpected effective object or column rights.',1;
PRINT 'PASS restricted object rights. Inspect actual login tokens and negative connection tests separately.';
