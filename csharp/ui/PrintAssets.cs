using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using TYHelper;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Nation flags and emblems for the printed cards (CardFace, CardPrint). Stored in the assets folder:
///   assets/flags/&lt;prefix&gt;.png                 the flag behind the card (one per nation)
///   assets/emblems/&lt;prefix&gt;/&lt;name&gt;.png         emblems beside the card name (any number per nation, e.g. the US
///                                              army star and the navy emblem)
/// Files put there by hand may also sit straight in assets/flags/ or assets/emblems/, named after the nation (its
/// name "Israeli", shown name, or prefix "israel"; case, spaces, "-" and "_" do not matter): such an emblem is
/// listed under its file name. Any of EXTENSIONS, SVG included: SVG files are drawn at SVG_SIDE pixels.
///   assets/emblems/emblem_choices.json         {"default": {nation: emblem name}, "cards": {card id: emblem name},
///                                              "pictures": {card id: {scale, x, y}}} (picture place on printed cards)
/// Run from the Godot editor the files go into res://assets; in an exported program into user://assets, which is
/// looked at first. Pictures are re-saved as PNG (at most MAX_SIDE pixels); SVG files are drawn at SVG_SIDE pixels
/// and kept as PNG too. UI: FlagsEmblemsDialog, and the "Emblem when printed" drop-down in the card window
/// (CardBrowser). GDScript reads SVG_SIDE / CHOICES_FILE through svg_side() / choices_file(), and sets the smoke
/// test's folder with set_dir_override().
/// </summary>
[GlobalClass]
public partial class PrintAssets : RefCounted
{
	public const string RES_DIR = "res://assets";
	public const string USER_DIR = "user://assets";
	public const int MAX_SIDE = 1600;
	/// <summary>An SVG emblem or flag is drawn this big (longest side, pixels): when it is added (then kept as PNG) or
	/// when an SVG put in the folder by hand is read.</summary>
	public const int SVG_SIDE = 1200;
	public const string CHOICES_FILE = "emblems/emblem_choices.json";
	public static readonly string[] EXTENSIONS = { "png", "jpg", "jpeg", "webp", "svg" };

	private static readonly Dictionary<string, Texture2D> Cache = new();   // path -> Texture2D or null
	private static GDict _choices = new();
	private static bool _choicesLoaded;
	/// <summary>When set, everything is read from and written to this one folder (the smoke test).</summary>
	private static string _dirOverride = "";

	public static int svg_side() => SVG_SIDE;

	public static string choices_file() => CHOICES_FILE;

	public static void set_dir_override(string dir) => _dirOverride = dir;

	public static string dir_override() => _dirOverride;

	private static string[] Dirs() => _dirOverride != "" ? new[] { _dirOverride } : new[] { USER_DIR, RES_DIR };

	public static string save_dir()
	{
		if (_dirOverride != "")
			return _dirOverride;
		return OS.HasFeature("editor") ? RES_DIR : USER_DIR;
	}

	private static string Prefix(string nation) => UnitDatabase.Instance.prefix_of(nation);

	// ------------------------------------------------------------------ flags

	public static string flag_path(string nation)
	{
		foreach (string d in Dirs())
		{
			string p = FindImage(d.PathJoin("flags").PathJoin(Prefix(nation)));
			if (p != "")
				return p;
		}
		foreach (string d in Dirs())                    // put there by hand, named after the nation
		{
			foreach (string b in NamedAfter(d.PathJoin("flags"), nation))
			{
				string p = FindImage(d.PathJoin("flags").PathJoin(b));
				if (p != "")
					return p;
			}
		}
		return "";
	}

	public static Texture2D flag_texture(string nation) => LoadTexture(flag_path(nation));

	/// <summary>Copies any picture file as the nation's flag. Returns "" or the error text.</summary>
	public static string set_flag(string nation, string source)
	{
		clear_flag(nation);
		return Store(source, save_dir().PathJoin("flags").PathJoin(Prefix(nation) + ".png"));
	}

