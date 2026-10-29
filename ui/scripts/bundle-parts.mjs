// Gathers what the installer carries beside the app: the background service,
// published self-contained so the PC needs no .NET install, and the built browser
// extension. Both land in src-tauri/bundle/, which tauri.conf.json lists as resources.
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, rmSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';

const repo = fileURLToPath(new URL('../../', import.meta.url));
const out = join(repo, 'ui', 'src-tauri', 'bundle');
// npm is a .cmd script on Windows and needs a shell; its arguments here have no
// spaces. dotnet must not go through one, because the repo path has a space in it.
const run = (cmd, args, cwd) =>
  execFileSync(cmd, args, { cwd, stdio: 'inherit', shell: cmd === 'npm' && process.platform === 'win32' });

rmSync(out, { recursive: true, force: true });

run('dotnet', [
  'publish', join(repo, 'src', 'FocusTool.Service'),
  '-c', 'Release', '-r', 'win-x64', '--self-contained',
  '-o', join(out, 'service'), '--nologo', '-v', 'quiet',
], repo);

const extension = join(repo, 'extension');
if (!existsSync(join(extension, 'node_modules'))) run('npm', ['install'], extension);
run('npm', ['run', 'build'], extension);
cpSync(join(extension, 'dist'), join(out, 'extension'), { recursive: true });
