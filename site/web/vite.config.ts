import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { dotnetFramework } from './scripts/dotnet-framework.ts';

// GitHub Pages serves a project site under /<repo>/. The workflow sets BASE_PATH.
export default defineConfig({
  base: process.env.BASE_PATH ?? '/',
  plugins: [react(), dotnetFramework('.wasm-publish/wwwroot/_framework')],
});
