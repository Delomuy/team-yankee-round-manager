using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

namespace TYHelper;

/// <summary>
/// The geometry and files of the 3D-print export: meshes of a loaded model collected and welded (skinned ones posed),
/// OBJ text and the 3MF entries. Called from PrintExport (csharp/data/PrintExport.cs), which loads the models and writes the zip.
/// A mesh is {"v": vertices, "t": triangles, counter-clockwise = outward}.
/// </summary>
public partial class PrintGeometry : RefCounted
{
	private const double Gap = 6.0;              // mm between the objects on the 3MF plate
	private const double PlateWidth = 230.0;     // mm: a row of objects wraps to a new row past this
	private static readonly Vector2 PlateCentre = new(128f, 128f);

	/// <summary>
	/// Every visible mesh below `top`, in `frame`'s space. `skip`: nodes left out with everything below them;
	/// `skipMaterials`: surfaces whose material name starts with one of these.
	/// </summary>
	public GDict Collect(Node top, Node frame, GArray skip, string[] skipMaterials)
	{
		var welder = new Welder();
		var tris = new List<int>();
		Gather(top, frame, Nodes(skip), skipMaterials, welder, tris);
		return Mesh(welder.Vertices.ToArray(), tris.ToArray());
	}

	/// <summary>Several nodes' meshes (each welded on its own) as one mesh in `frame`'s space.</summary>
	public GDict CollectAll(GArray tops, Node frame, GArray skip)
	{
		var verts = new List<Vector3>();
		var tris = new List<int>();
		HashSet<Node> skipped = Nodes(skip);
		foreach (Node top in Nodes(tops, ordered: true))
		{
			var welder = new Welder();
			var own = new List<int>();
			Gather(top, frame, skipped, Array.Empty<string>(), welder, own);
			int offset = verts.Count;
			verts.AddRange(welder.Vertices);
			tris.AddRange(own.Select(t => t + offset));
		}
		return Mesh(verts.ToArray(), tris.ToArray());
	}

	/// <summary>A man (Y up) standing on y = 0, centred on x / z.</summary>
	public GDict Stand(GDict mesh)
	{
		Vector3[] v = mesh["v"].AsVector3Array();
		Aabb box = Box(v);
		var offset = new Vector3(-box.GetCenter().X, -box.Position.Y, -box.GetCenter().Z);
		for (int i = 0; i < v.Length; i++)
			v[i] += offset;
		return Mesh(v, mesh["t"].AsInt32Array());
	}

	public string ObjText(GDict mesh, string name)
	{
		var text = new StringBuilder();
		text.Append("# ").Append(name).Append(" - made by TY helper (1:100, millimetres, Y up)\n");
		text.Append("o ").Append(name.Replace(' ', '_')).Append('\n');
		foreach (Vector3 p in mesh["v"].AsVector3Array())
			text.Append("v ").Append(GdMath.Fixed(p.X, 4)).Append(' ').Append(GdMath.Fixed(p.Y, 4)).Append(' ')
					.Append(GdMath.Fixed(p.Z, 4)).Append('\n');
		int[] t = mesh["t"].AsInt32Array();
		for (int i = 0; i + 2 < t.Length; i += 3)
			text.Append("f ").Append(t[i] + 1).Append(' ').Append(t[i + 1] + 1).Append(' ').Append(t[i + 2] + 1).Append('\n');
		return text.ToString();
	}

