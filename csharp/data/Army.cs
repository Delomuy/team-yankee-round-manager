using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// A player's army list: support units (ArmyEntry.formation == "") and, when `use_formations` is on, formations whose
/// HQ and slots are filled with entries of their own. Limits (Settings > "Limit unit quantities", max_copies /
/// exclusive_with) only count support units; inside a formation the slots are the limit.
/// GDScript does not see default arguments of C# methods: each short form is its own overload.
/// </summary>
[GlobalClass]
public partial class Army : Resource
{
	public string army_name { get; set; } = "Army";
	public string nation { get; set; } = "";             // the main army (nation) of this player
	public int points_limit { get; set; }                 // 0 = no limit
	public int owner_id { get; set; }
	public Godot.Collections.Array<ArmyEntry> entries { get; set; } = new();
	/// <summary>
	/// This army uses a formation ("Uses a formation" on the Armies set-up page). A field: a property would reserve
	/// the name set_use_formations, which is a method here.
	/// </summary>
	public bool use_formations;
	/// <summary>The formations taken: [{"key": "f1", "formation_id"}] in the order they were added.</summary>
	public GArray formations { get; set; } = new();
	public int _next_formation { get; set; } = 1;
	/// <summary>Free text written in the Saved armies page (not part of state_key).</summary>
	public string description { get; set; } = "";
	/// <summary>The saved_army file this army was last saved to or loaded from ("" = never) and its state then.</summary>
	public string saved_path { get; set; } = "";
	public string saved_json { get; set; } = "";

	private static GDict NoUpgrades => new();

	private static bool LimitUnits => GdApi.Setting("limit_units");

	public ArmyEntry add_unit(StringName unit_id, int option_index) => add_unit(unit_id, option_index, "", NoUpgrades);

	public ArmyEntry add_unit(StringName unit_id, int option_index, string formation) =>
			add_unit(unit_id, option_index, formation, NoUpgrades);

	public ArmyEntry add_unit(StringName unit_id, int option_index, string formation, GDict upgrades)
	{
		UnitData u = GdApi.Unit(unit_id.ToString());
		if (u == null)
		{
			GD.PushError($"Unknown unit id: {unit_id}");
			return null;
		}
		if (u.get_option(option_index) == null)
		{
			GD.PushError($"Unit {unit_id} has no option {option_index}");
			return null;
		}
		var e = new ArmyEntry { unit_id = unit_id, option_index = option_index, formation = formation, upgrades = upgrades.Duplicate() };
		entries.Add(e);
		return e;
	}

	public void remove_entry(int index)
	{
		if (index >= 0 && index < entries.Count)
			entries.RemoveAt(index);
	}

	public int total_points() => entries.Sum(e => e.get_points());

	/// <summary>
	/// The support entries merged by unit, size and ticked upgrades, in the order first bought:
	/// [{"unit_id", "option_index", "upgrades", "key", "count"}].
	/// </summary>
	public GArray groups()
	{
		var result = new GArray();
		var where = new Dictionary<string, GDict>();
		foreach (ArmyEntry e in entries.Where(e => !e.in_formation()))
		{
			string k = e.key();
			if (where.TryGetValue(k, out GDict g))
				g["count"] = g["count"].AsInt32() + 1;
			else
			{
				g = new GDict { { "unit_id", e.unit_id }, { "option_index", e.option_index }, { "upgrades", e.upgrades }, { "key", k }, { "count", 1 } };
				where[k] = g;
				result.Add(g);
			}
		}
		return result;
	}

	public int count_of(StringName unit_id, int option_index) => count_of(unit_id, option_index, NoUpgrades);

	/// <summary>Support copies bought with exactly these upgrades.</summary>
	public int count_of(StringName unit_id, int option_index, GDict upgrades)
	{
		string k = ArmyEntry.make_key(unit_id, option_index, upgrades);
		return entries.Count(e => !e.in_formation() && e.key() == k);
	}

	public int remove_copies(StringName unit_id, int option_index, int n) =>
			remove_copies(unit_id, option_index, n, NoUpgrades);