	public static void clear_flag(string nation)
	{
		foreach (string d in Dirs())
		{
			RemoveImage(d.PathJoin("flags").PathJoin(Prefix(nation)));
			foreach (string b in NamedAfter(d.PathJoin("flags"), nation))
				RemoveImage(d.PathJoin("flags").PathJoin(b));
		}
	}

	/// <summary>The picture files straight in `dir` named after `nation` (its name, shown name or prefix; case, spaces,
	/// "-" and "_" ignored), as names without extension.</summary>
	private static List<string> NamedAfter(string dir, string nation)
	{
		var outList = new List<string>();
		if (!DirAccess.DirExistsAbsolute(dir))
			return outList;
		string[] keys = { Norm(nation), Norm(Prefix(nation)), Norm(RulesDB.nation_label(nation)), Norm(NationDB.label(nation)) };
		foreach (string file in DirAccess.GetFilesAt(dir))
		{
			string name = TrimSuffix(TrimSuffix(file, ".import"), ".remap");
			if (EXTENSIONS.Contains(GdPath.Ext(name).ToLowerInvariant()) && keys.Contains(Norm(GdPath.Base(name)))
					&& !outList.Contains(GdPath.Base(name)))
				outList.Add(GdPath.Base(name));
		}
		return outList;
	}

	private static string Norm(string s) => s.ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");

	private static string TrimSuffix(string s, string suffix) => s.EndsWith(suffix, StringComparison.Ordinal) ? s[..^suffix.Length] : s;

	// ------------------------------------------------------------------ emblems

	/// <summary>The emblem names of a nation, sorted (the file names without extension).</summary>
	public static string[] emblems(string nation)
	{
		var seen = new List<string>();
		void See(string n)
		{
			if (!seen.Contains(n))
				seen.Add(n);
		}
		foreach (string d in Dirs())
		{
			foreach (string b in NamedAfter(d.PathJoin("emblems"), nation))     // put there by hand
				See(b);
			string dir = d.PathJoin("emblems").PathJoin(Prefix(nation));
			if (!DirAccess.DirExistsAbsolute(dir))
				continue;
			foreach (string file in DirAccess.GetFilesAt(dir))
			{
				string name = TrimSuffix(TrimSuffix(file, ".import"), ".remap");
				if (EXTENSIONS.Contains(GdPath.Ext(name).ToLowerInvariant()))
					See(GdPath.Base(name));
			}
		}
		string[] outArr = seen.ToArray();
		Array.Sort(outArr, CodepointCompare);
		return outArr;
	}

	/// <summary>Godot's String &lt; (code points in order), for PackedStringArray.sort().</summary>
	private static int CodepointCompare(string a, string b)
	{
		int[] x = a.EnumerateRunes().Select(r => r.Value).ToArray();
		int[] y = b.EnumerateRunes().Select(r => r.Value).ToArray();
		for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
			if (x[i] != y[i])
				return x[i] < y[i] ? -1 : 1;
		return x.Length.CompareTo(y.Length);
	}

	public static Texture2D emblem_texture(string nation, string emblem)
	{
		if (emblem == "")
			return null;
		foreach (string d in Dirs())
		{
			string p = FindImage(d.PathJoin("emblems").PathJoin(Prefix(nation)).PathJoin(emblem));
			if (p != "")
				return LoadTexture(p);
		}
		foreach (string d in Dirs())                    // put there by hand, named after the nation
		{
			if (NamedAfter(d.PathJoin("emblems"), nation).Contains(emblem))
			{
				string p = FindImage(d.PathJoin("emblems").PathJoin(emblem));
				if (p != "")
					return LoadTexture(p);
			}
		}
		return null;
	}

	/// <summary>Adds a picture file as an emblem of the nation. The name is the file name (made unique), or `emblem`
	/// when not "". Returns {"name", "error"}.</summary>
	public static GDict add_emblem(string nation, string source, string emblem)
	{
		string b = safe_name(emblem != "" ? emblem : GdPath.Base(source.GetFile()));
		string[] taken = emblems(nation);
		string name = b;
		int n = 2;
		while (taken.Contains(name))
		{
			name = $"{b}-{n}";
			n++;
		}
		string err = Store(source, save_dir().PathJoin("emblems").PathJoin(Prefix(nation)).PathJoin(name + ".png"));
		return new GDict { { "name", err == "" ? name : "" }, { "error", err } };
	}

