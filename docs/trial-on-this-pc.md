# Trying it on this PC

For trying Focus Tool on a machine in daily use, instead of a disposable VM. Every
step is reversible, and none of it survives closing the window.

## What a trial does not do

The real install is deliberately hard to remove. A trial leaves all of that out:

| Real install | Trial |
| --- | --- |
| Two Windows services that restart each other | Runs in a terminal window |
| Registered for Safe Mode, service recovery, a scheduled task | None of it |
| Policy stays when the service stops | Policy removed when it stops |
| Uninstall waits five days | `Remove-Trial.ps1`, any time |

So the trial tells you whether the blocking works and how it feels. It is not a test
of how hard it is to get around, which needs the services, and those belong in a VM.

## Safety catches

1. **DryRun first.** It decides everything and touches nothing.
2. **It cleans up.** Stopping the service removes every browser policy value it wrote,
   and nothing else under the browser's policy key.
3. **It lets go by itself** after `-Hours` (default 2), measured on the monotonic
   clock, so a trial can never strand the machine.
4. **Nothing is closed** unless you pass `-CloseBrowsers`.
5. **Edge is not locked** while the extension is missing unless you pass
   `-LockWithoutExtension`.

## Step 1: See what it would do

In **PowerShell as administrator**, from the repo:

```powershell
powershell -ExecutionPolicy Bypass -File tools\trial\Start-Trial.ps1
```

Every cycle prints a line like:

```
DRY RUN would: extension=Missing; policyWouldChange=True; wouldCloseApps=0;
wouldCloseBrowsers=31; blockedSites=[twitter.com, x.com, youtube.com]; blockedApps=[]
```

Read it before going further. `wouldCloseBrowsers=31` is every Chrome process, which
is what closing Chrome means: all its windows. Stop with **Ctrl+C**.

## Step 2: Load the extension into Edge

Needed for the adult list and the Reddit filter.

```powershell
cd extension
npm install
npm run build
```

Then in Edge: `edge://extensions` → turn on **Developer mode** → **Load unpacked** →
select `extension\dist`. The dry run should then say `extension=Present` within
about ten seconds.

## Step 3: Block for real

```powershell
powershell -ExecutionPolicy Bypass -File tools\trial\Start-Trial.ps1 -Mode Enforce -Hours 2
```

What to expect:

- Sites in your rules stop loading in Edge, within about ten seconds.
- Adult sites are blocked by the extension, and refused by the family DNS resolver.
- Reddit adult communities and posts are blocked or hidden.
- InPrivate windows and adding profiles are turned off.
- Chrome and Firefox keep working, unless you add `-CloseBrowsers`.

Add `-LockWithoutExtension` to try the lockdown: turn the extension off in Edge and
watch Edge fall back to the extensions page alone. Remember that leaving it on means
Edge locks whenever the extension is not loaded.

## Step 4: Stop

**Ctrl+C** in the window. The policy is removed on the way out, and the script runs
`Remove-Trial.ps1 -KeepData` to be sure.

If the window was closed with the X, or the machine lost power, run this in
PowerShell as administrator:

```powershell
powershell -ExecutionPolicy Bypass -File tools\trial\Remove-Trial.ps1
```

It stops anything running, removes any service or scheduled task that exists, takes
the browser policy back off, and offers to delete the data in
`C:\ProgramData\FocusTool`.

## Checking for yourself

Open `edge://policy`. During a trial it lists Focus Tool's values; after
`Remove-Trial.ps1` it should list none of them. Click **Reload policies** if it looks
stale.

## Known rough edges on a real machine

- **Secure DNS is forced on in Edge** while the trial runs, pointing at Cloudflare's
  family resolver. It is removed when the trial stops.
- **Blocking applies to Edge only.** Chrome and Firefox are ignored unless you pass
  `-CloseBrowsers`, which closes them rather than filtering them.
- **Changing your rules still costs a wait.** The trial does not shorten the seven
  days for loosening a rule; it only makes the enforcement itself reversible.
