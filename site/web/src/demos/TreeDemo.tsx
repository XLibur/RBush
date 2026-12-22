import { useCallback, useEffect, useMemo, useState } from 'react';
import { BarChart } from '../components/Charts';
import { Panel, Segmented, Slider, Stats, Toggle, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas, type WorldPoint } from '../components/WorldCanvas';
import { generate, rng, type Distribution } from '../lib/data';
import { LEVEL_COLORS, drawItems, drawNodes, levelColor } from '../lib/draw';
import { omtStages } from '../lib/omt';
import type { LevelOverlap, Scene, TreeNode, TreeStats } from '../rbush/runtime';
import { useScene } from '../rbush/useRBush';

const COUNTS = [1_000, 10_000, 50_000, 100_000] as const;
type LoadMode = 'bulk' | 'insert';

interface Built {
  items: Float64Array;
  nodes: TreeNode[];
  height: number;
  buildMs: number;
  stats: TreeStats;
  fill: number[];
  overlap: LevelOverlap[];
}

function measure(scene: Scene, items: Float64Array, buildMs: number): Built {
  return {
    items,
    nodes: scene.nodes(),
    height: scene.height,
    buildMs,
    stats: scene.stats(),
    fill: scene.leafFill(),
    overlap: scene.overlap(),
  };
}

export function TreeDemo() {
  const [distribution, setDistribution] = useState<Distribution>('clustered');
  const [count, setCount] = useState<number>(10_000);
  const [maxEntries, setMaxEntries] = useState(9);
  const [mode, setMode] = useState<LoadMode>('bulk');
  const [seed, setSeed] = useState(1);
  const [showItems, setShowItems] = useState(true);
  const [built, setBuilt] = useState<Built | null>(null);
  // 0 shows the finished tree; n > 0 replays the bulk load up to its nth cut.
  const [packStep, setPackStep] = useState(0);
  // The items the tree was bulk-loaded with; clicks add more by Insert, which the replay leaves out.
  const [loaded, setLoaded] = useState<Float64Array | null>(null);
  const scene = useScene(maxEntries);

  useEffect(() => {
    if (!scene) return;
    const items = generate(distribution, count, seed);
    scene.clear();
    const buildMs = mode === 'bulk' ? scene.bulkLoad(items) : scene.insertMany(items);
    setBuilt(measure(scene, items, buildMs));
    setLoaded(items);
    setPackStep(0);
  }, [scene, distribution, count, mode, seed]);

  const stages = useMemo(
    () => (loaded && mode === 'bulk' ? omtStages(loaded, maxEntries) : []),
    [loaded, mode, maxEntries],
  );
  const stage = packStep > 0 ? stages[packStep - 1] : undefined;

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
      setBuilt(measure(scene, items, buildMs));
      setPackStep(0);
    },
    [scene, built],
  );

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, scale: number) => {
      if (!built) return;
      if (showItems) drawItems(ctx, built.items, scale, 'rgba(226, 232, 240, 0.55)', 1.6);
      if (!stage) {
        drawNodes(ctx, built.nodes, scale);
        return;
      }
      // Earlier cuts stay faint, so each new cut reads as a refinement of the last.
      for (let i = 0; i < packStep - 1; i++) {
        const s = stages[i];
        if (s.kind === 'tiles') drawNodes(ctx, s.boxes.map((b) => ({ ...b, height: s.height })), scale, 0.35);
      }
      ctx.save();
      ctx.strokeStyle = levelColor(stage.height);
      ctx.lineWidth = (1 + (stage.height - 1) * 0.7) / scale;
      if (stage.kind === 'strips') ctx.setLineDash([6 / scale, 4 / scale]);
      for (const b of stage.boxes) ctx.strokeRect(b.minX, b.minY, b.maxX - b.minX, b.maxY - b.minY);
      ctx.restore();
    },
    [built, showItems, stage, stages, packStep],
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
          {built && <QualityPanel built={built} />}
          {mode === 'bulk' && stages.length > 0 && (
            <Panel title="How BulkLoad packs">
              <Slider
                label="Step"
                value={packStep}
                min={0}
                max={stages.length}
                format={(v) => (v === 0 ? 'finished tree' : `${v} of ${stages.length}`)}
                onChange={setPackStep}
              />
              <p className="note">
                {stage
                  ? `${stage.label}: ${int(stage.boxes.length)} ${stage.boxes.length === 1 ? stage.kind.slice(0, -1) : stage.kind}.`
                  : 'Step through the cuts. Sorting into strips, then tiles, at every level keeps each node compact and its siblings apart.'}
              </p>
            </Panel>
          )}
        </>
      }
    />
  );
}

function QualityPanel({ built }: { built: Built }) {
  const { stats, fill, overlap } = built;
  const counts = fill.slice(1, stats.maxEntries + 1);
  const labels = counts.map((_, i) => String(i + 1));
  return (
    <Panel title="Tree quality (GetStats)">
      <Stats
        items={[
          ['Leaves', int(stats.leafCount)],
          ['Leaf fill', `${(stats.fillRatio * 100).toFixed(0)}%`],
        ]}
      />
      <BarChart
        values={counts}
        labels={labels}
        ariaLabel="Number of leaves by how many items they hold"
        describe={(i) =>
          i < 0
            ? `Leaves by items held, 1 to ${stats.maxEntries}. BulkLoad packs leaves evenly; Insert leaves them anywhere from 40% to full.`
            : `${int(counts[i])} leaves hold ${i + 1} item${i === 0 ? '' : 's'}.`
        }
      />
      {overlap.length > 0 && (
        <Stats
          items={overlap.map((level) => [
            level.height === 1 ? 'Leaf overlap' : `Level ${level.height} overlap`,
            level.nodeArea > 0 ? `${((level.overlapArea / level.nodeArea) * 100).toFixed(1)}%` : '0%',
          ])}
        />
      )}
      <p className="note">
        Overlap is the area where sibling boxes cover each other, as a share of their total area. A search window there
        has to open both siblings, so less is faster.
      </p>
    </Panel>
  );
}
