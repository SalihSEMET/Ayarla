#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][string]$BaselineDirectory,
    [Parameter(Mandatory)][switch]$ConfirmPublicReleaseSmoke
)
# Release-specific HTTPS smoke only. No direct SQL, local servers, migrations,
# mail delivery, fixture edits or general test suite. One disposable cloud visit.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmPublicReleaseSmoke) {throw 'Public release smoke approval required.'}
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot=(Resolve-Path -LiteralPath $PrivateDirectory).Path
$baselineRoot=(Resolve-Path -LiteralPath $BaselineDirectory).Path
foreach($entry in @(@($privateRoot,'artifacts/portfolio-release'),@($baselineRoot,'artifacts/cloud-baseline'))) {
    if (-not $entry[0].StartsWith((Join-Path $repoRoot $entry[1])+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {throw 'Ignored private directories required.'}
}
$client='https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app'
$api='https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$release=Get-Content -LiteralPath (Join-Path $privateRoot 'public-api.private.json') -Raw|ConvertFrom-Json
if (-not $release.PublicIngress -or $release.PublicOrigin -cne $client -or $release.DatabaseFirewallChanges -ne 0) {throw 'Completed exact public API cutover required.'}
$reportPath=Join-Path $privateRoot 'public-smoke.private.json'
if (Test-Path -LiteralPath $reportPath) {throw 'Smoke report exists; preserve evidence rather than rerun blindly.'}
$checks=[Collections.Generic.List[object]]::new(); $capability=''; $jwt=''; $phase='anonymous-shell'; $passed=$false; $retired=$false
function Assert-Release([bool]$Condition,[string]$Name) {
    if (-not $Condition) {throw "Public release check failed: $Name."}
    $checks.Add([pscustomobject]@{Check=$Name;Passed=$true})
    [pscustomobject]@{Check=$Name;Passed=$true}
}
function Request([string]$Origin,[string]$Path,[string]$Method='GET',[hashtable]$Headers=@{},$Body=$null) {
    if ($Origin -cnotin @($api,$client) -or -not $Path.StartsWith('/') -or $Path.Contains('://')) {throw 'Exact reviewed HTTPS endpoints only.'}
    $args=@{Uri=$Origin+$Path;Method=$Method;Headers=$Headers;SkipHttpErrorCheck=$true;MaximumRedirection=0;TimeoutSec=150}
    if ($null -ne $Body) {$args.ContentType='application/json';$args.Body=$Body|ConvertTo-Json -Compress -Depth 8}
    try {$r=Invoke-WebRequest @args} catch {throw "HTTPS transport failed in $phase; no mutating request will be retried."}
    $data=$null
    if ([string]$r.Headers['Content-Type'] -match 'json' -and $r.RawContentLength -gt 0) {$data=$r.Content|ConvertFrom-Json}
    return [pscustomobject]@{Status=[int]$r.StatusCode;Headers=$r.Headers;Data=$data;Bytes=$r.RawContentLength}
}
try {
    # No WebSession, Vercel cookie, JWT or deployment bypass header.
    foreach($path in @('/','/discover','/sign-in','/customer/favorites')) {
        $r=Request $client $path
        Assert-Release ($r.Status -eq 200 -and [string]$r.Headers['Content-Type'] -match '^text/html' -and [string]$r.Headers['Cache-Control'] -match 'no-store') ('anonymous-spa:'+ $path)
    }
    $favicon=Request $client '/favicon.ico'
    Assert-Release ($favicon.Status -eq 200 -and [string]$favicon.Headers['Content-Type'] -match '^image/' -and $favicon.Bytes -gt 1000) 'anonymous-favicon'
    $ready=Request $api '/health/ready'
    Assert-Release ($ready.Status -eq 200 -and [string]$ready.Headers['Cache-Control'] -match 'no-store') 'public-api-readiness'
    $status=Request $api '/api/demo/status'
    Assert-Release ($status.Status -eq 200 -and $status.Data.enabled) 'public-isolated-demo-mode'
    $missing=Request $api '/api/discovery/businesses'
    Assert-Release ($missing.Status -eq 409) 'public-access-still-requires-visitor-capability'
    $cors=Request $api '/api/demo/visits' 'OPTIONS' @{Origin=$client;'Access-Control-Request-Method'='POST';'Access-Control-Request-Headers'='content-type,x-ayarla-demo-session'}
    Assert-Release ($cors.Status -eq 204 -and [string]$cors.Headers['Access-Control-Allow-Origin'] -ceq $client) 'stable-public-origin-cors'
    foreach($unapproved in @('https://untrusted.invalid','https://ayarla-portfolio-demo-e1v9ayquk-salihs-projects-9f34cfc7.vercel.app')) {
        $cors=Request $api '/api/demo/visits' 'OPTIONS' @{Origin=$unapproved;'Access-Control-Request-Method'='POST'}
        Assert-Release (-not $cors.Headers.ContainsKey('Access-Control-Allow-Origin')) ('unapproved-origin-rejected:'+ $unapproved)
    }
    $phase='fresh-public-visit'
    $allocation=Request $api '/api/demo/visits' 'POST' @{Origin=$client}
    Assert-Release ($allocation.Status -eq 200 -and $allocation.Data.capability -match '^[A-Za-z0-9_-]{43}$') 'public-fresh-visitor-allocation'
    $capability=$allocation.Data.capability
    $headers=@{Origin=$client;'X-Ayarla-Demo-Session'=$capability}
    $catalog=Request $api '/api/discovery/businesses?pageSize=50' 'GET' $headers
    Assert-Release ($catalog.Status -eq 200 -and $catalog.Data.totalCount -eq 8 -and @($catalog.Data.items).Count -eq 8) 'public-visitor-eight-preserved-businesses'
    $giresun=Request $api '/api/discovery/businesses?city=Giresun&pageSize=50' 'GET' $headers
    Assert-Release ($giresun.Status -eq 200 -and $giresun.Data.totalCount -eq 5) 'public-visitor-five-giresun-businesses'
    foreach($business in $catalog.Data.items) {
        $path=[string]$business.logoUrl
        if (-not $path.StartsWith('/api/marketplace/media/',[StringComparison]::Ordinal)) {throw 'Unexpected logo path.'}
        $logo=Request $api $path 'GET' $headers
        Assert-Release ($logo.Status -eq 200 -and [string]$logo.Headers['Content-Type'] -match '^image/' -and $logo.Bytes -gt 1000 -and [string]$logo.Headers['Cache-Control'] -match 'no-store') 'public-visitor-logo'
    }
    $phase='fixture-owner-login'
    $fixture=Get-Content -LiteralPath (Join-Path $baselineRoot 'demo-dataset.json') -Raw|ConvertFrom-Json
    $accounts=Get-Content -LiteralPath (Join-Path $baselineRoot 'demo-accounts.md') -Raw
    $match=[regex]::Match($accounts,'(?m)parola:\s*`([^`]+)`')
    if (-not $match.Success -or @($fixture.businesses).Count -ne 8 -or $fixture.businesses[0].ownerEmail -notmatch '@[^@]+\.test$') {throw 'Preserved fictional fixture required.'}
    $owner=$fixture.businesses[0]
    $login=Request $api '/api/auth/login' 'POST' $headers @{email=$owner.ownerEmail;password=$match.Groups[1].Value;tenantId=$owner.tenantId}
    Assert-Release ($login.Status -eq 200 -and $login.Data.tenantId -eq $owner.tenantId -and $login.Data.accessToken) 'public-fixture-owner-login'
    $jwt=$login.Data.accessToken; $headers.Authorization='Bearer '+$jwt
    $dashboard=Request $api '/api/dashboard/appointments' 'GET' $headers
    Assert-Release ($dashboard.Status -eq 200) 'public-owner-dashboard-tenant-context'
    $passed=$true
} finally {
    if ($capability) {
        try {
            $end=Request $api '/api/demo/visits/current' 'DELETE' @{'X-Ayarla-Demo-Session'=$capability;Origin=$client}
            $denied=Request $api '/api/discovery/businesses' 'GET' @{'X-Ayarla-Demo-Session'=$capability;Origin=$client}
            $retired=$end.Status -eq 204 -and $denied.Status -eq 409
            Assert-Release $retired 'temporary-public-smoke-visit-retired'
        } catch {$passed=$false; Write-Warning 'Temporary smoke visit cleanup incomplete; no other visits were changed.'}
    }
    $report=[ordered]@{CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');PublicOrigin=$client;ApiOrigin=$api;AllChecksPassed=($passed -and $retired);Phase=$phase;Checks=@($checks.ToArray());TemporaryVisitRetired=$retired;DirectDatabaseConnections=0;LocalServersStarted=$false;BaselineWritesPerformedByTool=0;GeneralTestSuiteRun=$false;NoVercelAuthOrBypassUsed=$true}
    [IO.File]::WriteAllText($reportPath,($report|ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
    $jwt=$null; $capability=$null; $accounts=$null; $match=$null; $fixture=$null
}
if (-not $report.AllChecksPassed) {throw 'Public release smoke incomplete; inspect private evidence before handoff.'}
[pscustomobject]@{PublicSmokePassed=$true;Checks=$checks.Count;TemporaryVisitRetired=$retired;DirectDatabaseConnections=0}
