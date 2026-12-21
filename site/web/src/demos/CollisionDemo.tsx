import { useCallback, useEffect, useRef, useState } from 'react';
import { Panel, Segmented, Slider, Stats, Toggle, int, ms } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas } from '../components/WorldCanvas';
import { WORLD, rng } from '../lib/data';
import { drawNodes } from '../lib/draw';
import type { TreeNode } from '../rbush/runtime';
import { useScene } from '../rbush/useRBush';

// Per body: x, y, vx, vy, size.
const STRIDE = 5;

type Strategy = 'update' | 'rebuild';

interface Frame {
  bodies: Float64Array;
  colliding: Uint8Array;
  pairs: number;
  moveMs: number;
  queryMs: number;
  nodes: TreeNode[];
}

function spawn(count: number, speed: number, seed: number): Float64Array {
  const random = rng(seed);
  const bodies = new Float64Array(count * STRIDE);
  for (let i = 0; i < count; i++) {
    const size = 6 + random() * 12;
    const angle = random() * Math.PI * 2;
    const v = speed * (0.4 + random() * 0.6);
    bodies.set(
      [random() * (WORLD.width - size), random() * (WORLD.height - size), Math.cos(angle) * v, Math.sin(angle) * v, size],
      i * STRIDE,
    );
  }
  return bodies;
}

function envelopes(bodies: Float64Array, withIds: boolean): Float64Array {
  const n = bodies.length / STRIDE;
  const w = withIds ? 5 : 4;
  const flat = new Float64Array(n * w);
  for (let i = 0; i < n; i++) {
    const b = i * STRIDE;
    const o = i * w;
    if (withIds) flat[o] = i;
    const s = bodies[b + 4];
    flat.set([bodies[b], bodies[b + 1], bodies[b] + s, bodies[b + 1] + s], o + (withIds ? 1 : 0));
  }
  return flat;
}

export function CollisionDemo() {
  const [count, setCount] = useState(1500);
  const [speed, setSpeed] = useState(2);
  const [running, setRunning] = useState(true);
  const [showNodes, setShowNodes] = useState(false);
  const [strategy, setStrategy] = useState<Strategy>('rebuild');
  const [frame, setFrame] = useState<Frame | null>(null);
  const scene = useScene(9);
  const bodiesRef = useRef<Float64Array>(new Float64Array());
  const speedRef = useRef(speed);
  speedRef.current = speed;
  const showNodesRef = useRef(showNodes);
  showNodesRef.current = showNodes;
  const strategyRef = useRef(strategy);
  strategyRef.current = strategy;

  const step = useCallback(
    (advance: boolean) => {
      if (!scene) return;
      const bodies = bodiesRef.current;
      const n = bodies.length / STRIDE;
      if (advance) {
        const factor = speedRef.current / 2;
        for (let i = 0; i < n; i++) {
          const b = i * STRIDE;
          const s = bodies[b + 4];
          bodies[b] += bodies[b + 2] * factor;
          bodies[b + 1] += bodies[b + 3] * factor;
          if (bodies[b] < 0 || bodies[b] + s > WORLD.width) bodies[b + 2] *= -1;
          if (bodies[b + 1] < 0 || bodies[b + 1] + s > WORLD.height) bodies[b + 3] *= -1;
        }
      }
      const start = performance.now();
      scene.moveAll(envelopes(bodies, true), strategyRef.current === 'rebuild');
      const moved = performance.now();
      const pairs = scene.collidingPairs();
      const queryMs = performance.now() - moved;
      const colliding = new Uint8Array(n);
      for (let i = 0; i < pairs.length; i++) colliding[pairs[i]] = 1;
      setFrame({
        bodies,
        colliding,
        pairs: pairs.length / 2,
        moveMs: moved - start,
        queryMs,
        nodes: showNodesRef.current ? scene.nodes() : [],
      });
    },
    [scene],
  );

  useEffect(() => {
    if (!scene) return;
    bodiesRef.current = spawn(count, 2, count);
    scene.clear();
    scene.bulkLoad(envelopes(bodiesRef.current, false));
    step(false);
  }, [scene, count, step]);

  useEffect(() => {
    if (!running || !scene) return;
    let id = requestAnimationFrame(function tick() {
      step(true);
      id = requestAnimationFrame(tick);
    });
    return () => cancelAnimationFrame(id);
  }, [running, scene, step]);

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, scale: number) => {
      if (!frame) return;
      if (showNodes) drawNodes(ctx, frame.nodes, scale, 0.45);
      const { bodies, colliding } = frame;
      for (const hit of [0, 1]) {
        ctx.fillStyle = hit ? '#f472b6' : 'rgba(56, 189, 248, 0.55)';
        ctx.beginPath();
        for (let i = 0; i < colliding.length; i++) {
          if (colliding[i] !== hit) continue;
          const b = i * STRIDE;
          ctx.rect(bodies[b], bodies[b + 1], bodies[b + 4], bodies[b + 4]);
        }
        ctx.fill();
      }
    },
    [frame, showNodes],
  );

  return (
    <DemoFrame
      canvas={<WorldCanvas draw={draw} onPointerDown={() => setRunning((r) => !r)} />}
      hint="Each frame moves every body in the tree, then runs Search() around each one to find overlaps. Click to pause."
      controls={
        <>
          <Panel title="Simulation">
            <Slider label="Bodies" value={count} min={100} max={5000} step={100} format={int} onChange={setCount} />
            <Segmented
              label="Keep the tree current by"
              value={strategy}
              onChange={setStrategy}
              options={[
                { value: 'rebuild', label: 'BulkLoad each frame' },
                { value: 'update', label: 'Update() each body' },
              ]}
            />
            <Slider label="Speed" value={speed} min={0} max={8} step={0.5} onChange={setSpeed} />
            <Toggle label="Show tree nodes" checked={showNodes} onChange={setShowNodes} />
            <button type="button" className="button" onClick={() => setRunning((r) => !r)}>
              {running ? 'Pause' : 'Resume'}
            </button>
          </Panel>
          <Panel title="This frame">
            <Stats
              items={[
                ['Colliding pairs', frame ? int(frame.pairs) : '…'],
                [strategy === 'rebuild' ? 'Rebuild' : 'Update()', frame ? ms(frame.moveMs) : '…'],
                ['Search() × n', frame ? ms(frame.queryMs) : '…'],
                ['Bodies', int(count)],
              ]}
            />
            <p className="note">
              When nearly every body moves each frame, a fresh BulkLoad is cheaper than one Update() per body, and the
              packed tree also makes the searches faster. Switch strategies to compare.
            </p>
            <p className="note">
              A naive all-pairs check would need {int((count * (count - 1)) / 2)} comparisons per frame.
            </p>
          </Panel>
        </>
      }
    />
  );
}
