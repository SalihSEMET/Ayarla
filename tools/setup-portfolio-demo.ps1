#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][string]$BaselineDirectory,
    [switch]$ConfirmCloudSetup
)

# This release's CLOUD copy only. No local SQL connection, migration, seed,
# import, DROP, baseline write, application host, or public access is performed.
# Without explicit opt-in, only SELECT preflight checks run.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot = (Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Ignored private release directory required.'
}
$recovery = Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($recovery.databaseName -cne 'AyarlaPortfolio' -or $recovery.sqlServerName -cne 'ayarla-sql-9571-20261011' -or
    $recovery.subscriptionId -cne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or
    $recovery.resourceGroupName -cne 'rg-ayarla-portfolio-20261011' -or $recovery.runtimeLogin -cne 'ayarla_demo_api') {
    throw 'Exact approved cloud target and distinct runtime principal required.'
}
$sqlPath = Join-Path $repoRoot 'artifacts/demo-schema/visitor-isolation-v4.sql'
$reviewedSqlHash = 'f9401dcb9d444694631f4222b4b7bfb7060ae8a504f56d1a26ea458e67cb0ecb'
if ((Get-FileHash -LiteralPath $sqlPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $reviewedSqlHash) {
    throw 'Generated SQL differs from the reviewed release artifact. Review again before setup.'
}
$null = & (Join-Path $PSScriptRoot 'validate-generated-demo-sql.ps1') -Path $sqlPath
$null = & (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $BaselineDirectory -VerifyCloudSealOnly

function New-Connection([bool]$Runtime) {
    $builder = [Data.SqlClient.SqlConnectionStringBuilder]::new()
    $builder['Data Source'] = 'tcp:ayarla-sql-9571-20261011.database.windows.net,1433'
    $builder['Initial Catalog'] = 'AyarlaPortfolio'
    $builder['User ID'] = if ($Runtime) { $recovery.runtimeLogin } else { $recovery.administratorLogin }
    $builder['Password'] = if ($Runtime) { $recovery.runtimePassword } else { $recovery.administratorPassword }
    $builder['Encrypt'] = $true
    $builder['TrustServerCertificate'] = $false
    $builder['Pooling'] = $false
    $builder['Connect Timeout'] = 15
    $builder['Application Name'] = 'Ayarla.CloudDemo.Setup'
    try { return [Data.SqlClient.SqlConnection]::new($builder.ConnectionString) } finally { $builder.Clear() }
}
function Scalar($Connection, [string]$Sql) {
    $command = $Connection.CreateCommand()
    $command.CommandText = $Sql
    $command.CommandTimeout = 180
    try { return $command.ExecuteScalar() } finally { $command.Dispose() }
}
$connection = New-Connection $false
$runtime = $null
$transaction = $null
try {
    $connection.Open()
    if ((Scalar $connection "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;") -ne 1) {
        throw 'Exact Azure SQL copy required.'
    }
    if ((Scalar $connection "SELECT CASE WHEN SCHEMA_ID(N'demo') IS NULL AND DATABASE_PRINCIPAL_ID(N'ayarla_demo_api') IS NULL AND DATABASE_PRINCIPAL_ID(N'ayarla_demo_runtime') IS NULL THEN 1 ELSE 0 END;") -ne 1) {
        throw 'Demo setup or principal already exists. Refusing to overwrite/reapply.'
    }
    $manifest = Get-Content -LiteralPath (Join-Path (Resolve-Path -LiteralPath $BaselineDirectory).Path 'manifest.private.json') -Raw | ConvertFrom-Json
    $command = $connection.CreateCommand()
    $command.CommandText = 'SELECT s.name,t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE t.is_ms_shipped=0 ORDER BY s.name,t.name;'
    $extraTables = @()
    try {
        $reader = $command.ExecuteReader()
        try {
            while ($reader.Read()) {
                $schema = $reader.GetString(0); $table = $reader.GetString(1)
                if (-not @($manifest.Tables | Where-Object {$_.Schema -ceq $schema -and $_.Table -ceq $table}).Count) { $extraTables += "$schema.$table" }
            }
        } finally { $reader.Dispose() }
    } finally { $command.Dispose() }
    # DacFX may add its empty refactor metadata table, never application rows.
    if (@($extraTables | Where-Object {$_ -cne 'dbo.__RefactorLog'}).Count -gt 0) { throw 'Unexpected extra imported table.' }
    if ($extraTables.Count -gt 0 -and (Scalar $connection 'SELECT COUNT_BIG(*) FROM [dbo].[__RefactorLog];') -ne 0) { throw 'Unexpected refactor metadata rows.' }
    if (-not $ConfirmCloudSetup) {
        [pscustomobject]@{CloudPreflightPassed=$true;BaselineTables=$manifest.Tables.Count;ExtraDacMetadataTables=$extraTables.Count;DatabaseWrites=0;LocalDatabaseConnected=$false}
        return
    }

    # All control-plane DDL and principal provisioning commit together. The
    # generated SQL reads dbo/ops only to reference the unchanged imported copy.
    $transaction = $connection.BeginTransaction()
    foreach ($batch in [regex]::Split([IO.File]::ReadAllText($sqlPath), '(?m)^GO\s*\r?$')) {
        if ([string]::IsNullOrWhiteSpace($batch)) { continue }
        $command = $connection.CreateCommand(); $command.Transaction = $transaction
        $command.CommandTimeout = 180; $command.CommandText = $batch
        try { $null = $command.ExecuteNonQuery() } finally { $command.Dispose() }
    }
    $command = $connection.CreateCommand(); $command.Transaction = $transaction
    $command.CommandTimeout = 180
    $command.CommandText = @'
IF DB_NAME()<>N'AyarlaPortfolio' OR CONVERT(int,SERVERPROPERTY('EngineEdition'))<>5
    THROW 51000,'Exact Azure SQL portfolio copy required.',1;
IF @userName<>N'ayarla_demo_api' OR LEN(@password)<32 OR LEN(@password)>128
    THROW 51000,'Reviewed runtime identity and strong password required.',1;
DECLARE @sql nvarchar(max)=N'CREATE USER '+QUOTENAME(@userName)+N' WITH PASSWORD='+QUOTENAME(@password,'''')+N';';
EXEC sys.sp_executesql @sql;
ALTER ROLE [ayarla_demo_runtime] ADD MEMBER [ayarla_demo_api];
'@
    $null = $command.Parameters.Add('@userName',[Data.SqlDbType]::NVarChar,128); $command.Parameters['@userName'].Value = $recovery.runtimeLogin
    $null = $command.Parameters.Add('@password',[Data.SqlDbType]::NVarChar,128); $command.Parameters['@password'].Value = $recovery.runtimePassword
    try { $null = $command.ExecuteNonQuery() } finally { $command.Dispose() }
    $transaction.Commit(); $transaction.Dispose(); $transaction = $null

    $runtime = New-Connection $true; $runtime.Open()
    $command = $runtime.CreateCommand(); $command.CommandText = 'EXEC [demo].[CheckRuntime];'
    try { $null = $command.ExecuteNonQuery() } finally { $command.Dispose() }
    $null = & (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $BaselineDirectory -VerifyCloudSealOnly
    $result = [ordered]@{Format='ayarla-cloud-demo-setup-v1';CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');GeneratedSqlSha256=$reviewedSqlHash;RuntimePermissionCheckPassed=$true;OriginalCloudBaselineUnchanged=$true;LocalDatabaseConnected=$false}
    [IO.File]::WriteAllText((Join-Path $privateRoot 'demo-setup.private.json'),($result|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{CloudDemoSetupComplete=$true;RuntimePermissionCheckPassed=$true;CloudBaselineUnchanged=$true;LocalDatabaseConnected=$false;ApiStarted=$false}
} catch {
    if ($null -ne $transaction) { try { $transaction.Rollback() } catch {} }
    [IO.File]::WriteAllText((Join-Path $privateRoot 'demo-setup-error.private.json'),(@{Message=$_.Exception.Message}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    throw 'Cloud demo setup stopped; inspect the ignored private diagnostic. No local DB connection was opened.'
} finally {
    if ($null -ne $transaction) { $transaction.Dispose() }
    if ($null -ne $runtime) { $runtime.Dispose() }
    $connection.Dispose(); $recovery=$null
}
