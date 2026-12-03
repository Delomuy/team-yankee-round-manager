using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

using TYHelper;

/// <summary>
/// Turns a token drawing into a 3D print of up to 4 colours: one closed mesh per filament, all coloured parts set into
/// the top of the face. Makes the STL bytes and the 3MF entries Bambu Studio opens as multi-part objects. Also writes
/// the files and the how-to text (export_files). GDScript calls the snake_case statics (constants: CardDefs).
/// With `face_down` the coloured face is printed on the plate (smooth face), so the drawing is mirrored.
/// </summary>
[GlobalClass]
public partial class TokenMesh : RefCounted
{
	public const double THICKNESS = 0.6;           // mm, whole token
	public const double COLOUR_DEPTH = 0.4;        // mm of the face that holds the second colour
	public static readonly Vector2 PLATE = new(256.0f, 256.0f);
	public const string OUT_NAME = "TY tokens";   // default file name, the user picks their own in TokenPrintDialog
	public const string OUT_3MF = OUT_NAME + ".3mf";
	public const string OUT_STL_DIR = OUT_NAME + " STL";
	public const string OUT_README = OUT_NAME + " - how to print.txt";

	/// <summary>File names of an export called `base` (no extension): {"3mf", "stl_dir", "readme"}.</summary>
	public static GDict out_names(string bas)
	{
		if (GdPath.Strip(bas) == "")
			bas = OUT_NAME;
		return new GDict { { "3mf", bas + ".3mf" }, { "stl_dir", bas + " STL" }, { "readme", bas + " - how to print.txt" } };
	}

	/// <summary>The flat drawing as triangles, for previews (y down): {"base", "marks", "layers": {2..4}, "dropped"}.</summary>
	public static GDict flat(GDict design) => new TokenMesh().Flat(design);

	/// <summary>The meshes of a token, in mm, from z = 0 to `thickness`: {"background", "marks": {verts, tris},
	/// "parts": [{"filament": 1..4, "mesh"}]}. (GDScript defaults were THICKNESS, COLOUR_DEPTH, false.)</summary>
	public static GDict build(GDict design, double thickness, double depth, bool face_down) =>
			new TokenMesh().Build(design, thickness, depth, face_down);

	/// <summary>Is the mesh closed? -> {"open_edges", "volume": mm3 (&gt; 0 = faces out)}.</summary>
	public static GDict check(GDict m) => new TokenMesh().CheckMesh(m);

	public static byte[] stl_bytes(GDict m, string title) => new TokenMesh().StlBytes(m, title);

	/// <summary>The files of a 3MF project (path inside the zip -> bytes). items = [{"name", "parts", "copies"}].
	/// (GDScript default was plate PLATE.)</summary>
	public static GDict three_mf(GArray items, Vector2 plate) => new TokenMesh().ThreeMf(items, plate);

	/// <summary>Name of a part in files and in Bambu Studio.</summary>
	public static string part_name(int filament) => filament switch
	{
		1 => "background",
		2 => "marks",
		_ => Lang.Fill("filament %d", filament),
	};

	/// <summary>The how-to text saved next to the files. filament_colours = {filament: Color} of the filaments the files
	/// use (listed when given). (GDScript defaults were filament_colours {}, base OUT_NAME.)</summary>
	public static string readme(double thickness, double depth, bool face_down, GDict filament_colours, string bas)
	{
		GDict names = out_names(bas);
		var extra_lines = new List<string>();
		var keys = new List<int>();
		foreach (Variant k in filament_colours.Keys)
			keys.Add(k.AsInt32());
		keys.Sort();
		foreach (int f in keys)
			extra_lines.Add(Lang.Fill(Lang.t("Filament %d: colour #%s."), f, filament_colours[f].AsColor().ToHtml(false)));
		var lines = new List<string>
		{
			Lang.t("Team Yankee tokens for a two-colour 3D print (made by TY helper)."),
			"",
			Lang.Fill(Lang.t("Thickness %.2f mm, second colour in the top %.2f mm."), thickness, depth),
			face_down ? Lang.t("Coloured face printed on the plate (the drawing is mirrored; the plate side is the front).")
					: Lang.t("Coloured face on top."),
			"",
			Lang.Fill(Lang.t("Bambu Studio: open \"%s\". Every token is one object of two parts: background = filament 1, text and pictures = filament 2. Set the two filaments' colours and slice."), names["3mf"].AsString()),
			Lang.t("If the project shows only one filament, add a second one (+ in the Filament list): the text and pictures are already set to filament 2."),
			Lang.t("Recommended: 0.4 mm nozzle, 0.2 mm layers (0.6 mm = 3 layers), line width 0.42 mm, first layer 0.2 mm."),
			"",
			Lang.Fill(Lang.t("Other slicers: the folder \"%s\" has two STL files per token. Load both at once and answer Yes to \"load as a single object with multiple parts\", then give the marks the second filament."), names["stl_dir"].AsString()),
		};
		if (keys.Contains(3) || keys.Contains(4))
		{
			lines.Add("");
			lines.Add(Lang.t("The Leader token's emblem uses more filaments (its STL files are named \"filament 3\" / \"filament 4\"):"));
		}
		if (extra_lines.Count > 0)
		{
			lines.Add("");
			lines.Add(Lang.t("Colours chosen in the program:"));
			lines.AddRange(extra_lines);
		}
		return string.Join("\n", lines) + "\n";
	}

