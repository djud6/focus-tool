# Backend Implementation Plan — Focus & Follow-Through Tool

## Context

The planning brief at `focus-tool/docs/planning-brief-v2.md` settles what to build
and why. This plan turns it into a build order for the **backend only**, because
the frontend is being designed separately in Claude Design.

Module 1 is already written and green: the rule model, the weekly time mask, and
the change classifier that decides tightening versus loosening, with 44 passing
tests. Everything below builds on it.

Two things drive the sequencing. First, the frontend design work needs a frozen
API contract to bind to, so that contract is an early deliverable rather than a
late one. Second, an independent design pass surfaced a finding that changes the
module order given in the brief, flagged below.

---

## Decisions taken

| Question | Decision |
| --- | --- |
| Local API | Loopback HTTP on 127.0.0.1, shared-secret token file readable only by admin |
| Storage | SQLite for everything |
| Blocker vs personal data | One service, separate stores, separation enforced at compile time |
| Extension feed risk | Spike it before module 3 |
| Browser scope | Manage Chrome and Edge only. Terminate every other browser |
| Safe search | Per-rule and window-following, never machine-wide and always on |

---

## Browser scope: Chrome and Edge only

Both are Chromium, so one extension package and one policy mechanism covers both
at almost no marginal cost. Edge must be managed rather than terminated because
Windows relaunches it for system functions.

Everything else, including Firefox and Brave, is treated as an unmanaged browser
and terminated on launch by app enforcement, which has to exist regardless.

This removes the single largest risk in the original plan. Release Firefox refuses
to install an unsigned extension under any policy, which would have made a Mozilla
unlisted add-on submission a week-one external dependency with a turnaround
outside your control. Dropping Firefox from the managed set removes that entirely,
along with the separate policy-file mechanism Firefox needs because its updates
wipe configuration out of the install directory.

**Practical note:** uninstall Firefox and Brave from the machine. The termination
path should be a backstop against a fresh download, not something that fires every
time you click the wrong icon.

---

## Safe search is per-rule, not global

Safe search attaches to a rule and follows that rule's window. It is never a
machine-wide setting that is always on.

**Accepted consequence.** Safe search was one enforcement layer for the permanent
adult category, and that category has no window, so it loses that layer. The
domain blocklist and the extension's own URL filtering still cover it at all
times, and those carry the bulk of the enforcement. What is lost is some residue
in image and video search results. The trade is that ordinary searches during work
hours are no longer quietly filtered.

---

## Why there is a watchdog

Recorded because it came up and the answer is not obvious.

The service and the watchdog watch **each other**. Each waits on the other's
process handle rather than polling, which is what produces the two second
detection number.

Killing the watchdog first therefore gains nothing. The service notices within two
seconds and restarts it. Winning requires killing both inside that window, which
needs a prepared script and is effectively impossible by hand. Every attempt logs a
tamper event, so a bypass is recorded even when it succeeds.

A watchdog exists rather than relying on Windows to restart the service because
Windows service recovery only fires on an unexpected termination. A clean stop
through the services console is not a crash, so recovery does not fire there. The
peer process is what covers that case.

**Honest gap:** killing both at the same instant falls back to slower recovery,
sixty seconds worst case.

---

## The one change to the brief needing sign-off

### Move the Remote State Store much earlier

The brief puts it at position 8. It should run right after Trusted Time.

Local trusted time cannot be made forgery-proof against this particular attacker.
Pinning the certificate of a time source defeats a redirected host entry and even a
freshly installed root certificate, but it does not defeat editing the pinned key
out of the binary, and you are the author of the binary. Every other local defence
has the same ceiling. A hosted store is the only thing that actually fixes it,
because a server will not accept a rewrite of the past.

Keeping it at position 8 means modules 3 through 7 get built on a countdown you
already know how to defeat.

---

## Phase 0 — De-risk and freeze the contract

**0a. Extension force-install spike.** Prove that a self-hosted extension can be
force-installed and cannot be disabled, in Chrome and Edge. Deliverable is a
packaged extension, a working update feed served from the local API host, and a
screenshot of greyed-out Remove and Disable controls.

Constraints the spike must confirm: the extension identity derives from a private
key that must be backed up outside the repository, feed versions must increase
strictly or updates are silently ignored, and blocking uses the current
declarative request API with its rule-count cap, which the adult list will hit.
Split the large permanent list into static rulesets and keep schedule-dependent
rules dynamic.

