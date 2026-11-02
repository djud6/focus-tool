# Launch checklist

What stands between this repo and a stranger installing Follow-Through, in order. The
code side is done on `launch/prep`; everything below needs a person, an account, or a
decision.

Done in code:

- **Store install.** Once the store ids are set in `ExtensionIdentity`, the service adds
  the extension to each browser's `ExtensionInstallForcelist` while blocking is on, and
  keeps any entries other software put there. Uninstalling the app takes it off again.
  Onboarding and Focus › Browsers drop the Developer-mode steps for that browser.
- **Store package.** `cd extension; npm run package` writes `follow-through-store.zip`.
- **Release pipeline.** Pushing a tag `v*` runs every test suite, builds the installer and
  the store zip, signs them if signing is configured, and drafts a GitHub release.
- **Website.** `site/` has a landing page and the privacy policy the stores require.
  `.github/workflows/pages.yml` publishes it from `main`, and refuses while a `TODO-`
  placeholder is left in it.

## 1. Merge and decide on visibility

1. Review `launch/prep` and merge it into `main` (`main` is a straight ancestor, so it
   fast-forwards), then push.
2. **Make the repository public**, or pay for GitHub Pro. On a free plan, Pages and
   release downloads don't work for a private repository. Public also lets employers read
   the code. Before flipping it, check that nothing secret is in the history:
   `git log --all -p | Select-String -Pattern "gsk_|sk-ant-|api-token|password"`.

## 2. See it work on a clean machine (about a week)

On the Hyper-V VM, not this laptop. Build the installer (`cd ui; npm run installer`), run it,
and check what `docs/backend-status.md` lists as never seen for real:

1. A blocked site fails to load in Edge and Chrome within ten seconds, on the block page.
2. A break lifts blocks within ten seconds, and they come back when it ends.
3. Killing the service restarts it within seconds, and the kill shows in Insights.
4. Uninstalling from Windows Settings › Apps removes the service, the browser policy and,
   once published, the extension.

Then install it on your own laptop and live with it for a week. Every rough edge you hit,
a stranger hits on day one, without your patience.

## 3. Publish the extension (start early: reviews take days)

Follow `docs/store-submission.md`. You need the privacy-policy URL, so do step 4 first or
alongside. Chrome charges a one-time US$5; Edge is free. When each store publishes, set its
id in `ExtensionIdentity` and cut a new release.

## 4. Put the website up

1. Replace `TODO-CONTACT` in `site/privacy.html` with a contact email. A dedicated
   address is better than your personal one, since it becomes public.
2. Save a screenshot of the Today screen, about 1600 px wide, as `site/today.png`, and
   delete the `TODO-SCREENSHOT` comment in `site/index.html`.
3. On GitHub: Settings › Pages › Source: **GitHub Actions**. Push to `main` and the
   Website workflow publishes it at `https://<user>.github.io/<repo>/`.

## 5. Sign the installer

An unsigned installer that adds a SYSTEM service and changes browser policy is what
SmartScreen and antivirus are built to stop. Signing turns "Windows protected your PC"
into a normal install prompt.

The cheapest route for an individual is **Azure Trusted Signing**, a small monthly fee,
with identity verification that takes a few days. Check that individuals in your country
are eligible. Once the certificate profile exists, add these repository secrets and the
release workflow starts signing:
`AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET`, `AZURE_SIGNING_ENDPOINT`,
`AZURE_SIGNING_ACCOUNT`, `AZURE_CERTIFICATE_PROFILE`.

The workflow signs the installer. The app and service executables inside it are not
signed yet; if antivirus still flags the service once the installer is signed, signing
those inside `ui/scripts/bundle-parts.mjs` is the next step.

If signing has to wait, launch unsigned to a small group you can talk to, and tell them
to choose "More info › Run anyway". Don't post publicly unsigned.

## 6. Release

1. Set the version in `ui/src-tauri/tauri.conf.json` (the workflow refuses a tag that
   doesn't match it).
2. `git tag v0.1.0; git push origin v0.1.0`
3. Open the draft release on GitHub, read it, and **Publish**. The site's download button
   points at `releases/latest/download/Follow-Through-setup.exe`.

## 7. Get the first users

Aim for 10 to 20 people who use it daily, not a spike.

1. Hand it to five people you know who say they procrastinate. Watch one of them install
   it, without helping. Fix what they trip on.
2. Then post where people already look for this: r/productivity, r/GetStudying, a
   university or bootcamp Discord, and r/ADHD on its self-promotion days (read each
   subreddit's rules first). Lead with the problem and a 30-second screen recording,
   not the feature list.
3. Ask every user one question after a week: "What would make you stop using it?"

What to show an employer: the public store user counts, the release download counts,
a few quotes from users, and this repository.
