# Changelog

## Contents

- [Unreleased](#unreleased)
- [v6.0.0](#v600---2026-12-23)
- [v5.0.0](#v500---2026-10-31)

## Unreleased

## v6.0.0 - 2026-12-23

### 💥 Breaking Changes

- **`Node.Children` holds only child nodes, and leaf items are in `Node.Items`.** Both are now `ReadOnlySpan`s: `Children` is a `ReadOnlySpan<Node>`, empty for a leaf, and `Items` is a `ReadOnlySpan<LeafEntry>`, empty for any other node. Each `LeafEntry` gives the `Item` and the `Envelope` stored for it. `Node.Count` gives the number of entries. Code that walked `Children` and cast each entry to `Node` or `T` must read `Items` for leaves and `Children` for other nodes ([#34](https://github.com/XLibur/RBush/issues/34)).
- **`RBush<T>` derives from `RBush<T, SpatialDataAccessor<T>>`, and `Node` is declared there.** `RBush<T>.Node` still compiles. `Node` is now sealed.
- **`Knn` is an instance method on the tree.** Calls such as `tree.Knn(10, x, y)` compile unchanged and now use it. The `RBushExtensions.Knn` extension stays for other `ISpatialIndex<T>` implementations.
- **The tree stores each item's envelope when the item is added.** Searches use the stored envelope. An item whose envelope changed while it was in the tree was already unsupported. It is now found by its old envelope until it is moved with `Update`, and `Validate()` reports it.

### ✨ Features

- **Save and load a tree with `ToSnapshot` and `FromSnapshot`.** `RBushSnapshot<T>` is plain data that any serializer can write. Loading keeps the saved node structure, so the items are not sorted again. Node envelopes are computed from the items, and the whole snapshot is checked before the tree is built ([#31](https://github.com/XLibur/RBush/issues/31)).
- **`Validate()` and `GetStats()`.** `Validate` throws `InvalidOperationException` if the tree is inconsistent, for example after an item's envelope changed while the item was in the tree. `GetStats` returns an `RBushStats` with count, height, node and leaf counts, max entries and fill ratio ([#32](https://github.com/XLibur/RBush/issues/32)).
- **`MaxEntries` property.** It returns the node capacity in use, after the minimum of 4 is applied ([#33](https://github.com/XLibur/RBush/issues/33)).
- **Index items that do not implement `ISpatialData`.** `RBush<T, TAccessor>` reads envelopes through a struct that implements `IEnvelopeAccessor<T>`. The call is inlined, and the accessor can hold state. `RBushFactory.Create` builds a tree from a lambda (`DelegateAccessor<T>`), or bulk-loads items and infers both type arguments. Struct items are stored without boxing ([#34](https://github.com/XLibur/RBush/issues/34)).

### ⚡ Performance

- **Faster inserts, searches and deletes.** Each leaf stores its items in one array of entries, each entry an item and its envelope, so searches, splits and KNN read envelopes from the leaf instead of calling `ISpatialData.Envelope` on each item. Struct items are no longer boxed. With 100,000 items and `maxEntries` 9 (.NET 8, mean of two interleaved runs against v5.0.0):
  - `Insert`: 78 ms to 57 ms for class items (27% faster), and 80 ms to 57 ms for struct items (29% faster).
  - `Search(Envelope)`, 1,000 windows: 14% faster for class items and 35% faster for struct items.
  - `Search()` of every item: 5% faster (16% faster with 10,000 items).
  - `Delete`: 11% faster. `Knn` with a predicate: 13% faster.
  - Unchanged: `Knn` with k = 10 and `Knn` with `maxDistance`.
- **`BulkLoad` is 24% to 46% faster.** It reads each envelope once, through the accessor, then partially sorts small keys (min x, min y and an index) that hold no references, so no item or envelope moves until its leaf is built. 100,000 items: 55.9 ms to 30.1 ms; 10,000 items: 3.2 ms to 2.4 ms. Inserting into a bulk-loaded tree is 34% to 45% faster.
- **Memory cost.** Each stored item takes 32 more bytes, for its envelope. A tree of 100,000 class items holds 54 bytes per item when bulk-loaded (was 27) and 76 bytes per item when built by `Insert` (was 35), not counting the items. `BulkLoad` allocates about 2.7 times as much as before (4.1 MB to 11.1 MB for 100,000 items), most of it temporary. An array passed to `BulkLoad` is no longer copied. `Insert` of class items allocates 10% more, and `Insert` of struct items allocates 16% less.

## v5.0.0 - 2026-10-31

### 💥 Breaking Changes

- **The package and assembly are renamed to `XLibur.RBush`.** Replace the `RBush` package reference with `XLibur.RBush`. The namespace stays `RBush`, so no code changes are needed.
- **The library targets `net8.0`, `net10.0` and `net11.0`.** `net47` and `netstandard2.0` are no longer built, so .NET Framework and older .NET versions cannot use this release ([#11](https://github.com/XLibur/RBush/pull/11)).
- **`Insert`, `Delete`, `BulkLoad` and the constructor reject `null`.** A null comparer, a null item and a null `BulkLoad` collection now throw `ArgumentNullException` with the parameter name, instead of failing later with a `NullReferenceException` or an exception that named the wrong parameter ([#5](https://github.com/XLibur/RBush/pull/5)).
- **`ISpatialIndex<T>` has a new member, `SearchContained`.** Code that implements the interface itself must add it. `RBush<T>` already does.
- **`Knn` may call the predicate on different items, in a different order.** On `RBush<T>` it now walks the tree nearest-first and calls the predicate only on items popped in that order, not on every item in the window. Results and their order are unchanged, including ties. A predicate should not have side effects ([#15](https://github.com/XLibur/RBush/pull/15)).
- **Insert and BulkLoad now reject invalid envelopes.** Items whose Envelope has a NaN coordinate or MinX > MaxX / MinY > MaxY throw `ArgumentException` (param `item` / `items`) instead of silently corrupting the tree. `BulkLoad` checks every item first, reports the offending index, and leaves the tree unchanged on failure. A null item in `BulkLoad` now throws `ArgumentNullException` up front. `Update` applies the same check to the item's new envelope before it changes the tree. Points (min == max) and infinite coordinates are still accepted. Measured overhead is within noise (<3%).

### ✨ Features

- **`SearchContained(Envelope)` on `RBush<T>` and `ISpatialIndex<T>` returns only items that lie completely inside a box.** `Search(Envelope)` returns everything that touches the box. The new method skips items that only overlap its edge. Subtrees that are wholly inside the box are added without testing each item.
- **Allocation-free search into a caller list.** `RBush<T>.Search(in Envelope, List<T>)` and `SearchContained(in Envelope, List<T>)` append matches to the supplied list (not cleared) and return the number appended.
- **Count and existence queries that allocate nothing.** `SearchCount(in Envelope)` counts items touching the box; `Any(in Envelope)` stops at the first match. `SearchCount` is not named `Count` because `Count` is already the item-count property.
- **`Contains` and `Update`.** `Contains(T)` looks an item up by envelope descent and comparer equality without removing it. `Update(T item, in Envelope oldEnvelope)` moves an item whose envelope changed and returns false, leaving the tree unchanged, when the item is not found at the old envelope. Items equal under the comparer that sit under the old envelope are all removed and one copy is reinserted.

### 🐛 Bug Fixes

- **`Delete` removes empty nodes and shrinks the tree.** Emptied leaves and the old tree height stayed after heavy deletion, so memory was not freed and later inserts and searches still visited empty nodes. Empty nodes are now dropped, and the root is replaced by its child while it has only one ([#6](https://github.com/XLibur/RBush/pull/6)).
- **`BulkLoad` no longer adds a redundant tree level for exact powers of `maxEntries`.** The tree depth was computed with floating-point logarithms, which can round just above a whole number: 125 items with `maxEntries` 5 gave a tree one level too tall. It now uses integer arithmetic ([#4](https://github.com/XLibur/RBush/pull/4)).
- **The NuGet package includes the README.** The project referenced `readme.md`, but the file is `README.md`, so packing failed on Linux, where file names are case-sensitive.

### ⚡ Performance

- **`Insert` allocates about 70% to 75% less and is 16% to 25% faster.** The split path no longer uses LINQ or copies the child list ([#10](https://github.com/XLibur/RBush/pull/10)), and the insert path list is reused instead of allocated per call ([#12](https://github.com/XLibur/RBush/pull/12)). `maxEntries` 9, 100,000 items: 119 ms and 73.6 MB became 69.5 ms and 13.9 MB. The split scratch buffer now lives on the stack, which removes about 45% more of the remaining allocations ([#17](https://github.com/XLibur/RBush/pull/17)).
- **`Delete` is about 30% faster and allocates nothing.** It built a closure for every leaf it visited, which cost 6 MB for 5,000 deletes in a 10,000 item tree and 76 MB in a 100,000 item tree ([#12](https://github.com/XLibur/RBush/pull/12)).
- **`Knn` is 18% to 66% faster and allocates 40% to 53% less.** It keeps the best `k` candidates in a heap instead of sorting every item in the search window, so `k` of 10 in a 100,000 item tree went from 184 ms and 123 MB to 100 ms and 69 MB ([#15](https://github.com/XLibur/RBush/pull/15)).
- **`Search()` with no arguments is about 5 times faster and allocates about 80% less.** The result list is sized up front and the tree is walked with plain loops, which removes an iterator and a boxed enumerator for every node. 100,000 items went from 4.86 ms and 3.35 MB to 0.67 ms and 0.78 MB ([#16](https://github.com/XLibur/RBush/pull/16)).
- **`Search(Envelope)` allocates 21% to 45% less and is up to 14% faster.** One traversal queue is reused between searches. Concurrent searches stay safe: a search that finds the queue in use makes its own. Results keep their order ([#13](https://github.com/XLibur/RBush/pull/13)).
- **`BulkLoad` allocates about 4% to 8% less** ([#12](https://github.com/XLibur/RBush/pull/12), [#18](https://github.com/XLibur/RBush/pull/18)).
- **`Knn` is now a best-first nearest-neighbour search.** On `RBush<T>`, `Knn(k=10)` with no `maxDistance` takes about 35 us at N=10k (was 2.78 ms) and about 46 us at N=100k (was 35 ms). Allocation drops from 1.5 MB to 2.7 KB at N=10k and from 15.6 MB to 2.7 KB at N=100k, per 20 queries. Results, including the order of equal-distance items, are unchanged. Other `ISpatialIndex<T>` implementations keep the bounded-heap code.
- **`Knn` with `maxDistance` is faster.** The 1000-query benchmark goes from 1.64 ms to 1.51 ms at N=10k and from 7.1 ms to 3.1 ms at N=100k, and allocation drops from 890 KB to 133 KB (10k) and from 4.6 MB to 133 KB (100k). Gains are smaller because the cost is dominated by the result lists.
- **`Knn` calls the predicate less.** It is only called on items popped in nearest-first order, so a query with k results makes about k calls (plus rejected items) instead of testing every item in the window.
- **`BulkLoad` is about 40% faster and allocates about 85% less.** Tree building now partially orders one array in place with quickselect (as the original JS rbush does) instead of fully sorting and copying at every level. `BulkLoad_Class` (default job): N=10k 4.75 ms / 2.7 MB to 2.99 ms / 424 KB; N=100k 82.4 ms / 31.95 MB to 45.3 ms / 3.9 MB. Tree height and node count are unchanged. Items that share a coordinate may be grouped differently, but search results are identical.
- **One shared search traversal.** `Search(Envelope)`, `SearchContained(Envelope)`, the list overloads, `SearchCount` and `Any` all run through one sink-based traversal. `Search_Class` and `Search_Struct` timings and allocations are unchanged.

### 📝 Documentation

- **Thread safety is documented.** Any number of threads can search at once. `Insert`, `BulkLoad`, `Delete` and `Clear` need exclusive access, and an item's `Envelope` must not change while it is in the tree ([#19](https://github.com/XLibur/RBush/pull/19)).
- **The README says this is a fork of `viceroypenguin/RBush`**, and its build and license badges point at this repository ([#20](https://github.com/XLibur/RBush/pull/20)).

### 🔧 Maintenance

- **Releases are automated.** Release Drafter writes the release notes from pull request titles, and PR Autolabel labels each pull request from its Conventional Commits title (`feat:`, `fix:`, `perf:`, `docs:` and so on). The Publish Release workflow rolls this changelog, tags the release and publishes to NuGet through trusted publishing. The Pre-release workflow publishes alpha, beta and rc builds from any branch.
- **The tests run on TUnit 1.76.** They use TUnit's own assertions and run on `net8.0`, `net10.0` and `net11.0`. Coverage uses TUnit's built-in collector in place of coverlet ([#21](https://github.com/XLibur/RBush/pull/21)).
- **A benchmark project covers insert, bulk load, search, delete and nearest-neighbour queries.** It is part of the solution, so CI builds it ([#10](https://github.com/XLibur/RBush/pull/10), [#14](https://github.com/XLibur/RBush/pull/14)).
- **The solution file is now `RBush.slnx`** ([#8](https://github.com/XLibur/RBush/pull/8)).
- **Pull request builds cancel superseded runs**, skip README-only changes, and skip the Codecov upload where the token is not available ([#7](https://github.com/XLibur/RBush/pull/7)).
- **Dead code is removed** ([#18](https://github.com/XLibur/RBush/pull/18)).