	public static void remove_emblem(string nation, string emblem)
	{
		foreach (string d in Dirs())
		{
			RemoveImage(d.PathJoin("emblems").PathJoin(Prefix(nation)).PathJoin(emblem));
			if (NamedAfter(d.PathJoin("emblems"), nation).Contains(emblem))
				RemoveImage(d.PathJoin("emblems").PathJoin(emblem));
		}
		EnsureChoices();
		GDict defaults = _choices["default"].AsGodotDictionary();
		if (Str(defaults, nation) == emblem)
			defaults.Remove(nation);
		GDict cards = _choices["cards"].AsGodotDictionary();
		foreach (Variant id in cards.Keys.ToArray())
		{
			if (cards[id].AsString() == emblem)
			{
				UnitData u = UnitDatabase.Instance.get_unit(new StringName(id.AsString()));
				if (u == null || u.nation == nation)
					cards.Remove(id);
			}
		}
		SaveChoices();
	}

	private static string Str(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.AsString() : "";

	/// <summary>The nation's default emblem: the one picked as default, else the first one, else "".</summary>
	public static string default_emblem(string nation)
	{
		EnsureChoices();
		string[] all = emblems(nation);
		string chosen = Str(_choices["default"].AsGodotDictionary(), nation);
		if (all.Contains(chosen))
			return chosen;
		return all.Length > 0 ? all[0] : "";
	}

	public static void set_default_emblem(string nation, string emblem)
	{
		EnsureChoices();
		if (emblem == "")
			_choices["default"].AsGodotDictionary().Remove(nation);
		else
			_choices["default"].AsGodotDictionary()[nation] = emblem;
		SaveChoices();
	}

	/// <summary>The emblem picked for one card ("" = the nation's default).</summary>
	public static string card_choice(string card_id)
	{
		EnsureChoices();
		return Str(_choices["cards"].AsGodotDictionary(), card_id);
	}

	public static void set_card_choice(string card_id, string emblem)
	{
		EnsureChoices();
		if (emblem == "")
			_choices["cards"].AsGodotDictionary().Remove(card_id);
		else
			_choices["cards"].AsGodotDictionary()[card_id] = emblem;
		SaveChoices();
	}

	/// <summary>The nation's default emblem as a picture, or null (used across the interface: title bars, card window ...).</summary>
	public static Texture2D nation_emblem(string nation) => nation != "" ? emblem_texture(nation, default_emblem(nation)) : null;

	/// <summary>The nation's default emblem shrunk to at most `px` pixels (for drop-down entries and small title strips,
	/// where a big texture would be drawn at its full size or look jagged), or null. Kept per nation and size.</summary>
	public static Texture2D emblem_icon(string nation, int px)
	{
		string key = $"icon|{nation}|{px}|{default_emblem(nation)}";
		if (Cache.TryGetValue(key, out Texture2D known))
			return known;
		Texture2D tex = Shrunk(nation_emblem(nation), px);
		Cache[key] = tex;
		return tex;
	}

	/// <summary>`full` as an ImageTexture at most `px` pixels big (null when there is no picture).</summary>
	private static Texture2D Shrunk(Texture2D full, int px)
	{
		if (full == null)
			return null;
		Image img = full.GetImage();
		if (img == null || img.IsEmpty())
			return null;
		if (img.IsCompressed())
			img.Decompress();
		double k = (double)px / Math.Max(img.GetWidth(), img.GetHeight());
		if (k < 1.0)
			img.Resize(Math.Max((int)(img.GetWidth() * k), 1), Math.Max((int)(img.GetHeight() * k), 1), Image.Interpolation.Lanczos);
		return ImageTexture.CreateFromImage(img);
	}

	/// <summary>The HQ emblem (white laurel + "HQ" on transparent), shown right of the name on HQ cards
	/// (UnitData.is_hq), with the nation's emblem on the left: card tiles, the card window and printed cards. File
	/// assets/hq_emblem.png (user://assets first, like the other pictures). Null when missing.</summary>
	public static Texture2D hq_emblem()
	{
		foreach (string d in Dirs())
		{
			string p = FindImage(d.PathJoin("hq_emblem"));
			if (p != "")
				return LoadTexture(p);
		}
		return null;
	}

	/// <summary>The HQ emblem shrunk to at most `px` pixels, or null. Cached per size.</summary>
	public static Texture2D hq_icon(int px)
	{
		string key = $"hq_icon|{px}";
		if (Cache.TryGetValue(key, out Texture2D known))
			return known;
		Texture2D tex = Shrunk(hq_emblem(), px);
		Cache[key] = tex;
		return tex;
	}

	/// <summary>The emblem printed on a card: its own choice if that emblem still exists, else the nation's default.</summary>
	public static string emblem_for(UnitData u)
	{
		string own = card_choice(u.id.ToString());
		if (own != "" && emblems(u.nation).Contains(own))
			return own;
		return default_emblem(u.nation);
	}

	/// <summary>How the picture sits on a card's printed front: {"scale": 1 = default size, "x", "y": shift in card
	/// pixels (10 per mm)}. Set in CardReviewDialog.</summary>
	public static GDict picture_layout(string card_id)
	{
		EnsureChoices();
		GDict pics = _choices["pictures"].AsGodotDictionary();
		if (!pics.TryGetValue(card_id, out Variant dv) || dv.VariantType != Variant.Type.Dictionary)
			return new GDict { { "scale", 1.0 }, { "x", 0.0 }, { "y", 0.0 } };
		GDict d = dv.AsGodotDictionary();
		double Num(string k, double dflt) => d.TryGetValue(k, out Variant v) ? v.AsDouble() : dflt;
		return new GDict { { "scale", Num("scale", 1.0) }, { "x", Num("x", 0.0) }, { "y", Num("y", 0.0) } };
	}

	/// <summary>Stores a card's picture size and shift (the default 1, 0, 0 removes the entry).</summary>
	public static void set_picture_layout(string card_id, double scale, double x, double y)
	{
		EnsureChoices();
		GDict pics = _choices["pictures"].AsGodotDictionary();
		if (EqualApprox(scale, 1.0) && Math.Abs(x) < CmpEpsilon && Math.Abs(y) < CmpEpsilon)
			pics.Remove(card_id);
		else
			pics[card_id] = new GDict
			{
				{ "scale", Math.Floor(scale / 0.01 + 0.5) * 0.01 },                         // snappedf(scale, 0.01)
				{ "x", Math.Round(x, MidpointRounding.AwayFromZero) },
				{ "y", Math.Round(y, MidpointRounding.AwayFromZero) },
			};
		SaveChoices();
	}

	private const double CmpEpsilon = 0.00001;           // GDScript is_equal_approx / is_zero_approx

	private static bool EqualApprox(double a, double b)
	{
		if (a == b)
			return true;
		double tolerance = Math.Max(CmpEpsilon * Math.Abs(a), CmpEpsilon);
		return Math.Abs(a - b) < tolerance;
	}

	/// <summary>A name usable as a file name: letters, digits, "-" and "_" (others become "-").</summary>
	public static string safe_name(string text)
	{
		var sb = new StringBuilder();
		foreach (Rune c in GdPath.Strip(text).EnumerateRunes())
		{
			int v = c.Value;
			bool keep = (v >= 'a' && v <= 'z') || (v >= 'A' && v <= 'Z') || (v >= '0' && v <= '9') || v == '_' || v == '-';
			sb.Append(keep ? c.ToString() : "-");
		}
		string outStr = sb.ToString();
		return outStr != "" ? outStr : "emblem";
	}

	/// <summary>An SVG file drawn as a picture whose longest side is `side` pixels (vector pictures have no size of their
	/// own that suits printing), or null when it cannot be read.</summary>
	public static Image load_svg(string path, int side)
	{
		byte[] data = FileAccess.GetFileAsBytes(path);
		if (data.Length == 0)
			return null;
		var probe = new Image();
		if (probe.LoadSvgFromBuffer(data, 1.0f) != Error.Ok || probe.IsEmpty())
			return null;
		double scale = (double)side / Math.Max(probe.GetWidth(), probe.GetHeight());
		var img = new Image();
		if (img.LoadSvgFromBuffer(data, (float)scale) != Error.Ok || img.IsEmpty())
			return null;
		return img;
	}

	/// <summary>Forgets loaded pictures and choices (after importing, or the smoke test).</summary>
	public static void forget_loaded()
	{
		Cache.Clear();
		_choicesLoaded = false;
	}

	// ------------------------------------------------------------------ files

	private static void EnsureChoices()
	{
		if (_choicesLoaded)
			return;
		_choicesLoaded = true;
		_choices = new GDict { { "default", new GDict() }, { "cards", new GDict() }, { "pictures", new GDict() } };
		foreach (string d in Dirs())
		{
			string p = d.PathJoin(CHOICES_FILE);
			if (FileAccess.FileExists(p))
			{
				Variant parsed = Json.ParseString(FileAccess.GetFileAsString(p));
				if (parsed.VariantType == Variant.Type.Dictionary)
				{
					GDict pd = parsed.AsGodotDictionary();
					foreach (string k in new[] { "default", "cards", "pictures" })
						if (pd.TryGetValue(k, out Variant v) && v.VariantType == Variant.Type.Dictionary)
							_choices[k] = v;
				}
				return;
			}
		}
	}

	private static void SaveChoices()
	{
		string p = save_dir().PathJoin(CHOICES_FILE);
		DirAccess.MakeDirRecursiveAbsolute(p.GetBaseDir());
		using FileAccess f = FileAccess.Open(p, FileAccess.ModeFlags.Write);
		if (f != null)
		{
			f.StoreString(Json.Stringify(_choices, "  ", true) + "\n");
			f.Close();
		}
	}

	/// <summary>The picture file `base`.&lt;ext&gt; that exists (also only imported, in an exported program), or "".</summary>
	private static string FindImage(string b)
	{
		foreach (string ext in EXTENSIONS)
		{
			string p = $"{b}.{ext}";
			if (FileAccess.FileExists(p) || ResourceLoader.Exists(p))
				return p;
		}
		return "";
	}

	private static void RemoveImage(string b)
	{
		foreach (string ext in EXTENSIONS)
		{
			string p = $"{b}.{ext}";
			foreach (string q in new[] { p, p + ".import" })
				if (FileAccess.FileExists(q))
					DirAccess.RemoveAbsolute(q);
			Cache.Remove(p);
		}
	}

	private static Texture2D LoadTexture(string path)
	{
		if (path == "")
			return null;
		if (Cache.TryGetValue(path, out Texture2D known))
			return known;
		Texture2D tex = null;
		if (FileAccess.FileExists(path))
		{
			Image img = GdPath.Ext(path).ToLowerInvariant() == "svg" ? load_svg(path, SVG_SIDE) : Image.LoadFromFile(path);
			if (img != null && !img.IsEmpty())
				tex = ImageTexture.CreateFromImage(img);
		}
		else if (ResourceLoader.Exists(path))
		{
			tex = GD.Load(path) as Texture2D;
		}
		Cache[path] = tex;
		return tex;
	}

	private static string Store(string source, string target)
	{
		Image img = GdPath.Ext(source).ToLowerInvariant() == "svg" ? load_svg(source, SVG_SIDE) : Image.LoadFromFile(source);
		if (img == null || img.IsEmpty())
			return Lang.Fill(Lang.T("%s is not a picture this program can read."), source.GetFile());
		int longest = Math.Max(img.GetWidth(), img.GetHeight());
		if (longest > MAX_SIDE)
		{
			double k = (double)MAX_SIDE / longest;
			img.Resize(Math.Max((int)(img.GetWidth() * k), 1), Math.Max((int)(img.GetHeight() * k), 1), Image.Interpolation.Lanczos);
		}
		DirAccess.MakeDirRecursiveAbsolute(target.GetBaseDir());
		Error err = img.SavePng(target);
		Cache.Remove(target);
		if (err != Error.Ok)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), target, (long)err);
		return "";
	}
}
