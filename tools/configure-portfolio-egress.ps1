#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][switch]$ConfirmDatabaseEgressAllowlist
)

# Explicitly approved 161 individual ACA egress addresses, ONLY in the cloud
# AyarlaPortfolio database. No server/master rule, broad range, local SQL,
# application data write, schema change or credential output is allowed here.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $ConfirmDatabaseEgressAllowlist) { throw 'Explicit database-only egress approval required.' }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot = (Resolve-Path -LiteralPath $PrivateDirectory).Path
if (-not $privateRoot.StartsWith((Join-Path $repoRoot 'artifacts/portfolio-release') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Ignored private release directory required.'
}
$state = Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw | ConvertFrom-Json
if ($state.subscriptionId -cne '9571f29c-2f3a-4530-8641-0fa28a766a10' -or
    $state.resourceGroupName -cne 'rg-ayarla-portfolio-20261011' -or
    $state.sqlServerName -cne 'ayarla-sql-9571-20261011' -or $state.databaseName -cne 'AyarlaPortfolio') {
    throw 'Exact reviewed cloud target required.'
}
$env:AZURE_CONFIG_DIR = Join-Path $repoRoot 'artifacts/cloud-auth/azure'
$env:AZURE_CORE_COLLECT_TELEMETRY = 'no'
$env:AZ_INSTALLER = 'ZIP'
$azure = Join-Path $repoRoot 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
$appId = '/subscriptions/9571f29c-2f3a-4530-8641-0fa28a766a10/resourceGroups/rg-ayarla-portfolio-20261011/providers/Microsoft.App/containerApps/ayarla-api-20261011'
$json = & $azure -IBm azure.cli rest --method get --url ("https://management.azure.com$appId" + '?api-version=2025-01-01') --query '{id:id,ips:properties.outboundIpAddresses}' -o json
if ($LASTEXITCODE -ne 0) { throw 'ACA egress metadata read failed.' }
$app = ($json -join [Environment]::NewLine) | ConvertFrom-Json
$ips = @($app.ips | Sort-Object -Unique)
if ($app.id -ine $appId -or $ips.Count -ne 161 -or @($app.ips).Count -ne 161) {
    throw 'ACA IP list differs from the explicitly approved 161-address scope. Obtain new approval.'
}
foreach ($value in $ips) {
    $ip = [Net.IPAddress]::Parse($value); $bytes = $ip.GetAddressBytes()
    if ($ip.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or $ip.ToString() -cne $value -or
        $bytes[0] -in @(0,10,127) -or ($bytes[0] -eq 192 -and $bytes[1] -eq 168) -or
        ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31) -or
        ($bytes[0] -eq 100 -and $bytes[1] -ge 64 -and $bytes[1] -le 127) -or
        ($bytes[0] -eq 169 -and $bytes[1] -eq 254) -or $bytes[0] -ge 224) {
        throw 'Only individual public IPv4 addresses are allowed.'
    }
}
$proofPath = Join-Path $privateRoot 'database-egress.private.json'
if (Test-Path -LiteralPath $proofPath) {
    $prior = Get-Content -LiteralPath $proofPath -Raw | ConvertFrom-Json
    if ($prior.AppId -ine $appId -or $prior.Database -cne 'AyarlaPortfolio' -or
        (($prior.Addresses -join '|') -cne ($ips -join '|'))) { throw 'Existing approved IP proof differs. Refusing to replace it.' }
}
$proof = [ordered]@{Format='ayarla-database-egress-v1';AppId=$appId;Database='AyarlaPortfolio';Addresses=$ips;Completed=$false}
[IO.File]::WriteAllText($proofPath,($proof|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new()
$builder['Data Source'] = 'tcp:ayarla-sql-9571-20261011.database.windows.net,1433'
$builder['Initial Catalog'] = 'AyarlaPortfolio'
$builder['User ID'] = $state.administratorLogin
$builder['Password'] = $state.administratorPassword
$builder['Encrypt'] = $true; $builder['TrustServerCertificate'] = $false
$builder['Pooling'] = $false; $builder['Connect Timeout'] = 15
$builder['Application Name'] = 'Ayarla.Approved.DatabaseEgress'
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$builder.Clear()
function Read-Rules {
    $command = $connection.CreateCommand()
    $command.CommandText = 'SELECT name,start_ip_address,end_ip_address FROM sys.database_firewall_rules;'
    $rules = @{}
    try {
        $reader = $command.ExecuteReader()
        try { while ($reader.Read()) { $rules[$reader.GetString(0)] = @($reader.GetString(1),$reader.GetString(2)) } }
        finally { $reader.Dispose() }
    } finally { $command.Dispose() }
    return $rules
}
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandText = "SELECT CASE WHEN DB_NAME()=N'AyarlaPortfolio' AND CONVERT(int,SERVERPROPERTY('EngineEdition'))=5 THEN 1 ELSE 0 END;"
    try { if ($command.ExecuteScalar() -ne 1) { throw 'Exact Azure SQL copy required.' } } finally { $command.Dispose() }
    $rules = Read-Rules
    $expected = @{}
    for ($i=0; $i -lt $ips.Count; $i++) { $expected[('portfolio-api-egress-{0:D3}' -f $i)] = $ips[$i] }
    foreach ($name in $rules.Keys) {
        if (-not $expected.ContainsKey($name) -or $rules[$name][0] -cne $expected[$name] -or $rules[$name][1] -cne $expected[$name]) {
            throw 'Unreviewed database firewall rule exists. Refusing to change or overwrite rules.'
        }
    }
    foreach ($name in ($expected.Keys | Sort-Object)) {
        if ($rules.ContainsKey($name)) { continue }
        $command = $connection.CreateCommand()
        $command.CommandTimeout = 30
        $command.CommandText = 'EXEC sys.sp_set_database_firewall_rule @name=@ruleName, @start_ip_address=@ip, @end_ip_address=@ip;'
        $null = $command.Parameters.Add('@ruleName',[Data.SqlDbType]::NVarChar,128)
        $null = $command.Parameters.Add('@ip',[Data.SqlDbType]::VarChar,50)
        $command.Parameters['@ruleName'].Value = $name
        $command.Parameters['@ip'].Value = $expected[$name]
        try { $null = $command.ExecuteNonQuery() } finally { $command.Dispose() }
    }
    $rules = Read-Rules
    if ($rules.Count -ne 161) { throw 'Final database firewall rule count differs.' }
    foreach ($name in $expected.Keys) {
        if (-not $rules.ContainsKey($name) -or $rules[$name][0] -cne $expected[$name] -or $rules[$name][1] -cne $expected[$name]) {
            throw 'Final individual-address verification failed.'
        }
    }
    $proof.Completed=$true
    $proof.CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O')
    [IO.File]::WriteAllText($proofPath,($proof|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Database='AyarlaPortfolio';IndividualDatabaseRules=161;ServerRulesChanged=0;BaselineDataWrites=0;LocalDatabaseConnected=$false}
} catch {
    [IO.File]::WriteAllText((Join-Path $privateRoot 'database-egress-error.private.json'),(@{Message=$_.Exception.Message}|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    throw 'Database-only egress setup stopped; inspect the private diagnostic. No local or baseline writes were made.'
} finally { $connection.Dispose(); $state=$null }