	private static Variant Get(GDict d, string key, Variant def) => d.TryGetValue(key, out Variant v) ? v : def;

	/// <summary>Builds the chosen tokens and writes the 3MF, the STL files and the how-to text into `dir`.
	/// picks = [{"id", "copies"}]; options: scale, thickness, depth, face_down, "extra" = {token id: extra of
	/// TokenDesigns.design} (the Leader's emblem), "name" = file name chosen by the user (no extension, default
	/// OUT_NAME; see out_names). -> {"files": [paths], "error": ""}.</summary>
	public static GDict export_files(string dir, GArray picks, GDict options)
	{
		string bas = Get(options, "name", OUT_NAME).AsString();
		GDict names = out_names(bas);
		double scale = Get(options, "scale", 1.0).AsDouble();
		double thickness = Get(options, "thickness", THICKNESS).AsDouble();
		double depth = Get(options, "depth", COLOUR_DEPTH).AsDouble();
		bool face_down = Get(options, "face_down", false).AsBool();
		GDict extras = Get(options, "extra", new GDict()).AsGodotDictionary();
		var items = new GArray();
		var files = new List<(string Path, byte[] Bytes)>();
		var extra_filaments = new GDict();
		foreach (Variant pv in picks)
		{
			GDict p = pv.AsGodotDictionary();
			if (Get(p, "copies", 0).AsInt32() <= 0)
				continue;
			string id = p["id"].AsString();
			string name = Get(TokenDesigns.info(id), "name", id).AsString();
			GDict d = TokenDesigns.design(id, scale, Get(extras, id, new GDict()).AsGodotDictionary());
			GDict meshes = build(d, thickness, depth, face_down);
			items.Add(new GDict { { "name", name }, { "parts", meshes["parts"] }, { "copies", p["copies"] } });
			GDict fc = Get(d, "filament_colours", new GDict()).AsGodotDictionary();
			string stl_dir = dir.PathJoin(names["stl_dir"].AsString());
			foreach (Variant partv in meshes["parts"].AsGodotArray())
			{
				GDict part = partv.AsGodotDictionary();
				int fil = part["filament"].AsInt32();
				GDict chosen = Get(options, "colours", new GDict()).AsGodotDictionary();
				if (chosen.ContainsKey(fil))
					extra_filaments[fil] = chosen[fil];
				else if (fil >= 3 && fc.ContainsKey(fil))
					extra_filaments[fil] = fc[fil];
				string path = stl_dir.PathJoin(name + " - " + part_name(fil) + ".stl");
				byte[] bytes = stl_bytes(part["mesh"].AsGodotDictionary(), name + " " + part_name(fil));
				int at = files.FindIndex(x => x.Path == path);
				if (at >= 0)
					files[at] = (path, bytes);
				else
					files.Add((path, bytes));
			}
		}
		if (items.Count == 0)
			return new GDict { { "files", new GArray() }, { "error", Lang.t("No token chosen.") } };
		files.Add((dir.PathJoin(names["readme"].AsString()), readme(thickness, depth, face_down, extra_filaments, bas).ToUtf8Buffer()));
		foreach (var (path, bytes) in files)
		{
			DirAccess.MakeDirRecursiveAbsolute(path.GetBaseDir());
			using Godot.FileAccess f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
			if (f == null)
				return new GDict { { "files", new GArray() }, { "error", Lang.Fill(Lang.t("Could not write %s (error %d)"), path, (int)Godot.FileAccess.GetOpenError()) } };
			f.StoreBuffer(bytes);
			f.Close();
		}
		string mf_path = dir.PathJoin(names["3mf"].AsString());
		string err = write_3mf(mf_path, items);
		if (err != "")
			return new GDict { { "files", new GArray() }, { "error", err } };
		var written = new GArray { mf_path };
		foreach (var (path, _) in files)
			written.Add(path);
		return new GDict { { "files", written }, { "error", "" } };
	}

