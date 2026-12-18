# Offline replay. This local function intercepts every request in the child script.
$ErrorActionPreference = 'Stop'
function Invoke-WebRequest {
    param([uri]$Uri, $Headers, $MaximumRedirection, [switch]$UseBasicParsing,
        $SessionVariable, $Method, $WebSession, $Body)
    if ($Uri.Authority -cne 'localhost:7044' -or $Uri.Scheme -ne 'https' -or
        $MaximumRedirection -ne 0 -or !$UseBasicParsing -or $Headers.Pragma -ne 'no-cache') {
        throw 'Unexpected request options.'
    }
    $response = @{ StatusCode = 200; Headers = @{ 'Cache-Control' = 'no-cache, no-store' } }
    switch ($Uri.AbsolutePath) {
        '/FareQuote' {
            Set-Variable -Scope 1 -Name $SessionVariable -Value 'fixture-cookie'
            $response.Content = '<input name="__RequestVerificationToken" type="hidden" value="fixture-token">'
            if ($fault -eq 'token') { $response.Content = '' }
        }
        { $_ -in '/FareMatrix/EJeep', '/FareMatrix/Traditional' } {
            $vehicle, $base, $reduced = if ($_ -eq '/FareMatrix/EJeep') {
                'Modern', '24.25', '19.25'
            } else { 'Traditional', '20.00', '16.00' }
            $response.Content = @"
<span class="matrix-badge">FareLang</span><summary>$vehicle Jeepney</summary>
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
            $price, $rate, $off, $total = switch ($key) {
                'Modern Regular'      { '24.25', '0',  '0.00', '24.25' }
                'Modern Student'      { '24.25', '20', '5.00', '19.25' }
                'Traditional Regular' { '20.00', '0',  '0.00', '20.00' }
                'Traditional Student' { '20.00', '20', '4.00', '16.00' }
                default { throw 'Wrong quote request.' }
            }
            $response.Content = @"
<section class="quote-result" aria-labelledby="breakdown-title">
<h2>Fare breakdown</h2><p id="fare-result">$($Body.Type) jeepney &middot; $($Body.PassengerType) &middot; 7 km</p>
<table><tr><th>Regular fare</th><td>&#8369;$price</td></tr>
<tr><th>Discount ($rate%)</th><td>&#8369;$off</td></tr>
<tr><th>Final fare</th><td><strong>&#8369;$total</strong></td></tr></table>
<p>Estimated</p><small>Matrix version 1 &middot; Effective September 28, 2026</small>
<a>View fare matrix</a></section>
"@
            switch ($fault) {
                'cache'    { $response.Headers['Cache-Control'] = 'public' }
                'redirect' { $response.StatusCode = 302 }
                'demo'     { $response.Content = $response.Content.Replace('<h2>', '<strong>Demo fares only</strong><h2>') }
                'date'     { $response.Content = $response.Content.Replace('September 28', 'September 29') }
                'version'  { $response.Content = $response.Content.Replace('version 1', 'version 2') }
                'discount' { $response.Content = $response.Content.Replace('20%', '10%') }
                'fare'     { $response.Content = $response.Content.Replace('19.25', '19.50') }
                'vehicle'  { $response.Content = $response.Content.Replace('Modern', 'Traditional') }
            }
        }
        default { throw 'Unexpected path.' }
    }
    $response
}

foreach ($fault in 'none','token','matrix','cache','redirect','demo','date','version','discount','fare','vehicle') {
    $requests = [Collections.Generic.List[string]]::new()
    try { $output = & "$PSScriptRoot/Check-121Quotes.ps1" }
    catch {
        if ($fault -eq 'none' -or $_.Exception.Message -notmatch '^(Missing quote form token|Expected an uncached|Unexpected (Modern|Traditional))') { throw }
        continue
    }
    if ($fault -ne 'none') { throw "Accepted fault $fault." }
    if ($output[-1] -notlike 'PASS *' -or ($requests -join ',') -ne 'Modern Regular,Modern Student,Traditional Regular,Traditional Student') {
        throw 'Did not check all four quotes.'
    }
}
'PASS for the offline v1 replay and ten rejected faults.'
