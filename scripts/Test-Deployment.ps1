#requires -Version 7
<#
.SYNOPSIS
    Checks the HTTPS deployment. Use -Credential for an authorized sign-in and sign-out.
    With -CheckAssets, compare the deployed files with this checkout's wwwroot.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][uri] $Origin,
    [PSCredential] $Credential,
    [switch] $CheckAssets
)

$ErrorActionPreference = 'Stop'
if ($Origin.Scheme -ne 'https' -or $Origin.UserInfo -or $Origin.PathAndQuery -ne '/' -or $Origin.Fragment) {
    throw 'Use the HTTPS origin alone, without credentials, path, query or fragment.'
}
$handler = [Net.Http.HttpClientHandler]::new()
$handler.AllowAutoRedirect = $false
$client = [Net.Http.HttpClient]::new($handler)
$client.BaseAddress = $Origin
$issues = [Collections.Generic.List[string]]::new()

function Test-AdminResponse([string]$Path, [int]$Status, [string]$Redirect, [hashtable]$Fields) {
    if ($null -eq $Fields) {
        $response = $client.GetAsync($Path).GetAwaiter().GetResult()
    } else {
        $pairs = [Collections.Generic.Dictionary[string,string]]::new()
        foreach ($name in $Fields.Keys) { $pairs.Add($name, $Fields[$name]) }
        $form = [Net.Http.FormUrlEncodedContent]::new($pairs)
        try { $response = $client.PostAsync($Path, $form).GetAwaiter().GetResult() }
        finally { $form.Dispose() }
    }
    try {
        if ($response.StatusCode -ne $Status) { throw "$Path expected $Status, got $([int]$response.StatusCode)." }
        if ($Redirect -and $response.Headers.Location.OriginalString -cne $Redirect) {
            throw "$Path did not return the expected relative redirect."
        }
        if (!$response.Headers.CacheControl.NoStore) { $issues.Add("$Path ($Status) missing no-store.") }
        $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    } finally { $response.Dispose() }
}

function Get-FormToken([string]$Page) {
    if ($Page -notmatch 'name="__RequestVerificationToken"[^>]*value="([^"]+)"') {
        throw 'The sign-in or sign-out form is missing its token.'
    }
    $Matches[1]
}

function Test-BrowserCookie([string]$Pattern) {
    $cookies = @($handler.CookieContainer.GetCookies($Origin) | Where-Object Name -Like $Pattern)
    if ($cookies.Count -ne 1 -or !$cookies[0].HttpOnly -or !$cookies[0].Secure) {
        $issues.Add("Expected one Secure HttpOnly $Pattern cookie.")
    }
}

function Test-ClientAssets {
    $root = (Resolve-Path "$PSScriptRoot/../FareLang/FareLang/wwwroot").Path
    $files = Get-ChildItem -LiteralPath $root -Recurse -File -Force
    $deniedMaps = 0
    $compared = 0
    $markers = 'ConnectionStrings[:_]|Admin(:|__)(Email|PasswordHash)|postgres(ql)?://|BEGIN .*PRIVATE KEY|Host=[^;]+;.*Password='
    foreach ($file in $files) {
        $path = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        if ($file.Name -match '^(appsettings.*\.json|\.env.*|secrets\.json)$|\.(pfx|key|pem|db|sqlite|dll)$') {
            throw "Unexpected backend file in wwwroot at $path."
        }
        $binary = $file.Extension -in '.ico', '.png', '.jpg', '.webp', '.woff', '.woff2'
        $local = [IO.File]::ReadAllBytes($file.FullName)
        if (!$binary) {
            $local = [Text.Encoding]::UTF8.GetString($local)
            if ($local -match $markers) { throw "Unexpected server configuration marker in local $path." }
        }
        $response = $client.GetAsync("/$path").GetAwaiter().GetResult()
        try {
            # Some hosts deny access to vendor source maps.
            if ($file.Extension -eq '.map' -and $response.StatusCode -eq 403) {
                $deniedMaps++
                continue
            }
            if ($response.StatusCode -ne 200) {
                $issues.Add("Asset $path returned $([int]$response.StatusCode).")
                continue
            }
            $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
        } finally { $response.Dispose() }
        if ($binary) {
            $same = [Linq.Enumerable]::SequenceEqual($local, $bytes)
        } else {
            $remote = [Text.Encoding]::UTF8.GetString($bytes)
            if ($remote -match $markers) { throw "Unexpected server configuration marker in $path." }
            $same = [string]::Equals($local.Replace("`r`n", "`n"), $remote.Replace("`r`n", "`n"), [StringComparison]::Ordinal)
        }
        $compared++
        if (!$same) { $issues.Add("Asset differs from this checkout at $path.") }
    }
    Write-Host "Checked $($files.Count) local files. Compared $compared responses. $deniedMaps source maps returned 403."
}

try {
    if ($CheckAssets) { Test-ClientAssets }
    $login = '/Admin/Account/Login'
    $logout = '/Admin/Account/Logout'
    $null = Test-AdminResponse /Admin 302 $login
    $loginPage = Test-AdminResponse $login 200
    $token = Get-FormToken $loginPage
    Test-BrowserCookie '.AspNetCore.Antiforgery.*'
    $null = Test-AdminResponse $login 400 -Fields @{}
    Write-Host 'Confirmed relative sign-in redirect, form token and rejection of a tokenless POST.'

    if ($Credential) {
        if ($issues.Count) { throw 'Declining sign-in because preflight checks failed.' }
        $null = Test-AdminResponse $login 302 /Admin @{
            Email = $Credential.UserName
            Password = $Credential.GetNetworkCredential().Password
            __RequestVerificationToken = $token
        }
        $account = Test-AdminResponse /Admin 200
        $signOutToken = Get-FormToken $account
        try {
            Test-BrowserCookie 'FareLang.Admin'
            $null = Test-AdminResponse /Admin/FareMatrix/Manage 200
            $null = Test-AdminResponse $logout 400 -Fields @{}
        } finally {
            $null = Test-AdminResponse $logout 302 $login @{ __RequestVerificationToken = $signOutToken }
        }
        $null = Test-AdminResponse /Admin 302 $login
        Write-Host 'Confirmed authenticated dashboard, editor, logout protection and sign-out.'
    } else { Write-Host 'Skipped authenticated checks. No credential supplied.' }
    if ($issues.Count) { throw 'Deployment checks failed.' }
    Write-Host 'All requested checks passed.'
} finally {
    $client.Dispose()
    foreach ($issue in $issues) { Write-Warning $issue }
}
