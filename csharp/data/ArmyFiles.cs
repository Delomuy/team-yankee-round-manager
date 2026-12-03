using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Saved armies: one JSON file per army in the saved_army folder, named NAME_NATION_army.json ("Red Guard_Soviet_army.json").
/// From the Godot editor the folder is res://saved_army, exported user://saved_army. The format is Army.to_dict.
/// Used by the Saved armies page (SavedArmiesPage), the army name window and Import, export and print.
///
/// GDScript sees no default arguments on C# static functions: name_use and import_file always take every argument.
/// </summary>
[GlobalClass]
public partial class ArmyFiles : RefCounted
{
	public const string DIR = "res://saved_army";
	public const string USER_DIR = "user://saved_army";
	public const string SUFFIX = "_army.json";
	/// <summary>Characters a file name cannot hold (Windows); they become "-". "_" separates the parts.</summary>
	private static readonly string[] BadChars = { "\\", "/", ":", "*", "?", "\"", "<", ">", "|", "_" };

	/// <summary>When set, armies are saved here instead (the smoke test; set_dir_override, as GDScript cannot set a C#
	/// static field).</summary>
	private static string _dirOverride = "";

	public static void set_dir_override(string dir) => _dirOverride = dir;

	private static GArray Roster => (GArray)ArmyManager.Instance.roster;

	private static string NationLabel(string nation) => RulesDB.nation_label(nation);


	public static string folder() => _dirOverride != "" ? _dirOverride : (OS.HasFeature("editor") ? DIR : USER_DIR);

	/// <summary>The folder as a path the system understands (to open it in the file explorer).</summary>
	public static string folder_global() => ProjectSettings.GlobalizePath(folder());

	/// <summary>A name or nation made safe for a file name (also the print window's file names).</summary>
	public static string safe_name(string text) => Safe(text);

	private static string Safe(string text)
	{
		string result = text.StripEdges();
		foreach (string c in BadChars)
			result = result.Replace(c, "-");
		return result != "" ? result : "Army";
	}

	public static string file_name(Army army) => file_name_for(army.army_name, army.nation);

	public static string file_name_for(string army_name, string nation) => $"{Safe(army_name)}_{Safe(nation)}{SUFFIX}";

	public static string path_for(Army army) => folder().PathJoin(file_name(army));

	private static GDict Parse(string text)
	{
		Variant parsed = Json.ParseString(text);
		return parsed.VariantType == Variant.Type.Dictionary ? parsed.AsGodotDictionary() : null;
	}

	private static string Str(GDict d, string key, string fallback) => d.TryGetValue(key, out Variant v) ? v.AsString() : fallback;

	// ------------------------------------------------------------------ repeated names

	/// <summary>What two army names are compared on: the file-name form, any case ("Red/Guard" = "red-guard").</summary>
	public static string name_key(string army_name) => Safe(army_name).ToLower();

	/// <summary>Name and nation of every saved army file: [{path, name, nation}].</summary>
	public static GArray saved_names()
	{
		var result = new GArray();
		string dir = folder();
		if (!DirAccess.DirExistsAbsolute(dir))
			return result;
		foreach (string file in DirAccess.GetFilesAt(dir))
		{
			if (!file.EndsWith(SUFFIX))
				continue;
			string path = dir.PathJoin(file);
			GDict parsed = Parse(FileAccess.GetFileAsString(path));
			string[] parts = file.TrimSuffix(SUFFIX).Split('_');
			string nm = parts[0];
			string nation = parts.Length > 1 ? parts[1] : "";
			if (parsed != null)
			{
				nm = Str(parsed, "army_name", nm);
				nation = Str(parsed, "nation", nation);
			}
			result.Add(new GDict { { "path", path }, { "name", nm }, { "nation", nation } });
		}
		return result;
	}

