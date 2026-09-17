# Focus & Follow-Through Tool — Planning Brief v2

Supersedes `focus-tool-planning-brief.md`. Changes here came out of the planning
interview and are marked **[decided]**, **[recommended]**, or **[open]**.

---

## The real goal

Unchanged, and still the point. The failure pattern is not "I lack a blocker."
It is that plans get made, work gets started, and partway through I end up on
YouTube anyway. Success is consistently finishing what I plan to do, and
eventually needing less restriction to make that happen.

The blocker is scaffolding. The Insight Log is the scoreboard. If the tool
cannot show, from its own stored data, whether reliance on the blocker is
trending down while completion holds up, it has failed regardless of how well
any individual feature works.

**Added constraint from the interview:** the blocker must also be genuinely
effective. Not impossible to defeat, but hard enough that defeating it is slow,
deliberate, and recorded. An easily-clicked-away blocker is worse than none,
because it teaches that the commitment is theatre.

---

## The tamper model, stated honestly

This machine is a personal laptop with an admin account. Any locally running
enforcement can, given enough deliberate effort, be defeated by its admin. That
is not a flaw to be engineered away, it is the ground truth the design sits on.

So the goal is not prevention. The goal is three things:

1. **Cost.** Bypassing takes real time and deliberate steps, never a click.
2. **Deliberateness.** No bypass happens by accident or in a single impulse.
3. **Visibility.** Every bypass attempt is recorded and shows up in the Insight
   Log as data, not as a failure notice.

A logged bypass still feeds the module that answers the real question. Design
accordingly: prefer recording over blocking where the two conflict.

**Explicitly rejected:** demoting the daily Windows account to standard user.
The daily cost to development work outweighs the benefit. Revisit only if the
admin-account weakness turns out to be the one actually being exploited.

---

## Decisions from the interview

### Commitment model **[decided]**

The lock is a **renewable commitment**, not a permanent one.

- A random code is typed blind, unseen, and never recorded anywhere. Only a
  one-way hash is stored. The code is unrecoverable by design.
- Because the code is unrecoverable, **the code is not the unlock path.** Time
  is. The code exists only to prevent casual in-app editing.
- Getting out requires **requesting an edit window and waiting seven days.**
- **Any change to a pending request resets the clock to seven days.**
- When the window opens, rules can be edited freely, then re-locked with a new
  blind code.
- Worst-case lockout is therefore one cycle. There is no brick scenario, which
  is why the break-glass escape from v1 has been **removed entirely**.

**Wait length: seven days.** One number, no variants.

**No automatic window.** A window that opens on a schedule is a recurring
temptation that never goes away. Nothing opens unless it is requested.

### The tightening asymmetry **[decided]**

This is the single rule that holds the whole design together.

| Action | Path |
| --- | --- |
| Add a block | Instant, free |
| Shrink a time window | Instant, free |
| Move a rule to a stricter tier | Instant, free |
| Remove a block | Request, seven days |
| Widen a time window | Request, seven days |
| Move a rule to a looser tier | Request, seven days |
| Uninstall | Request, five days, counted offline |

Without this, the system defeats itself: at three in the afternoon you simply
edit the evening window to start at three.

### Uninstall wait **[decided]**

Five days, not seven, and it must be possible with no internet. It runs on the
machine's own timer rather than the remote store: the biased interrupt time,
which counts through sleep and cannot be set. Moving the Windows clock does not
shorten it, which is why the PC clock itself was rejected: setting the date
forward five days would have finished the wait in a minute and removed every
block. Time the machine is switched off is credited once trusted time is
available, capped at two days per gap. Once served it stays available for 24
hours, then lapses. Uninstalling removes everything, including the permanent
tier.

### Rule tiers **[decided]**

Three tiers. Every rule is a URL pattern or process name carrying a tier and,
where relevant, a schedule.

- **Scheduled** — available only inside a user-defined window. Example: Reddit,
  six to ten in the evening.
- **Blocked** — off entirely. Removable through the request-and-wait cycle.
- **Permanent** — never available. No code, no wait, no in-app removal path.

**Permanent is not user-assignable.** This is deliberate. Nothing can be made
permanent in the heat of the moment. The tier ships pre-populated with one
built-in category and is otherwise closed.

### Usage budgets **[deferred, field reserved in the model]**

The driving case is chess. Chess is not the enemy, two hours of chess during a
work day is. The question raised was whether a daily time budget should exist,
and whether budgets are a cop-out.

