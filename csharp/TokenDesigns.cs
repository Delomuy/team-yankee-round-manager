using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

using TYHelper;

/// <summary>
/// The 3D-printable game tokens: each one's shape, texts and pictures as flat outlines in mm (x right, y down, centred
/// on 0,0), measured on the Team Yankee token sheet (the HQ token is our own). Texts are the glyph outlines of
/// DejaVu Sans Condensed Bold, picked for a 0.4 mm nozzle (capitals at least ~2.2 mm). Design() gives
/// {"outline", "marks": outlines of everything in the second colour, holes included}; marks must not cross each other
/// or the edge. GDScript calls the snake_case statics (the token list for GDScript: CardDefs.TOKENS).
/// </summary>
[GlobalClass]
public partial class TokenDesigns : RefCounted
{
	/// <summary>id, name on the dialog, copies on the token sheet (CardDefs.TOKENS for GDScript).</summary>
	public static readonly GArray TOKENS = new()
	{
		new GDict { ["id"] = "ranged_in", ["name"] = "Ranged In", ["count"] = 1 },
		new GDict { ["id"] = "foxholes", ["name"] = "Foxholes", ["count"] = 2 },
		new GDict { ["id"] = "bailed_out", ["name"] = "Bailed Out", ["count"] = 4 },
		new GDict { ["id"] = "pinned_down", ["name"] = "Pinned Down", ["count"] = 2 },
		new GDict { ["id"] = "bogged_down", ["name"] = "Bogged Down", ["count"] = 4 },
		new GDict { ["id"] = "gone_to_ground", ["name"] = "Gone to Ground", ["count"] = 2 },
		new GDict { ["id"] = "minefield", ["name"] = "Minefield", ["count"] = 3 },
		new GDict { ["id"] = "anti_aircraft", ["name"] = "Anti-aircraft", ["count"] = 4 },
		new GDict { ["id"] = "hq", ["name"] = "HQ", ["count"] = 2 },
		new GDict { ["id"] = "leader", ["name"] = "Leader", ["count"] = 4 },
		new GDict { ["id"] = "move", ["name"] = "Move", ["count"] = 6 },
	};

	private static TokenDesigns _shared;              // keeps the font and the emblem analyses

	private static TokenDesigns Shared() => _shared ??= new TokenDesigns();

	/// <summary>The Leader token's emblem picture reduced to its colours, for a token `scale` times the normal size
	/// (cached). (GDScript default was scale 1.0.)</summary>
	public static GDict leader_emblem(Image img, double scale) => Shared().LeaderEmblem(img, scale);

	public static GArray ids()
	{
		var res = new GArray();
		foreach (Variant t in TOKENS)
			res.Add(t.AsGodotDictionary()["id"].AsString());
		return res;
	}

	public static GDict info(string id)
	{
		foreach (Variant t in TOKENS)
			if (t.AsGodotDictionary()["id"].AsString() == id)
				return t.AsGodotDictionary();
		return new GDict();
	}

	/// <summary>The name of the font the letters are made from ("" = none found).</summary>
	public static string font_name() => Shared().FontName();

	/// <summary>The flat drawing of a token, `scale` times the original size. `extra` (Leader only): {"emblem": Image,
	/// "filaments": [filament per emblem colour]}; with an emblem the result also has "emblem" and "filament_colours".
	/// (GDScript defaults were scale 1.0, extra {}.)</summary>
	public static GDict design(string id, double scale, GDict extra) => Shared().Design(id, scale, extra);

	/// <summary>Signed area (positive = clockwise on screen with y down).</summary>
	public static double area(Vector2[] c) => Area(c);

	private const string FontPath = "res://assets/fonts/DejaVuSansCondensed-Bold.ttf";
	private static readonly string[] FontNames = { "DejaVu Sans Condensed", "Arial Narrow", "Arial" };
	private const int GlyphSize = 200;          // font size the glyph outlines are read at, then scaled to mm
	private const double CurveStep = 0.18;      // mm: length of the straight pieces that replace curves
	private const double Tracking = 0.04;       // extra space between letters, as a part of the letter height
	private static readonly Vector2[] Bolt =     // the lightning flash in a box 1 wide, 1 high
	{
		new(0.32f, 0f), new(1f, 0f), new(0.68f, 0.40f), new(0.96f, 0.40f), new(0.22f, 1f), new(0.46f, 0.56f), new(0f, 0.56f),
	};
	private static readonly Vector2 EmblemBox = new(10f, 10f);       // mm, at size 100 %
	private static readonly Vector2 EmblemCentre = new(0f, 2.8f);

