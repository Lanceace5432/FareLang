#requires -Version 7.0
<#
.SYNOPSIS
Plans complete-trip snapshots from the reviewed BE-04 Modern export, offline.
.DESCRIPTION
Returns aggregate counts by default. -IncludeTripIds adds a private assignment
list to each bucket. No output files, network requests or database writes.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $ExportZip,
    [switch] $IncludeTripIds
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$expectedHash = '838f1123ed5cd720d11c5205e3c7ad947f7d5b47c040d7ecebfda21975a41b91'
$maxReadings = 2000
$maxPairs = 5000
$pilot = @('MJ_TR_9279677', 'MJ_TR_9279638')

function Read-CoverageTable([IO.Compression.ZipArchive] $Archive, [string] $Name) {
    $reader = [IO.StreamReader]::new($Archive.GetEntry("$Name.csv").Open())
    try { $reader.ReadToEnd() | ConvertFrom-Csv }
    finally { $reader.Dispose() }
}

$stream = [IO.File]::OpenRead((Resolve-Path -LiteralPath $ExportZip).Path)
try {
    if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $expectedHash) {
        throw 'Different export. Review changed trips, sequences and pilot IDs before planning.'
    }
    $stream.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read, $true)
    try {
        $trips = @(Read-CoverageTable $zip trips)
        $times = @(Read-CoverageTable $zip stop_times)
    }
    finally { $zip.Dispose() }
}
finally { $stream.Dispose() }

# Each trip is indivisible. Count every forward pair before deduplication.
$byTrip = @{}
foreach ($trip in $trips) { $byTrip.Add($trip.trip_id, [Collections.Generic.HashSet[int]]::new()) }
foreach ($row in $times) {
    $visits = $byTrip[$row.trip_id]
    if ($null -eq $visits -or !$visits.Add([int]$row.stop_sequence)) {
        throw 'Unknown trip or duplicate stop sequence.'
    }
}
$costs = @{}
$totalPairs = 0
foreach ($id in $byTrip.Keys) {
    $visits = $byTrip[$id]
    $n = $visits.Count
    if ($n -lt 2 -or !$visits.SetEquals([int[]](1..$n))) { throw 'Incomplete trip sequence.' }
    $pairs = [int]($n * ($n - 1) / 2)
    $costs[$id] = [pscustomobject]@{ Readings = $n; Pairs = $pairs }
    $totalPairs += $pairs
}
if ($costs.Count -ne 65 -or $times.Count -ne 1642 -or $totalPairs -ne 26971 -or
    $costs[$pilot[0]].Readings -ne 14 -or $costs[$pilot[1]].Readings -ne 12) {
    throw 'Export totals or pilot coverage differ from BE-04.'
}

# Bundle the two pilot directions. Balance the remaining work by placing
# larger pair counts first, with stable tie breaks on trip ID and bucket.
$units = @(
    [pscustomobject]@{ Ids = $pilot; Key = $pilot[0]; Readings = 26; Pairs = 157 }
    foreach ($id in $costs.Keys) {
        if ($id -cin $pilot) { continue }
        [pscustomobject]@{ Ids = @($id); Key = $id; Readings = $costs[$id].Readings; Pairs = $costs[$id].Pairs }
    }
)
$minimum = [int][Math]::Ceiling([Math]::Max($times.Count / $maxReadings, $totalPairs / $maxPairs))
$buckets = foreach ($i in 1..$minimum) {
    [pscustomobject]@{ Bucket = $i; Readings = 0; Pairs = 0; Ids = [Collections.Generic.List[string]]::new() }
}
foreach ($unit in ($units | Sort-Object @{Expression='Pairs'; Descending=$true}, Key)) {
    $available = $buckets | Where-Object {
        $_.Readings + $unit.Readings -le $maxReadings -and $_.Pairs + $unit.Pairs -le $maxPairs
    } | Sort-Object Pairs, Bucket | Select-Object -First 1
    if (!$available) { throw 'Cannot fit all complete trips within the minimum bucket count.' }
    foreach ($id in $unit.Ids) { $available.Ids.Add($id) }
    $available.Readings += $unit.Readings
    $available.Pairs += $unit.Pairs
}

# Recount the actual assigned IDs before returning anything to the caller.
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$result = foreach ($bucket in $buckets) {
    $n = $pairs = 0
    foreach ($id in $bucket.Ids) {
        if (!$seen.Add($id)) { throw 'Repeated trip assignment.' }
        $n += $costs[$id].Readings
        $pairs += $costs[$id].Pairs
    }
    $hasPilot = $bucket.Ids.Contains($pilot[0])
    if ($hasPilot -ne $bucket.Ids.Contains($pilot[1])) { throw 'Pilot was split across buckets.' }
    if ($n -eq 0 -or $n -ne $bucket.Readings -or $pairs -ne $bucket.Pairs -or
        $n -gt $maxReadings -or $pairs -gt $maxPairs) { throw 'Invalid bucket totals.' }
    $row = [ordered]@{
        Bucket = $bucket.Bucket
        Trips = $bucket.Ids.Count
        Readings = $n
        Pairs = $pairs
        HasPilot = $hasPilot
    }
    if ($IncludeTripIds) { $row.TripIds = $bucket.Ids.ToArray() }
    [pscustomobject]$row
}
if (!$seen.SetEquals([string[]]$costs.Keys)) { throw 'Missing or unexpected trip assignment.' }
$result
