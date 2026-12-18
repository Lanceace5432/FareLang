# On the isolated copy, pass the test publication date only after v2 takes effect.
param(
    [ValidatePattern('\Ahttps?://(?:localhost|127\.0\.0\.1|\[::1\]):[0-9]{1,5}\z')]
    [string]$Origin = 'https://localhost:7044',
    [ValidateScript({ [datetime]::ParseExact($_, 'yyyy-MM-dd', [cultureinfo]::InvariantCulture) -gt [datetime]'2026-09-28' })]
    [string]$PublishedEffectiveDate
)
$ErrorActionPreference = 'Stop'
if ($PublishedEffectiveDate) {
    $version = 2
    $effectiveDate = $PublishedEffectiveDate
    $badgePattern = 'App-published'
    $cases = @(
        @('Modern', 1, 'EJeep', '29.00', '23.25', 5.75),
        @('Traditional', 0, 'Traditional', '24.00', '19.25', 4.75)
    )
} else {
    $version = 1
    $effectiveDate = '2026-09-28'
    $badgePattern = '(LTFRB|App-published)'
    $cases = @(
        @('Modern', 1, 'EJeep', '24.25', '19.25', 5),
        @('Traditional', 0, 'Traditional', '20.00', '16.00', 4)
    )
}
$request = @{
    Headers = @{ 'Cache-Control'='no-store, no-cache'; Pragma='no-cache' }
    MaximumRedirection = 0
    UseBasicParsing = $true
}

function Assert-UncachedResponse($response) {
    if ($response.StatusCode -ne 200 -or
        ($response.Headers['Cache-Control'] -join ',') -notmatch '(^|,)\s*no-store\s*(,|$)') {
        throw 'Expected an uncached HTTP 200 response.'
    }
}

# The live calculator supplies an anonymous antiforgery token and session cookie.
$calculator = Invoke-WebRequest @request -Uri "$Origin/Calculator" -SessionVariable session
Assert-UncachedResponse $calculator
if (!$calculator.Content.Contains('data-route-source="database"')) { throw 'Expected the database calculator.' }
if ($calculator.Content -cnotmatch 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') {
    throw 'Missing anonymous form token.'
}
$token = [Net.WebUtility]::HtmlDecode($Matches[1])
$peso = [char]0x20B1
foreach ($case in $cases) {
    $type, $vehicleId, $path, $regular, $student, $discount = $case
    $page = Invoke-WebRequest @request -Uri "$Origin/FareMatrix/$path"
    Assert-UncachedResponse $page
    $matrix = [Net.WebUtility]::HtmlDecode($page.Content)
    $row = '<th scope="row">7</th><td>{0}{1}</td><td>{0}{2}</td>' -f $peso, $regular, $student
    if ($matrix -cnotmatch ('<span class="matrix-badge">{0}</span>' -f $badgePattern) -or
        !$matrix.Contains("<summary>$type Jeepney</summary>") -or
        !$matrix.Contains("<small>Matrix version $version</small>") -or
        !$matrix.Contains(('datetime="{0}"' -f $effectiveDate)) -or !$matrix.Contains($row)) {
        throw "Unexpected $type v$version matrix or 7 km prices."
    }

    foreach ($passenger in 'Regular', 'Student') {
        $body = @{
            __RequestVerificationToken = $token
            Type = $type
            PassengerType = $passenger
            DistanceKm = '7'
        }
        $response = Invoke-WebRequest @request -Uri "$Origin/FareQuote/Calculate" -Method Post -WebSession $session -Body $body
        Assert-UncachedResponse $response
        if ($response.Headers['Content-Type'] -notmatch '^application/json(?:\s*;|$)' -or
            $response.Content -notmatch '^\s*\{') {
            throw "Unexpected $type $passenger quote format."
        }
        $quote = $response.Content | ConvertFrom-Json
        if ($quote.fareMatrixEffectiveDate -isnot [string] -or $quote.fareMatrixEffectiveDate -cne $effectiveDate) {
            throw "Unexpected $type $passenger effective date."
        }
        $passengerId, $percent, $amount, $final = if ($passenger -eq 'Student') { 1, 20, $discount, $student } else { 0, 0, 0, $regular }
        $expected = @{
            fareMatrixVersion = $version
            jeepneyType = $vehicleId
            passengerType = $passengerId
            distanceKm = 7
            regularFare = [decimal]$regular
            discountPercentage = $percent
            discountAmount = $amount
            finalFare = [decimal]$final
        }
        foreach ($field in $expected.Keys) {
            $value = $quote.$field
            # Reject omitted zero-valued fields, booleans and numeric strings.
            if (($value -isnot [int] -and $value -isnot [long] -and $value -isnot [double] -and $value -isnot [decimal]) -or
                $value -ne $expected[$field]) {
                throw "Unexpected $type $passenger quote field $field at 7 km."
            }
        }
        Write-Output "$type $passenger at 7 km matched v$version ($final)."
    }
}
Write-Output "PASS for both v$version matrices and all four quotes. Verify the SQL session independently."
