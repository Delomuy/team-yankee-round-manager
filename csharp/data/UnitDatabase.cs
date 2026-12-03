using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Autoload as "UnitDatabase". Loads every nation's unit file into typed UnitData resources.
///
/// Each nation has its own folder inside data/, named by its prefix (data/ussr/, data/us/ ...):
///   &lt;prefix&gt;_units.txt            the FowList text copy
///   &lt;prefix&gt;_units.json           the cards made from it:  python tools/convert_units.py --all
///   &lt;prefix&gt;_custom_units.json    cards made, copied or changed in the program
///   &lt;prefix&gt;_formation_data.json  the formations (FormationDB)
/// Cards made, copied or changed in the program (Cards > New card / Edit / Copy, see UnitEditor) are kept apart in
/// the custom file (user://custom_units/&lt;prefix&gt;_custom_units.json in an exported program). They are read after the
/// main files and replace a main card with the same id, so converting the cards again never loses them, and a changed
/// main card can be restored (remove_custom).
///
/// No [GlobalClass]: the autoload's name is the global name GDScript uses. C# code uses UnitDatabase.Instance.
/// GDScript cannot see C# default arguments, so every function takes all of its arguments.
/// </summary>
public partial class UnitDatabase : Node
{
	/// <summary>A card was made, changed, restored or deleted in the program (the card grids update that card).</summary>
	[Signal]
	public delegate void cards_changedEventHandler(string id);

	/// <summary>Every card was read again (reload_all, after importing unit data): card grids rebuild all their cards.</summary>
	[Signal]
	public delegate void reloadedEventHandler();

	public string DATA_DIR => "res://data";
	public string CUSTOM_USER_DIR => "user://custom_units";
	public string MAIN_SUFFIX => "_units.json";
	public string CUSTOM_SUFFIX => "_custom_units.json";

	private const string DataDir = "res://data";
	private const string CustomUserDir = "user://custom_units";
	private const string MainSuffix = "_units.json";
	private const string CustomSuffix = "_custom_units.json";
	private const string UserUnitsDir = DataTransfer.UserUnitsDir;

	/// <summary>The autoload, for C# code.</summary>
	public static UnitDatabase Instance { get; private set; }

	/// <summary>StringName id -> UnitData.</summary>
	public GDict units { get; set; } = new();
	/// <summary>Nation -> prefix of its folder and files ("Soviet" -> "ussr": data/ussr/ussr_units.json). FormationDB
	/// uses it to name a nation's formation file.</summary>
	public GDict nation_prefix { get; set; } = new();
	/// <summary>Ids of the cards saved in the custom files (new, copied or changed cards) -> true.</summary>
	public GDict custom_ids { get; set; } = new();
	/// <summary>Cards of the main files deleted in the program (Delete card): id -> nation. They are listed in the
	/// nation's custom file ("deleted": [...]) and left out when loading, so fetching or converting the cards again does
	/// not bring them back; restore_deleted() does.</summary>
	public GDict deleted_ids { get; set; } = new();
	/// <summary>When set, the custom files are written into this one folder instead (the smoke test uses it).</summary>
	public string custom_dir_override { get; set; } = "";
	/// <summary>id -> the card's dictionary from the main files (for "Restore original"; the smoke test reads it).</summary>
	public GDict _base { get; set; } = new();
	private readonly GDict _customNations = new();   // nations that have a custom file -> true (rewritten even when emptied)

	public UnitDatabase() => Instance = this;

	public override void _Ready() => load_all();

	/// <summary>Loads the unit file of every nation folder in res://data, then the custom cards. Returns the file count.
	/// In an exported program unit files imported from a zip (DataTransfer) are in user://units and replace the res://
	/// file of the same name.</summary>
	public int load_all()
	{
		int count = 0;
		var byName = new GDict();     // file name -> path
		foreach (string f in files_in_nation_dirs(DataDir, MainSuffix))
			if (!f.EndsWith(CustomSuffix))
				byName[f.GetFile()] = f;
		if (!OS.HasFeature("editor") && DirAccess.DirExistsAbsolute(UserUnitsDir))
			foreach (string file in DirAccess.GetFilesAt(UserUnitsDir))
				if (file.EndsWith(MainSuffix) && !file.EndsWith(CustomSuffix))
					byName[file] = UserUnitsDir.PathJoin(file);
		var names = new GArray(byName.Keys);
		names.Sort();
		foreach (Variant file in names)
			if (load_from_file(byName[file].AsString(), false))
				count++;
		if (count == 0)
			GD.PushError("No unit .json files found in data/<nation>/. Run: python tools/convert_units.py --all");
		load_custom("");
		return count;
	}

