# Follow-Through desktop UI

Run `npm install`, then `npm run dev` in this directory. Vite listens on
http://localhost:5174. Start the local service separately with
`powershell -ExecutionPolicy Bypass -File tools/trial/Start-Trial.ps1` from the
repository root (DryRun by default). Use the trial workflow for real enforcement.
The dev proxy reads the bearer token from `C:\ProgramData\FocusTool\api-token`;
credentials stay outside the browser.

`npm run build` checks TypeScript and builds the web assets. `npm run lint`
checks the source. `npm test` runs UI tests.

For the desktop shell, install Rust and the Windows Tauri build prerequisites,
then run `npm run desktop` or `npm run desktop:build`. The Rust bridge sends
requests only to the local service and reads its token itself. Closing the UI
has no effect on enforcement.

The design is the launch redesign in `frontend design/new design/` (two prototypes
and `follow-through-design-spec.md`). Four places plus Settings: **Today** (one
"What now?" action, the timeline with free time, tasks, one suggestion at a time,
replan, end-of-day review), **Plan** (brain dump, review estimates, editable
timeline; week, timetable PDF import, deadlines), **Focus** (block packs, focus
list, rules in plain language, breaks, pending changes, browsers) and **Insights**.
Ctrl+K opens the command palette, Ctrl+Shift+Space captures a thought, Ctrl+1 to
Ctrl+5 switch places. First run shows a four-step welcome. Theme and other
window-only preferences live in localStorage (`src/prefs.ts`); everything that
affects blocking goes through the service, which alone decides what is looser.

AI reading of brain dumps and PDFs is set up in Settings (Groq free tier or
Claude); see `../docs/step2-ai-intake.md`. Without a key, each line becomes a task.

`npm run test:integration` builds an isolated .NET test host and runs the browser
against the production breaks endpoints with temporary SQLite data. It tests
requesting, warning, early ending, automatic expiry, wait cancellation, planned
booking/cancellation, immediate tightening and delayed loosening. It uses ports
47811 and 5175 and a controllable test clock. It registers no Windows enforcer,
service, registry adapter or real rule store, and stops its own processes after
the check. Other screen responses are fixtures; this is not an Enforce trial.
Chrome and the .NET 10 SDK are required. `REVIEW_BROWSER_CHANNEL=msedge` selects Edge.

Rust/cargo and the Visual C++ desktop workload are now installed on this PC.
The desktop scripts find Rustup's usual cargo directory without changing global
PATH. `npm run desktop:build -- --debug` produces
`src-tauri/target/debug/follow-through.exe`; the normal desktop build uses release
mode. Bundling an installer is currently disabled. Rust dependencies are pinned
in `src-tauri/Cargo.lock`.

The app icons come from `public/favicon.svg`. Regenerate them with
`npm run tauri -- icon public/favicon.svg --output src-tauri/icons`; only the two
Windows app icons are tracked.

After backend contract changes, run `npm run api:generate` to regenerate
`src/api-types.ts` from `../contracts/openapi.yaml`.

Browser review uses fixture data and never calls the real service. With Vite
running, `npm run review` walks every screen; `node scripts/review-ui.mjs dark focus`
and `... light onboard` cover dark mode, a running focus block and first run.
`npm run review:reference` captures the original pre-redesign design. Both write
screenshots to ignored `review-artifacts/`. Set `REVIEW_BROWSER_CHANNEL=msedge` to use Edge.
Install extension dependencies before reviewing the block-page bundle.

The completed extension integration is documented in `extension-block-page-integration.md`.
