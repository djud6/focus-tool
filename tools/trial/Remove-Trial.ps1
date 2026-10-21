#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Undoes a Focus Tool trial: stops it, and takes every browser policy back off.

.DESCRIPTION
    The rescue path. Safe to run at any time, including when nothing is running and
    when a trial was never started.

    It removes only the values Focus Tool writes, so any other browser policy on the
    machine is left alone. It asks the tool itself for that list, so the two cannot
    drift apart; if the build is unavailable it falls back to the list below.

.PARAMETER KeepData
    Leave the rules, tasks and Insight Log in place. Without it you are asked whether
    to delete them.
#>

param(
    [switch]$KeepData
)

$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')

# --- 1. Stop anything running ------------------------------------------------
$running = Get-Process -Name 'FocusTool.Service' -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Stopping Focus Tool ($($running.Count) process)..."
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

# A trial installs no services, but check anyway: this script is also the way back
# if a full install was tried by mistake.
foreach ($name in 'FocusToolSvc', 'FocusToolWatchdog') {
    $service = Get-Service -Name $name -ErrorAction SilentlyContinue
    if ($service) {
        Write-Warning "Service $name exists. Stopping and removing it."
        Stop-Service $name -Force -ErrorAction SilentlyContinue
        & sc.exe delete $name | Out-Null
    }
}

Get-ScheduledTask -TaskName 'FocusToolRepair' -ErrorAction SilentlyContinue |
    Unregister-ScheduledTask -Confirm:$false

# --- 2. Take the browser policy back off -------------------------------------
$reverted = $false
try {
    Push-Location $repo
    dotnet run --project src\FocusTool.EnforcementCheck -- --revert
    $reverted = $LASTEXITCODE -eq 0
}
catch {
    Write-Warning "Could not run the tool's own revert ($($_.Exception.Message)). Using the built-in list."
}
finally {
    Pop-Location
}

if (-not $reverted) {
    # Mirrors BrowserPolicy.ManagedValueNames. Only used when the build is unavailable.
    $values = 'URLBlocklist', 'URLAllowlist', 'DnsOverHttpsMode', 'DnsOverHttpsTemplates',
              'InPrivateModeAvailability', 'IncognitoModeAvailability', 'BrowserGuestModeEnabled',
              'BrowserAddProfileEnabled', 'BrowserAddPersonEnabled',
              'ForceGoogleSafeSearch', 'ForceBingSafeSearch', 'ForceYouTubeRestrict'

    foreach ($root in 'HKLM:\SOFTWARE\Policies\Microsoft\Edge', 'HKLM:\SOFTWARE\WOW6432Node\Policies\Microsoft\Edge',
                      'HKLM:\SOFTWARE\Policies\Google\Chrome', 'HKLM:\SOFTWARE\WOW6432Node\Policies\Google\Chrome') {
        if (-not (Test-Path $root)) { continue }
        foreach ($value in $values) {
            Remove-ItemProperty -Path $root -Name $value -ErrorAction SilentlyContinue
            $listKey = Join-Path $root $value
            if (Test-Path $listKey) { Remove-Item -Path $listKey -Recurse -Force }
        }
    }
    Write-Host 'Removed Focus Tool policy values from Edge and Chrome.'
}

# --- 3. Data, only if asked ---------------------------------------------------
$data = Join-Path $env:ProgramData 'FocusTool'
if (-not $KeepData -and (Test-Path $data)) {
    $answer = Read-Host "Delete rules, tasks and the Insight Log in $data too? (y/N)"
    if ($answer -eq 'y') {
        Remove-Item -Path $data -Recurse -Force
        Write-Host 'Data deleted.'
    } else {
        Write-Host "Data kept in $data."
    }
}

Write-Host ''
Write-Host 'Focus Tool is not enforcing anything on this PC.' -ForegroundColor Green
Write-Host 'Restart Edge and Chrome so they re-read policy. edge://policy and chrome://policy should list none of ours.'
