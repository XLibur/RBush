import { useCallback, useEffect, useMemo, useState } from 'react';
import { Panel, Segmented, Slider, Stats, Toggle, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas, type WorldPoint } from '../components/WorldCanvas';
import { WORLD, generate, normalize, rng, type Distribution } from '../lib/data';
import { TRACE_COLORS, drawItems, drawNodes, drawSearchTrace, drawSelected, strokeRect } from '../lib/draw';
import type { Rect, SearchComparison } from '../rbush/runtime';
import { useScene } from '../rbush/useRBush';

type Mode = 'intersects' | 'contained';

const QUERIES = 1000;

export function RangeDemo() {
  const [distribution, setDistribution] = useState<Distribution>('rects');
  const [count, setCount] = useState(10_000);
  const [mode, setMode] = useState<Mode>('intersects');
  const [showNodes, setShowNodes] = useState(false);
  const [showTrace, setShowTrace] = useState(true);
  const [windowSize, setWindowSize] = useState(100);
  const [selection, setSelection] = useState<Rect>({ minX: 600, minY: 340, maxX: 1000, maxY: 660 });
  const [anchor, setAnchor] = useState<WorldPoint | null>(null);
  const [bench, setBench] = useState<SearchComparison | null>(null);
  const scene = useScene(9);

  const items = useMemo(() => generate(distribution, count, 7), [distribution, count]);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    if (!scene) return;
    scene.clear();
    scene.bulkLoad(items);
    setBench(null);
    setVersion((v) => v + 1);
  }, [scene, items]);

  const result = useMemo(() => {
    if (!scene || version === 0) return null;
    const start = performance.now();
    const ids = mode === 'intersects' ? scene.search(selection) : scene.searchContained(selection);
    const elapsed = performance.now() - start;
    // SearchContained prunes with the same intersect test, so one trace serves both.
    const trace = scene.searchTrace(selection);
    let opened = 0;
    for (const n of trace) if (n.outcome !== 'skipped') opened++;
    return { ids, elapsed, trace, opened, skipped: trace.length - opened };
  }, [scene, version, selection, mode]);

  const nodeCount = useMemo(() => (scene && version ? scene.stats().nodeCount : 0), [scene, version]);

  const nodes = useMemo(() => (scene && showNodes && version ? scene.nodes() : []), [scene, showNodes, version]);

  const runBenchmark = () => {
    if (!scene) return;
    const random = rng(windowSize);
    const queries = new Float64Array(QUERIES * 4);
    for (let i = 0; i < QUERIES; i++) {
      const x = random() * (WORLD.width - windowSize);
      const y = random() * (WORLD.height - windowSize);
      queries.set([x, y, x + windowSize, y + windowSize], i * 4);
    }
    setBench(scene.compareSearch(queries));
  };

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, scale: number) => {
      drawItems(ctx, items, scale, 'rgba(148, 163, 184, 0.45)');
      if (showNodes) drawNodes(ctx, nodes, scale, 0.5);
      if (showTrace && result) drawSearchTrace(ctx, result.trace, scale);
      if (result) drawSelected(ctx, items, result.ids, scale, mode === 'intersects' ? '#f472b6' : '#a3e635');
      ctx.fillStyle = 'rgba(56, 189, 248, 0.08)';
      ctx.fillRect(selection.minX, selection.minY, selection.maxX - selection.minX, selection.maxY - selection.minY);
      strokeRect(ctx, selection, scale, '#38bdf8', true);
    },
    [items, nodes, result, selection, showNodes, showTrace, mode],
  );

  return (
    <DemoFrame
      canvas={
        <WorldCanvas
          draw={draw}
          cursor="crosshair"
          onPointerDown={(p) => {
            setAnchor(p);
            setSelection(normalize(p, p));
          }}
          onPointerMove={(p) => anchor && setSelection(normalize(anchor, p))}
          onPointerUp={() => setAnchor(null)}
        />
      }
      hint="Drag a window. Search() returns everything that touches it; SearchContained() only what lies fully inside. A node whose box misses the window is skipped with everything under it."
      controls={
        <>
          <Panel title="Query">
            <Segmented
              label="Method"
              value={mode}
              onChange={setMode}
              options={[
                { value: 'intersects', label: 'Search' },
                { value: 'contained', label: 'SearchContained' },
              ]}
            />
            <Stats
              items={[
                ['Matches', result ? int(result.ids.length) : '…'],
                ['Query time', result ? ms(result.elapsed) : '…'],
                ['Nodes opened', result ? `${int(result.opened)} of ${int(nodeCount)}` : '…'],
                ['Nodes skipped', result ? int(result.skipped) : '…'],
              ]}
            />
            <Toggle label="Show which nodes the search opens" checked={showTrace} onChange={setShowTrace} />
            {showTrace && (
              <div className="legend">
                <span>
                  <i style={{ background: TRACE_COLORS.hits }} />
                  opened, has matches
                </span>
                <span>
                  <i style={{ background: TRACE_COLORS.visited }} />
                  opened
                </span>
                <span>
                  <i className="dashed" style={{ borderColor: TRACE_COLORS.skipped }} />
                  skipped: box misses the window
                </span>
              </div>
            )}
            <Toggle label="Show all tree nodes" checked={showNodes} onChange={setShowNodes} />
          </Panel>
          <Panel title="Dataset">
            <Segmented
              label="Distribution"
              value={distribution}
              onChange={setDistribution}
              options={[
                { value: 'rects', label: 'Rectangles' },
                { value: 'clustered', label: 'Clustered' },
                { value: 'uniform', label: 'Uniform' },
              ]}
            />
            <Slider label="Items" value={count} min={1000} max={100_000} step={1000} format={int} onChange={setCount} />
          </Panel>
          <Panel title="Tree vs. linear scan">
            <Slider label="Window size" value={windowSize} min={10} max={600} step={10} onChange={setWindowSize} />
            <button type="button" className="button" onClick={runBenchmark} disabled={!scene}>
              Run {int(QUERIES)} random queries
            </button>
            {bench && <Comparison bench={bench} />}
          </Panel>
        </>
      }
    />
  );
}

function Comparison({ bench }: { bench: SearchComparison }) {
  const max = Math.max(bench.treeMs, bench.scanMs);
  return (
    <div className="bars">
      <div className="bar">
        <span>RBush</span>
        <i style={{ width: `${(bench.treeMs / max) * 100}%` }} className="tree" />
        <b>{ms(bench.treeMs)}</b>
      </div>
      <div className="bar">
        <span>Scan</span>
        <i style={{ width: `${(bench.scanMs / max) * 100}%` }} className="scan" />
        <b>{ms(bench.scanMs)}</b>
      </div>
      <p className="note">
        {(bench.scanMs / Math.max(bench.treeMs, 1e-6)).toFixed(1)}× faster, {int(bench.hits)} total hits. Timed inside
        .NET with Stopwatch.
      </p>
    </div>
  );
}
