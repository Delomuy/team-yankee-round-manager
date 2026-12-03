using System;
using Godot;
using GDict = Godot.Collections.Dictionary;

using TYHelper;

/// <summary>
/// Pictures of a 3D-printed token as it will come out of the printer: the triangles of the files drawn on a grid, one
/// filament number per pixel, then the 0.4 mm nozzle simulated like Bambu Studio's Arachne walls: parts narrower than
/// MinFeature vanish and parts narrower than MinWall are printed MinWall wide. No shared state, so it can run on a
/// worker thread. GDScript calls the static rasterize / simulate / render.
/// </summary>
[GlobalClass]
public partial class TokenRaster : RefCounted
{
	private const double MinFeature = 0.1;     // mm: Arachne "minimum feature size"
	private const double MinWall = 0.34;       // mm: Arachne "minimum wall width"
	private const int MaxFilament = 4;

	// For GDScript (a new object per call, so they can run on a WorkerThreadPool thread):
	public static GDict rasterize(GDict flat, Vector2[] outline, double px_mm) => new TokenRaster().Rasterize(flat, outline, px_mm);

	public static GDict simulate(GDict r) => new TokenRaster().Simulate(r);

	public static GDict render(GDict flat, Vector2[] outline, double px_mm, GDict colours) =>
			new TokenRaster().Render(flat, outline, px_mm, colours);

