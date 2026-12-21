// Boots the .NET runtime published by ../RBush.Wasm and exposes its [JSExport] surface.

type Ids = ArrayLike<number>;

interface RBushInterop {
  CreateScene(maxEntries: number): number;
  DisposeScene(handle: number): void;
  Count(handle: number): number;
  Height(handle: number): number;
  Clear(handle: number): void;
  BulkLoad(handle: number, flat: Float64Array): ArrayLike<number>;
  InsertMany(handle: number, flat: Float64Array): ArrayLike<number>;
  Insert(handle: number, minX: number, minY: number, maxX: number, maxY: number): number;
  Delete(handle: number, id: number): boolean;
  MoveAll(handle: number, flat: Float64Array, rebuild: boolean): void;
  Search(handle: number, minX: number, minY: number, maxX: number, maxY: number): Ids;
  SearchContained(handle: number, minX: number, minY: number, maxX: number, maxY: number): Ids;
  Knn(handle: number, k: number, x: number, y: number, maxDistance: number): Ids;
  CollidingPairs(handle: number): Ids;
  Nodes(handle: number): ArrayLike<number>;
  CompareSearch(handle: number, flatQueries: Float64Array): ArrayLike<number>;
}

export interface Rect {
  minX: number;
  minY: number;
  maxX: number;
  maxY: number;
}

export interface TreeNode extends Rect {
  height: number;
}

export interface SearchComparison {
  treeMs: number;
  scanMs: number;
  hits: number;
}

let booting: Promise<RBushInterop> | undefined;

export function loadRBush(): Promise<RBushInterop> {
  booting ??= boot();
  return booting;
}

async function boot(): Promise<RBushInterop> {
  const url = `${import.meta.env.BASE_URL}_framework/dotnet.js`;
  const { dotnet } = await import(/* @vite-ignore */ url);
  const runtime = await dotnet.create();
  const exports = await runtime.getAssemblyExports('RBush.Wasm.dll');
  return exports.RBush.Wasm.RBushInterop as RBushInterop;
}

/** One RBush&lt;Box&gt; living inside the .NET runtime. Item ids are assigned in insertion order from 0. */
export class Scene {
  readonly #api: RBushInterop;
  readonly #handle: number;

  constructor(api: RBushInterop, maxEntries: number) {
    this.#api = api;
    this.#handle = api.CreateScene(maxEntries);
  }

  dispose() {
    this.#api.DisposeScene(this.#handle);
  }

  get count() {
    return this.#api.Count(this.#handle);
  }

  get height() {
    return this.#api.Height(this.#handle);
  }

  clear() {
    this.#api.Clear(this.#handle);
  }

  /** Returns the elapsed time inside .NET, in milliseconds. */
  bulkLoad(flat: Float64Array): number {
    return this.#api.BulkLoad(this.#handle, flat)[1];
  }

  /** Inserts one item at a time. Returns the elapsed time inside .NET, in milliseconds. */
  insertMany(flat: Float64Array): number {
    return this.#api.InsertMany(this.#handle, flat)[1];
  }

  insert(r: Rect): number {
    return this.#api.Insert(this.#handle, r.minX, r.minY, r.maxX, r.maxY);
  }

  delete(id: number): boolean {
    return this.#api.Delete(this.#handle, id);
  }

  /** `flat` holds id, minX, minY, maxX, maxY per moved item. `rebuild` re-bulk-loads instead of calling Update() per item. */
  moveAll(flat: Float64Array, rebuild: boolean) {
    this.#api.MoveAll(this.#handle, flat, rebuild);
  }

  search(r: Rect): Ids {
    return this.#api.Search(this.#handle, r.minX, r.minY, r.maxX, r.maxY);
  }

  searchContained(r: Rect): Ids {
    return this.#api.SearchContained(this.#handle, r.minX, r.minY, r.maxX, r.maxY);
  }

  /** `maxDistance` of 0 means unbounded. */
  knn(k: number, x: number, y: number, maxDistance: number): Ids {
    return this.#api.Knn(this.#handle, k, x, y, maxDistance);
  }

  /** Flat list of id pairs (a, b) whose boxes overlap. */
  collidingPairs(): Ids {
    return this.#api.CollidingPairs(this.#handle);
  }

  nodes(): TreeNode[] {
    const flat = this.#api.Nodes(this.#handle);
    const nodes: TreeNode[] = [];
    for (let i = 0; i < flat.length; i += 5) {
      nodes.push({ height: flat[i], minX: flat[i + 1], minY: flat[i + 2], maxX: flat[i + 3], maxY: flat[i + 4] });
    }
    return nodes;
  }

  compareSearch(flatQueries: Float64Array): SearchComparison {
    const [treeMs, scanMs, hits] = Array.from(this.#api.CompareSearch(this.#handle, flatQueries));
    return { treeMs, scanMs, hits };
  }
}
