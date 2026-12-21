import type { Rect, TreeNode } from '../rbush/runtime';

// Index 0 is leaf level; deeper colors climb toward the root.
export const LEVEL_COLORS = ['#38bdf8', '#a78bfa', '#f472b6', '#fb923c', '#facc15', '#4ade80', '#f87171'];

export function levelColor(height: number) {
  return LEVEL_COLORS[(height - 1) % LEVEL_COLORS.length];
}

export function drawNodes(ctx: CanvasRenderingContext2D, nodes: TreeNode[], scale: number, alpha = 1) {
  const sorted = [...nodes].sort((a, b) => b.height - a.height);
  ctx.save();
  ctx.globalAlpha = alpha;
  for (const n of sorted) {
    ctx.strokeStyle = levelColor(n.height);
    ctx.lineWidth = (0.6 + (n.height - 1) * 0.7) / scale;
    ctx.strokeRect(n.minX, n.minY, n.maxX - n.minX, n.maxY - n.minY);
  }
  ctx.restore();
}

/** Draws every box in `flat`. Zero-size boxes become dots of `dot` screen pixels. */
export function drawItems(
  ctx: CanvasRenderingContext2D,
  flat: Float64Array,
  scale: number,
  color: string,
  dot = 2,
) {
  const d = dot / scale;
  ctx.fillStyle = color;
  ctx.strokeStyle = color;
  ctx.lineWidth = 1 / scale;
  ctx.beginPath();
  for (let o = 0; o < flat.length; o += 4) {
    const w = flat[o + 2] - flat[o];
    const h = flat[o + 3] - flat[o + 1];
    if (w === 0 && h === 0) ctx.rect(flat[o] - d / 2, flat[o + 1] - d / 2, d, d);
    else ctx.rect(flat[o], flat[o + 1], w, h);
  }
  ctx.fill();
}

export function drawSelected(
  ctx: CanvasRenderingContext2D,
  flat: Float64Array,
  ids: ArrayLike<number>,
  scale: number,
  color: string,
  dot = 4,
) {
  const d = dot / scale;
  ctx.fillStyle = color;
  ctx.beginPath();
  for (let i = 0; i < ids.length; i++) {
    const o = ids[i] * 4;
    const w = flat[o + 2] - flat[o];
    const h = flat[o + 3] - flat[o + 1];
    if (w === 0 && h === 0) ctx.rect(flat[o] - d / 2, flat[o + 1] - d / 2, d, d);
    else ctx.rect(flat[o], flat[o + 1], w, h);
  }
  ctx.fill();
}

export function strokeRect(ctx: CanvasRenderingContext2D, r: Rect, scale: number, color: string, dashed = false) {
  ctx.save();
  ctx.strokeStyle = color;
  ctx.lineWidth = 1.5 / scale;
  if (dashed) ctx.setLineDash([6 / scale, 4 / scale]);
  ctx.strokeRect(r.minX, r.minY, r.maxX - r.minX, r.maxY - r.minY);
  ctx.restore();
}
