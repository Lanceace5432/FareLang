# Run with Windows PowerShell 5.1 on the verified acceptance copy while v1 is current.
param(
    [ValidatePattern('\Ahttps?://(?:localhost|127\.0\.0\.1|\[::1\]):[0-9]{1,5}\z')]
    [string]$Origin = 'https://localhost:7044'
)
$ErrorActionPreference = 'Stop'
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
foreach ($case in @(
    @('Modern', 1, 'EJeep', '24.25', '19.25', 5),
    @('Traditional', 0, 'Traditional', '20.00', '16.00', 4)
)) {
    $type, $vehicleId, $path, $regular, $student, $discount = $case
    $page = Invoke-WebRequest @request -Uri "$Origin/FareMatrix/$path"
    Assert-UncachedResponse $page
    $matrix = [Net.WebUtility]::HtmlDecode($page.Content)
    $row = '<th scope="row">7</th><td>{0}{1}</td><td>{0}{2}</td>' -f $peso, $regular, $student
    if ($matrix -cnotmatch '<span class="matrix-badge">(LTFRB|App-published)</span>' -or
        !$matrix.Contains("<summary>$type Jeepney</summary>") -or
        !$matrix.Contains('<small>Matrix version 1</small>') -or
        !$matrix.Contains('datetime="2026-09-28"') -or !$matrix.Contains($row)) {
        throw "Unexpected $type v1 matrix or 7 km prices."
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
        if ($quote.fareMatrixEffectiveDate -isnot [string] -or $quote.fareMatrixEffectiveDate -cne '2026-09-28') {
            throw "Unexpected $type $passenger effective date."
        }
        $passengerId, $percent, $amount, $final = if ($passenger -eq 'Student') { 1, 20, $discount, $student } else { 0, 0, 0, $regular }
        $expected = @{
            fareMatrixVersion = 1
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
        Write-Output "$type $passenger at 7 km matched v1 ($final)."
    }
}
Write-Output 'PASS for both v1 matrices and all four quotes. Verify the SQL session independently.'
