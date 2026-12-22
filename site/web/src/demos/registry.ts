import type { ComponentType } from 'react';
import { CollisionDemo } from './CollisionDemo';
import { GeoDemo } from './GeoDemo';
import { KnnDemo } from './KnnDemo';
import { RangeDemo } from './RangeDemo';
import { SweepDemo } from './SweepDemo';
import { TreeDemo } from './TreeDemo';

export interface Demo {
  id: string;
  title: string;
  summary: string;
  code: string;
  Component: ComponentType;
}

export const DEMOS: readonly Demo[] = [
  {
    id: 'structure',
    title: 'Tree structure',
    summary:
      'An R-tree groups nearby items under shared bounding boxes, level by level. Compare a bulk-loaded tree (OMT packing) with one grown by single inserts, and see how maxEntries changes its shape.',
    code: `var tree = new RBush<Box>(maxEntries: 9);

tree.BulkLoad(boxes);   // fast, well-packed
// or grow it one item at a time
foreach (var box in boxes) tree.Insert(box);

var root = tree.Root;   // Node: Envelope, Height, Children, Items

RBushStats stats = tree.GetStats();  // height, nodes, leaves, fill ratio`,
    Component: TreeDemo,
  },
  {
    id: 'range',
    title: 'Range search',
    summary:
      'The classic use: find everything in a viewport, a selection box, or a map tile. The tree skips whole branches whose boxes miss the window, which is why it beats a linear scan by orders of magnitude.',
    code: `var window = new Envelope(minX, minY, maxX, maxY);

IReadOnlyList<Box> touching = tree.Search(window);
IReadOnlyList<Box> inside   = tree.SearchContained(window);

// Allocation-free variants for hot paths
tree.Search(window, results);
bool any  = tree.Any(window);
int count = tree.SearchCount(window);`,
    Component: RangeDemo,
  },
  {
    id: 'knn',
    title: 'Nearest neighbours',
    summary:
      'Find the k closest items to a point: the nearest stores, the closest units, snapping to geometry. Optionally cap the search radius with maxDistance.',
    code: `IReadOnlyList<Box> nearest = tree.Knn(
    k: 10,
    x: pointer.X,
    y: pointer.Y,
    maxDistance: 200,                 // optional
    predicate: b => b.IsSelectable);  // optional`,
    Component: KnnDemo,
  },
  {
    id: 'collisions',
    title: 'Collision detection',
    summary:
      'Broad-phase collision for games and simulations. Keep the tree current as bodies move, then ask it what overlaps each one, so you test only nearby candidates instead of every pair.',
    code: `// Most bodies move every frame: rebuild the packed tree
tree.Clear();
tree.BulkLoad(bodies);

// Only a few move: patch them in place
tree.Update(body, oldEnvelope);

foreach (var body in bodies)
    foreach (var other in tree.Search(body.Envelope))
        if (other != body) Collide(body, other);`,
    Component: CollisionDemo,
  },
  {
    id: 'tuning',
    title: 'Tuning maxEntries',
    summary:
      'maxEntries sets how many entries a node holds before it splits. Sweep it over the same data to see the trade-off between tree height, build time and search time.',
    code: `// maxEntries is the only tuning knob; the default is 9.
var tree = new RBush<Box>(maxEntries: 16);
tree.BulkLoad(boxes);

Console.WriteLine(tree.MaxEntries);         // 16
Console.WriteLine(tree.GetStats().Height);`,
    Component: SweepDemo,
  },
  {
    id: 'cities',
    title: 'World cities (GIS)',
    summary:
      'A GIS layer of 1,251 cities, indexed by longitude and latitude from a plain record through a lambda. Find what is in view, what lies within a radius, and the nearest cities, by great-circle distance.',
    code: `record City(string Name, int Population, double Lon, double Lat);

// No ISpatialData needed: the tree reads envelopes through the lambda.
var tree = RBushFactory.Create(cities, c => new Envelope(c.Lon, c.Lat, c.Lon, c.Lat));

var inView = tree.Search(new Envelope(minLon, minLat, maxLon, maxLat));

// Within a radius: search the enclosing lon/lat box, then check the real distance.
var near = tree.Search(BoxAround(lon, lat, km))
    .Where(c => GreatCircleKm(lon, lat, c.Lon, c.Lat) <= km);`,
    Component: GeoDemo,
  },
];
