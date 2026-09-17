import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

describe("extension identity", () => {
  it("the manifest key produces the id the service checks Edge's profiles for", () => {
    const manifest = JSON.parse(readFileSync(join(__dirname, "..", "manifest.json"), "utf8"));
    const digest = createHash("sha256").update(Buffer.from(manifest.key, "base64")).digest();
    const id = [...digest.subarray(0, 16)]
      .map((b) => String.fromCharCode(97 + (b >> 4)) + String.fromCharCode(97 + (b & 15)))
      .join("");

    const csharp = readFileSync(
      join(__dirname, "..", "..", "src", "FocusTool.Enforcement", "Browser", "ExtensionLiveness.cs"),
      "utf8"
    );
    const pinned = /UnpackedId = "([a-p]{32})"/.exec(csharp)?.[1];

    // If these ever differ, the service would look for the wrong extension and lock
    // Edge down with the right one installed.
    expect(id).toBe(pinned);
  });
});
