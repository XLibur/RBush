using RBush;

namespace RBush.Wasm;

// Cities indexed by longitude and latitude (x = lon, y = lat, in degrees).
internal sealed class GeoScene
{
	public const double EarthRadiusKm = 6371.0088;
	private const double KmPerDegree = Math.PI * EarthRadiusKm / 180;

	private readonly City[] _cities;
	private readonly RBush<City, DelegateAccessor<City>> _tree;

	// flat holds lon, lat, population per city; ids are positions in it.
	public GeoScene(ReadOnlySpan<double> flat)
	{
		_cities = new City[flat.Length / 3];
		for (var i = 0; i < _cities.Length; i++)
			_cities[i] = new City(i, flat[i * 3], flat[i * 3 + 1], (int)flat[i * 3 + 2]);

		_tree = RBushFactory.Create(_cities, c => new Envelope(c.Lon, c.Lat, c.Lon, c.Lat));
	}

	public int[] Search(in Envelope viewport) => Ids(_tree.Search(viewport));

	// The cities within km of (lon, lat), in two steps: search the lon/lat boxes that
	// enclose the circle, then keep the candidates whose great-circle distance is in range.
	// Returns [boxCount, box..., candidateCount, candidate ids..., match ids...].
	public double[] Within(double lon, double lat, double km)
	{
		var boxes = EnclosingBoxes(lon, lat, km);
		var candidates = new List<City>();
		foreach (var box in boxes)
			candidates.AddRange(_tree.Search(box));

		var flat = new List<double> { boxes.Count };
		foreach (var b in boxes)
			flat.AddRange([b.MinX, b.MinY, b.MaxX, b.MaxY]);

		flat.Add(candidates.Count);
		foreach (var c in candidates)
			flat.Add(c.Id);

		foreach (var c in candidates)
		{
			if (DistanceKm(lon, lat, c.Lon, c.Lat) <= km)
				flat.Add(c.Id);
		}

		return [.. flat];
	}

	// Knn as is: distance in flat lon/lat degrees, so a degree of longitude counts as much
	// near the poles as at the equator, and the 180th meridian is an edge.
	public int[] KnnFlat(double lon, double lat, int k, int minPopulation) =>
		Ids(_tree.Knn(k, lon, lat, predicate: c => c.Population >= minPopulation));

	// The k nearest by great-circle distance: search ever wider circles until k cities
	// lie inside one. Any city nearer than the kth match is then inside that circle too.
	public int[] NearestExact(double lon, double lat, int k, int minPopulation)
	{
		var matches = new List<(City City, double Km)>();
		for (var km = 250.0; ; km *= 2)
		{
			matches.Clear();
			foreach (var box in EnclosingBoxes(lon, lat, km))
			{
				foreach (var c in _tree.Search(box))
				{
					var d = DistanceKm(lon, lat, c.Lon, c.Lat);
					if (d <= km && c.Population >= minPopulation)
						matches.Add((c, d));
				}
			}

			if (matches.Count >= k || km >= Math.PI * EarthRadiusKm)
				break;
		}

		matches.Sort((a, b) => a.Km.CompareTo(b.Km));
		var ids = new int[Math.Min(k, matches.Count)];
		for (var i = 0; i < ids.Length; i++)
			ids[i] = matches[i].City.Id;
		return ids;
	}

	public static double DistanceKm(double lon1, double lat1, double lon2, double lat2)
	{
		var dLat = DegreesToRadians(lat2 - lat1);
		var dLon = DegreesToRadians(lon2 - lon1);
		var a = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2)) +
			(Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2));
		return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
	}

	// Lon/lat boxes that together enclose the circle. Longitude degrees shrink toward the
	// poles, so the box widens with latitude; a box that crosses the 180th meridian is
	// split in two, and one that reaches a pole spans every longitude.
	public static List<Envelope> EnclosingBoxes(double lon, double lat, double km)
	{
		var dLat = km / KmPerDegree;
		var minLat = lat - dLat;
		var maxLat = lat + dLat;
		if (minLat <= -90 || maxLat >= 90)
			return [new Envelope(-180, Math.Max(-90, minLat), 180, Math.Min(90, maxLat))];

		// The widest point of the circle in longitude, on a sphere.
		var ratio = Math.Sin(km / EarthRadiusKm) / Math.Cos(DegreesToRadians(lat));
		if (ratio >= 1)
			return [new Envelope(-180, minLat, 180, maxLat)];

		var dLon = RadiansToDegrees(Math.Asin(ratio));
		var minLon = lon - dLon;
		var maxLon = lon + dLon;
		if (minLon < -180)
			return [new Envelope(minLon + 360, minLat, 180, maxLat), new Envelope(-180, minLat, maxLon, maxLat)];
		if (maxLon > 180)
			return [new Envelope(minLon, minLat, 180, maxLat), new Envelope(-180, minLat, maxLon - 360, maxLat)];
		return [new Envelope(minLon, minLat, maxLon, maxLat)];
	}

	private static double DegreesToRadians(double degrees) => degrees * Math.PI / 180;

	private static double RadiansToDegrees(double radians) => radians * 180 / Math.PI;

	private static int[] Ids(IReadOnlyList<City> cities)
	{
		var ids = new int[cities.Count];
		for (var i = 0; i < ids.Length; i++)
			ids[i] = cities[i].Id;
		return ids;
	}
}
