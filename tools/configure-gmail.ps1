#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SenderAddress,
    [string]$ClientBaseUrl = 'http://localhost:8081'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# This helper only configures local Development secrets. It never starts the server,
# connects to Google, sends a message or enables delivery. No password argument exists.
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
        'AccountEmail:DeliveryEnabled' = 'false'
        'AccountEmail:ClientBaseUrl' = $clientUri.AbsoluteUri.TrimEnd('/')
        'AccountEmail:Gmail:SenderAddress' = $email
        'AccountEmail:Gmail:SenderName' = 'Ayarla'
        'AccountEmail:Gmail:AppPassword' = $plainPassword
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
    Write-Host 'Gmail settings saved. Delivery remains DISABLED. No email was sent and no server was started.'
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
