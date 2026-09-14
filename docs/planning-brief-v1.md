# Focus & Follow-Through Tool — Planning Brief

## The real goal

This is not primarily a blocking tool. The actual failure pattern: plans get made, work gets started, and partway through the work I end up on YouTube anyway. Success is not a permanently locked-down PC. Success is consistently finishing what I plan to do, and eventually not needing the restrictions to make that happen. The blocker is scaffolding, not the point.

Whatever we build needs a way to show, from its own data, whether reliance on the blocker is going down while task completion holds up. If it can't answer that question, it hasn't done its job, regardless of how well any individual feature works.

## Priority order

1. Blocking / restriction system
2. Daily tasks and goals
3. Pomodoro timer
4. Calendar

The pomodoro timer is intentionally a separate feature. It should not be wired into the blocker.

## Working agreement

- Do not lock in major architectural or design decisions unilaterally: tech stack, service architecture, storage or backend choice, frameworks, how modules communicate. Flag these as open questions with 2-3 real options and tradeoffs, and wait for a decision before implementing them.
- Small implementation-level calls (naming, an obvious library pick for something already agreed, minor refactors) don't need sign-off.
- Build roughly in the module order below. Flag it if a later module turns out to be a dependency for an earlier one.
- Keep each module's responsibility inside its own boundary. If pomodoro code starts touching blocker state, or vice versa, stop and flag it rather than resolving it silently.

## Modules

1. **Blocklist Enforcement** — block specified sites and apps. Sites via hosts file plus firewall rules on resolved IPs, apps via process polling and termination. Runs continuously.
2. **Restricted Time Windows** — some blocked targets are reachable only in a set window (e.g. 6-10pm). Per-target schedule, checked by the enforcement loop.
3. **Code Gate** — one hashed code required to edit any blocking rule, confirm an unlock, or uninstall.
4. **Unlock Request State Machine** — requesting a restriction be lifted starts a 7-day wait; any change to the request resets the wait to 7 days.
5. **Remote State Store** — the code hash and every unlock timestamp live off-machine (small hosted API or database), so local file edits can't fake the passage of time or bypass the code.
6. **Persistence Layer** — Windows service plus a watchdog process, so enforcement can't be stopped by a normal "end task."
7. **Custom Uninstaller** — replaces the default uninstall path, gated by the Code Gate.
8. **Daily Task List** — add, edit, complete tasks for a given day. No timer or calendar coupling.
9. **Pomodoro Timer** — standalone work/break timer, logs each session. Can optionally reference a task for tracking, has no automatic effect on the blocker.
10. **Calendar View** — local events only, shown alongside tasks. No external sync yet.
11. **Daily Dashboard** — read-only view combining tasks, calendar, and completed sessions for the day.
12. **Follow-Through Insight Log** — tracks, per day/week: tasks planned vs completed, and how often a block was hit or an unlock was requested. Presented as neutral numbers, no pass/fail framing. This is the module that actually answers whether the real goal is being met.

## Evaluation criteria

**Functional correctness**
Each module's behavior matches its spec above exactly. "Works" means matches spec, not "mostly does the thing." Example: Blocklist Enforcement passes only if a blocked domain fails to load in Chrome, Firefox, and Edge within 5 seconds of the rule applying, and again after a reboot with zero manual steps.

**Tamper resistance**
Killing the main process via Task Manager triggers a watchdog restart within a defined, stated time (agree on the number during planning, it must be a number, not "quickly"). Manually editing the local hosts file or local config while the service runs does not survive past one enforcement cycle. Changing the system clock does not shorten the 7-day unlock wait, since that state lives remotely.

**Reliability**
All rules, pending unlock requests, tasks, and calendar data survive a reboot with zero manual reconfiguration. No silent data loss on a crash mid-write; last known good state is recoverable.

**Scope discipline**
Pomodoro and blocker modules share zero state or code paths, per the separate-feature decision. No module's code reaches into another module's responsibility without an explicit, agreed integration point.

**Security of the Code Gate**
The code is never stored or logged in plaintext anywhere, including source control and log files. A failed code attempt reveals nothing about how close the attempt was.

**Alignment with the real goal**
At any point, the Insight Log module can answer, from its own stored data, whether tasks are getting finished more often and whether reliance on the blocker (unlock requests, blocks actually triggered) is trending down. If the product can't answer that from stored data, it has failed this criterion regardless of how polished individual features are.

## What I want from you right now

Read this brief. Do not start writing code yet. Instead, walk through the open architectural questions this brief implies (at minimum: how the Remote State Store gets hosted, how the Persistence Layer and watchdog are structured, what stack the UI and enforcement engine are built in) and propose options with tradeoffs so we can decide together before any module implementation starts.
