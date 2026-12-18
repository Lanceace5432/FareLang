# Run from the read-only stage as the verifier or the scenario writer.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Transit','Identity','Full','Commit','Duplicate')][string]$Scenario,
    [Parameter(Mandatory)][ValidateSet('Audit','Before','Run','After')][string]$Action,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,15}$')][string]$Instance='SQLEXPRESS',
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Run='01'
)
$ErrorActionPreference = 'Stop'
if ($env:COMPUTERNAME -notmatch '^[A-Za-z0-9_-]+$') { throw 'Unexpected machine name' }
$commit = $Scenario -in 'Commit','Duplicate'
$db = if ($commit) { 'FareLang99_CommitTest' } else { 'FareLang99_Rehearsal' }
$writer = if ($commit) { 'FL99_Commit' } else { 'FL99_Rehearsal' }
$login = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$verifier = $login -eq "$env:COMPUTERNAME\FL99_Verifier"
if (!$verifier -and $login -ne "$env:COMPUTERNAME\$writer") { throw 'Wrong Windows login' }
if ($Action -in 'Before','After' -and !$verifier) { throw 'Verifier required' }
if ($Action -eq 'Run' -and $verifier) { throw 'Writer required' }

$root = Split-Path $PSScriptRoot
$prefix = "$root\reports\$Instance-$Run"
$before = "$prefix-$Scenario-before.txt"
$after = "$prefix-$Scenario-after.txt"
$committed = "$prefix-Commit-after.txt"
$sql = @('-S',"lpc:.\$Instance",'-E','-d',$db,'-l','10','-b','-I')
if ($Action -in 'Audit','Before','Run') {
    sqlcmd.exe @sql -W -i "$PSScriptRoot\audit-fixture.sql" -v "Machine=$env:COMPUTERNAME" "Instance=$Instance" "Scenario=$Scenario"
    if ($LASTEXITCODE) { throw 'Permission audit failed' }
    if ($Action -eq 'Audit') { return }
}

if ($Action -in 'Before','After') {
    $file = if ($Action -eq 'Before') { $before } else { $after }
    if ((Test-Path $file) -or (Test-Path $after)) { throw 'Report exists. Preserve it.' }
    $phase = if ($Scenario -eq 'Duplicate' -or ($commit -and $Action -eq 'After')) { 'committed' }
             elseif ($Action -eq 'Before') { 'before' } else { 'rollback' }
    sqlcmd.exe @sql -w 65535 -y 0 -v "Phase=$phase" -i "$PSScriptRoot\verify-target.sql" -o $file
    $rc = $LASTEXITCODE
    $hash = (Get-FileHash $file).Hash
    "$Scenario $Action sqlcmd=$rc SHA256=$hash"
    Get-Content $file -TotalCount 4
    if ($rc) { Get-Content $file -Tail 6; throw 'Preserve the failed report and stop' }
    if ($Scenario -eq 'Duplicate' -and $hash -ne (Get-FileHash $committed).Hash) { throw 'Committed state changed' }
    if ($Action -eq 'After' -and $Scenario -ne 'Commit' -and $hash -ne (Get-FileHash $before).Hash) {
        throw 'Before/after mismatch. Stop.'
    }
    # A failed sqlcmd can leave a nonempty report. Only attest a successful preflight.
    if ($Action -eq 'Before') { Set-Content -LiteralPath "$before.sha256" -Value $hash -Encoding ASCII }
    return
}

if ((Test-Path $after) -or (Get-FileHash $before).Hash -ne (Get-Content "$before.sha256" -Raw).Trim()) {
    throw 'Missing, stale or changed baseline'
}
if ($Scenario -eq 'Duplicate' -and (Get-FileHash $before).Hash -ne (Get-FileHash $committed).Hash) {
    throw 'Committed state mismatch'
}
$flags = @{Transit='--rehearse-transit-failure'; Identity='--rehearse-failure'; Full=''; Commit='--commit-fixture'; Duplicate='--commit-fixture'}
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.UseShellExecute = $false
$psi.WorkingDirectory = "$root\runtime"
$psi.FileName = "$root\runtime\FareLang.Transfer.exe"
$psi.Arguments = $flags[$Scenario]
foreach ($key in @($psi.EnvironmentVariables.Keys)) {
    if ($key -match '^(FARELANG_|PG|NPGSQL|DOTNET_STARTUP_HOOKS|CORECLR_)') { $psi.EnvironmentVariables.Remove($key) }
}
$target = if ($commit) { 'FARELANG_FIXTURE_COMMIT_TARGET' } else { 'FARELANG_REHEARSAL_TARGET' }
$psi.EnvironmentVariables[$target] = "Server=.\$Instance;Database=$db;Integrated Security=True;Encrypt=True;TrustServerCertificate=True"
$psi.EnvironmentVariables['FARELANG_FIXTURE_ROUTE_IDS_FILE'] = "$PSScriptRoot\routes.fixture.txt"
$builder = New-Object System.Data.Common.DbConnectionStringBuilder
$secret = Read-Host 'Local PostgreSQL farelang99_reader password' -AsSecureString
$ptr = [IntPtr]::Zero
try {
    if (!$secret.Length) { throw 'Empty password' }
    $builder.set_ConnectionString('Host=127.0.0.1;Port=5432;Database=farelang99_fixture;Username=farelang99_reader;Pooling=false;Include Error Detail=false')
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secret)
    $builder.set_Item('Password',[Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr))
    $psi.EnvironmentVariables['FARELANG_FIXTURE_SOURCE'] = $builder.get_ConnectionString()
    $child = [Diagnostics.Process]::Start($psi)
} finally {
    $psi.EnvironmentVariables.Remove('FARELANG_FIXTURE_SOURCE')
    $builder.Clear()
    if ($ptr -ne [IntPtr]::Zero) { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
    $secret.Dispose()
}
try {
    $child.WaitForExit()
    $code = $child.ExitCode
    "$Scenario importer exit=$code. Capture the independent After report now."
} finally { $child.Dispose() }
exit $code
