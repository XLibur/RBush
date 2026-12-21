import type { Rect } from '../rbush/runtime';

export const WORLD = { width: 1600, height: 1000 } as const;

export type Distribution = 'uniform' | 'clustered' | 'rects';

/** Deterministic PRNG (mulberry32), so a given seed always draws the same dataset. */
export function rng(seed: number) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function gaussian(random: () => number) {
  const u = Math.max(random(), 1e-12);
  return Math.sqrt(-2 * Math.log(u)) * Math.cos(2 * Math.PI * random());
}

const clamp = (v: number, lo: number, hi: number) => Math.min(hi, Math.max(lo, v));

/** Packs n boxes as minX, minY, maxX, maxY. Points are zero-size boxes. */
export function generate(distribution: Distribution, n: number, seed = 1): Float64Array {
  const random = rng(seed);
  const flat = new Float64Array(n * 4);
  const { width: W, height: H } = WORLD;

  const centers = Array.from({ length: 24 }, () => ({
    x: 80 + random() * (W - 160),
    y: 80 + random() * (H - 160),
    spread: 15 + random() * 70,
  }));

  for (let i = 0; i < n; i++) {
    let x: number;
    let y: number;
    let w = 0;
    let h = 0;
    if (distribution === 'clustered') {
      const c = centers[Math.floor(random() * centers.length)];
      x = clamp(c.x + gaussian(random) * c.spread, 0, W);
      y = clamp(c.y + gaussian(random) * c.spread, 0, H);
    } else {
      x = random() * W;
      y = random() * H;
      if (distribution === 'rects') {
        w = 2 + random() ** 4 * 30;
        h = 2 + random() ** 4 * 30;
        x = Math.min(x, W - w);
        y = Math.min(y, H - h);
      }
    }
    flat.set([x, y, x + w, y + h], i * 4);
  }
  return flat;
}

export function rectAt(flat: Float64Array, id: number): Rect {
  const o = id * 4;
  return { minX: flat[o], minY: flat[o + 1], maxX: flat[o + 2], maxY: flat[o + 3] };
}

export function normalize(a: { x: number; y: number }, b: { x: number; y: number }): Rect {
  return { minX: Math.min(a.x, b.x), minY: Math.min(a.y, b.y), maxX: Math.max(a.x, b.x), maxY: Math.max(a.y, b.y) };
}
