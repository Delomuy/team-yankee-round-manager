using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using GDict = Godot.Collections.Dictionary;

namespace TYHelper;

/// <summary>
/// Reads a binary or text STL file into welded triangles in 3MF axes (mm, Z up). No shared state, so it can run on a
/// worker thread. Called from GDScript through StlLibrary.read_stl (scripts/data/stl_library.gd).
/// </summary>
public partial class StlFile : RefCounted
{
	/// <summary>{"v", "t"}, or {"fail": "read" / "empty"} (the caller words the error in the user's language).</summary>
	public GDict Read(string path, string up, double scale)
	{
		byte[] bytes = FileAccess.GetFileAsBytes(path);
		if (bytes.Length < 84)
			return new GDict { { "fail", "read" } };
		long count = BitConverter.ToUInt32(bytes, 80);
		Vector3[] raw = bytes.Length == 84 + 50 * count ? Binary(bytes, (int)count) : Text(bytes);
		if (raw.Length == 0)
			return new GDict { { "fail", "empty" } };
		var welder = new Welder();
		var tris = new List<int>(raw.Length);
		bool yUp = up == "y";
		var corner = new int[3];
		for (int i = 0; i < raw.Length; i++)
		{
			Vector3 v = raw[i] * (float)scale;
			if (yUp)
				v = new Vector3(v.X, -v.Z, v.Y);           // Y up -> Z up: a rotation, the winding stays
			corner[i % 3] = welder.Add(v);
			// drop triangles the weld collapsed
			if (i % 3 == 2 && corner[0] != corner[1] && corner[1] != corner[2] && corner[0] != corner[2])
				tris.AddRange(corner);
		}
		return new GDict { { "v", welder.Vertices.ToArray() }, { "t", tris.ToArray() } };
	}

	private static Vector3[] Binary(byte[] bytes, int count)
	{
		var raw = new Vector3[count * 3];
		for (int i = 0; i < count; i++)
			for (int k = 0; k < 3; k++)
			{
				int at = 84 + 50 * i + 12 + 12 * k;      // after the normal
				raw[3 * i + k] = new Vector3(BitConverter.ToSingle(bytes, at), BitConverter.ToSingle(bytes, at + 4),
						BitConverter.ToSingle(bytes, at + 8));
			}
		return raw;
	}

	/// <summary>Text STL: the "vertex x y z" lines.</summary>
	private static Vector3[] Text(byte[] bytes)
	{
		var raw = new List<Vector3>();
		foreach (string line in Encoding.ASCII.GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries))
		{
			string s = line.Trim();
			if (!s.StartsWith("vertex", StringComparison.Ordinal))
				continue;
			string[] p = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (p.Length >= 4)
				raw.Add(new Vector3(Number(p[1]), Number(p[2]), Number(p[3])));
		}
		raw.RemoveRange(raw.Count - raw.Count % 3, raw.Count % 3);
		return raw.ToArray();
	}

	private static float Number(string s) =>
			float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;
}
