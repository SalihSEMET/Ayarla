#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Snapshot','Drain','Deploy','Inspect')][string]$Stage,
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [ValidateSet('Pool','Lifecycle')][string]$ReleaseKind='Pool',
    [ValidatePattern('^ghcr\.io/salihsemet/ayarla-api@sha256:[a-f0-9]{64}$')][string]$Image,
    [Parameter(Mandatory)][switch]$ConfirmAlwaysOnRelease
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmAlwaysOnRelease) {throw 'Explicit always-on release approval required.'}
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$evidence=(Resolve-Path -LiteralPath $EvidenceDirectory).Path
if (-not $evidence.StartsWith((Join-Path $root 'artifacts/portfolio-performance')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {throw 'Private performance evidence required.'}
$proofFile=if($ReleaseKind -eq 'Pool'){'pool-upgrade.private.json'}elseif($Stage -in @('Snapshot','Drain')){'lifecycle-before.private.json'}else{'lifecycle-upgrade.private.json'}
$pool=Get-Content -LiteralPath (Join-Path $evidence $proofFile) -Raw|ConvertFrom-Json
if (-not $pool.BaselineUnchanged -or $pool.LocalDatabaseConnected -or
    (($ReleaseKind -eq 'Pool' -or $Stage -notin @('Snapshot','Drain')) -and -not $pool.Completed)) {throw 'Cloud control-plane proof required.'}
$oldRevision=if($ReleaseKind -eq 'Pool'){'ayarla-api-20261011--0000002'}else{'ayarla-api-20261011--pool-v6'}
$oldImage=if($ReleaseKind -eq 'Pool'){'ghcr.io/salihsemet/ayarla-api@sha256:1daf0dfeb5718cf5e04f29f9181c45b128c4ae0d055b41e5ad290be042a295a2'}else{'ghcr.io/salihsemet/ayarla-api@sha256:e84a50392667e25f761f08b29ba257da6babcba12b54f31b4bb89103475be47a'}
$oldMin=if($ReleaseKind -eq 'Pool'){0}else{1}
$suffix=if($ReleaseKind -eq 'Pool'){'pool-v6'}else{'idle-v7'}
$subscription='9571f29c-2f3a-4530-8641-0fa28a766a10'; $group='rg-ayarla-portfolio-20261011'; $app='ayarla-api-20261011'
$origin='https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app'
$arm="https://management.azure.com/subscriptions/$subscription/resourceGroups/$group/providers/Microsoft.App/containerApps/$app"
$env:AZURE_CONFIG_DIR=Join-Path $root 'artifacts/cloud-auth/azure'; $env:AZURE_CORE_COLLECT_TELEMETRY='no'; $env:AZ_INSTALLER='ZIP'
$azure=Join-Path $root 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
$snapshot=Join-Path $evidence 'api-before.private.json'
function Read([string]$Url) {
    $json=& $azure -IBm azure.cli rest --method get --url $Url -o json --only-show-errors
    if ($LASTEXITCODE -ne 0) {throw 'Exact Azure resource read failed.'}
    return ($json -join "`n"|ConvertFrom-Json)
}
function Write-Azure([string[]]$Arguments) {
    $null=& $azure -IBm azure.cli @Arguments -o none --only-show-errors
    if ($LASTEXITCODE -ne 0) {throw 'Azure update stopped; do not proceed automatically.'}
}
function Save([string]$Path,$Value) {[IO.File]::WriteAllText($Path,($Value|ConvertTo-Json -Depth 35),[Text.UTF8Encoding]::new($false))}
function Assert-Shape($Resource) {
    $p=$Resource.properties; $container=$p.template.containers
    if ($Resource.name -cne $app -or $p.configuration.activeRevisionsMode -cne 'Single' -or $p.workloadProfileName -cne 'Consumption' -or
        $container.Count -ne 1 -or $container[0].name -cne 'api' -or $container[0].resources.cpu -ne 0.5 -or $container[0].resources.memory -cne '1Gi' -or
        $p.template.scale.maxReplicas -ne 1 -or $p.configuration.ingress.allowInsecure -or $p.configuration.ingress.targetPort -ne 8080 -or
        @($p.configuration.ingress.ipSecurityRestrictions).Count -ne 0) {throw 'Existing public single-instance shape differs.'}
    foreach($name in @('PortfolioHosting__ClientOrigin','Cors__AllowedOrigins__0','AccountEmail__ClientBaseUrl')) {
        $row=@($container[0].env|Where-Object name -CEQ $name)
        if ($row.Count -ne 1 -or $row[0].value -cne $origin) {throw 'Public origin mismatch.'}
    }
    foreach($item in $container[0].env) {
        if ($null -ne $item.PSObject.Properties['secretRef'] -and $item.secretRef -and
            $null -ne $item.PSObject.Properties['value'] -and -not [string]::IsNullOrEmpty([string]$item.value)) {throw 'Unexpected secret literal; snapshot refused.'}
    }
}
$resource=Read ($arm+'?api-version=2025-01-01'); Assert-Shape $resource
if ($Stage -eq 'Snapshot') {
    if (Test-Path -LiteralPath $snapshot) {throw 'Snapshot already exists; preserve rollback evidence.'}
    if ($resource.properties.latestReadyRevisionName -cne $oldRevision -or $resource.properties.template.scale.minReplicas -ne $oldMin -or
        $resource.properties.template.containers[0].image -cne $oldImage) {throw 'Reviewed original release required.'}
    Save $snapshot @{Template=$resource.properties.template;Revision=$resource.properties.latestReadyRevisionName;ResourceId=$resource.id;SecretValuesIncluded=$false}
    [pscustomobject]@{SnapshotSaved=$true;SecretValuesIncluded=$false}; return
}
$before=Get-Content -LiteralPath $snapshot -Raw|ConvertFrom-Json
if ($before.ResourceId -ine ($arm -replace '^https://management.azure.com','')) {throw 'Snapshot target mismatch.'}
if ($Stage -eq 'Drain') {
    if ($resource.properties.latestReadyRevisionName -cne $before.Revision) {throw 'Original revision changed.'}
    Write-Azure @('containerapp','revision','deactivate','--subscription',$subscription,'--resource-group',$group,'--name',$app,'--revision',$before.Revision)
    [pscustomobject]@{OldRevisionDeactivationRequested=$true}; return
}
$old=Read ($arm+'/revisions/'+$before.Revision+'?api-version=2025-01-01')
$replicas=Read ($arm+'/revisions/'+$before.Revision+'/replicas?api-version=2025-01-01')
if ($old.properties.active -or @($replicas.value).Count -ne 0) {throw 'Old revision must be inactive with zero replicas.'}
if ($Stage -eq 'Deploy') {
    if (-not $Image -or $resource.properties.template.containers[0].image -cne $before.Template.containers[0].image -or $resource.properties.template.scale.minReplicas -ne $oldMin) {throw 'Exact original configuration and reviewed digest required.'}
    Write-Azure @('containerapp','update','--subscription',$subscription,'--resource-group',$group,'--name',$app,'--image',$Image,'--min-replicas','1','--max-replicas','1','--revision-suffix',$suffix)
    [pscustomobject]@{UpdateRequested=$true;MinReplicas=1;MaxReplicas=1;OldReplicas=0}; return
}
$p=$resource.properties
if ($p.template.scale.minReplicas -ne 1 -or $p.latestReadyRevisionName -cne $p.latestRevisionName -or $p.latestReadyRevisionName -ceq $before.Revision) {throw 'New always-on revision not ready.'}
$current=@($p.template.containers[0].env|Sort-Object name|ForEach-Object { [ordered]@{name=$_.name;secretRef=if($null -ne $_.PSObject.Properties['secretRef']){$_.secretRef}else{''};value=if($null -ne $_.PSObject.Properties['secretRef'] -and $_.secretRef){$null}else{$_.value}} })|ConvertTo-Json -Depth 6 -Compress
$expected=@($before.Template.containers[0].env|Sort-Object name|ForEach-Object { [ordered]@{name=$_.name;secretRef=if($null -ne $_.PSObject.Properties['secretRef']){$_.secretRef}else{''};value=if($null -ne $_.PSObject.Properties['secretRef'] -and $_.secretRef){$null}else{$_.value}} })|ConvertTo-Json -Depth 6 -Compress
if ($current -cne $expected -or ($p.template.volumes|ConvertTo-Json -Depth 8 -Compress) -cne ($before.Template.volumes|ConvertTo-Json -Depth 8 -Compress) -or
    ($p.template.containers[0].probes|ConvertTo-Json -Depth 12 -Compress) -cne ($before.Template.containers[0].probes|ConvertTo-Json -Depth 12 -Compress) -or
    ($p.template.containers[0].volumeMounts|ConvertTo-Json -Depth 8 -Compress) -cne ($before.Template.containers[0].volumeMounts|ConvertTo-Json -Depth 8 -Compress)) {throw 'Unrelated environment/probes/key-ring mount changed.'}
$newReplicas=Read ($arm+'/revisions/'+$p.latestReadyRevisionName+'/replicas?api-version=2025-01-01')
if (@($newReplicas.value).Count -ne 1) {throw 'Exactly one running replica required.'}
$report=@{CompletedAtUtc=[DateTimeOffset]::UtcNow;Revision=$p.latestReadyRevisionName;Image=$p.template.containers[0].image;MinReplicas=1;MaxReplicas=1;OldReplicas=0;NewReplicas=1;SecretValuesChanged=$false;BaselineDataWrites=0;LocalDatabaseConnected=$false}
Save (Join-Path $evidence 'api-after.private.json') $report
[pscustomobject]$report
