#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][ValidatePattern('^sha256:[a-f0-9]{64}$')][string]$ImageDigest
)
# Generates a NEW ignored deployment parameter file only, with existing secrets.
# No SQL connection, Azure mutation, application start or key rotation.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot = (Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release') + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Ignored private release directory required.' }
$state = Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($state.subscriptionId -cne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or $state.resourceGroupName -cne 'rg-ayarla-portfolio-20261011' -or
    $state.environmentName -cne 'ayarla-env-standard-20261011' -or $state.sqlServerName -cne 'ayarla-sql-9571-20261011' -or
    $state.databaseName -cne 'AyarlaPortfolio' -or $state.runtimeLogin -cne 'ayarla_demo_api') { throw 'Exact approved cloud runtime required.' }
$egress = Get-Content -LiteralPath (Join-Path $privateRoot 'database-egress.private.json') -Raw | ConvertFrom-Json
if (-not $egress.Completed -or @($egress.Addresses).Count -ne 161 -or $egress.Database -cne 'AyarlaPortfolio') { throw 'Completed approved database egress proof required.' }
$probeParameters = Get-Content -LiteralPath (Join-Path $privateRoot 'ingress-probe.parameters.private.json') -Raw | ConvertFrom-Json
$apiOrigin = 'https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$peers = @()
for ($i=0; $i -lt 8; $i++) {
    $probe = Invoke-RestMethod -Uri ($apiOrigin+'/health/ingress') -TimeoutSec 45
    if ($probe.mode -cne 'ingress-probe' -or $probe.family -cne 'ipv4' -or $probe.forwardedProtocol -cne 'https' -or -not $probe.keyRingMounted) { throw 'Credential-free ingress and real mounted key ring required.' }
    $peer = [Net.IPAddress]::Parse($probe.peer)
    # Actual direct socket observations only; never trust XFF or a guessed CIDR.
    if ($peer.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or -not $peer.ToString().StartsWith('100.100.',[StringComparison]::Ordinal)) { throw 'Unexpected immediate proxy peer. Review required.' }
    $peers += $peer.ToString()+'/32'
}
$peers = @($peers | Sort-Object -Unique)
if ($peers.Count -lt 1 -or $peers.Count -gt 8) { throw '1-8 verified exact gateway peers required.' }
$path = Join-Path $privateRoot 'api.parameters.private.json'
if (Test-Path -LiteralPath $path) { throw 'API parameters already exist. Review before replacing.' }
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433'
$builder['Initial Catalog']='AyarlaPortfolio'; $builder['User ID']=$state.runtimeLogin; $builder['Password']=$state.runtimePassword
$builder['Encrypt']=$true; $builder['TrustServerCertificate']=$false; $builder['Max Pool Size']=20; $builder['Connect Timeout']=15
$parameters = @{
    '$schema'='https://schema.management.azure.com/schemas/2019-04-01/deploymentParameters.json#'; contentVersion='1.0.0.0'
    parameters=@{
        location=@{value='swedencentral'}; environmentName=@{value=$state.environmentName}; appName=@{value='ayarla-api-20261011'}
        image=@{value="ghcr.io/salihsemet/ayarla-api@$ImageDigest"}; clientOrigin=@{value='https://ayarla-portfolio-demo-e1v9ayquk-salihs-projects-9f34cfc7.vercel.app'}
        trustedProxyNetworks=@{value=$peers}; acceptanceClientIPv4Cidrs=@{value=@($probeParameters.parameters.acceptanceClientIPv4Cidrs.value)}
        publishPublic=@{value=$false}; runtimeSqlConnection=@{value=$builder.ConnectionString}
        jwtSigningKey=@{value=$state.jwtSigningKey}; qrSigningKey=@{value=$state.qrSigningKey}
        dataProtectionPfxBase64=@{value=$state.dataProtectionPfxBase64}; dataProtectionPfxPassword=@{value=$state.dataProtectionPfxPassword}
    }
}
try {
    [IO.File]::WriteAllText($path,($parameters|ConvertTo-Json -Depth 9),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{PreparedOnly=$true;ExactObservedGatewayPeers=$peers.Count;ProxyCidrs=$peers;PublicIngress=$false;SqlPrincipal='ayarla_demo_api';SecretsRotated=$false}
} finally { $builder.Clear(); $state=$null; $parameters=$null }
