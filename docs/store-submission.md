# Publishing the extension: Chrome Web Store and Edge Add-ons

Why: on a personal PC, Edge and Chrome only install and lock an extension that comes
from their own store. Once it is published in both, the service installs it itself
through `ExtensionInstallForcelist` while blocking is on. Users never see Developer
mode or **Load unpacked**, and the extension can't be removed while the app is installed.

The same zip goes to both stores. Each review takes a few days, and so does every
update after the first, including blocklist refreshes. Submit both at once.

## 1. Build the package

```powershell
cd extension
npm run package
```

Upload `extension/follow-through-store.zip`. It is `dist/` without the manifest `key`,
which both stores refuse. A tagged release also attaches it (`.github/workflows/release.yml`).

You also need:

| Asset | Size | Where |
| --- | --- | --- |
| Store icon | 128×128 | `extension/icons/icon-128.png` |
| Edge logo | 300×300 | `extension/icons/icon-300.png` |
| Screenshots, 1 to 5 | 1280×800 | Take them yourself: the block page, the Focus screen, Reddit with a hidden post |
| Chrome small promo tile | 440×280 | Make one: the icon and "Follow-Through" on the sage background `#5d8669` |
| Privacy policy URL | | `https://<your-user>.github.io/<repo>/privacy.html`, once the site is live |

## 2. Register

- **Chrome Web Store:** [developer dashboard](https://chrome.google.com/webstore/devconsole).
  One-time US$5 fee. Needs 2-step verification on the Google account. Register as an
  individual, and verify the contact email.
- **Edge Add-ons:** [Partner Center](https://partner.microsoft.com/dashboard/microsoftedge/public/login?ref=dd).
  Free. Register as an individual developer with a Microsoft account.

## 3. The listing (both stores)

| Field | Value |
| --- | --- |
| Name | Follow-Through Blocker (from the manifest) |
| Category | Productivity (Chrome: "Workflow & Planning" or "Tools") |
| Visibility | **Public**. The listing's user count is shown publicly, which is the point |
| Language | English |
| Website | The GitHub Pages site |
| Mature content | **No**. The package contains domain names to block, not content |

**Short description:** taken from the manifest.

**Description**

> Follow-Through Blocker is the browser half of Follow-Through, a free Windows app that turns a brain dump into a day plan and blocks the sites that pull you off it. Install the app from <site URL>; it adds this extension to Edge and Chrome for you.
>
> What it does, as set in the app:
>
> - Blocks the sites you schedule, or put on your focus list, and shows a calm page instead with the rule and when it lifts. No buttons, no guilt.
> - Tames YouTube inside a rule's window, when the rule asks: no recommendations, end screens, autoplay or endless Shorts, just the video you went for.
> - Turns on safe search while your schedule asks for it.
> - Always blocks a fixed list of adult websites, and hides Reddit posts and communities that Reddit itself marks as adult.
>
> Everything runs on your own computer. The extension talks only to the Follow-Through app on the same PC. It collects no data and sends nothing to the developer.

## 4. Privacy practices

**Single purpose**

> Enforces the blocking rules the user sets in the Follow-Through desktop app on the same computer: it blocks the websites the user has scheduled or put on their focus list, a fixed list of adult websites, and Reddit adult content, and shows a block page in their place.

**Permission justifications**

| Permission | Justification |
| --- | --- |
| declarativeNetRequest | Blocks requests to adult domains from the packaged rulesets, and to the sites the user's own schedule blocks right now. |
| storage | Stores one random installation id so the local Follow-Through app can tell this browser's extension is running. |
| alarms | Re-checks every 30 seconds which sites the user's schedule blocks, so a scheduled window opens and closes on time. |
| webNavigation | Notices when a navigation fails because a site is blocked, and shows the extension's block page instead of the browser's error page. |
| Host access: 127.0.0.1 | Reads the current block list from the Follow-Through app running on this same computer. Nothing is sent off the device. |
| Host access: duckduckgo.com | Adds DuckDuckGo's safe-search parameter while the user's schedule asks for safe search. |
| Content script: reddit.com | Hides Reddit posts and communities that Reddit itself marks as adult, using Reddit's own flags read in the page. |
| Content script: youtube.com | Hides recommendations, end screens and autoplay, and opens Shorts as ordinary videos, while the user's rule asks for YouTube to be tamed. |

**Remote code:** No. All code is in the package.

**Data usage (Chrome's checkboxes):** tick none. The extension does not collect or
transmit personal data, browsing history or website content. It talks only to the app
on 127.0.0.1. Then tick the three certifications (no selling, no unrelated use, no
creditworthiness use).

**Privacy policy URL:** the site's `privacy.html`.

## 5. Notes for the reviewer

Paste into Chrome's "test instructions" and Edge's "Notes for certification":

> This extension is the browser component of Follow-Through, a free Windows desktop app (<site URL>) that runs a local service on 127.0.0.1:47810. The app installs this extension through the ExtensionInstallForcelist policy.
>
> Without the app, the extension still works and can be tested:
> 1. Adult-site blocking: the ten static rulesets under rulesets/ are enabled at install. Any listed domain fails to load.
> 2. Reddit: visiting an adult-flagged community on reddit.com shows a "Blocked permanently" notice instead of the page.
>
> Requests to 127.0.0.1 fail quietly when the app is absent; the extension keeps its existing rules and does nothing else. It never sends data off the device. The rulesets contain only domain names to block.

## 6. After each store publishes: give the service the ids

1. Find the id:
   - Chrome: the 32-letter **Item ID** on the dashboard, also at the end of the listing URL.
   - Edge: the 32-letter string at the end of the listing URL,
     `microsoftedge.microsoft.com/addons/detail/follow-through-blocker/<id>`.
2. Set them in `src/FocusTool.Enforcement/Browser/ExtensionLiveness.cs`:

   ```csharp
   public static string? EdgeAddOnsId { get; } = "<edge id>";
   public static string? ChromeWebStoreId { get; } = "<chrome id>";
   ```

3. Run `dotnet test`, bump the app version, and cut a release (docs/launch.md). From that
   version on, turning blocking on installs the extension in that browser by itself, and
   the app's setup steps for that browser disappear.
4. Check it once on the test VM: turn blocking on, restart Edge, and see
   `edge://extensions` show Follow-Through Blocker as installed by your organization.
   Then uninstall the app and see it go.

## Updating the extension later

Bump `version` in `extension/manifest.json`, run `npm run package`, and upload the new
zip as a new package for the existing item in both stores. Installed copies update
themselves once the review passes.
