import type { Rect } from '../rbush/runtime';

/** One step of a bulk load: the groups the items are cut into, and the height of the nodes they become. */
export interface PackStage {
  label: string;
  height: number;
  kind: 'strips' | 'tiles';
  boxes: Rect[];
}

/**
 * Replays how BulkLoad packs items (OMT): at each level the items are cut into
 * vertical strips by min x, then each strip into tiles by min y; each tile becomes
 * one node. The library orders the slices with quickselect rather than a full sort,
 * but the slices hold the same items.
 */
export function omtStages(items: Float64Array, requestedMaxEntries: number): PackStage[] {
  const n = items.length / 4;
  const maxEntries = Math.max(4, requestedMaxEntries);
  if (n <= maxEntries) return [];

  let height = 0;
  for (let capacity = 1; capacity < n; capacity *= maxEntries) height++;
  const rootMaxEntries = Math.ceil(n / maxEntries ** (height - 1));

  const stages: PackStage[] = [];
  const stageAt = (depth: number, kind: PackStage['kind'], nodeHeight: number) => {
    const index = depth * 2 + (kind === 'strips' ? 0 : 1);
    stages[index] ??= {
      kind,
      height: nodeHeight,
      label:
        kind === 'strips'
          ? `Level ${depth + 1}: cut into vertical strips by min x`
          : `Level ${depth + 1}: cut each strip into tiles by min y; each tile becomes a ${nodeHeight === 1 ? 'leaf' : 'node'}`,
      boxes: [],
    };
    return stages[index];
  };

  const byX = (a: number, b: number) => items[a * 4] - items[b * 4];
  const byY = (a: number, b: number) => items[a * 4 + 1] - items[b * 4 + 1];

  const build = (ids: number[], nodeHeight: number, nodeMaxEntries: number, depth: number) => {
    if (nodeHeight === 1) return;
    if (ids.length <= nodeMaxEntries) {
      build(ids, nodeHeight - 1, maxEntries, depth + 1);
      return;
    }

    const nodeSize = Math.ceil(ids.length / nodeMaxEntries);
    const stripSize = nodeSize * Math.ceil(Math.sqrt(nodeMaxEntries));
    ids.sort(byX);
    for (let s = 0; s < ids.length; s += stripSize) {
      const strip = ids.slice(s, s + stripSize);
      stageAt(depth, 'strips', nodeHeight - 1).boxes.push(bounds(items, strip));
      strip.sort(byY);
      for (let t = 0; t < strip.length; t += nodeSize) {
        const tile = strip.slice(t, t + nodeSize);
        stageAt(depth, 'tiles', nodeHeight - 1).boxes.push(bounds(items, tile));
        build(tile, nodeHeight - 1, maxEntries, depth + 1);
      }
    }
  };

  build(
    Array.from({ length: n }, (_, i) => i),
    height,
    rootMaxEntries,
    0,
  );
  return stages.filter(Boolean);
}

function bounds(items: Float64Array, ids: number[]): Rect {
  let minX = Infinity;
  let minY = Infinity;
  let maxX = -Infinity;
  let maxY = -Infinity;
  for (const i of ids) {
    const o = i * 4;
    minX = Math.min(minX, items[o]);
    minY = Math.min(minY, items[o + 1]);
    maxX = Math.max(maxX, items[o + 2]);
    maxY = Math.max(maxY, items[o + 3]);
  }
  return { minX, minY, maxX, maxY };
}
