using System.Collections.Generic;
using System.Linq;
using Godot;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// One line of an army list: a unit type, which size was bought, which upgrades were ticked and which formation it
/// belongs to.
/// </summary>
[GlobalClass]
public partial class ArmyEntry : Resource
{
	public StringName unit_id { get; set; } = new("");
	public int option_index { get; set; }
	/// <summary>Ticked upgrades: upgrade index (into UnitData.upgrades) -> how many were bought.</summary>
	public GDict upgrades { get; set; } = new();
	/// <summary>Key of the formation in Army.formations ("" = a support unit).</summary>
	public string formation { get; set; } = "";
	/// <summary>Inside a formation: "hq" for the HQ, otherwise the slot id from the formation file.</summary>
	public string slot { get; set; } = "";

	public bool in_formation() => formation != "";

	public UnitData get_unit() => GdApi.Unit(unit_id.ToString());

	public UnitOption get_option() => get_unit()?.get_option(option_index);

	public int get_models() => get_option()?.models ?? 0;

	/// <summary>Points of the ticked upgrades.</summary>
	public int upgrade_points()
	{
		UnitData u = get_unit();
		if (u == null)
			return 0;
		UnitOption o = get_option();
		return upgrades.Keys.Sum(idx => u.upgrade_cost(idx.AsInt32(), upgrades[idx].AsInt32(), o));
	}

	/// <summary>Size cost plus upgrades.</summary>
	public int get_points()
	{
		UnitOption o = get_option();
		bool dynamic = ArmyManager.Instance.use_dynamic_points;
		return (o?.cost(dynamic) ?? 0) + upgrade_points();
	}

	/// <summary>The ticked upgrades as text lines ("Add 1x Milan ... x2  (+2 pts)").</summary>
	public string[] upgrade_lines()
	{
		UnitData u = get_unit();
		if (u == null)
			return System.Array.Empty<string>();
		UnitOption o = get_option();
		var lines = new List<string>();
		foreach (Variant idx in upgrades.Keys.OrderBy(k => k.AsInt32()))
		{
			int i = idx.AsInt32();
			GDict up = i < u.upgrades.Count ? u.upgrades[i].AsGodotDictionary() : new GDict();
			int q = u.upgrade_kind(i) == "model" ? u.upgrade_units(i, o) : upgrades[idx].AsInt32();
			string text = up.ContainsKey("text") ? up["text"].AsString() : "?";
			lines.Add($"{text}{(q > 1 ? $" x{q}" : "")}  (+{u.upgrade_cost(i, upgrades[idx].AsInt32(), o)} pts)");
		}
		return lines.ToArray();
	}

	/// <summary>"2:1,5:2" - identical upgrade choices give identical keys ("" = none).</summary>
	public static string upgrade_key(GDict ups) =>
			string.Join(",", ups.Keys.OrderBy(k => k.AsInt32()).Select(k => $"{k.AsInt32()}:{ups[k].AsInt32()}"));

	/// <summary>Entries with the same key are the same card ("id|size", plus "|upgrades" when some are ticked).</summary>
	public static string make_key(Variant p_unit_id, int p_option_index, GDict ups)
	{
		string key = $"{p_unit_id.AsString()}|{p_option_index}";
		return ups.Count > 0 ? key + "|" + upgrade_key(ups) : key;
	}

	public string key() => make_key(unit_id, option_index, upgrades);
}
