import { cpSync, createReadStream, existsSync, statSync } from 'node:fs';
import { extname, join, normalize, resolve, sep } from 'node:path';
import type { Plugin } from 'vite';

const MIME: Record<string, string> = {
  '.js': 'text/javascript',
  '.mjs': 'text/javascript',
  '.wasm': 'application/wasm',
  '.json': 'application/json',
  '.dat': 'application/octet-stream',
};

/**
 * Serves the published .NET runtime at <base>_framework/ and copies it into the build output.
 * It stays out of public/ because Vite's dev server refuses to import JavaScript from there.
 */
export function dotnetFramework(frameworkDir: string): Plugin {
  const root = resolve(frameworkDir);
  let base = '/';
  let outDir = 'dist';

  return {
    name: 'dotnet-framework',
    configResolved(config) {
      base = config.base;
      outDir = resolve(config.root, config.build.outDir);
    },
    configureServer(server) {
      const prefix = `${base}_framework/`;
      server.middlewares.use((req, res, next) => {
        const path = req.url?.split('?')[0] ?? '';
        if (!path.startsWith(prefix)) return next();
        const file = normalize(join(root, decodeURIComponent(path.slice(prefix.length))));
        if (!file.startsWith(root + sep) || !existsSync(file) || !statSync(file).isFile()) return next();
        res.setHeader('Content-Type', MIME[extname(file)] ?? 'application/octet-stream');
        res.setHeader('Cache-Control', 'no-cache');
        createReadStream(file).pipe(res);
      });
    },
    writeBundle() {
      if (!existsSync(join(root, 'dotnet.js'))) {
        this.error(`No .NET runtime at ${root}. Run \`pnpm wasm\` first.`);
      }
      cpSync(root, join(outDir, '_framework'), {
        recursive: true,
        filter: (src) => !src.endsWith('.br') && !src.endsWith('.gz'),
      });
    },
  };
}
