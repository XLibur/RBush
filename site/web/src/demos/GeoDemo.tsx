import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Panel, Segmented, Slider, Stats, Toggle, int } from '../components/Controls';
import { DemoFrame } from '../components/DemoFrame';
import { WorldCanvas, type WorldPoint } from '../components/WorldCanvas';
import { WORLD } from '../lib/data';
import { MAP_WIDTH, circle, distanceKm, greatCircle, mapX, mapY, toLat, toLon } from '../lib/geo';
import type { GeoBox } from '../rbush/runtime';
import { useGeoScene } from '../rbush/useRBush';

/** [name, country, population, lon, lat], largest population first, so a lower id is a bigger city. */
type CityRow = [string, string, number, number, number];
interface WorldData {
  source: string;
  cities: CityRow[];
  land: number[][];
}

type Mode = 'within' | 'nearest';

interface View {
  cx: number;
  cy: number;
  zoom: number;
}

const HOME: View = { cx: WORLD.width / 2, cy: WORLD.height / 2, zoom: 1 };
const COLORS = { match: '#a3e635', candidate: '#facc15', flat: '#f472b6', point: '#38bdf8' } as const;
const POPULATIONS = [
  { value: '0', label: 'Any' },
  { value: '1000000', label: '1M+' },
  { value: '5000000', label: '5M+' },
] as const;
const PRESETS = [
  { name: 'Reykjavík', lon: -21.9, lat: 64.15 },
  { name: 'Suva, Fiji', lon: 178.44, lat: -18.14 },
  { name: 'Singapore', lon: 103.85, lat: 1.29 },
  { name: 'Ushuaia', lon: -68.3, lat: -54.8 },
] as const;
// Map copies to the left and right, so shapes that cross the 180th meridian show at both edges.
const WRAPS = [-MAP_WIDTH, 0, MAP_WIDTH];