	/// <summary>Writes three_mf(items) as a zip file. -> "" or the error.</summary>
	public static string write_3mf(string path, GArray items)
	{
		GDict entries = three_mf(items, PLATE);
		var zip = new ZipPacker();
		Error err = zip.Open(path);
		if (err != Error.Ok)
			return Lang.Fill(Lang.t("Could not write %s (error %d)"), path, (int)err);
		foreach (var kv in entries)
		{
			zip.StartFile(kv.Key.AsString());
			zip.WriteFile(kv.Value.AsByteArray());
			zip.CloseFile();
		}
		zip.Close();
		return "";
	}

	private const double Gap = 3.0;            // mm between tokens on the plate

	private sealed class Region
	{
		public Vector2[] Outer;
		public List<Vector2[]> Holes;
	}

	private sealed class Sorted
	{
		public readonly List<Region> Base = new();
		public readonly List<Region> Marks = new();
		public readonly List<(Vector2[] Contour, int Depth)> Walls = new();
		public int Dropped;
	}

	// ------------------------------------------------------------------ the drawing

	/// <summary>Shoelace sum: positive for counter-clockwise when y points up.</summary>
	private static double Area(Vector2[] c)
	{
		double s = 0.0;
		for (int i = 0; i < c.Length; i++)
		{
			Vector2 a = c[i], b = c[(i + 1) % c.Length];
			s += (double)a.X * b.Y - (double)b.X * a.Y;
		}
		return s * 0.5;
	}

	/// <summary>Sorts outlines by nesting: even depth (the token, the inside of an O) = background, odd = marks.</summary>
	private static Sorted Regions(Vector2[] outline, IReadOnlyList<Vector2[]> marks)
	{
		var contours = new List<Vector2[]> { outline };
		contours.AddRange(marks);
		int n = contours.Count;
		var areas = contours.Select(c => Math.Abs(Area(c))).ToArray();
		var parent = new int[n];
		Array.Fill(parent, -1);
		for (int i = 1; i < n; i++)
		{
			// middle of the first side, not a corner: traced outlines may share a corner with another outline
			Vector2 probe = (contours[i][0] + contours[i][1]) * 0.5f;
			int best = -1;
			for (int j = 0; j < n; j++)
			{
				if (j == i || areas[j] <= areas[i] || (best >= 0 && areas[j] >= areas[best]))
					continue;
				if (Geometry2D.IsPointInPolygon(probe, contours[j]))
					best = j;
			}
			parent[i] = best;
		}
		var depth = new int[n];
		Array.Fill(depth, -1);
		depth[0] = 0;
		for (int i = 1; i < n; i++)
		{
			int d = 0, p = i;
			while (p > 0)
			{
				p = parent[p];
				d++;
				if (p < 0 || d > n)
				{
					d = -1;
					break;
				}
			}
			depth[i] = d;
		}
		var children = Enumerable.Range(0, n).Select(_ => new List<Vector2[]>()).ToArray();
		for (int i = 1; i < n; i++)
			if (depth[i] > 0)
				children[parent[i]].Add(contours[i]);
		var result = new Sorted();
		for (int i = 0; i < n; i++)
		{
			if (depth[i] < 0)
			{
				result.Dropped++;
				continue;
			}
			(depth[i] % 2 == 0 ? result.Base : result.Marks).Add(new Region { Outer = contours[i], Holes = children[i] });
			if (depth[i] > 0)
				result.Walls.Add((contours[i], depth[i]));
		}
		return result;
	}

	/// <summary>Corner triples covering a region with holes.</summary>
	private static Vector2[] FillRegion(Vector2[] outer, IEnumerable<Vector2[]> holes)
	{
		int[] indices = Earcut.Indices(outer, holes, out Vector2[] points);
		var result = new Vector2[indices.Length];
		for (int i = 0; i < indices.Length; i++)
			result[i] = points[indices[i]];
		return result;
	}

	private static Vector2[] FillRegion(Region r) => FillRegion(r.Outer, r.Holes);

	private static List<Vector2[]> Contours(Variant array) =>
			array.AsGodotArray().Select(v => v.AsVector2Array()).ToList();