	/// <summary>Forgets every card and reads all files again, with the nations, formations and model weapons (after
	/// importing unit data, DataTransfer). Emits `reloaded`. Returns the unit file count.</summary>
	public int reload_all()
	{
		units.Clear();
		nation_prefix.Clear();
		custom_ids.Clear();
		deleted_ids.Clear();
		_base.Clear();
		_customNations.Clear();
		int count = load_all();
		NationDB.forget_loaded();
		FormationDB.forget_loaded();
		ModelWeapons.forget_loaded();
		EmitSignal(SignalName.reloaded);
		return count;
	}

	/// <summary>Files whose name ends with `suffix` in the folders directly inside `root` (one folder per nation), sorted.</summary>
	public Godot.Collections.Array<string> files_in_nation_dirs(string root, string suffix) => FilesInNationDirs(root, suffix);

	public static Godot.Collections.Array<string> FilesInNationDirs(string root, string suffix)
	{
		var result = new Godot.Collections.Array<string>();
		if (!DirAccess.DirExistsAbsolute(root))
			return result;
		foreach (string sub in DirAccess.GetDirectoriesAt(root))
		{
			if (sub.StartsWith('.'))
				continue;
			string dir = root.PathJoin(sub);
			foreach (string file in DirAccess.GetFilesAt(dir))
				if (file.EndsWith(suffix))
					result.Add(dir.PathJoin(file));
		}
		result.Sort();
		return result;
	}

	/// <summary>Reads the custom card files (see the class comment). In an exported program the user:// copy of a file
	/// wins. `dir_path` = read the files of that one folder only (the smoke test); "" = the normal places.</summary>
	public void load_custom(string dir_path)
	{
		var byName = new GDict();     // file name -> path
		if (dir_path != "")
		{
			if (DirAccess.DirExistsAbsolute(dir_path))
				foreach (string file in DirAccess.GetFilesAt(dir_path))
					if (file.EndsWith(CustomSuffix))
						byName[file] = dir_path.PathJoin(file);
		}
		else
		{
			foreach (string path in files_in_nation_dirs(DataDir, CustomSuffix))
				byName[path.GetFile()] = path;
			if (!OS.HasFeature("editor") && DirAccess.DirExistsAbsolute(CustomUserDir))
				foreach (string file in DirAccess.GetFilesAt(CustomUserDir))
					if (file.EndsWith(CustomSuffix))
						byName[file] = CustomUserDir.PathJoin(file);
		}
		GArray names = new GArray(byName.Keys);
		names.Sort();
		foreach (Variant file in names)
			load_from_file(byName[file].AsString(), true);
	}

