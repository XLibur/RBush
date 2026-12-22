import { useEffect, useState } from 'react';
import { GeoScene, loadRBush, Scene } from './runtime';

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

/** A GeoScene over `flat` (lon, lat, population per city). Null while .NET boots or before data arrives. */
export function useGeoScene(flat: Float64Array | null): GeoScene | null {
  const [scene, setScene] = useState<GeoScene | null>(null);

  useEffect(() => {
    if (!flat) return;
    let created: GeoScene | undefined;
    let cancelled = false;
    loadRBush().then((api) => {
      if (cancelled) return;
      created = new GeoScene(api, flat);
      setScene(created);
    });
    return () => {
      cancelled = true;
      created?.dispose();
      setScene(null);
    };
  }, [flat]);

  return scene;
}
