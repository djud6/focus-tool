/**
 * Builds the loadable extension into dist/.
 *
 *   npm run build
 *
 * Bundles the service worker and the Reddit content script, packs the committed
 * adult blocklist into static rulesets, and writes the manifest with those
 * rulesets registered. The blocklist is not downloaded here; the build only
 * packs what is committed, so a build is reproducible and never depends on an
 * upstream list being reachable. Refreshing the list is its own step:
 * npm run blocklist:update.
 *
 * The browsers' limits are checked here rather than discovered at install, where
 * an over-limit ruleset is silently not enabled.
 */
import { build } from "esbuild";
import { copyFileSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { parseList, toRulesets } from "../src/blocklist.ts";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const dist = join(root, "dist");

// Guaranteed to every extension regardless of what others installed.
const MAX_ENABLED_STATIC_RULESETS = 50;
const GUARANTEED_STATIC_RULES = 30_000;

rmSync(dist, { recursive: true, force: true });
mkdirSync(join(dist, "rulesets"), { recursive: true });

// The block page, when its files are present. Built and copied only if they exist,
// so the extension still builds while the page is being written.
const blockPage = existsSync(join(root, "src/block-page.ts"));

await build({
  entryPoints: {
    background: join(root, "src/background.ts"),
    "reddit-content": join(root, "src/reddit-content.ts"),
    "youtube-content": join(root, "src/youtube-content.ts"),
    ...(blockPage ? { "block-page": join(root, "src/block-page.ts") } : {})
  },
  outdir: dist,
  bundle: true,
  format: "esm",
  target: "chrome120",
  legalComments: "none",
  logLevel: "warning"
});

const domains = parseList(readFileSync(join(root, "blocklist/adult-domains.txt"), "utf8"));
if (domains.length === 0) throw new Error("The adult blocklist is empty. Run npm run blocklist:update first.");

const rulesets = toRulesets(domains);
const totalRules = rulesets.reduce((n, set) => n + set.rules.length, 0);

if (rulesets.length > MAX_ENABLED_STATIC_RULESETS) {
  throw new Error(`${rulesets.length} rulesets exceeds the ${MAX_ENABLED_STATIC_RULESETS} a browser will enable.`);
}
if (totalRules > GUARANTEED_STATIC_RULES) {
  throw new Error(`${totalRules} static rules exceeds the ${GUARANTEED_STATIC_RULES} a browser guarantees.`);
}

for (const set of rulesets) writeFileSync(join(dist, set.path), JSON.stringify(set.rules));

if (blockPage) {
  for (const file of ["block-page.html", "block-page.css"]) {
    if (existsSync(join(root, "src", file))) copyFileSync(join(root, "src", file), join(dist, file));
  }
}

mkdirSync(join(dist, "icons"), { recursive: true });
for (const size of [16, 32, 48, 128]) {
  copyFileSync(join(root, "icons", `icon-${size}.png`), join(dist, "icons", `icon-${size}.png`));
}

const manifest = JSON.parse(readFileSync(join(root, "manifest.json"), "utf8"));
manifest.declarative_net_request = {
  rule_resources: rulesets.map((set) => ({ id: set.id, enabled: true, path: set.path }))
};
writeFileSync(join(dist, "manifest.json"), JSON.stringify(manifest, null, 2) + "\n");

console.log(
  `Built dist/: ${domains.length.toLocaleString("en")} blocked domains in ${rulesets.length} rulesets ` +
    `(${totalRules} rules), manifest version ${manifest.version}.`
);