	/// <summary>The outline sets of a design: what the background leaves open, and per filament 2..4 its lists.</summary>
	private static (List<Vector2[]> Holes, Dictionary<int, List<List<Vector2[]>>> Sets) FilamentSets(GDict design)
	{
		GDict emblem = design.ContainsKey("emblem") ? design["emblem"].AsGodotDictionary() : new GDict();
		GDict layers = emblem.ContainsKey("layers") ? emblem["layers"].AsGodotDictionary() : new GDict();
		List<Vector2[]> marks = Contours(design["marks"]);
		var holes = new List<Vector2[]>(marks);
		if (emblem.ContainsKey("union"))
			holes.AddRange(Contours(emblem["union"]));
		var sets = new Dictionary<int, List<List<Vector2[]>>> { { 2, new List<List<Vector2[]>> { marks } } };
		foreach (Variant key in layers.Keys)
		{
			int f = key.AsInt32();
			if (!sets.ContainsKey(f))
				sets[f] = new List<List<Vector2[]>>();
			sets[f].Add(Contours(layers[key]));
		}
		return (holes, sets);
	}

	/// <summary>The drawing as triangles for previews: {"base", "marks", "layers": {2..4}, "dropped"}.</summary>
	public GDict Flat(GDict design)
	{
		var (holes, sets) = FilamentSets(design);
		Vector2[] outline = design["outline"].AsVector2Array();
		Sorted sorted = Regions(outline, holes);
		Vector2[] background = sorted.Base.SelectMany(FillRegion).ToArray();
		var layers = new GDict();
		var marks = Array.Empty<Vector2>();
		for (int f = 2; f <= TokenEmblem.MaxFilaments; f++)
		{
			if (!sets.ContainsKey(f))
				continue;
			Vector2[] tris = sets[f].SelectMany(contours => Regions(outline, contours).Marks.SelectMany(FillRegion)).ToArray();
			layers[f] = tris;
			if (f == 2)
				marks = tris;
		}
		return new GDict { { "base", background }, { "marks", marks }, { "layers", layers }, { "dropped", sorted.Dropped } };
	}

	// ------------------------------------------------------------------ the meshes

	/// <summary>{"background", "marks": {verts, tris}, "parts": [{"filament", "mesh"}]}, in mm from z = 0.</summary>
	public GDict Build(GDict design, double thickness, double depth, bool faceDown)
	{
		depth = Math.Clamp(depth, 0.05, thickness - 0.05);
		var (holes, sets) = FilamentSets(design);
		Vector2[] outline = design["outline"].AsVector2Array();
		var parts = new List<(int Filament, Vector3[] Verts, int[] Tris)>();
		for (int f = 1; f <= TokenEmblem.MaxFilaments; f++)
		{
			if (f > 1 && !sets.ContainsKey(f))
				continue;
			// the triangulation can fold over itself where traced outlines run exactly in line; turning the outlines
			// by a millionth of a radian changes its choices, so an open part is built again that way
			MeshAcc acc = null;
			for (int attempt = 0; attempt < 4; attempt++)
			{
				acc = Part(outline, holes, sets, f, thickness, thickness - depth, faceDown, attempt * 1e-6);
				if (Check(acc.Verts, acc.Tris).Open == 0)
					break;
			}
			if (acc.Tris.Count > 0)
				parts.Add((f, acc.Verts.ToArray(), acc.Tris.ToArray()));
		}
		var list = new GArray();
		var result = new GDict { { "parts", list } };
		var emptyMarks = new GDict { { "verts", Array.Empty<Vector3>() }, { "tris", Array.Empty<int>() } };
		result["marks"] = emptyMarks;
		foreach (var (filament, verts, tris) in parts)
		{
			if (faceDown)
				Flip(verts, tris, thickness);
			var mesh = new GDict { { "verts", verts }, { "tris", tris } };
			list.Add(new GDict { { "filament", filament }, { "mesh", mesh } });
			if (filament == 2)
				result["marks"] = mesh;
		}
		result["background"] = list[0].AsGodotDictionary()["mesh"];
		return result;
	}

