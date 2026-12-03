using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Which weapons can each kind of model fire? A card lists every weapon of the unit, but a model only fires its own.
/// 1. What the user specified (card window -> "Weapons per model...") is in model_weapons.json:
///    {"&lt;card id&gt;": {"&lt;kind of model&gt;": ["&lt;weapon name&gt;", ...]}}.
/// 2. Otherwise a guess: weapons whose name shares a distinctive word with the model's name; a model that names another
///    card ("AIFV-B-C25 (TBE105)") gets that card's weapons; anything left gets the weapons nobody else claimed.
/// </summary>
[GlobalClass]
public partial class ModelWeapons : RefCounted
{
	private const string ResFile = "res://data/model_weapons.json";
	private const string UserFile = "user://model_weapons.json";
	private const int Ground = 1, Air = 2;      // UnitDefs.Category
	/// <summary>Words that say nothing about which weapon it is.</summary>
	private static readonly HashSet<string> Generic = new()
	{
		"team", "teams", "anti", "tank", "missile", "missiles", "gun", "guns", "with", "and", "the", "mg", "aa", "at",
		"cal", "rifle", "launcher", "mm", "light", "heavy",
	};
	private static readonly Regex OtherCard = new(@"\((T[A-Za-z0-9]+)\)");

	private static GDict _overrides;            // card id -> {kind -> weapon names}; null = not loaded

	public static string user_file() => UserFile;

	public static string save_path() => OS.HasFeature("editor") ? ResFile : UserFile;

	private static GDict Overrides()
	{
		if (_overrides != null)
			return _overrides;
		_overrides = new GDict();
		foreach (string path in new[] { ResFile, UserFile })        // the user file wins
		{
			if (!FileAccess.FileExists(path))
				continue;
			Variant parsed = Json.ParseString(FileAccess.GetFileAsString(path));
			if (parsed.VariantType != Variant.Type.Dictionary)
				continue;
			GDict d = parsed.AsGodotDictionary();
			foreach (Variant id in d.Keys)
				if (d[id].VariantType == Variant.Type.Dictionary)
					_overrides[id.AsString()] = d[id];
		}
		return _overrides;
	}

	/// <summary>Reads the files again (not called reload(): that name is Godot's Script.reload).</summary>
	public static void forget_loaded()
	{
		_overrides = null;
		Overrides();
	}

	public static Error save()
	{
		GDict overrides = Overrides();
		using FileAccess f = FileAccess.Open(save_path(), FileAccess.ModeFlags.Write);
		if (f == null)
			return FileAccess.GetOpenError();
		f.StoreString(Json.Stringify(overrides, " "));
		return Error.Ok;
	}

	private static string Text(GDict d, string key, string fallback = "") =>
			d.ContainsKey(key) ? d[key].AsString() : fallback;

	/// <summary>Every kind of model of the card, except transports with their own card.</summary>
	public static string[] kinds(UnitData u)
	{
		List<string> result = u.options.SelectMany(o => o.composition.Select(v => v.AsGodotDictionary()))
				.Where(item => Text(item, "unit_id") == "").Select(item => Text(item, "name", u.display_name))
				.Distinct().ToList();
		if (result.Count == 0)
			result.Add(u.display_name);
		return result.ToArray();
	}

	/// <summary>The other card a model names, e.g. "AIFV-B-C25 (TBE105)" -> TBE105 (null when it names none).</summary>
	public static UnitData ref_card(string kind)
	{
		Match m = OtherCard.Match(kind);
		if (!m.Success)
			return null;
		return UnitDatabase.Instance.get_unit(new StringName(m.Groups[1].Value));
	}

	/// <summary>A vehicle or aircraft (it can carry infantry), not an infantry or gun team.</summary>
	public static bool is_vehicle(UnitData u, string kind)
	{
		if (u.category != Ground)
			return true;
		UnitData other = ref_card(kind);
		return other != null && other.category != Ground;
	}

