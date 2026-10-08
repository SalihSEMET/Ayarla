#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$SenderAddress = '',
    [string]$ClientBaseUrl = 'http://localhost:8081',
    [ValidateSet(465, 587)]
    [int]$SmtpPort = 465,
    [switch]$ApplicationPasswordRotated,
    [switch]$EnableDelivery,
    [switch]$CheckOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-AyarlaSecretStorePath {
    param([string]$ProjectPath)
    try {
        [xml]$project = Get-Content -LiteralPath $ProjectPath -Raw
        $identifiers = @($project.Project.PropertyGroup.UserSecretsId | Where-Object { $_ })
        if ($identifiers.Count -ne 1) { throw 'Invalid identifier.' }
        $identifier = [string]$identifiers[0]
        if ([string]::IsNullOrWhiteSpace($identifier) -or $identifier.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0) {
            throw 'Invalid identifier.'
        }
        # Match .NET PathHelper's environment-first profile resolution.
        $appDataRoot = [Environment]::GetEnvironmentVariable('APPDATA')
        $secretRoot = $appDataRoot
        if ($null -eq $secretRoot) { $secretRoot = [Environment]::GetEnvironmentVariable('HOME') }
        if ($null -eq $secretRoot) { $secretRoot = [Environment]::GetFolderPath('ApplicationData') }
        if ([string]::IsNullOrWhiteSpace($secretRoot)) { throw 'Missing profile directory.' }
        if (-not [string]::IsNullOrEmpty($appDataRoot)) {
            return Join-Path $secretRoot ('Microsoft/UserSecrets/' + $identifier + '/secrets.json')
        }
        return Join-Path $secretRoot ('.microsoft/usersecrets/' + $identifier + '/secrets.json')
    } catch {
        throw 'The current profile secret-store path could not be resolved. No secret values were displayed.'
    }
}

function Read-AyarlaSecretValues {
    param([string]$SecretStorePath)
    $parsed = $null
    try {
        $parsed = Get-Content -LiteralPath $SecretStorePath -Raw | ConvertFrom-Json
        if ($null -eq $parsed -or $parsed -isnot [System.Management.Automation.PSCustomObject]) {
            throw 'Invalid configuration object.'
        }
        $saved = @{}
        foreach ($property in $parsed.PSObject.Properties) { $saved[$property.Name] = $property.Value }
        return $saved
    } catch {
        # Do not forward JSON parse diagnostics: they may contain credential text.
        throw 'The current profile secret store could not be read. Do not share its contents.'
    } finally {
        $parsed = $null
    }
}

$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Ayarla.WebAPI/Ayarla.WebAPI.csproj'))
if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) {
    throw 'The Ayarla.WebAPI project could not be located.'
}
$secretStorePath = Get-AyarlaSecretStorePath -ProjectPath $projectPath
$dotnetPath = (Get-Command dotnet -CommandType Application -ErrorAction Stop).Source

# Read-only diagnostics require neither a password nor permission to enable delivery.
if ($CheckOnly) {
    if ($EnableDelivery -or $ApplicationPasswordRotated -or $SenderAddress -or $PSBoundParameters.ContainsKey('SmtpPort')) {
        throw 'Use -CheckOnly by itself. It never changes configuration.'
    }
    $savedSettings = $null
    try {
        $savedSettings = Read-AyarlaSecretValues -SecretStorePath $secretStorePath
        [pscustomobject][ordered]@{
            SecretStorePath = $secretStorePath
            DotnetExecutable = $dotnetPath
            GmailProvider = ([string]$savedSettings['AccountEmail:Provider'] -ceq 'Gmail')
            SenderConfigured = ([string]$savedSettings['AccountEmail:Gmail:SenderAddress'] -match '^[A-Za-z0-9._%+\-]+@gmail\.com$')
            ApplicationPasswordFormatValid = ([string]$savedSettings['AccountEmail:Gmail:AppPassword'] -cmatch '^[A-Za-z0-9]{16}$')
            DeliveryEnabled = ([string]$savedSettings['AccountEmail:DeliveryEnabled'] -ieq 'true')
            RotationAcknowledged = ([string]$savedSettings['AccountEmail:Gmail:ApplicationPasswordRotationAcknowledged'] -ieq 'true')
            SmtpPort = $(if ($savedSettings.ContainsKey('AccountEmail:Gmail:SmtpPort')) { [string]$savedSettings['AccountEmail:Gmail:SmtpPort'] } else { '465 (application default)' })
        } | Format-List
    } finally {
        if ($null -ne $savedSettings) { $savedSettings.Clear() }
    }
    return
}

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
$savedValues = $null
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
        'AccountEmail:Gmail:SmtpPort' = $SmtpPort.ToString([Globalization.CultureInfo]::InvariantCulture)
    }
    $payload = ConvertTo-Json -InputObject $values -Compress
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $dotnetPath
    $startInfo.Arguments = 'user-secrets set --project "' + $projectPath + '"'
    $startInfo.WorkingDirectory = Split-Path -Parent $projectPath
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
    # Exit code zero alone is not proof that this profile's API settings were saved.
    $savedValues = Read-AyarlaSecretValues -SecretStorePath $secretStorePath
    foreach ($key in $values.Keys) {
        if (-not $savedValues.ContainsKey($key) -or
            -not [string]::Equals([string]$savedValues[$key], [string]$values[$key], [StringComparison]::Ordinal)) {
            throw 'Saved email settings did not match this profile. Run this helper with -CheckOnly and share only that status output, never the password.'
        }
    }
    Write-Host ('Verified secret store: ' + $secretStorePath)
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
    if ($null -ne $savedValues) { $savedValues.Clear() }
    $plainPassword = $null
    $payload = $null
}