	/// <summary>Reads one unit file. `custom` = a file of cards made in the program (they replace main cards silently).
	/// The file's "prefix" field, else its name (ussr_units.json, ussr_custom_units.json), gives the nation's prefix.</summary>
	public bool load_from_file(string path, bool custom)
	{
		if (!FileAccess.FileExists(path))
		{
			GD.PushError($"Unit data not found: {path}");
			return false;
		}
		Variant parsedV = Json.ParseString(FileAccess.GetFileAsString(path));
		if (parsedV.VariantType != Variant.Type.Dictionary || !parsedV.AsGodotDictionary().ContainsKey("units"))
		{
			GD.PushWarning($"Skipped {path}: no \"units\" list (run tools/convert_units.py on it?)");
			return false;
		}
		GDict parsed = parsedV.AsGodotDictionary();
		string fileNation = parsed.TryGetValue("nation", out Variant fnv) ? fnv.AsString() : "";
		if (custom)
			_customNations[fileNation] = true;
		string filePrefix = parsed.TryGetValue("prefix", out Variant pv) ? pv.AsString() : "";
		if (filePrefix == "")
			filePrefix = path.GetFile().TrimSuffix(path.EndsWith(CustomSuffix) ? CustomSuffix : MainSuffix);
		foreach (Variant dv in parsed["units"].AsGodotArray())
		{
			GDict d = dv.AsGodotDictionary();
			UnitData u = Build(d);
			if (u == null)
				continue;
			if (units.ContainsKey(u.id) && !custom)
				GD.PushWarning($"Unit id {u.id} from {path.GetFile()} replaces an earlier one");
			units[u.id] = u;
			if (custom)
			{
				custom_ids[u.id.ToString()] = true;
				_customNations[u.nation] = true;
			}
			else
				_base[u.id.ToString()] = d;
			if (!nation_prefix.ContainsKey(u.nation) && filePrefix != "")
				nation_prefix[u.nation] = filePrefix;
		}
		if (custom && parsed.TryGetValue("deleted", out Variant deleted))
			foreach (Variant id in deleted.AsGodotArray())
			{
				string sid = id.AsString();
				if (!_base.ContainsKey(sid))
					continue;                         // not (or no longer) in the main files: nothing to hide
				GDict b = _base[sid].AsGodotDictionary();
				deleted_ids[sid] = (b.TryGetValue("nation", out Variant bn) ? bn : (Variant)fileNation).AsString();
				units.Remove(new StringName(sid));
				custom_ids.Remove(sid);
			}
		_customNations.Remove("");
		return true;
	}

	// ------------------------------------------------------------------ cards made in the program (UnitEditor)

	/// <summary>True for a card saved in the custom files (new, copied or changed).</summary>
	public bool is_custom(string id) => custom_ids.ContainsKey(id);

	/// <summary>True when the card comes from the main files (a changed one can be restored).</summary>
	public bool has_original(string id) => _base.ContainsKey(id);

	/// <summary>A card id not used yet, made from `id`: "TS123" -> "TS123c", "TS123c2" ...</summary>
	public string free_id(string id)
	{
		string baseId = id.StripEdges();
		if (baseId == "")
			baseId = "NEW";
		int n = 1;
		string result = baseId + "c";
		while (units.ContainsKey(new StringName(result)))
		{
			n++;
			result = $"{baseId}c{n}";
		}
		return result;
	}

	/// <summary>Builds a card from a dictionary in the unit file format (see unit_to_dict). Null when the category is unknown.</summary>
	public UnitData build_unit(GDict d) => Build(d);

	/// <summary>Adds or replaces a card made or changed in the program and writes the custom files.
	/// Returns "" or the error text.</summary>
	public string save_custom(GDict d)
	{
		UnitData u = Build(d);
		if (u == null)
			return Lang.T("Unknown category");
		if (u.id.ToString() == "")
			return Lang.T("The card has no id");
		units[u.id] = u;
		custom_ids[u.id.ToString()] = true;
		_customNations[u.nation] = true;
		string err = write_custom();
		EmitSignal(SignalName.cards_changed, u.id.ToString());
		return err;
	}

	/// <summary>Adds or replaces several cards at once (the card import) and writes the custom files once.
	/// Returns "" or the error text.</summary>
	public string save_custom_many(GArray dicts)
	{
		var ids = new List<string>();
		foreach (Variant dv in dicts)
		{
			UnitData u = Build(dv.AsGodotDictionary());
			if (u == null || u.id.ToString() == "")
				continue;
			units[u.id] = u;
			custom_ids[u.id.ToString()] = true;
			_customNations[u.nation] = true;
			ids.Add(u.id.ToString());
		}
		string err = write_custom();
		foreach (string id in ids)
			EmitSignal(SignalName.cards_changed, id);
		return err;
	}

	/// <summary>Takes a card out of the custom files: a changed main card goes back to its original, a new card is
	/// removed. Returns "" or the error text.</summary>
	public string remove_custom(string id)
	{
		if (!custom_ids.ContainsKey(id))
			return "";
		custom_ids.Remove(id);
		if (_base.ContainsKey(id))
		{
			UnitData u = Build(_base[id].AsGodotDictionary());
			if (u != null)
				units[u.id] = u;
		}
		else
			units.Remove(new StringName(id));
		string err = write_custom();
		EmitSignal(SignalName.cards_changed, id);
		return err;
	}

