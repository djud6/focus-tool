#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Removes Focus Tool. In the real product this path is gated by the seven-day wait;
    this script is the VM and developer escape hatch.

.DESCRIPTION
    On a real install, uninstalling is a loosening and goes through the same request and
    wait as any other. This raw script deliberately bypasses that, because the VM needs
    a clean teardown and reverting a checkpoint is not always convenient. It must never
    ship as the user-facing uninstaller.

    It tears down in the reverse order of install, and does not fail if a piece is
    already gone, so it doubles as a repair for a half-finished install.
#>

$ErrorActionPreference = 'Continue'

$names = 'FocusToolSvc', 'FocusToolWatchdog'
$repairTask = 'FocusToolRepair'

# Stop the watchdog first, then the service, so neither restarts the other mid-teardown.
foreach ($name in @('FocusToolWatchdog', 'FocusToolSvc')) {
    if (Get-Service $name -ErrorAction SilentlyContinue) {
        Stop-Service $name -Force -ErrorAction SilentlyContinue
        & sc.exe delete $name | Out-Null
        Write-Host "Removed service $name."
    }
}

Unregister-ScheduledTask -TaskName $repairTask -Confirm:$false -ErrorAction SilentlyContinue
Write-Host "Removed scheduled task $repairTask (if present)."

foreach ($name in $names) {
    foreach ($hive in 'Minimal', 'Network') {
        $key = "HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\$hive\$name"
        if (Test-Path $key) { Remove-Item $key -Force -Recurse }
    }
}
Write-Host 'Removed Safe Boot registration.'

Write-Host ''
Write-Host 'Uninstalled. Browser policy and databases are left in place;' -ForegroundColor Yellow
Write-Host 'remove C:\ProgramData\FocusTool and the browser policy keys by hand if wanted.'
