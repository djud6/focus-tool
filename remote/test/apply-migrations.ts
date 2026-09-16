import { applyD1Migrations } from "cloudflare:test";
import { env } from "cloudflare:workers";

// Runs before each test file against that file's isolated database.
await applyD1Migrations(env.DB, env.TEST_MIGRATIONS);