	private Font _font;
	private double _capPixels;
	private readonly Dictionary<(ulong, float, float), GDict> _analyses = new();

	/// <summary>The Leader token's emblem picture reduced to its colours (cached).</summary>
	public GDict LeaderEmblem(Image img, double scale)
	{
		Vector2 box = EmblemBox * (float)scale;
		var key = (img.GetInstanceId(), box.X, box.Y);
		if (!_analyses.TryGetValue(key, out GDict analysis))
			_analyses[key] = analysis = new TokenEmblem().Analyse(img, box);
		return analysis;
	}

	public string FontName() => GetFont()?.GetFontName() ?? "";

	/// <summary>
	/// `extra` (Leader only): {"emblem": Image, "filaments": [filament per emblem colour]}; without an emblem the
	/// Leader gets a star. With one the result also has "emblem" (TokenEmblem.Trace) and "filament_colours".
	/// </summary>
	public GDict Design(string id, double scale, GDict extra)
	{
		var outline = Array.Empty<Vector2>();
		var marks = new List<Vector2[]>();
		GDict emblem = null, filamentColours = null;
		switch (id)
		{
			case "leader":
				// same triangle as Bogged Down, 10 % bigger to leave room for an emblem
				outline = Rounded(new[] { V(0, -13), V(15, 13), V(-15, 13) }, 2.4);
				marks.AddRange(TextLine("LEADER", 2.6, V(0, 10), 17.0));
				Image img = extra.ContainsKey("emblem") ? extra["emblem"].As<Image>() : null;
				if (img != null)
				{
					GDict analysis = LeaderEmblem(img, scale);
					var tracer = new TokenEmblem();
					GArray filaments = extra.ContainsKey("filaments") ? extra["filaments"].AsGodotArray() : new GArray();
					if (filaments.Count != analysis["colours"].AsGodotArray().Count)
						filaments = tracer.DefaultFilaments(analysis, new Color(0.72f, 0.12f, 0.10f), new Color(0.96f, 0.96f, 0.94f));
					emblem = tracer.Trace(analysis, filaments, EmblemCentre * (float)scale);
					filamentColours = tracer.FilamentColours(analysis, filaments);
				}
				else
					marks.Add(Star(EmblemCentre + V(0, 0.6), 5.4));
				break;
			case "move":
				// an arrow pointing right: a rounded shaft joined to a rounded head (two convex shapes)
				Vector2[] shaft = Rounded(new[] { V(-15, -4.5), V(6, -4.5), V(6, 4.5), V(-15, 4.5) }, 1.2);
				Vector2[] head = Rounded(new[] { V(3, -8), V(15, 0), V(3, 8) }, 1.0);
				outline = Union(new[] { shaft, head })[0];
				marks.AddRange(TextLine("MOVE", 3.2, V(-5.5, 0), 16.0));
				break;
			case "ranged_in":
				outline = Circle(Vector2.Zero, 12.0);
				marks.AddRange(TextArc("RANGED IN", 2.8, -90.0, 11.1, 150.0));
				marks.AddRange(TextArc("RANGED IN", 2.8, 90.0, 11.1, 150.0));
				marks.Add(Circle(Vector2.Zero, 6.2));
				marks.Add(Circle(Vector2.Zero, 4.15));
				marks.Add(Circle(Vector2.Zero, 2.1));
				break;
			case "foxholes":
				outline = Rounded(new[] { V(-10.4, -8.5), V(10.4, -8.5), V(10.4, 8.5), V(-10.4, 8.5) }, 1.2);
				marks.AddRange(TextLine("FOXHOLES", 2.6, V(0, 5.9), 18.8));
				marks.Add(Lightning(V(0, -1.95), 10.4));
				break;
			case "bailed_out":
				outline = Circle(Vector2.Zero, 12.0);
				marks.AddRange(TextArc("BAILED OUT", 2.8, -90.0, 11.1, 150.0));
				marks.AddRange(TextArc("BAILED OUT", 2.8, 90.0, 11.1, 150.0));
				marks.Add(Lightning(Vector2.Zero, 11.0));
				break;
			case "pinned_down":
				outline = Rounded(new[] { V(-14.3, 0), V(-8.8, -10.15), V(8.8, -10.15), V(14.3, 0), V(8.8, 10.15), V(-8.8, 10.15) }, 1.0);
				marks.AddRange(TextLine("PINNED", 2.6, V(0, -7.4), 15.0));
				marks.AddRange(TextLine("DOWN", 2.6, V(0, 7.4), 15.0));
				marks.Add(Lightning(Vector2.Zero, 10.2));
				break;
			case "bogged_down":
				outline = Rounded(new[] { V(0, -11.8), V(13.6, 11.8), V(-13.6, 11.8) }, 2.2);
				marks.AddRange(TextLine("BOGGED", 2.4, V(0, 5), 16.0));
				marks.AddRange(TextLine("DOWN", 2.4, V(0, 8.9), 16.0));
				marks.Add(Lightning(V(0, -1), 7.6));
				break;
			case "gone_to_ground":
				outline = Rounded(new[] { V(-16.8, -7.1), V(16.8, -7.1), V(16.8, 7.1), V(-16.8, 7.1) }, 1.0);
				marks.AddRange(TextLine("GONE TO GROUND", 2.4, V(0, -4.5), 31.6));
				marks.Add(Lightning(V(0, 1.9), 8.4));
				break;
			case "minefield":
				outline = Circle(Vector2.Zero, 12.0);
				marks.AddRange(TextArc("MINEFIELD", 2.8, -122.0, 11.1, 125.0));
				marks.AddRange(TextArc("MINEFIELD", 2.8, 58.0, 11.1, 125.0));
				marks.AddRange(SkullAndBones(V(0, 0.3)));
				break;
			case "anti_aircraft":
				Vector2[] octagon = Enumerable.Range(0, 8).Select(k =>
				{
					double a = Radians(22.5 + 45.0 * k);
					return V(15.69 * Math.Cos(a), 13.85 * Math.Sin(a));
				}).ToArray();
				outline = Rounded(octagon, 1.0);
				marks.AddRange(TextArc("ANTI-AIRCRAFT", 2.8, -90.0, 11.6, 168.0));
				marks.Add(Lightning(V(0, 3.4), 13.0));
				break;
			case "hq":
				outline = Circle(Vector2.Zero, 12.0);
				marks.AddRange(TextArc("HEADQUARTERS", 2.6, -90.0, 11.1, 176.0));
				marks.AddRange(TextLine("HQ", 6.0, V(0, -0.6), 13.0));
				marks.Add(Star(V(0, 6.6), 2.3));
				break;
		}
		if (scale != 1.0)
		{
			outline = Moved(outline, p => p * (float)scale);
			marks = marks.Select(c => Moved(c, p => p * (float)scale)).ToList();
		}
		var kept = new GArray();
		foreach (Vector2[] mark in marks)
		{
			Vector2[] cleaned = Clean(mark);
			if (cleaned.Length < 3 || Math.Abs(Area(cleaned)) <= 0.0005)
				continue;
			// a nudge of a few 1/100000 mm per outline: letters on one baseline are no longer exactly in line, which
			// made the triangulation leave zero-area slivers (open mesh edges)
			Vector2 nudge = new Vector2(1.3e-5f, 2.9e-5f) * (kept.Count + 1);
			for (int i = 0; i < cleaned.Length; i++)
				cleaned[i] += nudge;
			kept.Add(cleaned);
		}
		var result = new GDict { { "outline", Clean(outline) }, { "marks", kept } };
		if (emblem is { Count: > 0 })
		{
			result["emblem"] = emblem;
			result["filament_colours"] = filamentColours;
		}
		return result;
	}