	private static MeshAcc Part(Vector2[] rawOutline, List<Vector2[]> holes,
			Dictionary<int, List<List<Vector2[]>>> sets, int f, double thickness, double zs, bool faceDown, double turn)
	{
		double sx = faceDown ? -1.0 : 1.0, cs = Math.Cos(turn), sn = Math.Sin(turn);
		Vector2[] ToPlane(Vector2[] c) => c.Select(p => new Vector2(
				(float)(((double)p.X * cs - (double)p.Y * sn) * sx),
				(float)-((double)p.X * sn + (double)p.Y * cs))).ToArray();
		Vector2[] outline = ToPlane(rawOutline);
		float top = (float)thickness, sunk = (float)zs;
		var acc = new MeshAcc();
		if (f == 1)
		{
			Sorted reg = Regions(outline, holes.Select(ToPlane).ToList());
			acc.Fill(FillRegion(outline, Enumerable.Empty<Vector2[]>()), 0f, false);
			acc.Wall(outline, 0f, top, true);
			foreach (Region r in reg.Base)
				acc.Fill(FillRegion(r), top, true);
			foreach (Region r in reg.Marks)
				acc.Fill(FillRegion(r), sunk, true);
			foreach (var (contour, depth) in reg.Walls)
				acc.Wall(contour, sunk, top, depth % 2 == 0);
		}
		else
		{
			foreach (List<Vector2[]> contours in sets[f])
			{
				Sorted reg = Regions(outline, contours.Select(ToPlane).ToList());
				foreach (Region r in reg.Marks)
				{
					Vector2[] tris = FillRegion(r);
					acc.Fill(tris, top, true);
					acc.Fill(tris, sunk, false);
				}
				foreach (var (contour, depth) in reg.Walls)
					acc.Wall(contour, sunk, top, depth % 2 == 1);
			}
		}
		acc.Finish();
		return acc;
	}

	/// <summary>Turns a mesh upside down in place, keeping its faces pointing outwards.</summary>
	private static void Flip(Vector3[] verts, int[] tris, double thickness)
	{
		for (int i = 0; i < verts.Length; i++)
			verts[i] = new Vector3(verts[i].X, verts[i].Y, (float)(thickness - verts[i].Z));
		for (int k = 0; k + 2 < tris.Length; k += 3)
			(tris[k + 1], tris[k + 2]) = (tris[k + 2], tris[k + 1]);
	}

	/// <summary>{"open_edges": edges not matched by one opposite edge, "volume": mm3 (&gt; 0 = faces out)}.</summary>
	public GDict CheckMesh(GDict mesh)
	{
		var (open, volume) = Check(mesh["verts"].AsVector3Array(), mesh["tris"].AsInt32Array());
		return new GDict { { "open_edges", open }, { "volume", volume } };
	}

	private static (int Open, double Volume) Check(IReadOnlyList<Vector3> verts, IReadOnlyList<int> tris)
	{
		var edges = new Dictionary<(int, int), int>(tris.Count);
		double volume = 0.0;
		for (int k = 0; k + 2 < tris.Count; k += 3)
		{
			for (int e = 0; e < 3; e++)
			{
				var key = (tris[k + e], tris[k + (e + 1) % 3]);
				edges[key] = edges.GetValueOrDefault(key) + 1;
			}
			volume += verts[tris[k]].Dot(verts[tris[k + 1]].Cross(verts[tris[k + 2]])) / 6.0;
		}
		int open = 0;
		foreach (var ((a, b), count) in edges)
			if (count != 1 || edges.GetValueOrDefault((b, a)) != 1)
				open++;
		return (open, volume);
	}

	private sealed class MeshAcc
	{
		public readonly List<Vector3> Verts = new();
		public List<int> Tris = new();
		private readonly Dictionary<Vector3, int> _index = new();

		private int Vertex(Vector3 p)
		{
			if (!_index.TryGetValue(p, out int i))
			{
				i = Verts.Count;
				_index[p] = i;
				Verts.Add(p);
			}
			return i;
		}

		private void Triangle(Vector3 a, Vector3 b, Vector3 c)
		{
			Tris.Add(Vertex(a));
			Tris.Add(Vertex(b));
			Tris.Add(Vertex(c));
		}

		/// <summary>Flat triangles (corner triples) at height z, facing up or down.</summary>
		public void Fill(Vector2[] corners, float z, bool up)
		{
			for (int k = 0; k + 2 < corners.Length; k += 3)
			{
				Vector2 a = corners[k], b = corners[k + 1], c = corners[k + 2];
				if ((b - a).Cross(c - a) > 0f != up)
					(b, c) = (c, b);
				Triangle(new Vector3(a.X, a.Y, z), new Vector3(b.X, b.Y, z), new Vector3(c.X, c.Y, z));
			}
		}

		/// <summary>Upright wall along a closed outline from z0 to z1, facing away from the material.</summary>
		public void Wall(Vector2[] contour, float z0, float z1, bool materialInside)
		{
			Vector2[] pts = contour;
			if (Area(contour) > 0.0 != materialInside)
				pts = contour.Reverse().ToArray();
			for (int i = 0; i < pts.Length; i++)
			{
				Vector2 a = pts[i], b = pts[(i + 1) % pts.Length];
				Triangle(new Vector3(a.X, a.Y, z0), new Vector3(b.X, b.Y, z0), new Vector3(b.X, b.Y, z1));
				Triangle(new Vector3(a.X, a.Y, z0), new Vector3(b.X, b.Y, z1), new Vector3(a.X, a.Y, z1));
			}
		}

