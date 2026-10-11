#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][ValidateSet('Prepare','Drain','Configure','Open','Inspect')][string]$Stage,
    [Parameter(Mandatory)][switch]$ConfirmPublicRelease
)
# Exact, separately approved public release only. No SQL connections, secret
# changes, imports, migrations, seeds, local servers or automatic retries.
# Vercel promotion/protection is a separate, explicitly scoped CLI operation.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmPublicRelease) {throw 'Explicit public release approval required.'}
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot=(Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {throw 'Ignored private release directory required.'}
foreach($name in @('cloud-acceptance','cloud-boundaries')) {
    $proof=Get-Content -LiteralPath (Join-Path $privateRoot ($name+'.private.json')) -Raw|ConvertFrom-Json
    if (-not $proof.AllChecksPassed -or -not $proof.OriginalCloudBaselineUnchanged -or $proof.LocalDatabaseConnected -or $proof.PublicReleaseEnabled) {throw 'Completed restricted acceptance required.'}
}
$cleanup=Get-Content -LiteralPath (Join-Path $privateRoot 'administrator-cleanup.private.json') -Raw|ConvertFrom-Json
if (-not $cleanup.TemporaryAdministratorRuleRemoved -or $cleanup.RemainingServerRules -ne 0) {throw 'Administrator cleanup proof required.'}
$subscription='9571f29c-2f3a-4530-8641-0fa28a766a10'
$group='rg-ayarla-portfolio-20261011'; $app='ayarla-api-20261011'
$oldOrigin='https://ayarla-portfolio-demo-e1v9ayquk-salihs-projects-9f34cfc7.vercel.app'
$publicOrigin='https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app'
$image='ghcr.io/salihsemet/ayarla-api@sha256:1daf0dfeb5718cf5e04f29f9181c45b128c4ae0d055b41e5ad290be042a295a2'
$apiOrigin='https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$arm="https://management.azure.com/subscriptions/$subscription/resourceGroups/$group/providers/Microsoft.App/containerApps/$app"
$originNames=@('PortfolioHosting__ClientOrigin','Cors__AllowedOrigins__0','AccountEmail__ClientBaseUrl')
$env:AZURE_CONFIG_DIR=Join-Path $repoRoot 'artifacts/cloud-auth/azure'
$env:AZURE_CORE_COLLECT_TELEMETRY='no'; $env:AZ_INSTALLER='ZIP'
$azure=Join-Path $repoRoot 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
$snapshotPath=Join-Path $privateRoot 'public-api-before.private.json'
function Azure-Read([string]$Url) {
    $json=& $azure -IBm azure.cli rest --method get --url $Url -o json --only-show-errors
    if ($LASTEXITCODE -ne 0) {throw 'Azure scoped read failed.'}
    return ($json -join [Environment]::NewLine)|ConvertFrom-Json
}
function Azure-Write([string[]]$Arguments) {
    $null=& $azure -IBm azure.cli @Arguments -o none --only-show-errors
    if ($LASTEXITCODE -ne 0) {throw 'Azure release operation failed. Do not open the public gate.'}
}
function Environment-Shape($Items) {
    foreach($item in ($Items|Sort-Object name)) {
        $reference=$item.PSObject.Properties['secretRef']
        $literal=$item.PSObject.Properties['value']
        $ref=if ($null -ne $reference) {[string]$reference.Value} else {''}
        $value=if ($null -ne $literal) {$literal.Value} else {$null}
        if ($ref) {
            if (-not [string]::IsNullOrEmpty([string]$value)) {throw 'Unexpected literal value alongside a secret reference.'}
            $value=$null
        }
        [pscustomobject][ordered]@{name=$item.name;secretRef=$ref;value=$value}
    }
}
function Assert-Configuration($Resource,[string]$Origin) {
    $p=$Resource.properties; $c=$p.template.containers
    if ($Resource.name -cne $app -or $Resource.location -cnotin @('swedencentral','Sweden Central') -or
        $p.environmentId -cne (($arm -replace '^https://management.azure.com','') -replace '/containerApps/[^/]+$','/managedEnvironments/ayarla-env-standard-20261011') -or
        $p.configuration.activeRevisionsMode -cne 'Single' -or $p.workloadProfileName -cne 'Consumption' -or
        $c.Count -ne 1 -or $c[0].name -cne 'api' -or $c[0].image -cne $image -or
        $c[0].resources.cpu -ne 0.5 -or $c[0].resources.memory -cne '1Gi' -or
        $p.template.scale.minReplicas -ne 0 -or $p.template.scale.maxReplicas -ne 1 -or
        -not $p.configuration.ingress.external -or $p.configuration.ingress.allowInsecure -or
        $p.configuration.ingress.targetPort -ne 8080) {throw 'Reviewed API configuration differs.'}
    foreach($name in $originNames) {
        $item=@($c[0].env|Where-Object {$_.name -ceq $name})
        if ($item.Count -ne 1 -or $item[0].value -cne $Origin) {throw 'Exact CORS/client/mail-link origin required.'}
    }
    foreach($entry in @(@('PortfolioDemo__Enabled','true'),@('PortfolioHosting__Enabled','true'),@('AccountEmail__DeliveryEnabled','false'),@('AccountEmail__Provider','DevelopmentSink'))) {
        $item=@($c[0].env|Where-Object {$_.name -ceq $entry[0]})
        if ($item.Count -ne 1 -or $item[0].value -cne $entry[1]) {throw 'Isolated demo and disabled external mail required.'}
    }
    if (Test-Path -LiteralPath $snapshotPath) {
        $before=Get-Content -LiteralPath $snapshotPath -Raw|ConvertFrom-Json
        # CLI adds value:"" to unchanged secretRef entries. Compare explicit
        # semantic fields, not optional-null JSON representation differences.
        $expected=@(Environment-Shape @($before.Template.containers[0].env|Where-Object {$_.name -cnotin $originNames}))|ConvertTo-Json -Depth 8 -Compress
        $actual=@(Environment-Shape @($c[0].env|Where-Object {$_.name -cnotin $originNames}))|ConvertTo-Json -Depth 8 -Compress
        if ($expected -cne $actual -or
            ($before.Template.volumes|ConvertTo-Json -Depth 8 -Compress) -cne ($p.template.volumes|ConvertTo-Json -Depth 8 -Compress) -or
            ($before.Template.containers[0].volumeMounts|ConvertTo-Json -Depth 8 -Compress) -cne ($c[0].volumeMounts|ConvertTo-Json -Depth 8 -Compress) -or
            ($before.Template.containers[0].probes|ConvertTo-Json -Depth 12 -Compress) -cne ($c[0].probes|ConvertTo-Json -Depth 12 -Compress)) {throw 'Non-origin settings changed; release refused.'}
    }
}
function Assert-Restricted($Resource) {
    $rules=@($Resource.properties.configuration.ingress.ipSecurityRestrictions)
    if ($rules.Count -ne 1 -or $rules[0].name -cne 'acceptance-0' -or $rules[0].action -cne 'Allow' -or $rules[0].ipAddressRange -notmatch '/32$') {throw 'Existing exact tester restriction required.'}
    if (Test-Path -LiteralPath $snapshotPath) {
        $before=Get-Content -LiteralPath $snapshotPath -Raw|ConvertFrom-Json
        if ($rules[0].ipAddressRange -cne $before.Restrictions[0].ipAddressRange) {throw 'Tester restriction changed.'}
    }
}
$resource=Azure-Read ($arm+'?api-version=2025-01-01')
if ($Stage -eq 'Prepare') {
    if (Test-Path -LiteralPath $snapshotPath) {throw 'Release snapshot exists; do not overwrite rollback evidence.'}
    Assert-Configuration $resource $oldOrigin; Assert-Restricted $resource
    if ($resource.properties.provisioningState -cne 'Succeeded' -or $resource.properties.latestReadyRevisionName -cne 'ayarla-api-20261011--0000001') {throw 'Accepted ready revision required.'}
    $before=[ordered]@{CreatedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');ResourceId=$resource.id;OldRevision=$resource.properties.latestReadyRevisionName;OldOrigin=$oldOrigin;PublicOrigin=$publicOrigin;Template=$resource.properties.template;Restrictions=$resource.properties.configuration.ingress.ipSecurityRestrictions;SecretValuesIncluded=$false}
    # ARM GET contains secret references, not values. Never call listSecrets.
    [IO.File]::WriteAllText($snapshotPath,($before|ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Stage=$Stage;Prepared=$true;PublicIngress=$false;SecretValuesIncluded=$false}
    return
}
if (-not (Test-Path -LiteralPath $snapshotPath)) {throw 'Prepared release snapshot required.'}
$before=Get-Content -LiteralPath $snapshotPath -Raw|ConvertFrom-Json
# ARM resource IDs are case-insensitive (GET normalizes containerApps).
if ($before.ResourceId -ine ($arm -replace '^https://management.azure.com','') -or $before.PublicOrigin -cne $publicOrigin) {throw 'Exact release snapshot required.'}
if ($Stage -eq 'Drain') {
    Assert-Configuration $resource $oldOrigin; Assert-Restricted $resource
    Azure-Write @('containerapp','revision','deactivate','--subscription',$subscription,'--resource-group',$group,'--name',$app,'--revision',$before.OldRevision)
    [pscustomobject]@{Stage=$Stage;OldRevisionDeactivationRequested=$true;PublicIngress=$false}
    return
}
if ($Stage -eq 'Configure') {
    Assert-Configuration $resource $oldOrigin; Assert-Restricted $resource
    $revision=Azure-Read ($arm+'/revisions/'+$before.OldRevision+'?api-version=2025-01-01')
    $replicas=Azure-Read ($arm+'/revisions/'+$before.OldRevision+'/replicas?api-version=2025-01-01')
    if ($revision.properties.active -or @($replicas.value).Count -ne 0) {throw 'Wait for the old revision to become inactive with zero replicas before configuration.'}
    Azure-Write @('containerapp','update','--subscription',$subscription,'--resource-group',$group,'--name',$app,'--set-env-vars',
        ('PortfolioHosting__ClientOrigin='+$publicOrigin),('Cors__AllowedOrigins__0='+$publicOrigin),('AccountEmail__ClientBaseUrl='+$publicOrigin))
    [pscustomobject]@{Stage=$Stage;OriginUpdated=$true;OldReplicaCount=0;PublicIngress=$false;SecretValuesChanged=$false}
    return
}
Assert-Configuration $resource $publicOrigin
if ($Stage -eq 'Open') {
    Assert-Restricted $resource
    if ($resource.properties.provisioningState -cne 'Succeeded' -or
        $resource.properties.latestReadyRevisionName -ceq $before.OldRevision -or
        $resource.properties.latestReadyRevisionName -cne $resource.properties.latestRevisionName) {throw 'New public-origin revision must be ready before opening ingress.'}
    $old=Azure-Read ($arm+'/revisions/'+$before.OldRevision+'?api-version=2025-01-01')
    if ($old.properties.active) {throw 'Old revision is still active.'}
    $health=Invoke-WebRequest -Uri ($apiOrigin+'/health/ready') -TimeoutSec 45 -MaximumRedirection 0
    if ($health.StatusCode -ne 200) {throw 'Restricted readiness must pass before opening.'}
    Azure-Write @('containerapp','ingress','access-restriction','remove','--subscription',$subscription,'--resource-group',$group,'--name',$app,'--rule-name','acceptance-0')
    $resource=Azure-Read ($arm+'?api-version=2025-01-01'); Assert-Configuration $resource $publicOrigin
    if (@($resource.properties.configuration.ingress.ipSecurityRestrictions).Count -ne 0) {throw 'Public ingress change not confirmed.'}
    $result=[ordered]@{CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');PublicIngress=$true;PublicOrigin=$publicOrigin;Revision=$resource.properties.latestReadyRevisionName;Image=$image;OldRevisionInactive=$true;OldReplicaCountBeforeConfiguration=0;SecretValuesChanged=$false;DatabaseConnections=0;LocalServersStarted=$false;DatabaseFirewallChanges=0}
    [IO.File]::WriteAllText((Join-Path $privateRoot 'public-api.private.json'),($result|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    [pscustomobject]$result
    return
}
[pscustomobject]@{Stage=$Stage;Provisioning=$resource.properties.provisioningState;ReadyRevision=$resource.properties.latestReadyRevisionName;LatestRevision=$resource.properties.latestRevisionName;RestrictionCount=@($resource.properties.configuration.ingress.ipSecurityRestrictions).Count;PublicOrigin=$publicOrigin;SecretValuesChanged=$false}
