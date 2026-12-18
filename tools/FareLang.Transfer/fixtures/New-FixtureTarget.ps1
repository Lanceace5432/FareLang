# One empty named target on an isolated local instance. No repair or replacement.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Transit','Identity','Full','Commit')][string]$Scenario,
    [Parameter(Mandatory)][string]$SchemaRoot,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,15}$')][string]$Instance='SQLEXPRESS'
)
$ErrorActionPreference='Stop'
if ($env:COMPUTERNAME -notmatch '^[A-Za-z0-9_-]+$') { throw 'Unexpected host' }
$pin='b233c9682f457743819a6cffe6f0f18b7837628c'
$head=git -C $SchemaRoot rev-parse HEAD
if ($LASTEXITCODE -or $head -ne $pin) { throw 'Wrong schema revision' }
$dirty=git -C $SchemaRoot status --porcelain
if ($LASTEXITCODE -or $dirty) { throw 'Use a clean schema worktree' }
if ($env:FARELANG_SECRETS_DIR) { throw 'Use a clean setup terminal' }
$server="lpc:.\$Instance"
$writer=if ($Scenario -eq 'Commit') {'FL99_Commit'} else {'FL99_Rehearsal'}
$db=if ($Scenario -eq 'Commit') {'FareLang99_CommitTest'} else {'FareLang99_Rehearsal'}
$expected="$env:COMPUTERNAME\$Instance"
$guard=@"
SET NOCOUNT ON;
IF CONVERT(sysname,SERVERPROPERTY('ServerName')) <> N'$expected'
 OR CONVERT(sysname,SERVERPROPERTY('MachineName')) <> N'$env:COMPUTERNAME'
 OR ISNULL(IS_SRVROLEMEMBER('sysadmin'),0)<>1 OR DB_ID('$db') IS NOT NULL
 OR EXISTS(SELECT 1 FROM sys.server_principals WHERE name=N'$env:COMPUTERNAME\$writer')
 OR ('$Scenario'<>'Commit' AND EXISTS(SELECT 1 FROM sys.server_principals WHERE name=N'$env:COMPUTERNAME\FL99_Verifier'))
 THROW 51100,'Wrong setup session or target/login exists.',1;
"@
sqlcmd.exe -S $server -E -d master -b -Q $guard
if ($LASTEXITCODE) { throw 'Preflight rejected' }
$dir=Join-Path $env:LOCALAPPDATA "FareLang99-$Instance-$Scenario"
New-Item -ItemType Directory -Path $dir | Out-Null
$previous=$env:ConnectionStrings__FareLangSqlServer
$environment=$env:DOTNET_ENVIRONMENT
Push-Location $SchemaRoot
try {
    $env:DOTNET_ENVIRONMENT='Production'
    $env:ConnectionStrings__FareLangSqlServer="Server=$server;Database=$db;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
    dotnet build FareLang/FareLang/FareLang.csproj -m:1
    if ($LASTEXITCODE) { throw 'Schema build failed' }
    sqlcmd.exe -S $server -E -d master -b -Q "$guard CREATE DATABASE [$db];"
    if ($LASTEXITCODE) { throw 'Creation failed' }
    $app=@('run','--project','FareLang/FareLang','--no-build','--no-launch-profile','--')
    $check=dotnet @app --check-database
    if ($LASTEXITCODE -or !($check -contains "SQL Server $expected | Database $db")) { throw 'Destination mismatch' }
    foreach ($pass in 1,2) {
        dotnet @app --schema-only
        if ($LASTEXITCODE) { throw 'Schema migration failed' }
        $sql=@('-S',$server,'-E','-d',$db,'-I','-b','-w','65535','-y','0')
        sqlcmd.exe @sql -i docs/verify-sql-server-schema.sql -o "$dir\official-$pass.txt"
        if ($LASTEXITCODE) { throw 'Official verification failed' }
        sqlcmd.exe @sql -v Phase=before -i "$PSScriptRoot\verify-target.sql" -o "$dir\before-$pass.txt"
        if ($LASTEXITCODE) { throw 'Empty baseline failed' }
    }
    foreach ($kind in 'official','before') {
        if ((Get-FileHash "$dir\$kind-1.txt").Hash -ne (Get-FileHash "$dir\$kind-2.txt").Hash) { throw 'Passes differ' }
        Get-FileHash "$dir\$kind-2.txt" | Format-List Path,Hash
    }
    sqlcmd.exe -S $server -E -d $db -b -i "$PSScriptRoot\grant-fixture.sql" -v "Machine=$env:COMPUTERNAME" "Instance=$Instance" "Scenario=$Scenario" "Target=$db" "Writer=$writer"
    if ($LASTEXITCODE) { throw 'Grants failed. Stop.' }
} finally {
    $env:ConnectionStrings__FareLangSqlServer=$previous
    $env:DOTNET_ENVIRONMENT=$environment
    Pop-Location
}
