# Offline replay of the two pilot paths, including every forward journey.
$ErrorActionPreference = 'Stop'
$check = Join-Path $PSScriptRoot 'Check-121.ps1'
$map = Get-Content (Join-Path $PSScriptRoot '../FareLang/FareLang/Data/PilotMap.json') -Encoding UTF8 -Raw | ConvertFrom-Json
$paths = @{}
$journeys = foreach ($trip in $map.trips) {
    $ids = $trip.stops.id
    $paths[$trip.routeId] = @{ stopIds = $ids }
    for ($end = 1; $end -lt $ids.Count; $end++) {
        foreach ($start in 0..($end - 1)) {
            @{
                routeId = $trip.routeId; originId = $ids[$start]; destinationId = $ids[$end]
                vehicle = 'Modern'; fareEligible = $false; confidence = 'Not verified'
                distanceKm = $null; regularFare = $null; discountedFare = $null
            }
        }
    }
}
$baseline = @{
    source = 'database'; version = 1; effectiveDate = '2026-09-28'
    stops = @($map.trips.stops | Sort-Object id -Unique)
    paths = $paths; journeys = $journeys
} | ConvertTo-Json -Depth 6 -Compress

function Invoke-WebRequest {
    param([uri]$Uri, $Headers, $MaximumRedirection, [switch]$UseBasicParsing)
    if ($Uri.AbsoluteUri -cne "$expectedOrigin/api/routes" -or $MaximumRedirection -ne 0 -or
        !$UseBasicParsing -or $Headers.Pragma -ne 'no-cache' -or $Headers['Cache-Control'] -ne 'no-store, no-cache') {
        throw 'Unexpected request options.'
    }
    $response = @{ StatusCode = 200; Headers = @{ 'Cache-Control' = 'no-cache, no-store'; 'Content-Type' = 'application/json; charset=utf-8' } }
    $body = $baseline | ConvertFrom-Json
    switch ($fault) {
        'v2'          { $body.version = 2; $body.effectiveDate = '2026-12-18' }
        'redirect'    { $response.StatusCode = 302 }
        'cache'       { $response.Headers['Cache-Control'] = 'public' }
        'html'        { $response.Headers['Content-Type'] = 'text/html' }
        'demo'        { $body.source = 'demo' }
        'version'     { $body.version = 2 }
        'string'      { $body.version = '1' }
        'date'        { $body.effectiveDate = '2026-09-29' }
        'stop'        { $body.stops[0] = $body.stops[1] }
        'path'        { $body.paths.MJ_OSM_9279677 = $null }
        'order'       { [array]::Reverse($body.paths.MJ_OSM_9279638.stopIds) }
        'duplicate'   { $body.journeys[0] = $body.journeys[1] }
        'reverse'     { $j = $body.journeys[0]; $j.originId, $j.destinationId = $j.destinationId, $j.originId }
        'missing'     { $body.journeys[0].PSObject.Properties.Remove('distanceKm') }
        'eligibility' { $body.journeys[0].fareEligible = $true }
        'price'       { $body.journeys[0].regularFare = 20 }
    }
    $response.Content = $body | ConvertTo-Json -Depth 6 -Compress
    if ($fault -eq 'array') { $response.Content = "[$($response.Content)]" }
    $response
}

$expectedOrigin = 'https://localhost:7044'
$fault = 'none'
if ((& $check) -notlike 'PASS for the v1 *') { throw 'Expected the default v1 check to pass.' }
$faults = 'redirect','cache','html','array','demo','version','string','date','stop','path','order',
    'duplicate','reverse','missing','eligibility','price'
foreach ($fault in $faults) {
    try { & $check | Out-Null }
    catch {
        if ($_.Exception.Message -notmatch '^(Expected (an uncached|a JSON)|Wrong (source|pilot)|Missing (pilot|journey)|Unknown or repeated|Unexpected[, ])') { throw }
        continue
    }
    throw "Accepted fault $fault."
}
$expectedOrigin = 'https://127.0.0.1:7121'
$published = @{ Origin = $expectedOrigin; ExpectedVersion = 2; ExpectedEffectiveDate = '2026-12-18' }
$fault = 'v2'
if ((& $check @published) -notlike 'PASS for the v2 *') { throw 'Expected the v2 check to pass.' }
$fault = 'none'
try {
    & $check @published
    throw 'Accepted stale v1 after publication.'
} catch {
    if ($_.Exception.Message -notlike 'Wrong source,*') { throw }
}
try {
    & $check -Origin 'https://localhost.example.invalid:7121'
    throw 'Accepted a remote origin.'
} catch [System.Management.Automation.ParameterBindingException] {
    # Only loopback requests are allowed.
}
"PASS for v1, v2, loopback enforcement, stale v1 and $($faults.Count) rejected route faults."
