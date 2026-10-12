#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Snapshot','RetireEightOwned','Upgrade','Inspect','InspectNetwork')][string]$Stage,
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [Parameter(Mandatory)][switch]$ConfirmCloudLifecycleUpgrade,
    [switch]$ConfirmCloseEightOwnedVisits
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(-not $ConfirmCloudLifecycleUpgrade){throw 'Cloud lifecycle approval required.'}
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$evidence=(Resolve-Path -LiteralPath $EvidenceDirectory).Path
if(-not $evidence.StartsWith((Join-Path $root 'artifacts/portfolio-performance')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Private ignored evidence required.'}
$release=Join-Path $root 'artifacts/portfolio-release/20261011T182446Z-e864704c'
$baseline=Join-Path $root 'artifacts/cloud-baseline/Ayarla-20261011T142943Z-b3fa5942'
$state=Get-Content -LiteralPath (Join-Path $release 'recovery.private.json') -Raw|ConvertFrom-Json
if($state.sqlServerName -cne 'ayarla-sql-9571-20261011' -or $state.databaseName -cne 'AyarlaPortfolio'){throw 'Exact cloud target required.'}
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433';$builder['Initial Catalog']='AyarlaPortfolio'
$builder['User ID']=$state.administratorLogin;$builder['Password']=$state.administratorPassword
$builder['Encrypt']=$true;$builder['TrustServerCertificate']=$false;$builder['Pooling']=$false;$builder['Connect Timeout']=20
$connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString);$builder.Clear();$state=$null
$transaction=$null
$snapshotPath=Join-Path $evidence 'lifecycle-before.private.json'
function Save([string]$Name,$Value){[IO.File]::WriteAllText((Join-Path $evidence $Name),($Value|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))}
function Scalar([string]$Sql,[int]$Timeout=30){$cmd=$connection.CreateCommand();$cmd.CommandText=$Sql;$cmd.CommandTimeout=$Timeout;$cmd.Transaction=$script:transaction;try{return $cmd.ExecuteScalar()}finally{$cmd.Dispose()}}
function Read-Visits {
    $cmd=$connection.CreateCommand();$cmd.CommandText='SELECT Id,Slot,ExpiresAtUtc FROM demo.Visits ORDER BY Slot;';$cmd.Transaction=$script:transaction
    try{$reader=$cmd.ExecuteReader();$rows=[Collections.Generic.List[object]]::new();try{while($reader.Read()){$rows.Add(@{Id=$reader.GetGuid(0).ToString();Slot=$reader.GetInt32(1);ExpiresAtUtc=$reader.GetDateTime(2)})}}finally{$reader.Dispose()};return ,@($rows.ToArray())}finally{$cmd.Dispose()}
}
function Lock-Allocation {
    $script:transaction=$connection.BeginTransaction()
    $null=Scalar "DECLARE @r int;EXEC @r=sys.sp_getapplock @Resource=N'Ayarla.Demo.Allocate',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000;IF @r<0 THROW 51005,'Allocation busy',1;"
}
try {
    $connection.Open()
    if((Scalar "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;") -ne 1){throw 'Exact Azure SQL copy required.'}
    if($Stage -eq 'Inspect') {
        $hard=(Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'demo.Visits') AND name=N'HardExpiresAtUtc';") -eq 1
        [pscustomobject]@{ReadySlots=(Scalar 'SELECT COUNT(*) FROM demo.PoolSlots WHERE Ready=1;');ActiveVisits=(Scalar 'SELECT COUNT(*) FROM demo.Visits WHERE ExpiresAtUtc>SYSUTCDATETIME();');ExpiredVisits=(Scalar 'SELECT COUNT(*) FROM demo.Visits WHERE ExpiresAtUtc<=SYSUTCDATETIME();');LifecycleInstalled=$hard;LocalDatabaseConnected=$false};return
    }
    if($Stage -eq 'InspectNetwork') {
        $env:AZURE_CONFIG_DIR=Join-Path $root 'artifacts/cloud-auth/azure';$env:AZURE_CORE_COLLECT_TELEMETRY='no';$env:AZ_INSTALLER='ZIP'
        $azure=Join-Path $root 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
        $url='https://management.azure.com/subscriptions/9571f29c-2f3a-4530-8641-0fa28a766a10/resourceGroups/rg-ayarla-portfolio-20261011/providers/Microsoft.Sql/servers/ayarla-sql-9571-20261011/firewallRules?api-version=2023-08-01'
        $raw=& $azure -IBm azure.cli rest --method get --url $url -o json --only-show-errors
        if($LASTEXITCODE -ne 0){throw 'Read-only firewall evidence unavailable.'}
        $rules=$raw -join "`n"|ConvertFrom-Json
        $proof=@{ServerFirewallRules=@($rules.value).Count;DatabaseExactApiEgressRules=(Scalar "SELECT COUNT(*) FROM sys.database_firewall_rules WHERE name LIKE N'portfolio-api-egress-%' AND start_ip_address=end_ip_address;");DatabaseRangeRules=(Scalar 'SELECT COUNT(*) FROM sys.database_firewall_rules WHERE start_ip_address<>end_ip_address;');NewAccessProofCreated=(Test-Path -LiteralPath (Join-Path $evidence 'access.private.json'));LocalDatabaseConnected=$false;AtUtc=[DateTimeOffset]::UtcNow}
        $closedPath=Join-Path $evidence 'access-closed.private.json'
        $proof.TemporaryAccessRemoved=if(Test-Path -LiteralPath $closedPath){(Get-Content -LiteralPath $closedPath -Raw|ConvertFrom-Json).Removed}else{$false}
        Save 'lifecycle-network.private.json' $proof
        if($proof.ServerFirewallRules -ne 0 -or $proof.DatabaseExactApiEgressRules -ne 161 -or $proof.DatabaseRangeRules -ne 0 -or
            ($proof.NewAccessProofCreated -and -not $proof.TemporaryAccessRemoved)){throw 'Approved temporary access must be closed and the narrow SQL boundary restored.'}
        [pscustomobject]$proof;return
    }
    if($Stage -eq 'Snapshot') {
        if(Test-Path -LiteralPath $snapshotPath){throw 'Existing lifecycle snapshot must be preserved.'}
        $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $release -BaselineDirectory $baseline -VerifyCloudSealOnly
        if((Scalar 'SELECT COUNT(*) FROM demo.PoolSlots;') -ne 8 -or (Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'demo.Visits') AND name=N'HardExpiresAtUtc';") -ne 0){throw 'Reviewed v6 pool required.'}
        $visits=Read-Visits
        Save 'lifecycle-before.private.json' @{BaselineUnchanged=$true;PoolInstalled=$true;LocalDatabaseConnected=$false;Visits=$visits;CreateVisit=(Scalar "SELECT OBJECT_DEFINITION(OBJECT_ID(N'demo.CreateVisit'));");AtUtc=[DateTimeOffset]::UtcNow}
        [pscustomobject]@{SnapshotSaved=$true;VisitRows=$visits.Count;BaselineUnchanged=$true};return
    }
    $before=Get-Content -LiteralPath $snapshotPath -Raw|ConvertFrom-Json
    if(-not $before.BaselineUnchanged -or -not $before.PoolInstalled -or $before.LocalDatabaseConnected){throw 'Reviewed snapshot required.'}
    if($Stage -eq 'RetireEightOwned') {
        if(-not $ConfirmCloseEightOwnedVisits -or @($before.Visits).Count -ne 8 -or (Test-Path -LiteralPath (Join-Path $evidence 'eight-owned-retired.private.json'))){throw 'Exact eight-owned-visit approval and new evidence required.'}
        Lock-Allocation
        $current=Read-Visits
        # Never close a later visitor that has reused one of the same slots.
        $ids=@($before.Visits|ForEach-Object{([guid]$_.Id).ToString()})
        if(@($current|Where-Object {$_.Id -notin $ids}).Count){throw 'Visit identities changed; no unrelated visitor will be closed.'}
        $cmd=$connection.CreateCommand();$cmd.Transaction=$transaction
        $names=for($i=0;$i -lt 8;$i++){$name='@id'+$i;$null=$cmd.Parameters.Add($name,[Data.SqlDbType]::UniqueIdentifier);$cmd.Parameters[$name].Value=[guid]$ids[$i];$name}
        $cmd.CommandText='UPDATE demo.Visits SET ExpiresAtUtc=SYSUTCDATETIME() WHERE ExpiresAtUtc>SYSUTCDATETIME() AND Id IN ('+($names -join ',')+');SELECT @@ROWCOUNT;'
        try{$retired=$cmd.ExecuteScalar()}finally{$cmd.Dispose()}
        $transaction.Commit();$transaction.Dispose();$transaction=$null
        Save 'eight-owned-retired.private.json' @{AuthorizedOwnedIds=$ids;NewlyRetired=$retired;BaselineWrites=0;AtUtc=[DateTimeOffset]::UtcNow}
        [pscustomobject]@{OwnedVisitsRetired=$retired;BaselineWrites=0;LocalDatabaseConnected=$false};return
    }
    if(Test-Path -LiteralPath (Join-Path $evidence 'lifecycle-upgrade.private.json')){throw 'Lifecycle upgrade already recorded; do not rerun.'}
    # Only upgrade after the reviewed old worker/revision is completely stopped.
    $env:AZURE_CONFIG_DIR=Join-Path $root 'artifacts/cloud-auth/azure';$env:AZURE_CORE_COLLECT_TELEMETRY='no';$env:AZ_INSTALLER='ZIP'
    $azure=Join-Path $root 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
    $url='https://management.azure.com/subscriptions/9571f29c-2f3a-4530-8641-0fa28a766a10/resourceGroups/rg-ayarla-portfolio-20261011/providers/Microsoft.App/containerApps/ayarla-api-20261011/revisions/ayarla-api-20261011--pool-v6'
    $raw=& $azure -IBm azure.cli rest --method get --url ($url+'?api-version=2025-01-01') -o json --only-show-errors
    if($LASTEXITCODE -ne 0){throw 'Old revision read failed.'};$old=$raw -join "`n"|ConvertFrom-Json
    $raw=& $azure -IBm azure.cli rest --method get --url ($url+'/replicas?api-version=2025-01-01') -o json --only-show-errors
    if($LASTEXITCODE -ne 0){throw 'Old replica read failed.'};$replicas=$raw -join "`n"|ConvertFrom-Json
    if($old.properties.active -or @($replicas.value).Count){throw 'Old API must be inactive with zero replicas.'}
    Lock-Allocation
    $null=Scalar "IF COL_LENGTH(N'demo.Visits',N'HardExpiresAtUtc') IS NOT NULL THROW 51004,'Lifecycle already installed',1;ALTER TABLE demo.Visits ADD HardExpiresAtUtc datetime2 NULL;" 60
    # Existing identities/data stay intact; allow 15 minutes to adopt the new
    # frontend heartbeat, without extending the original absolute lifetime.
    $null=Scalar "UPDATE demo.Visits SET HardExpiresAtUtc=ExpiresAtUtc;ALTER TABLE demo.Visits ALTER COLUMN HardExpiresAtUtc datetime2 NOT NULL;DECLARE @grace datetime2=DATEADD(minute,15,SYSUTCDATETIME());UPDATE demo.Visits SET ExpiresAtUtc=@grace WHERE ExpiresAtUtc>@grace;" 60
    $pool=[IO.File]::ReadAllText((Join-Path $root 'tools/Ayarla.DemoSchema/pool-control-plane.sql')).Replace('/*BASELINE_DATE*/','2026-10-11')
    $create=[regex]::Match($pool,'(?ms)^CREATE OR ALTER PROCEDURE \[demo\]\.\[CreateVisit\].*?(?=^GO\s*\r?$)').Value
    if(-not $create -or $create -notlike '*HardExpiresAtUtc*'){throw 'Reviewed lifecycle allocation procedure required.'}
    $sql=$create+"`nGO`n"+[IO.File]::ReadAllText((Join-Path $root 'tools/Ayarla.DemoSchema/visit-lifecycle.sql'))
    foreach($batch in [regex]::Split($sql,'(?m)^GO\s*\r?$')){if([string]::IsNullOrWhiteSpace($batch)){continue};$null=Scalar ("EXEC(N'"+$batch.Replace("'","''")+"');") 60}
    $transaction.Commit();$transaction.Dispose();$transaction=$null
    $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $release -BaselineDirectory $baseline -VerifyCloudSealOnly
    Save 'lifecycle-upgrade.private.json' @{Completed=$true;BaselineUnchanged=$true;LocalDatabaseConnected=$false;IdleMinutes=10;HardLimitHours=2;ExistingAdoptionGraceMinutes=15;AtUtc=[DateTimeOffset]::UtcNow}
    [pscustomobject]@{LifecycleInstalled=$true;BaselineUnchanged=$true;IdleMinutes=10;HardLimitHours=2}
} catch {
    Save ('lifecycle-error-'+$Stage+'.private.json') @{Message=$_.Exception.Message;AtUtc=[DateTimeOffset]::UtcNow}
    throw 'Cloud lifecycle operation stopped; diagnostics remain private.'
} finally {
    if($null -ne $transaction){try{$transaction.Rollback()}catch{};$transaction.Dispose()}
    $connection.Dispose()
}