	/// <summary>Removes up to `n` support copies (the newest). Formation entries are never touched.</summary>
	public int remove_copies(StringName unit_id, int option_index, int n, GDict upgrades)
	{
		string k = ArmyEntry.make_key(unit_id, option_index, upgrades);
		int removed = 0;
		for (int i = entries.Count - 1; i >= 0 && removed < n; i--)
			if (!entries[i].in_formation() && entries[i].key() == k)
			{
				entries.RemoveAt(i);
				removed++;
			}
		return removed;
	}

	private GArray PerCategory(Func<ArmyEntry, int> value)
	{
		var totals = new int[3];
		foreach (ArmyEntry e in entries)
		{
			UnitData u = e.get_unit();
			if (u != null)
				totals[Math.Clamp(u.category, 0, 2)] += value(e);
		}
		return new GArray { totals[0], totals[1], totals[2] };
	}

	/// <summary>Units per category: [armoured, ground, air].</summary>
	public GArray category_counts() => PerCategory(_ => 1);

	/// <summary>Points per category: [armoured, ground, air].</summary>
	public GArray category_points() => PerCategory(e => e.get_points());

	/// <summary>Fighting models plus their transports.</summary>
	public int total_models() => entries.Select(e => e.get_option()).Where(o => o != null)
			.Sum(o => o.models + o.transport_models);

	// ------------------------------------------------------------------ support units: limits and exclusions

	public Godot.Collections.Array<ArmyEntry> support_entries() => new(entries.Where(e => !e.in_formation()).ToArray());

	public int support_copies(StringName unit_id) => entries.Count(e => !e.in_formation() && e.unit_id == unit_id);

	/// <summary>How many more support copies of `u` may be taken (999 = no limit).</summary>
	public int room_for(UnitData u) => LimitUnits ? Math.Max(u.max_copies - support_copies(u.id), 0) : 999;

	public string support_problem(UnitData u) => support_problem(u, 1);

	/// <summary>Why `count` more copies of `u` cannot be taken as support units ("" = they can).</summary>
	public string support_problem(UnitData u, int count)
	{
		if (u == null)
			return Lang.T("Unknown card.");
		if (u.options.Count == 0)
			return Lang.Fill(Lang.T("%s is an attachment (it comes with its parent unit) and cannot be bought on its own."), u.display_name);
		if (u.formation_only)
			return use_formations
					? Lang.Fill(Lang.T("%s can only be taken inside a formation (Armies overview > Edit formation)."), u.display_name)
					: Lang.Fill(Lang.T("%s can only be taken inside a formation, and this army does not use one (tick 'Uses a formation' on the Armies set-up page)."), u.display_name);
		if (use_formations && u.is_hq())
			return Lang.Fill(Lang.T("%s is an HQ: with a formation it only leads its formation (Armies overview > Edit formation)."), u.display_name);
		if (LimitUnits && support_copies(u.id) + count > u.max_copies)
			return Lang.Fill(Lang.T("%s can be taken %d time(s) outside formations (Settings > Limit unit quantities); the army already has %d."),
					u.display_name, u.max_copies, support_copies(u.id));
		return exclusive_clash(u);
	}

	public string exclusive_clash(UnitData u) => exclusive_clash(u, null);

	/// <summary>A support unit already in the army that excludes `u` (or that `u` excludes): the message, or "".</summary>
	public string exclusive_clash(UnitData u, ArmyEntry ignore)
	{
		foreach (ArmyEntry e in entries)
		{
			if (e == ignore || e.in_formation() || e.unit_id == u.id)
				continue;
			UnitData other = e.get_unit();
			if (other != null && Excludes(u, other))
				return Lang.Fill(Lang.T("%s cannot be taken together with %s (exclusive units)."), u.display_name, other.display_name);
		}
		return "";
	}

	private static bool Excludes(UnitData a, UnitData b) =>
			a.exclusive_with.Contains(b.id.ToString()) || b.exclusive_with.Contains(a.id.ToString());

