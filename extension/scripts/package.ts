/**
 * Zips dist/ into focus-tool-edge.zip, the file uploaded to Edge Add-ons.
 *
 *   npm run package
 *
 * Uses the tar that ships with Windows, because PowerShell 5.1's Compress-Archive
 * writes paths with backslashes, which the store and the browser do not read as
 * folders. Entries are listed explicitly so the manifest sits at the zip's root.
 */
import { execFileSync } from "node:child_process";
import { existsSync, readdirSync, rmSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const dist = join(root, "dist");
const zip = join(root, "focus-tool-edge.zip");

if (!existsSync(join(dist, "manifest.json"))) throw new Error("dist/ is not built. Run npm run build first.");

rmSync(zip, { force: true });
// The Windows tar specifically: a GNU tar earlier on PATH, such as Git's, cannot write zips.
const windowsTar = join(process.env.SystemRoot ?? String.raw`C:\Windows`, "System32", "tar.exe");
execFileSync(windowsTar, ["-a", "-c", "-f", zip, "-C", dist, ...readdirSync(dist)], { stdio: "inherit" });

console.log(`Wrote ${zip}`);
