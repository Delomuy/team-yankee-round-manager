using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The formations of every nation, loaded on first use from res://data/&lt;prefix&gt;/&lt;prefix&gt;_formation_data.json (one
/// file per nation, next to its unit file). The format is explained in the "_help" list of
/// data/ussr/ussr_formation_data.json. The Formations section (FormationEditor) changes formations with put() /
/// remove() and writes a nation's file with save_nation(): from the editor res://data/&lt;prefix&gt; is rewritten, an
/// exported program writes user://formations, which is then read instead of the res:// file of the same name.
/// </summary>
[GlobalClass]
public partial class FormationDB : RefCounted
{
	public const string DIR = "res://data";
	public const string USER_DIR = "user://formations";
	public const string SUFFIX = "_formation_data.json";

	private static bool _loaded;
	private static readonly Dictionary<string, FormationData> ById = new();
	private static readonly List<FormationData> Order = new();          // in file order
	private static readonly Dictionary<string, string> Files = new();   // nation -> file name
	private static readonly Dictionary<string, Variant> Help = new();   // file name -> its "_help" list (kept when saving)
	private static readonly List<string> HelpOrder = new();
	/// <summary>When set, save_nation writes here instead (the smoke test, so the real files are not touched).</summary>
	private static string _saveDirOverride = "";

	private static UnitDatabase Units => UnitDatabase.Instance;

	/// <summary>GDScript cannot set a C# static field: the smoke test calls this.</summary>
	public static void set_save_dir_override(string dir) => _saveDirOverride = dir;

	/// <summary>Reads the formation files now (when not read yet).</summary>
	public static void ensure_loaded()
	{
		if (_loaded)
			return;
		_loaded = true;
		var byName = new SortedDictionary<string, string>(System.StringComparer.Ordinal);    // file name -> path
		foreach (string path in UnitDatabase.FilesInNationDirs(DIR, SUFFIX))
			byName[path.GetFile()] = path;
		if (!OS.HasFeature("editor") && DirAccess.DirExistsAbsolute(USER_DIR))
			foreach (string file in DirAccess.GetFilesAt(USER_DIR))
				if (file.EndsWith(SUFFIX))
					byName[file] = USER_DIR.PathJoin(file);         // exported: the user:// copy wins
		foreach (string path in byName.Values)
			load_file(path);
		add_hq_formations();
	}

	/// <summary>Every HQ card (UnitData.is_hq, not attachments) that no formation uses as its HQ gets a blank formation
	/// named after the card without "HQ"; the nations that got new ones are saved. Returns how many were made.</summary>
	public static int add_hq_formations()
	{
		var used = new HashSet<string>(Order.Select(f => f.hq));
		var cards = new List<UnitData>();
		foreach (Variant uv in Units.units.Values)
		{
			UnitData u = uv.As<UnitData>();
			if (u.is_hq() && !u.is_attachment && !used.Contains(u.id.ToString()))
				cards.Add(u);
		}
		GdSort.SortCustom(cards, (a, b) => a.nation != b.nation
				? string.CompareOrdinal(a.nation, b.nation) < 0 : GdMath.NaturalNoCaseCompare(a.display_name, b.display_name) < 0);
		var nations = new List<string>();
		foreach (UnitData u in cards)
		{
			var f = new FormationData { nation = u.nation, name = name_from_hq(u.display_name), hq = u.id.ToString() };
			f.id = new_id(f.nation, f.name);
			ById[f.id] = f;
			Order.Add(f);
			if (!nations.Contains(u.nation))
				nations.Add(u.nation);
		}
		foreach (string n in nations)
		{
			string err = save_nation(n);
			if (err != "")
				GD.PushWarning(err);
		}
		return cards.Count;
	}

	/// <summary>The formation name for an HQ card: its name without the word "HQ".</summary>
	public static string name_from_hq(string card_name)
	{
		string[] words = card_name.StripEdges().Split(' ', System.StringSplitOptions.RemoveEmptyEntries).Where(w => w != "HQ").ToArray();
		string result = string.Join(" ", words).TrimSuffix(":").StripEdges();
		return result != "" ? result : card_name.StripEdges();
	}

	/// <summary>Forgets everything and reads the files again on the next call (not "reload": see CLAUDE.md).</summary>
	public static void forget_loaded()
	{
		_loaded = false;
		ById.Clear();
		Order.Clear();
		Files.Clear();
		Help.Clear();
		HelpOrder.Clear();
	}

	/// <summary>Reads one formation file. Returns how many formations it added.</summary>
	public static int load_file(string path)
	{
		Variant parsed = Json.ParseString(FileAccess.GetFileAsString(path));
		if (parsed.VariantType != Variant.Type.Dictionary)
		{
			GD.PushWarning($"Formation file {path} is not valid JSON");
			return 0;
		}
		GDict data = parsed.AsGodotDictionary();
		string nation = data.TryGetValue("nation", out Variant nv) ? nv.AsString() : "";
		string fileName = path.GetFile();
		if (nation != "" && !Files.ContainsKey(nation))
			Files[nation] = fileName;
		if (data.TryGetValue("_help", out Variant help))
		{
			if (!Help.ContainsKey(fileName))
				HelpOrder.Add(fileName);
			Help[fileName] = help;
		}
		int n = 0;
		if (data.TryGetValue("formations", out Variant list))
			foreach (Variant dv in list.AsGodotArray())
			{
				if (dv.VariantType != Variant.Type.Dictionary)
					continue;
				FormationData f = FormationData.from_dict(dv.AsGodotDictionary(), nation);
				if (f.id == "")
				{
					GD.PushWarning($"{fileName}: a formation has no id");
					continue;
				}
				if (ById.TryGetValue(f.id, out FormationData old))
				{
					GD.PushWarning($"{fileName}: formation id {f.id} is used twice; the later one wins");
					Order.Remove(old);
				}
				ById[f.id] = f;
				Order.Add(f);
				n++;
			}
		return n;
	}