	// ------------------------------------------------------------------ formations

	private static string Key(Variant formation) => formation.AsGodotDictionary()["key"].AsString();

	/// <summary>Adds an empty formation. Returns its key ("" = unknown formation id).</summary>
	public string add_formation(string formation_id)
	{
		if (GdApi.Formation(formation_id) == null)
			return "";
		string key = $"f{_next_formation}";
		_next_formation++;
		formations.Add(new GDict { { "key", key }, { "formation_id", formation_id } });
		return key;
	}

	/// <summary>Removes a formation and every unit in it.</summary>
	public void remove_formation(string key)
	{
		for (int i = formations.Count - 1; i >= 0; i--)
			if (Key(formations[i]) == key)
				formations.RemoveAt(i);
		for (int i = entries.Count - 1; i >= 0; i--)
			if (entries[i].formation == key)
				entries.RemoveAt(i);
	}

	public FormationData formation_data(string key)
	{
		foreach (Variant f in formations)
			if (Key(f) == key)
				return GdApi.Formation(f.AsGodotDictionary()["formation_id"].AsString());
		return null;
	}

	/// <summary>The entry in a formation slot ("hq" for the HQ), or null when it is empty.</summary>
	public ArmyEntry slot_entry(string key, string slot_id) =>
			entries.FirstOrDefault(e => e.formation == key && e.slot == slot_id);

	private static string[] Units(GDict slot) => slot["units"].VariantType == Variant.Type.Array
			? slot["units"].AsGodotArray().Select(x => x.AsString()).ToArray() : slot["units"].AsStringArray();

	/// <summary>Why `unit_id` cannot go into that slot ("" = it can).</summary>
	public string slot_problem(string key, string slot_id, StringName unit_id)
	{
		FormationData f = formation_data(key);
		if (f == null)
			return Lang.T("This formation is not in the formation files any more.");
		UnitData u = GdApi.Unit(unit_id.ToString());
		if (u == null)
			return Lang.Fill(Lang.T("Card %s is not in the unit data."), unit_id.ToString());
		if (u.options.Count == 0)
			return Lang.Fill(Lang.T("%s has no sizes to buy."), u.display_name);
		if (slot_id == "hq")
			return unit_id.ToString() == f.hq ? "" : $"Only {f.hq} can lead this formation.";
		GDict s = f.slot(slot_id);
		if (s.Count == 0)
			return Lang.Fill(Lang.T("The formation has no slot %s."), slot_id);
		if (!Units(s).Contains(unit_id.ToString()))
			return Lang.Fill(Lang.T("%s cannot fill this slot."), u.display_name);
		foreach (string other in f.exclusive_partners(slot_id))
			if (slot_entry(key, other) != null)
			{
				GDict os = f.slot(other);
				string group = os.ContainsKey("group") ? os["group"].AsString() : other;
				return Lang.Fill(Lang.T("This slot is exclusive with the %s slot (%s), which is already filled."), group, other);
			}
		return "";
	}

	public ArmyEntry set_slot(string key, string slot_id, StringName unit_id, int option_index) =>
			set_slot(key, slot_id, unit_id, option_index, NoUpgrades);

	/// <summary>Puts a unit into a formation slot (replacing what was there). Null if not allowed.</summary>
	public ArmyEntry set_slot(string key, string slot_id, StringName unit_id, int option_index, GDict upgrades)
	{
		ArmyEntry old = slot_entry(key, slot_id);
		if (old != null)
			entries.Remove(old);
		if (slot_problem(key, slot_id, unit_id) != "")
		{
			if (old != null)
				entries.Add(old);
			return null;
		}
		ArmyEntry e = add_unit(unit_id, option_index, key, upgrades);
		if (e != null)
			e.slot = slot_id;
		return e;
	}

	public void clear_slot(string key, string slot_id)
	{
		ArmyEntry e = slot_entry(key, slot_id);
		if (e != null)
			entries.Remove(e);
	}