	/// <summary>
	/// The entries of one 3MF (path in the zip -> bytes): every object on the floor, in rows along X, the layout
	/// centred on the plate. Objects with "zup" true (STL parts) are already in 3MF axes; others are Godot meshes.
	/// </summary>
	public GDict ThreeMf(GArray objects, string title)
	{
		var list = objects.Select(o => o.AsGodotDictionary()).ToList();
		var meshes = new List<(Vector3[] V, Vector3 Size)>();
		foreach (GDict o in list)
		{
			Vector3[] v = o["mesh"].AsGodotDictionary()["v"].AsVector3Array();
			if (!(o.ContainsKey("zup") && o["zup"].AsBool()))
				for (int i = 0; i < v.Length; i++)
					v[i] = new Vector3(v[i].X, -v[i].Z, v[i].Y);     // a rotation, so the winding stays outward
			Aabb box = Box(v);
			Vector3 offset = -box.Position;                          // corner at 0, on z = 0
			for (int i = 0; i < v.Length; i++)
				v[i] += offset;
			meshes.Add((v, box.Size));
		}
		// shelf layout: the place of every object's corner
		var places = new List<Vector2>();
		double x = 0.0, y = 0.0, rowDepth = 0.0, width = 0.0;
		foreach (var (_, size) in meshes)
		{
			if (x > 0.0 && x + size.X > PlateWidth)
			{
				x = 0.0;
				y += rowDepth + Gap;
				rowDepth = 0.0;
			}
			places.Add(new Vector2((float)x, (float)y));
			x += size.X + Gap;
			width = Math.Max(width, x - Gap);
			rowDepth = Math.Max(rowDepth, size.Y);
		}
		Vector2 corner = PlateCentre - new Vector2((float)width, (float)(y + rowDepth)) / 2f;

		var model = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
		model.Append("<model unit=\"millimeter\" xml:lang=\"en-US\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\">\n");
		model.Append(" <metadata name=\"Application\">TY helper</metadata>\n <metadata name=\"Title\">")
				.Append(Xml(title)).Append("</metadata>\n <resources>\n");
		var build = new StringBuilder();
		for (int i = 0; i < list.Count; i++)
		{
			Vector3[] v = meshes[i].V;
			Vector2 at = corner + places[i];
			int[] t = list[i]["mesh"].AsGodotDictionary()["t"].AsInt32Array();
			model.Append($" <object id=\"{i + 1}\" name=\"{Xml(list[i]["name"].AsString())}\" type=\"model\">\n  <mesh>\n   <vertices>\n");
			foreach (Vector3 p in v)
				model.Append("    <vertex x=\"").Append(GdMath.Fixed(p.X, 4)).Append("\" y=\"").Append(GdMath.Fixed(p.Y, 4))
						.Append("\" z=\"").Append(GdMath.Fixed(p.Z, 4)).Append("\"/>\n");
			model.Append("   </vertices>\n   <triangles>\n");
			for (int k = 0; k + 2 < t.Length; k += 3)
				model.Append("    <triangle v1=\"").Append(t[k]).Append("\" v2=\"").Append(t[k + 1])
						.Append("\" v3=\"").Append(t[k + 2]).Append("\"/>\n");
			if (t.Length == 0)
				model.Append('\n');
			model.Append("   </triangles>\n  </mesh>\n </object>\n");
			build.Append($"  <item objectid=\"{i + 1}\" transform=\"1 0 0 0 1 0 0 0 1 {GdMath.Fixed(at.X, 3)} {GdMath.Fixed(at.Y, 3)} 0\" printable=\"1\"/>\n");
		}
		model.Append(" </resources>\n <build>\n").Append(build).Append(" </build>\n</model>\n");
		const string types = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n"
				+ " <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n"
				+ " <Default Extension=\"model\" ContentType=\"application/vnd.ms-package.3dmanufacturing-3dmodel+xml\"/>\n</Types>\n";
		const string rels = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n"
				+ " <Relationship Target=\"/3D/3dmodel.model\" Id=\"rel-1\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/>\n</Relationships>\n";
		return new GDict
		{
			{ "[Content_Types].xml", Encoding.UTF8.GetBytes(types) },
			{ "_rels/.rels", Encoding.UTF8.GetBytes(rels) },
			{ "3D/3dmodel.model", Encoding.UTF8.GetBytes(model.ToString()) },
		};
	}

