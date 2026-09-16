import { readFileSync } from "node:fs";
import { join } from "node:path";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

/**
 * The service's bearer token lives in ProgramData and is readable only by
 * administrators. A browser cannot read it, and the UI should never hold it.
 *
 * So the dev server proxies /api and /ext to the service and attaches the token
 * itself. The React code just calls fetch("/api/status") with no credentials of
 * any kind. When this moves into Tauri, the Rust shell attaches the same header
 * the same way, so not a line of frontend code changes.
 */
const SERVICE = "http://127.0.0.1:47810";

function readToken(): string | null {
  const path = join(
    process.env.PROGRAMDATA ?? "C:\\ProgramData",
    "FocusTool",
    "api-token",
  );

  try {
    return readFileSync(path, "utf8").trim();
  } catch {
    // Not fatal. The UI still loads and shows that the service is unreachable,
    // which is a state it has to handle anyway.
    console.warn(
      `\n  No API token at ${path}.\n` +
        "  Start the service once to generate it: dotnet run --project src/FocusTool.Service\n",
    );
    return null;
  }
}

export default defineConfig(() => {
  const token = readToken();

  const withToken = {
    target: SERVICE,
    changeOrigin: false,
    configure: (proxy: {
      on: (event: string, cb: (proxyReq: { setHeader: (k: string, v: string) => void }) => void) => void;
    }) => {
      proxy.on("proxyReq", (proxyReq) => {
        if (token) proxyReq.setHeader("Authorization", `Bearer ${token}`);
      });
    },
  };

  return {
    plugins: [react()],
    server: {
      port: 5174,
      strictPort: true,
      proxy: {
        "/api": withToken,
        // The extension endpoints need no token, but proxying them keeps every
        // service call on one origin.
        "/ext": { target: SERVICE, changeOrigin: false },
      },
    },
  };
});
