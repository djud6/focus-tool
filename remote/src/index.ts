/**
 * Worker entry point.
 *
 * Only the default export lives here, on purpose. The Workers runtime treats every
 * named export of the entry module as a possible entry point and refuses to start
 * if one is not a handler. Exporting a helper or a constant from this file passed
 * the test pool but stopped the real runtime, and would have failed deployment.
 * The logic lives in store.ts, which tests import directly.
 */
import { handle, type Env } from "./store";

export default {
  fetch(request: Request, env: Env): Promise<Response> {
    return handle(request, env, Date.now);
  },
} satisfies ExportedHandler<Env>;
