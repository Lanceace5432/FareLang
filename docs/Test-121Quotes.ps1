# Offline replay. This local function intercepts every request in the child script.
$ErrorActionPreference = 'Stop'
function Invoke-WebRequest {
    param([uri]$Uri, $Headers, $MaximumRedirection, [switch]$UseBasicParsing,
        $SessionVariable, $Method, $WebSession, $Body)
    if ($Uri.GetLeftPart([UriPartial]::Authority) -cne $expectedOrigin -or
        $MaximumRedirection -ne 0 -or !$UseBasicParsing -or $Headers.Pragma -ne 'no-cache' -or
        $Headers['Cache-Control'] -ne 'no-store, no-cache') {
        throw 'Unexpected request options.'
    }
    $response = @{ StatusCode = 200; Headers = @{ 'Cache-Control' = 'no-cache, no-store' } }
    switch ($Uri.AbsolutePath) {
        '/Calculator' {
            if ($Method -or $Body) { throw 'Expected a calculator GET only.' }
            Set-Variable -Scope 1 -Name $SessionVariable -Value 'fixture-cookie'
            $response.Content = '<body data-route-source="database">'
            if ($fault -eq 'frontend') { $response.Content = '<body data-route-source="demo">' }
            if ($fault -ne 'token') { $response.Content += '<input name="__RequestVerificationToken" type="hidden" value="fixture-token">' }
        }
        { $_ -in '/FareMatrix/EJeep', '/FareMatrix/Traditional' } {
            $vehicle, $base, $reduced, $badge = if ($_ -eq '/FareMatrix/EJeep') {
                'Modern', '24.25', '19.25', 'App-published'
            } else { 'Traditional', '20.00', '16.00', 'LTFRB' }
            if ($fault -eq 'demo') { $badge = 'Demo' }
            $response.Content = @"
<span class="matrix-badge">$badge</span><summary>$vehicle Jeepney</summary>
<small>Matrix version 1</small><time datetime="2026-09-28"></time>
<tr><th scope="row">7</th><td>&#x20B1;$base</td><td>&#x20B1;$reduced</td></tr>
"@
            if ($fault -eq 'matrix') { $response.Content = $response.Content.Replace('16.00','16.25') }
        }
        '/FareQuote/Calculate' {
            if ($Method -ne 'Post' -or $WebSession -ne 'fixture-cookie' -or
                $Body.__RequestVerificationToken -ne 'fixture-token' -or $Body.DistanceKm -ne '7') {
                throw 'Wrong form request.'
            }
            $key = "$($Body.Type) $($Body.PassengerType)"
            $requests.Add($key)
            $vehicle, $passenger, $price, $rate, $off, $total = switch ($key) {
                'Modern Regular'      { 1, 0, 24.25, 0,  0, 24.25 }
                'Modern Student'      { 1, 1, 24.25, 20, 5, 19.25 }
                'Traditional Regular' { 0, 0, 20,    0,  0, 20 }
                'Traditional Student' { 0, 1, 20,    20, 4, 16 }
                default { throw 'Wrong quote request.' }
            }
            $response.Headers['Content-Type'] = 'application/json; charset=utf-8'
            $quote = @{
                regularFare = $price
                fareMatrixVersion = 1
                fareMatrixEffectiveDate = '2026-09-28'
                jeepneyType = $vehicle
                passengerType = $passenger
                distanceKm = 7
                discountPercentage = $rate
                finalFare = $total
                discountAmount = $off
            }
            switch ($fault) {
                'cache'    { $response.Headers['Cache-Control'] = 'public' }
                'redirect' { $response.StatusCode = 302 }
                'html'     { $response.Headers['Content-Type'] = 'text/html' }
                'date'     { $quote.fareMatrixEffectiveDate = '2026-09-29' }
                'version'  { $quote.fareMatrixVersion = 2 }
                'discount' { $quote.discountPercentage = 10 }
                'fare'     { $quote.finalFare = 19.50 }
                'vehicle'  { $quote.jeepneyType = 0 }
                'passenger' { $quote.passengerType = 1 }
                'distance' { $quote.distanceKm = 6 }
                'regular'  { $quote.regularFare = 24 }
                'missing'  { $quote.Remove('discountAmount') }
                'string'   { $quote.discountAmount = '0' }
                'boolean'  { $quote.passengerType = $false }
            }
            $response.Content = $quote | ConvertTo-Json -Compress
            if ($fault -eq 'array') { $response.Content = "[$($response.Content)]" }
        }
        default { throw 'Unexpected path.' }
    }
    $response
}

$expectedOrigin = 'https://localhost:7044'
$faults = 'token','matrix','cache','redirect','demo','date','version','discount','fare','vehicle',
    'html','passenger','distance','regular','missing','string','boolean','array','frontend'
foreach ($fault in @('none') + $faults) {
    $requests = [Collections.Generic.List[string]]::new()
    try { $output = & "$PSScriptRoot/Check-121Quotes.ps1" }
    catch {
        if ($fault -eq 'none' -or $_.Exception.Message -notmatch '^(Missing anonymous form token|Expected the database calculator|Expected an uncached|Unexpected (Modern|Traditional))') { throw }
        continue
    }
    if ($fault -ne 'none') { throw "Accepted fault $fault." }
    if ($output[-1] -notlike 'PASS *' -or ($requests -join ',') -ne 'Modern Regular,Modern Student,Traditional Regular,Traditional Student') {
        throw 'Did not check all four quotes.'
    }
}
$fault = 'none'
$expectedOrigin = 'http://127.0.0.1:5123'
& "$PSScriptRoot/Check-121Quotes.ps1" -Origin $expectedOrigin | Out-Null
try {
    & "$PSScriptRoot/Check-121Quotes.ps1" -Origin 'https://localhost.example.invalid:7044'
    throw 'Accepted a remote origin.'
} catch [System.Management.Automation.ParameterBindingException] {
    # The origin must be rejected before issuing any requests.
}
"PASS for both loopback origins and $($faults.Count) rejected response faults."