	public static FormationData get_formation(string id)
	{
		ensure_loaded();
		return ById.TryGetValue(id, out FormationData f) ? f : null;
	}

	/// <summary>Formations of one nation ("" = every nation), in file order.</summary>
	public static GArray for_nation(string nation)
	{
		ensure_loaded();
		return new GArray(Order.Where(f => nation == "" || f.nation == nation).Select(f => (Variant)f));
	}

	/// <summary>The division names used by a nation's formations, sorted.</summary>
	public static string[] divisions(string nation)
	{
		var result = new GArray();
		foreach (Variant v in for_nation(nation))
		{
			string d = v.As<FormationData>().division;
			if (d != "" && !result.Contains(d))
				result.Add(d);
		}
		result.Sort();
		return result.Select(d => d.AsString()).ToArray();
	}

	/// <summary>Card ids named in some formation (HQs and slot units).</summary>
	public static GDict card_ids()
	{
		ensure_loaded();
		var result = new GDict();
		foreach (FormationData f in Order)
		{
			result[f.hq] = true;
			foreach (Variant s in f.slots)
				foreach (string uid in s.AsGodotDictionary()["units"].AsStringArray())
					result[uid] = true;
		}
		return result;
	}

	// ------------------------------------------------------------------ editing (FormationEditor)

	/// <summary>A formation id not used yet, made from the nation and the name ("soviet_btr_60_motor_rifle_battalion").</summary>
	public static string new_id(string nation, string fname)
	{
		ensure_loaded();
		var b = new StringBuilder();
		foreach (char c in $"{nation}_{fname}".ToLower())
			b.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '_');
		string baseId = b.ToString();
		while (baseId.Contains("__"))
			baseId = baseId.Replace("__", "_");
		baseId = baseId.StripEdges().TrimPrefix("_").TrimSuffix("_");
		if (baseId == "")
			baseId = "formation";
		string id = baseId;
		for (int n = 2; ById.ContainsKey(id); n++)
			id = $"{baseId}_{n}";
		return id;
	}

	/// <summary>Adds a formation or replaces the one with the same id (keeping its place in the list).</summary>
	public static void put(FormationData f)
	{
		ensure_loaded();
		if (ById.TryGetValue(f.id, out FormationData old))
			Order[Order.IndexOf(old)] = f;
		else
			Order.Add(f);
		ById[f.id] = f;
	}

	public static void remove(string id)
	{
		ensure_loaded();
		if (ById.TryGetValue(id, out FormationData f))
		{
			Order.Remove(f);
			ById.Remove(id);
		}
	}

	/// <summary>The smoke test: a formation known by id only (not listed with its nation).</summary>
	public static void register_for_test(FormationData f)
	{
		ensure_loaded();
		ById[f.id] = f;
	}

	public static void forget_for_test(string id) => ById.Remove(id);

	/// <summary>The file name of a nation's formations: the one it was read from, else &lt;prefix&gt;_formation_data.json.</summary>
	public static string file_name(string nation)
	{
		ensure_loaded();
		return Files.TryGetValue(nation, out string f) ? f : Units.prefix_of(nation) + SUFFIX;
	}

	/// <summary>Where save_nation writes: res://data/&lt;prefix&gt;/ from the Godot editor, user://formations exported.</summary>
	public static string save_path(string nation)
	{
		string fname = file_name(nation);
		string dir = USER_DIR;
		if (_saveDirOverride != "")
			dir = _saveDirOverride;
		else if (OS.HasFeature("editor"))
			dir = DIR.PathJoin(fname.TrimSuffix(SUFFIX));
		return dir.PathJoin(fname);
	}

	/// <summary>Writes every formation of `nation` to its file. Returns "" or the error text.</summary>
	public static string save_nation(string nation)
	{
		ensure_loaded();
		string path = save_path(nation);
		string dir = path.GetBaseDir();
		if (!DirAccess.DirExistsAbsolute(dir))
			DirAccess.MakeDirRecursiveAbsolute(dir);
		string fname = path.GetFile();
		var data = new GDict();
		if (!Help.ContainsKey(fname) && HelpOrder.Count > 0)
		{
			Help[fname] = Help[HelpOrder[0]];              // a new nation file gets the same explanation as the others
			HelpOrder.Add(fname);
		}
		if (Help.TryGetValue(fname, out Variant help))
			data["_help"] = help;
		data["nation"] = nation;
		data["formations"] = new GArray(for_nation(nation).Select(f => (Variant)f.As<FormationData>().to_dict()));
		using FileAccess file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (file == null)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError());
		file.StoreString(Json.Stringify(data, "  ", false) + "\n");
		Files[nation] = fname;
		return "";
	}
}
