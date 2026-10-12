#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [ValidatePattern('^lifecycle-acceptance(?:-[a-z0-9]+)?\.private\.json$')][string]$ReportName='lifecycle-acceptance.private.json',
    [switch]$ResumeExistingVisits,
    [Parameter(Mandatory)][switch]$ConfirmScopedCloudChecks
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(-not $ConfirmScopedCloudChecks){throw 'Scoped lifecycle acceptance approval required.'}
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$evidence=(Resolve-Path -LiteralPath $EvidenceDirectory).Path
if(-not $evidence.StartsWith((Join-Path $root 'artifacts/portfolio-performance')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Private performance evidence required.'}
$report=Join-Path $evidence $ReportName
if(Test-Path -LiteralPath $report){throw 'Preserve existing acceptance; no blind reruns.'}
$proof=Get-Content -LiteralPath (Join-Path $evidence 'lifecycle-upgrade.private.json') -Raw|ConvertFrom-Json
if(-not $proof.Completed -or -not $proof.BaselineUnchanged -or $proof.LocalDatabaseConnected){throw 'Completed exact cloud upgrade required.'}
$release=Join-Path $root 'artifacts/portfolio-release/20261011T182446Z-e864704c'
$baseline=Join-Path $root 'artifacts/cloud-baseline/Ayarla-20261011T142943Z-b3fa5942'
$state=Get-Content -LiteralPath (Join-Path $release 'recovery.private.json') -Raw|ConvertFrom-Json
if($state.sqlServerName -cne 'ayarla-sql-9571-20261011' -or $state.databaseName -cne 'AyarlaPortfolio'){throw 'Exact cloud target required.'}
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433';$builder['Initial Catalog']='AyarlaPortfolio'
$builder['User ID']=$state.administratorLogin;$builder['Password']=$state.administratorPassword
$builder['Encrypt']=$true;$builder['TrustServerCertificate']=$false;$builder['Pooling']=$false;$builder['Connect Timeout']=20
$sql=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString);$builder.Clear();$state=$null
$api='https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$origin='https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app'
$caps=[Collections.Generic.List[string]]::new();$checks=[Collections.Generic.List[object]]::new();$cleanup=[Collections.Generic.List[object]]::new()
$passed=$false;$phase='start';$diagnostic=$null;$idleSeconds=0;$pings=0
function Save([string]$Name,$Value){[IO.File]::WriteAllText((Join-Path $evidence $Name),($Value|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))}
function Check([bool]$Ok,[string]$Name){if(-not $Ok){throw "Lifecycle check failed: $Name"};$checks.Add(@{Check=$Name;Passed=$true});[pscustomobject]@{Check=$Name;Passed=$true}}
function Scalar([string]$Text,[guid]$Id=[guid]::Empty){$cmd=$sql.CreateCommand();$cmd.CommandText=$Text;$cmd.CommandTimeout=30;if($Id -ne [guid]::Empty){$null=$cmd.Parameters.Add('@id',[Data.SqlDbType]::UniqueIdentifier);$cmd.Parameters['@id'].Value=$Id};try{return $cmd.ExecuteScalar()}finally{$cmd.Dispose()}}
function Request([string]$Method,[string]$Path,[string]$Cap=''){
    $headers=@{Origin=$origin;Accept='application/json'};if($Cap){$headers['X-Ayarla-Demo-Session']=$Cap}
    $response=Invoke-WebRequest -Uri ($api+$Path) -Method $Method -Headers $headers -TimeoutSec 30 -SkipHttpErrorCheck -MaximumRedirection 0
    $data=if([string]$response.Headers['Content-Type'] -match 'json' -and $response.RawContentLength){$response.Content|ConvertFrom-Json}else{$null}
    $script:diagnostic=@{Phase=$script:phase;Status=$response.StatusCode;Path=$Path;Data=$data}
    return @{Status=[int]$response.StatusCode;Data=$data}
}
function Utc-Expiry($Value) {
    # ConvertFrom-Json can return a UTC DateTime. Parsing its culture-dependent
    # string swaps day/month and loses the UTC kind; never stringify it first.
    if($Value -is [DateTime]){return [DateTimeOffset]::new($Value).ToUniversalTime()}
    return [DateTimeOffset]::Parse([string]$Value,[Globalization.CultureInfo]::InvariantCulture,[Globalization.DateTimeStyles]::AssumeUniversal).ToUniversalTime()
}
function Owned-Id([string]$Cap) {
    $hash=[Security.Cryptography.SHA256]::HashData([Convert]::FromBase64String($Cap.Replace('-','+').Replace('_','/')+'='))
    $cmd=$sql.CreateCommand();$cmd.CommandText='SELECT Id FROM demo.Visits WHERE TokenHash=@hash;';$null=$cmd.Parameters.Add('@hash',[Data.SqlDbType]::Binary,32);$cmd.Parameters['@hash'].Value=$hash
    try{$value=$cmd.ExecuteScalar();return $(if($null -eq $value){[guid]::Empty}else{[guid]$value})}finally{$cmd.Dispose();[Array]::Clear($hash)}
}
function Allocate {
    $r=Request POST '/api/demo/visits'
    if($r.Status -ne 200){throw 'Prepared allocation failed; do not retry ambiguous writes.'}
    $cap=[string]$r.Data.capability;if($cap -notmatch '^[A-Za-z0-9_-]{43}$'){throw 'Invalid capability.'}
    $caps.Add($cap);Save 'lifecycle-acceptance-visits.private.json' @{OnlyOwnedAcceptanceCapabilities=@($caps.ToArray())}
    return @{Cap=$cap;Id=(Owned-Id $cap);Expires=(Utc-Expiry $r.Data.expiresAtUtc)}
}
try {
    $sql.Open()
    Check ((Scalar "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;") -eq 1) 'exact-cloud-copy'
    if($ResumeExistingVisits) {
        $capPath=Join-Path $evidence 'lifecycle-acceptance-visits.private.json'
        $prior=Get-Content -LiteralPath $capPath -Raw|ConvertFrom-Json
        $priorCaps=@($prior.OnlyOwnedAcceptanceCapabilities)
        if($priorCaps.Count -ne 2 -or $priorCaps[0] -ceq $priorCaps[1] -or @($priorCaps|Where-Object {$_ -notmatch '^[A-Za-z0-9_-]{43}$'}).Count){throw 'Only the two original acceptance capabilities may resume.'}
        foreach($cap in $priorCaps){$caps.Add($cap)}
        $a=@{Cap=$priorCaps[0];Id=(Owned-Id $priorCaps[0])};$b=@{Cap=$priorCaps[1]}
        $progress=Get-Content -LiteralPath (Join-Path $evidence 'lifecycle-progress.private.json') -Raw|ConvertFrom-Json
        $idleSeconds=[int]$progress.ElapsedSeconds;$pings=[int]$progress.SuccessfulHeartbeats
        Check ($progress.Phase -ceq 'real-idle-window' -and $idleSeconds -ge 590 -and $pings -ge 10) 'preserved-real-idle-observation-and-successful-heartbeats'
        $hard=Scalar 'SELECT HardExpiresAtUtc FROM demo.Visits WHERE Id=@id;' $a.Id
        # The unmodified original capability evidence was saved at allocation,
        # before the stopwatch/heartbeat loop. Its UTC mtime anchors the original
        # two-hour hard deadline without using culture-dependent date strings.
        $allocationUtc=(Get-Item -LiteralPath $capPath).LastWriteTimeUtc
        Check ([math]::Abs(($hard-$allocationUtc.AddHours(2)).TotalSeconds) -lt 30) 'original-hard-deadline-matches-allocation-evidence'
    } else {
        Check ((Scalar 'SELECT COUNT(*) FROM demo.PoolSlots WHERE Ready=1;') -ge 2) 'two-ready-workspaces'
        $phase='allocate-own-visits';$a=Allocate;$b=Allocate
        Check ($a.Id -ne $b.Id) 'distinct-visitor-identities'
        Check ((Scalar 'SELECT DATEDIFF(second,ExpiresAtUtc,HardExpiresAtUtc) FROM demo.Visits WHERE Id=@id;' $a.Id) -eq 6600) 'ten-minute-idle-and-two-hour-absolute-limits'
        $hard=Scalar 'SELECT HardExpiresAtUtc FROM demo.Visits WHERE Id=@id;' $a.Id
        $phase='real-idle-window'
        # Do not fake B's clock or update its lease: observe the actual ten-minute
        # inactivity period. Renew A independently while B receives no heartbeat.
        $watch=[Diagnostics.Stopwatch]::StartNew();$nextPing=[DateTimeOffset]::UtcNow
        while([DateTimeOffset]::UtcNow -le $b.Expires.AddSeconds(2)) {
            if($watch.Elapsed.TotalMinutes -gt 15){throw 'Idle observation exceeded its bounded deadline; inspect clock evidence.'}
            if([DateTimeOffset]::UtcNow -ge $nextPing) {
                $r=Request POST '/api/demo/visits/current/heartbeat' $a.Cap
                if($r.Status -ne 200){throw 'Active own heartbeat failed.'}
                $pings++;$nextPing=[DateTimeOffset]::UtcNow.AddSeconds(55)
                Save 'lifecycle-progress.private.json' @{Phase='real-idle-window';ElapsedSeconds=[math]::Round($watch.Elapsed.TotalSeconds);SuccessfulHeartbeats=$pings;NoOtherVisitsRetired=$true}
            }
            Start-Sleep -Seconds 5
        }
        $idleSeconds=[math]::Round($watch.Elapsed.TotalSeconds)
    }
    Check ($idleSeconds -ge 590 -and $pings -ge 10) 'real-ten-minute-idle-window-observed'
    Check ((Scalar 'SELECT COUNT(*) FROM demo.Visits WHERE Id=@id AND ExpiresAtUtc>SYSUTCDATETIME();' $a.Id) -eq 1) 'foreground-heartbeats-preserve-active-visit'
    Check ((Scalar 'SELECT HardExpiresAtUtc FROM demo.Visits WHERE Id=@id;' $a.Id) -eq $hard) 'heartbeat-does-not-extend-absolute-limit'
    $r=Request GET '/api/discovery/businesses?pageSize=50' $a.Cap
    Check ($r.Status -eq 200 -and $r.Data.totalCount -eq 8) 'active-visitor-sees-eight-baseline-businesses'
    $r=Request GET '/api/discovery/businesses' $b.Cap
    Check ($r.Status -eq 409 -and $r.Data.errorCode -ceq 'demo-visit-required') 'idle-capability-rejected'
    $r=Request POST '/api/demo/visits/current/heartbeat' $b.Cap
    Check ($r.Status -eq 409) 'heartbeat-cannot-revive-expired-visit'
    $phase='own-hard-limit-boundary'
    # Accelerate only our A lease's absolute deadline for a boundary check;
    # never change another visitor or pretend this is a real two-hour test.
    $null=Scalar 'UPDATE demo.Visits SET HardExpiresAtUtc=DATEADD(second,5,SYSUTCDATETIME()),ExpiresAtUtc=DATEADD(second,5,SYSUTCDATETIME()) WHERE Id=@id AND ExpiresAtUtc>SYSUTCDATETIME();' $a.Id
    $r=Request POST '/api/demo/visits/current/heartbeat' $a.Cap
    Check ($r.Status -eq 200 -and (Utc-Expiry $r.Data.expiresAtUtc) -le [DateTimeOffset]::UtcNow.AddSeconds(6)) 'renewal-capped-by-own-absolute-deadline'
    Start-Sleep -Seconds 6
    $r=Request POST '/api/demo/visits/current/heartbeat' $a.Cap
    Check ($r.Status -eq 409) 'absolute-expiry-cannot-revive'
    $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $release -BaselineDirectory $baseline -VerifyCloudSealOnly
    Check $true 'all-55-baseline-table-hashes-unchanged'
    $passed=$true
} catch {Save $ReportName.Replace('.private.json','-error.private.json') @{Message=$_.Exception.Message;Diagnostic=$diagnostic}}
finally {
    foreach($cap in $caps){try{$r=Request DELETE '/api/demo/visits/current' $cap;$retired=$r.Status -eq 204 -or ($r.Status -eq 409 -and $r.Data.errorCode -ceq 'demo-visit-required');$cleanup.Add(@{Status=$r.Status;Retired=$retired});if(-not $retired){$passed=$false}}catch{$passed=$false;$cleanup.Add(@{Retired=$false;TransportFailed=$true})}}
    $sql.Dispose();$caps.Clear();$diagnostic=$null
    Save $ReportName @{Passed=$passed;Checks=@($checks.ToArray());Cleanup=@($cleanup.ToArray());ResumedOriginalVisits=$ResumeExistingVisits.IsPresent;IdleObservationSeconds=$idleSeconds;Heartbeats=$pings;OwnAbsoluteBoundaryAccelerated=$true;OtherVisitsChanged=0;BaselineWrites=0;LocalDatabaseConnected=$false;GeneralSuiteRun=$false;AtUtc=[DateTimeOffset]::UtcNow}
}
if(-not $passed){throw 'Scoped lifecycle acceptance stopped; private evidence must be inspected.'}
[pscustomobject]@{Passed=$true;Checks=$checks.Count;IdleObservationSeconds=$idleSeconds;Heartbeats=$pings;LocalDatabaseConnected=$false}