		public void Finish()
		{
			DropDegenerate();
			Repair();
			DropDegenerate();
			DropSlivers();
			// traced emblem outlines (pixel staircases) leave more flat triangles: drop them all, close the
			// T-junctions that leaves, and repeat while edges stay unmatched
			for (int round = 0; round < 4; round++)
			{
				if (Check(Verts, Tris).Open == 0)
					break;
				DropFlat();
				Repair();
			}
		}

		private bool IsFlat(int a, int b, int c) =>
				(Verts[b] - Verts[a]).Cross(Verts[c] - Verts[a]).LengthSquared() < 1e-14;

		private void Keep(Func<int, bool> keep)
		{
			var result = new List<int>(Tris.Count);
			for (int k = 0; k < Tris.Count; k += 3)
				if (keep(k))
				{
					result.Add(Tris[k]);
					result.Add(Tris[k + 1]);
					result.Add(Tris[k + 2]);
				}
			Tris = result;
		}

		private void DropFlat() => Keep(k => Tris[k] != Tris[k + 1] && Tris[k + 1] != Tris[k + 2]
				&& Tris[k] != Tris[k + 2] && !IsFlat(Tris[k], Tris[k + 1], Tris[k + 2]));

		/// <summary>Removes a flat triangle whose long side has no opposite edge: its short sides then pair up.</summary>
		private void DropSlivers()
		{
			var edges = new HashSet<(int, int)>();
			for (int k = 0; k < Tris.Count; k += 3)
				for (int e = 0; e < 3; e++)
					edges.Add((Tris[k + e], Tris[k + (e + 1) % 3]));
			Keep(k =>
			{
				if (!IsFlat(Tris[k], Tris[k + 1], Tris[k + 2]))
					return true;
				int best = 0;
				double bestLength = -1.0;
				for (int e = 0; e < 3; e++)
				{
					double length = Verts[Tris[k + e]].DistanceSquaredTo(Verts[Tris[k + (e + 1) % 3]]);
					if (length > bestLength)
					{
						bestLength = length;
						best = e;
					}
				}
				return edges.Contains((Tris[k + (best + 1) % 3], Tris[k + best]));
			});
		}

		/// <summary>Removes triangles using a corner twice, and flat triangles covering each other back to back.</summary>
		private void DropDegenerate()
		{
			var seen = new Dictionary<(int, int, int), int>();
			var keep = new bool[Tris.Count / 3];
			for (int k = 0; k < Tris.Count; k += 3)
			{
				int a = Tris[k], b = Tris[k + 1], c = Tris[k + 2], at = k / 3;
				keep[at] = a != b && b != c && a != c;
				if (!keep[at] || !IsFlat(a, b, c))
					continue;
				int[] s = { a, b, c };
				Array.Sort(s);
				var key = (s[0], s[1], s[2]);
				if (seen.Remove(key, out int other))
					keep[other] = keep[at] = false;
				else
					seen[key] = at;
			}
			Keep(k => keep[k / 3]);
		}

		/// <summary>
		/// Closes T-junctions: an edge without an opposite edge but with other vertices lying on it gets its triangle
		/// split at those vertices.
		/// </summary>
		private void Repair()
		{
			var owner = new Dictionary<(int, int), int>();
			for (int round = 0; round < 200; round++)
			{
				owner.Clear();
				for (int k = 0; k < Tris.Count; k += 3)
					for (int e = 0; e < 3; e++)
						owner[(Tris[k + e], Tris[k + (e + 1) % 3])] = k;
				bool fixedOne = false;
				foreach (var ((from, to), k0) in owner)
				{
					if (owner.ContainsKey((to, from)))
						continue;
					Vector3 a = Verts[from], ab = Verts[to] - a;
					double length2 = ab.LengthSquared();
					if (length2 < 1e-12)
						continue;
					int r = 0;
					while (Tris[k0 + r] != from)
						r++;
					int c = Tris[k0 + (r + 2) % 3];
					var on = new List<(double T, int V)>();
					for (int v = 0; v < Verts.Count; v++)
					{
						if (v == from || v == to || v == c)
							continue;
						double t = (Verts[v] - a).Dot(ab) / length2;
						if (t <= 1e-6 || t >= 1.0 - 1e-6)
							continue;
						if ((a + ab * (float)t).DistanceSquaredTo(Verts[v]) < 1e-10)
							on.Add((t, v));
					}
					if (on.Count == 0)
						continue;
					var chain = new List<int> { from };
					chain.AddRange(on.OrderBy(p => p.T).Select(p => p.V));
					chain.Add(to);
					Tris[k0] = chain[0];
					Tris[k0 + 1] = chain[1];
					Tris[k0 + 2] = c;
					for (int i = 1; i < chain.Count - 1; i++)
					{
						Tris.Add(chain[i]);
						Tris.Add(chain[i + 1]);
						Tris.Add(c);
					}
					fixedOne = true;
					break;                 // the edge map is stale now: start again
				}
				if (!fixedOne)
					return;
			}
		}
	}