	/// <summary>{"w", "h", "px", "origin" (mm of pixel 0,0's corner), "labels" (0 = outside, 1..4)}.</summary>
	public GDict Rasterize(GDict flat, Vector2[] outline, double pxMm)
	{
		var lo = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
		var hi = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
		foreach (Vector2 p in outline)
		{
			lo = new Vector2(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y));
			hi = new Vector2(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y));
		}
		Vector2 origin = lo - new Vector2((float)pxMm, (float)pxMm) * 2f;
		int w = (int)Math.Ceiling(((double)hi.X - origin.X) / pxMm) + 2;
		int h = (int)Math.Ceiling(((double)hi.Y - origin.Y) / pxMm) + 2;
		var labels = new byte[w * h];
		Fill(labels, w, h, origin, (float)pxMm, flat["base"].AsVector2Array(), 1);
		if (flat.ContainsKey("layers"))
		{
			GDict layers = flat["layers"].AsGodotDictionary();
			foreach (Variant f in layers.Keys)
				Fill(labels, w, h, origin, (float)pxMm, layers[f].AsVector2Array(), (byte)f.AsInt32());
		}
		return new GDict { { "w", w }, { "h", h }, { "px", pxMm }, { "origin", origin }, { "labels", labels } };
	}

	/// <summary>The nozzle applied to a raster: {"labels" as printed, "changed" (1 = prints in another filament)}.</summary>
	public GDict Simulate(GDict raster)
	{
		(byte[] labels, byte[] changed) = Print(raster["labels"].AsByteArray(), raster["w"].AsInt32(),
				raster["h"].AsInt32(), raster["px"].AsDouble());
		return new GDict { { "labels", labels }, { "changed", changed } };
	}

	/// <summary>One colour per filament ({1..4: Color}), outside transparent; `mark` highlights changed pixels.</summary>
	public Image Picture(byte[] labels, int w, int h, GDict colours, byte[] changed, bool mark)
	{
		var table = new byte[MaxFilament + 1][];
		for (int f = 0; f <= MaxFilament; f++)
		{
			Color c = f == 0 ? new Color(0, 0, 0, 0) : colours.ContainsKey(f) ? colours[f].AsColor() : Colors.Magenta;
			table[f] = new[] { Byte(c.R), Byte(c.G), Byte(c.B), Byte(c.A) };
		}
		byte[] highlight = { 0, 200, 255, 255 };
		bool marking = mark && changed.Length == w * h;
		var data = new byte[w * h * 4];
		for (int i = 0; i < w * h; i++)
			Buffer.BlockCopy(marking && changed[i] == 1 ? highlight : table[labels[i]], 0, data, i * 4, 4);
		return Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
	}

	/// <summary>{"printed", "marked" (Images), "size_mm", "origin", "changed" (pixel count)}.</summary>
	public GDict Render(GDict flat, Vector2[] outline, double pxMm, GDict colours)
	{
		GDict r = Rasterize(flat, outline, pxMm);
		int w = r["w"].AsInt32(), h = r["h"].AsInt32();
		(byte[] labels, byte[] changed) = Print(r["labels"].AsByteArray(), w, h, pxMm);
		int n = 0;
		foreach (byte v in changed)
			n += v;
		return new GDict
		{
			{ "printed", Picture(labels, w, h, colours, Array.Empty<byte>(), false) },
			{ "marked", Picture(labels, w, h, colours, changed, true) },
			{ "size_mm", new Vector2(w, h) * (float)pxMm },
			{ "origin", r["origin"] },
			{ "changed", n },
		};
	}

	private static byte Byte(float channel) => (byte)Math.Clamp(MathF.Round(channel * 255f, MidpointRounding.AwayFromZero), 0f, 255f);

	/// <summary>Every pixel whose centre lies in one of the triangles (edges included).</summary>
	private static void Fill(byte[] labels, int w, int h, Vector2 origin, float pxMm, Vector2[] tris, byte value)
	{
		const float eps = -1e-6f;
		for (int k = 0; k + 2 < tris.Length; k += 3)
		{
			Vector2 a = (tris[k] - origin) / pxMm, b = (tris[k + 1] - origin) / pxMm, c = (tris[k + 2] - origin) / pxMm;
			float area = (b - a).Cross(c - a);
			if (Math.Abs(area) < 1e-9f)
				continue;
			if (area < 0f)
				(b, c) = (c, b);
			int x0 = Math.Clamp((int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))), 0, w - 1);
			int x1 = Math.Clamp((int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))), 0, w - 1);
			int y0 = Math.Clamp((int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))), 0, h - 1);
			int y1 = Math.Clamp((int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))), 0, h - 1);
			Vector2 ab = b - a, bc = c - b, ca = a - c;
			for (int y = y0; y <= y1; y++)
				for (int x = x0; x <= x1; x++)
				{
					var p = new Vector2(x + 0.5f, y + 0.5f);
					if (ab.Cross(p - a) >= eps && bc.Cross(p - b) >= eps && ca.Cross(p - c) >= eps)
						labels[y * w + x] = value;
				}
		}
	}

	private static (byte[] Labels, byte[] Changed) Print(byte[] source, int w, int h, double pxMm)
	{
		var labels = (byte[])source.Clone();
		// 1. parts narrower than MinFeature are not printed: their pixels take the colour around them
		labels = GiveToNeighbours(labels, Thin(labels, w, h, MinFeature * 0.5 / pxMm), w, h);
		// 2. parts narrower than MinWall are printed MinWall wide: they spread into the colours beside them
		bool[] narrow = Thin(labels, w, h, MinWall * 0.5 / pxMm);
		int grow3 = GdMath.Round((MinWall - MinFeature) * 0.25 / pxMm * 3.0);
		if (grow3 > 0)
		{
			var grown = (byte[])labels.Clone();
			var seeds = new bool[w * h];
			for (int f = 1; f <= MaxFilament; f++)
			{
				bool any = false;
				for (int i = 0; i < w * h; i++)
				{
					seeds[i] = narrow[i] && labels[i] == f;
					any |= seeds[i];
				}
				if (!any)
					continue;
				int[] d = TokenEmblem.Chamfer(seeds, w, h, false);
				for (int i = 0; i < w * h; i++)
					if (labels[i] != 0 && labels[i] != f && !narrow[i] && d[i] <= grow3)
						grown[i] = (byte)f;
			}
			labels = grown;
		}
		var changed = new byte[w * h];
		for (int i = 0; i < w * h; i++)
			changed[i] = (byte)(labels[i] != source[i] ? 1 : 0);
		return (labels, changed);
	}

	/// <summary>Pixels in parts of their filament narrower than 2 x `rad` pixels (morphological opening).</summary>
	private static bool[] Thin(byte[] labels, int w, int h, double rad)
	{
		var result = new bool[w * h];
		int r3 = GdMath.Round(rad * 3.0);
		if (r3 < 2)
			return result;
		var seeds = new bool[w * h];
		for (int f = 1; f <= MaxFilament; f++)
		{
			if (Array.IndexOf(labels, (byte)f) < 0)
				continue;
			for (int i = 0; i < w * h; i++)
				seeds[i] = labels[i] != f;
			int[] d1 = TokenEmblem.Chamfer(seeds, w, h, true);
			for (int i = 0; i < w * h; i++)
				seeds[i] = d1[i] > r3;
			int[] d2 = TokenEmblem.Chamfer(seeds, w, h, false);
			for (int i = 0; i < w * h; i++)
				if (labels[i] == f && d2[i] > r3 + 1)
					result[i] = true;
		}
		return result;
	}

	/// <summary>Gives each marked pixel the filament most of its unmarked neighbours have (repeats inwards).</summary>
	private static byte[] GiveToNeighbours(byte[] labels, bool[] marked, int w, int h)
	{
		var votes = new TokenEmblem.Votes();
		for (int sweep = 0; sweep < 8; sweep++)
		{
			int left = 0;
			var next = (byte[])labels.Clone();
			var was = (bool[])marked.Clone();          // votes read the state before this sweep
			for (int y = 0; y < h; y++)
				for (int x = 0; x < w; x++)
				{
					int i = y * w + x;
					if (!marked[i])
						continue;
					votes.Clear();
					for (int dy = -1; dy <= 1; dy++)
						for (int dx = -1; dx <= 1; dx++)
						{
							int nx = x + dx, ny = y + dy;
							if (nx < 0 || ny < 0 || nx >= w || ny >= h)
								continue;
							int j = ny * w + nx;
							if (was[j] || labels[j] == 0)
								continue;
							votes.Add(labels[j]);
						}
					if (votes.Empty)
					{
						left++;
						continue;
					}
					next[i] = (byte)votes.Winner();
					marked[i] = false;
				}
			labels = next;
			if (left == 0)
				break;
		}
		return labels;
	}
}
