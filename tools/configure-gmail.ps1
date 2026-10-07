#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SenderAddress,
    [string]$ClientBaseUrl = 'http://localhost:8081',
    [switch]$ApplicationPasswordRotated,
    [switch]$EnableDelivery
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# This helper only configures local Development secrets. It never starts the server,
# connects to Google or sends a message. Delivery is opt-in. No password argument exists.
if ($EnableDelivery -and -not $ApplicationPasswordRotated) {
    throw 'Revoke the previously shared application password, create a new one, then use -ApplicationPasswordRotated -EnableDelivery.'
}
$email = $SenderAddress.Trim()
if ($email -notmatch '^[A-Za-z0-9._%+\-]+@gmail\.com$') {
    throw 'Enter one Gmail address without a display name.'
}
$clientUri = $null
if (-not [Uri]::TryCreate($ClientBaseUrl, [UriKind]::Absolute, [ref]$clientUri) -or
    ($clientUri.Scheme -ne 'https' -and -not ($clientUri.Scheme -eq 'http' -and $clientUri.IsLoopback)) -or
    $clientUri.Query -or $clientUri.Fragment -or $clientUri.UserInfo) {
    throw 'Use HTTPS, or loopback HTTP for local Development, with no query, fragment or credentials.'
}
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Ayarla.WebAPI/Ayarla.WebAPI.csproj'))
if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
    throw 'The Ayarla.WebAPI project could not be located.'
}
$dotnetPath = (Get-Command dotnet -CommandType Application -ErrorAction Stop).Source

Write-Host 'Enter only the 16-character Gmail application password, not your Google account password.'
Write-Host 'It is saved outside the repository in .NET User Secrets (development-only, not encrypted at rest).'
if ($EnableDelivery) {
    Write-Host 'Delivery will be ENABLED for the next API start. Valid pending account emails may then be sent through Google.'
    Write-Host 'Enter the NEW password only, after revoking the previously shared password.'
}
$securePassword = Read-Host 'Application password (hidden)' -AsSecureString
$secretPointer = [IntPtr]::Zero
$process = $null
$plainPassword = $null
$payload = $null
$values = $null
try {
    $secretPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $plainPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($secretPointer) -replace '\s', ''
    if ($plainPassword -notmatch '^[A-Za-z0-9]{16}$') {
        throw 'The application password must have 16 characters after removing spaces.'
    }

    $values = @{
        'AccountEmail:Provider' = 'Gmail'
        'AccountEmail:DeliveryEnabled' = $EnableDelivery.IsPresent.ToString().ToLowerInvariant()
        'AccountEmail:ClientBaseUrl' = $clientUri.AbsoluteUri.TrimEnd('/')
        'AccountEmail:Gmail:SenderAddress' = $email
        'AccountEmail:Gmail:SenderName' = 'Ayarla'
        'AccountEmail:Gmail:AppPassword' = $plainPassword
        'AccountEmail:Gmail:ApplicationPasswordRotationAcknowledged' = $ApplicationPasswordRotated.IsPresent.ToString().ToLowerInvariant()
    }
    $payload = ConvertTo-Json -InputObject $values -Compress
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $dotnetPath
    $startInfo.Arguments = 'user-secrets set --project "' + $projectPath + '"'
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardInput = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $startInfo
    if (-not $process.Start()) { throw 'Secret configuration could not start.' }
    # stdin avoids putting the secret in shell history, process arguments or a temporary file.
    $outputTask = $process.StandardOutput.ReadToEndAsync()
    $errorTask = $process.StandardError.ReadToEndAsync()
    $process.StandardInput.Write($payload)
    $process.StandardInput.Close()
    $process.WaitForExit()
    $null = $outputTask.GetAwaiter().GetResult()
    $null = $errorTask.GetAwaiter().GetResult()
    if ($process.ExitCode -ne 0) {
        throw 'Local secret configuration failed. Do not share secret-manager output or your password.'
    }
    if ($EnableDelivery) {
        Write-Host 'Gmail settings saved. Delivery is ENABLED for the next API start. No email was sent and no server was started by this helper.'
    } else {
        Write-Host 'Gmail settings saved. Delivery remains DISABLED. No email was sent and no server was started.'
    }
} finally {
    if ($secretPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($secretPointer)
    }
    $securePassword.Dispose()
    if ($null -ne $process) { $process.Dispose() }
    # Managed strings cannot be securely zeroed; discard references after the short-lived setup.
    if ($null -ne $values) { $values.Clear() }
    $plainPassword = $null
    $payload = $null
}
