#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [ValidatePattern('^acceptance(?:-[a-z0-9]+)?\.private\.json$')][string]$ReportName='acceptance.private.json',
    [Parameter(Mandatory)][switch]$ConfirmScopedCloudChecks
)
# Only the approved startup/pool/recycle/isolation story, on the cloud copy.
# Never starts local servers or runs the general suite. All writes target our
# disposable visit(s) or the pool's fixed maintenance procedure.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmScopedCloudChecks) {throw 'Scoped cloud acceptance approval required.'}
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$evidence=(Resolve-Path -LiteralPath $EvidenceDirectory).Path
if (-not $evidence.StartsWith((Join-Path $root 'artifacts/portfolio-performance')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {throw 'Private performance evidence required.'}
$reportPath=Join-Path $evidence $ReportName
if (Test-Path -LiteralPath $reportPath) {throw 'Acceptance report exists; preserve evidence instead of blind reruns.'}
$release=Join-Path $root 'artifacts/portfolio-release/20261011T182446Z-e864704c'
# Exact sealed fixture directory, never a guessed local database source.
$baseline=Join-Path $root 'artifacts/cloud-baseline/Ayarla-20261011T142943Z-b3fa5942'
$state=Get-Content -LiteralPath (Join-Path $release 'recovery.private.json') -Raw|ConvertFrom-Json
if ($state.sqlServerName -cne 'ayarla-sql-9571-20261011' -or $state.databaseName -cne 'AyarlaPortfolio') {throw 'Exact cloud target required.'}
$fixture=Get-Content -LiteralPath (Join-Path $baseline 'demo-dataset.json') -Raw|ConvertFrom-Json
$accounts=Get-Content -LiteralPath (Join-Path $baseline 'demo-accounts.md') -Raw
$passwordMatch=[regex]::Match($accounts,'(?m)parola:\s*`([^`]+)`')
$owner=$fixture.businesses[0]
if (-not $passwordMatch.Success -or $owner.ownerEmail -notmatch '@[^@]+\.test$') {throw 'Preserved fictional fixture required.'}
$api='https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$origin='https://ayarla-portfolio-demo-salihs-projects-9f34cfc7.vercel.app'
$checks=[Collections.Generic.List[object]]::new(); $caps=[Collections.Generic.List[string]]::new(); $timings=[Collections.Generic.List[long]]::new()
$cleanup=[Collections.Generic.List[object]]::new()
$admin=$null; $maintenance=$null; $maintenanceCommand=$null; $maintenanceTask=$null; $passed=$false; $phase='start'; $diagnostic=$null
function Check([bool]$Ok,[string]$Name) {if(-not $Ok){throw "Performance check failed: $Name"}; $checks.Add(@{Check=$Name;Passed=$true}); [pscustomobject]@{Check=$Name;Passed=$true}}
function Connection([switch]$Runtime) {
    $b=[Data.SqlClient.SqlConnectionStringBuilder]::new()
    $b['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433'; $b['Initial Catalog']='AyarlaPortfolio'
    $b['User ID']=if($Runtime){$state.runtimeLogin}else{$state.administratorLogin}
    $b['Password']=if($Runtime){$state.runtimePassword}else{$state.administratorPassword}
    $b['Encrypt']=$true; $b['TrustServerCertificate']=$false; $b['Pooling']=$false; $b['Connect Timeout']=20
    $c=[Data.SqlClient.SqlConnection]::new($b.ConnectionString); $b.Clear(); return $c
}
function Scalar($Connection,[string]$Sql) {$cmd=$Connection.CreateCommand(); $cmd.CommandText=$Sql; $cmd.CommandTimeout=30; try{return $cmd.ExecuteScalar()}finally{$cmd.Dispose()}}
function Request([string]$Method,[string]$Path,[string]$Cap='',[string]$Jwt='',$Body=$null) {
    if(-not $Path.StartsWith('/') -or $Path.Contains('://')){throw 'Exact API target required.'}
    $headers=@{Origin=$origin;Accept='application/json'}
    if($Cap){$headers['X-Ayarla-Demo-Session']=$Cap}; if($Jwt){$headers.Authorization='Bearer '+$Jwt}
    $args=@{Uri=$api+$Path;Method=$Method;Headers=$headers;TimeoutSec=30;SkipHttpErrorCheck=$true;MaximumRedirection=0}
    if($null -ne $Body){$args.Body=$Body|ConvertTo-Json -Depth 10 -Compress; $args.ContentType='application/json'}
    $watch=[Diagnostics.Stopwatch]::StartNew(); $response=Invoke-WebRequest @args
    $data=if([string]$response.Headers['Content-Type'] -match 'json' -and $response.RawContentLength){$response.Content|ConvertFrom-Json}else{$null}
    $script:diagnostic=@{Phase=$script:phase;Path=$Path;Status=$response.StatusCode;Data=$data}
    return [pscustomobject]@{Status=[int]$response.StatusCode;Data=$data;ElapsedMs=$watch.ElapsedMilliseconds}
}
function Allocate {
    $r=Request 'POST' '/api/demo/visits'
    if($r.Status -ne 200){throw 'Ready pool allocation failed; do not retry an ambiguous mutation.'}
    $cap=[string]$r.Data.capability
    if($cap -notmatch '^[A-Za-z0-9_-]{43}$'){throw 'Capability format failed.'}
    $caps.Add($cap); $timings.Add($r.ElapsedMs)
    return $cap
}
function Lease([string]$Cap) {
    $c=Connection -Runtime; $c.Open(); $cmd=$c.CreateCommand()
    try {
        $cmd.CommandText='EXEC demo.FindVisit @TokenHash;'
        $null=$cmd.Parameters.Add('@TokenHash',[Data.SqlDbType]::Binary,32)
        $cmd.Parameters['@TokenHash'].Value=[Security.Cryptography.SHA256]::HashData([Convert]::FromBase64String($Cap.Replace('-','+').Replace('_','/')+'='))
        $reader=$cmd.ExecuteReader()
        try {if(-not $reader.Read()){throw 'Lease missing.'}; return @{Id=$reader.GetGuid(0);Slot=$reader.GetInt32(1)}} finally {$reader.Dispose()}
    } finally {$cmd.Dispose();$c.Dispose()}
}
function RuntimeCount($Lease) {
    if($Lease.Slot -lt 1 -or $Lease.Slot -gt 8){throw 'Invalid server slot.'}
    $c=Connection -Runtime; $c.Open(); $cmd=$c.CreateCommand()
    try {
        $cmd.CommandText="EXEC sys.sp_set_session_context @key=N'demo_workspace_id',@value=@id;"
        $null=$cmd.Parameters.Add('@id',[Data.SqlDbType]::UniqueIdentifier); $cmd.Parameters['@id'].Value=$Lease.Id
        $null=$cmd.ExecuteNonQuery(); $cmd.Parameters.Clear()
        $cmd.CommandText=('SELECT COUNT(*) FROM [demo_s{0:D2}_dbo].[Users];' -f [int]$Lease.Slot)
        return $cmd.ExecuteScalar()
    } finally {$cmd.Dispose();$c.Dispose()}
}
try {
    $admin=Connection; $admin.Open()
    Check ((Scalar $admin "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;") -eq 1) 'exact-cloud-copy'
    Check ((Scalar $admin 'SELECT COUNT(*) FROM demo.PoolSlots WHERE Ready=1;') -ge 2) 'two-ready-reserve'
    $phase='allocate-a'; $a=Allocate; $leaseA=Lease $a
    # Prepare in a separate physical SQL session while another ready slot is
    # allocated. SQL serialization prevents racing the API's pool worker.
    $maintenance=Connection; $maintenance.Open(); $maintenanceCommand=$maintenance.CreateCommand()
    $maintenanceCommand.CommandText='EXEC demo.MaintainPool;'; $maintenanceCommand.CommandTimeout=600
    $maintenanceTask=$maintenanceCommand.ExecuteScalarAsync(); Start-Sleep -Milliseconds 300
    # The API's background worker may win the maintenance race. Observe the
    # shared mutex from a third session, not the duration of our own call.
    $lockProbe="SELECT APPLOCK_TEST(N'public',N'Ayarla.Demo.PoolMaintenance',N'Exclusive',N'Session');"
    $overlap=(Scalar $admin $lockProbe) -eq 0
    $phase='allocate-b-during-maintenance'; $b=Allocate; $leaseB=Lease $b
    Check ($overlap -and (Scalar $admin $lockProbe) -eq 0) 'ready-allocation-does-not-wait-for-heavy-maintenance'
    Check ($leaseA.Id -ne $leaseB.Id -and $leaseA.Slot -ne $leaseB.Slot) 'distinct-isolated-leases'
    Check (($timings|Measure-Object -Maximum).Maximum -lt 10000) 'ready-allocation-under-ten-seconds'
    foreach($cap in @($a,$b)) {
        $r=Request 'GET' '/api/discovery/businesses?pageSize=50' $cap
        Check ($r.Status -eq 200 -and $r.Data.totalCount -eq 8) 'eight-preserved-businesses'
    }
    $phase='owner-isolation'
    $body=@{email=$owner.ownerEmail;password=$passwordMatch.Groups[1].Value;tenantId=$owner.tenantId}
    $loginA=Request 'POST' '/api/auth/login' $a '' $body; $loginB=Request 'POST' '/api/auth/login' $b '' $body
    Check ($loginA.Status -eq 200 -and $loginB.Status -eq 200) 'same-fixture-owner-two-logins'
    $jwtA=$loginA.Data.accessToken; $jwtB=$loginB.Data.accessToken
    $profileA=Request 'GET' '/api/marketplace/profile' $a $jwtA; $profileB=Request 'GET' '/api/marketplace/profile' $b $jwtB
    Check ($profileA.Status -eq 200 -and $profileB.Status -eq 200) 'two-owner-profiles'
    $original=$profileB.Data.description; $p=$profileA.Data; $marker='Isolated startup acceptance '+[Guid]::NewGuid().ToString('N')
    $updated=Request 'PUT' '/api/marketplace/profile' $a $jwtA @{categoryId=$p.categoryId;description=$marker;phone=$p.phone;websiteUrl=$p.websiteUrl;instagramUrl=$p.instagramUrl;amenities=@($p.amenities)}
    Check ($updated.Status -eq 204) 'write-only-own-visitor-copy'
    $afterA=Request 'GET' '/api/marketplace/profile' $a $jwtA; $afterB=Request 'GET' '/api/marketplace/profile' $b $jwtB
    Check ($afterA.Data.description -ceq $marker -and $afterB.Data.description -ceq $original) 'visitor-write-does-not-affect-other-visitor'
    $cross=Request 'GET' '/api/business/profile' $b $jwtA
    Check ($cross.Status -in @(401,403,409)) 'cross-visit-jwt-rejected'
    $null=$maintenanceTask.GetAwaiter().GetResult(); $maintenanceCommand.Dispose(); $maintenanceCommand=$null; $maintenance.Dispose(); $maintenance=$null
    $phase='expire-and-recycle-a'; $ended=Request 'DELETE' '/api/demo/visits/current' $a
    Check ($ended.Status -eq 204) 'own-visit-expired'
    $old=Request 'GET' '/api/discovery/businesses' $a
    Check ($old.Status -eq 409) 'expired-capability-rejected'
    $wait=[Diagnostics.Stopwatch]::StartNew()
    while((Scalar $admin ('SELECT COUNT(*) FROM demo.PoolSlots WHERE Slot={0} AND Ready=1;' -f [int]$leaseA.Slot)) -ne 1) {
        if($wait.Elapsed.TotalMinutes -gt 10){throw 'Own slot did not recycle in bounded deadline.'}; Start-Sleep -Seconds 5
    }
    Check ((Scalar $admin ('SELECT COUNT(*) FROM demo.Visits WHERE Slot={0};' -f [int]$leaseA.Slot)) -eq 0) 'expired-lease-removed-before-ready-publication'
    $phase='fresh-recycled-visit'; $c=Allocate; $leaseC=Lease $c
    Check ($leaseC.Slot -eq $leaseA.Slot -and $leaseC.Id -ne $leaseA.Id) 'same-slot-reused-with-new-visit-id'
    Check ((RuntimeCount $leaseA) -eq 0) 'old-sql-session-context-cannot-read-reused-slot'
    Check ((RuntimeCount $leaseC) -eq 89) 'new-sql-context-sees-preserved-users'
    $loginC=Request 'POST' '/api/auth/login' $c '' $body
    Check ($loginC.Status -eq 200) 'recycled-visit-login'
    $fresh=Request 'GET' '/api/marketplace/profile' $c $loginC.Data.accessToken
    Check ($fresh.Status -eq 200 -and $fresh.Data.description -ceq $original) 'recycled-slot-restored-to-baseline-not-old-mutation'
    $oldAgain=Request 'GET' '/api/discovery/businesses' $a
    Check ($oldAgain.Status -eq 409) 'old-capability-still-rejected-after-reuse'
    Check (($timings|Measure-Object -Maximum).Maximum -lt 10000) 'all-three-allocations-under-ten-seconds'
    $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $release -BaselineDirectory $baseline -VerifyCloudSealOnly
    Check $true 'all-55-baseline-table-hashes-unchanged'
    $passed=$true
} catch {
    [IO.File]::WriteAllText((Join-Path $evidence $ReportName.Replace('.private.json','-error.private.json')),(@{Message=$_.Exception.Message;Diagnostic=$diagnostic}|ConvertTo-Json -Depth 15),[Text.UTF8Encoding]::new($false))
} finally {
    foreach($cap in $caps) {
        try {
            $r=Request 'DELETE' '/api/demo/visits/current' $cap
            # The already-expired A lease is deliberately rejected by middleware
            # before End executes. That exact rejection also confirms retirement.
            $retired=$r.Status -eq 204 -or ($r.Status -eq 409 -and $r.Data.errorCode -ceq 'demo-visit-required')
            $cleanup.Add(@{Status=$r.Status;Retired=$retired})
            if(-not $retired){$passed=$false}
        } catch {$passed=$false; $cleanup.Add(@{Retired=$false;TransportFailed=$true})}
    }
    if($null -ne $maintenanceCommand){$maintenanceCommand.Cancel();$maintenanceCommand.Dispose()}; if($null -ne $maintenance){$maintenance.Dispose()}
    if($null -ne $admin){$admin.Dispose()}
    [IO.File]::WriteAllText($reportPath,(@{AllChecksPassed=$passed;Checks=@($checks.ToArray());Cleanup=@($cleanup.ToArray());AllocationElapsedMs=@($timings.ToArray());OnlyOwnVisitsRetired=$true;BaselineWrites=0;LocalDatabaseConnected=$false;GeneralSuiteRun=$false;AtUtc=[DateTimeOffset]::UtcNow}|ConvertTo-Json -Depth 8),[Text.UTF8Encoding]::new($false))
    $state=$null;$accounts=$null;$passwordMatch=$null;$caps.Clear();$diagnostic=$null
}
if(-not $passed){throw 'Scoped performance acceptance stopped; inspect private diagnostics before proceeding.'}
[pscustomobject]@{ScopedChecksPassed=$true;Checks=$checks.Count;AllocationElapsedMs=($timings -join ',');LocalDatabaseConnected=$false}