**Decision: no budget in version one. Schedules alone.** Add a budget later only
if the Insight Log shows the evening window being consumed in full on most days.
Let the stored data make this call rather than guessing at it now. The rule
model carries an optional `budgetMinutes` field from day one so that adding it
later is a feature, not a refactor.

**Why schedules are probably sufficient.** A schedule already answers the
question that matters. Chess during work hours is the problem. Chess at nine in
the evening is not. If the window is correctly placed, the budget is solving a
problem that may not exist.

**The condition under which a budget is a cop-out.** A budget with no schedule
is a cop-out, because the site is then one click away at ten in the morning
until the allowance runs out, which is exactly the interleaving failure. A
budget subordinate to a window is not a cop-out, because it never makes anything
available that the schedule had closed. **Therefore: a budget may never exist
without a schedule, and may never override one.** If budgets are added, this is
a hard constraint, not a default.

### Rejected: unlocking distractions as a pomodoro reward

Proposed and rejected. Two independent reasons, either sufficient.

**Behavioural.** Pairing a completed work block with the highest-stimulation
option available is the worst possible reward design. It trains the association
that work is the price paid for YouTube, and it places the stimulation contrast
at precisely the moment the next block has to start. The underlying claim, that
high-stimulation reward immediately after low-stimulation effort makes returning
to the effort harder, is directionally sound, though the popular dopamine
framing of it overstates how well the mechanism is understood. The practical
conclusion holds regardless: do not interleave.

**Architectural.** It violates the scope discipline rule in this brief. Pomodoro
and blocker modules share zero state and zero code paths. A pomodoro completion
that unlocks a blocked target is exactly the coupling that rule exists to
forbid.

If a reward after a pomodoro is wanted, it must be something that does not
compete with the work for attention, and it must not be gated by the blocker.

### Adult content **[decided]**

Hardcoded as the sole permanent category. Enforcement is layered because no
single mechanism covers it:

- A maintained adult-domain blocklist, refreshed on a schedule.
- Safe search on Google, Bing, YouTube, and DuckDuckGo, pinned through the
  supported policy mechanisms. Note that this is now window-following rather than
  always on. See the safe search decision below.
- Page-level filtering where a site exposes a usable signal. Reddit does, via
  its adult flag.

**X / Twitter is a known exception.** It exposes no reliable in-page adult
marker, its adult content arrives through the algorithmic feed and search, and
the sensitive-media setting is account-level and trivially flipped. Partial
filtering is not achievable. X is therefore **all or nothing**, and the
decision taken is to place it in the permanent category whole.

### Blocking granularity **[decided]**

**Page-level, not site-level.** This is a requirement, not a preference. The
driving case is "Reddit available six to ten, Reddit adult content never
available," which cannot be expressed with whole-site rules. Every rule is a
URL pattern with its own tier and schedule.

### Scope **[decided]**

**Websites plus desktop applications on this laptop.**

App enforcement is not a bonus feature sitting beside browser enforcement. It is
what makes browser enforcement work. The enforced-extension policy only covers
managed, installed browsers; downloading a fresh portable browser evaporates
every rule. Closing that hole requires terminating any browser not carrying the
enforced policy, which is app enforcement. The two are one feature.

**Phone is a known, accepted gap.** Close it with built-in platform screen-time
controls. No code from this project.

### Time handling **[decided]**

Two clocks, deliberately separated.

- **Schedules are wall-clock.** Stored as local time plus an IANA timezone. A
  six-to-ten window means six in the evening wherever you are standing, so it
  follows you across borders.
- **Waits are elapsed time.** Stored in Coordinated Universal Time and advanced
  only against network-confirmed time from several independent sources that
  agree. If no trusted time is available, the countdown pauses. Changing the
  system clock does nothing.
- **Timezone changes are a loosening action.** Permitted and logged, but take
  effect after twenty four hours, cross-checked against network-reported
  location. Real travel is unaffected. A two-in-the-afternoon impulse is not.

### Stack **[decided]**

- **Enforcement, service, watchdog, uninstaller, local API: C# / .NET.**
  Windows services, firewall rules, process control, and registry policy are all
  first-class, and it ships without a separate runtime.
- **UI: React and TypeScript in a Tauri shell,** talking to the service over a
  local API. Two languages to write. Real charting for the Insight Log. The UI
  is a thin client and killing it does not affect enforcement.
- **Browser extension: TypeScript,** targeting Edge, loaded from a folder. See
  the browser scope decision below.

