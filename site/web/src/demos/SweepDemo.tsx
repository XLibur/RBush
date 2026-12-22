import { useState } from 'react';
import { LineChart, SERIES_COLORS } from '../components/Charts';
import { Panel, Segmented, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WORLD, generate, rng, type Distribution } from '../lib/data';
import type { SweepPoint } from '../rbush/runtime';
import { useScene } from '../rbush/useRBush';

const MAX_ENTRIES = [4, 6, 8, 9, 12, 16, 24, 32];
const COUNTS = [10_000, 20_000, 50_000] as const;
const QUERIES = 1000;
const WINDOW = 60;

export function SweepDemo() {
  const [distribution, setDistribution] = useState<Distribution>('clustered');
  const [count, setCount] = useState<number>(20_000);
  const [points, setPoints] = useState<SweepPoint[] | null>(null);
  const [running, setRunning] = useState(false);
  const scene = useScene(9);

  const run = () => {
    if (!scene) return;
    setRunning(true);
    // Let the button repaint before the sweep blocks the page.
    window.setTimeout(() => {
      const items = generate(distribution, count, 11);
      const random = rng(5);
      const queries = new Float64Array(QUERIES * 4);
      for (let i = 0; i < QUERIES; i++) {
        const x = random() * (WORLD.width - WINDOW);
        const y = random() * (WORLD.height - WINDOW);
        queries.set([x, y, x + WINDOW, y + WINDOW], i * 4);
      }
      setPoints(scene.sweep(items, MAX_ENTRIES, queries));
      setRunning(false);
    }, 30);
  };

  const x = points?.map((p) => p.maxEntries) ?? [];
  const best = points ? points.reduce((a, b) => (b.searchMs < a.searchMs ? b : a)) : null;

  return (
    <DemoFrame
      canvas={
        points ? (
          <div className="charts">
            <LineChart
              title="Build time"
              x={x}
              format={ms}
              series={[
                { name: 'BulkLoad', values: points.map((p) => p.bulkLoadMs) },
                { name: 'Insert', values: points.map((p) => p.insertMs) },
              ]}
            />
            <LineChart
              title={`${int(QUERIES)} searches, ${WINDOW} × ${WINDOW} windows`}
              x={x}
              format={ms}
              series={[{ name: 'Search', values: points.map((p) => p.searchMs) }]}
            />
            <LineChart
              title="Tree height"
              x={x}
              format={(v) => String(Math.round(v))}
              series={[{ name: 'Height', values: points.map((p) => p.height) }]}
            />
            <LineChart
              title="Nodes"
              x={x}
              format={(v) => int(Math.round(v))}
              series={[{ name: 'Nodes', values: points.map((p) => p.nodeCount) }]}
            />
            <div className="wide">
              <SweepTable points={points} />
            </div>
          </div>
        ) : (
          <div className="charts">
            <p className="note wide">
              Run the sweep to build the same items into one tree per maxEntries value and time each, inside .NET.
            </p>
          </div>
        )
      }
      hint="Small nodes make a tall tree with many nodes; large nodes make each node slower to scan. The default, 9, sits near the bottom of the search curve for most data."
      controls={
        <>
          <Panel title="Sweep maxEntries">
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
              options={COUNTS.map((c) => ({ value: String(c), label: `${c / 1000}k` }))}
            />
            <button type="button" className="button" onClick={run} disabled={!scene || running}>
              {running ? 'Running…' : `Run for maxEntries ${MAX_ENTRIES.join(', ')}`}
            </button>
            {best && (
              <p className="note">
                Fastest search here: maxEntries {best.maxEntries} ({ms(best.searchMs)}). Timings in the browser are
                noisy; run it twice before reading much into small gaps.
              </p>
            )}
            <div className="legend">
              <span>
                <i style={{ background: SERIES_COLORS[0] }} />
                BulkLoad, or the only series
              </span>
              <span>
                <i style={{ background: SERIES_COLORS[1] }} />
                Insert
              </span>
            </div>
          </Panel>
        </>
      }
    />
  );
}

function SweepTable({ points }: { points: SweepPoint[] }) {
  return (
    <table className="sweep-table">
      <thead>
        <tr>
          <th>maxEntries</th>
          <th>BulkLoad</th>
          <th>Insert</th>
          <th>Search</th>
          <th>Height</th>
          <th>Nodes</th>
        </tr>
      </thead>
      <tbody>
        {points.map((p) => (
          <tr key={p.maxEntries}>
            <td>{p.maxEntries}</td>
            <td>{ms(p.bulkLoadMs)}</td>
            <td>{ms(p.insertMs)}</td>
            <td>{ms(p.searchMs)}</td>
            <td>{p.height}</td>
            <td>{int(p.nodeCount)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
