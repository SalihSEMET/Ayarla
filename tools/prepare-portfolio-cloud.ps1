#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^rg-ayarla-portfolio-[a-z0-9-]+$')][string]$ResourceGroupName,
    [Parameter(Mandatory)][ValidatePattern('^ayarla-sql-[a-z0-9-]+$')][string]$SqlServerName,
    [Parameter(Mandatory)][ValidatePattern('^ayarlakeys[a-z0-9]+$')][string]$StorageAccountName,
    [Parameter(Mandatory)][ValidatePattern('^ayarla-env-[a-z0-9-]+$')][string]$EnvironmentName,
    [Parameter(Mandatory)][switch]$ConfirmNewCloudPreparation
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $ConfirmNewCloudPreparation) { throw 'Explicit preparation confirmation required.' }
if (-not $IsWindows) { throw 'This credential preparation tool requires Windows ACL support.' }
if ($SqlServerName.Length -gt 50 -or $StorageAccountName.Length -gt 24 -or $EnvironmentName.Length -gt 40) {
    throw 'Resource names exceed the reviewed template limits.'
}

# Generates artifacts only: no Azure command, SQL connection, import, migration,
# server start, or mutation of any existing cloud/local resource.
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not (Test-Path -LiteralPath (Join-Path $repositoryRoot 'Ayarla.slnx'))) { throw 'Repository required.' }
$artifactRoot = Join-Path $repositoryRoot 'artifacts/portfolio-release'
[IO.Directory]::CreateDirectory($artifactRoot) | Out-Null
$runName = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$privateDirectory = Join-Path $artifactRoot $runName
[IO.Directory]::CreateDirectory($privateDirectory) | Out-Null
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$acl = [Security.AccessControl.DirectorySecurity]::new()
$acl.SetOwner($identity.User)
$acl.SetAccessRuleProtection($true, $false)
foreach ($sid in @($identity.User, [Security.Principal.SecurityIdentifier]::new('S-1-5-18'), [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'))) {
    $rule = [Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow')
    $acl.AddAccessRule($rule)
}
Set-Acl -LiteralPath $privateDirectory -AclObject $acl

function New-RandomValue([int]$ByteCount) {
    return [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes($ByteCount)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}
function Save-NewJson([string]$FileName, [object]$Value) {
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($Value | ConvertTo-Json -Depth 20))
    $stream = [IO.File]::Open((Join-Path $privateDirectory $FileName), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($bytes) } finally { $stream.Dispose() }
}

$administratorPassword = 'Aa9!' + (New-RandomValue 32)
$runtimePassword = 'Aa9!' + (New-RandomValue 32)
$certificatePassword = New-RandomValue 32
$rsa = [Security.Cryptography.RSA]::Create(3072)
$certificate = $null
try {
    $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=Ayarla Portfolio Data Protection', $rsa, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($false, $false, 0, $true))
    $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509KeyUsageExtension]::new([Security.Cryptography.X509Certificates.X509KeyUsageFlags]::KeyEncipherment, $true))
    $certificate = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-5), [DateTimeOffset]::UtcNow.AddYears(2))
    $pfx = $certificate.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pkcs12, $certificatePassword)
    $stream = [IO.File]::Open((Join-Path $privateDirectory 'data-protection.private.pfx'), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($pfx) } finally { $stream.Dispose() }

    Save-NewJson 'foundation.parameters.private.json' @{
        '$schema' = 'https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#'
        contentVersion = '1.0.0.0'
        parameters = @{
            location = @{ value = 'swedencentral' }
            environmentName = @{ value = $EnvironmentName }
            sqlServerName = @{ value = $SqlServerName }
            storageAccountName = @{ value = $StorageAccountName }
            sqlAdministratorLogin = @{ value = 'ayarla_portfolio_admin' }
            sqlAdministratorPassword = @{ value = $administratorPassword }
            approvedSqlClientIPv4Addresses = @{ value = @() }
        }
    }
    Save-NewJson 'recovery.private.json' @{
        subscriptionId = '9571f29c-2f3a-4530-8641-0fa28a766a10'
        location = 'swedencentral'
        resourceGroupName = $ResourceGroupName
        sqlServerName = $SqlServerName
        databaseName = 'AyarlaPortfolio'
        environmentName = $EnvironmentName
        storageAccountName = $StorageAccountName
        administratorLogin = 'ayarla_portfolio_admin'
        administratorPassword = $administratorPassword
        # Database users and roles share a namespace. Keep the user distinct
        # from the reviewed ayarla_demo_runtime role.
        runtimeLogin = 'ayarla_demo_api'
        runtimePassword = $runtimePassword
        jwtSigningKey = New-RandomValue 64
        qrSigningKey = New-RandomValue 64
        dataProtectionPfxBase64 = [Convert]::ToBase64String($pfx)
        dataProtectionPfxPassword = $certificatePassword
        dataProtectionCertificateThumbprint = $certificate.Thumbprint
        generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    }
} finally {
    if ($null -ne $certificate) { $certificate.Dispose() }
    $rsa.Dispose()
    $identity.Dispose()
}

# Only paths and public resource coordinates are emitted. Never print secrets.
[pscustomobject]@{
    PrivateDirectory = $privateDirectory
    ResourceGroupName = $ResourceGroupName
    Location = 'swedencentral'
    PreparedOnly = $true
    CloudResourceCreated = $false
    DatabaseConnected = $false
}
