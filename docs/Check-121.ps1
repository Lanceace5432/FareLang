# Run against the HTTPS backend on the isolated acceptance copy before any publication tests.
$ErrorActionPreference='Stop'
$r=Invoke-WebRequest -Uri 'https://localhost:7044/api/routes' -Headers @{'Cache-Control'='no-store, no-cache';Pragma='no-cache'} -MaximumRedirection 0 -UseBasicParsing
if($r.StatusCode -ne 200 -or $r.Headers['Cache-Control'] -notmatch 'no-store'){throw 'Expected a new no-store route response'}
$json=$r.Content|ConvertFrom-Json
if($json.source -cne 'database' -or $json.version -ne 1 -or ([string]$json.effectiveDate) -notlike '2026-09-28*' -or $json.stops.Count -ne 25 -or $json.journeys.Count -ne 157 -or @($json.paths.PSObject.Properties).Count -ne 2){throw 'Wrong source or pilot coverage'}
foreach($item in @(@('MJ_OSM_9279677',91),@('MJ_OSM_9279638',66))){
 if(!$json.paths.PSObject.Properties[$item[0]] -or @($json.journeys|Where-Object routeId -CEQ $item[0]).Count -ne $item[1]){throw 'Unexpected direction'}
}
foreach($j in $json.journeys){
 foreach($key in 'vehicle','fareEligible','confidence','distanceKm','regularFare','discountedFare'){
  if(!$j.PSObject.Properties[$key]){throw 'Missing journey field'}
 }
 if($j.vehicle -cne 'Modern' -or $j.fareEligible -isnot [bool] -or $j.fareEligible -ne $false -or $j.confidence -cne 'Not verified' -or
    $null -ne $j.distanceKm -or $null -ne $j.regularFare -or $null -ne $j.discountedFare){throw 'Unexpected eligibility, confidence or price'}
}
Write-Output "PASS SQL-only route response: version 1, 25 stops, 157 unapproved journeys, both directions. Correlate the actual SQL session separately."
