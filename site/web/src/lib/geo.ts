// Equirectangular projection of the whole world onto the 1600 x 1000 WORLD canvas:
// 360 degrees of longitude across 1600 units, 180 degrees of latitude down 800, centred.
export const MAP_WIDTH = 1600;
export const UNITS_PER_DEGREE = MAP_WIDTH / 360;
const TOP = 100;

export const EARTH_RADIUS_KM = 6371.0088;

export const mapX = (lon: number) => (lon + 180) * UNITS_PER_DEGREE;
export const mapY = (lat: number) => TOP + (90 - lat) * UNITS_PER_DEGREE;
export const toLon = (x: number) => x / UNITS_PER_DEGREE - 180;
export const toLat = (y: number) => 90 - (y - TOP) / UNITS_PER_DEGREE;

const rad = (d: number) => (d * Math.PI) / 180;
const deg = (r: number) => (r * 180) / Math.PI;

export function distanceKm(lon1: number, lat1: number, lon2: number, lat2: number) {
  const dLat = rad(lat2 - lat1);
  const dLon = rad(lon2 - lon1);
  const a = Math.sin(dLat / 2) ** 2 + Math.cos(rad(lat1)) * Math.cos(rad(lat2)) * Math.sin(dLon / 2) ** 2;
  return 2 * EARTH_RADIUS_KM * Math.asin(Math.min(1, Math.sqrt(a)));
}

/** Points on the circle `km` from (lon, lat), as unwrapped [lon, lat] pairs (lon may pass ±180). */
export function circle(lon: number, lat: number, km: number, steps = 120): [number, number][] {
  const d = km / EARTH_RADIUS_KM;
  const φ1 = rad(lat);
  const λ1 = rad(lon);
  const points: [number, number][] = [];
  let previous = lon;
  for (let i = 0; i <= steps; i++) {
    const θ = (i / steps) * 2 * Math.PI;
    const φ2 = Math.asin(Math.sin(φ1) * Math.cos(d) + Math.cos(φ1) * Math.sin(d) * Math.cos(θ));
    const λ2 = λ1 + Math.atan2(Math.sin(θ) * Math.sin(d) * Math.cos(φ1), Math.cos(d) - Math.sin(φ1) * Math.sin(φ2));
    previous = unwrap(deg(λ2), previous);
    points.push([previous, deg(φ2)]);
  }
  return points;
}

/** The great-circle path between two points, as unwrapped [lon, lat] pairs starting at the first. */
export function greatCircle(lon1: number, lat1: number, lon2: number, lat2: number, steps = 48): [number, number][] {
  const a = toVector(lon1, lat1);
  const b = toVector(lon2, lat2);
  const ω = Math.acos(Math.max(-1, Math.min(1, a[0] * b[0] + a[1] * b[1] + a[2] * b[2])));
  if (ω < 1e-9) return [[lon1, lat1]];
  const points: [number, number][] = [];
  let previous = lon1;
  for (let i = 0; i <= steps; i++) {
    const t = i / steps;
    const s1 = Math.sin((1 - t) * ω) / Math.sin(ω);
    const s2 = Math.sin(t * ω) / Math.sin(ω);
    const x = s1 * a[0] + s2 * b[0];
    const y = s1 * a[1] + s2 * b[1];
    const z = s1 * a[2] + s2 * b[2];
    previous = unwrap(deg(Math.atan2(y, x)), previous);
    points.push([previous, deg(Math.atan2(z, Math.hypot(x, y)))]);
  }
  return points;
}

function toVector(lon: number, lat: number): [number, number, number] {
  const φ = rad(lat);
  const λ = rad(lon);
  return [Math.cos(φ) * Math.cos(λ), Math.cos(φ) * Math.sin(λ), Math.sin(φ)];
}

// The equivalent of `lon` (± 360) nearest to `previous`, so a path never jumps across the map.
function unwrap(lon: number, previous: number) {
  let l = lon;
  while (l - previous > 180) l -= 360;
  while (l - previous < -180) l += 360;
  return l;
}
