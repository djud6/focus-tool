# Follow-Through desktop UI

Run `npm install`, then `npm run dev` in this directory. Vite listens on
http://localhost:5174. Start the local service separately with
`dotnet run --project src/FocusTool.Service` from the repository root.
The dev proxy reads the bearer token from `C:\ProgramData\FocusTool\api-token`;
credentials stay outside the browser.

`npm run build` checks TypeScript and builds the web assets. `npm run lint`
checks the source. `npm test` runs UI tests.

For the desktop shell, install Rust and the Windows Tauri build prerequisites,
then run `npm run desktop` or `npm run desktop:build`. The Rust bridge sends
requests only to the local service and reads its token itself. Closing the UI
has no effect on enforcement.

The Breaks screen uses the new `/breaks` contract, including planned breaks and
settings. Until the backend implements those endpoints it shows an unavailable
message. Countdown displays are informational; the service decides when a break
starts and ends. The pomodoro timer remains independent.

After backend contract changes, run `npm run api:generate` to regenerate
`src/api-types.ts` from `../contracts/openapi.yaml`.
