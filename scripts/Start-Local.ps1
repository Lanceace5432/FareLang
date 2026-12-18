#requires -Version 7.0
# Start the verified app copy on the Windows account that provisioned it.
# Never provision, seed, import, or fall back to another database from this launcher.
[CmdletBinding()]
param([switch]$NoBuild)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../FareLang/FareLang'
$credentialPath = Join-Path $env:LOCALAPPDATA 'FareLang/Issue99/App.xml'
if (!(Test-Path -LiteralPath $credentialPath)) {
    throw 'This user has no provisioned app copy. See the README for the frontend or sample SQL setup.'
}
if ($env:FARELANG_SECRETS_DIR) {
    throw 'Run in a shell without FARELANG_SECRETS_DIR. It can override the app database.'
}
if (!$NoBuild) {
    dotnet build $project -c Release --verbosity quiet
    if ($LASTEXITCODE) { throw 'FareLang build failed.' }
}

$credential = Import-Clixml -LiteralPath $credentialPath
if ($credential -isnot [pscredential] -or $credential.UserName -cne 'FL99_App') {
    throw 'Expected the restricted application credential.'
}
$settings = [System.Data.SqlClient.SqlConnectionStringBuilder]::new(
    'Server=(localdb)\FareLang99;Database=FareLang99_Acceptance;Encrypt=False;Connect Timeout=60')
$settings['User ID'] = $credential.UserName
$settings['Password'] = $credential.GetNetworkCredential().Password
$previous = $env:ConnectionStrings__FareLangSqlServer
try {
    $env:ConnectionStrings__FareLangSqlServer = $settings.ConnectionString + ';Command Timeout=120'
    Write-Host 'Starting the SQL Server app copy at https://localhost:7044/Calculator'
    dotnet run --project $project -c Release --no-build --launch-profile https
    if ($LASTEXITCODE) { throw 'FareLang exited with an error.' }
}
finally { $env:ConnectionStrings__FareLangSqlServer = $previous }
