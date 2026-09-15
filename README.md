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

Early. Module 1 has a working domain model and change classifier under test.
Nothing is enforced yet, and no privileged code exists.

| Module | State |
| --- | --- |
| 1. Rule Engine & Store | Domain model and change classifier done, 44 tests passing. Storage implementation still to do. |
| 2. Trusted Time | Not started |
| 3. Browser Enforcement | Not started |
| 4. App Enforcement | Not started |
| 5. Commitment Lock | Not started |
| 6. Persistence Layer | Not started |
| 7. Custom Uninstaller | Not started |
| 8. Remote State Store | Not started |
| 9-13. Tasks, Pomodoro, Calendar, Dashboard, Insight Log | Not started |

---

## Stack

| Layer | Technology |
| --- | --- |
| Enforcement, service, watchdog, uninstaller, local API | C# / .NET |
| Desktop UI | React + TypeScript in a Tauri shell |
| Browser extension | TypeScript, targeting Chrome, Edge, Firefox |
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
docs/          Planning briefs. v2 is current, v1 is kept for history.
src/           C# projects: core logic, service, watchdog, local API.
tests/         xUnit test projects.
extension/     Browser extension. Not yet created.
ui/            React + Tauri desktop UI. Not yet created.
```

---

## Build order

Modules are built roughly in the order listed in the brief. Modules 1 and 2 are
pure logic with no privileged operations, so they are safe to develop anywhere
and are the starting point. Everything from module 3 onward touches the registry,
the service control manager, or process termination, and belongs in the VM.
