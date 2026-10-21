# Block-page integration

Claude's extension worker and build integration are merged on `codex/frontend`.
The older redirect-rule patch has been removed; do not apply it.

The worker reacts to main-frame `ERR_BLOCKED_BY_CLIENT` and
`ERR_BLOCKED_BY_ADMINISTRATOR` navigation errors. It matches the service's blocked
pattern, then opens `block-page.html?pattern=<pattern>&url=<visited-url>`. This
handles extension blocking and browser-policy blocking without adding broad host
permissions or web-accessible resources. Unmatched static-list blocks retain the
browser's error page. The actual interaction with installed browser policy still
needs the authorized trial workflow.

The page shows the visited URL locally as text. Only the service rule pattern is
sent to `POST /ext/blocked`; counts follow from `/ext/block-counts?pattern=`.
Permanent blocks say “never”. Offline counts remain unknown. There are no dismiss,
skip or countdown controls, and the recording POST is not retried automatically.

`npm --prefix extension run build` now includes all three page assets alongside
the worker, YouTube content script, Reddit script, and unchanged static rulesets.
The merged extension build, typecheck and all 69 extension tests pass.
