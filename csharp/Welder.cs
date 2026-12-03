using System.Collections.Generic;
using Godot;

namespace TYHelper;

/// <summary>Collects vertices, making the ones closer than Weld mm one (STL reading and 3D-print export).</summary>
internal sealed class Welder
{
	private const double Weld = 0.0005;          // mm
	public readonly List<Vector3> Vertices = new();
	private readonly Dictionary<Vector3I, int> _index = new();

	public int Add(Vector3 v)
	{
		var key = new Vector3I(GdMath.Round(v.X / Weld), GdMath.Round(v.Y / Weld), GdMath.Round(v.Z / Weld));
		if (!_index.TryGetValue(key, out int at))
		{
			at = Vertices.Count;
			_index[key] = at;
			Vertices.Add(v);
		}
		return at;
	}
}
