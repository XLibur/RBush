# RBush demo site

An interactive visualizer for `XLibur.RBush`, published to GitHub Pages by `.github/workflows/pages.yml`.

- `RBush.Wasm/` is a Blazor WebAssembly project. It references `../../RBush` and exposes a small `[JSExport]` API (`RBushInterop`) over `RBush<T>`. Its only job is to host the .NET runtime and the RBush assembly in the browser.
- `web/` is a React + Vite app (pnpm). It loads `_framework/dotnet.js`, calls the exports, and draws the demos on a canvas.

## Run locally

Requires the .NET 10 SDK, Node 22 or later, and pnpm.

```sh
cd site/web
pnpm install
pnpm dev     # publishes RBush.Wasm into public/_framework on first run, then starts Vite
pnpm wasm    # rebuild the .NET side after changing RBush or RBush.Wasm
pnpm build   # full production build into dist/
```

To serve under a sub-path the way GitHub Pages does, set `BASE_PATH=/RBush/` before `pnpm build`, then run `pnpm preview`.

## Add a demo

Write a component in `web/src/demos/` that uses `useScene()` and `WorldCanvas`, then add an entry to `web/src/demos/registry.ts`. If it needs a new tree operation, add a `[JSExport]` method to `RBush.Wasm/RBushInterop.cs` and a matching method on the `Scene` class in `web/src/rbush/runtime.ts`.
