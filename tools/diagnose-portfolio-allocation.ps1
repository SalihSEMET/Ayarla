#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PrivateDirectory,
      [Parameter(Mandatory)][switch]$ConfirmCloudAcceptance)
# Targeted approved cloud allocation diagnostic. No local SQL or baseline DML.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (-not $ConfirmCloudAcceptance) { throw 'Cloud acceptance approval required.' }
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot=(Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release')+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Private ignored release directory required.' }
$state=Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($state.databaseName -cne 'AyarlaPortfolio' -or $state.sqlServerName -cne 'ayarla-sql-9571-20261011' -or $state.runtimeLogin -cne 'ayarla_demo_api') { throw 'Exact approved cloud target required.' }
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433'
$builder['Initial Catalog']='AyarlaPortfolio'; $builder['User ID']=$state.runtimeLogin; $builder['Password']=$state.runtimePassword
$builder['Encrypt']=$true; $builder['TrustServerCertificate']=$false; $builder['Pooling']=$false; $builder['Connect Timeout']=15
$connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString); $builder.Clear(); $state=$null
$hash=[Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
$allocated=$false; $clock=[Diagnostics.Stopwatch]::StartNew()
try {
    $connection.Open()
    $command=$connection.CreateCommand(); $command.CommandText='EXEC [demo].[CheckRuntime];'
    try { $null=$command.ExecuteNonQuery() } finally { $command.Dispose() }
    $command=$connection.CreateCommand(); $command.CommandText='EXEC [demo].[CreateVisit] @TokenHash;'; $command.CommandTimeout=120
    $null=$command.Parameters.Add('@TokenHash',[Data.SqlDbType]::Binary,32); $command.Parameters['@TokenHash'].Value=$hash
    try { $reader=$command.ExecuteReader(); try { $allocated=$reader.Read() } finally { $reader.Dispose() } } finally { $command.Dispose() }
    [pscustomobject]@{CloudAllocationSucceeded=$allocated;ElapsedSeconds=[math]::Round($clock.Elapsed.TotalSeconds,1);LocalDatabaseConnected=$false}
} catch {
    $errorRecord=$_; $exception=$_.Exception
    while ($null -ne $exception.InnerException) { $exception=$exception.InnerException }
    $items=@()
    if ($exception -is [Data.SqlClient.SqlException]) {
        $items=@($exception.Errors|ForEach-Object {[pscustomobject]@{Number=$_.Number;State=$_.State;Class=$_.Class;Procedure=$_.Procedure;LineNumber=$_.LineNumber;Message=$_.Message}})
    }
    [IO.File]::WriteAllText((Join-Path $privateRoot 'allocation-diagnostic.private.json'),(@{ExceptionType=$exception.GetType().FullName;Message=$exception.Message;Errors=$items;ElapsedSeconds=$clock.Elapsed.TotalSeconds}|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{CloudAllocationSucceeded=$false;ExceptionType=$exception.GetType().Name;SqlErrors=@($items|Select-Object Number,State,Class,Procedure,LineNumber);ElapsedSeconds=[math]::Round($clock.Elapsed.TotalSeconds,1);LocalDatabaseConnected=$false}|ConvertTo-Json -Depth 5
} finally {
    if ($allocated) {
        $command=$connection.CreateCommand(); $command.CommandText='EXEC [demo].[EndVisit] @TokenHash;'
        $null=$command.Parameters.Add('@TokenHash',[Data.SqlDbType]::Binary,32); $command.Parameters['@TokenHash'].Value=$hash
        try { $null=$command.ExecuteNonQuery() } finally { $command.Dispose() }
    }
    $connection.Dispose(); [Array]::Clear($hash,0,$hash.Length)
}