	// ------------------------------------------------------------------ files

	public byte[] StlBytes(GDict mesh, string title)
	{
		Vector3[] verts = mesh["verts"].AsVector3Array();
		int[] tris = mesh["tris"].AsInt32Array();
		var stream = new MemoryStream();
		var writer = new BinaryWriter(stream);          // little-endian, as STL wants
		var header = new byte[80];
		byte[] text = Encoding.ASCII.GetBytes("TY helper token: " + title);
		Array.Copy(text, header, Math.Min(text.Length, header.Length));
		writer.Write(header);
		writer.Write((uint)(tris.Length / 3));
		for (int k = 0; k + 2 < tris.Length; k += 3)
		{
			Vector3 a = verts[tris[k]], b = verts[tris[k + 1]], c = verts[tris[k + 2]];
			foreach (Vector3 v in new[] { (b - a).Cross(c - a).Normalized(), a, b, c })
			{
				writer.Write(v.X);
				writer.Write(v.Y);
				writer.Write(v.Z);
			}
			writer.Write((ushort)0);
		}
		writer.Flush();
		return stream.ToArray();
	}

	private static string Xml(string s) =>
			s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

	private static string PartName(int filament) =>
			filament switch { 1 => "background", 2 => "marks", _ => $"filament {filament}" };

	private static void MeshXml(int id, string title, GDict mesh, StringBuilder model)
	{
		Vector3[] verts = mesh["verts"].AsVector3Array();
		int[] tris = mesh["tris"].AsInt32Array();
		model.Append($" <object id=\"{id}\" name=\"{Xml(title)}\" type=\"model\">\n  <mesh>\n   <vertices>\n");
		foreach (Vector3 v in verts)
			model.Append("    <vertex x=\"").Append(GdMath.Fixed(v.X, 4)).Append("\" y=\"").Append(GdMath.Fixed(v.Y, 4))
					.Append("\" z=\"").Append(GdMath.Fixed(v.Z, 4)).Append("\"/>\n");
		model.Append("   </vertices>\n   <triangles>\n");
		for (int k = 0; k + 2 < tris.Length; k += 3)
			model.Append("    <triangle v1=\"").Append(tris[k]).Append("\" v2=\"").Append(tris[k + 1])
					.Append("\" v3=\"").Append(tris[k + 2]).Append("\"/>\n");
		model.Append("   </triangles>\n  </mesh>\n </object>\n");
	}

	/// <summary>Where each copy goes on the plate: rows of tokens, the whole group centred.</summary>
	private static List<(int Item, Vector2 Position)> Layout(List<Vector2> sizes, List<int> copies, Vector2 plate)
	{
		var placed = new List<(int, Vector2)>();
		double x = 0.0, y = 0.0, rowHeight = 0.0, right = 0.0, maxWidth = plate.X - 2.0 * Gap;
		for (int i = 0; i < sizes.Count; i++)
		{
			Vector2 s = sizes[i];
			for (int c = 0; c < copies[i]; c++)
			{
				if (x > 0.0 && x + s.X > maxWidth)
				{
					x = 0.0;
					y += rowHeight + Gap;
					rowHeight = 0.0;
				}
				placed.Add((i, new Vector2((float)(x + s.X * 0.5), (float)(y + s.Y * 0.5))));
				x += s.X + Gap;
				right = Math.Max(right, x - Gap);
				rowHeight = Math.Max(rowHeight, s.Y);
			}
		}
		Vector2 shift = (plate - new Vector2((float)right, (float)(y + rowHeight))) * 0.5f;
		// first row at the back of the plate
		return placed.Select(p => (p.Item1, new Vector2((float)((double)shift.X + p.Item2.X),
				(float)(plate.Y - ((double)shift.Y + p.Item2.Y))))).ToList();
	}

	private static Vector2 SizeOf(GDict mesh)
	{
		var lo = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
		var hi = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
		foreach (Vector3 v in mesh["verts"].AsVector3Array())
		{
			lo = new Vector2(Math.Min(lo.X, v.X), Math.Min(lo.Y, v.Y));
			hi = new Vector2(Math.Max(hi.X, v.X), Math.Max(hi.Y, v.Y));
		}
		return new Vector2(Math.Max(Math.Abs(lo.X), Math.Abs(hi.X)), Math.Max(Math.Abs(lo.Y), Math.Abs(hi.Y))) * 2f;
	}