**0b. Freeze the API contract.** Write the OpenAPI document and generate
TypeScript types from it before implementing any endpoint. This is what your
Claude Design work binds to. Hand over the generated types as soon as they exist.

The contract has one non-obvious shape. The API exposes no endpoint that can
loosen a rule. There is a single proposal endpoint that takes a proposed rule set,
runs it through `ChangeClassifier.Classify`, and applies it only when the outcome
is unchanged or tightening. A loosening becomes a pending request. A forbidden
change is rejected. The rule store is not registered in the API project at all.

**0c. Project skeleton and compile-time separation.** Create the assembly layout
and make the separation rule fail the build rather than rely on discipline.

```
FocusTool.Contracts.Insight   the only shared assembly, no dependencies
FocusTool.Core                exists
FocusTool.Time                trusted clock, monotonic time, timezone policy
FocusTool.Enforcement         reconcilers, browser policy, process control
FocusTool.Enforcement.Storage SQLite rule store and audit chain
FocusTool.Personal            tasks, pomodoro, calendar
FocusTool.Personal.Storage    SQLite for personal data
FocusTool.Api.*               endpoint extensions, one per side
FocusTool.Insight             reads both event streams, writes neither
FocusTool.Service             composition root, wiring only
FocusTool.Watchdog
```

Use `Microsoft.CodeAnalysis.BannedApiAnalyzers` with `RS0030` set to error, wired
in through a `Directory.Build.props` under `src/` so new projects inherit it. Ban
the personal namespaces from enforcement code and vice versa. Also ban
`DateTime.UtcNow` inside `FocusTool.Time` and `FocusTool.Enforcement`, which turns
"never use the system clock for a countdown" into a compile error.

Add an architecture test project that inspects built assemblies and asserts no
assembly except the composition root references both sides. Add one test that
shells a build against a deliberately non-compliant fixture and asserts it fails.
Without that last test the guard rots the first time someone adds a suppression.

---

## Phase 1 — Finish module 1 and build module 2

**Module 1 storage.** Implement `IRuleStore` over SQLite at
`C:\ProgramData\FocusTool\state.db`. The interface already exists at
`src/FocusTool.Core/Storage/IRuleStore.cs` and is already async and
version-tokened, so the hosted implementation later needs no caller changes.

**Module 2, Trusted Time.** The most important correctness work in the project.

Query several independent operators over two protocols: direct network time
requests to named servers from different organisations, plus date headers from
encrypted web requests to endpoints on distinct infrastructure. Do not use the
Windows Time service, which an admin stops with one command and which is already
stopped on this machine. Do not use a round-robin pool, because the operator behind
any given response is arbitrary, which is the opposite of independent sources
agreeing.

At least one agreeing source must be certificate-pinned, otherwise a single line
in the hosts file forges the whole set. Require three successful responses within
a two second spread of the median, one of them pinned. Anything less pauses the
countdown.

Two details carry the tamper resistance:

- The within-boot clock must be the **biased** interrupt time, which keeps counting
  across sleep. The obvious alternatives all exclude sleep, so closing the lid
  overnight would silently erase hours from a seven day wait.
- Store accumulated elapsed seconds, never a target timestamp, and keep a
  high-water mark of the latest trusted instant ever seen. Rolling the clock back
  then cannot rewind a countdown. The worst it achieves is pausing it, which is the
  right direction to fail in.

Cap any single credit at roughly a day and log it if the cap is hit.

Timezone changes are observed, logged, and adopted after twenty four hours, with a
cross-check against network-reported location. `WeeklyMask.IsPermitted` already
takes a caller-supplied local time, which is the right shape for injecting the
delayed timezone.

---

## Phase 2 — Remote State Store (moved up from position 8)

Implement `IRuleStore` and the pending-request timestamps against a hosted
backend. The seven day rule is evaluated server-side. The local client can request
an unlock, never grant one.

Blocks stay enforced when the server is unreachable and the countdown pauses. That
behaviour is already agreed and the local design behaves identically, so this is a
swap rather than a redesign.

---

## Phase 3 — Enforcement

**Module 3, Browser Enforcement.** Policy registry keys for Chrome and Edge,
reapplied every reconciliation cycle. Force-install the extension, block the
extensions page so there is nothing to click, and pin safe search per rule
according to that rule's window.

