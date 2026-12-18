# Run from the repo root with Windows PowerShell 5.1:
# powershell.exe -NoProfile -File .\scripts\Test-TransitScopeReport.ps1
# Synthetic CSVs and rendered reports stay in a new temporary folder. No database is used.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$generator = Join-Path $PSScriptRoot 'New-TransitScopeReport.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('FareLang120-' + [guid]::NewGuid())
$tables = Join-Path $root 'tables'
$manifest = Join-Path $root 'SHA256.csv'
$output = Join-Path $root 'report.sql'
$names = 'Routes','Trips','Stops','StopTimes'

function Get-TestManifest {
    foreach ($name in $names) {
        $file = "tables\$name.csv"
        [pscustomobject]@{ path = $file; sha256 = (Get-FileHash -LiteralPath (Join-Path $root $file)).Hash }
    }
}

function New-TestVisits([int[]]$Lengths) {
    # Gaps in sequences and revisiting a stop are both legal.
    $index = 0
    $visits = for ($i = 0; $i -lt $Lengths.Count; $i++) {
        for ($j = 1; $j -le $Lengths[$i]; $j++) {
            $stop = $stops[[Math]::Min($index, 1640) % $stops.Count].stop_id
            [pscustomobject]@{ trip_id = "t$i"; stop_sequence = 2*$j; stop_id = $stop }
            $index++
        }
    }
    $visits
}

function Get-TestReport {
    Get-TestManifest | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $manifest
    $pin = (Get-FileHash -LiteralPath $manifest).Hash
    & $generator -Package $root -ManifestSha256 $pin -OutputFile $output | Out-Null
    $sql = Get-Content -LiteralPath $output -Raw -Encoding UTF8
    Remove-Item -LiteralPath $output
    if ($sql -cnotmatch '@expected binary\(32\) = 0x([A-F0-9]{64}),' -or $sql.Contains('__EXPECTED__')) {
        throw 'Expected one rendered transit digest.'
    }
    $Matches[1]
}

function Assert-Rejected([string]$Message, [scriptblock]$Action) {
    try { & $Action | Out-Null }
    catch {
        if ($_.Exception.Message -cne $Message) { throw }
        if (Test-Path -LiteralPath $output) { throw 'Rejected input produced a report.' }
        return
    }
    throw "Missing rejection for $Message"
}

function Assert-InvalidField($Table, $Field, $Value, $Message) {
    $path = Join-Path $tables "$Table.csv"
    $rows = @(Import-Csv -LiteralPath $path -Encoding UTF8)
    $original = $rows[0].$Field
    $rows[0].$Field = $Value
    $rows | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $path
    Assert-Rejected $Message { Get-TestReport }
    $rows[0].$Field = $original
    $rows | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $path
}

function Test-LinkedId($Parent, $Child, $Field, [string]$Value, [switch]$Valid) {
    # Change every reference as well so the orphan checks cannot hide an invalid ID.
    $parentPath = Join-Path $tables "$Parent.csv"
    $childPath = Join-Path $tables "$Child.csv"
    $parents = @(Import-Csv -LiteralPath $parentPath -Encoding UTF8)
    $children = @(Import-Csv -LiteralPath $childPath -Encoding UTF8)
    $original = $parents[0].$Field
    $linked = @($children | Where-Object { $_.$Field -ceq $original })
    if (!$linked.Count) { throw 'Missing fixture references.' }
    function Write-LinkedId($Id) {
        $parents[0].$Field = $Id
        foreach ($row in $linked) { $row.$Field = $Id }
        $parents | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $parentPath
        $children | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $childPath
    }
    Write-LinkedId $Value
    if ($Valid) { Get-TestReport | Out-Null }
    else { Assert-Rejected 'Invalid transit identifier.' { Get-TestReport } }
    Write-LinkedId $original
}

