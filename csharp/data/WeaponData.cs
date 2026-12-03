using System;
using System.Linq;
using Godot;
using GDict = Godot.Collections.Dictionary;

/// <summary>One weapon profile. A ROF of 0 means the weapon cannot fire in that state ("-" on the card).</summary>
[GlobalClass]
public partial class WeaponData : Resource
{
	public string weapon_name { get; set; } = "";
	public int range_cm_min { get; set; }
	public int range_cm { get; set; }
	public int rof_static { get; set; } = 1;     // ROF when stationary
	public int rof_moving { get; set; } = 1;     // ROF when moving
	public bool salvo { get; set; }
	public bool artillery { get; set; }          // bombardment rules
	public int anti_tank { get; set; }
	public int firepower { get; set; }           // the "n+" value, stored as n
	public string[] rules { get; set; } = Array.Empty<string>();

	public static WeaponData from_dict(GDict d)
	{
		var w = new WeaponData
		{
			weapon_name = d.ContainsKey("name") ? d["name"].AsString() : "",
			range_cm_min = Number(d, "range_cm_min", 0),
			range_cm = Number(d, "range_cm", 0),
			rof_static = Number(d, "rof_static", 1),
			salvo = d.ContainsKey("salvo") && d["salvo"].AsBool(),
			artillery = d.ContainsKey("artillery") && d["artillery"].AsBool(),
			anti_tank = Number(d, "anti_tank", 0),
			firepower = Number(d, "firepower", 0),
		};
		w.rof_moving = Number(d, "rof_moving", w.rof_static);
		if (d.ContainsKey("rules"))
			w.rules = d["rules"].VariantType == Variant.Type.Array
					? d["rules"].AsGodotArray().Select(r => r.AsString()).ToArray()
					: d["rules"].AsStringArray();
		return w;
	}

	private static int Number(GDict d, string key, int fallback) => d.ContainsKey(key) ? d[key].AsInt32() : fallback;

	public bool has_rule(string rule) => rules.Contains(rule);
}
