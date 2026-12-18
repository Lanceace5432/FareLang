# Check the isolated copy before edits or supply the expected publication after restart.
param(
    [ValidatePattern('\Ahttps?://(?:localhost|127\.0\.0\.1|\[::1\]):[0-9]{1,5}\z')]
    [string]$Origin = 'https://localhost:7044',
    [ValidateRange(1,2147483647)]
    [int]$ExpectedVersion = 1,
    [ValidateScript({ [datetime]::ParseExact($_, 'yyyy-MM-dd', [cultureinfo]::InvariantCulture) })]
    [string]$ExpectedEffectiveDate = '2026-09-28'
)
$ErrorActionPreference='Stop'
$r=Invoke-WebRequest -Uri "$Origin/api/routes" -Headers @{'Cache-Control'='no-store, no-cache';Pragma='no-cache'} -MaximumRedirection 0 -UseBasicParsing
if($r.StatusCode -ne 200 -or ($r.Headers['Cache-Control'] -join ',') -notmatch '(^|,)\s*no-store\s*(,|$)'){
    throw 'Expected an uncached HTTP 200 route response'
}
if($r.Headers['Content-Type'] -notmatch '^application/json(?:\s*;|$)' -or $r.Content -notmatch '^\s*\{'){
    throw 'Expected a JSON route object'
}
$json=$r.Content | ConvertFrom-Json
if($json.source -cne 'database' -or ($json.version -isnot [int] -and $json.version -isnot [long]) -or
    $json.version -ne $ExpectedVersion -or $json.effectiveDate -isnot [string] -or $json.effectiveDate -cne $ExpectedEffectiveDate -or
    $json.stops.Count -ne 25 -or $json.journeys.Count -ne 157 -or @($json.paths.PSObject.Properties).Count -ne 2){
    throw 'Wrong source, version, date or pilot coverage'
}

# Compare public route order with the pinned application pilot. Independent
# source-to-target reconciliation and SQL session evidence still come from #103.
$reference=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../FareLang/FareLang/Data/PilotMap.json') -Encoding UTF8 -Raw | ConvertFrom-Json
$expectedStops=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$remainingPairs=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($direction in @(@('MJ_OSM_9279677',14),@('MJ_OSM_9279638',12))){
    $id=$direction[0]
    $pilot=@($reference.trips | Where-Object routeId -CEQ $id)
    $path=$json.paths.PSObject.Properties[$id]
    if($pilot.Count -ne 1 -or $pilot[0].stops.Count -ne $direction[1] -or
        !$path -or $path.Name -cne $id -or $path.Value.stopIds.Count -ne $direction[1]){
        throw 'Missing pilot direction or wrong number of visits'
    }
    $visits=$pilot[0].stops
    for($i=0; $i -lt $visits.Count; $i++){
        $originId=$visits[$i].id
        if($path.Value.stopIds[$i] -cne $originId){ throw 'Wrong pilot stop order' }
        [void]$expectedStops.Add($originId)
        for($k=$i+1; $k -lt $visits.Count; $k++){
            if(!$remainingPairs.Add("$id|$originId|$($visits[$k].id)")){throw 'Repeated reference pair'}
        }
    }
}
foreach($s in $json.stops){
    if(!$expectedStops.Remove($s.id)){throw 'Unknown or repeated stop'}
}
foreach($j in $json.journeys){
    if(!$remainingPairs.Remove("$($j.routeId)|$($j.originId)|$($j.destinationId)")){
        throw 'Unexpected, reversed or repeated journey'
    }
    foreach($key in 'vehicle','fareEligible','confidence','distanceKm','regularFare','discountedFare'){
        if(!$j.PSObject.Properties[$key]){throw 'Missing journey field'}
    }
    if($j.vehicle -cne 'Modern' -or $j.fareEligible -isnot [bool] -or $j.fareEligible -ne $false -or
        $j.confidence -cne 'Not verified' -or $null -ne $j.distanceKm -or
        $null -ne $j.regularFare -or $null -ne $j.discountedFare){throw 'Unexpected eligibility, confidence or price'}
}
if($expectedStops.Count -or $remainingPairs.Count){throw 'Incomplete pilot coverage'}
Write-Output "PASS for the v$ExpectedVersion route response. Independently verify the SQL session, source comparison and application restart."
