using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The nations the program knows: the ones in the unit files plus the ones added in the program ("New nation...",
/// NationDialog). An added nation is kept in data/nations.json (user://custom_units/nations.json exported):
///   {"nations": [{"name": "French", "label": "France", "prefix": "french", "color": "#2a4f9a"}]}
/// name = as written in unit files, label = how it is shown (RulesDB.nation_label falls back to it), prefix = its
/// folder data/&lt;prefix&gt;/ and file prefix, color = the colour of its cards (CardTile.nation_color_for falls back to it).
/// </summary>
[GlobalClass]
public partial class NationDB : RefCounted
{
	public const string FILE_NAME = "nations.json";

	private static bool _loaded;
	private static readonly GDict Added = new();          // name -> {"name", "label", "prefix", "color"}

	private static UnitDatabase Units => UnitDatabase.Instance;

	private static GDict NationPrefix => Units.nation_prefix;

	/// <summary>Where nations.json is written (UnitDatabase.nations_file(); the smoke test redirects it).</summary>
	private static string FilePath() => Units.nations_file();

	private static void Ensure()
	{
		if (_loaded)
			return;
		_loaded = true;
		Added.Clear();
		var paths = new System.Collections.Generic.List<string> { FilePath() };
		if (Units.custom_dir_override == "")
		{
			paths = new() { Units.DATA_DIR.PathJoin(FILE_NAME), Units.CUSTOM_USER_DIR.PathJoin(FILE_NAME) };
			if (!OS.HasFeature("editor"))
				paths.Reverse();                          // exported: the user:// copy wins
		}
		foreach (string p in paths)
		{
			if (!FileAccess.FileExists(p))
				continue;
			Variant parsed = Json.ParseString(FileAccess.GetFileAsString(p));
			if (parsed.VariantType != Variant.Type.Dictionary)
				continue;
			GDict data = parsed.AsGodotDictionary();
			if (data.TryGetValue("nations", out Variant list))
				foreach (Variant n in list.AsGodotArray())
				{
					GDict d = n.AsGodotDictionary();
					string nm = (d.TryGetValue("name", out Variant v) ? v.AsString() : "").StripEdges();
					if (nm != "" && !Added.ContainsKey(nm))
						Added[nm] = new GDict
						{
							{ "name", nm }, { "label", d.TryGetValue("label", out Variant l) ? l.AsString() : nm },
							{ "prefix", d.TryGetValue("prefix", out Variant pr) ? pr.AsString() : prefix_for_name(nm) },
							{ "color", d.TryGetValue("color", out Variant c) ? c.AsString() : "" },
						};
				}
			break;
		}
		GDict prefixes = NationPrefix;
		foreach (Variant nm in Added.Keys)
			if (!prefixes.ContainsKey(nm))
				prefixes[nm] = Added[nm].AsGodotDictionary()["prefix"].AsString();
	}

	/// <summary>Forgets the added nations and reads the file again on the next call (not "reload": see CLAUDE.md).</summary>
	public static void forget_loaded() => _loaded = false;

	/// <summary>Every nation: the ones with cards and the added ones, sorted.</summary>
	public static GArray all()
	{
		Ensure();
		var result = new GArray();
		foreach (Variant uv in Units.units.Values)
		{
			string nation = uv.As<UnitData>().nation;
			if (nation != "" && !result.Contains(nation))
				result.Add(nation);
		}
		foreach (Variant nm in Added.Keys)
			if (!result.Contains(nm))
				result.Add(nm);
		result.Sort();
		return result;
	}

	public static bool is_added(string nation)
	{
		Ensure();
		return Added.ContainsKey(nation);
	}

	/// <summary>The added nation's label, or "".</summary>
	public static string label(string nation)
	{
		Ensure();
		return Added.TryGetValue(nation, out Variant d) && d.AsGodotDictionary().TryGetValue("label", out Variant l) ? l.AsString() : "";
	}

	/// <summary>The added nation's colour: {"ok": false} when it was not added or has none.</summary>
	public static GDict color(string nation)
	{
		Ensure();
		string c = Added.TryGetValue(nation, out Variant d) && d.AsGodotDictionary().TryGetValue("color", out Variant v) ? v.AsString() : "";
		if (c == "" || !Color.HtmlIsValid(c))
			return new GDict { { "ok", false } };
		return new GDict { { "ok", true }, { "color", Color.FromHtml(c) } };
	}

	/// <summary>"New Zealand" -&gt; "newzealand": lower case letters and digits only.</summary>
	public static string prefix_for_name(string name)
	{
		string result = new(name.ToLower().Where(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9').ToArray());
		return result != "" ? result : "nation";
	}

	/// <summary>Why a nation cannot be added with these values ("" = it can).</summary>
	public static string add_problem(string name, string prefix)
	{
		Ensure();
		string nm = name.StripEdges();
		if (nm == "")
			return Lang.T("Type the nation's name.");
		if (all().Contains(nm))
			return Lang.Fill(Lang.T("There is already a nation called %s."), nm);
		if (prefix_for_name(prefix) != prefix || prefix == "")
			return Lang.T("The file prefix may only hold lower-case letters and digits.");
		GDict prefixes = NationPrefix;
		foreach (Variant other in prefixes.Keys)
			if (prefixes[other].AsString() == prefix)
				return Lang.Fill(Lang.T("The file prefix %s is used by %s."), prefix, other.AsString());
		return "";
	}

	/// <summary>Adds a nation and saves nations.json. Returns "" or the error text.</summary>
	public static string add(string name, string shown, string prefix, Color col)
	{
		string p = add_problem(name, prefix);
		if (p != "")
			return p;
		string nm = name.StripEdges();
		Added[nm] = new GDict
		{
			{ "name", nm }, { "label", shown.StripEdges() != "" ? shown.StripEdges() : nm }, { "prefix", prefix }, { "color", "#" + col.ToHtml(false) },
		};
		NationPrefix[nm] = prefix;
		return Save();
	}

	/// <summary>Removes an added nation that has no cards left. Returns "" or why not.</summary>
	public static string remove(string name)
	{
		Ensure();
		if (!Added.ContainsKey(name))
			return Lang.Fill(Lang.T("%s was not added in the program."), name);
		foreach (Variant uv in Units.units.Values)
			if (uv.As<UnitData>().nation == name)
				return Lang.Fill(Lang.T("%s still has cards; delete them first."), name);
		Added.Remove(name);
		NationPrefix.Remove(name);
		return Save();
	}

	private static string Save()
	{
		string path = FilePath();
		if (!DirAccess.DirExistsAbsolute(path.GetBaseDir()))
			DirAccess.MakeDirRecursiveAbsolute(path.GetBaseDir());
		var names = new GArray(Added.Keys);
		names.Sort();
		var list = new GArray(names.Select(nm => Added[nm]));
		using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (f == null)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError());
		f.StoreString(Json.Stringify(new GDict
		{
			{ "_help", "Nations added in the program (Cards > Nations ... / New nation). "
					+ "name = as in the unit files, label = shown, prefix = file prefix, color = card colour." },
			{ "nations", list },
		}, "  ", false) + "\n");
		return "";
	}
}
