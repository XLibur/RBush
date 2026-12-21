import { useCallback, useEffect, useRef } from 'react';
import { WORLD } from '../lib/data';

export interface WorldPoint {
  x: number;
  y: number;
}

/** `scale` is screen pixels per world unit, for keeping line widths constant on screen. */
export type DrawFn = (ctx: CanvasRenderingContext2D, scale: number) => void;

interface Props {
  draw: DrawFn;
  onPointerDown?: (p: WorldPoint, e: React.PointerEvent) => void;
  onPointerMove?: (p: WorldPoint, e: React.PointerEvent) => void;
  onPointerUp?: (p: WorldPoint, e: React.PointerEvent) => void;
  onPointerLeave?: () => void;
  cursor?: string;
}

/** A canvas whose drawing context works in WORLD coordinates and repaints whenever `draw` changes or it resizes. */
export function WorldCanvas({ draw, onPointerDown, onPointerMove, onPointerUp, onPointerLeave, cursor }: Props) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const drawRef = useRef(draw);
  drawRef.current = draw;

  const paint = useCallback(() => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext('2d');
    if (!canvas || !ctx) return;
    const dpr = window.devicePixelRatio || 1;
    const cssWidth = canvas.clientWidth;
    const pxWidth = Math.round(cssWidth * dpr);
    const pxHeight = Math.round((cssWidth * WORLD.height * dpr) / WORLD.width);
    if (canvas.width !== pxWidth || canvas.height !== pxHeight) {
      canvas.width = pxWidth;
      canvas.height = pxHeight;
    }
    const scale = cssWidth / WORLD.width;
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    ctx.setTransform(scale * dpr, 0, 0, scale * dpr, 0, 0);
    drawRef.current(ctx, scale);
  }, []);

  useEffect(() => {
    const id = requestAnimationFrame(paint);
    return () => cancelAnimationFrame(id);
  }, [draw, paint]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const observer = new ResizeObserver(() => paint());
    observer.observe(canvas);
    return () => observer.disconnect();
  }, [paint]);

  const toWorld = (e: React.PointerEvent): WorldPoint => {
    const rect = e.currentTarget.getBoundingClientRect();
    const scale = WORLD.width / rect.width;
    return { x: (e.clientX - rect.left) * scale, y: (e.clientY - rect.top) * scale };
  };

  return (
    <canvas
      ref={canvasRef}
      className="world"
      style={{ cursor }}
      onPointerDown={(e) => {
        e.currentTarget.setPointerCapture(e.pointerId);
        onPointerDown?.(toWorld(e), e);
      }}
      onPointerMove={(e) => onPointerMove?.(toWorld(e), e)}
      onPointerUp={(e) => onPointerUp?.(toWorld(e), e)}
      onPointerLeave={onPointerLeave}
    />
  );
}
