# Run against the HTTPS backend on the isolated acceptance copy before any publication tests.
$ErrorActionPreference='Stop'
$r=Invoke-WebRequest -Uri 'https://localhost:7044/api/routes' -Headers @{'Cache-Control'='no-store, no-cache';Pragma='no-cache'} -MaximumRedirection 0 -UseBasicParsing
if($r.StatusCode -ne 200 -or ($r.Headers['Cache-Control'] -join ',') -notmatch '(^|,)\s*no-store\s*(,|$)'){
    throw 'Expected an uncached HTTP 200 route response'
}
$json=$r.Content | ConvertFrom-Json
if($json.source -cne 'database' -or $json.version -ne 1 -or [string]$json.effectiveDate -cne '2026-09-28' -or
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
        $origin=$visits[$i].id
        if($path.Value.stopIds[$i] -cne $origin){ throw 'Wrong pilot stop order' }
        [void]$expectedStops.Add($origin)
        for($k=$i+1; $k -lt $visits.Count; $k++){
            if(!$remainingPairs.Add("$id|$origin|$($visits[$k].id)")){throw 'Repeated reference pair'}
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
Write-Output 'PASS for the v1 route response. Independently verify the SQL session, source comparison and application restart.'
