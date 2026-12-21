import { useCallback, useEffect, useState } from 'react';
import { Panel, Segmented, Slider, Stats, Toggle, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas, type WorldPoint } from '../components/WorldCanvas';
import { generate, rng, type Distribution } from '../lib/data';
import { LEVEL_COLORS, drawItems, drawNodes } from '../lib/draw';
import type { TreeNode } from '../rbush/runtime';
import { useScene } from '../rbush/useRBush';

const COUNTS = [1_000, 10_000, 50_000, 100_000] as const;
type LoadMode = 'bulk' | 'insert';

interface Built {
  items: Float64Array;
  nodes: TreeNode[];
  height: number;
  buildMs: number;
}

export function TreeDemo() {
  const [distribution, setDistribution] = useState<Distribution>('clustered');
  const [count, setCount] = useState<number>(10_000);
  const [maxEntries, setMaxEntries] = useState(9);
  const [mode, setMode] = useState<LoadMode>('bulk');
  const [seed, setSeed] = useState(1);
  const [showItems, setShowItems] = useState(true);
  const [built, setBuilt] = useState<Built | null>(null);
  const scene = useScene(maxEntries);

  useEffect(() => {
    if (!scene) return;
    const items = generate(distribution, count, seed);
    scene.clear();
    const buildMs = mode === 'bulk' ? scene.bulkLoad(items) : scene.insertMany(items);
    setBuilt({ items, nodes: scene.nodes(), height: scene.height, buildMs });
  }, [scene, distribution, count, mode, seed]);

  const addCluster = useCallback(
    (p: WorldPoint) => {
      if (!scene || !built) return;
      const random = rng(Math.floor(p.x * 7919 + p.y));
      const extra = new Float64Array(200 * 4);
      for (let i = 0; i < 200; i++) {
        const angle = random() * Math.PI * 2;
        const r = Math.sqrt(random()) * 60;
        const x = p.x + Math.cos(angle) * r;
        const y = p.y + Math.sin(angle) * r;
        extra.set([x, y, x, y], i * 4);
      }
      const buildMs = scene.insertMany(extra);
      const items = new Float64Array(built.items.length + extra.length);
      items.set(built.items);
      items.set(extra, built.items.length);
      setBuilt({ items, nodes: scene.nodes(), height: scene.height, buildMs });
    },
    [scene, built],
  );

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, scale: number) => {
      if (!built) return;
      if (showItems) drawItems(ctx, built.items, scale, 'rgba(226, 232, 240, 0.55)', 1.6);
      drawNodes(ctx, built.nodes, scale);
    },
    [built, showItems],
  );

  const levels = built ? built.height : 0;

  return (
    <DemoFrame
      canvas={<WorldCanvas draw={draw} onPointerDown={addCluster} cursor="crosshair" />}
      hint="Click anywhere to Insert() 200 more points one by one and watch the nodes split."
      controls={
        <>
          <Panel title="Dataset">
            <Segmented
              label="Distribution"
              value={distribution}
              onChange={setDistribution}
              options={[
                { value: 'clustered', label: 'Clustered' },
                { value: 'uniform', label: 'Uniform' },
                { value: 'rects', label: 'Rectangles' },
              ]}
            />
            <Segmented
              label="Items"
              value={String(count)}
              onChange={(v) => setCount(Number(v))}
              options={COUNTS.map((c) => ({ value: String(c), label: c >= 1000 ? `${c / 1000}k` : String(c) }))}
            />
            <button type="button" className="button" onClick={() => setSeed((s) => s + 1)}>
              New random data
            </button>
          </Panel>
          <Panel title="Tree">
            <Segmented
              label="Load with"
              value={mode}
              onChange={setMode}
              options={[
                { value: 'bulk', label: 'BulkLoad (OMT)' },
                { value: 'insert', label: 'Insert one by one' },
              ]}
            />
            <Slider label="maxEntries per node" value={maxEntries} min={4} max={32} onChange={setMaxEntries} />
            <Toggle label="Draw items" checked={showItems} onChange={setShowItems} />
          </Panel>
          <Panel title="Result">
            <Stats
              items={[
                ['Items', built ? int(built.items.length / 4) : '…'],
                ['Tree height', built ? built.height : '…'],
                ['Nodes', built ? int(built.nodes.length) : '…'],
                ['Last build', built ? ms(built.buildMs) : '…'],
              ]}
            />
            <div className="legend">
              {Array.from({ length: levels }, (_, i) => (
                <span key={i}>
                  <i style={{ background: LEVEL_COLORS[i % LEVEL_COLORS.length] }} />
                  {i === 0 ? 'leaf' : i === levels - 1 ? 'root' : `level ${i + 1}`}
                </span>
              ))}
            </div>
          </Panel>
        </>
      }
    />
  );
}