	/// <summary>Deletes any card (Cards > open a card > Delete card). A card made in the program is removed from the
	/// custom file; a card of the main files (also a changed one) is hidden: its id goes to the nation's "deleted" list
	/// and restore_deleted() brings the original back. Returns "" or the error text.</summary>
	public string delete_card(string id)
	{
		UnitData u = get_unit(new StringName(id));
		if (u == null)
			return Lang.Fill(Lang.T("There is no card %s"), id);
		if (!_base.ContainsKey(id))
			return remove_custom(id);
		custom_ids.Remove(id);
		deleted_ids[id] = u.nation;
		_customNations[u.nation] = true;
		units.Remove(new StringName(id));
		string err = write_custom();
		EmitSignal(SignalName.cards_changed, id);
		return err;
	}

	/// <summary>Brings back a card of the main files that was deleted in the program. Returns "" or the error text.</summary>
	public string restore_deleted(string id)
	{
		if (!deleted_ids.ContainsKey(id) || !_base.ContainsKey(id))
			return Lang.Fill(Lang.T("%s is not a deleted card"), id);
		UnitData u = Build(_base[id].AsGodotDictionary());
		if (u == null)
			return Lang.Fill(Lang.T("Could not read the original of %s"), id);
		deleted_ids.Remove(id);
		units[u.id] = u;
		string err = write_custom();
		EmitSignal(SignalName.cards_changed, id);
		return err;
	}

	public bool is_deleted(string id) => deleted_ids.ContainsKey(id);

	/// <summary>The deleted cards of a nation ("" = all) as [{"id", "name", "nation"}], sorted by nation and name.</summary>
	public GArray deleted_cards(string nation)
	{
		var list = new List<GDict>();
		foreach (var (idv, nv) in deleted_ids)
		{
			string id = idv.AsString(), n = nv.AsString();
			if (nation == "" || n == nation)
			{
				GDict b = _base[id].AsGodotDictionary();
				list.Add(new GDict { ["id"] = id, ["name"] = (b.TryGetValue("name", out Variant name) ? name : (Variant)id).AsString(), ["nation"] = n });
			}
		}
		GdSort.SortCustom(list, (a, b) => a["nation"].AsString() != b["nation"].AsString()
				? string.CompareOrdinal(a["nation"].AsString(), b["nation"].AsString()) < 0
				: GdMath.NaturalNoCaseCompare(a["name"].AsString(), b["name"].AsString()) < 0);
		var result = new GArray();
		foreach (GDict d in list)
			result.Add(d);
		return result;
	}

	/// <summary>The folder of a nation's files: res://data/&lt;prefix&gt; from the Godot editor. In an exported program
	/// res:// cannot be written, so files written there go to one user:// folder instead (`user_dir`, normally
	/// CUSTOM_USER_DIR); the smoke test's override wins.</summary>
	public string nation_dir(string prefix, string user_dir)
	{
		if (custom_dir_override != "")
			return custom_dir_override;
		return OS.HasFeature("editor") ? DataDir.PathJoin(prefix) : user_dir;
	}

	/// <summary>Where a nation's custom card file is written (see nation_dir).</summary>
	public string custom_file(string prefix) => nation_dir(prefix, CustomUserDir).PathJoin(prefix + CustomSuffix);

	/// <summary>The file of nations added in the program (NationDB): data/nations.json, user://custom_units/nations.json exported.</summary>
	public string nations_file()
	{
		if (custom_dir_override != "")
			return custom_dir_override.PathJoin("nations.json");
		return (OS.HasFeature("editor") ? DataDir : CustomUserDir).PathJoin("nations.json");
	}

	/// <summary>The prefix of a nation's folder and files ("Soviet" -> "ussr"); a nation without one gets its lower-case name.</summary>
	public string prefix_of(string nation) =>
			nation_prefix.TryGetValue(nation, out Variant p) ? p.AsString() : nation.ToLower().Replace(" ", "");

