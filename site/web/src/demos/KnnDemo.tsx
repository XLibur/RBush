import { useCallback, useEffect, useMemo, useState } from 'react';
import { Panel, Segmented, Slider, Stats, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas, type WorldPoint } from '../components/WorldCanvas';
import { generate, type Distribution } from '../lib/data';
import { drawItems, drawSelected } from '../lib/draw';
import { useScene } from '../rbush/useRBush';

export function KnnDemo() {
  const [distribution, setDistribution] = useState<Distribution>('clustered');
  const [k, setK] = useState(10);
  const [maxDistance, setMaxDistance] = useState(0);
  const [cursor, setCursor] = useState<WorldPoint>({ x: 800, y: 500 });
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
    return { ids, elapsed: performance.now() - start };
  }, [scene, ready, k, cursor, maxDistance]);

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, scale: number) => {
      drawItems(ctx, items, scale, 'rgba(148, 163, 184, 0.4)', 1.6);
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
      ctx.lineWidth = 1 / scale;
      for (let i = 0; i < result.ids.length; i++) {
        const o = result.ids[i] * 4;
        const t = result.ids.length > 1 ? i / (result.ids.length - 1) : 0;
        ctx.strokeStyle = `hsla(${190 + t * 140}, 90%, 65%, ${0.9 - t * 0.5})`;
        ctx.beginPath();
        ctx.moveTo(cursor.x, cursor.y);
        ctx.lineTo(items[o], items[o + 1]);
        ctx.stroke();
      }
      drawSelected(ctx, items, result.ids, scale, '#f472b6', 5);
      ctx.fillStyle = '#facc15';
      ctx.beginPath();
      ctx.arc(cursor.x, cursor.y, 5 / scale, 0, Math.PI * 2);
      ctx.fill();
    },
    [items, result, cursor, maxDistance],
  );

  return (
    <DemoFrame
      canvas={<WorldCanvas draw={draw} onPointerMove={setCursor} onPointerDown={setCursor} cursor="none" />}
      hint="Move the pointer. Knn() walks the tree best-first, so it touches only the nodes near you, not all 30,000 points."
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
