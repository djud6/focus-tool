#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Prepares a disposable Hyper-V test VM so enforcement can be verified from the host.

.DESCRIPTION
    Run this INSIDE the test virtual machine, in an elevated PowerShell. Never on
    your daily laptop.

    Enforcement code writes browser policy to the registry, kills processes, and
    installs a service that is deliberately hard to remove. The brief requires all
    of that to be verified somewhere disposable. This script opens exactly one door
    into that disposable machine: key-only SSH for a single test key, so the host
    can copy builds in and run checks without admin rights on the host.

    What it does:
      1. Refuses to run unless this is a virtual machine.
      2. Installs and starts the OpenSSH server.
      3. Authorises one public key, and disables password logins.
      4. Allows SSH through the firewall on private networks only.
      5. Prints the address to give back to the host.

    Nothing here is needed, or wanted, on a real machine.
#>

$ErrorActionPreference = 'Stop'

$publicKey = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIGbkLCP8P7V6E0HBvoP6wbswytKrQiZlO7HrccaGmf8u focus-tool-vm-test-only'

# --- 1. Only ever inside a virtual machine -----------------------------------
$system = Get-CimInstance Win32_ComputerSystem
$bios = Get-CimInstance Win32_BIOS

# Explicit parentheses throughout: PowerShell gives -and and -or equal precedence
# and evaluates left to right, so an unbracketed mix silently means something else.
# HypervisorPresent is deliberately not used: a laptop with Hyper-V enabled reports
# it too, which would let this run on the host.
$modelIsVirtual = ($system.Model -match 'Virtual Machine|Virtual Platform|VirtualBox')
$biosIsVirtual  = (($bios.Version -join ' ') -match 'VRTUAL|VBOX|VMW')
$looksVirtual   = ($modelIsVirtual -or $biosIsVirtual)

if (-not $looksVirtual) {
    throw "This does not look like a virtual machine (Model '$($system.Model)'). " +
          "It opens SSH access and must only run inside the disposable test VM. Nothing was changed."
}

Write-Host "Running inside a VM ($($system.Model)). Continuing." -ForegroundColor Green

# --- 2. OpenSSH server -------------------------------------------------------
$capability = Get-WindowsCapability -Online -Name 'OpenSSH.Server*'
if ($capability.State -ne 'Installed') {
    Write-Host 'Installing OpenSSH server...'
    Add-WindowsCapability -Online -Name $capability.Name | Out-Null
}

Set-Service -Name sshd -StartupType Automatic
Start-Service sshd

# --- 3. One key, no passwords ------------------------------------------------
# Administrators authenticate from administrators_authorized_keys, which OpenSSH
# ignores unless only Administrators and SYSTEM can write to it.
$keyFile = 'C:\ProgramData\ssh\administrators_authorized_keys'
Set-Content -Path $keyFile -Value $publicKey -Encoding ascii
icacls.exe $keyFile /inheritance:r /grant 'Administrators:F' /grant 'SYSTEM:F' | Out-Null

$sshdConfig = 'C:\ProgramData\ssh\sshd_config'
$config = Get-Content $sshdConfig
$config = $config -replace '^\s*#?\s*PasswordAuthentication\s+.*$', 'PasswordAuthentication no'
if (-not ($config -match '^\s*PasswordAuthentication\s+no')) { $config += 'PasswordAuthentication no' }
Set-Content -Path $sshdConfig -Value $config -Encoding ascii

# PowerShell as the remote shell, so commands from the host behave predictably.
New-ItemProperty -Path 'HKLM:\SOFTWARE\OpenSSH' -Name DefaultShell `
    -Value 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe' -PropertyType String -Force | Out-Null

Restart-Service sshd

# --- 4. Firewall: private networks only --------------------------------------
Get-NetFirewallRule -Name 'FocusTool-TestVm-SSH' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -Name 'FocusTool-TestVm-SSH' -DisplayName 'Focus Tool test VM SSH' `
    -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow -Profile Private,Domain | Out-Null

# The Hyper-V Default Switch often registers as Public, which the rule above
# would not cover. Mark this VM's networks private so the host can reach it.
Get-NetConnectionProfile | Where-Object NetworkCategory -eq 'Public' |
    Set-NetConnectionProfile -NetworkCategory Private

# --- 5. Report ---------------------------------------------------------------
$addresses = Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
    Select-Object -ExpandProperty IPAddress

Write-Host ''
Write-Host 'Done. Give these back to the host:' -ForegroundColor Green
Write-Host "  VM user:    $env:USERNAME"
Write-Host "  VM address: $($addresses -join ', ')"