	/// <summary>
	/// The files of a 3MF project (path in the zip -> bytes). items = [{"name", "parts": [{"filament", "mesh"}],
	/// "copies"}]. Every copy is its own object: Bambu Studio gave the part settings only to the first instance.
	/// </summary>
	public GDict ThreeMf(GArray items, Vector2 plate)
	{
		var model = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
		model.Append("<model unit=\"millimeter\" xml:lang=\"en-US\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\">\n");
		model.Append(" <metadata name=\"Application\">TY helper</metadata>\n <metadata name=\"Title\">Team Yankee tokens</metadata>\n");
		model.Append(" <resources>\n");
		var config = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<config>\n");
		var itemList = items.Select(v => v.AsGodotDictionary()).ToList();
		var itemParts = new List<List<GDict>>();
		var sizes = new List<Vector2>();
		var copies = new List<int>();
		foreach (GDict item in itemList)
		{
			GArray parts = item.ContainsKey("parts") ? item["parts"].AsGodotArray() : new GArray
			{
				new GDict { { "filament", 1 }, { "mesh", item["background"] } },
				new GDict { { "filament", 2 }, { "mesh", item["marks"] } },
			};
			itemParts.Add(parts.Select(v => v.AsGodotDictionary()).ToList());
			sizes.Add(SizeOf(itemParts[^1][0]["mesh"].AsGodotDictionary()));
			copies.Add(item.ContainsKey("copies") ? item["copies"].AsInt32() : 1);
		}
		int nextId = 1;
		var build = new StringBuilder();
		var copyNumber = new int[itemList.Count];
		foreach (var (index, position) in Layout(sizes, copies, plate))
		{
			copyNumber[index]++;
			string name = itemList[index]["name"].AsString();
			if (copies[index] != 1)
				name += " " + copyNumber[index].ToString(CultureInfo.InvariantCulture);
			var partIds = new List<int>();
			foreach (GDict part in itemParts[index])
			{
				MeshXml(nextId, name + " " + PartName(part["filament"].AsInt32()), part["mesh"].AsGodotDictionary(), model);
				partIds.Add(nextId++);
			}
			int objectId = nextId++;
			model.Append($" <object id=\"{objectId}\" name=\"{Xml(name)}\" type=\"model\">\n  <components>\n");
			foreach (int id in partIds)
				model.Append($"   <component objectid=\"{id}\"/>\n");
			model.Append("  </components>\n </object>\n");
			config.Append($"  <object id=\"{objectId}\">\n   <metadata key=\"name\" value=\"{Xml(name)}\"/>\n   <metadata key=\"extruder\" value=\"1\"/>\n");
			for (int k = 0; k < partIds.Count; k++)
			{
				int filament = itemParts[index][k]["filament"].AsInt32();
				config.Append($"   <part id=\"{partIds[k]}\" subtype=\"normal_part\">\n    <metadata key=\"name\" value=\"{Xml(name + " " + PartName(filament))}\"/>\n    <metadata key=\"extruder\" value=\"{filament}\"/>\n   </part>\n");
			}
			config.Append("  </object>\n");
			build.Append($"  <item objectid=\"{objectId}\" transform=\"1 0 0 0 1 0 0 0 1 {GdMath.Fixed(position.X, 3)} {GdMath.Fixed(position.Y, 3)} 0\" printable=\"1\"/>\n");
		}
		model.Append(" </resources>\n <build>\n").Append(build).Append(" </build>\n</model>\n");
		config.Append("</config>\n");
		const string types = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n"
				+ " <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n"
				+ " <Default Extension=\"model\" ContentType=\"application/vnd.ms-package.3dmanufacturing-3dmodel+xml\"/>\n"
				+ " <Default Extension=\"config\" ContentType=\"text/xml\"/>\n</Types>\n";
		const string rels = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n"
				+ " <Relationship Target=\"/3D/3dmodel.model\" Id=\"rel-1\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/>\n</Relationships>\n";
		return new GDict
		{
			{ "[Content_Types].xml", Encoding.UTF8.GetBytes(types) },
			{ "_rels/.rels", Encoding.UTF8.GetBytes(rels) },
			{ "3D/3dmodel.model", Encoding.UTF8.GetBytes(model.ToString()) },
			{ "Metadata/model_settings.config", Encoding.UTF8.GetBytes(config.ToString()) },
		};
	}
}
