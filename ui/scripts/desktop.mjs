// Rustup may be installed without changing the user's global PATH. Give only
// this desktop command access to its usual cargo directory.
import { existsSync } from 'node:fs';
import { homedir } from 'node:os';
import { delimiter, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawn } from 'node:child_process';
const env = { ...process.env };
const cargoBin = join(env.CARGO_HOME ?? join(homedir(), '.cargo'), 'bin');
const pathKey = Object.keys(env).find(key => key.toLowerCase() === 'path') ?? 'PATH';
if (existsSync(join(cargoBin, process.platform === 'win32' ? 'cargo.exe' : 'cargo'))) {
  env[pathKey] = cargoBin + delimiter + (env[pathKey] ?? '');
}
const cli = fileURLToPath(new URL('../node_modules/@tauri-apps/cli/tauri.js', import.meta.url));
const command = spawn(process.execPath, [cli, ...process.argv.slice(2)], { env, stdio: 'inherit', windowsHide: true });
command.on('error', error => { console.error(error.message); process.exitCode = 1; });
command.on('exit', code => { process.exitCode = code ?? 1; });