	/// <summary>Where `army_name` is already used: "" when it is free, else a text like "the saved army Red Guard
	/// (Soviet)" or "player 2's army Red Guard". `exclude` (a player's army, may be null) and its file `exclude_path`
	/// ("" = none) do not count; `taken` = more name keys to treat as used.</summary>
	public static string name_use(string army_name, Army exclude, string exclude_path, GArray taken)
	{
		string key = name_key(army_name);
		if (taken.Contains(key))
			return Lang.T("another army in the same import");
		string own = exclude_path != "" ? ProjectSettings.GlobalizePath(exclude_path) : "";
		foreach (Variant iv in saved_names())
		{
			GDict info = iv.AsGodotDictionary();
			if (own != "" && ProjectSettings.GlobalizePath(info["path"].AsString()) == own)
				continue;
			if (name_key(info["name"].AsString()) == key)
				return Lang.Fill(Lang.T("the saved army %s (%s)"), info["name"].AsString(), NationLabel(info["nation"].AsString()));
		}
		GArray roster = Roster;
		for (int i = 0; i < roster.Count; i++)
		{
			Army a = roster[i].As<Army>();
			if (a == exclude)
				continue;
			if (name_key(a.army_name) == key)
				return Lang.Fill(Lang.T("player %d's army %s"), i + 1, a.army_name);
		}
		return "";
	}

	/// <summary>`army_name` itself when `check` (name -&gt; "" or where it is used) finds it free, else "name (2)",
	/// "name (3)" ... For GDScript: `check` must be a plain object + method Callable (C# receives GDScript lambdas as
	/// null). C# callers use FreeName with a delegate (ArmyNameDialog, the zips).</summary>
	public static string free_name(string army_name, Callable check) => FreeName(army_name, n => check.Call(n).ToString());

	/// <summary>`army_name` itself when `check` finds it free, else "name (2)" ...</summary>
	internal static string FreeName(string army_name, System.Func<string, string> check)
	{
		string baseName = army_name.StripEdges();
		if (baseName == "")
			baseName = "Army";
		if (check(baseName) == "")
			return baseName;
		RegExMatch m = RegEx.CreateFromString(@"^(.*) \((\d+)\)$").Search(baseName);   // "Red Guard (2)" counts on
		int n = 2;
		if (m != null)
		{
			baseName = m.GetString(1);
			n = m.GetString(2).ToInt() + 1;
		}
		while (check($"{baseName} ({n})") != "")
			n++;
		return $"{baseName} ({n})";
	}

	/// <summary>True when saving `army` would replace a file of another army (same name and nation).</summary>
	public static bool would_replace_other(Army army)
	{
		string path = path_for(army);
		return FileAccess.FileExists(path) && path != army.saved_path;
	}

