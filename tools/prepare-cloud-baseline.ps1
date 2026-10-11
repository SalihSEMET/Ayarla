[CmdletBinding()]
param(
    [switch]$ConfirmLocalReadOnlyExport,
    [string]$SqlPackagePath
)

# This helper has no restore, import, migration, seed, cleanup or cloud action.
# Source database access uses Windows authentication and SELECT statements only.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $ConfirmLocalReadOnlyExport) {
    throw 'Explicitly pass -ConfirmLocalReadOnlyExport. This creates a private local BACPAC; it never uploads it.'
}
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not (Test-Path -LiteralPath (Join-Path $repoRoot 'Ayarla.slnx'))) {
    throw 'Run the helper from an intact Ayarla checkout.'
}
$artifactRoot = Join-Path $repoRoot 'artifacts/cloud-baseline'
$null = & git -C $repoRoot check-ignore -- 'artifacts/cloud-baseline/probe'
if ($LASTEXITCODE -ne 0) { throw 'Private artifact directory must be ignored by Git.' }
if (-not $SqlPackagePath) {
    $SqlPackagePath = Join-Path $repoRoot 'artifacts/tools/sqlpackage/sqlpackage.exe'
}
$SqlPackagePath = (Resolve-Path -LiteralPath $SqlPackagePath).Path
if ([IO.Path]::GetFileName($SqlPackagePath) -notin @('sqlpackage.exe', 'sqlpackage')) {
    throw 'Expected the Microsoft SqlPackage executable.'
}
$listeners = @(Get-NetTCPConnection -State Listen -ErrorAction Stop |
    Where-Object { $_.LocalPort -in @(5165, 8081) })
if ($listeners.Count -ne 0) {
    throw 'Stop the Ayarla API and frontend before exporting. This helper never stops processes.'
}
$exportVersion = (& $SqlPackagePath /Version | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw 'SqlPackage version inspection failed.' }
$source = 'Server=localhost\SQLEXPRESS;Initial Catalog=Ayarla;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Pooling=False;ApplicationIntent=ReadOnly;Application Name=Ayarla.BaselineExport.ReadOnly;Connect Timeout=10;'
$sqlConnection = [System.Data.SqlClient.SqlConnection]::new($source)
$sqlTransaction = $null

function Read-Table([string]$Query) {
    $command = $sqlConnection.CreateCommand()
    $command.CommandText = $Query
    $command.CommandTimeout = 120
    if ($sqlTransaction) { $command.Transaction = $sqlTransaction }
    try {
        $reader = $command.ExecuteReader()
        try {
            $table = [System.Data.DataTable]::new()
            $table.Load($reader)
            return ,$table
        } finally { $reader.Dispose() }
    } finally { $command.Dispose() }
}

function Quote-Identifier([string]$Name) { return '[' + $Name.Replace(']', ']]') + ']' }

function Capture-Fingerprints {
    $catalog = Read-Table @'
SELECT s.name AS SchemaName,t.name AS TableName,t.object_id AS ObjectId
FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
WHERE t.is_ms_shipped=0 ORDER BY s.name,t.name;
'@
    $items = @()
    foreach ($entry in $catalog.Rows) {
        $columns = Read-Table @"
SELECT c.name AS ColumnName,ty.name AS TypeName,c.max_length AS MaxLength,
       c.precision AS NumericPrecision,c.scale AS NumericScale,c.is_nullable AS IsNullable
FROM sys.columns c JOIN sys.types ty ON ty.user_type_id=c.user_type_id
WHERE c.object_id=$([int]$entry.ObjectId) ORDER BY c.column_id;
"@
        $schemaParts = @()
        $digestParts = @()
        foreach ($column in $columns.Rows) {
            $identifier = Quote-Identifier $column.ColumnName
            $schemaParts += [ordered]@{
                Name = [string]$column.ColumnName; Type = [string]$column.TypeName
                MaxLength = [int]$column.MaxLength; Precision = [int]$column.NumericPrecision
                Scale = [int]$column.NumericScale; Nullable = [bool]$column.IsNullable
            }
            # NULL and empty bytes differ. Per-column SHA-256 avoids concatenating
            # large image data. SQL's binary geography representation includes SRID.
            $digestParts += "CASE WHEN $identifier IS NULL THEN N'N|' ELSE N'V'+CONVERT(nvarchar(64),HASHBYTES('SHA2_256',CONVERT(varbinary(max),$identifier)),2)+N'|' END"
        }
        $qualified = (Quote-Identifier $entry.SchemaName) + '.' + (Quote-Identifier $entry.TableName)
        $command = $sqlConnection.CreateCommand()
        $command.Transaction = $sqlTransaction
        $command.CommandTimeout = 180
        $command.CommandText = "SELECT HASHBYTES('SHA2_256',CONCAT(CAST(N'baseline-v1|' AS nvarchar(max))," +
            ($digestParts -join ',') + ")) AS RowDigest FROM $qualified ORDER BY RowDigest;"
        $sha = [Security.Cryptography.SHA256]::Create()
        $rowCount = [long]0
        try {
            $reader = $command.ExecuteReader()
            try {
                while ($reader.Read()) {
                    $bytes = [byte[]]$reader.GetValue(0)
                    $null = $sha.TransformBlock($bytes, 0, $bytes.Length, $null, 0)
                    $rowCount++
                }
            } finally { $reader.Dispose() }
            $null = $sha.TransformFinalBlock([byte[]]@(), 0, 0)
            $hash = [BitConverter]::ToString($sha.Hash).Replace('-', '').ToLowerInvariant()
            $items += [pscustomobject]@{
                Schema = [string]$entry.SchemaName; Table = [string]$entry.TableName
                Rows = $rowCount; ContentSha256 = $hash; Columns = $schemaParts
            }
        } finally { $sha.Dispose(); $command.Dispose() }
    }
    return $items
}

