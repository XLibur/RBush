import { execFileSync } from 'node:child_process';
import { existsSync, rmSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = join(dirname(fileURLToPath(import.meta.url)), '..');
const project = join(web, '..', 'RBush.Wasm', 'RBush.Wasm.csproj');
const out = join(web, '.wasm-publish');

if (process.argv.includes('--if-missing') && existsSync(join(out, 'wwwroot', '_framework', 'dotnet.js'))) {
  console.log('.NET runtime already published; run `pnpm wasm` to rebuild it.');
  process.exit(0);
}

rmSync(out, { recursive: true, force: true });
execFileSync('dotnet', ['publish', project, '-c', 'Release', '-o', out], { stdio: 'inherit' });
