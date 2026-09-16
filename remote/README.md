# Remote state store

A Cloudflare Worker that holds pending unlock requests and measures their
seven-day wait on Cloudflare's clock.

## Why this exists

A countdown stored on the laptop can be edited by the laptop's administrator, and
this tool's administrator is also its author. A server will not accept a rewrite
of the past. So the wait is measured here, from a creation time that nothing on
the laptop can change.

- **Server time is the only clock.** No timestamp a client sends is believed.
- **There is no update path.** A creation time cannot be edited by any route. A
  different proposal replaces the request and restarts it, which only ever costs
  the requester time.
- **Only a fingerprint is stored.** This server cannot tell what is blocked.
- **History is append-only and off the machine.**

The honest ceiling: the local service could be patched to stop asking. That
leaves evidence, because this history would show no completed request behind the
change.

## Develop and test

No Cloudflare account is needed for either. Both run a real local runtime and a
real local database.

```powershell
npm install
npm test
npm run typecheck
```

## Deploy

**Already deployed** to `https://focus-tool-remote.focus-tool-remote.workers.dev`,
with its D1 database created and migrated. The steps below are for redeploying or
setting up again from scratch. All of them need `wrangler login` first.

```powershell
npx wrangler d1 create focus-tool-remote
```

Copy the `database_id` it prints into `wrangler.jsonc`. It is not a secret.

```powershell
npx wrangler d1 migrations apply focus-tool-remote --remote
npm run deploy
```

Deploying before the secret exists is safe. With no secret the Worker refuses
every request with 503, so there is no moment where it is open.

### Setting the secret

Two traps here, both hit for real while deploying this. Avoid both.

1. **Do not use the static `RandomNumberGenerator.GetBytes(48)`.** It does not
   exist in Windows PowerShell 5.1. It fails, the variable ends up empty, and an
   empty secret gets uploaded. The Worker treats empty as unconfigured and fails
   closed, so nothing opens, but nothing works either.
2. **Do not pipe the secret into `wrangler secret put`.** PowerShell appends a
   line break when piping to a program, the stored secret silently gains it, and
   every correct request is then refused with 401.

This works in Windows PowerShell 5.1 and PowerShell 7. It generates the secret,
checks it, writes the local service configuration, and uploads the exact value
through a temporary file that is always deleted:

```powershell
$bytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes); $rng.Dispose()
$secret = [Convert]::ToBase64String($bytes)
if ($secret.Length -ne 64) { throw "Secret generation failed." }

$config = @{ FocusTool = @{ Remote = @{
    BaseUrl = "https://focus-tool-remote.focus-tool-remote.workers.dev"
    Secret  = $secret } } } | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText("C:\ProgramData\FocusTool\remote.json", $config)

$tmp = Join-Path $env:TEMP ("ft-secret-" + [guid]::NewGuid().ToString("N") + ".json")
[IO.File]::WriteAllText($tmp, (@{ API_SECRET = $secret } | ConvertTo-Json -Compress))
try { npx wrangler secret bulk $tmp } finally { Remove-Item -Force $tmp }
```

## Connecting the local service

See "Measuring waits remotely" in the top-level README. In short, set
`FocusTool__Remote__BaseUrl` and `FocusTool__Remote__Secret` on the service.
The service only ever asks the server questions. It never tells it how long
anything has taken, and it treats every failure as "not served".

## Layout

`src/index.ts` holds only the default export. The Workers runtime treats every
named export of the entry module as a possible entry point and refuses to start
otherwise, which a test now guards. The logic is in `src/store.ts`.

## Routes

Every route needs `Authorization: Bearer <API_SECRET>`.

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/v1/time` | Server time. Doubles as an authenticated time source |
| GET | `/v1/devices/{id}/request` | The pending request, with elapsed time computed on the server |
| PUT | `/v1/devices/{id}/request` | Open, keep, or replace a request. Body: `{ "fingerprint": "<64 hex>" }` |
| DELETE | `/v1/devices/{id}/request?reason=abandoned` | Abandon. Always allowed |
| DELETE | `/v1/devices/{id}/request?reason=consumed` | Spend a served request. Refused until the wait is over |
| GET | `/v1/devices/{id}/history` | Append-only record of every step |
