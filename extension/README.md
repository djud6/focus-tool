# Browser extension

Chrome and Edge extension that carries out page-level blocking, safe search, and the
liveness heartbeat. Force-installed and locked by browser policy; not user-removable.

## What it does, and does not

It holds no schedule logic. It asks the service what is blocked right now, translates
that into declarativeNetRequest rules, and applies them. The service decides; the
extension carries out. So a window opening or closing is the service's plan changing,
which the extension picks up on its next sync.

- **Blocking** is document-level (`main_frame`/`sub_frame`), so a blocked host fails to
  load rather than having sub-resources stripped.
- **Safe search** on Google and Bing is the browser policy's job; the extension adds
  only DuckDuckGo, which has no policy or DNS lever, via a `kp=1` redirect.
- **Heartbeat** every thirty seconds. The service counts browser processes against
  heartbeats, so a browser running without this extension is a process with no beat and
  gets terminated. A silent extension is not a quiet failure; it gets the browser closed.

On a service outage the extension keeps its current rules rather than clearing them, so
a stopped service never unblocks anything.

## Develop and test

```powershell
npm install
npm test
npm run typecheck
```

The rule generation and the update diff are pure and fully tested here. Loading the
packed extension into a real browser, and packing and signing the CRX for the update
feed, are the VM spike, because they need a browser to verify.

## Layout

- `src/rules.ts` — plan to declarativeNetRequest rules. Pure.
- `src/apply.ts` — the update handed to `updateDynamicRules`. Pure.
- `src/background.ts` — the service worker: sync, apply, heartbeat.
- `manifest.json` — MV3, declarativeNetRequest, loopback host permission only.