	/// <summary>Saves the army; a renamed army's old file is removed. Returns "" or the error text.</summary>
	public static string save(Army army)
	{
		string dir = folder();
		if (!DirAccess.DirExistsAbsolute(dir))
		{
			Error e = DirAccess.MakeDirRecursiveAbsolute(dir);
			if (e != Error.Ok)
				return Lang.Fill(Lang.T("Could not make the folder %s (error %d)"), dir, (int)e);
		}
		string path = path_for(army);
		using (FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write))
		{
			if (f == null)
				return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError());
			f.StoreString(army.to_json() + "\n");
		}
		if (army.saved_path != "" && army.saved_path != path && FileAccess.FileExists(army.saved_path) && army.saved_path.GetBaseDir() == dir)
			DirAccess.RemoveAbsolute(army.saved_path);
		army.mark_saved(path);
		return "";
	}

	/// <summary>Reads a saved army file: {"army": Army or null, "warnings", "error"}. With Settings > Use formations on,
	/// an army without a formation is refused.</summary>
	public static GDict load_file(string path)
	{
		if (!FileAccess.FileExists(path))
			return new GDict { { "army", default }, { "warnings", System.Array.Empty<string>() }, { "error", Lang.Fill(Lang.T("File not found: %s"), path) } };
		GDict parsed = Parse(FileAccess.GetFileAsString(path));
		if (parsed == null)
			return new GDict { { "army", default }, { "warnings", System.Array.Empty<string>() }, { "error", Lang.Fill(Lang.T("%s is not valid JSON."), path.GetFile()) } };
		GDict res = Army.from_dict(parsed);
		Army a = res["army"].As<Army>();
		if (a == null)
			return res;
		if (GdApi.Setting("use_formations") && !a.has_formation())
			return new GDict { { "army", default }, { "warnings", res["warnings"] }, { "error", Lang.Fill(Lang.T("%s has no formation, and Settings > Use formations is on."), a.army_name) } };
		if (path.GetBaseDir() == folder() && res["warnings"].AsStringArray().Length == 0)
			a.mark_saved(path);                     // loaded unchanged from the folder: it counts as saved
		return res;
	}

	/// <summary>A short description of every saved army, newest first: [{"path", "file", "name", "nation", "points",
	/// "formation", "units", "modified", "error", "description"}].</summary>
	public static GArray list()
	{
		var found = new List<GDict>();
		string dir = folder();
		if (!DirAccess.DirExistsAbsolute(dir))
			return new GArray();
		foreach (string file in DirAccess.GetFilesAt(dir))
		{
			if (!file.EndsWith(SUFFIX))
				continue;
			string path = dir.PathJoin(file);
			var info = new GDict
			{
				{ "path", path }, { "file", file }, { "name", file.TrimSuffix(SUFFIX) }, { "nation", "" }, { "points", 0 }, { "formation", "" },
				{ "units", 0 }, { "modified", (long)FileAccess.GetModifiedTime(path) }, { "error", "" }, { "description", "" },
			};
			GDict parsed = Parse(FileAccess.GetFileAsString(path));
			if (parsed == null || Str(parsed, "format", "") != "TY helper army")
				info["error"] = "not a saved army file";
			else
			{
				info["name"] = Str(parsed, "army_name", info["name"].AsString());
				info["nation"] = Str(parsed, "nation", "");
				info["description"] = Str(parsed, "description", "");
				info["points"] = parsed.TryGetValue("total_points", out Variant tp) ? tp.AsInt32() : 0;
				info["units"] = parsed.TryGetValue("entries", out Variant en) ? en.AsGodotArray().Count : 0;
				// The stored total is only what the army cost when it was saved: count it again (Army.total_points).
				Army built = Army.from_dict(parsed)["army"].As<Army>();
				if (built != null)
				{
					info["points"] = built.total_points();
					info["units"] = built.entries.Count;
				}
				GArray forms = parsed.TryGetValue("formations", out Variant fv) ? fv.AsGodotArray() : new GArray();
				if (parsed.TryGetValue("use_formations", out Variant uf) && uf.AsBool() && forms.Count > 0)
				{
					GDict f0 = forms[0].AsGodotDictionary();
					info["formation"] = f0.TryGetValue("name", out Variant fn) ? fn.AsString() : Str(f0, "formation_id", "");
				}
			}
			found.Add(info);
		}
		GdSort.SortCustom(found, (a, b) => a["modified"].AsInt64() > b["modified"].AsInt64());
		return new GArray(found.Select(i => (Variant)i));
	}

	/// <summary>Copies a saved army file from anywhere into the saved_army folder (named after the army inside it).
	/// With `new_name` ("" = keep), the copy gets that name and `new_description`. {"path": new path or "", "error"}.</summary>
	public static GDict import_file(string source, string new_name, string new_description)
	{
		GDict res = load_file(source);
		Army a = res["army"].As<Army>();
		if (a == null)
			return new GDict { { "path", "" }, { "error", res["error"].AsString() } };
		if (!DirAccess.DirExistsAbsolute(folder()))
			DirAccess.MakeDirRecursiveAbsolute(folder());
		string text = FileAccess.GetFileAsString(source);
		if (new_name.StripEdges() != "")
		{
			text = renamed_text(text, new_name.StripEdges(), new_description);
			a.army_name = new_name.StripEdges();
		}
		string path = path_for(a);
		using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (f == null)
			return new GDict { { "path", "" }, { "error", Lang.Fill(Lang.T("Could not write %s"), path) } };
		f.StoreString(text);
		return new GDict { { "path", path }, { "error", "" } };
	}

	/// <summary>The text of a saved army file with another name (and description, unless null): every other field kept.</summary>
	public static string renamed_text(string text, string new_name, Variant new_description)
	{
		GDict d = Parse(text);
		if (d == null)
			return text;
		d["army_name"] = new_name;
		if (new_description.VariantType != Variant.Type.Nil)
			d["description"] = new_description.AsString();
		return Json.Stringify(WholeNumbers(d), "  ", false) + "\n";
	}

	/// <summary>Writes `army` as a saved army file at `path` with `export_name` / `export_description` instead of its
	/// own. The army itself is not changed. Returns "" or the error text.</summary>
	public static string export_file(Army army, string path, string export_name, string export_description)
	{
		GDict d = army.to_dict();
		string n = export_name.StripEdges();
		d["army_name"] = n != "" ? n : army.army_name;
		d["description"] = export_description;
		using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (f == null)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError());
		f.StoreString(Json.Stringify(d, "  ", false) + "\n");
		return "";
	}

	public static void delete(string path)
	{
		if (FileAccess.FileExists(path))
			DirAccess.RemoveAbsolute(path);
	}

	/// <summary>Writes the description of a saved army into its file (only that field changes) and into the players'
	/// armies loaded from it. Returns "" or the error text.</summary>
	public static string set_description(string path, string text)
	{
		GDict d = Parse(FileAccess.GetFileAsString(path));
		if (d == null)
			return Lang.Fill(Lang.T("%s is not valid JSON."), path.GetFile());
		if (Str(d, "description", "") == text)
			return "";
		var result = new GDict();                    // keep the field order, description after the nation
		foreach (Variant k in d.Keys)
		{
			if (k.AsString() == "description")
				continue;
			result[k] = d[k];
			if (k.AsString() == "nation")
				result["description"] = text;
		}
		if (!result.ContainsKey("description"))
			result["description"] = text;
		using (FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write))
		{
			if (f == null)
				return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError());
			f.StoreString(Json.Stringify(WholeNumbers(result), "  ", false) + "\n");
		}
		foreach (Variant av in Roster)
		{
			Army a = av.As<Army>();
			if (a.saved_path == path)
				a.description = text;
		}
		return "";
	}

	/// <summary>JSON reads every number as a float; whole ones become ints again so a rewritten file keeps "3".</summary>
	private static Variant WholeNumbers(Variant v)
	{
		switch (v.VariantType)
		{
			case Variant.Type.Float:
				double x = v.AsDouble();
				return x == System.Math.Floor(x) ? (Variant)(long)x : v;
			case Variant.Type.Dictionary:
				var d = new GDict();
				GDict src = v.AsGodotDictionary();
				foreach (Variant k in src.Keys)
					d[k] = WholeNumbers(src[k]);
				return d;
			case Variant.Type.Array:
				return new GArray(v.AsGodotArray().Select(WholeNumbers));
		}
		return v;
	}

	// ------------------------------------------------------------------ all saved armies as one .zip file

	/// <summary>Writes every saved army file into a zip ("saved_army/&lt;file&gt;"). {"count", "error"}.</summary>
	public static GDict export_zip(string zip_path)
	{
		var entries = new GDict();
		string dir = folder();
		if (DirAccess.DirExistsAbsolute(dir))
			foreach (string file in DirAccess.GetFilesAt(dir))
				if (file.EndsWith(SUFFIX))
					entries["saved_army/" + file] = FileAccess.GetFileAsBytes(dir.PathJoin(file));
		return DataTransfer.write_zip(zip_path, entries);
	}

	/// <summary>Reads a zip of saved armies without writing anything. {"files": {file -&gt; bytes}, "names": {file -&gt;
	/// army name}, "replace", "clash", "renamed", "skipped", "error"} (see the GDScript original's notes in PORT_PLAN).</summary>
	public static GDict read_zip(string zip_path)
	{
		var files = new GDict();
		var names = new GDict();
		var replace = new GArray();
		var clash = new GArray();
		var renamed = new GArray();
		var skipped = new GArray();
		var res = new GDict { { "files", files }, { "names", names }, { "replace", replace }, { "clash", clash }, { "renamed", renamed },
				{ "skipped", skipped }, { "error", "" } };
		var zip = new ZipReader();
		Error err = zip.Open(zip_path);
		if (err != Error.Ok)
		{
			res["error"] = Lang.Fill(Lang.T("Could not open %s (error %d)"), zip_path, (int)err);
			return res;
		}
		foreach (string entry in zip.GetFiles())
		{
			if (entry.EndsWith("/"))
				continue;
			if (!entry.EndsWith(SUFFIX))
			{
				skipped.Add($"{entry}: {Lang.T("not a saved army file")}");
				continue;
			}
			byte[] bytes = zip.ReadFile(entry);
			GDict parsed = Parse(bytes.GetStringFromUtf8());
			if (parsed == null || Str(parsed, "format", "") != "TY helper army")
			{
				skipped.Add($"{entry}: {Lang.T("not a saved army file")}");
				continue;
			}
			string nm = Str(parsed, "army_name", "Army");
			var keys = new GArray(names.Values.Select(o => (Variant)name_key(o.AsString())));
			if (keys.Contains(name_key(nm)))           // twice in the zip: the later one gets a free name
			{
				string newNm = FreeName(nm, n => keys.Contains(name_key(n)) ? "x" : "");
				renamed.Add($"{nm} -> {newNm}");
				bytes = renamed_text(bytes.GetStringFromUtf8(), newNm, default).ToUtf8Buffer();
				nm = newNm;
			}
			string file = file_name_for(nm, Str(parsed, "nation", ""));
			files[file] = bytes;
			names[file] = nm;
		}
		zip.Close();
		foreach (Variant fv in files.Keys)
		{
			string file = fv.AsString();
			string exact = folder().PathJoin(file);
			bool exists = FileAccess.FileExists(exact);
			if (exists)
				replace.Add(file);
			if (name_use(names[file].AsString(), null, exists ? exact : "", new GArray()) != "")
				clash.Add(file);
		}
		if (files.Count == 0 && res["error"].AsString() == "")
			res["error"] = Lang.T("The zip holds no saved armies (NAME_NATION_army.json).");
		return res;
	}

	/// <summary>Gives the armies `which` (file names of read_zip's "files") free names. {"files", "renamed"}.</summary>
	public static GDict rename_zip_files(GDict files, GDict names, GArray which)
	{
		var taken = new GArray();
		foreach (Variant file in files.Keys)
			if (!which.Contains(file))
				taken.Add(name_key(names.TryGetValue(file, out Variant n) ? n.AsString() : ""));
		var result = new GDict();
		var renamed = new GArray();
		foreach (Variant file in files.Keys)
		{
			if (!which.Contains(file))
			{
				result[file] = files[file];
				continue;
			}
			string old = names.TryGetValue(file, out Variant o) ? o.AsString() : "Army";
			string nm = FreeName(old, n => name_use(n, null, "", taken));
			taken.Add(name_key(nm));
			string text = renamed_text(files[file].AsByteArray().GetStringFromUtf8(), nm, default);
			GDict parsed = Parse(text);
			string nation = parsed != null ? Str(parsed, "nation", "") : "";
			result[file_name_for(nm, nation)] = text.ToUtf8Buffer();
			renamed.Add($"{old} -> {nm}");
		}
		return new GDict { { "files", result }, { "renamed", renamed } };
	}

	/// <summary>Writes the files read by read_zip into the saved_army folder. {"count", "error"}.</summary>
	public static GDict import_zip_files(GDict files)
	{
		var entries = new GDict();
		foreach (Variant file in files.Keys)
			entries[folder().PathJoin(file.AsString())] = files[file];
		return DataTransfer.write_files(entries);
	}
}
