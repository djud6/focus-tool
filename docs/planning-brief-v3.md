# Focus & Follow-Through Tool — Planning Brief v3

Amends [planning-brief-v2.md](planning-brief-v2.md). Everything in v2 still holds
except the sections replaced here. Decided in conversation on 20 October 2026.

---

## Why v3

v2 made every way out cost the same: a week. That punished a legitimate rule change
as hard as an impulse, and left no valve for a real need to rest. A lock with no valve
does not prevent the bad day; it turns a one-evening break into an uninstall.

What actually goes wrong is narrower than "taking breaks." **An intended hour turns
into the whole evening on YouTube.** Starting a break is not the problem; ending it
is. In the library, breaks end on their own. The tool should do what the library does.

---

## The one rule, restated **[decided]**

**Tightening is instant. Loosening takes effect the next morning.**

It covers every setting, not only rules: blocks, windows, tiers, break length,
escalation waits, and YouTube taming.

"The next morning" means 06:00 on tomorrow's date, so a request at 05:50 lands
tomorrow rather than in ten minutes. At least six hours must also pass on the
machine's own timer, the least that rule can give, so moving the clock forward to
tomorrow morning does not finish it.
Changing a pending loosening restarts it from the change.

Replaces the seven-day wait throughout v2.

---

## Breaks **[decided]**

A break lifts every scheduled and blocked rule for a fixed time, then puts them back.

- **Default length 30 minutes.** The length is a setting under the one rule: shorter
  at once, longer the next morning. When starting a break you may pick a shorter one,
  never a longer one.
- **It ends on time.** A five-minute warning, then the rules return, mid-video if need
  be. This is the main feature.
- **Extending a break is a new break**, and pays the next wait.
- **It never touches the permanent tier.**
- **A short reason is typed** when asking. It is stored beside whether the planned
  task got finished afterwards.

### The wait before a break starts

Set by how many unplanned breaks were taken in the last seven days, rolling, so each
break drops off the count seven days after it was taken.

| Breaks already taken | Wait |
| --- | --- |
| 0 | None |
| 1 | 10 minutes |
| 2 | 30 minutes |
| 3 | 40 minutes |
| 4 | 1 hour |
| 5 to 7 | 2 hours |
| 8 or more | Tomorrow |

The waits are customisable under the one rule: steeper at once, gentler the next
morning. A wait can be cancelled. Nothing else happens during it.

### Planned breaks are free

A break booked for a later day, up to and including a whole day off, is a loosening
that has already waited until the next morning. It costs nothing and does not count
toward the table. The failure pattern is the impulse mid-task, not planned rest.

### The two kinds of rest

- **Natural end-of-day rest** is a scheduled window. Free, and already built.
- **Running out of energy mid-task** is what breaks are for. The break screen says,
  once and plainly, that time away from the screen counts too. No more than that.

Breaks are not pomodoro breaks. The timer still shares no state with the blocker.

---

## YouTube taming **[decided]**

An optional setting on a rule: in that rule's window, the extension hides
recommendations, end screens and Shorts, and turns off autoplay. **Off by default**,
because a window is time chosen not to work. Turning it on is instant; turning it off
waits until the next morning. Not applied during breaks, whose fixed end already caps
the drift.

---

## Uninstall **[decided]**

**One day**, on the machine's own timer, cancellable. Once served it stays available
for 24 hours, then lapses. Replaces five days.

No outside key holder. Rejected by decision.

---

## No remote server **[decided]**

Waits of minutes to a day run on the machine's own timer, which the clock cannot
shorten. The remote state store is retired: the deployed Worker is switched off and
the service uses the local unlock authority only. An administrator can edit the local
database; that is slow, deliberate and visible, which is all v2's tamper model
promised.

Network time stops gating anything. It may still be recorded for the Insight Log.

---

## Chrome **[decided]**

Chrome is managed like Edge: browser policy, the extension loaded from a folder, and
the lockdown when the extension is missing. Firefox and other browsers are still
closed on launch. Replaces "Edge only" in v2's browser scope.

---

## Insight Log

Reliance is now measured by: blocks triggered, breaks taken, breaks cancelled during
the wait, breaks extended, loosening requests, and tamper events. Breaks are shown
with their reasons and whether the task after them got finished. Neutral numbers, as
before.

---

## The blind code **[decided]**

**Dropped.** It existed to stop casual edits during a seven-day wait, and it had two
side effects that work against v3: a machine with no code set loosened instantly, and
a served wait opened a window in which anything could be loosened at once. Now every
loosening waits until the next morning, always. Setting rules up is unaffected,
because adding rules is a tightening.

## Hardening **[decided]**

**Light.** One Windows service that Windows restarts if it stops, with every stop
that was not a clean shutdown recorded to the Insight Log, and the one-day uninstall.
No second watchdog service, no Safe Mode registration, no repair task, and no hosts
file or firewall backstop: with breaks as the valve and a one-day uninstall, the cost
of getting around the tool needs to be deliberate and visible, not heroic. The adult
list keeps three independent layers without the hosts file: the extension, the
browser's own blocklist, and the family DNS resolver.

Stopping the service does not unblock anything by itself. The browser policy stays in
the registry and the extension keeps its last rules; only schedules stop moving.

## Later

- **Earned trust.** If breaks stay rare and completion holds for a month, the tool
  suggests loosening a rule; if breaks spike, the waits are already growing.
