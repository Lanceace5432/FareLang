<#
.SYNOPSIS
Render the private #120 SSMS check offline in Windows PowerShell 5.1.
.DESCRIPTION
Supply the approved package directory, its SHA256.csv digest from the
independent custody receipt, and a new .sql path in a private directory
outside Git. Never publish the generated query. No SQL connection is made.
The package must cover all stops and routes, with at least two visits per
trip and 26,971 forward pairs. The target digest binds the report to those
same IDs, references and ordered visits. Compare all other fields under #103.
.NOTES
Run the synthetic checks from the repository root with Windows PowerShell 5.1:
powershell.exe -NoProfile -File .\scripts\Test-TransitScopeReport.ps1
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
        # Match SourceValues.ValidId in the importer. SQL keys allow 200 UTF-16
        # units. Reject padding or malformed text before hashing the original ID.
        if ($field.Length -gt 200 -or $field.Trim().Length -ne $field.Length -or
            $field -cmatch '[\p{Cc}\uFEFF\uFFFD]') {
            throw 'Invalid transit identifier.'
        }
        $value += $field.Length.ToString([Globalization.CultureInfo]::InvariantCulture) + ':' + $field
    }
    $bytes = [Text.Encoding]::Unicode.GetBytes($value)
    $digests.Add([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', ''))
}

try {
    $counts = [ordered]@{ Routes=65; Trips=65; Stops=1152; StopTimes=1642 }
    $unassignedRoutes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $sequences = [Collections.Generic.Dictionary[string,Collections.Generic.HashSet[int]]]::new([StringComparer]::Ordinal)
    $usedStops = [Collections.Generic.Dictionary[string,bool]]::new([StringComparer]::Ordinal)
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
                Routes {
                    Add-TransitKey R @($row.route_id)
                    if (!$unassignedRoutes.Add($row.route_id)) { throw 'Duplicate route.' }
                }
                Trips {
                    Add-TransitKey T @($row.trip_id, $row.route_id)
                    if (!$unassignedRoutes.Remove($row.route_id) -or $sequences.ContainsKey($row.trip_id)) {
                        throw 'Expected one distinct trip per approved route.'
                    }
                    $sequences.Add($row.trip_id, [Collections.Generic.HashSet[int]]::new())
                }
                Stops {
                    Add-TransitKey S @($row.stop_id)
                    if ($usedStops.ContainsKey($row.stop_id)) { throw 'Duplicate stop.' }
                    $usedStops.Add($row.stop_id, $false)
                }
                StopTimes {
                    Add-TransitKey V @($row.trip_id, $row.stop_sequence, $row.stop_id)
                    if (!$sequences.ContainsKey($row.trip_id) -or !$usedStops.ContainsKey($row.stop_id)) {
                        throw 'Visit references an unknown trip or stop.'
                    }
                    $usedStops[$row.stop_id] = $true
                    $sequence = 0
                    if (![int]::TryParse($row.stop_sequence, [ref]$sequence) -or $sequence -lt 1 -or
                        $row.stop_sequence -cne [string]$sequence -or !$sequences[$row.trip_id].Add($sequence)) {
                        throw 'Invalid or repeated visit sequence.'
                    }
                }
            }
        }
    }
    if ($usedStops.ContainsValue($false)) { throw 'Unreferenced stop.' }
    # Count visits, including revisits. Gaps in the original sequence are valid.
    $pairs = 0
    foreach ($trip in $sequences.Values) {
        $n = $trip.Count
        if ($n -lt 2) { throw 'Every approved trip needs at least two visits.' }
        $pairs += $n * ($n - 1) / 2
    }
    if ($pairs -ne 26971) { throw 'Expected 26,971 forward visit pairs.' }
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