export function GeoDemo() {
  const [data, setData] = useState<WorldData | null>(null);
  const [mode, setMode] = useState<Mode>('within');
  const [radius, setRadius] = useState(1500);
  const [k, setK] = useState(5);
  const [minPopulation, setMinPopulation] = useState('0');
  const [point, setPoint] = useState({ lon: 2.35, lat: 48.86 });
  const [view, setView] = useState<View>(HOME);
  const [labels, setLabels] = useState(true);
  const [hover, setHover] = useState<number | null>(null);
  const drag = useRef<{ start: WorldPoint; view: View; moved: boolean } | null>(null);
  const frame = useRef<HTMLDivElement>(null);

  useEffect(() => {
    void import('../data/world.json').then((m) => setData(m.default as unknown as WorldData));
  }, []);

  const flat = useMemo(() => {
    if (!data) return null;
    const f = new Float64Array(data.cities.length * 3);
    data.cities.forEach(([, , pop, lon, lat], i) => f.set([lon, lat, pop], i * 3));
    return f;
  }, [data]);
  const scene = useGeoScene(flat);

  // Screen (WORLD canvas) to map coordinates, and back.
  const toMap = useCallback(
    (p: WorldPoint) => ({
      x: (p.x - WORLD.width / 2) / view.zoom + view.cx,
      y: (p.y - WORLD.height / 2) / view.zoom + view.cy,
    }),
    [view],
  );

  const viewport = useMemo<GeoBox>(() => {
    const a = toMap({ x: 0, y: 0 });
    const b = toMap({ x: WORLD.width, y: WORLD.height });
    const clampLon = (v: number) => Math.max(-180, Math.min(180, v));
    const clampLat = (v: number) => Math.max(-90, Math.min(90, v));
    return {
      minLon: clampLon(toLon(a.x)),
      maxLon: clampLon(toLon(b.x)),
      minLat: clampLat(toLat(b.y)),
      maxLat: clampLat(toLat(a.y)),
    };
  }, [toMap]);

  const visible = useMemo(() => (scene ? Array.from(scene.search(viewport)).sort((a, b) => a - b) : []), [scene, viewport]);

  const minPop = Number(minPopulation);
  const query = useMemo(() => {
    if (!scene) return null;
    if (mode === 'within') return { kind: 'within' as const, ...scene.within(point.lon, point.lat, radius) };
    return {
      kind: 'nearest' as const,
      exact: scene.nearestExact(point.lon, point.lat, k, minPop),
      flat: scene.knnFlat(point.lon, point.lat, k, minPop),
    };
  }, [scene, mode, point, radius, k, minPop]);

  const listed = useMemo(() => {
    if (!data || !query) return [];
    const ids = query.kind === 'within' ? query.matches : query.exact;
    return ids
      .map((id) => ({ id, km: distanceKm(point.lon, point.lat, data.cities[id][3], data.cities[id][4]) }))
      .sort((a, b) => a.km - b.km);
  }, [data, query, point]);

  // Zoom with the wheel about the pointer; React's onWheel is passive, so listen directly.
  useEffect(() => {
    const el = frame.current;
    if (!el) return;
    const onWheel = (e: WheelEvent) => {
      const canvas = el.querySelector('canvas');
      if (!canvas || e.target !== canvas) return;
      e.preventDefault();
      const rect = canvas.getBoundingClientRect();
      const p = { x: ((e.clientX - rect.left) / rect.width) * WORLD.width, y: ((e.clientY - rect.top) / rect.width) * WORLD.width };
      setView((v) => zoomAbout(v, p, e.deltaY < 0 ? 1.25 : 0.8));
    };
    el.addEventListener('wheel', onWheel, { passive: false });
    return () => el.removeEventListener('wheel', onWheel);
  }, []);

  const draw = useCallback(
    (ctx: CanvasRenderingContext2D, baseScale: number) => {
      ctx.fillStyle = '#0a1224';
      ctx.fillRect(0, 0, WORLD.width, WORLD.height);
      if (!data) return;
      const scale = baseScale * view.zoom;
      ctx.save();
      ctx.translate(WORLD.width / 2, WORLD.height / 2);
      ctx.scale(view.zoom, view.zoom);
      ctx.translate(-view.cx, -view.cy);

      drawGraticule(ctx, scale);
      ctx.fillStyle = '#17223d';
      ctx.strokeStyle = '#2c3b60';
      ctx.lineWidth = 1 / scale;
      for (const ring of data.land) {
        ctx.beginPath();
        for (let i = 0; i < ring.length; i += 2) {
          const x = mapX(ring[i]);
          const y = mapY(ring[i + 1]);
          if (i === 0) ctx.moveTo(x, y);
          else ctx.lineTo(x, y);
        }
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }

      // Every city in view, sized by population.
      ctx.fillStyle = 'rgba(203, 213, 225, 0.75)';
      for (const id of visible) {
        const c = data.cities[id];
        dot(ctx, mapX(c[3]), mapY(c[4]), cityRadius(c[2]) / scale);
      }

      if (query?.kind === 'within') {
        ctx.save();
        ctx.setLineDash([6 / scale, 4 / scale]);
        ctx.strokeStyle = COLORS.candidate;
        ctx.lineWidth = 1.5 / scale;
        for (const b of query.boxes) {
          ctx.strokeRect(mapX(b.minLon), mapY(b.maxLat), (b.maxLon - b.minLon) * (MAP_WIDTH / 360), (b.maxLat - b.minLat) * (MAP_WIDTH / 360));
        }
        ctx.restore();
        polyline(ctx, circle(point.lon, point.lat, radius), COLORS.match, 2 / scale, 'rgba(163, 230, 53, 0.08)');
        const matched = new Set(query.matches);
        ctx.fillStyle = COLORS.candidate;
        for (const id of query.candidates) {
          if (!matched.has(id)) dot(ctx, mapX(data.cities[id][3]), mapY(data.cities[id][4]), 3.5 / scale);
        }
        ctx.fillStyle = COLORS.match;
        for (const id of query.matches) dot(ctx, mapX(data.cities[id][3]), mapY(data.cities[id][4]), 4 / scale);
      }

      if (query?.kind === 'nearest') {
        const exact = new Set(query.exact);
        for (const id of query.exact) {
          const c = data.cities[id];
          polyline(ctx, greatCircle(point.lon, point.lat, c[3], c[4]), COLORS.match, 1.5 / scale);
        }
        ctx.fillStyle = COLORS.match;
        for (const id of query.exact) dot(ctx, mapX(data.cities[id][3]), mapY(data.cities[id][4]), 4.5 / scale);
        ctx.strokeStyle = COLORS.flat;
        ctx.lineWidth = 2 / scale;
        for (const id of query.flat) {
          if (exact.has(id)) continue;
          const c = data.cities[id];
          ctx.beginPath();
          ctx.arc(mapX(c[3]), mapY(c[4]), 7 / scale, 0, Math.PI * 2);
          ctx.stroke();
        }
      }

      if (labels) drawLabels(ctx, data, visible, scale, view);

      ctx.fillStyle = COLORS.point;
      for (const w of WRAPS) dot(ctx, mapX(point.lon) + w, mapY(point.lat), 5 / scale);

      if (hover !== null) {
        const c = data.cities[hover];
        ctx.strokeStyle = '#fff';
        ctx.lineWidth = 1.5 / scale;
        ctx.beginPath();
        ctx.arc(mapX(c[3]), mapY(c[4]), 6 / scale, 0, Math.PI * 2);
        ctx.stroke();
      }
      ctx.restore();
    },
    [data, view, visible, query, point, radius, labels, hover],
  );

  const onDown = (p: WorldPoint) => {
    drag.current = { start: p, view, moved: false };
  };
  const onMove = (p: WorldPoint) => {
    const d = drag.current;
    if (d) {
      const dx = p.x - d.start.x;
      const dy = p.y - d.start.y;
      if (Math.hypot(dx, dy) > 6) d.moved = true;
      if (d.moved) setView(clampView({ ...d.view, cx: d.view.cx - dx / d.view.zoom, cy: d.view.cy - dy / d.view.zoom }));
      return;
    }
    setHover(data ? nearestVisible(data, visible, toMap(p), 10 / view.zoom) : null);
  };
  const onUp = (p: WorldPoint) => {
    const d = drag.current;
    drag.current = null;
    if (!d || d.moved) return;
    const m = toMap(p);
    setPoint({ lon: Math.max(-180, Math.min(180, toLon(m.x))), lat: Math.max(-89.9, Math.min(89.9, toLat(m.y))) });
  };

  const hovered = hover !== null && data ? data.cities[hover] : null;
  const exactSet = query?.kind === 'nearest' ? new Set(query.exact) : null;
  const flatAgrees = query?.kind === 'nearest' ? query.flat.filter((id) => exactSet?.has(id)).length : 0;

  return (
    <DemoFrame
      canvas={
        <div ref={frame} className="geo-frame">
          <WorldCanvas draw={draw} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerLeave={() => setHover(null)} cursor="crosshair" />
          {hovered && (
            <div className="geo-tip">
              <b>{hovered[0]}</b> {hovered[1]}
              <br />
              {int(hovered[2])} people
            </div>
          )}
        </div>
      }
      hint={
        <>
          Click to place the point; drag to pan, scroll to zoom. The map draws only what Search(viewport) returns.
          {data && <span className="source"> Data: {data.source}</span>}
        </>
      }
      controls={
        <>
          <Panel title="Query">
            <Segmented
              label="Method"
              value={mode}
              onChange={setMode}
              options={[
                { value: 'within', label: 'Within a radius' },
                { value: 'nearest', label: 'Nearest cities' },
              ]}
            />
            {mode === 'within' ? (
              <>
                <Slider label="Radius" value={radius} min={100} max={4000} step={50} format={(v) => `${int(v)} km`} onChange={setRadius} />
                {query?.kind === 'within' && (
                  <Stats
                    items={[
                      [`Box search${query.boxes.length > 1 ? ` (${query.boxes.length} boxes)` : ''}`, int(query.candidates.length)],
                      ['Within radius', int(query.matches.length)],
                    ]}
                  />
                )}
                <div className="legend">
                  <span>
                    <i className="dashed" style={{ borderColor: COLORS.candidate }} />
                    box searched; amber dots fell outside the circle
                  </span>
                  <span>
                    <i style={{ background: COLORS.match }} />
                    within the radius
                  </span>
                </div>
                <p className="note">
                  An R-tree searches boxes, not circles. The box is widened toward the poles, because a degree of
                  longitude shrinks there, and split in two where it crosses the 180th meridian. Each candidate's
                  great-circle distance then decides.
                </p>
              </>
            ) : (
              <>
                <Slider label="k (cities)" value={k} min={1} max={20} onChange={setK} />
                <Segmented label="Population" value={minPopulation} onChange={setMinPopulation} options={POPULATIONS} />
                {query?.kind === 'nearest' && (
                  <Stats
                    items={[
                      ['Nearest found', int(query.exact.length)],
                      ['Flat Knn agrees', `${flatAgrees} of ${query.exact.length}`],
                    ]}
                  />
                )}
                <div className="legend">
                  <span>
                    <i style={{ background: COLORS.match }} />
                    nearest by great-circle distance
                  </span>
                  <span>
                    <i style={{ background: COLORS.flat }} />
                    flat Knn() picked it instead
                  </span>
                </div>
                <p className="note">
                  Knn() measures in flat lon/lat degrees, which stretch toward the poles and stop at the 180th meridian.
                  The green result searches growing circles instead, using the same tree. Try Reykjavík or Fiji.
                </p>
              </>
            )}
            <div className="presets">
              {PRESETS.map((p) => (
                <button key={p.name} type="button" className="button" onClick={() => setPoint({ lon: p.lon, lat: p.lat })}>
                  {p.name}
                </button>
              ))}
            </div>
          </Panel>
          <Panel title={mode === 'within' ? 'Within the radius' : 'Nearest'}>
            {data && listed.length > 0 ? (
              <ol className="city-list">
                {listed.slice(0, 12).map(({ id, km }) => (
                  <li key={id}>
                    <span>
                      {data.cities[id][0]} <small>{data.cities[id][1]}</small>
                    </span>
                    <b>{int(Math.round(km))} km</b>
                  </li>
                ))}
                {listed.length > 12 && <li className="note">and {int(listed.length - 12)} more</li>}
              </ol>
            ) : (
              <p className="note">{data ? 'No cities.' : 'Loading the map…'}</p>
            )}
          </Panel>
          <Panel title="Map">
            <Stats
              items={[
                ['Cities in view', `${int(visible.length)} of ${data ? int(data.cities.length) : '…'}`],
                ['Zoom', `${view.zoom.toFixed(1)}×`],
              ]}
            />
            <div className="presets">
              <button type="button" className="button" onClick={() => setView((v) => zoomAbout(v, { x: WORLD.width / 2, y: WORLD.height / 2 }, 1.5))}>
                Zoom in
              </button>
              <button type="button" className="button" onClick={() => setView((v) => zoomAbout(v, { x: WORLD.width / 2, y: WORLD.height / 2 }, 1 / 1.5))}>
                Zoom out
              </button>
              <button type="button" className="button" onClick={() => setView(HOME)}>
                Whole world
              </button>
            </div>
            <Toggle label="Label the largest cities in view" checked={labels} onChange={setLabels} />
          </Panel>
        </>
      }
    />
  );
}