**Module 4, App Enforcement.** Process start events as the primary detector with a
sub-second poll as backstop, which is what meets the two second bound without
burning CPU.

Unmanaged browser detection must not match on file name. Check the embedded
original filename, then verify the publisher signature with full chain validation,
then compare the image path against the registered install path. That third check
is the one that catches a downloaded portable browser, because it is genuinely and
correctly signed. Firefox and Brave fall out of this naturally now that they are
unmanaged.

Add a heartbeat from the extension and compare the count of browser root processes
against the count of distinct heartbeats. That catches the residual case where a
properly installed browser somehow runs without the policy applying.

Inspect command lines and terminate on switches that disable extensions, load an
alternate profile directory, or point at a proxy.

---

## Phase 4 — Commitment Lock, Persistence, Uninstaller

**Module 5, Commitment Lock.** Hash the blind code with a slow key derivation
function and a random salt. Compare in constant time. Return after a fixed delay
regardless of outcome, so response time reveals nothing, including whether a code
is set at all. Uniform error text, no attempt counter, no rate-limit message. The
audit event records a timestamp and nothing else.

Any edit to a pending request resets the elapsed counter to zero. Compare the
canonical serialisation of the proposed rules, not the form state, so opening a
form and closing it resets nothing.

**Module 6, Persistence.** Two services, both auto-start, each waiting on the
other's process handle, with Windows service recovery actions as a second leg and a
scheduled task as a third. Register both under the Safe Boot keys so stopping
enforcement requires more than a safe mode reboot.

**Module 7, Custom Uninstaller.** Routed through the seven day wait, not the code.

---

## Phase 5 — Personal data and the scoreboard

Modules 9 through 11 are ordinary domain work behind the same API: daily tasks,
pomodoro sessions, local calendar events. They share no types with enforcement.

Module 13, the Insight Log, is the one sanctioned crossing point. It reads both
event streams and writes to neither. Both sides depend only on a write-only sink
interface; only the Insight project depends on the reader. Event categories are
strings rather than enums, deliberately, so adding a new tamper reason on the
enforcement side never touches code the personal side compiles against.

It must answer, from stored data, whether tasks are getting finished more often and
whether blocks triggered, unlock requests, abandoned requests, and tamper events
are trending down.

---

## What will not meet the stated numbers

Stated plainly now rather than discovered later.

1. **Killing both services at the same instant** has no five second guarantee.
   Single kills meet it. Simultaneous kills fall back to a scheduled task, worst
   case sixty seconds.
2. **Unmanaged browsers are terminated after launch, not prevented from launching.**
   A page can render for a second or two first. True pre-execution blocking needs a
   kernel driver, which is not appropriate here.
3. **Launching a browser with extensions disabled via a command line switch cannot
   be prevented by policy.** It can only be detected and the browser killed, which
   inherits the limitation above.
4. **Local trusted time cannot be made forgery-proof against you.** This is why the
   remote store moves earlier.
5. **Nothing in user mode survives an offline disk edit** from the recovery
   environment. The brief already accepts this by choosing cost and evidence over
   prevention.

---

## Verification

Each phase ships with its own proof, not a promise.

- **Module 1 and 2:** unit tests. For trusted time, a fake source set that lets
  tests simulate disagreement, offline stretches, clock jumps in both directions,
  and sleep across a reboot.
- **Module 3:** in the virtual machine, load a blocked URL in Chrome and Edge and
  confirm failure within five seconds. Delete the policy key and confirm it returns
  within one cycle. Reboot and confirm it holds with no manual steps. Confirm safe
  search turns on at a window boundary and off at its close.
- **Module 4:** launch a portable browser copy and time the termination. Launch
  Firefox and confirm it is terminated. Kill a blocked application in a respawn
  loop and confirm it is caught.
- **Module 6:** kill the service from Task Manager and time the restart. Repeat for
  the watchdog. Stop a service cleanly from the services console and confirm the
  peer restarts it. Boot into safe mode and confirm enforcement runs.
- **Architecture:** the build-failure test described in phase 0c.

All enforcement testing happens in the Hyper-V virtual machine, never on the
laptop. Everything through phase 2 is pure logic and safe to develop on the host.

---

## One correction needed in the brief

Line 108 of `docs/planning-brief-v2.md` is corrupted. It reads "Schedules alone. A
full, most days." A clause was lost. It should say the budget gets added later only
if the Insight Log shows the evening window being consumed in full on most days.
