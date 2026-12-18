<#
.SYNOPSIS
Render the private #120 SSMS check offline in Windows PowerShell 5.1.
.DESCRIPTION
Supply the approved package directory, its SHA256.csv digest from the
independent custody receipt, and a new .sql path in a private directory
outside Git. Never publish the generated query. No SQL connection is made.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$ManifestSha256,
    [Parameter(Mandatory)][string]$OutputFile
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$folder = Get-Item -LiteralPath (Split-Path -Parent $OutputFile)
if (!$folder.PSIsContainer -or $folder.PSProvider.Name -ne 'FileSystem' -or
    [IO.Path]::GetExtension($OutputFile) -ine '.sql') {
    throw 'Use a new .sql file in an existing private directory.'
}
for ($dir = $folder; $null -ne $dir; $dir = $dir.Parent) {
    if ((Test-Path -LiteralPath (Join-Path $dir.FullName '.git')) -or
        ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Use a private directory outside Git and redirected folders.'
    }
}

$manifest = Join-Path $Package 'SHA256.csv'
if ($ManifestSha256 -notmatch '^[0-9a-f]{64}$' -or
    (Get-FileHash -LiteralPath $manifest).Hash -ne $ManifestSha256) {
    throw 'Expected the approved package manifest digest from the separate custody receipt.'
}
$entries = Import-Csv -LiteralPath $manifest
$sha = [Security.Cryptography.SHA256]::Create()
$digests = [Collections.Generic.List[string]]::new()

function Add-TransitKey([string]$kind, [string[]]$fields) {
    $value = $kind
    foreach ($field in $fields) {
        if ([string]::IsNullOrEmpty($field)) { throw 'Empty key component.' }
        $value += $field.Length.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' + $field
    }
    $bytes = [Text.Encoding]::Unicode.GetBytes($value)
    $digests.Add([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', ''))
}

try {
    $counts = [ordered]@{ Routes=65; Trips=65; Stops=1152; StopTimes=1642 }
    foreach ($name in $counts.Keys) {
        $relative = "tables\$name.csv"
        $path = Join-Path $Package $relative
        $pin = @($entries | Where-Object { $_.path -ceq $relative })
        if ($pin.Count -ne 1 -or $pin[0].sha256 -notmatch '^[0-9a-f]{64}$' -or
            (Get-FileHash -LiteralPath $path).Hash -ne $pin[0].sha256) {
            throw "Unverified table file: $name"
        }
        $rows = @(Import-Csv -Encoding UTF8 -LiteralPath $path)
        if ($rows.Count -ne $counts[$name]) { throw "Unexpected count: $name" }
        foreach ($row in $rows) {
            switch ($name) {
                Routes    { Add-TransitKey R @($row.route_id) }
                Trips     { Add-TransitKey T @($row.trip_id, $row.route_id) }
                Stops     { Add-TransitKey S @($row.stop_id) }
                StopTimes { Add-TransitKey V @($row.trip_id, $row.stop_sequence, $row.stop_id) }
            }
        }
    }
    $digests.Sort([StringComparer]::Ordinal)
    $payload = [Text.Encoding]::ASCII.GetBytes(($digests -join ''))
    $expected = [BitConverter]::ToString($sha.ComputeHash($payload)).Replace('-', '')
} finally {
    $sha.Dispose()
}

$template = Get-Content -LiteralPath "$PSScriptRoot\TransitScope.sql.in" -Raw -Encoding UTF8
if ([regex]::Matches($template, '__EXPECTED__').Count -ne 1) { throw 'Invalid template.' }
$template.Replace('__EXPECTED__', $expected) | Out-File -LiteralPath $OutputFile -Encoding UTF8 -NoClobber
'Prepared private #120 SQL for 2,924 transit records. No target was queried.'
