# Backend status

Where the backend stands, and the short list of work that can only be finished with
the test VM actually running.

## Done, built and tested on this machine

| Area | State |
| --- | --- |
| Rule model, tiers, change classifier | Done. Tightening/loosening/forbidden all tested |
| SQLite rule, request, lock, anchor stores | Done |
| Trusted time: agreement, monotonic clock, countdown | Done, verified against the live internet |
| Remote state store (Cloudflare Worker) | Deployed and verified live end to end |
| Local API: rules, proposal, classify, unlock, lock, status | Done, served on loopback |
| Tasks, pomodoro, calendar | Done |
| Insight Log: recording, daily figures, trends | Done |
| Commitment lock and edit window | Done |
| Compile-time separation of blocker and personal code | Done, enforced by a failing build |
| Enforcement plan, reconciler, browser policy generation | Done, pure and tested |
| Windows adapters: registry, process, browser classifier | Built; classifier verified on the host against real Chrome, Edge, Firefox |
| Enforcement loop, off by default, fail-closed | Done |
| Restart governor, install descriptors, install/uninstall scripts | Done |
| Browser extension: rules, apply, heartbeat | Built and tested; `/ext` endpoints verified against the running service |

Since brief v3, also done and tested: breaks, next-morning waits that apply on their
own, the one-day uninstall wait, Chrome managed like Edge, the block page's
endpoints and redirect, recording blocked visits, and YouTube taming. The remote
store is retired.

Test totals: 348 .NET, 65 extension, 21 Worker (the Worker is no longer used).

## Remaining, and why each needs the VM

Each of these changes system state or needs a browser, so it is verified in the
disposable VM (see `tools/vm/`), never on the laptop first.

1. **Enforcement enabled, for real.** Turn on `FocusTool:Enforcement:Enabled` in the
   VM and confirm a blocked site fails to load in Edge and Chrome within five seconds,
   Firefox is closed on launch,
   a deleted policy key returns within one cycle, and it all holds after a reboot. The
   logic is tested; this proves the registry writes and process kills land.

2. **Watchdog and repair executables.** `FocusTool.Watchdog.exe` and
   `FocusTool.Repair.exe` are not built yet. They wrap the tested restart governor
   around a kernel process-handle wait on the peer service (a `QueryServiceStatusEx`
   P/Invoke), which only means anything against real services under the service control
   manager. This is the largest remaining piece and is deliberately left for the VM,
   where the 2s-detect / 5s-restart numbers can actually be measured.

3. **Extension loaded from a folder, and the lockdown.** Load `extension/dist` in the
   VM's Edge and confirm the adult rulesets enable and the Reddit filter works on live
   Reddit. Then confirm the lockdown: removing the extension, disabling it, and turning
   off developer mode each leave Edge on the extensions page alone, within about 45
   seconds (at once for removal), and reloading the extension releases it. The profile
   settings format the probe reads was checked against a real Edge on the host.

4. **Hosts-file and firewall backstop.** The coarse fallback for the permanent tier.
   Writes to a system file, so VM first.

5. **Custom uninstaller, user path.** The wait is built: one day on the machine's
   own timer, requested and cancelled from LOCK. The uninstaller that runs only once it
   is served is still to build.

## Not blocking the frontend

The frontend talks to the local API, which is complete and frozen in
`contracts/openapi.yaml`. None of the VM work above changes that contract, so the UI can
be built in full against the running service now.
