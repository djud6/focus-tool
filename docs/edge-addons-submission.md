# Publishing the extension on Edge Add-ons

Why this exists: Edge only force-installs, and locks, an extension from outside its own
store on a PC joined to a domain or Entra ID. This laptop is neither, so the extension
is published **hidden** on Edge Add-ons, which is free, and force-installed from there.
Hidden means it never appears in search; only the direct link reaches it.

Expect up to seven business days for certification, for the first submission and for
every update after it, including blocklist refreshes.

## 1. Build the package

```powershell
cd extension
npm run package
```

Upload `extension/focus-tool-edge.zip`. The logo is `extension/icons/icon-300.png`.

## 2. Register (free)

Go to [Partner Center for Edge](https://partner.microsoft.com/dashboard/microsoftedge/public/login?ref=dd),
sign in with a Microsoft account, and register as an **individual** developer. No fee.

## 3. Create the extension

**Create new extension**, then drag in the zip.

### Availability

| Field | Value |
| --- | --- |
| Visibility | **Hidden** |
| Markets | Leave all markets selected |

### Properties

| Field | Value |
| --- | --- |
| Category | Productivity |
| Website | Leave empty |
| Support contact | Your email |
| Mature content | Leave **unchecked**. The package contains domain names to block, not content |

### Privacy

**Single purpose description**

> Enforces blocking rules set in the Focus Tool desktop app on this computer: it blocks a fixed list of adult websites, hides adult content on Reddit, and blocks the sites the user has scheduled to be unavailable.

**Permission justifications**

| Permission | Justification |
| --- | --- |
| declarativeNetRequest | Blocks requests to adult domains from the packaged rulesets, and to the sites the user's own schedule blocks right now. |
| storage | Stores one random installation id so the local Focus Tool app can tell this browser's extension is running. |
| alarms | Re-checks every 30 seconds which sites the user's schedule blocks, so a scheduled window opens and closes on time. |
| Host access: 127.0.0.1 | Reads the current block list from the Focus Tool app running on this same computer. Nothing is sent off the device. |
| Host access: duckduckgo.com | Adds DuckDuckGo's safe-search parameter while the user's schedule asks for safe search. |
| Content script: reddit.com | Hides Reddit posts and communities that Reddit itself marks as adult. Reddit's own flags are read in the page; nothing is collected or sent anywhere. |

**Remote code:** No, I am not using remote code.

**Data usage:** select no data types. The extension collects no user data. It talks only
to the Focus Tool app on the same computer, and the only thing it sends is a random id
it generated itself.

**Privacy policy URL:** not required, because no personal information is accessed,
transmitted or collected. If Partner Center insists, say so in the certification notes.

### Store listing (English)

**Description** (over the 250-character minimum)

> Focus Tool Enforcement is the browser half of Focus Tool, a personal Windows app for finishing planned work. It is meant to be installed by the Focus Tool app, not on its own.
>
> What it does:
>
> - Blocks a permanent list of adult websites. The list is packaged with the extension and does not change at runtime.
> - Hides adult content on Reddit, using Reddit's own adult flags on communities, posts and profiles.
> - Blocks the websites the user has scheduled to be unavailable, such as entertainment sites outside an evening window, as set in the Focus Tool app.
> - Turns on DuckDuckGo safe search while the user's schedule asks for it.
>
> Everything runs on the user's own computer. The extension collects no data and sends nothing off the device.

**Short description:** taken from the manifest.

**Search terms:** leave empty. It is hidden anyway.

## 4. Certification notes

Paste into **Notes for certification**:

> This extension is the browser component of a personal self-control app, Focus Tool, which runs as a local Windows service on 127.0.0.1:47810 and is not distributed publicly. It will be force-installed by that app through Edge's ExtensionSettings policy on the author's own PC.
>
> Without the local service present, the extension still works and can be tested:
> 1. Adult-site blocking: the ten static rulesets under rulesets/ are enabled at install. Any listed domain fails to load.
> 2. Reddit: visiting an adult-flagged community on reddit.com shows a "Blocked permanently" notice instead of the page.
>
> The requests to 127.0.0.1 fail quietly when the service is absent; the extension keeps its existing rules and does nothing else. It never sends data off the device. The rulesets contain only domain names to block.

## 5. After it is published

1. Open the extension's listing from Partner Center. The id is the 32-letter string at
   the end of its URL, such as `…/addons/detail/focus-tool-enforcement/abcdefghijklmnopabcdefghijklmnop`.
2. Give it to the service, in `C:\ProgramData\FocusTool\remote.json` or an environment
   variable:

   ```json
   { "FocusTool": { "Extension": { "EdgeAddOnsId": "abcdefghijklmnopabcdefghijklmnop" } } }
   ```

   A malformed id stops the service at startup rather than silently installing nothing.

## Updating it later

Bump `version` in `extension/manifest.json`, run `npm run package`, and upload the new
zip under **Packages** for the existing extension. Edge updates installed copies
automatically once certification passes.
