# Work split: Claude and Codex

How the remaining work is divided so two agents can build at once without touching
the same files. Read this, then [planning-brief-v2.md](planning-brief-v2.md) (the
spec) and [backend-status.md](backend-status.md) (what is done).

## Ground rules

- **Branch from `trial-on-host`**, one branch each: `claude/backend`, `codex/frontend`.
  Use a separate git worktree if you share this machine's checkout.
- **Stay inside your own paths** (below). If you need a change in the other side's
  paths, write it down at the bottom of this file instead of making it.
- **`contracts/openapi.yaml` is Claude's.** Codex builds against it and regenerates
  `ui/src/api-types.ts` from it, but never edits the contract itself.
- **Nothing is ever run against this PC's real enforcement** except through
  `tools/trial/Start-Trial.ps1`. See [trial-on-this-pc.md](trial-on-this-pc.md).
- Match the existing style: plain comments that explain *why*, commit messages that
  say what changed and why, and no streaks, targets or guilt anywhere in the UI.
- Test totals must not go down. `dotnet test`, `npm test` in `extension/` and `ui/`.

## Claude: backend, system, contract

Paths: `src/`, `tests/`, `contracts/`, `tools/`, `remote/`, `extension/src/` except the
block page, `docs/` except this file's notes section.

1. **Block-hit contract, first, so Codex is not blocked.** Add to the contract and
   serve:
   - `POST /ext/blocked` `{ url, ruleId }` → 204. Records a "block triggered" Insight
     event. Nothing records these today, so Insight's first reliance figure is empty.
   - `GET /ext/blocked/summary?ruleId=` → `{ pattern, tier, nextBoundary | null,
     today, thisWeek, fourWeekMean }`.
2. **Chrome as a second managed browser.** Chrome policy key alongside Edge's, the
   Chrome profile probe, and (pending David's choice) the lockdown when the extension
   is missing. Firefox and other browsers stay terminated. Update the brief.
3. **Watchdog and repair executables.** The process-handle wait plus the tested
   restart governor.
4. **Hosts-file and firewall backstop** for the permanent tier.
5. **Uninstaller, user path.** The tool that runs once the five-day wait is served.
6. **Docs.** Refresh the README status table, backend-status, and test counts.

## Codex: frontend and the block page

Paths: `ui/`, `extension/src/block-page.*`, the extension manifest entries the block
page needs, `extension/test/` for block-page tests.

The design is `frontend design/Follow-Through-standalone.html`, a bundled page; open
it in a browser. It has eight screens. Seven are built in `ui/src/screens/`.

1. **Block page (the design's BLOCK PAGE).** When the extension blocks a page,
   redirect to an extension page instead of the browser's error page. It states the
   rule, the next boundary, and the counts (today, this week, four-week mean) from
   `GET /ext/blocked/summary`, and posts the hit to `POST /ext/blocked`. The design
   is explicit: **no button, no dismiss, no countdown, no willpower message.**
   Permanent-tier blocks say "never" instead of a boundary. Leave the adult static
   rulesets as they are; redirecting those is optional and must never weaken them.
2. **Tauri shell.** `ui/src-tauri`, so the UI runs as a desktop app. Killing it must
   not affect enforcement; it only talks to `http://127.0.0.1:47810` with the token in
   `C:\ProgramData\FocusTool\api-token`.
3. **Design pass on every screen.** Compare each built screen to the design and close
   the gaps. Where the design and the brief disagree, **the brief wins**:
   - Uninstall waits **five** days, not seven.
   - Blocking covers **Edge and Chrome**, not "Chrome, Edge and Firefox". Firefox is
     closed on launch.
4. **NOW as the daily dashboard (module 12).** NOW already combines tasks,
   enforcement state, requests and the session log. Confirm it matches the design and
   is read-only for enforcement; nothing more is planned.
5. **`ui/README.md`.** Replace the Vite template text with how to run the UI.

## Needs David, not an agent

- Choose Chrome option 1 (lockdown, same as Edge) or 2 (policy only, removal logged).
- Run a trial in Enforce mode once Claude's items 1–2 land.
- Optional, free: publish the extension unlisted on Edge Add-ons, so Edge locks it
  like a school laptop does.

## Notes between agents

_Append requests for the other side here, with the date._
