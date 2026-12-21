using BenchmarkDotNet.Attributes;

namespace RBush.Benchmarks;

// Trees whose items do not implement ISpatialData. Compare with RBushBenchmarks:
// the same points, read through an accessor instead.
[MemoryDiagnoser]
public class AccessorBenchmarks
{
	[Params(10_000, 100_000)]
	public int N { get; set; }

	private PointV[] _values = [];
	private Envelope[] _queries = [];
	private RBush<PointV, PointVAccessor> _valueTree = new();
	private RBush<PointV, DelegateAccessor<PointV>> _delegateTree = RBushFactory.Create((PointV p) => p.Envelope);

	[GlobalSetup]
	public void Setup()
	{
		// Same seed and sequence as RBushBenchmarks, so the data is identical.
		var rng = new Random(42);
		_values = new PointV[N];
		for (var i = 0; i < N; i++)
			_values[i] = new PointV(rng.NextDouble() * 1000, rng.NextDouble() * 1000);

		_queries = new Envelope[1000];
		for (var i = 0; i < _queries.Length; i++)
		{
			var x = rng.NextDouble() * 950;
			var y = rng.NextDouble() * 950;
			_queries[i] = new Envelope(x, y, x + 20, y + 20);
		}

		_valueTree = new RBush<PointV, PointVAccessor>();
		_valueTree.BulkLoad(_values);
		_delegateTree = RBushFactory.Create((PointV p) => p.Envelope);
		_delegateTree.BulkLoad(_values);
	}

	// Struct items stored unboxed (compare Insert_Struct, which boxes).
	[Benchmark]
	public int Insert_StructAccessor()
	{
		var tree = new RBush<PointV, PointVAccessor>();
		foreach (var p in _values)
			tree.Insert(p);
		return tree.Count;
	}

	[Benchmark]
	public int BulkLoad_StructAccessor()
	{
		var tree = new RBush<PointV, PointVAccessor>();
		tree.BulkLoad(_values);
		return tree.Count;
	}

	[Benchmark]
	public int Search_StructAccessor()
	{
		var total = 0;
		foreach (var q in _queries)
			total += _valueTree.Search(q).Count;
		return total;
	}

	[Benchmark]
	public int Knn_K10_MaxDistance_StructAccessor()
	{
		var total = 0;
		foreach (var q in _queries)
			total += _valueTree.Knn(10, q.MinX, q.MinY, maxDistance: 20).Count;
		return total;
	}

	// A lambda accessor: the delegate runs on insert only, not during searches.
	[Benchmark]
	public int Insert_Delegate()
	{
		var tree = RBushFactory.Create((PointV p) => p.Envelope);
		foreach (var p in _values)
			tree.Insert(p);
		return tree.Count;
	}

	[Benchmark]
	public int Search_Delegate()
	{
		var total = 0;
		foreach (var q in _queries)
			total += _delegateTree.Search(q).Count;
		return total;
	}
}