New-Item -ItemType Directory -Path $root | Out-Null
try {
    New-Item -ItemType Directory -Path $tables | Out-Null
    $lengths = @(6)*21 + @(33)*36 + @(52)*5 + @(42,14,12)
    0..64 | ForEach-Object { [pscustomobject]@{ route_id="r$_" } } |
        Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath "$tables\Routes.csv"
    0..64 | ForEach-Object { [pscustomobject]@{ trip_id="t$_"; route_id="r$_" } } |
        Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath "$tables\Trips.csv"
    $stops = 0..1151 | ForEach-Object { [pscustomobject]@{ stop_id=([char]::ConvertFromUtf32(0x1F68C) + $_) } }
    $stops | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath "$tables\Stops.csv"
    $visits = New-TestVisits $lengths
    $csv = Join-Path $tables 'StopTimes.csv'
    $visits | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv

    # Computed separately for this synthetic fixture using Node crypto and binary Buffer.compare.
    $expected = '9F1D99523630E82B231D6F28CB24B389F622D093AE9D152D2C5FD346F3F1E230'
    if ((Get-TestReport) -cne $expected) { throw 'Synthetic transit digest mismatch.' }
    [array]::Reverse($visits)
    $visits | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    if ((Get-TestReport) -cne $expected) { throw 'CSV row order changed the digest.' }
    [array]::Reverse($visits)
    $visits[0].stop_id, $visits[1].stop_id = $visits[1].stop_id, $visits[0].stop_id
    $visits | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    if ((Get-TestReport) -ceq $expected) { throw 'Changed visit order did not change the digest.' }

    Assert-Rejected 'Expected the approved package manifest digest from the separate custody receipt.' {
        & $generator -Package $root -ManifestSha256 ('0'*64) -OutputFile $output
    }
    $pin = (Get-FileHash -LiteralPath $manifest).Hash
    $visits[1..1641] | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    Assert-Rejected 'Unverified table file: StopTimes' {
        & $generator -Package $root -ManifestSha256 $pin -OutputFile $output
    }
    Assert-Rejected 'Unexpected count: StopTimes' { Get-TestReport }
    $visits | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    $bus = [char]::ConvertFromUtf32(0x1F68C)
    Test-LinkedId Routes Trips route_id 'r0 '
    Test-LinkedId Routes Trips route_id '   '
    Test-LinkedId Trips StopTimes trip_id ([char]0xA0 + 't0')
    Test-LinkedId Trips StopTimes trip_id "t`t0"
    Test-LinkedId Stops StopTimes stop_id ('s' + [char]0xFEFF + '0')
    Test-LinkedId Stops StopTimes stop_id ('s' + [char]0xFFFD + '0')
    Test-LinkedId Stops StopTimes stop_id (('s' * 199) + $bus)
    Test-LinkedId Stops StopTimes stop_id (('s' * 198) + $bus) -Valid

    Assert-InvalidField Routes route_id r1 'Duplicate route.'
    Assert-InvalidField Trips route_id r1 'Expected one distinct trip per approved route.'
    Assert-InvalidField Trips trip_id t1 'Expected one distinct trip per approved route.'
    Assert-InvalidField Stops stop_id $stops[1].stop_id 'Duplicate stop.'
    Assert-InvalidField StopTimes stop_sequence '4' 'Invalid or repeated visit sequence.'
    Assert-InvalidField StopTimes stop_sequence '02' 'Invalid or repeated visit sequence.'
    Assert-InvalidField StopTimes trip_id T0 'Visit references an unknown trip or stop.'
    Assert-InvalidField StopTimes stop_id missing 'Visit references an unknown trip or stop.'
    $visits[700].stop_id = $visits[701].stop_id
    $visits | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    Assert-Rejected 'Unreferenced stop.' { Get-TestReport }

    # Replacing [6,6,33,33] by [1,13,28,36] preserves both 1,642 visits and 26,971 pairs.
    $lengths[0], $lengths[1], $lengths[21], $lengths[22] = 1,13,28,36
    New-TestVisits $lengths | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    Assert-Rejected 'Every approved trip needs at least two visits.' { Get-TestReport }
    $lengths[0], $lengths[1] = 2,12
    New-TestVisits $lengths | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath $csv
    Assert-Rejected 'Expected 26,971 forward visit pairs.' { Get-TestReport }
    'PASS: 3 transit digest checks, a 200-unit ID and 21 invalid package checks. No database was queried.'
} finally {
    foreach ($file in @($output,$manifest) + @($names | ForEach-Object { "$tables\$_.csv" })) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    if (Test-Path -LiteralPath $tables) { Remove-Item -LiteralPath $tables }
    Remove-Item -LiteralPath $root
}
