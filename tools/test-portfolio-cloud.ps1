#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][string]$BaselineDirectory,
    [Parameter(Mandatory)][switch]$ConfirmCloudAcceptance
)
# ONLY the explicitly approved restricted cloud acceptance story. Never starts
# a local server or connects to local SQL. Fixture credentials, capabilities,
# mailbox contents and JWTs stay in memory/private diagnostics, never stdout.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $ConfirmCloudAcceptance) { throw 'Cloud acceptance approval required.' }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot = (Resolve-Path -LiteralPath $PrivateDirectory).Path
$baselineRoot = (Resolve-Path -LiteralPath $BaselineDirectory).Path
foreach ($entry in @(@($privateRoot,'artifacts/portfolio-release'),@($baselineRoot,'artifacts/cloud-baseline'))) {
    if (-not $entry[0].StartsWith((Join-Path $repoRoot $entry[1])+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Private ignored artifact directories required.' }
}
$apiOrigin = 'https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$clientOrigin = 'https://ayarla-portfolio-demo-e1v9ayquk-salihs-projects-9f34cfc7.vercel.app'
$params = Get-Content -LiteralPath (Join-Path $privateRoot 'api.parameters.private.json') -Raw | ConvertFrom-Json
if ($params.parameters.publishPublic.value -or $params.parameters.appName.value -cne 'ayarla-api-20261011' -or $params.parameters.clientOrigin.value -cne $clientOrigin) { throw 'Reviewed restricted deployment required.' }
$params=$null
$fixture = Get-Content -LiteralPath (Join-Path $baselineRoot 'demo-dataset.json') -Raw | ConvertFrom-Json
$accounts = Get-Content -LiteralPath (Join-Path $baselineRoot 'demo-accounts.md') -Raw
$passwordMatch = [regex]::Match($accounts,'(?m)parola:\s*`([^`]+)`')
if (-not $passwordMatch.Success -or @($fixture.businesses).Count -ne 8) { throw 'Preserved 8-business fixture required.' }
$password=$passwordMatch.Groups[1].Value
$customers=@($accounts -split '\r?\n' | Where-Object {$_ -match '^\|\s*Müşteri\s*\|' -and $_ -match '@'} | ForEach-Object {($_ -split '\|')[4].Trim()})
if ($customers.Count -lt 1 -or @($customers | Where-Object {$_ -notmatch '@[^@]+\.test$'}).Count) { throw 'Fictional customer fixture required.' }
$owner=$fixture.businesses[0]
if ($owner.ownerEmail -notmatch '@[^@]+\.test$') { throw 'Fictional owner fixture required.' }
$checks=[Collections.Generic.List[object]]::new()
$visits=[Collections.Generic.List[string]]::new()
$phase='preflight'; $lastResponse=$null; $success=$false
function Assert-Story([bool]$Condition,[string]$Name) {
    if (-not $Condition) { throw "Cloud acceptance failed: $Name." }
    $checks.Add([pscustomobject]@{Check=$Name;Passed=$true})
    Write-Output ([pscustomobject]@{Check=$Name;Passed=$true})
}
function Request([string]$Method,[string]$Path,[string]$Capability='', [string]$Jwt='', $Body=$null, [hashtable]$ExtraHeaders=@{}) {
    if (-not $Path.StartsWith('/') -or $Path.Contains('://')) { throw 'Exact API origin only.' }
    $headers=@{Accept='application/json';Origin=$clientOrigin}
    if ($Capability) { $headers['X-Ayarla-Demo-Session']=$Capability }
    if ($Jwt) { $headers.Authorization='Bearer '+$Jwt }
    foreach ($key in $ExtraHeaders.Keys) { $headers[$key]=$ExtraHeaders[$key] }
    $arguments=@{Uri=$apiOrigin+$Path;Method=$Method;Headers=$headers;TimeoutSec=150;MaximumRedirection=0;SkipHttpErrorCheck=$true;ErrorAction='Stop'}
    if ($null -ne $Body) { $arguments.Body=ConvertTo-Json -InputObject $Body -Depth 12 -Compress; $arguments.ContentType='application/json' }
    $r=Invoke-WebRequest @arguments
    $data=$null
    if ([string]$r.Headers['Content-Type'] -match 'json' -and $r.RawContentLength -gt 0) { $data=$r.Content|ConvertFrom-Json }
    # Retain bounded non-JSON gateway diagnostics privately too. Never stdout.
    $rawDiagnostic=if ($null -eq $data -and $r.RawContentLength -gt 0) { ([string]$r.Content).Substring(0,[Math]::Min(4096,([string]$r.Content).Length)) } else { $null }
    $script:lastResponse=[pscustomobject]@{Status=[int]$r.StatusCode;Path=$Path;ContentType=[string]$r.Headers['Content-Type'];Data=$data;NonJsonDiagnostic=$rawDiagnostic}
    return [pscustomobject]@{Status=[int]$r.StatusCode;Data=$data;Headers=$r.Headers;Bytes=$r.RawContentLength}
}
function Json-Ok($Response,[string]$Name) { Assert-Story ($Response.Status -eq 200 -and $null -ne $Response.Data) $Name }
function Mailbox($Response) { return @($Response.Data | Where-Object {$null -ne $_}) }
try {
    $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $baselineRoot -VerifyCloudSealOnly
    $health=Request 'GET' '/health/ready'; Json-Ok $health 'cloud-readiness'
    $status=Request 'GET' '/api/demo/status'; Assert-Story ($status.Status -eq 200 -and $status.Data.enabled) 'api-demo-mode'
    $missing=Request 'GET' '/api/discovery/businesses'; Assert-Story ($missing.Status -eq 409) 'missing-capability-fails-closed'
    $cors=Request 'OPTIONS' '/api/demo/visits' '' '' $null @{'Access-Control-Request-Method'='POST'}
    Assert-Story ($cors.Status -eq 204 -and [string]$cors.Headers['Access-Control-Allow-Origin'] -ceq $clientOrigin) 'exact-frontend-cors'
    $badCors=Request 'OPTIONS' '/api/demo/visits' '' '' $null @{Origin='https://untrusted.invalid';'Access-Control-Request-Method'='POST'}
    Assert-Story (-not $badCors.Headers.ContainsKey('Access-Control-Allow-Origin')) 'unapproved-origin-not-allowed'

    $phase='two-visitor-allocation'
    $allocationA=Request 'POST' '/api/demo/visits'; Json-Ok $allocationA 'visitor-a-allocation'
    $a=$allocationA.Data.capability; $visits.Add($a)
    $allocationB=Request 'POST' '/api/demo/visits'; Json-Ok $allocationB 'visitor-b-allocation'
    $b=$allocationB.Data.capability; $visits.Add($b)
    Assert-Story ($a -cne $b -and $a.Length -eq 43 -and $b.Length -eq 43) 'distinct-visitor-capabilities'
    $catalogA=Request 'GET' '/api/discovery/businesses?pageSize=50' $a
    $catalogB=Request 'GET' '/api/discovery/businesses?pageSize=50' $b
    Assert-Story ($catalogA.Status -eq 200 -and $catalogB.Status -eq 200 -and $catalogA.Data.totalCount -eq 8 -and $catalogB.Data.totalCount -eq 8) 'both-visitors-see-eight-baseline-businesses'
    $filter=Request 'GET' '/api/discovery/businesses?city=Giresun&pageSize=50' $a
    Assert-Story ($filter.Status -eq 200 -and $filter.Data.totalCount -eq 5) 'preserved-five-giresun-businesses'
    $v1=Request 'GET' '/api/v1/discovery/businesses?pageSize=50' $a
    Assert-Story ($v1.Status -eq 200 -and $v1.Data.totalCount -eq 8) 'versioned-route-workspace'

    $phase='same-owner-auth-and-mutation'
    $loginBody=@{email=$owner.ownerEmail;password=$password;tenantId=$owner.tenantId}
    $loginA=Request 'POST' '/api/auth/login' $a '' $loginBody; Json-Ok $loginA 'same-owner-login-a'; $jwtA=$loginA.Data.accessToken
    $loginB=Request 'POST' '/api/auth/login' $b '' $loginBody; Json-Ok $loginB 'same-owner-login-b'; $jwtB=$loginB.Data.accessToken
    $cross=Request 'GET' '/api/business/profile' $b $jwtA
    Assert-Story ($cross.Status -eq 401) 'cross-visitor-jwt-rejected'
    $tenant=Request 'POST' '/api/auth/select-tenant' $a $jwtA @{tenantId=$owner.tenantId}
    Assert-Story ($tenant.Status -eq 200 -and $tenant.Data.tenantId -eq $owner.tenantId) 'tenant-selection-stays-in-visit'
    $jwtA=$tenant.Data.accessToken
    $dashboard=Request 'GET' '/api/dashboard/appointments' $a $jwtA
    Assert-Story ($dashboard.Status -eq 200) 'owner-dashboard-has-tenant-context'
    $profileA=Request 'GET' '/api/marketplace/profile' $a $jwtA; Json-Ok $profileA 'owner-marketplace-profile-a'
    $profileB=Request 'GET' '/api/marketplace/profile' $b $jwtB; Json-Ok $profileB 'owner-marketplace-profile-b'
    $originalDescription=$profileB.Data.description
    $marker='Restricted cloud acceptance '+[Guid]::NewGuid().ToString('N')
    $profile=$profileA.Data
    $update=Request 'PUT' '/api/marketplace/profile' $a $jwtA @{
        categoryId=$profile.categoryId; description=$marker; phone=$profile.phone;websiteUrl=$profile.websiteUrl;instagramUrl=$profile.instagramUrl;amenities=@($profile.amenities)
    }
    Assert-Story ($update.Status -eq 204) 'visitor-a-profile-update'
    $detailPath='/api/discovery/businesses/'+$owner.businessId
    $detailA=Request 'GET' $detailPath $a; $detailB=Request 'GET' $detailPath $b
    Assert-Story ($detailA.Status -eq 200 -and $detailA.Data.description -ceq $marker -and $detailB.Status -eq 200 -and $detailB.Data.description -ceq $originalDescription) 'profile-mutation-isolated'
    Assert-Story (@($detailB.Data.employees).Count -eq 4 -and @($detailB.Data.media).Count -ge 7 -and $null -ne $detailB.Data.logoUrl) 'preserved-staff-logo-and-gallery-metadata'
    $gallery=@($profile.media|Where-Object {$_.kind -ieq 'gallery'})
    if ($gallery.Count -lt 1) { throw 'Baseline gallery required.' }
    $mediaPath='/api/marketplace/media/'+$gallery[0].id
    $bytesBefore=Request 'GET' $mediaPath $b
    Assert-Story ($bytesBefore.Status -eq 200 -and $bytesBefore.Bytes -gt 1000) 'baseline-media-readable-through-visit'
    $delete=Request 'DELETE' $mediaPath $a $jwtA
    Assert-Story ($delete.Status -eq 204) 'visitor-a-media-removal'
    $removedA=Request 'GET' $mediaPath $a; $preservedB=Request 'GET' $mediaPath $b
    Assert-Story ($removedA.Status -eq 404 -and $preservedB.Status -eq 200 -and $preservedB.Bytes -eq $bytesBefore.Bytes) 'media-removal-isolated'

    $phase='same-customer-crud-and-mailbox'
    $customerBody=@{email=$customers[0];password=$password}
    $customerA=Request 'POST' '/api/auth/login' $a '' $customerBody; Json-Ok $customerA 'same-customer-login-a'
    $customerB=Request 'POST' '/api/auth/login' $b '' $customerBody; Json-Ok $customerB 'same-customer-login-b'
    $libraryB=Request 'GET' '/api/marketplace/library' $b $customerB.Data.accessToken; Json-Ok $libraryB 'customer-library-b'
    $name='Isolated acceptance '+[Guid]::NewGuid().ToString('N')
    $saved=Request 'POST' '/api/marketplace/searches' $a $customerA.Data.accessToken @{name=$name;filters=@{city='Giresun';page=1;pageSize=20}}
    Assert-Story ($saved.Status -eq 200 -and $saved.Data.id) 'visitor-a-search-created'
    $libraryA=Request 'GET' '/api/marketplace/library' $a $customerA.Data.accessToken
    $libraryB=Request 'GET' '/api/marketplace/library' $b $customerB.Data.accessToken
    Assert-Story (@($libraryA.Data.searches|Where-Object {$_.id -eq $saved.Data.id}).Count -eq 1 -and @($libraryB.Data.searches|Where-Object {$_.id -eq $saved.Data.id}).Count -eq 0) 'customer-data-isolated'
    $deleteSearch=Request 'DELETE' ('/api/marketplace/searches/'+$saved.Data.id) $a $customerA.Data.accessToken
    Assert-Story ($deleteSearch.Status -eq 204) 'visitor-a-search-deleted'
    $forgot=Request 'POST' '/api/account-security/forgot-password' $a '' @{email=$owner.ownerEmail}
    Json-Ok $forgot 'visit-a-password-reset-request'
    $challenge=$forgot.Data.challengeId
    $mailA=Request 'GET' '/api/demo/mailbox' $a; $mailB=Request 'GET' '/api/demo/mailbox' $b
    $messagesA=@(Mailbox $mailA); $messagesB=@(Mailbox $mailB)
    Assert-Story ($mailA.Status -eq 200 -and $messagesA.Count -ge 1 -and $mailB.Status -eq 200 -and $messagesB.Count -eq 0) 'private-mailbox-isolated'
    $resetMail=@($messagesA|Where-Object {$_.message.recipient -ieq $owner.ownerEmail})
    $codeMatch=[regex]::Match($resetMail[-1].message.body,'(?<!\d)\d{6}(?!\d)')
    if (-not $codeMatch.Success) { throw 'Private reset code missing.' }
    $code=$codeMatch.Value

    $phase='approved-cloud-restart'
    $env:AZURE_CONFIG_DIR=Join-Path $repoRoot 'artifacts/cloud-auth/azure'; $env:AZURE_CORE_COLLECT_TELEMETRY='no'; $env:AZ_INSTALLER='ZIP'
    $azure=Join-Path $repoRoot 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
    $arm='https://management.azure.com/subscriptions/9571f29c-2f3a-4530-8641-0fa28a766a10/resourceGroups/rg-ayarla-portfolio-20261011/providers/Microsoft.App/containerApps/ayarla-api-20261011'
    $revision=(& $azure -IBm azure.cli rest --method get --url ($arm+'?api-version=2025-01-01') --query properties.latestReadyRevisionName -o tsv)
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^ayarla-api-20261011--[a-z0-9]+$') { throw 'Exact ready cloud revision required.' }
    $replicaUrl=$arm+'/revisions/'+$revision+'/replicas?api-version=2025-01-01'
    $replicasBefore=@(& $azure -IBm azure.cli rest --method get --url $replicaUrl --query 'value[].name' -o tsv)
    if ($LASTEXITCODE -ne 0 -or $replicasBefore.Count -ne 1) { throw 'Exactly one cloud replica required before restart.' }
    $null=& $azure -IBm azure.cli rest --method post --url ($arm+'/revisions/'+$revision+'/restart?api-version=2025-01-01') -o none
    if ($LASTEXITCODE -ne 0) { throw 'Approved cloud restart failed.' }
    Start-Sleep -Seconds 10
    $after=Request 'GET' '/health/ready'
    if ($after.Status -eq 503) { $after=Request 'GET' '/health/ready' }
    Assert-Story ($after.Status -eq 200) 'cloud-ready-after-restart'
    $replicasAfter=@(& $azure -IBm azure.cli rest --method get --url $replicaUrl --query 'value[].name' -o tsv)
    Assert-Story ($LASTEXITCODE -eq 0 -and $replicasAfter.Count -eq 1 -and $replicasAfter[0] -cne $replicasBefore[0]) 'cloud-replica-really-replaced'
    $detailA=Request 'GET' $detailPath $a; $detailB=Request 'GET' $detailPath $b
    Assert-Story ($detailA.Status -eq 200 -and $detailA.Data.description -ceq $marker -and $detailB.Status -eq 200 -and $detailB.Data.description -ceq $originalDescription) 'visit-state-survives-restart'
    $mailAfter=Request 'GET' '/api/demo/mailbox' $a
    Assert-Story ($mailAfter.Status -eq 200 -and @(Mailbox $mailAfter).Count -eq $messagesA.Count) 'encrypted-mailbox-decrypts-after-restart'
    $phase='password-reset-capability-and-credential-isolation'
    $verifyBody=@{challengeId=$challenge;code=$code}
    $crossCode=Request 'POST' '/api/account-security/verify-password-reset-code' $b '' $verifyBody
    Assert-Story ($crossCode.Status -ge 400 -and $crossCode.Status -lt 500 -and $crossCode.Status -ne 429) 'cross-visitor-reset-challenge-rejected'
    $verify=Request 'POST' '/api/account-security/verify-password-reset-code' $a '' $verifyBody; Json-Ok $verify 'original-reset-challenge-valid-after-restart'
    $newPassword='Aa9!'+[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $reset=Request 'POST' '/api/account-security/reset-password' $a '' @{token=$verify.Data.token;newPassword=$newPassword}
    Assert-Story ($reset.Status -eq 204) 'visit-a-password-reset-consumed'
    $newLogin=Request 'POST' '/api/auth/login' $a '' @{email=$owner.ownerEmail;password=$newPassword;tenantId=$owner.tenantId}
    Assert-Story ($newLogin.Status -eq 200) 'visit-a-new-password-valid'
    $oldLoginB=Request 'POST' '/api/auth/login' $b '' $loginBody
    Assert-Story ($oldLoginB.Status -eq 200) 'visit-b-original-password-preserved'
    $success=$true
} catch {
    [IO.File]::WriteAllText((Join-Path $privateRoot 'cloud-acceptance-error.private.json'),(@{Phase=$phase;Message=$_.Exception.Message;LastResponse=$lastResponse;Checks=$checks}|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
    throw "Cloud acceptance stopped at '$phase'; private diagnostic saved. No local database access."
} finally {
    foreach ($capability in $visits) { try { $null=Request 'DELETE' '/api/demo/visits/current' $capability } catch { $success=$false } }
    try { $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $baselineRoot -VerifyCloudSealOnly }
    catch { $success=$false; throw 'Cloud baseline post-acceptance verification failed. Public release forbidden.' }
    $report=[ordered]@{CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');AllChecksPassed=$success;Checks=$checks;OriginalCloudBaselineUnchanged=$true;LocalDatabaseConnected=$false;PublicReleaseEnabled=$false}
    [IO.File]::WriteAllText((Join-Path $privateRoot 'cloud-acceptance.private.json'),($report|ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
    $password=$null; $accounts=$null; $passwordMatch=$null; $visits.Clear()
}
if (-not $success) { throw 'Acceptance or cleanup incomplete. Public release forbidden.' }
[pscustomobject]@{CloudAcceptancePassed=$true;Checks=$checks.Count;CloudBaselineUnchanged=$true;LocalDatabaseConnected=$false;PublicReleaseEnabled=$false}
