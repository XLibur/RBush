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
  SearchTrace(handle: number, minX: number, minY: number, maxX: number, maxY: number): ArrayLike<number>;
  KnnTrace(handle: number, k: number, x: number, y: number, maxDistance: number): ArrayLike<number>;
  Stats(handle: number): ArrayLike<number>;
  LeafFill(handle: number): ArrayLike<number>;
  Overlap(handle: number): ArrayLike<number>;
  Sweep(flatItems: Float64Array, maxEntries: Int32Array, flatQueries: Float64Array): ArrayLike<number>;
  GeoCreate(flat: Float64Array): number;
  GeoDispose(handle: number): void;
  GeoSearch(handle: number, minLon: number, minLat: number, maxLon: number, maxLat: number): Ids;
  GeoWithin(handle: number, lon: number, lat: number, km: number): ArrayLike<number>;
  GeoKnnFlat(handle: number, lon: number, lat: number, k: number, minPopulation: number): Ids;
  GeoNearestExact(handle: number, lon: number, lat: number, k: number, minPopulation: number): Ids;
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

/** How a Search() treated a node: never opened, opened, or opened and found items in. */
export type SearchOutcome = 'skipped' | 'visited' | 'hits';

export interface TracedNode extends TreeNode {
  outcome: SearchOutcome;
}

/** One step of the best-first Knn walk, or a node still queued when it stopped. */
export interface KnnStep extends TreeNode {
  kind: 'expanded' | 'found' | 'queued';
  distance: number;
}

export interface TreeStats {
  count: number;
  height: number;
  nodeCount: number;
  leafCount: number;
  maxEntries: number;
  fillRatio: number;
}

/** Overlap between sibling nodes at one height (1 = leaves). */
export interface LevelOverlap {
  height: number;
  overlapArea: number;
  nodeArea: number;
}

export interface SweepPoint {
  maxEntries: number;
  bulkLoadMs: number;
  insertMs: number;
  searchMs: number;
  height: number;
  nodeCount: number;
}

const OUTCOMES: readonly SearchOutcome[] = ['skipped', 'visited', 'hits'];
const KNN_KINDS: readonly KnnStep['kind'][] = ['expanded', 'found', 'queued'];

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

  /** Every node a Search(r) looks at, with what it did with it. */
  searchTrace(r: Rect): TracedNode[] {
    const flat = this.#api.SearchTrace(this.#handle, r.minX, r.minY, r.maxX, r.maxY);
    const nodes: TracedNode[] = [];
    for (let i = 0; i < flat.length; i += 6) {
      nodes.push({
        outcome: OUTCOMES[flat[i]],
        height: flat[i + 1],
        minX: flat[i + 2],
        minY: flat[i + 3],
        maxX: flat[i + 4],
        maxY: flat[i + 5],
      });
    }
    return nodes;
  }

  /** The best-first Knn walk, step by step. `maxDistance` of 0 means unbounded. */
  knnTrace(k: number, x: number, y: number, maxDistance: number): KnnStep[] {
    const flat = this.#api.KnnTrace(this.#handle, k, x, y, maxDistance);
    const steps: KnnStep[] = [];
    for (let i = 0; i < flat.length; i += 7) {
      steps.push({
        kind: KNN_KINDS[flat[i]],
        height: flat[i + 1],
        minX: flat[i + 2],
        minY: flat[i + 3],
        maxX: flat[i + 4],
        maxY: flat[i + 5],
        distance: flat[i + 6],
      });
    }
    return steps;
  }

  stats(): TreeStats {
    const [count, height, nodeCount, leafCount, maxEntries, fillRatio] = Array.from(this.#api.Stats(this.#handle));
    return { count, height, nodeCount, leafCount, maxEntries, fillRatio };
  }

  /** `result[n]` is the number of leaves holding n items. */
  leafFill(): number[] {
    return Array.from(this.#api.LeafFill(this.#handle));
  }

  /** Sibling overlap per level, from just below the root down to the leaves. */
  overlap(): LevelOverlap[] {
    const flat = this.#api.Overlap(this.#handle);
    const levels: LevelOverlap[] = [];
    for (let i = 0; i < flat.length; i += 3) {
      levels.push({ height: flat[i], overlapArea: flat[i + 1], nodeArea: flat[i + 2] });
    }
    return levels;
  }

  /** Builds `flatItems` into one tree per maxEntries value, timing build and search inside .NET. */
  sweep(flatItems: Float64Array, maxEntries: number[], flatQueries: Float64Array): SweepPoint[] {
    const flat = this.#api.Sweep(flatItems, Int32Array.from(maxEntries), flatQueries);
    const points: SweepPoint[] = [];
    for (let i = 0; i < flat.length; i += 6) {
      points.push({
        maxEntries: flat[i],
        bulkLoadMs: flat[i + 1],
        insertMs: flat[i + 2],
        searchMs: flat[i + 3],
        height: flat[i + 4],
        nodeCount: flat[i + 5],
      });
    }
    return points;
  }
}

/** A lon/lat box, in degrees. */
export interface GeoBox {
  minLon: number;
  minLat: number;
  maxLon: number;
  maxLat: number;
}

export interface WithinResult {
  /** The boxes searched: two when the circle crosses the 180th meridian. */
  boxes: GeoBox[];
  /** Ids the box search returned. */
  candidates: number[];
  /** The candidates within the radius by great-circle distance. */
  matches: number[];
}

/** Cities in an RBush&lt;City, DelegateAccessor&lt;City&gt;&gt; inside .NET, indexed by lon (x) and lat (y). Ids are input positions. */
export class GeoScene {
  readonly #api: RBushInterop;
  readonly #handle: number;

  /** `flat` holds lon, lat, population per city. */
  constructor(api: RBushInterop, flat: Float64Array) {
    this.#api = api;
    this.#handle = api.GeoCreate(flat);
  }

  dispose() {
    this.#api.GeoDispose(this.#handle);
  }

  search(b: GeoBox): Ids {
    return this.#api.GeoSearch(this.#handle, b.minLon, b.minLat, b.maxLon, b.maxLat);
  }

  within(lon: number, lat: number, km: number): WithinResult {
    const flat = this.#api.GeoWithin(this.#handle, lon, lat, km);
    let o = 0;
    const boxCount = flat[o++];
    const boxes: GeoBox[] = [];
    for (let i = 0; i < boxCount; i++, o += 4) {
      boxes.push({ minLon: flat[o], minLat: flat[o + 1], maxLon: flat[o + 2], maxLat: flat[o + 3] });
    }
    const candidateCount = flat[o++];
    const candidates = Array.from(flat).slice(o, o + candidateCount);
    const matches = Array.from(flat).slice(o + candidateCount);
    return { boxes, candidates, matches };
  }

  /** Knn as is, measuring distance in flat lon/lat degrees. */
  knnFlat(lon: number, lat: number, k: number, minPopulation: number): number[] {
    return Array.from(this.#api.GeoKnnFlat(this.#handle, lon, lat, k, minPopulation));
  }

  /** The k nearest by great-circle distance, nearest first. */
  nearestExact(lon: number, lat: number, k: number, minPopulation: number): number[] {
    return Array.from(this.#api.GeoNearestExact(this.#handle, lon, lat, k, minPopulation));
  }
}
