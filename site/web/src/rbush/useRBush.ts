import { useEffect, useState } from 'react';
import { loadRBush, Scene } from './runtime';

/** A fresh Scene for the component's lifetime, rebuilt when maxEntries changes. Null while .NET boots. */
export function useScene(maxEntries = 9): Scene | null {
  const [scene, setScene] = useState<Scene | null>(null);

  useEffect(() => {
    let created: Scene | undefined;
    let cancelled = false;
    loadRBush().then((api) => {
      if (cancelled) return;
      created = new Scene(api, maxEntries);
      setScene(created);
    });
    return () => {
      cancelled = true;
      created?.dispose();
      setScene(null);
    };
  }, [maxEntries]);

  return scene;
}