	public int formation_points(string key) => entries.Where(e => e.formation == key).Sum(e => e.get_points());

	/// <summary>What is still missing or wrong in a formation (empty = it can be fielded).</summary>
	public string[] formation_problems(string key)
	{
		var result = new List<string>();
		FormationData f = formation_data(key);
		if (f == null)
			return new[] { Lang.T("formation not found in the formation files") };
		if (slot_entry(key, "hq") == null)
			result.Add(Lang.Fill(Lang.T("no HQ (%s)"), f.hq));
		foreach (Variant v in f.slots)
		{
			GDict s = v.AsGodotDictionary();
			if (s["compulsory"].AsBool() && slot_entry(key, s["id"].AsString()) == null)
				result.Add(Lang.Fill(Lang.T("compulsory %s slot empty"), s["group"].AsString()));
		}
		foreach (Variant g in f.exclusive)
		{
			string[] group = g.VariantType == Variant.Type.Array
					? g.AsGodotArray().Select(x => x.AsString()).ToArray() : g.AsStringArray();
			if (group.Count(sid => slot_entry(key, sid) != null) > 1)
				result.Add(Lang.Fill(Lang.T("only one of %s may be filled"), string.Join(", ", group)));
		}
		return result.ToArray();
	}

	/// <summary>Every problem of the army list (formations and support units).</summary>
	public string[] list_problems()
	{
		var result = new List<string>();
		if (GdApi.Setting("use_formations") && !has_formation())
			result.Add(Lang.T("no formation (Settings > Use formations is on)"));
		if (use_formations)
			foreach (Variant f in formations)
			{
				FormationData fd = formation_data(Key(f));
				string title = fd != null ? fd.name : f.AsGodotDictionary()["formation_id"].AsString();
				result.AddRange(formation_problems(Key(f)).Select(p => $"{title}: {p}"));
			}
		var counted = new HashSet<string>();
		foreach (ArmyEntry e in support_entries())
		{
			UnitData u = e.get_unit();
			if (u == null || !counted.Add(u.id.ToString()))
				continue;
			if (u.formation_only)
				result.Add(Lang.Fill(Lang.T("%s can only be taken inside a formation"), u.display_name));
			if (use_formations && u.is_hq())
				result.Add(Lang.Fill(Lang.T("%s is an HQ: with formations it must lead a formation"), u.display_name));
			if (LimitUnits && support_copies(u.id) > u.max_copies)
				result.Add(Lang.Fill(Lang.T("%s: %d copies, at most %d"), u.display_name, support_copies(u.id), u.max_copies));
			string clash = exclusive_clash(u);
			if (clash != "")
				result.Add(clash);
		}
		return result.ToArray();
	}

	/// <summary>Key of the army's main formation, "" = none.</summary>
	public string main_formation_key() => formations.Count > 0 ? Key(formations[0]) : "";

	public FormationData main_formation() => formation_data(main_formation_key());

	/// <summary>
	/// Makes `formation_id` the army's formation ("" = none). A different one replaces the old with its units; the HQ
	/// and the compulsory slots are filled at once. Returns the formation key.
	/// </summary>
	public string set_main_formation(string formation_id)
	{
		FormationData f = main_formation();
		if (f != null && f.id == formation_id)
			return main_formation_key();
		while (formations.Count > 0)
			remove_formation(Key(formations[0]));
		if (formation_id == "")
			return "";
		string key = add_formation(formation_id);
		if (key != "")
			autofill_formation(key);
		return key;
	}

	/// <summary>
	/// Fills the HQ and every empty compulsory slot (first size, no upgrades): an OR slot gets its first card that can
	/// be taken. Slots already filled are kept.
	/// </summary>
	public void autofill_formation(string key)
	{
		FormationData f = formation_data(key);
		if (f == null)
			return;
		if (slot_entry(key, "hq") == null && GdApi.Unit(f.hq) != null)
			set_slot(key, "hq", new StringName(f.hq), 0);
		foreach (Variant v in f.slots)
		{
			GDict s = v.AsGodotDictionary();
			string sid = s["id"].AsString();
			if (!s["compulsory"].AsBool() || slot_entry(key, sid) != null)
				continue;
			foreach (string uid in Units(s))
			{
				UnitData u = GdApi.Unit(uid);
				if (u == null || army_clash(u) != "")
					continue;
				if (set_slot(key, sid, u.id, 0) != null)
					break;
			}
		}
	}