function zoomAbout(v: View, p: WorldPoint, factor: number): View {
  const zoom = Math.max(1, Math.min(24, v.zoom * factor));
  const mx = (p.x - WORLD.width / 2) / v.zoom + v.cx;
  const my = (p.y - WORLD.height / 2) / v.zoom + v.cy;
  return clampView({ zoom, cx: mx - (p.x - WORLD.width / 2) / zoom, cy: my - (p.y - WORLD.height / 2) / zoom });
}

// Keeps the view over the map.
function clampView(v: View): View {
  const halfW = WORLD.width / 2 / v.zoom;
  const halfH = WORLD.height / 2 / v.zoom;
  return {
    zoom: v.zoom,
    cx: Math.max(halfW, Math.min(WORLD.width - halfW, v.cx)),
    cy: Math.max(halfH, Math.min(WORLD.height - halfH, v.cy)),
  };
}

const cityRadius = (population: number) => 1 + Math.max(0, Math.log10(Math.max(population, 1)) - 4) * 0.9;

function dot(ctx: CanvasRenderingContext2D, x: number, y: number, r: number) {
  ctx.beginPath();
  ctx.arc(x, y, r, 0, Math.PI * 2);
  ctx.fill();
}

/** Draws unwrapped lon/lat points at each map copy. */
function polyline(ctx: CanvasRenderingContext2D, points: [number, number][], stroke: string, width: number, fill?: string) {
  for (const w of WRAPS) {
    ctx.beginPath();
    points.forEach(([lon, lat], i) => {
      const x = mapX(lon) + w;
      const y = mapY(lat);
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    });
    if (fill) {
      ctx.fillStyle = fill;
      ctx.fill();
    }
    ctx.strokeStyle = stroke;
    ctx.lineWidth = width;
    ctx.stroke();
  }
}