	private static string Xml(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
			.Replace("'", "&apos;").Replace("\"", "&quot;");

	private static GDict Mesh(Vector3[] v, int[] t) => new() { { "v", v }, { "t", t } };

	private static Aabb Box(Vector3[] v)
	{
		var box = new Aabb(v[0], Vector3.Zero);
		foreach (Vector3 p in v)
			box = box.Expand(p);
		return box;
	}

	private static HashSet<Node> Nodes(GArray array) => new(Nodes(array, ordered: true));

	private static IEnumerable<Node> Nodes(GArray array, bool ordered) =>
			array.Select(v => v.As<Node>()).Where(n => n != null);

	private static void Gather(Node top, Node frame, HashSet<Node> skip, string[] skipMaterials, Welder welder,
			List<int> tris)
	{
		var stack = new Stack<Node>();
		stack.Push(top);
		while (stack.Count > 0)
		{
			Node n = stack.Pop();
			if (skip.Contains(n) || n is Node3D { Visible: false })
				continue;
			foreach (Node child in n.GetChildren())
				stack.Push(child);
			if (n is not MeshInstance3D { Mesh: not null } instance)
				continue;
			// a skinned mesh follows its skeleton, not its own transform:
			// v' = skeleton * sum(w * bone global pose * bind) * v
			Skeleton3D skeleton = instance.Skin != null ? instance.GetParent() as Skeleton3D : null;
			Transform3D place = TransformIn(skeleton != null ? skeleton : instance, frame);
			var bones = Array.Empty<Transform3D>();
			if (skeleton != null)
				bones = Enumerable.Range(0, instance.Skin.GetBindCount()).Select(k =>
				{
					int bone = instance.Skin.GetBindBone(k);
					return skeleton.GetBoneGlobalPose(bone < 0 ? k : bone) * instance.Skin.GetBindPose(k);
				}).ToArray();
			Mesh mesh = instance.Mesh;
			for (int s = 0; s < mesh.GetSurfaceCount(); s++)
			{
				string material = mesh.SurfaceGetMaterial(s)?.ResourceName ?? "";
				if (skipMaterials.Any(prefix => material.StartsWith(prefix, StringComparison.Ordinal))
						|| (mesh is ArrayMesh array && array.SurfaceGetPrimitiveType(s) != Godot.Mesh.PrimitiveType.Triangles))
					continue;
				AddSurface(mesh.SurfaceGetArrays(s), place, skeleton != null, bones, welder, tris);
			}
		}
	}

	private static void AddSurface(GArray arrays, Transform3D place, bool skinned, Transform3D[] bones,
			Welder welder, List<int> tris)
	{
		Vector3[] positions = arrays[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
		int count = positions.Length;
		if (count == 0)
			return;
		var placed = new Vector3[count];
		Variant boneData = arrays[(int)Godot.Mesh.ArrayType.Bones];
		int[] boneIndices = boneData.VariantType == Variant.Type.Nil ? null : boneData.AsInt32Array();
		if (skinned && boneIndices != null && boneIndices.Length >= count)
		{
			float[] weights = arrays[(int)Godot.Mesh.ArrayType.Weights].AsFloat32Array();
			int per = boneIndices.Length / count;
			for (int i = 0; i < count; i++)
			{
				Vector3 sum = Vector3.Zero;
				double total = 0.0;
				for (int k = 0; k < per; k++)
				{
					float w = weights[i * per + k];
					if (w <= 0f)
						continue;
					int b = boneIndices[i * per + k];
					if (b >= bones.Length)
						continue;
					sum += bones[b] * positions[i] * w;
					total += w;
				}
				placed[i] = place * (total > 0.0 ? sum / (float)total : positions[i]);
			}
		}
		else
			for (int i = 0; i < count; i++)
				placed[i] = place * positions[i];

		Variant indexData = arrays[(int)Godot.Mesh.ArrayType.Index];
		int[] indices = indexData.VariantType == Variant.Type.Nil ? Array.Empty<int>() : indexData.AsInt32Array();
		if (indices.Length == 0)
			indices = Enumerable.Range(0, count - count % 3).ToArray();
		var remap = new int[count];
		for (int i = 0; i < count; i++)
			remap[i] = welder.Add(placed[i]);
		// Godot's front faces are clockwise: written the other way round (counter-clockwise = outward)
		for (int t = 0; t + 2 < indices.Length; t += 3)
		{
			int a = remap[indices[t]], b = remap[indices[t + 2]], c = remap[indices[t + 1]];
			if (a == b || b == c || a == c)
				continue;                                // collapsed by the weld
			tris.Add(a);
			tris.Add(b);
			tris.Add(c);
		}
	}

	/// <summary>`n`'s transform in `frame`'s space (walks the parents: works outside the scene tree).</summary>
	private static Transform3D TransformIn(Node n, Node frame)
	{
		Transform3D t = Transform3D.Identity;
		for (Node current = n; current != null && current != frame; current = current.GetParent())
			if (current is Node3D spatial)
				t = spatial.Transform * t;
		return t;
	}
}
