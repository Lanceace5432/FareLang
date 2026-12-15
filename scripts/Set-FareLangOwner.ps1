#requires -Version 7
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../FareLang/FareLang'
$configuration = 'OwnerSetup'

Write-Host 'FareLang local owner setup'
Write-Host 'This replaces the owner email and password in your local .NET User Secrets.'
Write-Host 'Press Ctrl+C to cancel before saving.'
dotnet build $project --configuration $configuration --verbosity quiet
if ($LASTEXITCODE -ne 0) { throw 'Could not build FareLang.' }

do {
    $email = (Read-Host 'Owner email').Trim()
} until ($email.Length -le 254 -and $email -match '^[^@\s]+@[^@\s]+$')

while ($true) {
    $password = Read-Host 'New owner password' -AsSecureString
    $confirmation = Read-Host 'Confirm password' -AsSecureString
    try {
        $value = [Net.NetworkCredential]::new('', $password).Password
        $repeat = [Net.NetworkCredential]::new('', $confirmation).Password
        if ([string]::IsNullOrWhiteSpace($value)) {
            Write-Host 'Enter a password.'
            continue
        }
        if (![string]::Equals($value, $repeat, [StringComparison]::Ordinal)) {
            Write-Host 'The passwords differ. Please try again.'
            continue
        }
        $hash = $value | dotnet "$project/bin/$configuration/net10.0/FareLang.dll" --hash-admin-password
        if ($LASTEXITCODE -ne 0 -or !$hash) { throw 'Password hashing failed.' }
        break
    } finally {
        $password.Dispose()
        $confirmation.Dispose()
        Remove-Variable value, repeat -ErrorAction SilentlyContinue
    }
}

@{ 'Admin:Email' = $email; 'Admin:PasswordHash' = $hash } |
    ConvertTo-Json -Compress | dotnet user-secrets set --project $project
if ($LASTEXITCODE -ne 0) { throw 'Saving the owner settings failed.' }
Remove-Variable hash
Write-Host 'Owner saved. Sign in at https://localhost:7044/Admin after starting the HTTPS backend.'