	public string army_clash(UnitData u) => army_clash(u, null);

	/// <summary>A unit anywhere in the army (except `ignore`) that `u` is exclusive with: the message, or "".</summary>
	public string army_clash(UnitData u, ArmyEntry ignore)
	{
		foreach (ArmyEntry e in entries)
		{
			if (e == ignore || e.unit_id == u.id)
				continue;
			UnitData other = e.get_unit();
			if (other != null && Excludes(u, other))
				return Lang.Fill(Lang.T("%s is exclusive with %s, which is in the army."), u.display_name, other.display_name);
		}
		return "";
	}

	/// <summary>Turns formations on or off. "" or why it was refused (formations still in the army).</summary>
	public string set_use_formations(bool on)
	{
		if (!on && formations.Count > 0)
			return Lang.Fill(Lang.T("Remove the %d formation(s) first: their units would be left without a formation."), formations.Count);
		use_formations = on;
		return "";
	}

	public bool has_formation() => use_formations && main_formation() != null;

	/// <summary>Settings > Use formations is on: gives an army without one the first formation of its nation.</summary>
	public string require_formation()
	{
		if (!GdApi.Setting("use_formations") || has_formation())
			return "";
		GArray list = FormationDB.for_nation(nation);
		if (list.Count == 0)
			return Lang.Fill(Lang.T("%s has no formations, and Settings > Use formations is on."),
					RulesDB.nation_label(nation));
		use_formations = true;
		set_main_formation(list[0].As<FormationData>().id);
		return "";
	}

	// ------------------------------------------------------------------ saving (ArmyFiles)

	/// <summary>The army in the saved_army file format; every entry also carries its card name, size and points.</summary>
	public GDict to_dict()
	{
		var outEntries = new GArray();
		foreach (ArmyEntry e in entries)
		{
			var ups = new GDict();
			foreach (Variant idx in e.upgrades.Keys)
				ups[idx.AsString()] = e.upgrades[idx].AsInt32();
			UnitData u = e.get_unit();
			UnitOption o = e.get_option();
			outEntries.Add(new GDict
			{
				{ "unit_id", e.unit_id.ToString() }, { "option_index", e.option_index }, { "upgrades", ups },
				{ "formation", e.formation }, { "slot", e.slot }, { "card", u?.display_name ?? "?" },
				{ "size", o?.label ?? "?" }, { "points", e.get_points() },
			});
		}
		var outForms = new GArray();
		foreach (Variant v in formations)
		{
			GDict f = v.AsGodotDictionary();
			FormationData fd = GdApi.Formation(f["formation_id"].AsString());
			outForms.Add(new GDict
			{
				{ "key", f["key"].AsString() }, { "formation_id", f["formation_id"].AsString() },
				{ "name", fd?.full_name() ?? "?" },
			});
		}
		return new GDict
		{
			{ "format", "TY helper army" }, { "version", 1 }, { "army_name", army_name }, { "nation", nation },
			{ "description", description }, { "points_limit", points_limit }, { "use_formations", use_formations },
			{ "formations", outForms }, { "next_formation", _next_formation }, { "entries", outEntries },
			{ "total_points", total_points() },
		};
	}

	public string to_json() => Json.Stringify(to_dict(), "  ", false);

	/// <summary>What makes the army what it is (no names or points that only describe it).</summary>
	public string state_key()
	{
		GDict d = to_dict();
		d.Remove("total_points");
		d.Remove("description");
		foreach (Variant e in d["entries"].AsGodotArray())
			foreach (string k in new[] { "card", "size", "points" })
				e.AsGodotDictionary().Remove(k);
		foreach (Variant f in d["formations"].AsGodotArray())
			f.AsGodotDictionary().Remove("name");
		return Json.Stringify(d, "", true);
	}

