#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][string]$BaselineDirectory,
    [switch]$ConfirmReadOnlyLocalComparison,
    [switch]$VerifyCloudSealOnly
)

# The separately approved local comparison is SELECT-only. No transaction,
# locks, setting changes, DDL, DML, migrations, seed or server start is issued.
# Later cloud acceptance uses the sealed CLOUD hashes without local access.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($ConfirmReadOnlyLocalComparison -eq $VerifyCloudSealOnly) { throw 'Choose explicitly approved comparison OR cloud-only verification.' }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
function Private-Path([string]$Path, [string]$Area) {
    $resolved = (Resolve-Path -LiteralPath $Path).Path
    $allowed = [IO.Path]::GetFullPath((Join-Path $repoRoot $Area)) + [IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Ignored private artifact directory required.' }
    return $resolved
}
$privateRoot = Private-Path $PrivateDirectory 'artifacts/portfolio-release'
$baselineRoot = Private-Path $BaselineDirectory 'artifacts/cloud-baseline'
$manifest = Get-Content -LiteralPath (Join-Path $baselineRoot 'manifest.private.json') -Raw | ConvertFrom-Json
if ($manifest.Format -cne 'ayarla-private-baseline-v1' -or -not $manifest.SourceFingerprintsMatch -or $manifest.SourceWriteOperations -ne 0) { throw 'Sealed baseline required.' }
$bacpacPath = Join-Path $baselineRoot 'Ayarla.private.bacpac'
if ((Get-FileHash -LiteralPath $bacpacPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $manifest.Export.Sha256 -or
    (Get-Item -LiteralPath $bacpacPath).Length -ne $manifest.Export.Bytes) { throw 'Source BACPAC differs from sealed export.' }
$recovery = Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($recovery.databaseName -cne 'AyarlaPortfolio' -or $recovery.sqlServerName -cne 'ayarla-sql-9571-20261011' -or
    $recovery.subscriptionId -cne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or $recovery.resourceGroupName -cne 'rg-ayarla-portfolio-20261011') { throw 'Cloud target mismatch.' }
$cloudBuilder = [Data.SqlClient.SqlConnectionStringBuilder]::new()
$cloudBuilder['Data Source'] = 'tcp:ayarla-sql-9571-20261011.database.windows.net,1433'
$cloudBuilder['Initial Catalog'] = 'AyarlaPortfolio'
$cloudBuilder['User ID'] = $recovery.administratorLogin
$cloudBuilder['Password'] = $recovery.administratorPassword
$cloudBuilder['Encrypt'] = $true
$cloudBuilder['TrustServerCertificate'] = $false
$cloudBuilder['Pooling'] = $false
$cloudBuilder['Connect Timeout'] = 15
$cloudBuilder['ApplicationIntent'] = 'ReadOnly'
$cloudBuilder['Application Name'] = 'Ayarla.CloudCopy.Verification'
$cloud = [Data.SqlClient.SqlConnection]::new($cloudBuilder.ConnectionString)
$local = $null
function Q([string]$Name) { return '[' + $Name.Replace(']', ']]') + ']' }
function Open-CloudReadConnection {
    # A transient local DNS lookup is not a fingerprint mismatch. Retry only
    # DNS 11001, boundedly; authentication/firewall/TLS errors still fail closed.
    for ($attempt=0;$attempt -lt 3;$attempt++) {
        try {$cloud.Open();return} catch {
            $dnsFailure=$false; $cause=$_.Exception
            while ($null -ne $cause) {
                if (($cause -is [ComponentModel.Win32Exception] -and $cause.NativeErrorCode -eq 11001) -or
                    ($cause -is [Data.SqlClient.SqlException] -and $cause.Number -eq 11001)) {$dnsFailure=$true}
                $cause=$cause.InnerException
            }
            if (-not $dnsFailure -or $attempt -eq 2) {throw}
            Start-Sleep -Seconds 2
        }
    }
}
function Scalar($Connection, [string]$Query) {
    $command = $Connection.CreateCommand()
    $command.CommandText = $Query
    $command.CommandTimeout = 180
    try { return $command.ExecuteScalar() } finally { $command.Dispose() }
}
function Fingerprint($Connection, $Entry, [switch]$BusinessOnly) {
    $parts = @()
    foreach ($column in $Entry.Columns) {
        if ($BusinessOnly -and $column.Type -in @('timestamp','rowversion')) { continue }
        $name = Q $column.Name
        $parts += "CASE WHEN $name IS NULL THEN N'N|' ELSE N'V'+CONVERT(nvarchar(64),HASHBYTES('SHA2_256',CONVERT(varbinary(max),$name)),2)+N'|' END"
    }
    $qualified = (Q $Entry.Schema) + '.' + (Q $Entry.Table)
    $command = $Connection.CreateCommand()
    $command.CommandTimeout = 180
    $command.CommandText = "SELECT HASHBYTES('SHA2_256',CONCAT(CAST(N'baseline-v1|' AS nvarchar(max))," + ($parts -join ',') + ")) AS RowDigest FROM $qualified ORDER BY RowDigest;"
    $sha = [Security.Cryptography.SHA256]::Create()
    $rows = [long]0
    try {
        $reader = $command.ExecuteReader()
        try { while ($reader.Read()) { $bytes = [byte[]]$reader.GetValue(0); $null = $sha.TransformBlock($bytes,0,$bytes.Length,$null,0); $rows++ } }
        finally { $reader.Dispose() }
        $null = $sha.TransformFinalBlock([byte[]]@(),0,0)
        return [pscustomobject]@{Schema=$Entry.Schema;Table=$Entry.Table;Rows=$rows;ContentSha256=[Convert]::ToHexString($sha.Hash).ToLowerInvariant()}
    } finally { $sha.Dispose(); $command.Dispose() }
}
function Assert-Equal($Actual,$Expected,[string]$Phase) {
    if ($Actual.Rows -ne $Expected.Rows -or $Actual.ContentSha256 -cne $Expected.ContentSha256) { throw "$Phase fingerprint mismatch: $($Expected.Schema).$($Expected.Table)." }
}
function Assert-CloudColumns($Entry) {
    $command = $cloud.CreateCommand()
    $command.CommandText = 'SELECT c.name,ty.name,c.max_length,c.precision,c.scale,c.is_nullable FROM sys.columns c JOIN sys.types ty ON ty.user_type_id=c.user_type_id WHERE c.object_id=OBJECT_ID(@table) ORDER BY c.column_id;'
    $null = $command.Parameters.AddWithValue('@table', (Q $Entry.Schema)+'.'+(Q $Entry.Table))
    try {
        $reader = $command.ExecuteReader()
        $index = 0
        try {
            while ($reader.Read()) {
                if ($index -ge $Entry.Columns.Count) { throw 'Unexpected cloud column.' }
                $column = $Entry.Columns[$index++]
                if ($reader.GetString(0) -cne $column.Name -or $reader.GetString(1) -cne $column.Type -or
                    $reader.GetInt16(2) -ne $column.MaxLength -or $reader.GetByte(3) -ne $column.Precision -or
                    $reader.GetByte(4) -ne $column.Scale -or $reader.GetBoolean(5) -ne $column.Nullable) { throw 'Cloud column metadata differs from original.' }
            }
            if ($index -ne $Entry.Columns.Count) { throw 'Cloud columns missing.' }
        } finally { $reader.Dispose() }
    } finally { $command.Dispose() }
}
$sealPath = Join-Path $privateRoot 'cloud-baseline.private.json'
try {
    Open-CloudReadConnection
    if ((Scalar $cloud "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;") -ne 1) { throw 'Approved Azure SQL copy required.' }
    if ($VerifyCloudSealOnly) {
        $seal = Get-Content -LiteralPath $sealPath -Raw | ConvertFrom-Json
        if ($seal.Format -cne 'ayarla-verified-cloud-baseline-v1' -or $seal.SourceExportSha256 -cne $manifest.Export.Sha256 -or -not $seal.AllBusinessDataIdentical) { throw 'Verified cloud seal required.' }
        foreach ($entry in $manifest.Tables) {
            Assert-CloudColumns $entry
            $expected = @($seal.Tables | Where-Object {$_.Schema -ceq $entry.Schema -and $_.Table -ceq $entry.Table})
            if ($expected.Count -ne 1) { throw 'Cloud seal table mismatch.' }
            Assert-Equal (Fingerprint $cloud $entry) $expected[0] 'Cloud baseline'
        }
        [pscustomobject]@{CloudBaselineUnchanged=$true;Tables=$manifest.Tables.Count;LocalDatabaseConnected=$false;WriteOperations=0}
        return
    }
    if (Test-Path -LiteralPath $sealPath) { throw 'A cloud seal already exists. Use cloud-only verification; do not overwrite it.' }
    $localBuilder = [Data.SqlClient.SqlConnectionStringBuilder]::new()
    $localBuilder['Data Source'] = 'localhost\SQLEXPRESS'
    $localBuilder['Initial Catalog'] = 'Ayarla'
    $localBuilder['Integrated Security'] = $true
    $localBuilder['Pooling'] = $false
    $localBuilder['Connect Timeout'] = 15
    $localBuilder['ApplicationIntent'] = 'ReadOnly'
    $localBuilder['Application Name'] = 'Ayarla.Approved.ReadOnlyComparison'
    $local = [Data.SqlClient.SqlConnection]::new($localBuilder.ConnectionString)
    $local.Open()
    if ((Scalar $local "SELECT CASE WHEN DB_NAME()=N'Ayarla' AND CONVERT(nvarchar(128),SERVERPROPERTY('InstanceName'))=N'SQLEXPRESS' THEN 1 ELSE 0 END;") -ne 1) { throw 'Exact local read-only source required.' }
    $cloudTables = @()
    $regeneratedTables = @()
    foreach ($entry in $manifest.Tables) {
        Assert-Equal (Fingerprint $local $entry) $entry 'Original before comparison'
        Assert-CloudColumns $entry
        $cloudFull = Fingerprint $cloud $entry
        if ($cloudFull.Rows -ne $entry.Rows) { throw 'Imported row count differs from original.' }
        $versions = @($entry.Columns | Where-Object {$_.Type -in @('timestamp','rowversion')})
        if ($versions.Count -eq 0) { Assert-Equal $cloudFull $entry 'Imported business data' }
        else {
            Assert-Equal (Fingerprint $cloud $entry -BusinessOnly) (Fingerprint $local $entry -BusinessOnly) 'Imported business data'
            if ($cloudFull.ContentSha256 -cne $entry.ContentSha256) { $regeneratedTables += "$($entry.Schema).$($entry.Table)" }
        }
        $cloudTables += $cloudFull
    }
    foreach ($entry in $manifest.Tables) { Assert-Equal (Fingerprint $local $entry) $entry 'Original after comparison' }
    $result = [ordered]@{
        Format='ayarla-verified-cloud-baseline-v1';SourceExportSha256=$manifest.Export.Sha256
        VerifiedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');AllBusinessDataIdentical=$true
        OriginalBeforeAfterUnchanged=$true;SourceWriteOperations=0;CloudWriteOperations=0
        RegeneratedRowversionTables=$regeneratedTables;Tables=$cloudTables
    }
    [IO.File]::WriteAllText($sealPath,($result|ConvertTo-Json -Depth 7),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{BusinessDataIdentical=$true;OriginalUnchanged=$true;VerifiedTables=$cloudTables.Count;RegeneratedRowversionTables=$regeneratedTables.Count;WriteOperations=0}
} catch {
    # SQL errors may contain credentials or fixture rows: retain diagnostics only privately.
    [IO.File]::WriteAllText((Join-Path $privateRoot 'cloud-verify-error.private.json'),(@{Message=$_.Exception.Message}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    throw 'Copy verification stopped; inspect the ignored private diagnostic. No database writes were issued.'
} finally {
    if ($null -ne $local) { $local.Dispose() }
    $cloud.Dispose(); $cloudBuilder.Clear(); $recovery=$null
}
