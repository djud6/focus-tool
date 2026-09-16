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

Needs `wrangler login` first.

```powershell
npx wrangler d1 create focus-tool-remote
```

Copy the `database_id` it prints into `wrangler.jsonc`, replacing the placeholder.

```powershell
npx wrangler d1 migrations apply focus-tool-remote --remote
npx wrangler secret put API_SECRET
npm run deploy
```

For the secret, use a long random value, and put the same value into the local
service's configuration. Generate one with a cryptographic random source, not
`Get-Random`, which is predictable:

```powershell
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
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
