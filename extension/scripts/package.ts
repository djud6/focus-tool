/**
 * Zips the built extension into follow-through-store.zip, the one file uploaded to
 * both the Chrome Web Store and Edge Add-ons.
 *
 *   npm run package
 *
 * The upload is dist/ without the manifest's "key". Both stores refuse a manifest
 * that carries one and assign their own id instead, which the service is told about
 * in ExtensionIdentity. dist/ itself keeps the key, so a folder-loaded copy still has
 * the id the service has always known.
 *
 * Uses the tar that ships with Windows, because PowerShell 5.1's Compress-Archive
 * writes paths with backslashes, which the stores and the browser do not read as
 * folders. Entries are listed explicitly so the manifest sits at the zip's root.
 */
import { execFileSync } from "node:child_process";
import { cpSync, existsSync, readFileSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const dist = join(root, "dist");
const staging = join(root, "store-package");
const zip = join(root, "follow-through-store.zip");

if (!existsSync(join(dist, "manifest.json"))) throw new Error("dist/ is not built. Run npm run build first.");

rmSync(staging, { recursive: true, force: true });
rmSync(zip, { force: true });
cpSync(dist, staging, { recursive: true });

const manifest = JSON.parse(readFileSync(join(staging, "manifest.json"), "utf8"));
delete manifest.key;
writeFileSync(join(staging, "manifest.json"), JSON.stringify(manifest, null, 2) + "\n");

// The Windows tar specifically: a GNU tar earlier on PATH, such as Git's, cannot write zips.
const windowsTar = join(process.env.SystemRoot ?? String.raw`C:\Windows`, "System32", "tar.exe");
execFileSync(windowsTar, ["-a", "-c", "-f", zip, "-C", staging, ...readdirSync(staging)], { stdio: "inherit" });
rmSync(staging, { recursive: true, force: true });

console.log(`Wrote ${zip} (version ${manifest.version}, no key).`);
