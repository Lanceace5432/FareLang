# Run with Windows PowerShell 5.1 on the verified acceptance copy while v1 is current.
$ErrorActionPreference = 'Stop'
$origin = 'https://localhost:7044'
$request = @{
    Headers = @{ 'Cache-Control'='no-store, no-cache'; Pragma='no-cache' }
    MaximumRedirection = 0
    UseBasicParsing = $true
}

function Read-FarePage($response) {
    if ($response.StatusCode -ne 200 -or
        ($response.Headers['Cache-Control'] -join ',') -notmatch '(^|,)\s*no-store\s*(,|$)') {
        throw 'Expected an uncached HTTP 200 fare page.'
    }
    [Net.WebUtility]::HtmlDecode($response.Content)
}

# Use the anonymous MVC form and its cookie. Never print the form or token.
$form = Read-FarePage (Invoke-WebRequest @request -Uri "$origin/FareQuote" -SessionVariable session)
if ($form -cnotmatch 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') {
    throw 'Missing quote form token.'
}
$token = $Matches[1]
$peso = [char]0x20B1
$dot = [char]0xB7
foreach ($case in @(
    @('Modern', 'EJeep', '24.25', '19.25', '5.00'),
    @('Traditional', 'Traditional', '20.00', '16.00', '4.00')
)) {
    $type, $path, $regular, $student, $discount = $case
    $matrix = Read-FarePage (Invoke-WebRequest @request -Uri "$origin/FareMatrix/$path")
    $row = '<th scope="row">7</th><td>{0}{1}</td><td>{0}{2}</td>' -f $peso, $regular, $student
    if (!$matrix.Contains('<span class="matrix-badge">FareLang</span>') -or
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
        $html = Read-FarePage (Invoke-WebRequest @request -Uri "$origin/FareQuote/Calculate" -Method Post -WebSession $session -Body $body)
        $sections = [regex]::Matches($html, '(?s)<section class="quote-result"[^>]*>(.*?)</section>')
        if ($sections.Count -ne 1) { throw 'Expected one quote result.' }
        $result = ($sections[0].Groups[1].Value -replace '<[^>]+>', ' ' -replace '\s+', ' ').Trim()
        $percent, $amount, $final = if ($passenger -eq 'Student') { '20', $discount, $student } else { '0', '0.00', $regular }
        $expected = "Fare breakdown $type jeepney $dot $passenger $dot 7 km Regular fare $peso$regular Discount ($percent%) $peso$amount Final fare $peso$final"
        if ($result -cnotlike "$expected * Matrix version 1 $dot Effective September 28, 2026 *") {
            throw "Unexpected $type $passenger quote, discount or matrix at 7 km."
        }
        Write-Output "$type $passenger at 7 km matched v1 ($final)."
    }
}
Write-Output 'PASS for both v1 matrices and all four quotes. Verify the SQL session independently.'
