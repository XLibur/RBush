using System.Runtime.InteropServices;

namespace RBush.Wasm;

// A city as a GIS layer would hold it: a plain record that does not implement
// ISpatialData. The tree reads its envelope through a lambda (RBushFactory.Create).
[StructLayout(LayoutKind.Auto)]
internal readonly record struct City(int Id, double Lon, double Lat, int Population);
