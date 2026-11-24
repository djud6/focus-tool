# Backend status

Where the backend stands after planning-brief-v3.md.

## Done, built and tested

| Area | State |
| --- | --- |
| Rules, tiers, change classifier | Done. Loosening waits until 06:00 tomorrow, then applies on its own |
| Breaks | Done. Fixed length, ends on its own, waits that grow with use, planned breaks free |
| Uninstall wait | Done. One day on the machine's own timer |
| Trusted time | Done. Tops up waits across shutdowns; no longer gates anything |
| Local API | Done, served on loopback; contract in `contracts/` |
| Tasks, pomodoro, calendar, Insight Log | Done. Blocked visits, breaks and service stops recorded |
| Browser enforcement | Done for Edge and Chrome; classifier and profile probe checked read-only on the laptop |
| Extension | Done: adult list, Reddit filter, block page redirect, YouTube taming, YouTube channel limits, per-browser check-in |
| Persistence, light | Done: one service, Windows recovery, every stop that is not a shutdown recorded |
| Install and uninstall | Done: `tools/install/`. Uninstall asks, then runs a day later |

Retired by brief v3: the remote store, the blind code, the watchdog and repair
executables, Safe Mode registration, and the hosts and firewall backstop.

## Still to verify on a real machine

Everything above is tested, and the read-only parts were checked on the laptop. What
has not yet been seen running for real, best done with the trial first
(`docs/trial-on-this-pc.md`), then an install:

1. A blocked site fails to load in Edge and Chrome within ten seconds, and lands on
   the block page rather than the browser's error page.
2. Removing the extension from one browser locks that browser only.
3. A break lifts blocks within ten seconds and they return when it ends.
4. As an installed service: killing it restarts it within seconds, and the kill shows
   in the Insight Log.
5. The uninstaller refuses on day one and works on day two.
