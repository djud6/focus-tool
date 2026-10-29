# Review request for Codex: features and proposed implementation

You are reviewing the product direction and the planned implementation for
**Follow-Through** (this repository). Please read this file, look at the code it points
to, and return the scored review described in the last section. Be critical: the goal is
to catch weak ideas and bad designs *before* they are built. Do not write or change
code for this task.

## 1. What the product is for

A Windows productivity app whose purpose is to help a person **actually do what they
planned**, and over time need *less* restriction to do it. Three parts:

1. **Planning:** dump everything on your mind, get tasks with estimates, get a
   realistic day of focus blocks (pomodoros) and breaks around classes and events.
2. **Doing:** a playful always-on-top mini timer with a cartoon dinosaur says what's
   next and starts it in one click. Starting a focus block also blocks a "focus list"
   of distracting sites and apps until the block's planned end.
3. **Protecting:** rule-based website/app blocking. Stricter changes apply instantly;
   looser ones wait until 06:00 the next morning.

**Target user:** university students first, then young professionals; many with
ADHD traits (overwhelmed by busy screens, put off by friction, motivated by small wins).
**Tone:** a supportive coach, never a jailer, never a guilt machine. No streaks,
scores or shaming. The app suggests; the user decides.
**Commercial intent:** may be sold later, so designs should not block that (store-hosted
extension, accounts and a server later, instant uninstall by default with an opt-in
commitment mode).

## 2. Hard constraints already in the code

- **Separation guard:** blocker code and personal-data code share no types. Banned-symbol
  lists (`src/*/BannedSymbols.txt`) and `tests/FocusTool.Architecture.Tests` enforce it.
  Only `src/FocusTool.Service/Program.cs` (the composition root) sees both sides.
- **Insight Log is write-only** from everywhere except `src/FocusTool.Insight`.
- **Asymmetry:** tightening applies instantly; loosening goes through the classifier
  (`src/FocusTool.Core/Rules/ChangeClassifier.cs`) and waits until the next morning.
  There is no API route that loosens a rule directly. The only deliberate exception is
  the trial-phase blocking on/off switch (`PUT /api/enforcement`, only on an installed,
  switchable service).
- **The contract** is `contracts/openapi.yaml`; UI types are generated from it.

## 3. What is already built (please sanity-check these too)

