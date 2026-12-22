import type { KnnStep, Rect, TracedNode, TreeNode } from '../rbush/runtime';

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

export const TRACE_COLORS = { skipped: '#f87171', visited: '#38bdf8', hits: '#a3e635' } as const;

/** Nodes a search skipped (dashed red), opened (blue) and found items in (green). */
export function drawSearchTrace(ctx: CanvasRenderingContext2D, nodes: TracedNode[], scale: number) {
  ctx.save();
  for (const n of nodes) {
    const w = n.maxX - n.minX;
    const h = n.maxY - n.minY;
    ctx.lineWidth = (0.8 + (n.height - 1) * 0.6) / scale;
    if (n.outcome === 'skipped') {
      ctx.setLineDash([4 / scale, 3 / scale]);
      ctx.strokeStyle = 'rgba(248, 113, 113, 0.55)';
    } else {
      ctx.setLineDash([]);
      ctx.strokeStyle = TRACE_COLORS[n.outcome];
      if (n.outcome === 'hits') {
        ctx.fillStyle = 'rgba(163, 230, 53, 0.08)';
        ctx.fillRect(n.minX, n.minY, w, h);
      }
    }
    ctx.strokeRect(n.minX, n.minY, w, h);
  }
  ctx.restore();
}

/**
 * The first `upTo` steps of a Knn walk. Expanded nodes shade from yellow (first) to
 * violet (last); queued nodes the walk never opened are dashed grey.
 */
export function drawKnnTrace(ctx: CanvasRenderingContext2D, steps: KnnStep[], upTo: number, scale: number) {
  const expanded = steps.filter((s) => s.kind === 'expanded').length;
  let order = 0;
  ctx.save();
  for (let i = 0; i < Math.min(upTo, steps.length); i++) {
    const s = steps[i];
    if (s.kind === 'found') continue;
    const w = s.maxX - s.minX;
    const h = s.maxY - s.minY;
    ctx.lineWidth = (0.8 + (s.height - 1) * 0.6) / scale;
    if (s.kind === 'queued') {
      ctx.setLineDash([4 / scale, 3 / scale]);
      ctx.strokeStyle = 'rgba(148, 163, 184, 0.45)';
    } else {
      const t = expanded > 1 ? order++ / (expanded - 1) : 0;
      ctx.setLineDash([]);
      ctx.strokeStyle = `hsl(${50 + t * 220}, 90%, 62%)`;
    }
    ctx.strokeRect(s.minX, s.minY, w, h);
  }
  ctx.restore();
}
