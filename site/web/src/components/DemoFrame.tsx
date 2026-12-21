import type { ReactNode } from 'react';

export function DemoFrame({ canvas, hint, controls }: { canvas: ReactNode; hint: ReactNode; controls: ReactNode }) {
  return (
    <div className="demo">
      <div className="stage">
        {canvas}
        <p className="hint">{hint}</p>
      </div>
      <aside className="sidebar">{controls}</aside>
    </div>
  );
}