### Browser enforcement mechanism **[decided]**

Extension-first, matching what the strongest commercial tool in this space
actually does, but with a stronger install path.

- The extension is **force-installed through enterprise policy**, which greys
  out both Remove and Disable in the browser's own extensions page. There is
  nothing to click, so the "just toggle it off" failure mode does not exist.
- The policy lives in registry keys. **The service guards those keys and
  reapplies them every reconciliation cycle**, so manual edits die within one
  cycle.
- Browsers without the enforced policy are terminated by app enforcement.
- Hosts file and firewall rules remain as a **backstop only**, not the primary
  mechanism. Encrypted DNS in modern browsers bypasses the hosts file, and
  blocking resolved IPs is unworkable for shared infrastructure such as Google's.

**Resolved build risk:** force-installing a self-hosted extension turned out to be
impossible on this laptop. Chrome and Edge only force-install an extension from
outside their own store on a PC joined to Active Directory, joined to Entra ID, or
enrolled in Chrome Enterprise Core. Publishing to a store was ruled out, so the
extension is loaded from a folder and cannot be locked in place. See browser scope
for how removing it is made pointless instead.

### Browser scope **[decided]**

**Edge is the one managed browser. Every other browser, Chrome included, is
terminated on launch.**

Revised from "Chrome and Edge". A locked extension on a personal PC has to come
from the browser's store, and publishing was ruled out. So the extension is loaded
from a folder under Program Files, and removing it is made pointless rather than
impossible: while it is missing, Edge's policy blocks every site except the
extensions page. Removing it, disabling it, turning off developer mode, or
launching Edge with extensions disabled all end the same way. The service decides
"missing" from two signals, because either alone can be faked or can fail: a
check-in from the running extension every ten seconds, and Edge's own profile
settings saying it is installed and enabled. This is the same idea Cold Turkey
uses, where a stopped extension gets the browser closed, but it leaves nothing to
retry: relaunching lands on the same locked browser.

Only one browser gets this, so Chrome is terminated like Firefox. Edge has to be
the managed one rather than terminated, because Windows relaunches it for system
functions.

Edge's policy carries layers that do not depend on the extension at all: every
blocked site in the browser's own URLBlocklist, secure DNS locked to Cloudflare's
family resolver, and InPrivate, Guest mode and new profiles disabled, since each
would be a browser without the extension. The extension adds the full adult list and the
Reddit filter on top.

Firefox and Brave are treated as unmanaged browsers and killed by app
enforcement, which has to exist regardless.

**Why Firefox is excluded.** Release Firefox refuses to install an unsigned
extension under any policy, and the signature requirement cannot be turned off on
release builds. Supporting it would have meant a Mozilla unlisted add-on
submission as a week-one external dependency with a turnaround outside our
control, plus a separate policy-file mechanism, because a Firefox update wipes
configuration out of its install directory. Excluding it removes the single
largest risk in the build with no loss to the requirement, since page-level rules
still work everywhere they are actually used.

**Practical note:** uninstall Firefox and Brave from the machine. The termination
path should be a backstop against a fresh download, not a daily occurrence.

### Safe search **[decided]**

**Safe search is a property of a rule and follows that rule's window.** It is
never a machine-wide setting pinned on at all times.

**Accepted consequence.** Safe search was one enforcement layer for the permanent
adult category, and that category has no window, so it loses that layer. The
domain blocklist and the extension's own URL filtering still cover it at all
times, and those carry the bulk of the enforcement. What is given up is some
residue in image and video search results. The trade is that ordinary searches
during work hours are no longer quietly filtered.

---

## Open questions

### Remote state store **[decided]**

**Approved. Build local first behind a clean state interface, then move state to
a hosted backend as its own module (module 8).**

Reasoning, both directions:

- The code hash does not need remote protection. The code is unrecoverable and
  unused, so overwriting its hash wins nothing.
- **Request timestamps do.** They are the actual gate, and locally they are a
  file an admin can edit.
- Signing local state is obfuscation, not cryptography, because the key must
  live locally too.
- The decisive factor: **the developer of this tool and its user are the same
  person.** Every local weakness will be known intimately, which makes local
  state much weaker here than for a normal user.
- Cost objections mostly dissolve. Hosted tiers are effectively free at this
  scale, and an outage does not cause lockout, it pauses the countdown while
  blocks stay enforced.

Building local first means no module is ever blocked on hosting decisions, and
the interface makes the later swap cheap.

---

## Revised module list

