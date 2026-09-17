# Focus & Follow-Through Tool

A Windows focus tool: rule-based website and application restriction, plus daily
tasks, a standalone pomodoro timer, a calendar, and a follow-through log.

**The blocker is scaffolding, not the point.** The goal is finishing what gets
planned, and eventually needing less restriction to do it. The Insight Log is
the module that decides whether this project succeeded. See
[docs/planning-brief-v2.md](docs/planning-brief-v2.md) for the full rationale
and every decision taken during planning.

---

## Status

Everything that needs no privileges is built and served by the local API: rules,
trusted time, the commitment lock, tasks, pomodoro, calendar, and the Insight Log.
Nothing is enforced yet. Enforcement, persistence and the uninstaller need the
test virtual machine, and the remote state store needs a Cloudflare sign-in.

| Module | State |
| --- | --- |
| 0. API contract | Frozen, and now served. OpenAPI plus generated TypeScript types in [contracts/](contracts/) |
| 0. Local API | Running. Rules, classify, proposal, unlock requests, and status, on loopback with a bearer token |
| 0. Separation guard | Done. Banned symbols, architecture tests, and a test that proves a violation fails the build |
| 1. Rule Engine & Store | Done. Domain model, change classifier, and SQLite store with append-only revisions |
| 2. Trusted Time | Done. Agreement, monotonic clock, countdown accounting, and network sources. Verified live |
| 3. Remote State Store | Deployed to Cloudflare and verified live end to end |
| 4. Browser Enforcement | Decision logic and policy generation done and tested. Registry adapter and VM check pending |
| 5. App Enforcement | Reconciler logic done and tested. Process and classifier adapters and VM check pending |
| 6. Commitment Lock | Done. Blind code, uniform-time checks, and the edit window that serving a wait opens |
| 7. Persistence Layer | Restart governor and install descriptors done and tested. Watchdog P/Invoke and VM check pending |
| 8. Custom Uninstaller | Install/uninstall scripts done. Wait-gated user path pending |
| 9. Daily Task List | Done. Domain, storage, and endpoints |
| 10. Pomodoro Timer | Done. Standalone, and incapable of touching the blocker |
| 11. Calendar View | Done. Local events only |
| 12. Daily Dashboard | Not started. Composed from the endpoints above |
| 13. Insight Log | Done. Event recording, daily figures, and both trend lines |

---

## Stack

| Layer | Technology |
| --- | --- |
| Enforcement, service, watchdog, uninstaller, local API | C# / .NET |
| Desktop UI | React + TypeScript in a Tauri shell |
| Browser extension | TypeScript, Edge only, published unlisted on Edge Add-ons |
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

### Measuring waits remotely

Without further configuration, seven-day waits are measured on this machine,
where the countdown can be edited, and the service logs a warning saying so.
Once the Worker in [remote/](remote/) is deployed, set both of these and the
server decides instead:

```powershell
$env:FocusTool__Remote__BaseUrl = "https://focus-tool-remote.<your-subdomain>.workers.dev"
$env:FocusTool__Remote__Secret  = "<the same API_SECRET given to the Worker>"
```

Setting only one of them stops the service from starting. That is deliberate:
a half-finished configuration silently falling back to the local countdown
would quietly disable the protection it was meant to switch on.

If the Worker cannot be reached, waits pause and restrictions stay on.

## Checking the clock

The seven-day wait is only as good as the clock behind it, so there is a
diagnostic that shows whether this machine can reach agreement on the time.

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
once a build is trusted.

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
extension/     Edge extension: adult list, Reddit filter, schedules, safe search, heartbeat.
ui/            React + Tauri desktop UI. Not yet created.
```

`docs/planning-brief-v2.md` is the current specification and records every
decision with its reasoning. `docs/backend-implementation-plan.md` is the build
order derived from it.

---

## Build order

Modules are built roughly in the order listed in the brief. Modules 1 and 2 are
pure logic with no privileged operations, so they are safe to develop anywhere
and are the starting point. Everything from module 3 onward touches the registry,
the service control manager, or process termination, and belongs in the VM.