function drawGraticule(ctx: CanvasRenderingContext2D, scale: number) {
  ctx.save();
  ctx.strokeStyle = 'rgba(148, 163, 184, 0.12)';
  ctx.lineWidth = 1 / scale;
  ctx.beginPath();
  for (let lon = -180; lon <= 180; lon += 30) {
    ctx.moveTo(mapX(lon), mapY(90));
    ctx.lineTo(mapX(lon), mapY(-90));
  }
  for (let lat = -90; lat <= 90; lat += 30) {
    ctx.moveTo(mapX(-180), mapY(lat));
    ctx.lineTo(mapX(180), mapY(lat));
  }
  ctx.stroke();
  ctx.restore();
}

// Labels the biggest visible cities first and skips any label that would overlap one already drawn.
function drawLabels(ctx: CanvasRenderingContext2D, data: WorldData, visible: number[], scale: number, view: View) {
  const size = 11 / scale;
  ctx.font = `${size}px Inter, system-ui, sans-serif`;
  ctx.fillStyle = '#e2e8f0';
  ctx.strokeStyle = 'rgba(10, 18, 36, 0.85)';
  ctx.lineWidth = 3 / scale;
  ctx.lineJoin = 'round';
  const taken: [number, number, number, number][] = [];
  const max = Math.round(18 * view.zoom);
  let drawn = 0;
  for (const id of visible) {
    if (drawn >= max) break;
    const c = data.cities[id];
    const x = mapX(c[3]) + 5 / scale;
    const y = mapY(c[4]) + size / 3;
    const w = ctx.measureText(c[0]).width;
    const box: [number, number, number, number] = [x, y - size, x + w, y + 2 / scale];
    if (taken.some((t) => box[0] < t[2] && box[2] > t[0] && box[1] < t[3] && box[3] > t[1])) continue;
    taken.push(box);
    ctx.strokeText(c[0], x, y);
    ctx.fillText(c[0], x, y);
    drawn++;
  }
}

function nearestVisible(data: WorldData, visible: number[], m: { x: number; y: number }, within: number) {
  let best: number | null = null;
  let bestD = within;
  for (const id of visible) {
    const c = data.cities[id];
    const d = Math.hypot(mapX(c[3]) - m.x, mapY(c[4]) - m.y);
    if (d < bestD) {
      bestD = d;
      best = id;
    }
  }
  return best;
}
