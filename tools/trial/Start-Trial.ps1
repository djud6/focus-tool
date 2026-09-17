#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Runs Focus Tool on this PC as a reversible trial. No services, no watchdog.

.DESCRIPTION
    The real install puts in two mutually-restarting services, registers them for
    Safe Mode, and is deliberately hard to remove. A trial does none of that. It runs
    the service in this window, so closing the window ends it, and it takes its
    browser policy back off when it stops.

    Three safety catches:
      1. DryRun mode, the default, decides everything and touches nothing.
      2. The policy is undone when the service stops.
      3. Enforcement releases the machine by itself after -Hours, so a trial can
         never strand you.

    If this window is closed with the X, or the process is killed, the policy can be
    left behind. Remove-Trial.ps1 clears it.

.PARAMETER Mode
    DryRun to report what would happen, Enforce to actually block. Default DryRun.

.PARAMETER Hours
    How long Enforce lasts before it releases the machine. Default 2.

.PARAMETER CloseBrowsers
    Also close Chrome, Firefox and blocked applications. Off by default, because
    closing a browser on a machine in daily use loses open tabs.
#>

param(
    [ValidateSet('DryRun', 'Enforce')]
    [string]$Mode = 'DryRun',

    [ValidateRange(1, 24)]
    [int]$Hours = 2,

    [switch]$CloseBrowsers,

    # Lock Edge to its extensions page while the Focus Tool extension is not loaded.
    # Off by default so a trial cannot lock the browser before you have loaded it once.
    [switch]$LockWithoutExtension
)

$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')

$env:FocusTool__Enforcement__Mode = $Mode
$env:FocusTool__Enforcement__TerminateProcesses = ([string]$CloseBrowsers.IsPresent).ToLower()
$env:FocusTool__Enforcement__RevertPolicyOnShutdown = 'true'
$env:FocusTool__Enforcement__AutoRevertAfter = "$Hours`:00:00"
$env:FocusTool__Enforcement__LockBrowserWithoutExtension = ([string]$LockWithoutExtension.IsPresent).ToLower()

Write-Host ''
Write-Host "Focus Tool trial: $Mode" -ForegroundColor Cyan
if ($Mode -eq 'DryRun') {
    Write-Host '  Nothing is written to Edge and nothing is closed. Watch the DRY RUN lines.'
} else {
    Write-Host "  Edge policy is written, and removed again when this stops or after $Hours hour(s)."
    Write-Host "  Close browsers/apps: $($CloseBrowsers.IsPresent)"
    Write-Host "  Lock Edge when the extension is missing: $($LockWithoutExtension.IsPresent)"
}
Write-Host '  Stop it with Ctrl+C in this window. If anything goes wrong, run:' -ForegroundColor Yellow
Write-Host '    powershell -ExecutionPolicy Bypass -File tools\trial\Remove-Trial.ps1' -ForegroundColor Yellow
Write-Host ''

Push-Location $repo
try {
    dotnet run --project src\FocusTool.Service
}
finally {
    Pop-Location
    Write-Host ''
    Write-Host 'Trial stopped. Checking that no policy was left behind...' -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot 'Remove-Trial.ps1') -KeepData
}
