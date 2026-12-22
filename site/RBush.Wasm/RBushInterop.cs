using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using RBush;

namespace RBush.Wasm;

/// <summary>
/// The surface the React site calls. Each scene is an independent tree addressed by an integer handle.
/// Boxes travel as flat arrays of <c>minX, minY, maxX, maxY</c>; results travel back as item ids.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class RBushInterop
{
	private static readonly Dictionary<int, Scene> s_scenes = [];
	private static int s_nextHandle = 1;

	[JSExport]
	internal static int CreateScene(int maxEntries)
	{
		var handle = s_nextHandle++;
		s_scenes.Add(handle, new Scene(maxEntries));
		return handle;
	}

	[JSExport]
	internal static void DisposeScene(int handle) => s_scenes.Remove(handle);

	[JSExport]
	internal static int Count(int handle) => s_scenes[handle].Count;

	[JSExport]
	internal static int Height(int handle) => s_scenes[handle].Height;

	[JSExport]
	internal static void Clear(int handle) => s_scenes[handle].Clear();

	// Returns [firstId, elapsedMs].
	[JSExport]
	internal static double[] BulkLoad(int handle, double[] flat)
	{
		var sw = Stopwatch.StartNew();
		var firstId = s_scenes[handle].BulkLoad(flat);
		return [firstId, sw.Elapsed.TotalMilliseconds];
	}

	// Inserts one at a time. Returns [firstId, elapsedMs].
	[JSExport]
	internal static double[] InsertMany(int handle, double[] flat)
	{
		var scene = s_scenes[handle];
		var sw = Stopwatch.StartNew();
		var firstId = -1;
		for (var o = 0; o + 3 < flat.Length; o += 4)
		{
			var id = scene.Insert(new Envelope(flat[o], flat[o + 1], flat[o + 2], flat[o + 3]));
			if (firstId < 0)
				firstId = id;
		}

		return [firstId, sw.Elapsed.TotalMilliseconds];
	}

	[JSExport]
	internal static int Insert(int handle, double minX, double minY, double maxX, double maxY) =>
		s_scenes[handle].Insert(new Envelope(minX, minY, maxX, maxY));

	[JSExport]
	internal static bool Delete(int handle, int id) => s_scenes[handle].Delete(id);

	// flat holds id, minX, minY, maxX, maxY per item.
	[JSExport]
	internal static void MoveAll(int handle, double[] flat, bool rebuild) => s_scenes[handle].MoveAll(flat, rebuild);

	[JSExport]
	internal static int[] Search(int handle, double minX, double minY, double maxX, double maxY) =>
		s_scenes[handle].Search(new Envelope(minX, minY, maxX, maxY));

	[JSExport]
	internal static int[] SearchContained(int handle, double minX, double minY, double maxX, double maxY) =>
		s_scenes[handle].SearchContained(new Envelope(minX, minY, maxX, maxY));

	[JSExport]
	internal static int[] Knn(int handle, int k, double x, double y, double maxDistance) =>
		s_scenes[handle].Knn(k, x, y, maxDistance);

	[JSExport]
	internal static int[] CollidingPairs(int handle) => s_scenes[handle].CollidingPairs();

	[JSExport]
	internal static double[] Nodes(int handle) => s_scenes[handle].Nodes();

	[JSExport]
	internal static double[] CompareSearch(int handle, double[] flatQueries) =>
		s_scenes[handle].CompareSearch(flatQueries);

	[JSExport]
	internal static double[] SearchTrace(int handle, double minX, double minY, double maxX, double maxY) =>
		s_scenes[handle].SearchTrace(new Envelope(minX, minY, maxX, maxY));

	[JSExport]
	internal static double[] KnnTrace(int handle, int k, double x, double y, double maxDistance) =>
		s_scenes[handle].KnnTrace(k, x, y, maxDistance);

	[JSExport]
	internal static double[] Stats(int handle) => s_scenes[handle].Stats();

	[JSExport]
	internal static int[] LeafFill(int handle) => s_scenes[handle].LeafFill();

	[JSExport]
	internal static double[] Overlap(int handle) => s_scenes[handle].Overlap();

	[JSExport]
	internal static double[] Sweep(double[] flatItems, int[] maxEntries, double[] flatQueries) =>
		Scene.Sweep(flatItems, maxEntries, flatQueries);

	private static readonly Dictionary<int, GeoScene> s_geoScenes = [];

	// flat holds lon, lat, population per city.
	[JSExport]
	internal static int GeoCreate(double[] flat)
	{
		var handle = s_nextHandle++;
		s_geoScenes.Add(handle, new GeoScene(flat));
		return handle;
	}

	[JSExport]
	internal static void GeoDispose(int handle) => s_geoScenes.Remove(handle);

	[JSExport]
	internal static int[] GeoSearch(int handle, double minLon, double minLat, double maxLon, double maxLat) =>
		s_geoScenes[handle].Search(new Envelope(minLon, minLat, maxLon, maxLat));

	[JSExport]
	internal static double[] GeoWithin(int handle, double lon, double lat, double km) =>
		s_geoScenes[handle].Within(lon, lat, km);

	[JSExport]
	internal static int[] GeoKnnFlat(int handle, double lon, double lat, int k, int minPopulation) =>
		s_geoScenes[handle].KnnFlat(lon, lat, k, minPopulation);

	[JSExport]
	internal static int[] GeoNearestExact(int handle, double lon, double lat, int k, int minPopulation) =>
		s_geoScenes[handle].NearestExact(lon, lat, k, minPopulation);
}
