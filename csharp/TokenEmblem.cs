using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

using TYHelper;

/// <summary>
/// A nation emblem (any picture) made printable for a token: Analyse shrinks it to the emblem's box on a RES mm grid
/// and reduces it to at most MaxColours colours; DefaultFilaments gives each colour a filament; Trace removes parts
/// too narrow for a 0.4 mm nozzle and returns the outlines of each filament on pixel edges, so neighbouring colours
/// meet exactly. GDScript calls the snake_case statics.
/// </summary>
[GlobalClass]
public partial class TokenEmblem : RefCounted
{
	// default filament colours (user request 2026-11-21: white text on a red or blue background); CardDefs for GDScript
	public const int MAX_FILAMENTS = 4;
	public static readonly Color BACKGROUND_COLOUR = new(0.72f, 0.12f, 0.10f);    // red
	public static readonly Color BLUE_BACKGROUND = new(0.06f, 0.20f, 0.55f);
	public static readonly Color TEXT_COLOUR = new(0.96f, 0.96f, 0.94f);          // white

	/// <summary>-> {"w", "h", "labels", "colours", "share"}</summary>
	public static GDict analyse(Image img, Vector2 box_mm) => new TokenEmblem().Analyse(img, box_mm);

	/// <summary>Filament (1..4) for each colour of `analysis`. (GDScript defaults were BACKGROUND_COLOUR, TEXT_COLOUR.)</summary>
	public static GArray default_filaments(GDict analysis, Color background, Color text) =>
			new TokenEmblem().DefaultFilaments(analysis, background, text);

	/// <summary>Colour shown for each filament an emblem uses. -> {filament: Color}</summary>
	public static GDict filament_colours(GDict analysis, GArray filaments) => new TokenEmblem().FilamentColours(analysis, filaments);

	/// <summary>-> {"union", "layers"} in mm.</summary>
	public static GDict trace(GDict analysis, GArray filaments, Vector2 centre) => new TokenEmblem().Trace(analysis, filaments, centre);

	private const double Res = 0.0625;          // mm per pixel of the traced emblem
	private const double MinWidth = 0.4;        // mm: narrower parts are given to the colours around them
	private const int MaxColours = 4;
	public const int MaxFilaments = 4;

	public GDict Analyse(Image img, Vector2 boxMm)
	{
		var src = (Image)img.Duplicate();
		if (src.IsCompressed())
			src.Decompress();
		src.Convert(Image.Format.Rgba8);
		double k = Math.Min((double)boxMm.X / Res / src.GetWidth(), (double)boxMm.Y / Res / src.GetHeight());
		int w = Math.Max(1, GdMath.Round(src.GetWidth() * k));
		int h = Math.Max(1, GdMath.Round(src.GetHeight() * k));
		src.Resize(w, h, Image.Interpolation.Lanczos);
		var px = new Color[w * h];
		var opaque = new List<int>();
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				Color c = src.GetPixel(x, y);
				px[y * w + x] = c;
				if (c.A >= 0.5f)
					opaque.Add(y * w + x);
			}
		var labels = new byte[w * h];
		if (opaque.Count == 0)
			return Result(w, h, labels, new GArray(), new GArray());

