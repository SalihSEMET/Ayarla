#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('OpenAccess','Upgrade','PrepareOne','Inspect','CloseAccess')][string]$Stage,
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [Parameter(Mandatory)][switch]$ConfirmCloudPoolUpgrade
)
# Exact cloud copy only. No local SQL, import, migration, seed, or baseline DML.
# User separately approves one-IP management access; CloseAccess revokes it.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmCloudPoolUpgrade) {throw 'Explicit cloud pool approval required.'}
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$evidence=[IO.Path]::GetFullPath($EvidenceDirectory)
$allowed=(Join-Path $root 'artifacts/portfolio-performance')+[IO.Path]::DirectorySeparatorChar
if (-not $evidence.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)) {throw 'New ignored performance evidence directory required.'}
if (-not (Test-Path -LiteralPath $evidence)) {
    $null=[IO.Directory]::CreateDirectory($evidence)
    $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
    $acl=[Security.AccessControl.DirectorySecurity]::new(); $acl.SetOwner($identity.User); $acl.SetAccessRuleProtection($true,$false)
    foreach($sid in @($identity.User,[Security.Principal.SecurityIdentifier]::new('S-1-5-18'),[Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'))) {
        $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
    }
    Set-Acl -LiteralPath $evidence -AclObject $acl; $identity.Dispose()
}
$release=Join-Path $root 'artifacts/portfolio-release/20261011T182446Z-e864704c'
$baseline=Join-Path $root 'artifacts/cloud-baseline/Ayarla-20261011T142943Z-b3fa5942'
$state=Get-Content -LiteralPath (Join-Path $release 'recovery.private.json') -Raw|ConvertFrom-Json
$subscription='9571f29c-2f3a-4530-8641-0fa28a766a10'; $group='rg-ayarla-portfolio-20261011'; $server='ayarla-sql-9571-20261011'
if ($state.subscriptionId -cne $subscription -or $state.resourceGroupName -cne $group -or $state.sqlServerName -cne $server -or $state.databaseName -cne 'AyarlaPortfolio') {throw 'Approved cloud target mismatch.'}
$env:AZURE_CONFIG_DIR=Join-Path $root 'artifacts/cloud-auth/azure'; $env:AZURE_CORE_COLLECT_TELEMETRY='no'; $env:AZ_INSTALLER='ZIP'
$azure=Join-Path $root 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
$serverUrl="https://management.azure.com/subscriptions/$subscription/resourceGroups/$group/providers/Microsoft.Sql/servers/$server"
$rulesUrl=$serverUrl+'/firewallRules?api-version=2023-08-01'
$ruleUrl=$serverUrl+'/firewallRules/portfolio-performance-administrator?api-version=2023-08-01'
function Save([string]$Name,$Value) { [IO.File]::WriteAllText((Join-Path $evidence $Name),($Value|ConvertTo-Json -Depth 20),[Text.UTF8Encoding]::new($false)) }
function Rules {
    $json=& $azure -IBm azure.cli rest --method get --url $rulesUrl -o json --only-show-errors
    if ($LASTEXITCODE -ne 0) {throw 'Scoped firewall read failed.'}
    return ,@(($json -join "`n"|ConvertFrom-Json).value)
}
function Connection {
    $b=[Data.SqlClient.SqlConnectionStringBuilder]::new()
    $b['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433'; $b['Initial Catalog']='AyarlaPortfolio'
    $b['User ID']=$state.administratorLogin; $b['Password']=$state.administratorPassword
    $b['Encrypt']=$true; $b['TrustServerCertificate']=$false; $b['Pooling']=$false; $b['Connect Timeout']=20
    $c=[Data.SqlClient.SqlConnection]::new($b.ConnectionString); $b.Clear(); return $c
}
function Execute($Connection,[string]$Sql,$Transaction=$null,[int]$Timeout=30) {
    $cmd=$Connection.CreateCommand(); $cmd.CommandText=$Sql; $cmd.CommandTimeout=$Timeout; $cmd.Transaction=$Transaction
    try {return $cmd.ExecuteScalar()} finally {$cmd.Dispose()}
}
$connection=$null; $transaction=$null
try {
    if ($Stage -eq 'CloseAccess') {
        $proof=Get-Content -LiteralPath (Join-Path $evidence 'access.private.json') -Raw|ConvertFrom-Json
        $rules=Rules
        if ($rules.Count -ne 1 -or $rules[0].name -cne 'portfolio-performance-administrator' -or
            $rules[0].properties.startIpAddress -cne $proof.IPv4 -or $rules[0].properties.endIpAddress -cne $proof.IPv4) {throw 'Exact temporary rule required; unrelated rules will not be deleted.'}
        $null=& $azure -IBm azure.cli rest --method delete --url $ruleUrl -o none --only-show-errors
        if ($LASTEXITCODE -ne 0 -or (Rules).Count -ne 0) {throw 'Temporary rule removal not confirmed.'}
        Save 'access-closed.private.json' @{Removed=$true;ServerRuleCount=0;DatabaseEgressRulesChanged=0;AtUtc=[DateTimeOffset]::UtcNow}
        [pscustomobject]@{TemporaryRuleRemoved=$true;ServerRuleCount=0}; return
    }
    if ($Stage -eq 'OpenAccess') {
        if (Test-Path -LiteralPath (Join-Path $evidence 'access.private.json')) {throw 'Access evidence exists; do not overwrite.'}
        if ((Rules).Count -ne 0) {throw 'Expected no existing server firewall rules.'}
        $connection=Connection; $failure=$null
        try {$connection.Open(); throw 'Connection unexpectedly allowed; no management rule created.'}
        catch {
            $cause=$_.Exception; $messages=@(); $sqlFirewall=$false; $types=@()
            while ($null -ne $cause) {
                $messages+=$cause.Message
                $types+=@{Type=$cause.GetType().FullName;SqlNumber=if($cause -is [Data.SqlClient.SqlException]){$cause.Number}else{$null}}
                if ($cause -is [Data.SqlClient.SqlException] -and $cause.Number -eq 40615) {$sqlFirewall=$true}
                $cause=$cause.InnerException
            }
            if (-not $sqlFirewall) {Save 'sql-access-diagnostic.private.json' @{Types=$types;Messages=$messages}; throw 'SQL did not verify an exact firewall client IP.'}
            $failure=[regex]::Match(($messages -join ' '),"Client with IP address '([0-9.]+)'")
        }
        if (-not $failure.Success) {throw 'Verified IPv4 missing.'}
        $ip=[Net.IPAddress]::Parse($failure.Groups[1].Value); $bytes=$ip.GetAddressBytes()
        if ($ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or $bytes[0] -in @(0,10,127) -or
            ($bytes[0] -eq 192 -and $bytes[1] -eq 168) -or ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31) -or $bytes[0] -ge 224) {throw 'Public IPv4 required.'}
        Save 'access.private.json' @{IPv4=$ip.ToString();Source='Azure SQL 40615';AtUtc=[DateTimeOffset]::UtcNow}
        Save 'firewall-body.private.json' @{properties=@{startIpAddress=$ip.ToString();endIpAddress=$ip.ToString()}}
        $null=& $azure -IBm azure.cli rest --method put --url $ruleUrl --body ('@'+(Join-Path $evidence 'firewall-body.private.json')) -o none --only-show-errors
        if ($LASTEXITCODE -ne 0) {throw 'One-IP access operation failed.'}
        $rules=Rules
        if ($rules.Count -ne 1 -or $rules[0].properties.startIpAddress -cne $ip.ToString() -or $rules[0].properties.endIpAddress -cne $ip.ToString()) {throw 'One-IP access not confirmed.'}
        [pscustomobject]@{TemporaryOneIpAccess=$true;LocalDatabaseConnected=$false}; return
    }
    $connection=Connection; $connection.Open()
    if ((Execute $connection "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;") -ne 1) {throw 'Exact Azure SQL copy required.'}
    if ($Stage -eq 'Upgrade') {
        $backup=Join-Path $evidence 'pool-before.private.json'
        if (Test-Path -LiteralPath $backup) {throw 'Upgrade snapshot already exists; no blind rerun.'}
        $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $release -BaselineDirectory $baseline -VerifyCloudSealOnly
        $old=Execute $connection "SELECT OBJECT_DEFINITION(OBJECT_ID(N'demo.CreateVisit'));"
        if ($old -notlike '*DECLARE expired CURSOR*' -or (Execute $connection "SELECT COUNT(*) FROM demo.Templates WHERE Id=1;") -ne 1) {throw 'Reviewed old control plane required.'}
        Save 'pool-before.private.json' @{CreateVisit=$old;AtUtc=[DateTimeOffset]::UtcNow;ActiveVisits=(Execute $connection 'SELECT COUNT(*) FROM demo.Visits WHERE ExpiresAtUtc>SYSUTCDATETIME();')}
        $sql=[IO.File]::ReadAllText((Join-Path $root 'tools/Ayarla.DemoSchema/pool-control-plane.sql')).Replace('/*BASELINE_DATE*/','2026-10-11')
        $transaction=$connection.BeginTransaction()
        $null=Execute $connection "DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=N'Ayarla.Demo.Allocate',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000; IF @r<0 THROW 51001,'Allocation busy; upgrade stopped',1;" $transaction
        foreach($batch in [regex]::Split($sql,'(?m)^GO\s*\r?$')) {
            if ([string]::IsNullOrWhiteSpace($batch)) {continue}
            $guard="IF DB_NAME()<>N'AyarlaPortfolio' OR CONVERT(int,SERVERPROPERTY('EngineEdition'))<>5 THROW 51000,'Exact cloud copy required',1; EXEC(N'"+$batch.Replace("'","''")+"');"
            $null=Execute $connection $guard $transaction 60
        }
        $transaction.Commit(); $transaction.Dispose(); $transaction=$null
        $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $release -BaselineDirectory $baseline -VerifyCloudSealOnly
        Save 'pool-upgrade.private.json' @{Completed=$true;SqlSha256=(Get-FileHash (Join-Path $root 'tools/Ayarla.DemoSchema/pool-control-plane.sql')).Hash;BaselineUnchanged=$true;ExistingVisitsPreserved=$true;LocalDatabaseConnected=$false}
        [pscustomobject]@{PoolInstalled=$true;BaselineUnchanged=$true;ExistingVisitsPreserved=$true}; return
    }
    if ($Stage -eq 'PrepareOne') {
        $watch=[Diagnostics.Stopwatch]::StartNew()
        $prepared=Execute $connection 'EXEC demo.MaintainPool;' $null 600
        [pscustomobject]@{Prepared=[bool]$prepared;ElapsedMs=$watch.ElapsedMilliseconds}; return
    }
    $ready=Execute $connection 'SELECT COUNT(*) FROM demo.PoolSlots WHERE Ready=1;'
    $active=Execute $connection 'SELECT COUNT(*) FROM demo.Visits WHERE ExpiresAtUtc>SYSUTCDATETIME();'
    $expired=Execute $connection 'SELECT COUNT(*) FROM demo.Visits WHERE ExpiresAtUtc<=SYSUTCDATETIME();'
    [pscustomobject]@{ReadySlots=$ready;ActiveVisits=$active;ExpiredVisits=$expired;LocalDatabaseConnected=$false}
} catch {
    Save ('error-'+$Stage+'.private.json') @{Message=$_.Exception.Message;AtUtc=[DateTimeOffset]::UtcNow}
    throw 'Cloud pool operation stopped; details kept only in ignored private evidence.'
} finally {
    if ($null -ne $transaction) {try {$transaction.Rollback()} catch {}; $transaction.Dispose()}
    if ($null -ne $connection) {$connection.Dispose()}; $state=$null
}
