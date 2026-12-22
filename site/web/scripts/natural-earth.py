# Builds src/data/world.json from two Natural Earth GeoJSON files (public domain):
#   https://github.com/nvkelso/natural-earth-vector/blob/master/geojson/ne_50m_populated_places_simple.geojson
#   https://github.com/nvkelso/natural-earth-vector/blob/master/geojson/ne_110m_land.geojson
# Usage: python natural-earth.py <folder with both files> ../src/data/world.json

import json, sys
src, out = sys.argv[1], sys.argv[2]
places = json.load(open(src + '/ne_50m_populated_places_simple.geojson', encoding='utf-8'))
land = json.load(open(src + '/ne_110m_land.geojson', encoding='utf-8'))
cities = []
for f in places['features']:
    p = f['properties']
    lon, lat = f['geometry']['coordinates'][:2]
    cities.append([p['name'], p.get('adm0name') or '', int(p.get('pop_max') or 0), round(lon, 3), round(lat, 3)])
cities.sort(key=lambda c: -c[2])
rings = []
for f in land['features']:
    g = f['geometry']
    polys = [g['coordinates']] if g['type'] == 'Polygon' else g['coordinates']
    for poly in polys:
        for ring in poly[:1]:
            flat = []
            for lon, lat in ring:
                flat += [round(lon, 2), round(lat, 2)]
            rings.append(flat)
doc = {
    'source': 'Natural Earth (public domain): ne_50m_populated_places_simple, ne_110m_land. https://www.naturalearthdata.com/',
    'cities': cities,
    'land': rings,
}
json.dump(doc, open(out, 'w', encoding='utf-8'), ensure_ascii=False, separators=(',', ':'))
print(len(cities), 'cities', len(rings), 'rings', sum(len(r) for r in rings)//2, 'points')
