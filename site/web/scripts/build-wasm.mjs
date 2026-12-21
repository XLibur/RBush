import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, rmSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const web = join(dirname(fileURLToPath(import.meta.url)), '..');
const project = join(web, '..', 'RBush.Wasm', 'RBush.Wasm.csproj');
const out = join(web, '.wasm-publish');
const target = join(web, 'public', '_framework');

if (process.argv.includes('--if-missing') && existsSync(join(target, 'dotnet.js'))) {
  console.log('public/_framework already present; run `pnpm wasm` to rebuild it.');
  process.exit(0);
}

rmSync(out, { recursive: true, force: true });
execFileSync('dotnet', ['publish', project, '-c', 'Release', '-o', out], { stdio: 'inherit' });

rmSync(target, { recursive: true, force: true });
cpSync(join(out, 'wwwroot', '_framework'), target, { recursive: true });
console.log(`Copied .NET runtime and RBush assembly to ${target}`);