function Write-PrivateJson([string]$Path, $Value) {
    [IO.File]::WriteAllText($Path, ($Value | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
}

try {
    $sqlConnection.Open()
    $identity = Read-Table @'
SELECT DB_NAME() AS DatabaseName,CONVERT(nvarchar(128),SERVERPROPERTY('InstanceName')) AS InstanceName,
CONVERT(nvarchar(128),SERVERPROPERTY('ProductVersion')) AS ProductVersion,
CONVERT(nvarchar(20),DATABASEPROPERTYEX(DB_NAME(),'Status')) AS DatabaseStatus;
'@
    if ($identity.Rows[0].DatabaseName -ne 'Ayarla' -or
        $identity.Rows[0].InstanceName -ne 'SQLEXPRESS' -or
        $identity.Rows[0].DatabaseStatus -ne 'ONLINE') {
        throw 'Only the ONLINE local Ayarla database on SQLEXPRESS is supported.'
    }
    $size = Read-Table @'
SELECT type_desc AS Kind,CONVERT(decimal(18,2),size/128.0) AS AllocatedMiB,
CONVERT(decimal(18,2),FILEPROPERTY(name,'SpaceUsed')/128.0) AS UsedMiB FROM sys.database_files;
'@
    $fileSizes = @($size.Rows | ForEach-Object {
        [pscustomobject]@{ Kind = [string]$_.Kind; AllocatedMiB = [decimal]$_.AllocatedMiB; UsedMiB = [decimal]$_.UsedMiB }
    })
    # Retain shared/range locks for every exported table until export completes.
    # Writers wait rather than changing the baseline halfway through the BACPAC.
    # No READ_ONLY database setting, DML, DDL or forced connection termination.
    $sqlTransaction = $sqlConnection.BeginTransaction([Data.IsolationLevel]::Serializable)
    $before = @(Capture-Fingerprints)
    $migrations = Read-Table 'SELECT COUNT(*) AS Count,MAX(MigrationId) AS Latest FROM dbo.__EFMigrationsHistory;'
    $media = Read-Table @'
SELECT Kind,COUNT_BIG(*) AS Count,SUM(CONVERT(bigint,DATALENGTH(Content))) AS Bytes
FROM dbo.MarketplaceMedia GROUP BY Kind ORDER BY Kind;
'@
    $mediaSummary = @($media.Rows | ForEach-Object {
        [pscustomobject]@{ Kind = [string]$_.Kind; Count = [long]$_.Count; Bytes = [long]$_.Bytes }
    })
    $sensitive = Read-Table @'
SELECT (SELECT COUNT(*) FROM dbo.Users WHERE ProtectedMfaSecret IS NOT NULL) AS MfaAccounts,
       (SELECT COUNT(*) FROM dbo.Users WHERE Email NOT LIKE '%@ayarla.test') AS NonFixtureAccounts,
       (SELECT COUNT(*) FROM dbo.AccountEmailOutbox WHERE ProtectedPayload IS NOT NULL) AS ProtectedEmails;
'@
    $runName = 'Ayarla-' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssZ') + '-' +
        [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $runDirectory = Join-Path $artifactRoot $runName
    $null = New-Item -ItemType Directory -Path $runDirectory -ErrorAction Stop
    $bacpacPath = Join-Path $runDirectory 'Ayarla.private.bacpac'
    $logPath = Join-Path $runDirectory 'sqlpackage-export.private.log'
    Write-PrivateJson (Join-Path $runDirectory 'source-before.private.json') $before
    $arguments = @('/Action:Export', "/SourceConnectionString:$source", "/TargetFile:$bacpacPath",
        '/OverwriteFiles:False', '/MaxParallelism:2', '/p:VerifyExtraction=True',
        '/p:CommandTimeout=180', '/p:LongRunningCommandTimeout=300', '/Diagnostics:False')
    & $SqlPackagePath @arguments *> $logPath
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $bacpacPath)) {
        throw "Export failed; do not use any partial BACPAC. Private diagnostics: $logPath"
    }
    $after = @(Capture-Fingerprints)
    Write-PrivateJson (Join-Path $runDirectory 'source-after.private.json') $after
    if (($before | ConvertTo-Json -Depth 12 -Compress) -cne ($after | ConvertTo-Json -Depth 12 -Compress)) {
        throw 'Source fingerprints changed. Do not use this export; no manifest was sealed.'
    }
    $sqlTransaction.Commit()
    $sqlTransaction.Dispose()
    $sqlTransaction = $null
    $privateFiles = @()
    foreach ($fileName in @('demo-accounts.md', 'demo-dataset.json')) {
        $original = Join-Path $repoRoot ('artifacts/runtime/' + $fileName)
        if (Test-Path -LiteralPath $original) {
            $copy = Join-Path $runDirectory $fileName
            Copy-Item -LiteralPath $original -Destination $copy -ErrorAction Stop
            $privateFiles += [pscustomobject]@{
                File = $fileName; Sha256 = (Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant()
            }
        }
    }
    $manifest = [ordered]@{
        Format = 'ayarla-private-baseline-v1'; CreatedAtUtc = [DateTime]::UtcNow.ToString('O')
        Database = 'Ayarla'; Source = 'localhost\SQLEXPRESS'; SqlVersion = [string]$identity.Rows[0].ProductVersion
        SqlPackageVersion = $exportVersion; SourceWriteOperations = 0; SourceFingerprintsMatch = $true
        Export = @{ File = 'Ayarla.private.bacpac'; Bytes = (Get-Item -LiteralPath $bacpacPath).Length
            Sha256 = (Get-FileHash -LiteralPath $bacpacPath -Algorithm SHA256).Hash.ToLowerInvariant() }
        DatabaseFiles = $fileSizes; Tables = $before; Media = $mediaSummary
        Migrations = @{ Count = [int]$migrations.Rows[0].Count; Latest = [string]$migrations.Rows[0].Latest }
        ProtectionRequirements = @{ MfaAccounts = [int]$sensitive.Rows[0].MfaAccounts
            ProtectedEmailPayloads = [int]$sensitive.Rows[0].ProtectedEmails
            NonFixtureAccounts = [int]$sensitive.Rows[0].NonFixtureAccounts }
        PrivateCompanionFiles = $privateFiles
        CloudResourcesCreated = $false; Uploaded = $false; ImportVerified = $false
        PublicDemoReady = $false
    }
    Write-PrivateJson (Join-Path $runDirectory 'manifest.private.json') $manifest
    Write-Host 'Private local baseline exported. Source row counts and SHA-256 fingerprints are unchanged.'
    Write-Host "Artifact directory: $runDirectory"
    Write-Host "Tables: $($before.Count); migrations: $($migrations.Rows[0].Count); media: $($mediaSummary | Measure-Object -Property Count -Sum | Select-Object -ExpandProperty Sum)"
    Write-Host 'No database was modified/imported, no cloud resource created, no data uploaded, no email sent, and no server started.'
    Write-Host 'BACPAC and companion files contain private account data. Do not commit, publicly share, or upload them without the separate cloud-copy approval.'
} finally {
    if ($sqlTransaction) { $sqlTransaction.Rollback(); $sqlTransaction.Dispose() }
    $sqlConnection.Dispose()
}