	/// <summary>Rewrites the custom file of every nation that has (or had) custom cards. Returns "" or the error text.</summary>
	public string write_custom()
	{
		var byNation = new GDict();
		foreach (Variant n in _customNations.Keys)
			byNation[n] = new GArray();
		var ids = new GArray(custom_ids.Keys);
		ids.Sort();
		foreach (Variant id in ids)
		{
			UnitData u = get_unit(new StringName(id.AsString()));
			if (u == null)
				continue;
			if (!byNation.ContainsKey(u.nation))
				byNation[u.nation] = new GArray();
			byNation[u.nation].AsGodotArray().Add(unit_to_dict(u));
		}
		var gone = new GDict();                 // nation -> deleted ids
		foreach (var (idv, dnv) in deleted_ids)
		{
			string dn = dnv.AsString();
			if (!byNation.ContainsKey(dn))
				byNation[dn] = new GArray();
			if (!gone.ContainsKey(dn))
				gone[dn] = new GArray();
			gone[dn].AsGodotArray().Add(idv);
		}
		foreach (var (nv, list) in byNation)
		{
			string n = nv.AsString();
			string prefix = prefix_of(n);
			string path = custom_file(prefix);
			if (!DirAccess.DirExistsAbsolute(path.GetBaseDir()))
				DirAccess.MakeDirRecursiveAbsolute(path.GetBaseDir());
			var data = new GDict
			{
				["_help"] = "Cards made, copied or changed in the program (Cards > New card / Edit / Copy). They replace the "
						+ $"card with the same id in data/{prefix}/{prefix}_units.json. Remove one with 'Restore original' or 'Delete card'.",
				["nation"] = n,
				["prefix"] = prefix,
				["units"] = list,
			};
			if (gone.TryGetValue(n, out Variant goneV))
			{
				GArray idsGone = goneV.AsGodotArray();
				idsGone.Sort();
				data["deleted"] = idsGone;      // cards of the main files deleted in the program (Cards > Deleted cards)
			}
			using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
			if (f == null)
				return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError());
			f.StoreString(Json.Stringify(data, "  ", false) + "\n");
		}
		return "";
	}

	private static GArray Strings(string[] list)
	{
		var a = new GArray();
		foreach (string s in list)
			a.Add(s);
		return a;
	}

	private static readonly string[] CategoryNames = { "armored", "ground", "air" };

	/// <summary>The card as a dictionary in the unit file format (the reverse of Build).</summary>
	public GDict unit_to_dict(UnitData u)
	{
		var d = new GDict
		{
			["id"] = u.id.ToString(),
			["name"] = u.display_name,
			["nation"] = u.nation,
			["category"] = CategoryNames[u.category],
			["unit_type"] = u.unit_type,
			["special_rules"] = Strings(u.special_rules),
			["tactical"] = u.tactical, ["terrain_dash"] = u.terrain_dash, ["cross_dash"] = u.cross_dash,
			["road_dash"] = u.road_dash, ["cross_skill"] = u.cross_skill,
			["courage"] = u.courage, ["morale"] = u.morale, ["rally"] = u.rally, ["remount"] = u.remount, ["skill"] = u.skill,
			["assault"] = u.assault, ["counterattack"] = u.counterattack, ["is_hit_on"] = u.is_hit_on, ["save"] = u.save,
		};
		if (u is ArmoredUnitData a)
		{
			d["armour_front"] = a.armour_front;
			d["armour_side"] = a.armour_side;
			d["armour_top"] = a.armour_top;
			if (a.armour_variants.Count > 0)
				d["armour_variants"] = clean_armour_variants(a.armour_variants);
		}
		if (u is GroundUnitData g && g.transport_ids.Length > 0)
		{
			d["transport_id"] = g.transport_id.ToString();
			d["transport_name"] = g.transport_name;
			d["transport_ids"] = Strings(g.transport_ids);
		}
		if (u is AirUnitData air)
			d["aircraft_type"] = air.aircraft_type;
		if (u.is_attachment)
			d["is_attachment"] = true;
		if (u.passengers > 0)
			d["passengers"] = u.passengers;
		if (u.part_of.ToString() != "")
			d["part_of"] = u.part_of.ToString();
		if (u.attached_ids.Length > 0)
			d["attached_ids"] = Strings(u.attached_ids);
		var opts = new GArray();
		foreach (UnitOption o in u.options)
		{
			var comp = new GArray();
			foreach (Variant item in o.composition)
				comp.Add(item.AsGodotDictionary().Duplicate());
			opts.Add(new GDict
			{
				["label"] = o.label, ["models"] = o.models, ["transport_models"] = o.transport_models,
				["points"] = o.points, ["points_dynamic"] = o.points_dynamic, ["composition"] = comp,
			});
		}
		d["options"] = opts;
		if (u.upgrades.Count > 0)
		{
			var ups = new GArray();
			foreach (Variant up in u.upgrades)
				ups.Add(up.AsGodotDictionary().Duplicate());
			d["upgrades"] = ups;
		}
		if (u.notes.Length > 0)
			d["notes"] = Strings(u.notes);
		var ws = new GArray();
		foreach (WeaponData w in u.weapons)
			ws.Add(new GDict
			{
				["name"] = w.weapon_name, ["range_cm_min"] = w.range_cm_min, ["range_cm"] = w.range_cm,
				["rof_static"] = w.rof_static, ["rof_moving"] = w.rof_moving, ["salvo"] = w.salvo, ["artillery"] = w.artillery,
				["anti_tank"] = w.anti_tank, ["firepower"] = w.firepower, ["rules"] = Strings(w.rules),
			});
		d["weapons"] = ws;
		d["max_copies"] = u.max_copies;
		d["exclusive_with"] = Strings(u.exclusive_with);
		d["formation_only"] = u.formation_only;
		d["hq"] = u.hq;
		return d;
	}

	/// <summary>Card ids that use `transport_id` as their transport (in a size's models or in transport_ids).</summary>
	public string[] users_of_transport(string transport_id)
	{
		var result = new GArray();
		foreach (Variant uv in units.Values)
		{
			UnitData u = uv.As<UnitData>();
			bool uses = u is GroundUnitData g && System.Array.IndexOf(g.transport_ids, transport_id) >= 0;
			foreach (UnitOption o in u.options)
				foreach (Variant item in o.composition)
				{
					GDict it = item.AsGodotDictionary();
					if ((it.TryGetValue("unit_id", out Variant uid) ? uid.AsString() : "") == transport_id)
						uses = true;
				}
			if (uses)
				result.Add(u.id.ToString());
		}
		result.Sort();
		return result.Count > 0 ? ((Variant)result).AsStringArray() : System.Array.Empty<string>();
	}

	/// <summary>Cards that can carry others: attachments with a Passengers rule or a passenger number, sorted by nation and name.</summary>
	public GArray transport_cards()
	{
		var list = new List<UnitData>();
		foreach (Variant uv in units.Values)
		{
			UnitData u = uv.As<UnitData>();
			bool carries = u.passengers > 0;
			foreach (string r in u.special_rules)
				if (r.StartsWith("Passengers"))
					carries = true;
			if (carries)
				list.Add(u);
		}
		GdSort.SortCustom(list, (a, b) => a.nation != b.nation
				? string.CompareOrdinal(a.nation, b.nation) < 0 : GdMath.NaturalNoCaseCompare(a.display_name, b.display_name) < 0);
		var result = new GArray();
		foreach (UnitData u in list)
			result.Add(u);
		return result;
	}

	public UnitData get_unit(StringName id) => units.TryGetValue(id, out Variant u) ? u.As<UnitData>() : null;

	/// <summary>Cards of a nation ("" = every nation) and category (-1 = every one), sorted by name. Attachments
	/// (transports etc.) are left out unless include_attachments is true.</summary>
	public Godot.Collections.Array<UnitData> query(string nation, int category, bool include_attachments)
	{
		var list = new List<UnitData>();
		foreach (Variant uv in units.Values)
		{
			UnitData u = uv.As<UnitData>();
			if (u.is_attachment && !include_attachments)
				continue;
			if (nation != "" && u.nation != nation)
				continue;
			if (category != -1 && u.category != category)
				continue;
			list.Add(u);
		}
		GdSort.SortCustom(list, (a, b) => string.CompareOrdinal(a.display_name, b.display_name) < 0);
		return new Godot.Collections.Array<UnitData>(list);
	}

	/// <summary>Every nation: the ones with cards and the ones added in the program (NationDB), sorted.</summary>
	public Godot.Collections.Array<string> get_nations()
	{
		var result = new Godot.Collections.Array<string>();
		foreach (Variant n in NationDB.all())
			result.Add(n.AsString());
		return result;
	}

	// ---------------------------------------------------------------------------

	private UnitData Build(GDict d)
	{
		UnitData u;
		switch ((d.TryGetValue("category", out Variant c) ? c.AsString() : "").ToLower())
		{
			case "armored": u = new ArmoredUnitData(); break;
			case "ground": u = new GroundUnitData(); break;
			case "air": u = new AirUnitData(); break;
			default:
				GD.PushError($"Unit '{(d.TryGetValue("id", out Variant id) ? id.AsString() : "?")}' has unknown category");
				return null;
		}
		u.display_name = d.TryGetValue("name", out Variant name) ? name.AsString() : "";
		Assign(u, d);
		if (u is ArmoredUnitData a)
			a.armour_variants = clean_armour_variants(d.TryGetValue("armour_variants", out Variant av) ? av : new GArray());
		if (!d.ContainsKey("hq"))
			u.hq = UnitData.guess_hq(u.unit_type, u.display_name);
		if (d.TryGetValue("options", out Variant opts))
			foreach (Variant o in opts.AsGodotArray())
				u.options.Add(UnitOption.from_dict(o.AsGodotDictionary()));
		if (d.TryGetValue("weapons", out Variant ws))
			foreach (Variant w in ws.AsGodotArray())
				u.weapons.Add(WeaponData.from_dict(w.AsGodotDictionary()));
		return u;
	}

	/// <summary>Second armour types of a card (ArmoredUnitData.armour_variants) as written to the unit files: whole
	/// numbers, `rules` only when there are some, entries without a name dropped.</summary>
	public GArray clean_armour_variants(Variant list) => CleanArmourVariants(list);

	public static GArray CleanArmourVariants(Variant list)
	{
		var result = new GArray();
		if (list.VariantType != Variant.Type.Array)
			return result;
		foreach (Variant v in list.AsGodotArray())
		{
			if (v.VariantType != Variant.Type.Dictionary)
				continue;
			GDict vd = v.AsGodotDictionary();
			if ((vd.TryGetValue("name", out Variant nm) ? nm.AsString() : "").StripEdges() == "")
				continue;
			var e = new GDict
			{
				["name"] = vd["name"].AsString().StripEdges(),
				["front"] = vd.TryGetValue("front", out Variant fr) ? fr.AsInt64() : 0,
				["side"] = vd.TryGetValue("side", out Variant sd) ? sd.AsInt64() : 0,
				["top"] = vd.TryGetValue("top", out Variant tp) ? tp.AsInt64() : 0,
			};
			var rules = new GArray();
			if (vd.TryGetValue("rules", out Variant rv))
				foreach (Variant r in rv.AsGodotArray())
					if (r.AsString().StripEdges() != "")
						rules.Add(r.AsString().StripEdges());
			if (rules.Count > 0)
				e["rules"] = rules;
			result.Add(e);
		}
		return result;
	}

	// card class -> key -> the Variant type of that property (Nil = the card has no such property): what GDScript's
	// `key in u` / typeof(u.get(key)) found. C# properties without [Export] are not in get_property_list(), but Get()
	// reaches them, so every key is looked up once with Get().
	private static readonly Dictionary<string, Dictionary<string, Variant.Type>> PropertyTypes = new();

	private static Variant.Type PropertyType(UnitData u, string key)
	{
		string cls = u.GetType().Name;
		if (!PropertyTypes.TryGetValue(cls, out var known))
			PropertyTypes[cls] = known = new Dictionary<string, Variant.Type>();
		if (!known.TryGetValue(key, out Variant.Type type))
			known[key] = type = u.Get(key).VariantType;
		return type;
	}

	/// <summary>Copies matching JSON keys onto the resource, fixing JSON's float/array types. Keys the resource doesn't
	/// have are ignored.</summary>
	private static void Assign(UnitData u, GDict d)
	{
		foreach (var (kv, value) in d)
		{
			string key = kv.AsString();
			if (key is "category" or "weapons" or "options")
				continue;
			Variant.Type type = PropertyType(u, key);
			if (type == Variant.Type.Nil)
				continue;
			switch (type)
			{
				case Variant.Type.Int: u.Set(key, value.AsInt64()); break;
				case Variant.Type.StringName: u.Set(key, value.AsStringName()); break;
				case Variant.Type.PackedStringArray: u.Set(key, value.AsStringArray()); break;
				default: u.Set(key, value); break;
			}
		}
	}
}
