# Run once in elevated 64-bit Windows PowerShell 5.1 after reviewing the published files.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Publish)
$ErrorActionPreference='Stop'
$root=Join-Path $env:ProgramData 'FareLang99-WIP'
if (Test-Path $root) { throw 'Stage exists. Preserve it.' }
$accounts='FL99_Rehearsal','FL99_Commit','FL99_Verifier'
$users=@(Get-LocalUser -Name $accounts)
if ($users.Count -ne 3 -or @($users | Where-Object { !$_.Enabled -or !$_.PasswordLastSet }).Count) {
    throw 'Check the dedicated accounts'
}
$source=(Resolve-Path -LiteralPath $Publish).Path
$files=@(Get-ChildItem $source -File -Recurse | Where-Object {
    $_.Extension -eq '.dll' -or $_.Name -in 'FareLang.Transfer.exe','FareLang.Transfer.deps.json','FareLang.Transfer.runtimeconfig.json'
})
foreach ($need in 'FareLang.Transfer.exe','FareLang.Transfer.dll','FareLang.dll','Npgsql.dll','Microsoft.Data.SqlClient.dll',
    'Microsoft.Data.SqlClient.SNI.dll','FareLang.Transfer.deps.json','FareLang.Transfer.runtimeconfig.json') {
    if ($need -notin $files.Name) { throw "Missing $need" }
}
$sd=New-Object System.Security.AccessControl.DirectorySecurity
$sd.SetAccessRuleProtection($true,$false)
foreach ($sid in @([Security.Principal.WindowsIdentity]::GetCurrent().User.Value,'S-1-5-18','S-1-5-32-544')) {
    $sd.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
        [Security.Principal.SecurityIdentifier]::new($sid),'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
}
[IO.DirectoryInfo]::new($root).Create($sd)
if (!(Get-Acl $root).AreAccessRulesProtected -or ((Get-Item $root).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Unsafe staging directory'
}
foreach ($folder in 'runtime','checks','reports') { New-Item -ItemType Directory "$root\$folder" | Out-Null }
function Copy-FixtureInput($from,$to) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    [IO.File]::Copy($from,$to,$false)
    if ((Get-FileHash $from).Hash -ne (Get-FileHash $to).Hash) { throw 'Copy mismatch' }
}
foreach ($f in $files) { Copy-FixtureInput $f.FullName (Join-Path "$root\runtime" $f.FullName.Substring($source.Length+1)) }
foreach ($name in 'Test-Fixture.ps1','audit-fixture.sql','routes.fixture.txt','verify-target.sql') {
    Copy-FixtureInput "$PSScriptRoot\$name" "$root\checks\$name"
}
function Grant-FixtureFiles($folder,$names,$rights,$inherit) {
    $acl=Get-Acl $folder
    foreach ($user in $users) {
        if ($user.Name -in $names) {
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($user.SID,$rights,$inherit,'None','Allow'))
        }
    }
    [IO.Directory]::SetAccessControl($folder,$acl)
}
$writers='FL99_Rehearsal','FL99_Commit'
Grant-FixtureFiles $root $accounts 'ReadAndExecute' 'None'
Grant-FixtureFiles "$root\checks" $accounts 'ReadAndExecute' 'ContainerInherit,ObjectInherit'
Grant-FixtureFiles "$root\runtime" $writers 'ReadAndExecute' 'ContainerInherit,ObjectInherit'
Grant-FixtureFiles "$root\reports" $writers 'ReadAndExecute' 'ContainerInherit,ObjectInherit'
Grant-FixtureFiles "$root\reports" 'FL99_Verifier' 'ReadAndExecute,Write' 'ContainerInherit,ObjectInherit'
Get-FileHash "$root\runtime\FareLang.Transfer.dll" | Format-List Path,Hash
