#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Installs Focus Tool as one Windows service that Windows restarts if it is killed.

.DESCRIPTION
    The light install of planning-brief-v3.md: one auto-start LocalSystem service with
    service-control recovery, and nothing else. No watchdog, no Safe Mode registration,
    no repair task. Every stop that is not Windows shutting down is recorded to the
    Insight Log, and removing it goes through Uninstall-FocusTool.ps1, which waits a day.

    Before running it, load the extension in Edge and Chrome (see the end of this
    script's output), because once enforcement is on a browser without the extension
    is locked to its extensions page.

    To try it without installing anything, use tools\trial\Start-Trial.ps1 instead.

.PARAMETER InstallDir
    Where the service is published. Defaults to C:\Program Files\FocusTool.

.PARAMETER Mode
    Enforce, the default, or DryRun to install the service but only report what it
    would do.
#>

param(
    [string]$InstallDir = 'C:\Program Files\FocusTool',

    [ValidateSet('Enforce', 'DryRun')]
    [string]$Mode = 'Enforce'
)

$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$serviceName = 'FocusToolSvc'

# --- 1. The extension, copied under Program Files so only an administrator can change it.
$extensionSource = Join-Path $repo 'extension\dist'
$extensionTarget = Join-Path $InstallDir 'extension'
if (-not (Test-Path (Join-Path $extensionSource 'manifest.json'))) {
    throw "Missing the built extension at $extensionSource. Run 'npm install' and 'npm run build' in extension\ first."
}

# A reinstall replaces the binaries, so the running service has to stop first.
if (Get-Service $serviceName -ErrorAction SilentlyContinue) {
    Write-Host 'Stopping the existing service to update it...'
    Stop-Service $serviceName -Force
}

New-Item -ItemType Directory -Force -Path $extensionTarget | Out-Null
Copy-Item -Path (Join-Path $extensionSource '*') -Destination $extensionTarget -Recurse -Force

# --- 2. The service.
Write-Host "Publishing the service to $InstallDir..."
& dotnet publish (Join-Path $repo 'src\FocusTool.Service') -c Release -o $InstallDir --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Publishing the service failed.' }

Copy-Item (Join-Path $PSScriptRoot 'Uninstall-FocusTool.ps1') -Destination $InstallDir -Force

# Its settings, in ProgramData where only an administrator can change them. Changing
# them is possible, and a service started without enforcement is recorded.
$data = Join-Path $env:ProgramData 'FocusTool'
New-Item -ItemType Directory -Force -Path $data | Out-Null
@{
    FocusTool = @{
        Enforcement = @{
            Mode                        = $Mode
            TerminateProcesses          = $true
            LockBrowserWithoutExtension = $true
        }
    }
} | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $data 'service.json') -Encoding utf8

$binPath = Join-Path $InstallDir 'FocusTool.Service.exe'
if (-not (Get-Service $serviceName -ErrorAction SilentlyContinue)) {
    & sc.exe create $serviceName binPath= "`"$binPath`"" start= auto obj= LocalSystem DisplayName= "Focus Tool" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Creating the service failed (sc.exe exit $LASTEXITCODE)." }
}
& sc.exe description $serviceName 'Focus Tool: keeps your rules in force. Remove it with Uninstall-FocusTool.ps1.' | Out-Null

# Recovery: restart after 1s, 2s, 5s, resetting the count daily. failureflag 1 is what
# makes recovery fire on a forced kill, which by default it does not.
& sc.exe failure $serviceName reset= 86400 actions= restart/1000/restart/2000/restart/5000 | Out-Null
& sc.exe failureflag $serviceName 1 | Out-Null

Start-Service $serviceName

Write-Host ''
Write-Host "Installed and running, mode $Mode." -ForegroundColor Green
Write-Host ''
Write-Host 'Load the extension in every Edge and Chrome profile on this PC:'
Write-Host '  edge://extensions   > Developer mode on > Load unpacked'
Write-Host '  chrome://extensions > Developer mode on > Load unpacked'
Write-Host "  and pick $extensionTarget"
Write-Host 'A browser without it is limited to its extensions page until it is loaded.'
Write-Host ''
Write-Host "To remove Focus Tool: $InstallDir\Uninstall-FocusTool.ps1 (waits one day)."
