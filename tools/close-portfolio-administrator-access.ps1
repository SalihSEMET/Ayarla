#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PrivateDirectory)

# Remove ONLY the administrator single-IP rule explicitly approved as temporary.
# Keep the 161 database-level API rules, data, secrets and ingress unchanged.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot=(Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {throw 'Private ignored release directory required.'}
foreach($name in @('cloud-acceptance','cloud-boundaries')) {
    $proof=Get-Content -LiteralPath (Join-Path $privateRoot ($name+'.private.json')) -Raw|ConvertFrom-Json
    if (-not $proof.AllChecksPassed -or -not $proof.OriginalCloudBaselineUnchanged -or $proof.LocalDatabaseConnected -or $proof.PublicReleaseEnabled) {throw 'Successful restricted cloud acceptance required before handoff.'}
}
$state=Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw|ConvertFrom-Json
if ($state.subscriptionId -cne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or $state.resourceGroupName -cne 'rg-ayarla-portfolio-20261011' -or $state.sqlServerName -cne 'ayarla-sql-9571-20261011') {throw 'Exact reviewed cloud server required.'}
$expected=Get-Content -LiteralPath (Join-Path $privateRoot 'sql-client.private.json') -Raw|ConvertFrom-Json
$env:AZURE_CONFIG_DIR=Join-Path $repoRoot 'artifacts/cloud-auth/azure'; $env:AZURE_CORE_COLLECT_TELEMETRY='no'; $env:AZ_INSTALLER='ZIP'
$azure=Join-Path $repoRoot 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
$server='https://management.azure.com/subscriptions/9571f29c-2f3a-4530-8641-0fa28a766a10/resourceGroups/rg-ayarla-portfolio-20261011/providers/Microsoft.Sql/servers/ayarla-sql-9571-20261011'
$listUrl=$server+'/firewallRules?api-version=2023-08-01'
$json=& $azure -IBm azure.cli rest --method get --url $listUrl -o json
if ($LASTEXITCODE -ne 0) {throw 'Server firewall read failed.'}
$rules=@((($json -join [Environment]::NewLine)|ConvertFrom-Json).value|Where-Object {$_.name -ceq 'portfolio-administrator'})
if ($rules.Count -ne 1 -or $rules[0].properties.startIpAddress -cne $expected.IPv4 -or $rules[0].properties.endIpAddress -cne $expected.IPv4) {throw 'Exact temporary single-IP rule differs; refusing to remove anything.'}
$null=& $azure -IBm azure.cli rest --method delete --url ($server+'/firewallRules/portfolio-administrator?api-version=2023-08-01') -o none
if ($LASTEXITCODE -ne 0) {throw 'Temporary administrator rule removal failed.'}
$json=& $azure -IBm azure.cli rest --method get --url $listUrl -o json
if ($LASTEXITCODE -ne 0) {throw 'Firewall removal verification failed.'}
$after=@((($json -join [Environment]::NewLine)|ConvertFrom-Json).value)
if (@($after|Where-Object {$_.name -ceq 'portfolio-administrator'}).Count -ne 0) {throw 'Temporary administrator rule still exists.'}
$health=Invoke-WebRequest -Uri 'https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io/health/ready' -MaximumRedirection 0 -TimeoutSec 30 -ErrorAction Stop
if ($health.StatusCode -ne 200) {throw 'API readiness after firewall cleanup could not be confirmed.'}
$proof=[ordered]@{CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');TemporaryAdministratorRuleRemoved=$true;RemainingServerRules=$after.Count;DatabaseEgressRulesChanged=0;ApiReadiness=200;LocalDatabaseConnected=$false;BaselineDataWrites=0;PublicReleaseEnabled=$false}
[IO.File]::WriteAllText((Join-Path $privateRoot 'administrator-cleanup.private.json'),($proof|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
[pscustomobject]$proof
$state=$null; $expected=$null