| Area | Where |
|---|---|
| Blocking on/off switch | `src/FocusTool.Enforcement/EnforcementSwitch.cs`, `EnforcementLoop.cs` |
| Focus mode (work session blocks the focus list until planned end; stopping early doesn't lift it) | `src/FocusTool.Api.Enforcement/FocusService.cs`, `FocusSessionBridge` in `Program.cs`, `IWorkSessionListener` in `src/FocusTool.Personal/Stores.cs` |
| Multiple blocked time ranges per rule, YouTube taming outside them | `ui/src/schedule.ts`, `ui/src/screens/Rules.tsx` |
| Planner: intake seam (`ITaskExtractor`, line reader), recurring events, deterministic `DayPlanner`, saved day plans | `src/FocusTool.Personal/Planning.cs`, `src/FocusTool.Api.Personal/PlanningEndpoints.cs`, `ui/src/screens/Plan.tsx` |
| "What now?" + mini timer with reminders | `ui/src/screens/WhatNow.tsx`, `ui/src/plan.ts`, `ui/src/mini/` |
| Installer (NSIS via Tauri, installs the service, instant uninstall) | `ui/src-tauri/installer-hooks.nsh`, `ui/src-tauri/tauri.installer.conf.json` |
| Step 2 plan (AI intake with PDFs, Claude Haiku 5.5 recommended) | `docs/step2-ai-intake.md` |
| UI redesign brief | `docs/design-brief-prompt.md` |

## 4. Proposed features and how we plan to build them

Rate each one. For each, the *why* is the user value; the *how* is our planned design.

### A. Block packs
**Why:** new users choose "Social media" with one tap instead of typing domains.
**How:** a static catalog of packs (Social media, Video, Games, News, Shopping) in
`FocusTool.Core`. Applying a pack builds ordinary rules for its domains and sends them
through the existing proposal/classifier path, so adding is a tightening (instant) and
removing is a loosening (next morning). The "during focus sessions only" option adds
the pack's domains to the focus list instead. Per-user edits ("keep WhatsApp Web")
are just the resulting rules; the catalog never changes rules after the fact.

### B. Suggestions after a timetable is added (smart defaults)
**Why:** the app should set itself up from your real week, without you configuring it.
**How:** a suggestion engine produces cards with Accept / Not now / Never. Accepting
calls existing endpoints (rule proposal, plan settings), so a suggestion never changes
anything by itself. "Never" is remembered. Planned suggestions:
- **Class mode:** "Block Social media during your classes?" builds a scheduled rule whose
  blocked windows are the recurring events. *Open question:* deleting or moving a class
  later makes that rule looser, which waits until morning. Is that acceptable, or should
  class-mode rules be regenerated differently?
- **Gap blocks:** "2-hour gap Tue/Thu 13:00-15:00, make it a study block?" Computed from
  recurring events.
- **Block length:** the median free gap between classes picks 25 or 50-minute blocks.
- **Wind-down:** "Block Video after 22:00?"
*Placement question:* the engine needs recurring events (personal side), rules
(blocker side) and, for C, blocked-visit history (Insight, read-only to others). We plan
to put it in a new `FocusTool.Suggestions` assembly referenced only by the composition
root, and to let it read Insight through a narrow aggregate interface (hour-of-day
counts per pattern) rather than `IInsightReader`. Does that respect the separation
guard, or is there a better place?

### C. Suggestions from blocked visits
**Why:** turn evidence into a better rule: "You hit YouTube most around 15:00. Block it
14:30-16:00?"
**How:** hourly histogram of `BlockTriggered` Insight events per pattern over the last
14 days; suggest a window around the peak once there are at least N hits. Accept goes
through the proposal path (a tightening).

### D. Learning your estimates
**Why:** plans get realistic on their own.
**How:** when a task is completed, compare its estimate with the work minutes of
pomodoro sessions attached to it. After at least 5 such tasks, suggest a multiplier
(median ratio, clamped to 0.75-2.0) that the planner applies to future estimates.
Shown as a suggestion card; the multiplier lives in plan settings.

### E. Deadlines
**Why:** "Essay due Friday, about 4 hours" should spread itself across the week.
**How:** a new `Deadline` entity (title, due date, total minutes, remaining minutes).
Each day's "Plan my day" adds a task chunk of remaining / days-left (at least one focus
block) before the planner runs. Completed focus blocks on that deadline reduce the
remaining minutes. Missed days spread over the days left.

### F. Quick capture hotkey
**Why:** park a stray thought in two seconds without leaving the work.
**How:** Tauri global-shortcut plugin (Ctrl+Shift+Space) opens a tiny frameless input
window; Enter posts it to a new `inbox` list (or as a task for tomorrow with no
estimate) and closes. The next brain dump starts pre-filled with the inbox.

### G. "Just start"
**Why:** the hardest part is starting.
**How:** offered when a planned block's start passes with nothing running, or when a task
has been carried over before. Starts a 5-minute work session on that task, with an
optional one-line first step. Uses the existing pomodoro and focus mode; no new backend.

### H. Study buddy (later; needs accounts and a server)
**Why:** accountability without pressure.
**How:** presence only: friends see that you're in a focus block right now. No chat, no
scores, no history shared. Requires accounts, a small presence service, and an opt-in
per friend. Design placeholder only for now.

## 5. What to return

Please reply in this exact shape.

1. **Per feature (A-H):** a table with
   - Value to the target user (1-10)
   - Fit with the product's goals and tone (1-10)
   - Soundness of the proposed implementation (1-10)
   - Risk (low / medium / high), with one line on the main risk
   - The single most important change you'd make, or "none"
2. **Already-built pieces (section 3):** anything wrong, risky or likely to break.
3. **Missing:** anything important the plan misses (features, edge cases, security,
   commercial concerns).
4. **Answers** to the open questions in B (class-mode loosening; where the suggestion
   engine lives).
5. **Overall score** (1-10) and a verdict:
   - **GO:** overall >= 8, no feature below 6 on soundness, no high-risk blocker.
   - **GO WITH CHANGES:** list the changes required before building.
   - **RETHINK:** say what is wrong at the root.

Keep it concise and specific: file paths and concrete suggestions over general advice.