	public static bool is_aircraft(UnitData u, string kind) => (ref_card(kind) ?? u).category == Air;

	/// <summary>The N of "Passengers N" on the model's card.</summary>
	public static int capacity(UnitData u, string kind)
	{
		if (!is_vehicle(u, kind))
			return 0;
		foreach (string rule in (ref_card(kind) ?? u).special_rules)
		{
			string s = rule.Trim();
			if (s.ToLowerInvariant().StartsWith("passengers", StringComparison.Ordinal))
			{
				string[] parts = s.Split(' ');
				return parts.Length > 1 && int.TryParse(parts[1], out int n) ? Math.Max(n, 0) : 0;
			}
		}
		return 0;
	}

	private static HashSet<string> Words(string s)
	{
		var result = new HashSet<string>();
		var current = new StringBuilder();
		foreach (char c in s.ToLowerInvariant() + " ")
		{
			if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
				current.Append(c);
			else
			{
				string word = current.ToString();
				if (word.Length >= 2 && !Generic.Contains(word))
					result.Add(word);
				current.Clear();
			}
		}
		return result;
	}

	private static List<int> NameMatches(UnitData u, string kind)
	{
		HashSet<string> words = Words(kind);
		return Enumerable.Range(0, u.weapons.Count).Where(i => Words(u.weapons[i].weapon_name).Overlaps(words)).ToList();
	}

	private static GArray ToArray(IEnumerable<int> indexes) => new(indexes.Select(i => (Variant)i));

	/// <summary>The guess used when nothing was specified.</summary>
	public static GArray default_for(UnitData u, string kind)
	{
		List<int> result = NameMatches(u, kind);
		if (result.Count > 0)
			return ToArray(result);
		IEnumerable<int> all = Enumerable.Range(0, u.weapons.Count);
		UnitData other = ref_card(kind);
		if (other != null)                                  // the weapons of the card the model names
		{
			result = all.Where(i => other.weapons.Any(w =>
					w.weapon_name.ToLowerInvariant() == u.weapons[i].weapon_name.ToLowerInvariant())).ToList();
			if (result.Count > 0)
				return ToArray(result);
		}
		var claimed = new HashSet<int>(kinds(u).Where(k => k != kind).SelectMany(k => NameMatches(u, k)));
		result = all.Where(i => !claimed.Contains(i)).ToList();
		return ToArray(result.Count > 0 ? result : all);
	}

	public static bool has_override(UnitData u, string kind)
	{
		string id = u.id.ToString();
		return Overrides().ContainsKey(id) && Overrides()[id].AsGodotDictionary().ContainsKey(kind);
	}

	/// <summary>Weapon indexes (into u.weapons) a model of this kind can fire.</summary>
	public static GArray weapons_for(UnitData u, string kind)
	{
		if (!has_override(u, kind))
			return default_for(u, kind);
		var names = new HashSet<string>(Overrides()[u.id.ToString()].AsGodotDictionary()[kind].AsGodotArray()
				.Select(n => n.AsString()));
		return ToArray(Enumerable.Range(0, u.weapons.Count).Where(i => names.Contains(u.weapons[i].weapon_name)));
	}

	/// <summary>Stores what you specified (call save() afterwards).</summary>
	public static void set_override(UnitData u, string kind, GArray weapon_indexes)
	{
		string id = u.id.ToString();
		if (!Overrides().ContainsKey(id))
			Overrides()[id] = new GDict();
		var names = new GArray();
		foreach (Variant i in weapon_indexes)
			if (i.AsInt32() >= 0 && i.AsInt32() < u.weapons.Count)
				names.Add(u.weapons[i.AsInt32()].weapon_name);
		Overrides()[id].AsGodotDictionary()[kind] = names;
	}

	/// <summary>Back to the automatic guess for the whole card.</summary>
	public static void clear_override(UnitData u) => Overrides().Remove(u.id.ToString());
}