		// k-means, started from colours far apart (a few spare: outlines and blends take some, small ones go)
		var centres = new List<Color> { px[opaque[0]] };
		while (centres.Count < MaxColours + 2)
		{
			int best = -1;
			double bestD = 0.0;
			for (int i = 0; i < opaque.Count; i += 7)
			{
				double d = double.PositiveInfinity;
				foreach (Color c in centres)
					d = Math.Min(d, Distance(px[opaque[i]], c));
				if (d > bestD)
				{
					bestD = d;
					best = opaque[i];
				}
			}
			if (best < 0 || bestD < 0.15)
				break;
			centres.Add(px[best]);
		}
		var assign = new int[opaque.Count];
		for (int round = 0; round < 12; round++)
		{
			var sums = new Vector3[centres.Count];
			var counts = new int[centres.Count];
			for (int i = 0; i < opaque.Count; i++)
			{
				Color c = px[opaque[i]];
				assign[i] = Nearest(c, centres);
				sums[assign[i]] += new Vector3(c.R, c.G, c.B);
				counts[assign[i]]++;
			}
			for (int j = 0; j < centres.Count; j++)
				if (counts[j] > 0)
				{
					Vector3 s = sums[j] / counts[j];
					centres[j] = new Color(s.X, s.Y, s.Z);
				}
		}
		// drop colours with very few pixels (edge blends): their pixels get the nearest kept colour
		var totals = new int[centres.Count];
		foreach (int a in assign)
			totals[a]++;
		List<int> kept = Enumerable.Range(0, centres.Count).Where(j => totals[j] >= opaque.Count * 0.03)
				.OrderByDescending(j => totals[j]).Take(MaxColours).ToList();
		List<Color> colours = kept.Select(j => centres[j]).ToList();
		var colourList = new GArray();
		var share = new GArray();
		foreach (int j in kept)
		{
			colourList.Add(centres[j]);
			share.Add((double)totals[j] / opaque.Count);
		}
		foreach (int i in opaque)
			labels[i] = (byte)(Nearest(px[i], colours) + 1);
		return Result(w, h, labels, colourList, share);
	}

	/// <summary>Filament (1..4) for each colour: close to the background's -> 1, to the text's -> 2, else 3 / 4.</summary>
	public GArray DefaultFilaments(GDict analysis, Color background, Color text)
	{
		var result = new GArray();
		var slots = new List<(int Slot, Color Colour)> { (1, background), (2, text) };
		foreach (Variant v in Colours(analysis))
		{
			Color c = v.AsColor();
			int f = 0;
			double toBackground = Distance(c, background), toText = Distance(c, text);
			if (Math.Min(toBackground, toText) < 0.25)
				f = toBackground <= toText ? 1 : 2;
			else
			{
				for (int slot = 3; slot <= MaxFilaments; slot++)
				{
					int at = slots.FindIndex(s => s.Slot == slot);
					if (at < 0)
					{
						slots.Add((slot, c));
						f = slot;
						break;
					}
					if (Distance(slots[at].Colour, c) < 0.15)
					{
						f = slot;
						break;
					}
				}
				if (f == 0)
				{
					double best = double.PositiveInfinity;
					foreach ((int slot, Color colour) in slots)
					{
						double d = Distance(colour, c);
						if (d < best)
						{
							best = d;
							f = slot;
						}
					}
				}
			}
			result.Add(f);
		}
		return result;
	}

	/// <summary>Colour shown for each filament an emblem uses: the first emblem colour put on it.</summary>
	public GDict FilamentColours(GDict analysis, GArray filaments)
	{
		var result = new GDict();
		GArray colours = Colours(analysis);
		for (int i = 0; i < Math.Min(colours.Count, filaments.Count); i++)
			if (!result.ContainsKey(filaments[i]))
				result[filaments[i]] = colours[i];
		return result;
	}

	/// <summary>Outlines in mm of the emblem centred at `centre`: {"union", "layers": {filament 2..4: outlines}}.</summary>
	public GDict Trace(GDict analysis, GArray filaments, Vector2 centre)
	{
		int w = analysis["w"].AsInt32(), h = analysis["h"].AsInt32();
		byte[] src = analysis["labels"].AsByteArray();
		var fil = new byte[w * h];
		for (int i = 0; i < w * h; i++)
		{
			int l = src[i];
			fil[i] = (byte)(l == 0 || l > filaments.Count ? 1 : filaments[l - 1].AsInt32());
		}
		fil = Clean(fil, w, h);
		Unpinch(fil, w, h);
		Vector2 origin = centre - new Vector2(w, h) * (float)Res * 0.5f;
		var layers = new GDict();
		var result = new GDict { { "union", Outlines(fil, w, h, v => v != 1, origin) }, { "layers", layers } };
		for (int f = 2; f <= MaxFilaments; f++)
		{
			int filament = f;
			GArray loops = Outlines(fil, w, h, v => v == filament, origin);
			if (loops.Count > 0)
				layers[f] = loops;
		}
		return result;
	}

	private static GDict Result(int w, int h, byte[] labels, GArray colours, GArray share) =>
			new() { { "w", w }, { "h", h }, { "labels", labels }, { "colours", colours }, { "share", share } };

	private static GArray Colours(GDict analysis) =>
			analysis.ContainsKey("colours") ? analysis["colours"].AsGodotArray() : new GArray();

	private static double Distance(Color a, Color b) => new Vector3(a.R - b.R, a.G - b.G, a.B - b.B).Length();

	private static int Nearest(Color c, List<Color> centres)
	{
		int best = 0;
		for (int j = 1; j < centres.Count; j++)
			if (Distance(c, centres[j]) < Distance(c, centres[best]))
				best = j;
		return best;
	}

	/// <summary>Gives every pixel in a part narrower than MinWidth the label most of its neighbours have.</summary>
	private static byte[] Clean(byte[] fil, int w, int h)
	{
		int rad3 = GdMath.Round(MinWidth * 0.5 / Res) * 3;
		var votes = new Votes();
		for (int pass = 0; pass < 2; pass++)
		{
			var thin = new bool[w * h];
			bool any = false;
			for (int f = 1; f <= MaxFilaments; f++)
			{
				if (Array.IndexOf(fil, (byte)f) < 0)
					continue;
				// outside the picture is the background (filament 1): it borders the other filaments, not filament 1
				var seeds = new bool[w * h];
				for (int i = 0; i < w * h; i++)
					seeds[i] = fil[i] != f;
				int[] d1 = Chamfer(seeds, w, h, f != 1);
				for (int i = 0; i < w * h; i++)
					seeds[i] = d1[i] > rad3;
				int[] d2 = Chamfer(seeds, w, h, false);
				for (int i = 0; i < w * h; i++)
					if (fil[i] == f && d2[i] > rad3 + 1)
					{
						thin[i] = true;
						any = true;
					}
			}
			if (!any)
				break;
			for (int sweep = 0; sweep < 6; sweep++)
			{
				int left = 0;
				var next = (byte[])fil.Clone();
				var was = (bool[])thin.Clone();          // votes read the state before this sweep
				for (int y = 0; y < h; y++)
					for (int x = 0; x < w; x++)
					{
						int i = y * w + x;
						if (!thin[i])
							continue;
						votes.Clear();
						for (int dy = -1; dy <= 1; dy++)
							for (int dx = -1; dx <= 1; dx++)
							{
								int nx = x + dx, ny = y + dy;
								int label = 1;
								if (nx >= 0 && ny >= 0 && nx < w && ny < h)
								{
									if (was[ny * w + nx])
										continue;
									label = fil[ny * w + nx];
								}
								votes.Add(label);
							}
						if (votes.Empty)
						{
							left++;
							continue;
						}
						next[i] = (byte)votes.Winner();
						thin[i] = false;
					}
				fil = next;
				if (left == 0)
					break;
			}
		}
		return fil;
	}

	/// <summary>
	/// Removes places where pixels of one filament (or of the coloured area) touch only at a corner: two outlines
	/// would share it and their walls one edge (a non-manifold mesh).
	/// </summary>
	private static void Unpinch(byte[] fil, int w, int h)
	{
		for (int round = 0; round < 20; round++)
		{
			bool changed = false;
			for (int y = 0; y < h - 1; y++)
				for (int x = 0; x < w - 1; x++)
				{
					int i = y * w + x;
					byte a = fil[i], b = fil[i + 1], c = fil[i + w], d = fil[i + w + 1];
					if ((a == d && b != a && c != a) || (a != 1 && d != 1 && b == 1 && c == 1))
					{
						fil[i + 1] = a;
						changed = true;
					}
					else if ((b == c && a != b && d != b) || (b != 1 && c != 1 && a == 1 && d == 1))
					{
						fil[i] = b;
						changed = true;
					}
				}
			if (!changed)
				return;
		}
	}

	/// <summary>Chamfer (3-4) distance to the nearest seed; outside the picture is a seed when `edgeSeed`.</summary>
	internal static int[] Chamfer(bool[] seeds, int w, int h, bool edgeSeed)
	{
		const int big = 1 << 28;
		int edge = edgeSeed ? 0 : big;
		var d = new int[w * h];
		for (int i = 0; i < d.Length; i++)
			d[i] = seeds[i] ? 0 : big;
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				int i = y * w + x;
				if (d[i] == 0)
					continue;
				int v = d[i];
				v = Math.Min(v, (x > 0 ? d[i - 1] : edge) + 3);
				v = Math.Min(v, (y > 0 ? d[i - w] : edge) + 3);
				v = Math.Min(v, (x > 0 && y > 0 ? d[i - w - 1] : edge) + 4);
				v = Math.Min(v, (x < w - 1 && y > 0 ? d[i - w + 1] : edge) + 4);
				d[i] = v;
			}
		for (int y = h - 1; y >= 0; y--)
			for (int x = w - 1; x >= 0; x--)
			{
				int i = y * w + x;
				if (d[i] == 0)
					continue;
				int v = d[i];
				v = Math.Min(v, (x < w - 1 ? d[i + 1] : edge) + 3);
				v = Math.Min(v, (y < h - 1 ? d[i + w] : edge) + 3);
				v = Math.Min(v, (x < w - 1 && y < h - 1 ? d[i + w + 1] : edge) + 4);
				v = Math.Min(v, (x > 0 && y < h - 1 ? d[i + w - 1] : edge) + 4);
				d[i] = v;
			}
		return d;
	}

	/// <summary>Closed outlines (mm) along the pixel edges of the pixels where `inside` is true.</summary>
	private static GArray Outlines(byte[] fil, int w, int h, Func<byte, bool> inside, Vector2 origin)
	{
		bool IsIn(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && inside(fil[y * w + x]);
		var edges = new Dictionary<Vector2I, List<Vector2I>>();   // start corner -> directions
		var order = new List<Vector2I>();                          // corners as first met
		void Add(Vector2I from, Vector2I direction)
		{
			if (!edges.TryGetValue(from, out List<Vector2I> list))
			{
				edges[from] = list = new List<Vector2I>(2);
				order.Add(from);
			}
			list.Add(direction);
		}
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				if (!IsIn(x, y))
					continue;
				if (!IsIn(x, y - 1))
					Add(new Vector2I(x, y), new Vector2I(1, 0));
				if (!IsIn(x + 1, y))
					Add(new Vector2I(x + 1, y), new Vector2I(0, 1));
				if (!IsIn(x, y + 1))
					Add(new Vector2I(x + 1, y + 1), new Vector2I(-1, 0));
				if (!IsIn(x - 1, y))
					Add(new Vector2I(x, y + 1), new Vector2I(0, -1));
			}
		var loops = new GArray();
		int cursor = 0;
		while (edges.Count > 0)
		{
			while (!edges.ContainsKey(order[cursor]))
				cursor++;
			Vector2I start = order[cursor], p = start, d = edges[start][0];
			var pts = new List<Vector2>();
			while (true)
			{
				List<Vector2I> outs = edges[p];
				Vector2I pick = outs[0];
				if (outs.Count > 1)
					foreach (Vector2I want in new[] { new Vector2I(-d.Y, d.X), d, new Vector2I(d.Y, -d.X) })   // right, straight, left
						if (outs.Contains(want))
						{
							pick = want;
							break;
						}
				outs.Remove(pick);
				if (outs.Count == 0)
					edges.Remove(p);
				if (pick != d || pts.Count == 0)
					pts.Add(origin + new Vector2(p.X, p.Y) * (float)Res);
				d = pick;
				p += pick;
				if (p == start || !edges.ContainsKey(p))          // back at the start: the loop is closed
					break;
			}
			if (pts.Count < 3)
				continue;
			// the start corner may sit in the middle of a straight side
			Vector2 a = pts[^1], b = pts[0], c = pts[1];
			if (Math.Abs((b - a).Cross(c - b)) < 1e-12)
				pts.RemoveAt(0);
			loops.Add(pts.ToArray());
		}
		return loops;
	}

	/// <summary>Counts of the labels around a pixel; a tie goes to the label met first.</summary>
	internal sealed class Votes
	{
		private readonly int[] _counts = new int[256];
		private readonly List<int> _order = new(9);

		public bool Empty => _order.Count == 0;

		public void Clear()
		{
			foreach (int label in _order)
				_counts[label] = 0;
			_order.Clear();
		}

		public void Add(int label)
		{
			if (_counts[label]++ == 0)
				_order.Add(label);
		}

		public int Winner()
		{
			int best = _order[0];
			foreach (int label in _order)
				if (_counts[label] > _counts[best])
					best = label;
			return best;
		}
	}
}
