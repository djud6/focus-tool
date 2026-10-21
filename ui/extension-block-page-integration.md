# Block-page integration handoff

The frontend assets are ready in `extension/src/block-page.{html,css,ts}`.
`ui/extension-block-page.patch` makes the three changes in Claude-owned paths.
Apply it from the repository root after coordinating with current backend work:

```powershell
git apply --check ui/extension-block-page.patch
git apply ui/extension-block-page.patch
npm --prefix extension run build
npm --prefix extension run typecheck
npm --prefix extension test
```

The patch switches the worker to `buildBlockPageRules`, bundles the page script,
copies its HTML and CSS, and declares the page as a web-accessible resource.
Redirecting arbitrary user-configured blocked sites requires host access to those
sites, so the manifest adds `<all_urls>` host permission. No new browsing data is
collected. The block page and its destination contain only the exact pattern from
`/ext/plan`, never the visited address.

Main frames redirect to `block-page.html?pattern=<encoded-service-pattern>`.
Subframes retain their blocking action. Safe-search rules and the static adult
rulesets remain intact. `POST /ext/blocked` records one visit and returns the tier
and opening time. Counts are fetched afterwards from `/ext/block-counts?pattern=`.
There are no dismiss, skip or countdown controls. Offline counts stay unknown.
The POST is never retried automatically, avoiding double recording after a lost
response.

Validation completed: the patch applies cleanly and the patched extension builds
in an isolated fixture. All 62 extension tests pass, including redirect scoping,
pattern-only recording, offline behavior and permanent-tier wording. A browser
check of the bundled page confirms one recording request and no action controls.
No extension was installed and no real enforcement or browser policy was changed.

A live Enforce trial still belongs to the trial workflow. Edge/Chrome URLBlocklist
policy may take precedence over the redirect; this requires a trial observation,
then a backend policy decision. The test build does not settle that question.