Ordered by build sequence. Numbers differ from v1.

1. **Rule Engine & Store** — rule model (pattern, tier, schedule), tier
   semantics, the tightening asymmetry, state persistence behind an interface
   that a remote backend can later implement.
2. **Trusted Time** — network time from multiple independent sources, countdown
   arithmetic, timezone-change policy. A dependency of module 4; build it early.
3. **Remote State Store** — implements the module 1 interface, and holds pending
   unlock timestamps with the seven-day rule evaluated server-side. **Moved up
   from position 8.** Local trusted time cannot be made forgery-proof against an
   attacker who can edit the binary, and that attacker is the author. A hosted
   store is the only thing that fixes it, so everything downstream should be
   built on top of it rather than on a countdown already known to be defeatable.
4. **Browser Enforcement** — extension, forced-install policy, policy-key
   guarding, window-following safe search, adult-list ingestion. Edge only.
5. **App Enforcement** — process polling and termination, unmanaged-browser
   termination, hosts and firewall backstop.
6. **Commitment Lock** — blind code capture, hashing, request-and-wait state
   machine, reset-on-change, window open and re-lock flow.
7. **Persistence Layer** — Windows service plus watchdog, mutual restart, Safe
   Boot registration, service recovery actions, install-directory ACLs.
8. **Custom Uninstaller** — replaces the default uninstall path, routed through
   the five-day uninstall wait rather than the code.
9. **Daily Task List** — add, edit, complete tasks per day. No timer or calendar
   coupling.
10. **Pomodoro Timer** — standalone work and break timer, logs each session. May
    reference a task for tracking. **No automatic effect on the blocker.**
11. **Calendar View** — local events only, shown alongside tasks. No external
    sync.
12. **Daily Dashboard** — read-only combined view for the day.
13. **Follow-Through Insight Log** — the scoreboard. See criteria below.

---

## Evaluation criteria

### Functional correctness

Each module matches its spec exactly. "Works" means matches spec, not mostly
does the thing.

- A blocked URL fails to load in Edge **within five seconds** of the rule
  applying, and again after reboot with zero manual steps. Chrome and Firefox are
  closed on launch.
- A scheduled rule becomes available at the window boundary and unavailable at
  its close, within one reconciliation cycle either side.
- A permanent rule has no in-app path to removal. Verified by inspection, not
  just by trying.

### Tamper resistance

Agreed numbers, not adjectives.

| Event | Required response |
| --- | --- |
| Main process killed via Task Manager | Detected within 2s, restarted within 5s |
| Watchdog killed | Same, by the main service |
| Hosts file or local config edited | Reverted within one reconciliation cycle (10s) |
| Browser extension policy key deleted | Reapplied within one reconciliation cycle |
| Unmanaged browser launched | Terminated within 2s |
| System clock changed | No effect on any countdown |
| System timezone changed | No effect on schedules for 24 hours |

Every one of these events is logged to the Insight Log as a tamper event.

### Reliability

All rules, pending requests, tasks, and calendar data survive reboot with zero
manual reconfiguration. No silent data loss on a crash mid-write. Last known
good state is always recoverable.

### Scope discipline

Pomodoro and blocker modules share zero state and zero code paths. No module
reaches into another's responsibility without an explicit, agreed integration
point. If pomodoro code starts touching blocker state, stop and flag it rather
than resolving it silently.

### Security of the commitment lock

The code is never stored or logged in plaintext anywhere, including source
control and log files. A failed attempt reveals nothing about how close it was:
constant-time comparison, uniform error, no partial feedback, no attempt-count
hints.

### Alignment with the real goal

The Insight Log must answer, from its own stored data, both of:

- Are planned tasks getting finished more often over time?
- Is reliance on the blocker trending down, measured by blocks triggered,
  unlock requests opened, requests abandoned before the seven days elapsed, and
  tamper events?

Presented as neutral numbers. No pass/fail framing, no streaks, no guilt
mechanics. If the product cannot answer both questions from stored data, it has
failed this criterion regardless of how polished everything else is.

---

## Working agreement

Unchanged from v1.

- Do not lock in major architectural or design decisions unilaterally: tech
  stack, service architecture, storage or backend choice, frameworks, how
  modules communicate. Flag these with two or three real options and tradeoffs,
  and wait for a decision.
- Small implementation calls do not need sign-off.
- Build roughly in module order. Flag it if a later module turns out to be a
  dependency for an earlier one.
- Keep each module's responsibility inside its own boundary.
