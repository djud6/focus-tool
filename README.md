# Focus & Follow-Through Tool

A Windows focus tool: rule-based website and application restriction, plus daily
tasks, a standalone pomodoro timer, a calendar, and a follow-through log.

**The blocker is scaffolding, not the point.** The goal is finishing what gets
planned, and eventually needing less restriction to do it. The Insight Log is
the module that decides whether this project succeeded. See
[docs/planning-brief-v2.md](docs/planning-brief-v2.md) for the full rationale,
and [docs/planning-brief-v3.md](docs/planning-brief-v3.md) for what replaced
parts of it: breaks, next-morning waits, a one-day uninstall, and Chrome.

---

## Status

The backend is complete. Enforcement runs, and can be tried on a machine in daily
use with the reversible trial in [docs/trial-on-this-pc.md](docs/trial-on-this-pc.md),
or installed for real with `tools\install\Install-FocusTool.ps1`: one Windows service,
restarted if killed, removed with a one-day wait. The desktop UI is being finished;
see [docs/work-split.md](docs/work-split.md).

**Launching:** [docs/launch.md](docs/launch.md) is the checklist from here to real users,
and [docs/store-submission.md](docs/store-submission.md) publishes the extension.

| Module | State |
| --- | --- |
| 0. API contract | Served. OpenAPI plus generated TypeScript types in [contracts/](contracts/) |
| 0. Local API | Running on loopback with a bearer token |
| 0. Separation guard | Done. Banned symbols, architecture tests, and a test that proves a violation fails the build |
| 1. Rule Engine & Store | Done. Loosening waits until the next morning and then applies on its own |
| 2. Trusted Time | Done. Now tops up waits rather than gating them |
| 3. Remote State Store | Retired by brief v3. The service no longer uses it |
| 4. Browser Enforcement | Done for Edge and Chrome, checked read-only on this laptop. Block page and YouTube taming in the extension |
| 5. App Enforcement | Done. Firefox and other browsers closed. Hosts and firewall backstop dropped by brief v3 |
| 6. Commitment Lock | Done. Whether the blind code stays is open in brief v3 |
| 7. Persistence Layer | Done, light: one service with Windows recovery; every stop recorded |
| 8. Custom Uninstaller | Done. Uninstall-FocusTool.ps1 asks, then uninstalls once the day is served |
| 9. Daily Task List | Done |
| 10. Pomodoro Timer | Done. Standalone, and incapable of touching the blocker |
| 11. Calendar View | Done. Local events only |
| 12. Daily Dashboard | The NOW screen |
| 13. Insight Log | Done. Blocked visits and breaks now recorded |
| Breaks | Done. A fixed time off that ends on its own, with waits that grow with use |
| Desktop UI | All screens built; Tauri shell and design pass in progress |

---

## Stack

| Layer | Technology |
| --- | --- |
| Enforcement, service, watchdog, uninstaller, local API | C# / .NET |
| Desktop UI | React + TypeScript in a Tauri shell |
| Browser extension | TypeScript, Edge and Chrome, loaded from a folder |
| Tests | xUnit |

---

## Prerequisites

| Tool | Status on this machine |
| --- | --- |
| Git | 2.55.0 |
| .NET SDK | 10.0.401 |
| Node.js LTS | 24.19.0 |

On a fresh machine, such as the test VM, install the toolchain with:

```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
winget install --id OpenJS.NodeJS.LTS -e
```

Open a new terminal afterwards so the PATH updates.

---

## Running the tests

```powershell
dotnet test
```

## Running the service

```powershell
dotnet run --project src/FocusTool.Service
```

It listens on `http://127.0.0.1:47810` and nowhere else. Every request needs a
bearer token, generated on first run and written to
`C:\ProgramData\FocusTool\api-token`.

```powershell
$token = (Get-Content C:\ProgramData\FocusTool\api-token -Raw).Trim()
Invoke-RestMethod http://127.0.0.1:47810/api/status -Headers @{ Authorization = "Bearer $token" }
```

The token keeps other local processes and other users out. It does nothing
against this machine's administrator, which is why the API's safety comes from
having no endpoint that can loosen a restriction rather than from the token.

To point it at a scratch database instead of the real one, set
`FocusTool__DatabasePath`.

### How waits are measured

Every wait runs on this machine: loosening a rule lands at 06:00 the next
morning, uninstalling takes a day, and a break's wait is minutes. Each is also
measured on the machine's own timer, which counts through sleep and cannot be
set, so moving the clock forward does not finish one. The remote store in
[remote/](remote/) is retired; `FocusTool:Remote` settings are ignored.

## Checking the clock

Trusted time tops up waits across shutdowns, so there is a diagnostic that
shows whether this machine can reach agreement on the time.

```powershell
dotnet run --project src/FocusTool.TimeCheck
dotnet run --project src/FocusTool.TimeCheck -- --capture-pins
```

The second form collects certificate pins, which harden the clock against an
administrator who installs their own root certificate authority. Capture them
only at a moment you believe the machine is not being interfered with, because a
pin captured through an attacker's certificate pins the attacker.

---

## Two rules that are not negotiable

**Develop and test in a virtual machine, never on your daily laptop.** This
project builds a service that is deliberately hard to uninstall, containing a
permanent rule tier with no removal path by design. A bad pattern tested on the
host machine is not an inconvenience, it is a permanent block on a machine you
depend on. Windows 11 Pro includes Hyper-V at no cost. Install on the host only
once a build is trusted. The one exception is the trial in
[docs/trial-on-this-pc.md](docs/trial-on-this-pc.md), which installs nothing,
undoes itself when it stops, and lets go on its own after a set time.

**Nothing secret is ever committed.** No code, no code hash, no local
enforcement state, no request timestamps. The `.gitignore` covers the known
paths, but the rule is broader than the file.

---

## Repository layout

```
docs/          Planning briefs and the backend implementation plan.
contracts/     OpenAPI contract and the TypeScript types generated from it.
src/           C# projects: core logic, enforcement, personal data, service.
tests/         xUnit test projects, including the architecture guards.
extension/     Edge and Chrome extension: adult list, Reddit filter, schedules, block page,
               YouTube taming, safe search, check-in.
ui/            React + Tauri desktop UI.
```

`docs/planning-brief-v2.md` is the specification and records every decision
with its reasoning; `docs/planning-brief-v3.md` replaces parts of it and wins
where they differ. `docs/backend-implementation-plan.md` is the build
order derived from it.

---

## Build order

Modules are built roughly in the order listed in the brief. Modules 1 and 2 are
pure logic with no privileged operations, so they are safe to develop anywhere
and are the starting point. Everything from module 3 onward touches the registry,
the service control manager, or process termination, and belongs in the VM.
