-- Run in SSMS with the intended local development database selected.
-- Compare both names with the output of FareLang's --check-database command.
SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) AS ServerName,
       DB_NAME() AS DatabaseName;
