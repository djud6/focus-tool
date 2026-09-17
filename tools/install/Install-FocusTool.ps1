#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Installs Focus Tool as two mutually-guarding Windows services. VM first.

.DESCRIPTION
    Run in the test VM before ever running on a real machine. It installs a service
    that is deliberately hard to remove; the honest way back on the VM is reverting a
    checkpoint, which is why tools/vm/README.md says to take one first.

    It mirrors PersistencePlan in the C# exactly: two auto-start LocalSystem services
    that restart each other, service-control recovery as a second leg, Safe Boot keys
    so enforcement survives Safe Mode, and a per-minute scheduled task that is the only
    thing recovering from both services being killed at once.

.PARAMETER InstallDir
    Where the published binaries live. Defaults to C:\Program Files\FocusTool.
#>

param(
    [string]$InstallDir = 'C:\Program Files\FocusTool'
)

$ErrorActionPreference = 'Stop'

# The browser extension, loaded into Edge from this folder with "Load unpacked". It
# lives under Program Files so only an administrator can change its files; the service
# checks Edge's own profile settings for it and locks Edge down while it is missing.
$extensionSource = Join-Path $PSScriptRoot '....extensiondist'
$extensionTarget = Join-Path $InstallDir 'extension'
if (-not (Test-Path (Join-Path $extensionSource 'manifest.json'))) {
    throw "Missing the built extension at $extensionSource. Run 'npm run build' in extension/ first."
}
New-Item -ItemType Directory -Force -Path $extensionTarget | Out-Null
Copy-Item -Path (Join-Path $extensionSource '*') -Destination $extensionTarget -Recurse -Force

$service  = @{ Name = 'FocusToolSvc';      Display = 'Focus Tool';          Exe = 'FocusTool.Service.exe' }
$watchdog = @{ Name = 'FocusToolWatchdog'; Display = 'Focus Tool Watchdog'; Exe = 'FocusTool.Watchdog.exe' }
$repairExe = 'FocusTool.Repair.exe'
$repairTask = 'FocusToolRepair'

foreach ($svc in @($service, $watchdog)) {
    $binPath = Join-Path $InstallDir $svc.Exe
    if (-not (Test-Path $binPath)) { throw "Missing $binPath. Publish the solution to $InstallDir first." }

    Write-Host "Installing $($svc.Name)..."
    & sc.exe create $svc.Name binPath= "`"$binPath`"" start= auto obj= LocalSystem DisplayName= "`"$($svc.Display)`"" | Out-Null

    # Recovery: restart after 1s, 2s, 5s, resetting the count daily. failureflag 1 is
    # what makes recovery fire on a forced kill, which by default it does not.
    & sc.exe failure $svc.Name reset= 86400 actions= restart/1000/restart/2000/restart/5000 | Out-Null
    & sc.exe failureflag $svc.Name 1 | Out-Null

    # Safe Boot, both hives, so a Safe Mode boot still starts enforcement.
    foreach ($hive in 'Minimal', 'Network') {
        $key = "HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\$hive\$($svc.Name)"
        New-Item -Path $key -Force | Out-Null
        Set-ItemProperty -Path $key -Name '(Default)' -Value 'Service'
    }
}

# The scheduled task: the only recovery from both services dying at once. Bound is
# 60 seconds, not 5, which is the honest number.
$repairPath = Join-Path $InstallDir $repairExe
if (Test-Path $repairPath) {
    Write-Host "Registering $repairTask..."
    $action = New-ScheduledTaskAction -Execute $repairPath
    $atStartup = New-ScheduledTaskTrigger -AtStartup
    $repeating = New-ScheduledTaskTrigger -Once -At (Get-Date) `
        -RepetitionInterval (New-TimeSpan -Minutes 1) -RepetitionDuration ([TimeSpan]::MaxValue)
    $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    Register-ScheduledTask -TaskName $repairTask -Action $action -Trigger $atStartup, $repeating `
        -Principal $principal -Force | Out-Null
} else {
    Write-Warning "Missing $repairPath; skipping the scheduled-task backstop."
}

Start-Service $service.Name
Start-Service $watchdog.Name

Write-Host ''
Write-Host 'Installed. Both services running.' -ForegroundColor Green
Write-Host 'Enforcement stays OFF until FocusTool:Enforcement:Enabled is set true in config.'
Write-Host ''
Write-Host "Load the extension in every Edge profile on this PC:"
Write-Host "  edge://extensions > Developer mode on > Load unpacked > $extensionTarget"
Write-Host 'Once enforcement is on, Edge is limited to that page until the extension is loaded.'
