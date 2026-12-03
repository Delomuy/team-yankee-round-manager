using System;
using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The configurable icon of a model in the Battle tab. Pictures live in the model_icons folder and are named after a
/// card id ("TU102.png": every model of that card) or a type letter ("I.png": every infantry model without a card
/// icon). Looked up in user://model_icons first, then res://model_icons. Between the card picture and the type letter
/// comes the fowlist.com silhouette named for the card in model_icons/fowlist/card_icons.json (tools/fetch_icons.py).
/// No picture = a drawn symbol (ModelSymbol). GDScript reads the folder names through res_dir() / fowlist_dir() /
/// map_file().
/// </summary>
[GlobalClass]
public partial class ModelIcons : RefCounted
{
	public static readonly string[] EXTENSIONS = { "png", "jpg", "jpeg", "webp", "svg" };
	public const string RES_DIR = "res://model_icons";
	public const string USER_DIR = "user://model_icons";
	public const string FOWLIST_DIR = "fowlist";
	public const string MAP_FILE = "card_icons.json";
	public const int MAX_SIDE = 128;
	/// <summary>Most pictures in a formation's strip.</summary>
	public const int STRIP_MAX = 3;

	private static readonly Dictionary<string, Texture2D> Cache = new();   // key -> Texture2D (or null: looked, nothing found)
	private static readonly Dictionary<string, string> SiteMap = new();    // card id -> file name in model_icons/fowlist/
	private static bool _mapLoaded;

	public static string res_dir() => RES_DIR;

	public static string fowlist_dir() => FOWLIST_DIR;

	public static string map_file() => MAP_FILE;

	public static string save_dir() => OS.HasFeature("editor") ? RES_DIR : USER_DIR;

	private static List<string> Candidates(string key)
	{
		var outList = new List<string>();
		foreach (string dir in new[] { USER_DIR, RES_DIR })
			foreach (string ext in EXTENSIONS)
				outList.Add($"{dir}/{key}.{ext}");
		return outList;
	}

	private static Texture2D TextureOf(string key)
	{
		if (Cache.TryGetValue(key, out Texture2D known))
			return known;
		Texture2D tex = null;
		foreach (string p in Candidates(key))
		{
			tex = LoadFile(p);
			if (tex != null)
				break;
		}
		Cache[key] = tex;
		return tex;
	}

	/// <summary>A picture file as a texture; SVGs are drawn at MAX_SIDE so they stay sharp. null if missing or unreadable.</summary>
	private static Texture2D LoadFile(string p)
	{
		if (FileAccess.FileExists(p))
		{
			Image img = GdPath.Ext(p).ToLowerInvariant() == "svg" ? PrintAssets.load_svg(p, MAX_SIDE) : Image.LoadFromFile(p);
			if (img != null && !img.IsEmpty())
				return ImageTexture.CreateFromImage(img);
		}
		else if (ResourceLoader.Exists(p))
		{
			if (GD.Load(p) is Texture2D res)
				return res;
		}
		return null;
	}

	private static void LoadMap()
	{
		if (_mapLoaded)
			return;
		_mapLoaded = true;
		SiteMap.Clear();
		foreach (string dir in new[] { RES_DIR, USER_DIR })       // user:// last, so a map there wins
		{
			string path = $"{dir}/{FOWLIST_DIR}/{MAP_FILE}";
			if (!FileAccess.FileExists(path))
				continue;
			Variant data = Json.ParseString(FileAccess.GetFileAsString(path));
			if (data.VariantType == Variant.Type.Dictionary && data.AsGodotDictionary().TryGetValue("icons", out Variant iv)
					&& iv.VariantType == Variant.Type.Dictionary)
			{
				foreach (var (id, file) in iv.AsGodotDictionary())
					SiteMap[id.AsString()] = file.AsString();
			}
		}
	}

	/// <summary>The fowlist.com silhouette of a card (tools/fetch_icons.py), or null.</summary>
	public static Texture2D site_icon(string card_id)
	{
		LoadMap();
		if (!SiteMap.TryGetValue(card_id, out string file))
			return null;
		string key = $"{FOWLIST_DIR}/{file}";
		if (Cache.TryGetValue(key, out Texture2D known))
			return known;
		Texture2D tex = null;
		foreach (string dir in new[] { USER_DIR, RES_DIR })
		{
			tex = LoadFile($"{dir}/{key}");
			if (tex != null)
				break;
		}
		Cache[key] = tex;
		return tex;
	}

	/// <summary>The icon for a model: the card's own picture, else its fowlist.com silhouette, else the picture of its
	/// type letter, else null.</summary>
	public static Texture2D get_icon(string card_id, string letter)
	{
		Texture2D tex = TextureOf(card_id);
		if (tex == null)
			tex = site_icon(card_id);
		if (tex == null && letter != "")
			tex = TextureOf(letter);
		return tex;
	}

