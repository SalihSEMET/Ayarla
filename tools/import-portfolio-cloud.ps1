#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][string]$BaselineDirectory,
    [switch]$ConfirmCloudImport,
    [switch]$VerifyImportedOnly
)

# This release tool has no local SQL target, DROP, migration, seed or server start.
# Credentials stay in memory: never call SqlPackage with a password/connection
# string argument. Re-running an import against a non-empty target is refused.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
function Resolve-PrivateDirectory([string]$Path, [string]$Subdirectory) {
    $resolved = (Resolve-Path -LiteralPath $Path).Path
    $allowed = [IO.Path]::GetFullPath((Join-Path $repoRoot $Subdirectory)) + [IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Private input must be inside the dedicated ignored artifact directory.'
    }
    return $resolved
}
$privateRoot = Resolve-PrivateDirectory $PrivateDirectory 'artifacts/portfolio-release'
$baselineRoot = Resolve-PrivateDirectory $BaselineDirectory 'artifacts/cloud-baseline'
if ($ConfirmCloudImport -and $VerifyImportedOnly) { throw 'Choose import OR read-only verification.' }
$null = & git -C $repoRoot check-ignore -- 'artifacts/portfolio-release/probe' 'artifacts/cloud-baseline/probe'
if ($LASTEXITCODE -ne 0) { throw 'Private artifacts must be ignored.' }
$recovery = Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($recovery.subscriptionId -ne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or
    $recovery.sqlServerName -ne 'ayarla-sql-9571-20261011' -or
    $recovery.resourceGroupName -ne 'rg-ayarla-portfolio-20261011' -or
    $recovery.databaseName -cne 'AyarlaPortfolio' -or $recovery.location -ne 'swedencentral' -or
    $recovery.administratorLogin -ne 'ayarla_portfolio_admin') {
    throw 'Only the explicitly approved, separate Azure SQL release target is allowed.'
}
$manifest = Get-Content -LiteralPath (Join-Path $baselineRoot 'manifest.private.json') -Raw | ConvertFrom-Json
if ($manifest.Format -ne 'ayarla-private-baseline-v1' -or -not $manifest.SourceFingerprintsMatch -or
    $manifest.SourceWriteOperations -ne 0 -or $manifest.Export.File -ne 'Ayarla.private.bacpac') {
    throw 'A sealed private baseline manifest is required.'
}
$bacpacPath = Join-Path $baselineRoot 'Ayarla.private.bacpac'
if ((Get-FileHash -LiteralPath $bacpacPath -Algorithm SHA256).Hash.ToLowerInvariant() -cne $manifest.Export.Sha256 -or
    (Get-Item -LiteralPath $bacpacPath).Length -ne $manifest.Export.Bytes) {
    throw 'BACPAC content differs from the sealed baseline. No connection opened.'
}
$builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source'] = 'tcp:ayarla-sql-9571-20261011.database.windows.net,1433'
$builder['Initial Catalog'] = 'AyarlaPortfolio'
$builder['User ID'] = $recovery.administratorLogin
$builder['Password'] = $recovery.administratorPassword
$builder['Encrypt'] = $true
$builder['TrustServerCertificate'] = $false
$builder['Pooling'] = $false
$builder['Connect Timeout'] = 15
$builder['Application Name'] = 'Ayarla.CloudCopy.Import'
$connection = [System.Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
function Read-CloudTable([string]$Query) {
    $command = $connection.CreateCommand()
    $command.CommandText = $Query
    $command.CommandTimeout = 180
    try {
        $reader = $command.ExecuteReader()
        try {
            $table = [System.Data.DataTable]::new()
            $table.Load($reader)
            return ,$table
        } finally { $reader.Dispose() }
    } finally { $command.Dispose() }
}
function Assert-CloudIdentity {
    $identity = Read-CloudTable @'
SELECT DB_NAME() AS DatabaseName,CONVERT(int,SERVERPROPERTY('EngineEdition')) AS EngineEdition,
       CONVERT(nvarchar(128),DATABASEPROPERTYEX(DB_NAME(),'Edition')) AS Edition,
       (SELECT service_objective FROM sys.database_service_objectives WHERE database_id=DB_ID()) AS ServiceObjective;
'@
    if ($identity.Rows[0].DatabaseName -cne 'AyarlaPortfolio' -or $identity.Rows[0].EngineEdition -ne 5 -or
        $identity.Rows[0].Edition -ne 'Basic' -or $identity.Rows[0].ServiceObjective -ne 'Basic') {
        throw 'Target must be the approved Azure SQL Basic database. No import allowed.'
    }
}
function Q([string]$Name) { return '[' + $Name.Replace(']', ']]') + ']' }
function Verify-CloudFingerprints {
    $verified = 0
    foreach ($entry in $manifest.Tables) {
        $digestParts = @()
        foreach ($column in $entry.Columns) {
            $identifier = Q $column.Name
            $digestParts += "CASE WHEN $identifier IS NULL THEN N'N|' ELSE N'V'+CONVERT(nvarchar(64),HASHBYTES('SHA2_256',CONVERT(varbinary(max),$identifier)),2)+N'|' END"
        }
        $qualified = (Q $entry.Schema) + '.' + (Q $entry.Table)
        $command = $connection.CreateCommand()
        $command.CommandTimeout = 180
        $command.CommandText = "SELECT HASHBYTES('SHA2_256',CONCAT(CAST(N'baseline-v1|' AS nvarchar(max))," +
            ($digestParts -join ',') + ")) AS RowDigest FROM $qualified ORDER BY RowDigest;"
        $sha = [Security.Cryptography.SHA256]::Create()
        $rows = [long]0
        try {
            $reader = $command.ExecuteReader()
            try {
                while ($reader.Read()) {
                    $bytes = [byte[]]$reader.GetValue(0)
                    $null = $sha.TransformBlock($bytes, 0, $bytes.Length, $null, 0)
                    $rows++
                }
            } finally { $reader.Dispose() }
            $null = $sha.TransformFinalBlock([byte[]]@(), 0, 0)
            $hash = [Convert]::ToHexString($sha.Hash).ToLowerInvariant()
            if ($rows -ne $entry.Rows -or $hash -cne $entry.ContentSha256) {
                throw "Cloud fingerprint mismatch: $qualified. Do not release this copy."
            }
            $verified++
        } finally { $sha.Dispose(); $command.Dispose() }
    }
    return $verified
}
try {
    $connection.Open()
    Assert-CloudIdentity
    if ($VerifyImportedOnly) {
        $count = Verify-CloudFingerprints
        [pscustomobject]@{Target='Azure SQL / AyarlaPortfolio';VerifiedTables=$count;BaselineUnchanged=$true;WriteOperations=0}
        return
    }
    $objects = Read-CloudTable 'SELECT COUNT(*) AS Count FROM sys.objects WHERE is_ms_shipped=0;'
    if ($objects.Rows[0].Count -ne 0) { throw 'Cloud target is not empty. Import refused; do not drop or overwrite it.' }
    if (-not $ConfirmCloudImport) {
        [pscustomobject]@{Target='Azure SQL / AyarlaPortfolio';Empty=$true;BasicTier=$true;ImportPerformed=$false}
        return
    }
    $dacDirectory = Join-Path $repoRoot 'artifacts/tools/sqlpackage/.store/microsoft.sqlpackage/170.5.96/microsoft.sqlpackage/170.5.96/tools/net10.0/any'
    if (-not (Test-Path -LiteralPath (Join-Path $dacDirectory 'Microsoft.SqlServer.Dac.dll'))) {
        throw 'The reviewed Microsoft SqlPackage 170.5.96 library is required.'
    }
    if (-not ('Ayarla.CloudImport.LibraryResolver' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
namespace Ayarla.CloudImport {
    public static class LibraryResolver {
        public static void Register(string directory) {
            AssemblyLoadContext.Default.Resolving += (context, name) => {
                foreach (var sub in new[] { "", "runtimes/win/lib/net9.0" }) {
                    var path = Path.Combine(directory, sub, name.Name + ".dll");
                    if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
                }
                return null;
            };
        }
    }
}
'@
        [Ayarla.CloudImport.LibraryResolver]::Register($dacDirectory)
    }
    Add-Type -Path (Join-Path $dacDirectory 'Microsoft.SqlServer.Dac.dll')
    $services = [Microsoft.SqlServer.Dac.DacServices]::new($builder.ConnectionString)
    $specification = [Microsoft.SqlServer.Dac.DacAzureDatabaseSpecification]::new()
    $specification.Edition = [Microsoft.SqlServer.Dac.DacAzureEdition]::Basic
    $specification.ServiceObjective = 'Basic'
    $specification.MaximumSize = 2
    $cancellation = [Threading.CancellationTokenSource]::new([TimeSpan]::FromMinutes(20))
    $package = [Microsoft.SqlServer.Dac.BacPackage]::Load($bacpacPath)
    try {
        $connection.Close()
        Write-Host 'Importing the sealed BACPAC into the NEW Azure SQL Basic copy only. Local DB is not connected.'
        $services.ImportBacpac($package, 'AyarlaPortfolio', $specification, $cancellation.Token)
    } finally { $package.Dispose(); $cancellation.Dispose() }
    $connection.Open()
    Assert-CloudIdentity
    $count = Verify-CloudFingerprints
    $result = [ordered]@{Target='Azure SQL / AyarlaPortfolio';VerifiedTables=$count;BaselineUnchanged=$true;ImportedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');LocalDatabaseConnected=$false}
    [IO.File]::WriteAllText((Join-Path $privateRoot 'cloud-import.private.json'), ($result | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    [pscustomobject]$result
} catch {
    # Keep diagnostics private. Error output must not reveal a connection string,
    # credentials, copied account rows or the administrator's public IP.
    $failure = $_.Exception
    $messages = @()
    $numbers = @()
    while ($null -ne $failure) {
        $messages += $failure.Message
        if ($failure -is [System.Data.SqlClient.SqlException]) { $numbers += $failure.Number }
        $failure = $failure.InnerException
    }
    $privateLog = Join-Path $privateRoot 'cloud-import-error.private.json'
    [IO.File]::WriteAllText($privateLog, (@{ErrorNumbers=$numbers;Messages=$messages} | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    if ($numbers -contains 40615) {
        $match = [regex]::Match(($messages -join ' '), "Client with IP address '([0-9.]+)'")
        if ($match.Success) {
            $address = [Net.IPAddress]::Parse($match.Groups[1].Value)
            if ($address.AddressFamily -eq [Net.Sockets.AddressFamily]::InterNetwork -and $address.ToString() -ne '0.0.0.0') {
                [IO.File]::WriteAllText((Join-Path $privateRoot 'sql-client.private.json'), (@{IPv4=$address.ToString();Source='Azure SQL firewall error 40615'} | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
            }
        }
    }
    throw "Cloud operation stopped. SQL error numbers: $($numbers -join ','). Inspect the ignored private diagnostic locally; no automatic retry/drop is performed."
} finally {
    $connection.Dispose()
    $builder.Clear()
    $recovery = $null
}
