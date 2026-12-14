#requires -Version 7.0
<#
.SYNOPSIS
Checks a pilot-only GET /api/routes against the owner's unverified Modern CSV export.
Reads the ZIP locally. No database access or uploads.
#>
param(
    [Parameter(Mandatory)] [string] $ExportZip,
    [uri] $BaseUrl = 'https://localhost:7044'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Read-ExportTable([string] $Name) {
    $entry = $archive.GetEntry("$Name.csv")
    if (!$entry) { throw "Missing $Name.csv in the export." }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { $reader.ReadToEnd() | ConvertFrom-Csv }
    finally { $reader.Dispose() }
}

$archive = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ExportZip).Path)
try {
    $routes = Read-ExportTable routes
    $trips = Read-ExportTable trips
    $times = Read-ExportTable stop_times
    $stops = Read-ExportTable stops
}
finally { $archive.Dispose() }

# Each direction has its own PITX stop ID. Match by ID even when the names agree.
$patterns = @{
    MJ_OSM_9279677 = 14
    MJ_OSM_9279638 = 12
}
$expectedStops = [Collections.Generic.HashSet[string]]::new()
$expectedPairs = [Collections.Generic.HashSet[string]]::new()
foreach ($routeId in $patterns.Keys) {
    $route = @($routes | Where-Object route_id -CEQ $routeId)
    $trip = @($trips | Where-Object route_id -CEQ $routeId)
    if ($route.Count -ne 1 -or $trip.Count -ne 1 -or
        !$route[0].route_desc.Contains('[Distance: Not verified]')) {
        throw "Expected one unverified pilot trip for $routeId. Review the source before running this check."
    }
    $ordered = @($times | Where-Object trip_id -CEQ $trip[0].trip_id | Sort-Object { [int]$_.stop_sequence })
    if ($ordered.Count -ne $patterns[$routeId]) { throw "Unexpected stop count for $routeId." }
    for ($i = 0; $i -lt $ordered.Count; $i++) {
        if ([int]$ordered[$i].stop_sequence -ne $i + 1) { throw "Check stop order for $routeId." }
        $origin = $ordered[$i].stop_id
        [void]$expectedStops.Add($origin)
        for ($j = $i + 1; $j -lt $ordered.Count; $j++) {
            [void]$expectedPairs.Add("$routeId|$origin|$($ordered[$j].stop_id)")
        }
    }
}

$api = Invoke-RestMethod -Uri ([uri]::new($BaseUrl, '/api/routes')) -TimeoutSec 30
if ($api.source -cne 'database') { throw 'Expected a backend snapshot.' }
foreach ($stop in $api.stops) {
    $source = @($stops | Where-Object stop_id -CEQ $stop.id)
    if (!$expectedStops.Remove($stop.id) -or $source.Count -ne 1 -or
        $stop.name -cne $source[0].stop_name -or $stop.lat -ne [double]$source[0].stop_lat -or
        $stop.lng -ne [double]$source[0].stop_lon) {
        throw "Unexpected, duplicated or mismatched stop $($stop.id)."
    }
}
foreach ($journey in $api.journeys) {
    $key = "$($journey.routeId)|$($journey.originId)|$($journey.destinationId)"
    if (!$expectedPairs.Remove($key) -or $journey.vehicle -cne 'Modern' -or
        $journey.confidence -cne 'Not verified' -or $null -ne $journey.distanceKm -or
        $null -ne $journey.regularFare -or $null -ne $journey.discountedFare) {
        throw "Unexpected, duplicated or incorrectly priced journey $key."
    }
}
if ($expectedStops.Count -or $expectedPairs.Count) {
    throw "Missing $($expectedStops.Count) stops and $($expectedPairs.Count) journeys."
}
"Matched $($api.stops.Count) stops and $($api.journeys.Count) unverified journeys. All distances and fares are null."
