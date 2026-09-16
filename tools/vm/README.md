# Test virtual machine

Enforcement writes browser policy to the registry, kills processes, and installs a
service designed to be hard to remove. None of that is verified on the laptop.
It is verified here, in a disposable Hyper-V virtual machine.

## One-time setup

1. **Restart the laptop** after enabling Hyper-V. It is inactive until then.
2. In **Hyper-V Manager**, choose **Quick Create**, pick a Windows 11 image, and
   leave the network on **Default Switch**. Finish Windows setup inside the VM,
   using an account that is an administrator in the VM.
3. Inside the VM, copy `Enable-TestVmAccess.ps1` across, open PowerShell **as
   administrator**, and run:

   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass
   .\Enable-TestVmAccess.ps1
   ```

4. Give the VM user and address it prints back to the host.

The script refuses to run anywhere but a virtual machine. It enables key-only SSH
for one test key and disables password logins. The private key lives only in the
laptop's `.ssh\focus_tool_vm` and is used for nothing else.

## Before trusting a result

Take a Hyper-V **checkpoint** right after setup. Enforcement tests include
installing a service that resists removal, and the fastest honest way back to a
clean machine is reverting the checkpoint, not trying to uninstall.