	/// <summary>True when the army is unchanged since it was saved to (or loaded from) its file.</summary>
	public bool is_saved() => saved_path != "" && state_key() == saved_json;

	public void mark_saved(string path)
	{
		saved_path = path;
		saved_json = state_key();
	}

	private static int Int(Variant v) => v.VariantType == Variant.Type.String
			? (int.TryParse(v.AsString(), out int n) ? n : 0) : v.AsInt32();

	private static string Text(GDict d, string key, string fallback) =>
			d.ContainsKey(key) ? d[key].AsString() : fallback;

	/// <summary>
	/// Builds an army from a saved_army dictionary: {"army" (null on error), "warnings", "error"}. Cards and
	/// formations no longer in the data are left out and named in the warnings.
	/// </summary>
	public static GDict from_dict(GDict d)
	{
		var warnings = new List<string>();
		GDict Result(Army army, string error) =>
				new() { { "army", army }, { "warnings", warnings.ToArray() }, { "error", error } };
		if (Text(d, "format", "") != "TY helper army" || !d.ContainsKey("entries"))
			return Result(null, Lang.T("This is not a saved army file."));
		var a = new Army
		{
			army_name = Text(d, "army_name", "Army"), nation = Text(d, "nation", ""), description = Text(d, "description", ""),
			points_limit = d.ContainsKey("points_limit") ? Int(d["points_limit"]) : 0,
			use_formations = d.ContainsKey("use_formations") && d["use_formations"].AsBool(),
			_next_formation = Math.Max(d.ContainsKey("next_formation") ? Int(d["next_formation"]) : 1, 1),
		};
		var dropped = new HashSet<string>();
		if (d.ContainsKey("formations"))
			foreach (Variant v in d["formations"].AsGodotArray())
			{
				GDict f = v.AsGodotDictionary();
				string fid = Text(f, "formation_id", ""), key = Text(f, "key", "");
				if (GdApi.Formation(fid) == null)
				{
					dropped.Add(key);
					warnings.Add(Lang.Fill(Lang.T("Formation '%s' (%s) is not in the formation files any more: it and its units were left out."),
							Text(f, "name", fid), fid));
					continue;
				}
				a.formations.Add(new GDict { { "key", key }, { "formation_id", fid } });
			}
		foreach (Variant v in d["entries"].AsGodotArray())
		{
			GDict e = v.AsGodotDictionary();
			string fkey = Text(e, "formation", "");
			if (dropped.Contains(fkey))
				continue;
			string uid = Text(e, "unit_id", "");
			UnitData u = GdApi.Unit(uid);
			if (u == null)
			{
				warnings.Add(Lang.Fill(Lang.T("Card %s (%s) is not in the unit data: left out."), uid, Text(e, "card", "?")));
				continue;
			}
			int oi = e.ContainsKey("option_index") ? Int(e["option_index"]) : 0;
			if (u.get_option(oi) == null)
			{
				warnings.Add(Lang.Fill(Lang.T("%s has no size %d any more: the first size was used."), u.display_name, oi + 1));
				oi = 0;
				if (u.get_option(0) == null)
					continue;
			}
			var ups = new GDict();
			if (e.ContainsKey("upgrades"))
			{
				GDict raw = e["upgrades"].AsGodotDictionary();
				foreach (Variant k in raw.Keys)
					if (Int(k) < u.upgrades.Count)
						ups[Int(k)] = Int(raw[k]);
			}
			ArmyEntry entry = a.add_unit(new StringName(uid), oi, fkey, ups);
			if (entry != null)
				entry.slot = Text(e, "slot", "");
		}
		return Result(a, "");
	}

	public Godot.Collections.Array<ArmyEntry> entries_in_category(int category) =>
			new(entries.Where(e => e.get_unit()?.category == category).ToArray());
}
