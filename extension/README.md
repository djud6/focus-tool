# Browser extension

Edge and Chrome extension, published as **Follow-Through Blocker**, that carries out
blocking, safe search, and the check-in.

On a PC that is not joined to a domain or Entra ID, a browser only installs and locks
an extension from its own store. So once it is published (see
[docs/store-submission.md](../docs/store-submission.md)) and its ids are set in
`ExtensionIdentity`, the service force-installs it through policy. Until then it is
loaded from `C:\Program Files\Follow-Through\extension` with **Load unpacked**, and
removing it is made pointless instead.

`npm run package` writes `follow-through-store.zip`, the upload for both stores: the
built extension without the manifest `key`, which the stores refuse. The rest of this
page describes the folder-loaded copy.

While the extension is missing, the service switches Edge's
policy so every site is blocked except the extensions page. The manifest's `key` pins
the extension id, `nhiblgakephenlijdmcmlnmibaeifiig`, which is what the service looks
for in Edge's profile settings.

## What it does

**Permanent adult blocklist.** About 494,000 domains, shipped inside the extension as
static rulesets. Static rules cannot be removed at runtime and do not depend on the
service, so the block holds when the service is stopped, killed, or has not started.
Every resource type is blocked, not only page loads, so embedded adult images and
video on other sites are blocked too. See [blocklist](#the-adult-blocklist).

**Reddit adult content, never available.** A content script on every Reddit host:

- A subreddit, post or profile Reddit flags as adult is replaced with a block notice.
  The page stays hidden until it is cleared, so nothing flashes first.
- A private, quarantined or banned community, which Reddit will not vouch for, is
  blocked.
- In feeds, search and infinite scroll, each post is hidden until Reddit's own data
  clears it, one request per hundred posts. A post Reddit leaves out of its answer
  stays hidden.
- If Reddit refuses the check altogether, which it does to traffic it takes to be
  automated, the page's own adult markers decide instead. That fallback is weaker;
  it exists so a refusal does not block every page on Reddit.

This applies inside a scheduled Reddit window too: the window lets Reddit load, and
the filter still runs.

**Schedules and blocked sites.** It asks the service what is blocked right now,
translates that into dynamic rules, and applies them. It holds no schedule logic; the
service decides. On a service outage it keeps its current rules rather than clearing
them, so a stopped service never unblocks anything.

**Safe search.** Google and Bing are the browser policy's job; the extension adds only
DuckDuckGo, which has no policy or DNS lever, via a `kp=1` redirect.

**Check-in** every ten seconds, plus an uninstall address that tells the service the
moment the extension is removed. See the lockdown above.

## The adult blocklist

`blocklist/adult-domains.txt` is committed and is what gets built. It comes from two
maintained lists, merged:

| Source | Why |
| --- | --- |
| [oisd nsfw](https://oisd.nl) | Large, updated daily, curated against false positives |
| [HaGeZi NSFW](https://github.com/hagezi/dns-blocklists) | Independent second source |

Plus `blocklist/always.txt`: X / Twitter by decision, and redgifs.

Refreshing it:

```powershell
npm run blocklist:update   # downloads, merges, writes adult-domains.txt and meta.json
npm run build              # then rebuild, bump the manifest version, and reinstall
```

Rules the update follows:

- **It only grows.** Committed domains stay; upstream only adds. A list shrinking,
  vanishing or being tampered with never unblocks anything.
- **Public suffixes are dropped.** A listed suffix such as a website builder's shared
  domain would block every site under it. The update checks against the Public Suffix
  List and removes those, keeping the specific bad sites beneath them.
- **A short download fails the run.** Each source has a minimum entry count, so an
  error page cannot pass for a list.
- **False positives** go in `blocklist/exclusions.txt`, with a reason. It is a file in
  the repository on purpose: removing a block means a commit and a reinstall, never a
  setting in the running product.

## Develop and test

```powershell
npm install
npm test
npm run typecheck
npm run build        # writes the loadable extension to dist/
```

Everything is tested without a browser: rule generation, blocklist parsing and packing,
Reddit URL and flag handling, and the Reddit filter end to end against a simulated page.

**Not yet verified in a real browser.** Reddit refuses requests from this development
machine, so neither its live JSON nor its live markup could be checked here. Loading
`dist/` into Edge, confirming the rulesets enable and that Reddit's current
pages are filtered, is part of the VM work.

## Layout

- `src/rules.ts`: plan to dynamic rules. Pure.
- `src/apply.ts`: the update handed to `updateDynamicRules`. Pure.
- `src/background.ts`: the service worker: sync, apply, heartbeat.
- `src/blocklist.ts`: parsing, suffix removal, packing into static rulesets. Pure.
- `src/reddit.ts`: Reddit URLs, flags and markers. Pure.
- `src/reddit-filter.ts`: the Reddit filter wired to a page, testable with any window.
- `src/reddit-content.ts`: content script entry.
- `scripts/update-blocklist.ts`, `scripts/build.ts`: list refresh and build.
- `blocklist/`: the committed list, its sources, always-blocked and exclusions.
