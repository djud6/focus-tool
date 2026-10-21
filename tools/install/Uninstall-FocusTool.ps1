#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Removes Focus Tool, once the one-day uninstall wait has been served.

.DESCRIPTION
    Uninstalling removes every rule at once, including the permanent tier, so it waits
    a day like any other loosening (planning-brief-v3.md). Run it once to ask; run it
    again a day later to uninstall. The wait is the service's, measured on the
    machine's own timer, and can be cancelled from LOCK in the app.

    Once served, uninstalling stays available for 24 hours, then lapses.

    For a developer machine or a trial, tools\trial\Remove-Trial.ps1 removes everything
    without waiting. It is not installed with the product.

.PARAMETER DeleteData
    Also delete the rules, tasks and Insight Log in ProgramData. Kept by default.
#>

param(
    [switch]$DeleteData
)

$ErrorActionPreference = 'Stop'
$serviceName = 'FocusToolSvc'
$api = 'http://127.0.0.1:47810/api'
$data = Join-Path $env:ProgramData 'FocusTool'

$service = Get-Service $serviceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host 'Focus Tool is not installed.'
    return
}

# The wait is measured by the service, so it has to be running to be asked.
if ($service.Status -ne 'Running') {
    throw "The Focus Tool service is not running, so the wait cannot be checked. Start it with: Start-Service $serviceName"
}

$token = (Get-Content (Join-Path $data 'api-token') -Raw).Trim()
$headers = @{ Authorization = "Bearer $token" }
$status = Invoke-RestMethod "$api/uninstall" -Headers $headers

function Format-Hours([long]$seconds) {
    $span = [TimeSpan]::FromSeconds($seconds)
    return '{0} h {1} min' -f [int][Math]::Floor($span.TotalHours), $span.Minutes
}

switch ($status.state) {
    'none' {
        Invoke-RestMethod "$api/uninstall" -Method Post -Headers $headers | Out-Null
        Write-Host 'Asked to uninstall. Run this again in one day.' -ForegroundColor Yellow
        Write-Host 'You can cancel it any time from LOCK in the app.'
        return
    }
    'waiting' {
        $left = [long]$status.requiredSeconds - [long]$status.elapsedSeconds
        Write-Host "Uninstalling is available in $(Format-Hours $left). Run this again then." -ForegroundColor Yellow
        return
    }
    'ready' {
        Write-Host "The wait is served. Uninstalling now (available for another $(Format-Hours $status.readyWindowRemainingSeconds))."
    }
    default {
        throw "Unexpected uninstall state '$($status.state)'."
    }
}

$binPath = (Get-CimInstance Win32_Service -Filter "Name='$serviceName'").PathName.Trim('"')
$installDir = Split-Path $binPath -Parent

Stop-Service $serviceName -Force
& sc.exe delete $serviceName | Out-Null
Write-Host 'Removed the service.'

# The service's own revert, so the list of values cannot drift from what it writes.
& $binPath --revert-policy
if ($LASTEXITCODE -ne 0) { Write-Warning 'Could not remove the browser policy. Run tools\trial\Remove-Trial.ps1.' }

Remove-Item (Join-Path $data 'service.json') -Force -ErrorAction SilentlyContinue

if ($DeleteData) {
    Remove-Item $data -Recurse -Force
    Write-Host 'Deleted the rules, tasks and Insight Log.'
} else {
    Write-Host "Kept the rules, tasks and Insight Log in $data."
}

# Last, because this script may be running from inside it.
Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
Write-Host 'Focus Tool is uninstalled. Restart Edge and Chrome so they re-read their policy.' -ForegroundColor Green
Write-Host 'Remove the extension from edge://extensions and chrome://extensions.'
