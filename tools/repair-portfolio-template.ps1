#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PrivateDirectory,
      [Parameter(Mandatory)][string]$BaselineDirectory,
      [Parameter(Mandatory)][string]$ReviewedNewSqlSha256,
      [Parameter(Mandatory)][switch]$ConfirmCloudTemplateRepair)
# Repairs ONLY demo.Templates.CreateSql in this separate cloud release.
# No local connection, imported baseline DML, migration, DROP or re-import.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmCloudTemplateRepair) { throw 'Cloud template repair approval required.' }
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot=(Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Private ignored release directory required.' }
$oldPath=Join-Path $repoRoot 'artifacts/demo-schema/visitor-isolation-v4.sql'
$newPath=Join-Path $repoRoot 'artifacts/demo-schema/visitor-isolation-v5.sql'
if ((Get-FileHash $oldPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne 'f9401dcb9d444694631f4222b4b7bfb7060ae8a504f56d1a26ea458e67cb0ecb' -or
    $ReviewedNewSqlSha256 -notmatch '^[a-f0-9]{64}$' -or (Get-FileHash $newPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $ReviewedNewSqlSha256) { throw 'Reviewed exact old/new SQL artifacts required.' }
$null=& (Join-Path $PSScriptRoot 'validate-generated-demo-sql.ps1') -Path $newPath
# Inspect decoded SQL literals, never execute the generator's setup batches.
function Extract-Template([string]$Path) {
    $parser=[Microsoft.SqlServer.TransactSql.ScriptDom.TSql170Parser]::new($true)
    $queue=[Collections.Generic.Queue[string]]::new(); $queue.Enqueue([IO.File]::ReadAllText($Path)); $templateCandidates=@()
    while ($queue.Count) {
        $reader=[IO.StringReader]::new($queue.Dequeue()); $errors=$null
        try { $fragment=$parser.Parse($reader,[ref]$errors) } finally { $reader.Dispose() }
        if ($errors.Count) { throw 'Reviewed SQL parse failed.' }
        foreach ($token in $fragment.ScriptTokenStream) {
            if ($token.TokenType.ToString() -notmatch 'StringLiteral$') { continue }
            $literal=($token.Text -replace "^N?'",'' -replace "'$",'').Replace("''", "'")
            if ($literal.StartsWith("EXEC(N'CREATE SCHEMA [__SLOT___dbo]",[StringComparison]::Ordinal)) { $templateCandidates+=,$literal }
            elseif ($literal -match '^\s*(?:--[^\r\n]*[\r\n]\s*)*(EXEC\s*\(|IF\s+|CREATE\s+|DROP\s+)') { $queue.Enqueue($literal) }
        }
    }
    if ($templateCandidates.Count -ne 1) { throw 'Exactly one decoded creation template required.' }
    return $templateCandidates[0]
}
$old=Extract-Template $oldPath; $new=Extract-Template $newPath
$policyLines=@($old -split '\r?\n'|Where-Object {$_ -like 'CREATE SECURITY POLICY *'})
if ($policyLines.Count -ne 43) { throw 'Exact 43 reviewed policy statements required.' }
$expected=$old
foreach ($line in $policyLines) { $expected=$expected.Replace($line,"EXEC(N'"+$line.Replace("'","''")+"');") }
$grant='GRANT SELECT,INSERT,UPDATE,DELETE,EXECUTE ON SCHEMA::[__SLOT___dbo] TO [ayarla_demo_runtime]; GRANT SELECT,INSERT,UPDATE,DELETE,EXECUTE ON SCHEMA::[__SLOT___ops] TO [ayarla_demo_runtime];'
if (-not $expected.Contains($grant)) { throw 'Reviewed schema grant required.' }
$expected=$expected.Replace($grant,"EXEC(N'"+$grant+"');")
if ($expected -cne $new) { throw 'Repair must ONLY defer unchanged policy/grant statements; unrelated generator changes forbidden.' }
$null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $BaselineDirectory -VerifyCloudSealOnly
$state=Get-Content (Join-Path $privateRoot 'recovery.private.json') -Raw|ConvertFrom-Json
if ($state.databaseName -cne 'AyarlaPortfolio' -or $state.sqlServerName -cne 'ayarla-sql-9571-20261011') { throw 'Exact approved cloud target required.' }
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433'; $builder['Initial Catalog']='AyarlaPortfolio'
$builder['User ID']=$state.administratorLogin; $builder['Password']=$state.administratorPassword
$builder['Encrypt']=$true; $builder['TrustServerCertificate']=$false; $builder['Pooling']=$false
$connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString); $builder.Clear(); $state=$null; $transaction=$null
try {
    $connection.Open(); $transaction=$connection.BeginTransaction()
    $command=$connection.CreateCommand(); $command.Transaction=$transaction
    $command.CommandText=@'
IF DB_NAME()<>N'AyarlaPortfolio' OR CONVERT(int,SERVERPROPERTY('EngineEdition'))<>5 THROW 51000,'Exact approved cloud copy required.',1;
DECLARE @lock int;
EXEC @lock=sys.sp_getapplock @Resource=N'Ayarla.Demo.Allocate',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=10000;
IF @lock<0 THROW 51001,'Allocation in progress; repair forbidden.',1;
IF EXISTS(SELECT 1 FROM demo.Visits) OR EXISTS(SELECT 1 FROM sys.schemas WHERE name LIKE N'demo[_]s%') THROW 51000,'No existing visits or slot schemas allowed for this one-off repair.',1;
IF NOT EXISTS(SELECT 1 FROM demo.Templates WITH(UPDLOCK,HOLDLOCK) WHERE Id=1 AND CreateSql COLLATE Latin1_General_100_BIN2=@old COLLATE Latin1_General_100_BIN2)
    THROW 51000,'Stored template differs from reviewed setup; no overwrite allowed.',1;
UPDATE demo.Templates SET CreateSql=@new WHERE Id=1;
SELECT @@ROWCOUNT;
'@
    $null=$command.Parameters.Add('@old',[Data.SqlDbType]::NVarChar,-1); $command.Parameters['@old'].Value=$old
    $null=$command.Parameters.Add('@new',[Data.SqlDbType]::NVarChar,-1); $command.Parameters['@new'].Value=$new
    try { if ($command.ExecuteScalar() -ne 1) { throw 'Exactly one control-plane template update required.' } } finally { $command.Dispose() }
    $transaction.Commit(); $transaction.Dispose(); $transaction=$null
    $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $BaselineDirectory -VerifyCloudSealOnly
    [IO.File]::WriteAllText((Join-Path $privateRoot 'template-repair.private.json'),(@{Completed=$true;GeneratedSqlSha256=$ReviewedNewSqlSha256;DeferredPolicies=43;BaselineUnchanged=$true}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{TemplateRepairCompleted=$true;ChangedControlPlaneRows=1;DeferredPolicies=43;BaselineUnchanged=$true;LocalDatabaseConnected=$false}
} finally { if ($null -ne $transaction) {try {$transaction.Rollback()} catch {}; $transaction.Dispose()}; $connection.Dispose() }
