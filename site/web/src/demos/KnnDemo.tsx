import { useCallback, useEffect, useMemo, useState } from 'react';
import { Panel, Segmented, Slider, Stats, Toggle, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas, type WorldPoint } from '../components/WorldCanvas';
import { generate, type Distribution } from '../lib/data';
import { drawItems, drawKnnTrace, drawSelected } from '../lib/draw';
import { useScene } from '../rbush/useRBush';

export function KnnDemo() {
  const [distribution, setDistribution] = useState<Distribution>('clustered');
  const [k, setK] = useState(10);
  const [maxDistance, setMaxDistance] = useState(0);
  const [cursor, setCursor] = useState<WorldPoint>({ x: 800, y: 500 });
  // A pinned point stays put while the pointer moves, so the walk can be stepped through.
  const [pinned, setPinned] = useState(false);
  const [showWalk, setShowWalk] = useState(true);
  // null shows the whole walk; a number replays it up to that step.
  const [step, setStep] = useState<number | null>(null);
  const [playing, setPlaying] = useState(false);
  const scene = useScene(9);
  const items = useMemo(() => generate(distribution, 30_000, 3), [distribution]);
  const [ready, setReady] = useState(0);

  useEffect(() => {
    if (!scene) return;
    scene.clear();
    scene.bulkLoad(items);
    setReady((v) => v + 1);
  }, [scene, items]);

  const result = useMemo(() => {
    if (!scene || !ready) return null;
    const start = performance.now();
    const ids = scene.knn(k, cursor.x, cursor.y, maxDistance);
    const elapsed = performance.now() - start;
    const walk = scene.knnTrace(k, cursor.x, cursor.y, maxDistance);
    // The queued nodes come last; the walk proper is everything before them.
    const walked = walk.filter((s) => s.kind !== 'queued').length;
    const expanded = walk.filter((s) => s.kind === 'expanded').length;
    return { ids, elapsed, walk, walked, expanded, queued: walk.length - walked };
  }, [scene, ready, k, cursor, maxDistance]);

  const nodeCount = useMemo(() => (scene && ready ? scene.stats().nodeCount : 0), [scene, ready]);

  // A new query shows its whole walk.
  useEffect(() => {
    setStep(null);
    setPlaying(false);
  }, [result]);

  useEffect(() => {
    if (!playing || !result) return;
    const timer = window.setInterval(() => {
      setStep((s) => {
        const next = (s ?? 0) + 1;
        if (next >= result.walked) {
          setPlaying(false);
          return null;
        }
        return next;
      });
    }, 120);
    return () => window.clearInterval(timer);
  }, [playing, result]);

  const shown = step ?? (result ? result.walk.length : 0);
  const foundSoFar = useMemo(() => {
    if (!result) return 0;
    let n = 0;
    for (let i = 0; i < Math.min(shown, result.walk.length); i++) if (result.walk[i].kind === 'found') n++;
    return n;
  }, [result, shown]);

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, scale: number) => {
      drawItems(ctx, items, scale, 'rgba(148, 163, 184, 0.4)', 1.6);
      if (showWalk && result) drawKnnTrace(ctx, result.walk, shown, scale);
      if (maxDistance > 0) {
        ctx.beginPath();
        ctx.arc(cursor.x, cursor.y, maxDistance, 0, Math.PI * 2);
        ctx.fillStyle = 'rgba(167, 139, 250, 0.07)';
        ctx.fill();
        ctx.strokeStyle = 'rgba(167, 139, 250, 0.7)';
        ctx.setLineDash([6 / scale, 4 / scale]);
        ctx.lineWidth = 1.2 / scale;
        ctx.stroke();
        ctx.setLineDash([]);
      }
      if (!result) return;
      const visible = step === null ? result.ids.length : foundSoFar;
      ctx.lineWidth = 1 / scale;
      for (let i = 0; i < visible; i++) {
        const o = result.ids[i] * 4;
        const t = result.ids.length > 1 ? i / (result.ids.length - 1) : 0;
        ctx.strokeStyle = `hsla(${190 + t * 140}, 90%, 65%, ${0.9 - t * 0.5})`;
        ctx.beginPath();
        ctx.moveTo(cursor.x, cursor.y);
        ctx.lineTo(items[o], items[o + 1]);
        ctx.stroke();
      }
      drawSelected(ctx, items, Array.from(result.ids).slice(0, visible), scale, '#f472b6', 5);
      ctx.fillStyle = '#facc15';
      ctx.beginPath();
      ctx.arc(cursor.x, cursor.y, 5 / scale, 0, Math.PI * 2);
      ctx.fill();
      if (pinned) {
        ctx.strokeStyle = '#facc15';
        ctx.lineWidth = 2 / scale;
        ctx.beginPath();
        ctx.arc(cursor.x, cursor.y, 10 / scale, 0, Math.PI * 2);
        ctx.stroke();
      }
    },
    [items, result, cursor, maxDistance, showWalk, shown, step, foundSoFar, pinned],
  );

  return (
    <DemoFrame
      canvas={
        <WorldCanvas
          draw={draw}
          onPointerMove={(p) => !pinned && setCursor(p)}
          onPointerDown={(p) => {
            // Click pins the point where you click; click again to let it follow the pointer.
            setCursor(p);
            setPinned(!pinned);
          }}
          cursor={pinned ? 'crosshair' : 'none'}
        />
      }
      hint="Move the pointer, or click to pin the point and click again to unpin it. Knn() walks the tree best-first: it always opens the nearest box in its queue, and stops once k items are nearer than anything left. Dashed boxes were queued but never opened."
      controls={
        <>
          <Panel title="Query">
            <Slider label="k (neighbours)" value={k} min={1} max={200} onChange={setK} />
            <Slider
              label="maxDistance"
              value={maxDistance}
              min={0}
              max={500}
              step={10}
              format={(v) => (v === 0 ? 'none' : String(v))}
              onChange={setMaxDistance}
            />
            <Stats
              items={[
                ['Found', result ? int(result.ids.length) : '…'],
                ['Query time', result ? ms(result.elapsed) : '…'],
              ]}
            />
          </Panel>
          <Panel title="Best-first walk">
            <Toggle label="Show the walk" checked={showWalk} onChange={setShowWalk} />
            <div className="pin-row">
              <span className="note">
                {pinned ? 'Point pinned. Click the map to unpin.' : 'Point follows the pointer. Click the map to pin it.'}
              </span>
              <button type="button" className="button" onClick={() => setPinned(!pinned)}>
                {pinned ? 'Unpin' : 'Pin here'}
              </button>
            </div>
            {showWalk && result && (
              <>
                <Slider
                  label="Step"
                  value={step ?? result.walked}
                  min={1}
                  max={Math.max(1, result.walked)}
                  format={(v) => `${v} of ${result.walked}`}
                  onChange={(v) => {
                    setPlaying(false);
                    setStep(v >= result.walked ? null : v);
                  }}
                />
                <button
                  type="button"
                  className="button"
                  onClick={() => {
                    if (!playing) {
                      // Replaying needs a fixed point: pin it where it is.
                      setPinned(true);
                      setStep(1);
                    }
                    setPlaying(!playing);
                  }}
                >
                  {playing ? 'Pause' : 'Replay the walk'}
                </button>
                <Stats
                  items={[
                    ['Nodes opened', `${int(result.expanded)} of ${int(nodeCount)}`],
                    ['Queued, never opened', int(result.queued)],
                  ]}
                />
                <p className="note">
                  Opened boxes shade from yellow (first) to violet (last). Each step takes the nearest entry off the
                  queue: a node is opened and its children queued, an item joins the result.
                </p>
              </>
            )}
          </Panel>
          <Panel title="Dataset">
            <Segmented
              label="30,000 points"
              value={distribution}
              onChange={setDistribution}
              options={[
                { value: 'clustered', label: 'Clustered' },
                { value: 'uniform', label: 'Uniform' },
              ]}
            />
          </Panel>
        </>
      }
    />
  );
}
