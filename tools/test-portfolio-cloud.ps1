#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PrivateDirectory,
    [Parameter(Mandatory)][string]$BaselineDirectory,
    [Parameter(Mandatory)][switch]$ConfirmCloudAcceptance,
    [switch]$BoundaryChecksOnly
)
# ONLY the explicitly approved restricted cloud acceptance story. Never starts
# a local server or connects to local SQL. Fixture credentials, capabilities,
# mailbox contents and JWTs stay in memory/private diagnostics, never stdout.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $ConfirmCloudAcceptance) { throw 'Cloud acceptance approval required.' }
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$privateRoot = (Resolve-Path -LiteralPath $PrivateDirectory).Path
$baselineRoot = (Resolve-Path -LiteralPath $BaselineDirectory).Path
foreach ($entry in @(@($privateRoot,'artifacts/portfolio-release'),@($baselineRoot,'artifacts/cloud-baseline'))) {
    if (-not $entry[0].StartsWith((Join-Path $repoRoot $entry[1])+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Private ignored artifact directories required.' }
}
$apiOrigin = 'https://ayarla-api-20261011.jollypebble-6ce2dbf6.swedencentral.azurecontainerapps.io'
$clientOrigin = 'https://ayarla-portfolio-demo-e1v9ayquk-salihs-projects-9f34cfc7.vercel.app'
$params = Get-Content -LiteralPath (Join-Path $privateRoot 'api.parameters.private.json') -Raw | ConvertFrom-Json
if ($params.parameters.publishPublic.value -or $params.parameters.appName.value -cne 'ayarla-api-20261011' -or $params.parameters.clientOrigin.value -cne $clientOrigin) { throw 'Reviewed restricted deployment required.' }
$params=$null
$fixture = Get-Content -LiteralPath (Join-Path $baselineRoot 'demo-dataset.json') -Raw | ConvertFrom-Json
$accounts = Get-Content -LiteralPath (Join-Path $baselineRoot 'demo-accounts.md') -Raw
$passwordMatch = [regex]::Match($accounts,'(?m)parola:\s*`([^`]+)`')
if (-not $passwordMatch.Success -or @($fixture.businesses).Count -ne 8) { throw 'Preserved 8-business fixture required.' }
$password=$passwordMatch.Groups[1].Value
$customers=@($accounts -split '\r?\n' | Where-Object {$_ -match '^\|\s*Müşteri\s*\|' -and $_ -match '@'} | ForEach-Object {($_ -split '\|')[4].Trim()})
if ($customers.Count -lt 1 -or @($customers | Where-Object {$_ -notmatch '@[^@]+\.test$'}).Count) { throw 'Fictional customer fixture required.' }
$owner=$fixture.businesses[0]
if ($owner.ownerEmail -notmatch '@[^@]+\.test$') { throw 'Fictional owner fixture required.' }
$checks=[Collections.Generic.List[object]]::new()
$visits=[Collections.Generic.List[string]]::new()
$phase='preflight'; $lastResponse=$null; $success=$false; $busyRetries=0
$reportStem=if ($BoundaryChecksOnly) {'cloud-boundaries'} else {'cloud-acceptance'}
function Assert-Story([bool]$Condition,[string]$Name) {
    if (-not $Condition) { throw "Cloud acceptance failed: $Name." }
    $checks.Add([pscustomobject]@{Check=$Name;Passed=$true})
    Write-Output ([pscustomobject]@{Check=$Name;Passed=$true})
}
function Request([string]$Method,[string]$Path,[string]$Capability='', [string]$Jwt='', $Body=$null, [hashtable]$ExtraHeaders=@{}) {
    if (-not $Path.StartsWith('/') -or $Path.Contains('://')) { throw 'Exact API origin only.' }
    $headers=@{Accept='application/json';Origin=$clientOrigin}
    if ($Capability) { $headers['X-Ayarla-Demo-Session']=$Capability }
    if ($Jwt) { $headers.Authorization='Bearer '+$Jwt }
    foreach ($key in $ExtraHeaders.Keys) { $headers[$key]=$ExtraHeaders[$key] }
    $arguments=@{Uri=$apiOrigin+$Path;Method=$Method;Headers=$headers;TimeoutSec=150;MaximumRedirection=0;SkipHttpErrorCheck=$true;ErrorAction='Stop'}
    if ($null -ne $Body) { $arguments.Body=ConvertTo-Json -InputObject $Body -Depth 12 -Compress; $arguments.ContentType='application/json' }
    $r=Invoke-WebRequest @arguments
    $data=$null
    if ([string]$r.Headers['Content-Type'] -match 'json' -and $r.RawContentLength -gt 0) { $data=$r.Content|ConvertFrom-Json }
    # Retain bounded non-JSON gateway diagnostics privately too. Never stdout.
    $rawDiagnostic=if ($null -eq $data -and $r.RawContentLength -gt 0) { ([string]$r.Content).Substring(0,[Math]::Min(4096,([string]$r.Content).Length)) } else { $null }
    $script:lastResponse=[pscustomobject]@{Status=[int]$r.StatusCode;Path=$Path;ContentType=[string]$r.Headers['Content-Type'];Data=$data;NonJsonDiagnostic=$rawDiagnostic}
    return [pscustomobject]@{Status=[int]$r.StatusCode;Data=$data;Headers=$r.Headers;Bytes=$r.RawContentLength}
}
function Json-Ok($Response,[string]$Name) { Assert-Story ($Response.Status -eq 200 -and $null -ne $Response.Data) $Name }
function Allocate-Visit {
    $response=Request 'POST' '/api/demo/visits'
    # Retry ONLY the controller's explicit rolled-back busy/capacity response,
    # never a network timeout/500 or an application mutation. One bounded retry.
    if ($response.Status -eq 503 -and $null -ne $response.Data -and
        $response.Data.PSObject.Properties.Name -contains 'detail' -and
        $response.Data.detail -ceq 'Demo şu an dolu. Biraz sonra tekrar dene.' -and
        [string]$response.Headers['Retry-After'] -ceq '60') {
        $script:busyRetries++
        Write-Information 'Cloud visit allocation busy; observing Retry-After: 60 once.' -InformationAction Continue
        Start-Sleep -Seconds 60
        $response=Request 'POST' '/api/demo/visits'
    }
    return $response
}
function Mailbox($Response) { return @($Response.Data | Where-Object {$null -ne $_}) }
function Open-CloudReadConnection($Connection) {
    for ($attempt=0;$attempt -lt 3;$attempt++) {
        try {$Connection.Open();return} catch {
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
function New-RuntimeConnection {
    $settings=Get-Content -LiteralPath (Join-Path $privateRoot 'api.parameters.private.json') -Raw|ConvertFrom-Json
    $builder=[Data.SqlClient.SqlConnectionStringBuilder]::new($settings.parameters.runtimeSqlConnection.value)
    if ($builder.DataSource -cne 'tcp:ayarla-sql-9571-20261011.database.windows.net,1433' -or $builder.InitialCatalog -cne 'AyarlaPortfolio' -or $builder.UserID -cne 'ayarla_demo_api') { throw 'Exact restricted cloud SQL connection required.' }
    $builder.Pooling=$false
    try { return [Data.SqlClient.SqlConnection]::new($builder.ConnectionString) } finally { $builder.Clear(); $settings=$null }
}
function Lease([string]$Capability) {
    $connection=New-RuntimeConnection; Open-CloudReadConnection $connection; $command=$connection.CreateCommand()
    $command.CommandText='EXEC demo.FindVisit @TokenHash;'
    $bytes=[Convert]::FromBase64String($Capability.Replace('-','+').Replace('_','/')+'=')
    $null=$command.Parameters.Add('@TokenHash',[Data.SqlDbType]::Binary,32); $command.Parameters['@TokenHash'].Value=[Security.Cryptography.SHA256]::HashData($bytes)
    try { $reader=$command.ExecuteReader(); try {
        if (-not $reader.Read()) { throw 'Active cloud visit required.' }
        $slot=$reader.GetInt32(1); if ($slot -lt 1 -or $slot -gt 8) { throw 'Reviewed slot required.' }
        return [pscustomobject]@{Id=$reader.GetGuid(0);Slot=$slot;Schema=('demo_s{0:D2}_dbo' -f $slot)}
    } finally {$reader.Dispose()} } finally {$command.Dispose();$connection.Dispose()}
}
function RuntimeScalar([string]$Sql,[Nullable[Guid]]$WorkspaceId=$null) {
    $connection=New-RuntimeConnection; Open-CloudReadConnection $connection; $command=$connection.CreateCommand()
    $command.CommandTimeout=120
    try {
        if ($null -ne $WorkspaceId) {
            $command.CommandText="EXEC sys.sp_set_session_context @key=N'demo_workspace_id',@value=@workspace;"
            $null=$command.Parameters.Add('@workspace',[Data.SqlDbType]::UniqueIdentifier);$command.Parameters['@workspace'].Value=$WorkspaceId
            $null=$command.ExecuteNonQuery(); $command.Parameters.Clear()
        }
        $command.CommandText=$Sql; return $command.ExecuteScalar()
    } finally {$command.Dispose();$connection.Dispose()}
}
function CloudMetadataScalar([string]$Sql) {
    # Administrator is used ONLY to inspect policy metadata; never by the API.
    # A runtime principal may intentionally lack visibility of policy objects.
    if (-not $Sql.StartsWith('SELECT COUNT(*) FROM sys.security_', [StringComparison]::Ordinal)) {throw 'Read-only security metadata query required.'}
    $recovery=Get-Content -LiteralPath (Join-Path $privateRoot 'recovery.private.json') -Raw|ConvertFrom-Json
    if ($recovery.sqlServerName -cne 'ayarla-sql-9571-20261011' -or $recovery.databaseName -cne 'AyarlaPortfolio') {throw 'Exact cloud metadata target required.'}
    $builder=[Data.SqlClient.SqlConnectionStringBuilder]::new()
    $builder['Data Source']='tcp:ayarla-sql-9571-20261011.database.windows.net,1433'; $builder['Initial Catalog']='AyarlaPortfolio'
    $builder['User ID']=$recovery.administratorLogin; $builder['Password']=$recovery.administratorPassword
    $builder['Encrypt']=$true; $builder['TrustServerCertificate']=$false; $builder['Pooling']=$false; $builder['ApplicationIntent']='ReadOnly'
    $connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString); $builder.Clear();$recovery=$null
    $command=$connection.CreateCommand(); $command.CommandText=$Sql
    try {Open-CloudReadConnection $connection; return $command.ExecuteScalar()} finally {$command.Dispose();$connection.Dispose()}
}
function Hub-Send($Socket,$Message) {
    $bytes=[Text.Encoding]::UTF8.GetBytes(($Message|ConvertTo-Json -Depth 8 -Compress)+[char]30)
    $cts=[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(15))
    try {$null=$Socket.SendAsync([ArraySegment[byte]]::new($bytes),[Net.WebSockets.WebSocketMessageType]::Text,$true,$cts.Token).GetAwaiter().GetResult()}
    finally {$cts.Dispose()}
}
function Hub-Read($Socket,[int]$TimeoutSeconds=15,[switch]$AllowIdleTimeout) {
    $cts=[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds($TimeoutSeconds))
    $buffer=[byte[]]::new(16384); $stream=[IO.MemoryStream]::new()
    try {
        do {
            $received=$Socket.ReceiveAsync([ArraySegment[byte]]::new($buffer),$cts.Token).GetAwaiter().GetResult()
            if ($received.MessageType -ne [Net.WebSockets.WebSocketMessageType]::Text) {throw 'Expected a text hub frame.'}
            $stream.Write($buffer,0,$received.Count)
            if ($stream.Length -gt 131072) {throw 'Bounded hub frame exceeded.'}
        } while (-not $received.EndOfMessage)
        return @([Text.Encoding]::UTF8.GetString($stream.ToArray()).Split([char]30)|Where-Object {$_}|ForEach-Object {$_|ConvertFrom-Json})
    } catch {
        # Only the explicitly bounded no-event observation permits idle timeout.
        # Inspect every cause: a cancellation may wrap a deeper socket error.
        $canceled=$false; $cause=$_.Exception
        while ($null -ne $cause) {
            if ($cause -is [OperationCanceledException]) {$canceled=$true}
            $cause=$cause.InnerException
        }
        if ($AllowIdleTimeout -and $cts.IsCancellationRequested -and $canceled) {return @()}
        throw
    } finally {$stream.Dispose();$cts.Dispose()}
}
function Hub-Open([string]$Jwt) {
    # Exercise the browser handshake: validated JWT query, no capability header.
    # This credential-bearing URL and errors are never written to stdout.
    $socket=[Net.WebSockets.ClientWebSocket]::new()
    $socket.Options.SetRequestHeader('Origin',$clientOrigin)
    $cts=[Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(20))
    try {
        $uri=[Uri]::new($apiOrigin.Replace('https://','wss://')+'/hubs/chat?access_token='+[Uri]::EscapeDataString($Jwt))
        # PowerShell can emit the internal VoidTaskResult from .NET Task calls.
        # Suppress it so this helper returns exactly one ClientWebSocket.
        $null=$socket.ConnectAsync($uri,$cts.Token).GetAwaiter().GetResult()
        Hub-Send $socket @{protocol='json';version=1}
        $handshake=@(Hub-Read $socket)
        if ($handshake.Count -ne 1 -or @($handshake[0].PSObject.Properties).Count -ne 0) {throw 'Hub handshake rejected.'}
        return $socket
    } catch {$socket.Dispose();throw} finally {$cts.Dispose()}
}
function Hub-Invoke($Socket,[string]$Target,[object[]]$Arguments) {
    $id=[Guid]::NewGuid().ToString('N'); $frames=[Collections.Generic.List[object]]::new()
    Hub-Send $Socket @{type=1;invocationId=$id;target=$Target;arguments=$Arguments}
    for ($frame=0;$frame -lt 8;$frame++) {
        foreach($packet in @(Hub-Read $Socket)) {
            $frames.Add($packet)
            if ($packet.type -eq 3 -and $packet.invocationId -ceq $id) {
                if ($packet.PSObject.Properties.Name -contains 'error') {throw 'Hub invocation rejected.'}
                return $frames.ToArray()
            }
        }
    }
    throw 'Hub invocation completion missing.'
}
function Invoke-BoundaryStory {
    $script:phase='cloud-catalog-media-boundaries'
    $businesses=@($catalogA.Data.items)
    if ($businesses.Count -ne 8) {throw 'Eight catalog items required.'}
    foreach ($business in $businesses) {
        $logoPath=[string]$business.logoUrl
        if (-not $logoPath.StartsWith('/api/marketplace/media/',[StringComparison]::Ordinal)) {throw 'Reviewed API media path required.'}
        $logo=Request 'GET' $logoPath $a
        Assert-Story ($logo.Status -eq 200 -and $logo.Bytes -gt 1000 -and [string]$logo.Headers['Content-Type'] -match '^image/') ('catalog-logo-readable-'+$business.businessId)
    }
    $script:phase='cloud-rls-and-role-boundaries'
    $manifest=Get-Content -LiteralPath (Join-Path $baselineRoot 'manifest.private.json') -Raw|ConvertFrom-Json
    $tables=@($manifest.Tables|Where-Object {$_.Schema -in @('dbo','ops') -and $_.Table -cne '__EFMigrationsHistory'})
    if ($tables.Count -ne 43) {throw 'Exact application table inventory required.'}
    $counts=@($tables|ForEach-Object {
        $schema=('demo_s{0:D2}_{1}' -f $leaseA.Slot,$_.Schema)
        'SELECT COUNT_BIG(*) AS n FROM ['+$schema+'].['+$_.Table.Replace(']',']]')+']'
    })
    $sum='SELECT SUM(n) FROM ('+($counts -join ' UNION ALL ')+') AS protected_rows;'
    Assert-Story ((RuntimeScalar $sum $leaseB.Id) -eq 0 -and (RuntimeScalar $sum) -eq 0) 'all-43-tables-cross-and-unbound-reads-empty'
    $schemaOps=$leaseA.Schema.Replace('_dbo','_ops')
    $schemaList="N'$($leaseA.Schema)',N'$schemaOps'"
    $policyCount=CloudMetadataScalar ("SELECT COUNT(*) FROM sys.security_policies WHERE is_enabled=1 AND SCHEMA_NAME(schema_id) IN ($schemaList);")
    $predicates=CloudMetadataScalar ("SELECT COUNT(*) FROM sys.security_predicates p JOIN sys.security_policies s ON s.object_id=p.object_id WHERE s.is_enabled=1 AND SCHEMA_NAME(s.schema_id) IN ($schemaList);")
    Assert-Story ($policyCount -eq 43 -and $predicates -eq 129) 'all-43-enabled-filter-and-write-block-policies'
    $ownerBody=@{email=$owner.ownerEmail;password=$password;tenantId=$owner.tenantId}
    $oa=Request 'POST' '/api/auth/login' $a '' $ownerBody; $ob=Request 'POST' '/api/auth/login' $b '' $ownerBody
    Assert-Story ($oa.Status -eq 200 -and $ob.Status -eq 200) 'boundary-owner-sessions'
    $ea=Request 'POST' '/api/auth/login' $a '' @{email=$owner.employees[0].email;password=$password;tenantId=$owner.tenantId}
    $eb=Request 'POST' '/api/auth/login' $b '' @{email=$owner.employees[0].email;password=$password;tenantId=$owner.tenantId}
    $ca=Request 'POST' '/api/auth/login' $a '' @{email=$customers[0];password=$password}
    Assert-Story ($ea.Status -eq 200 -and $eb.Status -eq 200 -and $ca.Status -eq 200) 'boundary-employee-and-customer-sessions'
    $forbiddenEmployee=Request 'GET' '/api/attendance/qr' $a $ea.Data.accessToken
    $forbiddenCustomer=Request 'GET' '/api/attendance/qr' $a $ca.Data.accessToken
    Assert-Story ($forbiddenEmployee.Status -eq 403 -and $forbiddenCustomer.Status -eq 403) 'owner-only-qr-denies-other-roles'
    $crossRefresh=Request 'POST' '/api/auth/refresh' $b '' @{refreshToken=$oa.Data.refreshToken;refreshAttemptId=[Guid]::NewGuid()}
    Assert-Story ($crossRefresh.Status -in @(400,401)) 'cross-visit-refresh-token-rejected'
    $ownRefresh=Request 'POST' '/api/auth/refresh' $a '' @{refreshToken=$oa.Data.refreshToken;refreshAttemptId=[Guid]::NewGuid()}
    Assert-Story ($ownRefresh.Status -eq 200) 'own-visit-refresh-token-valid'
    $script:phase='cloud-qr-isolation'
    $shiftsBefore=Request 'GET' '/api/attendance/me/shifts' $b $eb.Data.accessToken
    $qr=Request 'GET' '/api/attendance/qr' $a $oa.Data.accessToken
    Json-Ok $qr 'owner-qr-in-own-visit'
    $scanOther=Request 'POST' '/api/attendance/scan' $b $eb.Data.accessToken @{token=$qr.Data.token}
    Assert-Story ($scanOther.Status -in @(400,403)) 'cross-visit-qr-rejected'
    $scanOwn=Request 'POST' '/api/attendance/scan' $a $ea.Data.accessToken @{token=$qr.Data.token}
    Assert-Story ($scanOwn.Status -eq 200) 'own-visit-qr-scan-valid'
    $shiftsAfter=Request 'GET' '/api/attendance/me/shifts' $b $eb.Data.accessToken
    Assert-Story ($shiftsBefore.Status -eq 200 -and $shiftsAfter.Status -eq 200 -and
        ($shiftsBefore.Data|ConvertTo-Json -Depth 8 -Compress) -ceq ($shiftsAfter.Data|ConvertTo-Json -Depth 8 -Compress)) 'attendance-mutation-isolated'
    $script:phase='cloud-websocket-isolation'
    $conversationsA=Request 'GET' '/api/chat/conversations' $a $oa.Data.accessToken
    $conversationsB=Request 'GET' '/api/chat/conversations' $b $ob.Data.accessToken
    $conversation=@($conversationsA.Data)[0].conversationId
    Assert-Story ($conversationsA.Status -eq 200 -and $conversationsB.Status -eq 200 -and
        @($conversationsB.Data|Where-Object {$_.conversationId -eq $conversation}).Count -eq 1) 'same-fixture-conversation-in-separate-visits'
    $sa=$null;$sb=$null
    try {
        $sa=Hub-Open $oa.Data.accessToken; $sb=Hub-Open $ob.Data.accessToken
        if ($sa -isnot [Net.WebSockets.ClientWebSocket] -or $sb -isnot [Net.WebSockets.ClientWebSocket]) {throw 'Exactly one client socket per visit required.'}
        Assert-Story ($sa.State -eq 'Open' -and $sb.State -eq 'Open') 'browser-style-jwt-only-websocket-handshakes'
        $null=Hub-Invoke $sa 'JoinConversation' @($conversation)
        $null=Hub-Invoke $sb 'JoinConversation' @($conversation)
        $body='Cloud boundary acceptance '+[Guid]::NewGuid().ToString('N')
        $frames=@(Hub-Invoke $sa 'SendMessage' @($conversation,@{clientMessageId=[Guid]::NewGuid();body=$body}))
        Assert-Story (@($frames|Where-Object {$_.PSObject.Properties.Name -contains 'target' -and $_.target -ceq 'ConversationChanged'}).Count -eq 1) 'own-visit-chat-realtime-event'
        $leaked=$false; $deadline=[Diagnostics.Stopwatch]::StartNew()
        while ($deadline.Elapsed.TotalSeconds -lt 5) {
            $remaining=[Math]::Max(1,[int][Math]::Ceiling(5-$deadline.Elapsed.TotalSeconds))
            $packets=@(Hub-Read $sb $remaining -AllowIdleTimeout)
            if ($packets.Count -eq 0) {break}
            foreach($packet in $packets) {if ($packet.PSObject.Properties.Name -contains 'target' -and $packet.target -ceq 'ConversationChanged') {$leaked=$true}}
        }
        Assert-Story (-not $leaked) 'other-visit-no-chat-event-in-bounded-window'
        $path='/api/chat/conversations/'+$conversation+'/messages'
        $ma=Request 'GET' $path $a $oa.Data.accessToken; $mb=Request 'GET' $path $b $ob.Data.accessToken
        Assert-Story ($ma.Status -eq 200 -and $mb.Status -eq 200 -and
            @($ma.Data|Where-Object {$_.body -ceq $body}).Count -eq 1 -and @($mb.Data|Where-Object {$_.body -ceq $body}).Count -eq 0) 'chat-message-database-isolated'
    } finally {if ($null -ne $sa){$sa.Abort();$sa.Dispose()};if ($null -ne $sb){$sb.Abort();$sb.Dispose()}}
    $script:phase='cloud-forwarding-and-cache-boundaries'
    $forwarded=Request 'GET' '/health/ready' '' '' $null @{'X-Forwarded-Proto'='http';'X-Forwarded-For'='203.0.113.99';'X-Forwarded-Host'='untrusted.invalid'}
    Assert-Story ($forwarded.Status -eq 200 -and -not $forwarded.Headers.ContainsKey('Location')) 'spoofed-forwarding-does-not-redirect-health'
    Assert-Story ([string]$catalogA.Headers['Cache-Control'] -match 'no-store') 'private-visitor-catalog-not-cacheable'
}
try {
    $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $baselineRoot -VerifyCloudSealOnly
    $health=Request 'GET' '/health/ready'; Json-Ok $health 'cloud-readiness'
    $status=Request 'GET' '/api/demo/status'; Assert-Story ($status.Status -eq 200 -and $status.Data.enabled) 'api-demo-mode'
    $missing=Request 'GET' '/api/discovery/businesses'; Assert-Story ($missing.Status -eq 409) 'missing-capability-fails-closed'
    $cors=Request 'OPTIONS' '/api/demo/visits' '' '' $null @{'Access-Control-Request-Method'='POST'}
    Assert-Story ($cors.Status -eq 204 -and [string]$cors.Headers['Access-Control-Allow-Origin'] -ceq $clientOrigin) 'exact-frontend-cors'
    $badCors=Request 'OPTIONS' '/api/demo/visits' '' '' $null @{Origin='https://untrusted.invalid';'Access-Control-Request-Method'='POST'}
    Assert-Story (-not $badCors.Headers.ContainsKey('Access-Control-Allow-Origin')) 'unapproved-origin-not-allowed'

    $phase='two-visitor-allocation'
    $allocationA=Allocate-Visit; Json-Ok $allocationA 'visitor-a-allocation'
    $a=$allocationA.Data.capability; $visits.Add($a)
    $allocationB=Allocate-Visit; Json-Ok $allocationB 'visitor-b-allocation'
    $b=$allocationB.Data.capability; $visits.Add($b)
    Assert-Story ($a -cne $b -and $a.Length -eq 43 -and $b.Length -eq 43) 'distinct-visitor-capabilities'
    $leaseA=Lease $a; $leaseB=Lease $b
    $own=RuntimeScalar ("SELECT COUNT_BIG(*) FROM ["+$leaseA.Schema+"].[Users];") $leaseA.Id
    $crossRows=RuntimeScalar ("SELECT COUNT_BIG(*) FROM ["+$leaseA.Schema+"].[Users];") $leaseB.Id
    $unbound=RuntimeScalar ("SELECT COUNT_BIG(*) FROM ["+$leaseA.Schema+"].[Users];")
    Assert-Story ($own -eq 89 -and $crossRows -eq 0 -and $unbound -eq 0) 'raw-sql-rls-rejects-cross-and-missing-workspace'
    $baselineDenied=$false
    try {$null=RuntimeScalar 'SELECT COUNT_BIG(*) FROM dbo.Users;' $leaseA.Id}
    catch { $sqlError=$_.Exception; while($null -ne $sqlError.InnerException){$sqlError=$sqlError.InnerException}; $baselineDenied=$sqlError -is [Data.SqlClient.SqlException] -and $sqlError.Number -eq 229 }
    Assert-Story $baselineDenied 'runtime-cannot-read-imported-baseline'
    $catalogA=Request 'GET' '/api/discovery/businesses?pageSize=50' $a
    $catalogB=Request 'GET' '/api/discovery/businesses?pageSize=50' $b
    Assert-Story ($catalogA.Status -eq 200 -and $catalogB.Status -eq 200 -and $catalogA.Data.totalCount -eq 8 -and $catalogB.Data.totalCount -eq 8) 'both-visitors-see-eight-baseline-businesses'
    $filter=Request 'GET' '/api/discovery/businesses?city=Giresun&pageSize=50' $a
    Assert-Story ($filter.Status -eq 200 -and $filter.Data.totalCount -eq 5) 'preserved-five-giresun-businesses'
    $v1=Request 'GET' '/api/v1/discovery/businesses?pageSize=50' $a
    Assert-Story ($v1.Status -eq 200 -and $v1.Data.totalCount -eq 8) 'versioned-route-workspace'

    if ($BoundaryChecksOnly) {Invoke-BoundaryStory; $success=$true} else {
    $phase='same-owner-auth-and-mutation'
    $loginBody=@{email=$owner.ownerEmail;password=$password;tenantId=$owner.tenantId}
    $loginA=Request 'POST' '/api/auth/login' $a '' $loginBody; Json-Ok $loginA 'same-owner-login-a'; $jwtA=$loginA.Data.accessToken
    $loginB=Request 'POST' '/api/auth/login' $b '' $loginBody; Json-Ok $loginB 'same-owner-login-b'; $jwtB=$loginB.Data.accessToken
    $cross=Request 'GET' '/api/business/profile' $b $jwtA
    Assert-Story ($cross.Status -eq 401) 'cross-visitor-jwt-rejected'
    $tenant=Request 'POST' '/api/auth/select-tenant' $a $jwtA @{tenantId=$owner.tenantId}
    Assert-Story ($tenant.Status -eq 200 -and $tenant.Data.tenantId -eq $owner.tenantId) 'tenant-selection-stays-in-visit'
    $jwtA=$tenant.Data.accessToken
    $employeeBody=@{email=$owner.employees[0].email;password=$password;tenantId=$owner.tenantId}
    $employeeA=Request 'POST' '/api/auth/login' $a '' $employeeBody
    $employeeB=Request 'POST' '/api/auth/login' $b '' $employeeBody
    Assert-Story ($employeeA.Status -eq 200 -and $employeeB.Status -eq 200 -and $employeeA.Data.tenantId -eq $owner.tenantId -and $employeeB.Data.tenantId -eq $owner.tenantId) 'same-employee-login-in-isolated-visits'
    $dashboard=Request 'GET' '/api/dashboard/appointments' $a $jwtA
    Assert-Story ($dashboard.Status -eq 200) 'owner-dashboard-has-tenant-context'
    $profileA=Request 'GET' '/api/marketplace/profile' $a $jwtA; Json-Ok $profileA 'owner-marketplace-profile-a'
    $profileB=Request 'GET' '/api/marketplace/profile' $b $jwtB; Json-Ok $profileB 'owner-marketplace-profile-b'
    $originalDescription=$profileB.Data.description
    $marker='Restricted cloud acceptance '+[Guid]::NewGuid().ToString('N')
    $profile=$profileA.Data
    $update=Request 'PUT' '/api/marketplace/profile' $a $jwtA @{
        categoryId=$profile.categoryId; description=$marker; phone=$profile.phone;websiteUrl=$profile.websiteUrl;instagramUrl=$profile.instagramUrl;amenities=@($profile.amenities)
    }
    Assert-Story ($update.Status -eq 204) 'visitor-a-profile-update'
    $detailPath='/api/discovery/businesses/'+$owner.businessId
    $detailA=Request 'GET' $detailPath $a; $detailB=Request 'GET' $detailPath $b
    Assert-Story ($detailA.Status -eq 200 -and $detailA.Data.description -ceq $marker -and $detailB.Status -eq 200 -and $detailB.Data.description -ceq $originalDescription) 'profile-mutation-isolated'
    # Public detail exposes business media separately from employee photo URLs.
    Assert-Story (@($detailB.Data.employees).Count -eq 4 -and @($detailB.Data.employees|Where-Object {$null -ne $_.photoUrl}).Count -eq 4 -and
        @($detailB.Data.media).Count -eq 3 -and @($profileB.Data.media).Count -eq 7 -and $null -ne $detailB.Data.logoUrl) 'preserved-staff-logo-and-gallery-metadata'
    $gallery=@($profile.media|Where-Object {$_.kind -ieq 'gallery'})
    if ($gallery.Count -lt 1) { throw 'Baseline gallery required.' }
    $mediaPath='/api/marketplace/media/'+$gallery[0].id
    $bytesBefore=Request 'GET' $mediaPath $b
    Assert-Story ($bytesBefore.Status -eq 200 -and $bytesBefore.Bytes -gt 1000) 'baseline-media-readable-through-visit'
    $delete=Request 'DELETE' $mediaPath $a $jwtA
    Assert-Story ($delete.Status -eq 204) 'visitor-a-media-removal'
    $removedA=Request 'GET' $mediaPath $a; $preservedB=Request 'GET' $mediaPath $b
    Assert-Story ($removedA.Status -eq 404 -and $preservedB.Status -eq 200 -and $preservedB.Bytes -eq $bytesBefore.Bytes) 'media-removal-isolated'

    $phase='same-customer-crud-and-mailbox'
    $customerBody=@{email=$customers[0];password=$password}
    $customerA=Request 'POST' '/api/auth/login' $a '' $customerBody; Json-Ok $customerA 'same-customer-login-a'
    $customerB=Request 'POST' '/api/auth/login' $b '' $customerBody; Json-Ok $customerB 'same-customer-login-b'
    $libraryB=Request 'GET' '/api/marketplace/library' $b $customerB.Data.accessToken; Json-Ok $libraryB 'customer-library-b'
    $name='Isolated acceptance '+[Guid]::NewGuid().ToString('N')
    $saved=Request 'POST' '/api/marketplace/searches' $a $customerA.Data.accessToken @{name=$name;filters=@{city='Giresun';page=1;pageSize=20}}
    Assert-Story ($saved.Status -eq 200 -and $saved.Data.id) 'visitor-a-search-created'
    $libraryA=Request 'GET' '/api/marketplace/library' $a $customerA.Data.accessToken
    $libraryB=Request 'GET' '/api/marketplace/library' $b $customerB.Data.accessToken
    Assert-Story (@($libraryA.Data.searches|Where-Object {$_.id -eq $saved.Data.id}).Count -eq 1 -and @($libraryB.Data.searches|Where-Object {$_.id -eq $saved.Data.id}).Count -eq 0) 'customer-data-isolated'
    $deleteSearch=Request 'DELETE' ('/api/marketplace/searches/'+$saved.Data.id) $a $customerA.Data.accessToken
    Assert-Story ($deleteSearch.Status -eq 204) 'visitor-a-search-deleted'
    $forgot=Request 'POST' '/api/account-security/forgot-password' $a '' @{email=$owner.ownerEmail}
    Json-Ok $forgot 'visit-a-password-reset-request'
    $challenge=$forgot.Data.challengeId
    $mailA=Request 'GET' '/api/demo/mailbox' $a; $mailB=Request 'GET' '/api/demo/mailbox' $b
    $messagesA=@(Mailbox $mailA); $messagesB=@(Mailbox $mailB)
    Assert-Story ($mailA.Status -eq 200 -and $messagesA.Count -ge 1 -and $mailB.Status -eq 200 -and $messagesB.Count -eq 0) 'private-mailbox-isolated'
    $resetMail=@($messagesA|Where-Object {$_.message.recipient -ieq $owner.ownerEmail})
    $codeMatch=[regex]::Match($resetMail[-1].message.body,'(?<!\d)\d{6}(?!\d)')
    if (-not $codeMatch.Success) { throw 'Private reset code missing.' }
    $code=$codeMatch.Value

    $phase='approved-cloud-restart'
    $env:AZURE_CONFIG_DIR=Join-Path $repoRoot 'artifacts/cloud-auth/azure'; $env:AZURE_CORE_COLLECT_TELEMETRY='no'; $env:AZ_INSTALLER='ZIP'
    $azure=Join-Path $repoRoot 'artifacts/tools/azure-cli-2.91.0/package/python.exe'
    $arm='https://management.azure.com/subscriptions/9571f29c-2f3a-4530-8641-0fa28a766a10/resourceGroups/rg-ayarla-portfolio-20261011/providers/Microsoft.App/containerApps/ayarla-api-20261011'
    $revision=(& $azure -IBm azure.cli rest --method get --url ($arm+'?api-version=2025-01-01') --query properties.latestReadyRevisionName -o tsv)
    if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^ayarla-api-20261011--[a-z0-9]+$') { throw 'Exact ready cloud revision required.' }
    $replicaUrl=$arm+'/revisions/'+$revision+'/replicas?api-version=2025-01-01'
    $replicasBefore=@(& $azure -IBm azure.cli rest --method get --url $replicaUrl --query 'value[].name' -o tsv)
    if ($LASTEXITCODE -ne 0 -or $replicasBefore.Count -ne 1) { throw 'Exactly one cloud replica required before restart.' }
    $null=& $azure -IBm azure.cli rest --method post --url ($arm+'/revisions/'+$revision+'/restart?api-version=2025-01-01') -o none
    if ($LASTEXITCODE -ne 0) { throw 'Approved cloud restart failed.' }
    # ARM restart returns before replacement completes; old healthy requests
    # are not proof of restart. Wait boundedly for a different READY replica.
    $replaced=$false; $replicasAfter=@(); $restartWatch=[Diagnostics.Stopwatch]::StartNew()
    while ($restartWatch.Elapsed.TotalSeconds -lt 180) {
        Start-Sleep -Seconds 5
        $replicaJson=& $azure -IBm azure.cli rest --method get --url $replicaUrl --query 'value[].{name:name,containers:properties.containers[].ready}' -o json
        if ($LASTEXITCODE -ne 0) { throw 'Restart progress read failed.' }
        $replicasAfter=@(($replicaJson -join [Environment]::NewLine)|ConvertFrom-Json)
        if ($replicasAfter.Count -eq 1 -and $replicasAfter[0].name -cne $replicasBefore[0] -and
            @($replicasAfter[0].containers).Count -eq 1 -and $replicasAfter[0].containers[0]) { $replaced=$true; break }
    }
    $restartWatch.Stop()
    [IO.File]::WriteAllText((Join-Path $privateRoot 'cloud-restart.private.json'),(@{Before=$replicasBefore;After=$replicasAfter;Replaced=$replaced;ObservedSeconds=[Math]::Round($restartWatch.Elapsed.TotalSeconds,1)}|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
    Assert-Story $replaced 'cloud-replica-really-replaced'
    $after=Request 'GET' '/health/ready'; Assert-Story ($after.Status -eq 200) 'cloud-ready-after-restart'
    $detailA=Request 'GET' $detailPath $a; $detailB=Request 'GET' $detailPath $b
    Assert-Story ($detailA.Status -eq 200 -and $detailA.Data.description -ceq $marker -and $detailB.Status -eq 200 -and $detailB.Data.description -ceq $originalDescription) 'visit-state-survives-restart'
    $mailAfter=Request 'GET' '/api/demo/mailbox' $a
    Assert-Story ($mailAfter.Status -eq 200 -and @(Mailbox $mailAfter).Count -eq $messagesA.Count) 'encrypted-mailbox-decrypts-after-restart'
    $phase='password-reset-capability-and-credential-isolation'
    $verifyBody=@{challengeId=$challenge;code=$code}
    $crossCode=Request 'POST' '/api/account-security/verify-password-reset-code' $b '' $verifyBody
    Assert-Story ($crossCode.Status -ge 400 -and $crossCode.Status -lt 500 -and $crossCode.Status -ne 429) 'cross-visitor-reset-challenge-rejected'
    $verify=Request 'POST' '/api/account-security/verify-password-reset-code' $a '' $verifyBody; Json-Ok $verify 'original-reset-challenge-valid-after-restart'
    $newPassword='Aa9!'+[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $reset=Request 'POST' '/api/account-security/reset-password' $a '' @{token=$verify.Data.token;newPassword=$newPassword}
    Assert-Story ($reset.Status -eq 204) 'visit-a-password-reset-consumed'
    $newLogin=Request 'POST' '/api/auth/login' $a '' @{email=$owner.ownerEmail;password=$newPassword;tenantId=$owner.tenantId}
    Assert-Story ($newLogin.Status -eq 200) 'visit-a-new-password-valid'
    $oldLoginB=Request 'POST' '/api/auth/login' $b '' $loginBody
    Assert-Story ($oldLoginB.Status -eq 200) 'visit-b-original-password-preserved'
    $success=$true
    }
} catch {
    [IO.File]::WriteAllText((Join-Path $privateRoot ($reportStem+'-error.private.json')),(@{Phase=$phase;Message=$_.Exception.Message;LastResponse=$lastResponse;Checks=$checks}|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
    throw "Cloud acceptance stopped at '$phase'; private diagnostic saved. No local database access."
} finally {
    foreach ($capability in $visits) {
        try {
            $ended=Request 'DELETE' '/api/demo/visits/current' $capability
            if ($ended.Status -ne 204) { throw 'Visit retirement was not acknowledged.' }
            $retired=Request 'GET' '/api/discovery/businesses?pageSize=1' $capability
            Assert-Story ($retired.Status -eq 409) 'ended-visit-capability-rejected'
        } catch { $success=$false }
    }
    $sealVerified=$false
    try { $null=& (Join-Path $PSScriptRoot 'verify-portfolio-copy.ps1') -PrivateDirectory $privateRoot -BaselineDirectory $baselineRoot -VerifyCloudSealOnly; $sealVerified=$true }
    catch { $success=$false; Write-Information 'Cloud baseline verification incomplete; public release forbidden.' -InformationAction Continue }
    $report=[ordered]@{CompletedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');AllChecksPassed=$success;Checks=$checks;AllocationBusyRetries=$busyRetries;CloudBaselineVerificationCompleted=$sealVerified;OriginalCloudBaselineUnchanged=$sealVerified;LocalDatabaseConnected=$false;PublicReleaseEnabled=$false}
    [IO.File]::WriteAllText((Join-Path $privateRoot ($reportStem+'.private.json')),($report|ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
    $password=$null; $accounts=$null; $passwordMatch=$null; $visits.Clear()
}
if (-not $success) { throw 'Acceptance or cleanup incomplete. Public release forbidden.' }
[pscustomobject]@{CloudAcceptancePassed=$true;Checks=$checks.Count;CloudBaselineUnchanged=$true;LocalDatabaseConnected=$false;PublicReleaseEnabled=$false}