	// ------------------------------------------------------------------ outlines

	private static Vector2 V(double x, double y) => new((float)x, (float)y);

	private static double Radians(double degrees) => degrees * (Math.PI / 180.0);

	private static Vector2[] Moved(Vector2[] c, Func<Vector2, Vector2> move) => c.Select(move).ToArray();

	private static Vector2[] Circle(Vector2 centre, double r, int steps = 0)
	{
		int n = steps > 0 ? steps : Math.Clamp((int)Math.Ceiling(Math.Tau * r / 0.35), 24, 220);
		return Enumerable.Range(0, n).Select(k =>
		{
			double a = Math.Tau * k / n;
			return centre + V(Math.Cos(a), Math.Sin(a)) * (float)r;
		}).ToArray();
	}

	/// <summary>A convex polygon with its corners rounded to radius r.</summary>
	private static Vector2[] Rounded(Vector2[] poly, double r)
	{
		int n = poly.Length;
		Vector2 middle = Vector2.Zero;
		foreach (Vector2 p in poly)
			middle += p / n;
		var inward = new Vector2[n];
		for (int k = 0; k < n; k++)
		{
			Vector2 d = (poly[(k + 1) % n] - poly[k]).Normalized();
			var normal = new Vector2(-d.Y, d.X);
			inward[k] = normal.Dot(middle - poly[k]) < 0f ? -normal : normal;
		}
		var result = new List<Vector2>();
		for (int k = 0; k < n; k++)
		{
			int prev = (k - 1 + n) % n;
			Variant hit = Geometry2D.LineIntersectsLine(poly[prev] + inward[prev] * (float)r, poly[k] - poly[prev],
					poly[k] + inward[k] * (float)r, poly[(k + 1) % n] - poly[k]);
			Vector2 centre = hit.VariantType != Variant.Type.Nil ? hit.AsVector2() : poly[k];
			double a0 = (-inward[prev]).Angle(), a1 = (-inward[k]).Angle();
			double delta = Mathf.Wrap(a1 - a0, -Math.PI, Math.PI);
			int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(delta) * r / 0.25));
			for (int s = 0; s <= steps; s++)
			{
				double a = a0 + delta * s / steps;
				result.Add(centre + V(Math.Cos(a), Math.Sin(a)) * (float)r);
			}
		}
		return result.ToArray();
	}

	private static Vector2[] Lightning(Vector2 centre, double h)
	{
		double w = h * 0.72;
		return Bolt.Select(p => centre + V((p.X - 0.5) * w, (p.Y - 0.5) * h)).ToArray();
	}

	/// <summary>A five-pointed star, point up, `r` = centre to point.</summary>
	private static Vector2[] Star(Vector2 centre, double r) => Enumerable.Range(0, 10).Select(k =>
	{
		double a = Radians(-90.0 + 36.0 * k);
		return centre + V(Math.Cos(a), Math.Sin(a)) * (float)(k % 2 == 0 ? r : r * 0.45);
	}).ToArray();

	/// <summary>A skull over two crossed bones: the outline plus the eyes, nose and teeth as holes.</summary>
	private static List<Vector2[]> SkullAndBones(Vector2 c)
	{
		var parts = new List<Vector2[]>();
		foreach (double sign in new[] { -1.0, 1.0 })
		{
			Vector2 dir = V(sign, 1).Normalized();
			Vector2 e1 = c + V(0, 0.4) - dir * 5f, e2 = c + V(0, 0.4) + dir * 5f;
			var perp = new Vector2(-dir.Y, dir.X);
			parts.Add(new[] { e1 + perp * 0.5f, e2 + perp * 0.5f, e2 - perp * 0.5f, e1 - perp * 0.5f });
			foreach (Vector2 e in new[] { e1, e2 })
			{
				Vector2 away = (e - c - V(0, 0.4)).Normalized();
				parts.Add(Circle(e + away * 0.15f + perp * 0.55f, 0.72, 28));
				parts.Add(Circle(e + away * 0.15f - perp * 0.55f, 0.72, 28));
			}
		}
		parts.Add(Circle(c + V(0, -1), 3.1, 72));
		parts.Add(Rounded(new[] { c + V(-1.9, 0.6), c + V(1.9, 0.6), c + V(1.9, 3.6), c + V(-1.9, 3.6) }, 0.5));
		List<Vector2[]> result = Union(parts);
		result.Add(Circle(c + V(-1.25, -0.6), 0.95, 32));
		result.Add(Circle(c + V(1.25, -0.6), 0.95, 32));
		result.Add(new[] { c + V(0, 0.55), c + V(0.48, 1.4), c + V(-0.48, 1.4) });
		foreach (double x in new[] { -0.6, 0.6 })
			result.Add(new[] { c + V(x - 0.25, 2.1), c + V(x + 0.25, 2.1), c + V(x + 0.25, 3.0), c + V(x - 0.25, 3.0) });
		return result;
	}

	/// <summary>The outline of overlapping shapes put together (plus any hole they close in).</summary>
	private static List<Vector2[]> Union(IReadOnlyList<Vector2[]> polys)
	{
		Vector2[] joined = polys[0];
		var extra = new List<Vector2[]>();
		for (int k = 1; k < polys.Count; k++)
		{
			var merged = Geometry2D.MergePolygons(joined, polys[k]).ToList();
			int best = 0;
			for (int j = 0; j < merged.Count; j++)
				if (Math.Abs(Area(merged[j])) > Math.Abs(Area(merged[best])))
					best = j;
			joined = merged[best];
			extra.AddRange(merged.Where((_, j) => j != best));
		}
		extra.Insert(0, joined);
		return extra;
	}

	// ------------------------------------------------------------------ text

	private Font GetFont()
	{
		if (_font != null)
			return _font;
		if (ResourceLoader.Exists(FontPath))
		{
			var file = (FontFile)GD.Load<FontFile>(FontPath).Duplicate();
			file.Hinting = TextServer.Hinting.None;
			_font = file;
		}
		else
			_font = new SystemFont { FontNames = FontNames, FontWeight = 700, Hinting = TextServer.Hinting.None };
		return _font;
	}

	/// <summary>Height of a capital H in glyph units.</summary>
	private double CapHeightPixels()
	{
		if (_capPixels > 0.0)
			return _capPixels;
		TextServer text = TextServerManager.GetPrimaryInterface();
		Rid font = GetFont().GetRids()[0];
		long glyph = text.FontGetGlyphIndex(font, GlyphSize, 'H', 0);
		GDict contours = text.FontGetGlyphContours(font, GlyphSize, glyph);
		double top = double.PositiveInfinity, bottom = double.NegativeInfinity;
		if (contours.ContainsKey("points"))
			foreach (Vector3 p in contours["points"].AsVector3Array())
			{
				top = Math.Min(top, p.Y);
				bottom = Math.Max(bottom, p.Y);
			}
		_capPixels = bottom > top ? bottom - top : GlyphSize * 0.72;
		return _capPixels;
	}

	/// <summary>The outlines of a line of text with capitals `cap` mm high, baseline y = 0, from x = 0; and its width.</summary>
	private (List<Vector2[]> Contours, double Width) Glyphs(string line, double cap)
	{
		Font font = GetFont();
		TextServer text = TextServerManager.GetPrimaryInterface();
		double k = cap / CapHeightPixels();
		Rid shaped = text.CreateShapedText();
		text.ShapedTextAddString(shaped, line, font.GetRids(), GlyphSize);
		var glyphs = text.ShapedTextGetGlyphs(shaped).ToList();
		text.FreeRid(shaped);
		double pen = 0.0, track = cap * Tracking;
		var result = new List<Vector2[]>();
		foreach (GDict glyph in glyphs)
		{
			GDict contours = text.FontGetGlyphContours(glyph["font_rid"].AsRid(), glyph["font_size"].AsInt32(),
					glyph["index"].AsInt64());
			Vector2 offset = glyph.ContainsKey("offset") ? glyph["offset"].AsVector2() : Vector2.Zero;
			Vector2 at = V(pen + offset.X * k, offset.Y * k);
			result.AddRange(Flatten(contours, k).Select(c => Moved(c, p => p + at)));
			pen += glyph["advance"].AsDouble() * k + track;
		}
		return (result, Math.Max(pen - track, 0.0));
	}

	/// <summary>Glyph outlines (points tagged on-curve / conic / cubic) as straight-sided polygons in mm.</summary>
	private static List<Vector2[]> Flatten(GDict contours, double k)
	{
		var result = new List<Vector2[]>();
		if (!contours.ContainsKey("points"))
			return result;
		Vector3[] points = contours["points"].AsVector3Array();
		int start = 0;
		foreach (int end in contours["contours"].AsInt32Array())
		{
			var p = new List<Vector2>();
			var t = new List<int>();
			for (int i = start; i <= end; i++)
			{
				p.Add(new Vector2(points[i].X, points[i].Y) * (float)k);
				t.Add((int)points[i].Z & 3);
			}
			start = end + 1;
			if (p.Count < 3)
				continue;
			// implied on-curve points between two conic control points
			var all = new List<(Vector2 P, int Tag)>();
			for (int i = 0; i < p.Count; i++)
			{
				int j = (i + 1) % p.Count;
				all.Add((p[i], t[i]));
				if (t[i] == 0 && t[j] == 0)
					all.Add(((p[i] + p[j]) * 0.5f, 1));
			}
			int s = all.FindIndex(e => e.Tag == 1);
			if (s < 0)
				continue;
			int m = all.Count;
			var r = Enumerable.Range(0, m).Select(i => all[(s + i) % m]).ToArray();
			var poly = new List<Vector2> { r[0].P };
			Vector2 current = r[0].P;
			for (int i = 1; i <= m;)
			{
				int kind = r[i % m].Tag;
				if (kind == 1)
				{
					current = r[i % m].P;
					poly.Add(current);
					i += 1;
				}
				else if (kind == 0)
				{
					Vector2 c1 = r[i % m].P, to = r[(i + 1) % m].P;
					int n = Math.Clamp((int)Math.Ceiling(((double)current.DistanceTo(c1) + c1.DistanceTo(to)) / CurveStep), 2, 16);
					for (int q = 1; q <= n; q++)
					{
						float f = (float)((double)q / n);
						poly.Add(current.Lerp(c1, f).Lerp(c1.Lerp(to, f), f));
					}
					current = to;
					i += 2;
				}
				else
				{
					Vector2 a = r[i % m].P, b = r[(i + 1) % m].P, to = r[(i + 2) % m].P;
					int n = Math.Clamp((int)Math.Ceiling(((double)current.DistanceTo(a) + a.DistanceTo(b) + b.DistanceTo(to)) / CurveStep), 2, 20);
					for (int q = 1; q <= n; q++)
						poly.Add(current.BezierInterpolate(a, b, to, (float)((double)q / n)));
					current = to;
					i += 3;
				}
			}
			if (poly.Count > 1 && poly[^1].DistanceTo(poly[0]) < 0.0001)
				poly.RemoveAt(poly.Count - 1);
			result.Add(poly.ToArray());
		}
		return result;
	}

	/// <summary>Text on a straight line, centred on `centre` (middle of the capitals), at most `maxWidth` mm wide.</summary>
	private List<Vector2[]> TextLine(string line, double cap, Vector2 centre, double maxWidth)
	{
		var (contours, width) = Glyphs(line, cap);
		if (width > maxWidth && width > 0.0)
		{
			cap *= maxWidth / width * 0.99;
			(contours, width) = Glyphs(line, cap);
		}
		// the real capital height of the laid-out glyphs (the highest point above the baseline)
		double top = 0.0;
		foreach (Vector2[] c in contours)
			foreach (Vector2 p in c)
				top = Math.Min(top, p.Y);
		Vector2 origin = V(centre.X - width * 0.5, centre.Y + (top < 0.0 ? -top : cap) * 0.5);
		return contours.Select(c => Moved(c, p => p + origin)).ToList();
	}

	/// <summary>
	/// Text bent round a circle, tops outwards, read clockwise: centred on `centreDegrees` (0 = right, 90 = down), the
	/// tops of the capitals `topRadius` mm from the middle; the letters shrink to fit `maxDegrees`.
	/// </summary>
	private List<Vector2[]> TextArc(string line, double cap, double centreDegrees, double topRadius, double maxDegrees)
	{
		var (contours, width) = Glyphs(line, cap);
		double middle = topRadius - cap * 0.5;
		double span = width / middle;
		if (span > Radians(maxDegrees))
			return TextArc(line, cap * Radians(maxDegrees) / span * 0.99, centreDegrees, topRadius, maxDegrees);
		double baseRadius = topRadius - cap;
		double start = Radians(centreDegrees) - span * 0.5;
		return contours.Select(c => Moved(c, p =>
		{
			double a = start + p.X / middle;
			return V(Math.Cos(a), Math.Sin(a)) * (float)(baseRadius - p.Y);
		})).ToList();
	}

	// ------------------------------------------------------------------ helpers

	/// <summary>Signed area (positive = clockwise on screen with y down).</summary>
	public static double Area(Vector2[] c)
	{
		double s = 0.0;
		for (int i = 0; i < c.Length; i++)
		{
			Vector2 a = c[i], b = c[(i + 1) % c.Length];
			s += (double)a.X * b.Y - (double)b.X * a.Y;
		}
		return s * 0.5;
	}

	public double SignedArea(Vector2[] c) => Area(c);

	/// <summary>Drops repeated points and points on a straight line between their neighbours.</summary>
	private static Vector2[] Clean(Vector2[] c)
	{
		Vector2[] pts = (Vector2[])c.Clone();
		bool changed = true;
		while (changed && pts.Length >= 3)
		{
			changed = false;
			var result = new List<Vector2>(pts.Length);
			int n = pts.Length;
			for (int i = 0; i < n; i++)
			{
				Vector2 prev = result.Count == 0 ? pts[(i - 1 + n) % n] : result[^1];
				Vector2 p = pts[i], next = pts[(i + 1) % n];
				if (p.DistanceTo(prev) < 0.003 || Math.Abs((p - prev).Cross(next - p)) < 1e-7)
				{
					changed = true;
					continue;
				}
				result.Add(p);
			}
			pts = result.ToArray();
		}
		return pts;
	}
}