	/// <summary>The pictures that show what a formation is: its HQ, then the first card of each compulsory slot, one
	/// picture per kind of unit (the first word of the unit type: Tank, Infantry ...), each followed by its transport (the
	/// BMP of a BMP battalion, which tells it from a BTR-60 battalion whose infantry looks the same). At most STRIP_MAX.</summary>
	public static GArray formation_textures(FormationData f)
	{
		var cards = new List<string> { f.hq };
		foreach (Variant sv in f.slots)
		{
			GDict s = sv.AsGodotDictionary();
			string[] units = s["units"].AsStringArray();
			if (s["compulsory"].AsBool() && units.Length > 0)
				cards.Add(units[0]);
		}
		var ids = new List<string>();
		var kinds = new List<string>();
		foreach (string id in cards)
		{
			UnitData u = id != "" ? UnitDatabase.Instance.get_unit(new StringName(id)) : null;
			if (u == null)
				continue;
			string kind = FirstSlice(GdPath.Strip(u.unit_type)).ToLowerInvariant();
			if (!kinds.Contains(kind))
			{
				kinds.Add(kind);
				ids.Add(id);
			}
			if (u is GroundUnitData g)
			{
				string ride = g.transport_ids.Length > 0 ? g.transport_ids[0] : g.transport_id.ToString();
				if (ride != "" && !ids.Contains(ride))
					ids.Add(ride);
			}
		}
		var outArr = new GArray();
		foreach (string id in ids)
		{
			Texture2D tex = get_icon(id, "");
			if (tex != null && !outArr.Contains(tex))
				outArr.Add(tex);
			if (outArr.Count >= STRIP_MAX)
				break;
		}
		return outArr;
	}

	/// <summary>GDScript get_slice(" ", 0).</summary>
	private static string FirstSlice(string s)
	{
		int i = s.IndexOf(' ');
		return i < 0 ? s : s[..i];
	}

	/// <summary>The formation's pictures side by side, `height` px high (each at most twice as wide), or null when none
	/// of its cards has a picture. Used in formation drop-downs and on formation cards to tell formations apart. `light`
	/// paints every picture white (for the dark brown drop-down buttons and their dark lists). `min_width` pads the
	/// strip on the right so the names after it line up in a list. (GDScript defaults were light false, min_width 0.)</summary>
	public static Texture2D formation_strip(FormationData f, int height, bool light, int min_width)
	{
		if (f == null)
			return null;
		GArray texs = formation_textures(f);
		if (texs.Count == 0)
			return null;
		string key = $"strip|{height}|{(light ? "true" : "false")}|{min_width}";
		foreach (Variant t in texs)
			key += $"|{t.AsGodotObject().GetInstanceId()}";
		if (Cache.TryGetValue(key, out Texture2D known))
			return known;
		int gap = Math.Max(height / 5, 2);
		var parts = new List<Image>();
		int width = 0;
		foreach (Variant tv in texs)
		{
			Image img = tv.As<Texture2D>().GetImage();
			if (img == null || img.IsEmpty())
				continue;
			img = (Image)img.Duplicate();
			if (img.IsCompressed())
				img.Decompress();
			img.Convert(Image.Format.Rgba8);
			double k = Math.Min((double)height / img.GetHeight(), (double)(height * 2) / img.GetWidth());
			img.Resize(Math.Max((int)(img.GetWidth() * k), 1), Math.Max((int)(img.GetHeight() * k), 1), Image.Interpolation.Lanczos);
			parts.Add(img);
			width += img.GetWidth() + (parts.Count > 1 ? gap : 0);
		}
		if (parts.Count == 0)
			return null;
		Image strip = Image.CreateEmpty(Math.Max(width, min_width), height, false, Image.Format.Rgba8);
		int x = 0;
		foreach (Image img in parts)
		{
			strip.BlendRect(img, new Rect2I(Vector2I.Zero, img.GetSize()), new Vector2I(x, (height - img.GetHeight()) / 2));
			x += img.GetWidth() + gap;
		}
		if (light)
		{
			for (int py = 0; py < strip.GetHeight(); py++)
				for (int px = 0; px < strip.GetWidth(); px++)
				{
					Color c = strip.GetPixel(px, py);
					if (c.A > 0f)
						strip.SetPixel(px, py, new Color(1f, 1f, 1f, c.A));
				}
		}
		Texture2D tex = ImageTexture.CreateFromImage(strip);
		Cache[key] = tex;
		return tex;
	}

	public static bool has_icon(string key) => TextureOf(key) != null;

	/// <summary>Copies (and shrinks) a picture into the icon folder under `key` (a card id or a type letter).</summary>
	public static Error set_icon(string key, string source_path)
	{
		Image img = Image.LoadFromFile(source_path);
		if (img == null || img.IsEmpty())
			return Error.FileCantRead;
		int longest = Math.Max(img.GetWidth(), img.GetHeight());
		if (longest > MAX_SIDE)
		{
			double f = (double)MAX_SIDE / longest;
			img.Resize(Math.Max((int)(img.GetWidth() * f), 1), Math.Max((int)(img.GetHeight() * f), 1), Image.Interpolation.Lanczos);
		}
		clear_icon(key);
		DirAccess.MakeDirRecursiveAbsolute(save_dir());
		Error err = img.SavePng($"{save_dir()}/{key}.png");
		Cache.Remove(key);
		return err;
	}

	public static void clear_icon(string key)
	{
		foreach (string p in Candidates(key))
		{
			if (FileAccess.FileExists(p))
				DirAccess.RemoveAbsolute(p);
			if (FileAccess.FileExists(p + ".import"))
				DirAccess.RemoveAbsolute(p + ".import");
		}
		Cache.Remove(key);
	}
}
