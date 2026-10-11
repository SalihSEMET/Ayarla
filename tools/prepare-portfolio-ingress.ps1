#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][ValidatePattern('^sha256:[a-f0-9]{64}$')][string]$ImageDigest
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Prepares a credential-free, IP-restricted probe's parameters only. No Azure
# resource or SQL connection is created, and existing secrets stay unchanged.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot = (Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release') + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Ignored private release directory required.'
}
$state = Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($state.subscriptionId -cne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or $state.resourceGroupName -cne 'rg-ayarla-portfolio-20261011' -or
    $state.environmentName -cne 'ayarla-env-standard-20261011' -or $state.location -cne 'swedencentral') { throw 'Reviewed standard cloud environment required.' }
$proof = Get-Content -LiteralPath (Join-Path $privateRoot 'sql-client.private.json') -Raw | ConvertFrom-Json
$ip = [Net.IPAddress]::Parse($proof.IPv4)
$bytes = $ip.GetAddressBytes()
if ($proof.Source -cne 'Azure SQL firewall error 40615' -or $ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or
    $bytes[0] -in @(0,10,127) -or ($bytes[0] -eq 192 -and $bytes[1] -eq 168) -or
    ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31) -or $bytes[0] -ge 224) { throw 'Previously approved exact public client IPv4 proof required.' }
$path = Join-Path $privateRoot 'ingress-probe.parameters.private.json'
if (Test-Path -LiteralPath $path) { throw 'Probe parameters already exist. Review before replacing.' }
$parameters = @{
    '$schema'='https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#'
    contentVersion='1.0.0.0'
    parameters=@{
        location=@{value=$state.location}; environmentName=@{value=$state.environmentName}
        appName=@{value='ayarla-api-20261011'}; image=@{value="ghcr.io/salihsemet/ayarla-api@$ImageDigest"}
        acceptanceClientIPv4Cidrs=@{value=@($ip.ToString()+'/32')}
    }
}
[IO.File]::WriteAllText($path,($parameters|ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
[pscustomobject]@{PreparedOnly=$true;ProbeAppName='ayarla-api-20261011';ImageDigest=$ImageDigest;ExactClientCidrs=1;CredentialsIncluded=$false}
