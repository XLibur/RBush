import { useState } from 'react';

// Validated against the dark surface (dataviz validate_palette: lightness, chroma, CVD, contrast).
export const SERIES_COLORS = ['#0ea5e9', '#ec4899'] as const;

/** Vertical bars, one per category, with a hover readout. */
export function BarChart({
  values,
  labels,
  describe,
  ariaLabel,
}: {
  values: number[];
  labels: string[];
  describe: (index: number) => string;
  ariaLabel: string;
}) {
  const [hover, setHover] = useState<number | null>(null);
  const width = 260;
  const height = 96;
  const max = Math.max(1, ...values);
  const slot = width / values.length;
  const bar = Math.max(2, slot - 2);
  return (
    <div className="chart">
      <svg viewBox={`0 0 ${width} ${height + 16}`} role="img" aria-label={ariaLabel} onMouseLeave={() => setHover(null)}>
        <line x1={0} x2={width} y1={height} y2={height} className="axis" />
        {values.map((v, i) => {
          const h = (v / max) * (height - 4);
          return (
            <g key={labels[i]} onMouseEnter={() => setHover(i)}>
              <rect x={i * slot} y={0} width={slot} height={height} fill="transparent" />
              <path
                d={roundedTop(i * slot + (slot - bar) / 2, height - h, bar, h, Math.min(4, bar / 2))}
                fill={SERIES_COLORS[0]}
                opacity={hover === null || hover === i ? 1 : 0.45}
              />
            </g>
          );
        })}
        <text x={0} y={height + 13} className="tick">
          {labels[0]}
        </text>
        <text x={width} y={height + 13} className="tick" textAnchor="end">
          {labels[labels.length - 1]}
        </text>
      </svg>
      <p className="note">{hover === null ? describe(-1) : describe(hover)}</p>
    </div>
  );
}

export interface Series {
  name: string;
  values: number[];
}

/** One measure against maxEntries; two series at most, each named at its line's end. */
export function LineChart({
  title,
  x,
  series,
  format,
}: {
  title: string;
  x: number[];
  series: Series[];
  format: (v: number) => string;
}) {
  const [hover, setHover] = useState<number | null>(null);
  const width = 460;
  const height = 170;
  const pad = { left: 52, right: 74, top: 12, bottom: 26 };
  const plotW = width - pad.left - pad.right;
  const plotH = height - pad.top - pad.bottom;
  const max = Math.max(...series.flatMap((s) => s.values)) * 1.08 || 1;
  const sx = (i: number) => pad.left + (x.length > 1 ? (i / (x.length - 1)) * plotW : plotW / 2);
  const sy = (v: number) => pad.top + plotH - (v / max) * plotH;
  const ticks = [0, max / 2, max];
  return (
    <figure className="chart line-chart">
      <figcaption>{title}</figcaption>
      <svg
        viewBox={`0 0 ${width} ${height}`}
        role="img"
        aria-label={title}
        onMouseLeave={() => setHover(null)}
        onMouseMove={(e) => {
          const box = e.currentTarget.getBoundingClientRect();
          const px = ((e.clientX - box.left) / box.width) * width;
          const i = Math.round(((px - pad.left) / plotW) * (x.length - 1));
          setHover(i >= 0 && i < x.length ? i : null);
        }}
      >
        {ticks.map((t) => (
          <g key={t}>
            <line x1={pad.left} x2={pad.left + plotW} y1={sy(t)} y2={sy(t)} className="grid" />
            <text x={pad.left - 6} y={sy(t) + 4} className="tick" textAnchor="end">
              {format(t)}
            </text>
          </g>
        ))}
        {x.map((v, i) => (
          <text key={v} x={sx(i)} y={height - 8} className="tick" textAnchor="middle">
            {v}
          </text>
        ))}
        {hover !== null && <line x1={sx(hover)} x2={sx(hover)} y1={pad.top} y2={pad.top + plotH} className="crosshair" />}
        {series.map((s, si) => (
          <g key={s.name}>
            <polyline
              points={s.values.map((v, i) => `${sx(i)},${sy(v)}`).join(' ')}
              fill="none"
              stroke={SERIES_COLORS[si]}
              strokeWidth={2}
              strokeLinejoin="round"
            />
            {s.values.map((v, i) => (
              <circle
                key={x[i]}
                cx={sx(i)}
                cy={sy(v)}
                r={hover === i ? 5 : 3.5}
                fill={SERIES_COLORS[si]}
                stroke="var(--surface)"
                strokeWidth={2}
              />
            ))}
            {series.length > 1 && (
              <text x={sx(x.length - 1) + 8} y={sy(s.values[s.values.length - 1]) + 4} className="series-label">
                {s.name}
              </text>
            )}
          </g>
        ))}
      </svg>
      <p className="note readout">
        {hover === null
          ? 'Hover for values.'
          : `maxEntries ${x[hover]}: ${series.map((s) => `${series.length > 1 ? `${s.name} ` : ''}${format(s.values[hover])}`).join(', ')}`}
      </p>
    </figure>
  );
}

function roundedTop(x: number, y: number, w: number, h: number, r: number) {
  if (h <= 0) return '';
  const rr = Math.min(r, h);
  return `M${x},${y + h}V${y + rr}Q${x},${y} ${x + rr},${y}H${x + w - rr}Q${x + w},${y} ${x + w},${y + rr}V${y + h}Z`;
}
