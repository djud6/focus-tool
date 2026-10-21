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

The Breaks screen uses authenticated `/api/breaks` endpoints, including planned
breaks and settings. The service decides when breaks start and end; UI countdowns
are informational. Loosening applies at 06:00 tomorrow, with the service's timer
minimum still enforced. LOCK shows pending changes, break settings and uninstall;
there is no commitment-code or edit-window control. The pomodoro stays independent.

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
running, run `npm run review` (Chrome installed) to inspect all tabs at desktop
and narrow widths and the bundled block page. `npm run review:reference` captures
the original design. Both write screenshots to ignored `review-artifacts/`.
Set `REVIEW_BROWSER_CHANNEL` to `msedge` to use Edge instead.
Install extension dependencies before reviewing the block-page bundle.

The completed extension integration is documented in `extension-block-page-integration.md`.
