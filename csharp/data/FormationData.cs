using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// One formation of a nation (data/&lt;prefix&gt;/&lt;prefix&gt;_formation_data.json, see FormationDB): an HQ card and the
/// slots of the formation diagram. Each slot holds one unit chosen from its `units` (the OR choices); `compulsory`
/// slots must be filled to field it. `exclusive` lists groups of slot ids of which only one may be filled.
/// </summary>
[GlobalClass]
public partial class FormationData : RefCounted
{
	public string id { get; set; } = "";
	public string name { get; set; } = "";
	public string division { get; set; } = "";       // "" = no division
	public string nation { get; set; } = "";
	public string hq { get; set; } = "";             // card id of the HQ unit
	/// <summary>[{"id", "group", "compulsory", "units": PackedStringArray}]</summary>
	public GArray slots { get; set; } = new();
	/// <summary>[PackedStringArray of slot ids]: only one slot of each group may be filled.</summary>
	public GArray exclusive { get; set; } = new();
	/// <summary>Fields of the file entry starting with "_"; kept when the file is saved again.</summary>
	public GDict notes { get; set; } = new();

	private static string Text(GDict d, string key, string fallback = "") =>
			d.ContainsKey(key) ? d[key].AsString() : fallback;

	private static string[] Strings(Variant v) => v.VariantType == Variant.Type.Array
			? v.AsGodotArray().Select(x => x.AsString()).ToArray() : v.AsStringArray();

	public static FormationData from_dict(GDict d, string p_nation)
	{
		var f = new FormationData { id = Text(d, "id"), nation = p_nation, hq = Text(d, "hq") };
		f.name = Text(d, "name", f.id);
		f.division = Text(d, "division").Trim();
		int n = 0;
		if (d.ContainsKey("slots"))
			foreach (Variant v in d["slots"].AsGodotArray())
			{
				if (v.VariantType != Variant.Type.Dictionary)
					continue;
				n++;
				GDict s = v.AsGodotDictionary();
				f.slots.Add(new GDict
				{
					{ "id", Text(s, "id", $"slot_{n}") }, { "group", Text(s, "group") },
					{ "compulsory", s.ContainsKey("compulsory") && s["compulsory"].AsBool() },
					{ "units", s.ContainsKey("units") ? Strings(s["units"]) : System.Array.Empty<string>() },
				});
			}
		if (d.ContainsKey("exclusive"))
			foreach (Variant g in d["exclusive"].AsGodotArray())
				if (g.VariantType == Variant.Type.Array && g.AsGodotArray().Count > 1)
					f.exclusive.Add(Strings(g));
		foreach (Variant k in d.Keys)
			if (k.AsString().StartsWith('_'))
				f.notes[k.AsString()] = d[k];
		return f;
	}

	/// <summary>The dictionary written to the formation file (the reverse of from_dict).</summary>
	public GDict to_dict()
	{
		var outSlots = new GArray();
		foreach (Variant v in slots)
		{
			GDict s = v.AsGodotDictionary();
			outSlots.Add(new GDict
			{
				{ "id", s["id"].AsString() }, { "group", s["group"].AsString() }, { "compulsory", s["compulsory"].AsBool() },
				{ "units", new GArray(Strings(s["units"]).Select(u => (Variant)u)) },
			});
		}
		var outExclusive = new GArray();
		foreach (Variant g in exclusive)
			outExclusive.Add(new GArray(Strings(g).Select(x => (Variant)x)));
		var d = new GDict { { "id", id }, { "name", name } };
		if (division != "")
			d["division"] = division;
		d["hq"] = hq;
		d["slots"] = outSlots;
		d["exclusive"] = outExclusive;
		foreach (Variant k in notes.Keys)
			d[k] = notes[k];
		return d;
	}

	/// <summary>A deep copy (the editor works on copies of the slots).</summary>
	public FormationData duplicate_formation() => from_dict(to_dict(), nation);

	/// <summary>"228th Guards - BTR-60 Motor Rifle Battalion", or the name alone without a division.</summary>
	public string full_name() => division == "" ? name : $"{division} - {name}";

	/// <summary>A slot id not used yet ("slot_1", "slot_2" ...).</summary>
	public string new_slot_id()
	{
		int n = slots.Count + 1;
		while (slot($"slot_{n}").Count > 0)
			n++;
		return $"slot_{n}";
	}

	/// <summary>Removes a slot and every mention of it in the exclusive groups (groups left with one are dropped).</summary>
	public void remove_slot(string slot_id)
	{
		for (int i = slots.Count - 1; i >= 0; i--)
			if (slots[i].AsGodotDictionary()["id"].AsString() == slot_id)
				slots.RemoveAt(i);
		var kept = new GArray();
		foreach (Variant g in exclusive)
		{
			string[] rest = Strings(g).Where(s => s != slot_id).ToArray();
			if (rest.Length > 1)
				kept.Add(rest);
		}
		exclusive = kept;
	}

	/// <summary>What is wrong or missing (shown in the editor; the formation is still saved).</summary>
	public string[] problems()
	{
		var result = new List<string>();
		if (name.Trim() == "")
			result.Add(Lang.T("no name"));
		if (hq == "")
			result.Add(Lang.T("no HQ card"));
		else if (hq_unit() == null)
			result.Add(Lang.Fill(Lang.T("HQ card %s is not in the unit data"), hq));
		if (slots.Count == 0)
			result.Add(Lang.T("no slots"));
		bool compulsory = false;
		foreach (Variant v in slots)
		{
			GDict s = v.AsGodotDictionary();
			compulsory |= s["compulsory"].AsBool();
			string[] units = Strings(s["units"]);
			if (units.Length == 0)
				result.Add(Lang.Fill(Lang.T("slot '%s' has no cards"), s["group"].AsString()));
			foreach (string uid in units)
			{
				string message = Lang.Fill(Lang.T("card %s is not in the unit data"), uid);
				if (GdApi.Unit(uid) == null && !result.Contains(message))
					result.Add(message);
			}
		}
		if (slots.Count > 0 && !compulsory)
			result.Add(Lang.T("no compulsory slot"));
		return result.ToArray();
	}

	public GDict slot(string slot_id)
	{
		foreach (Variant v in slots)
			if (v.AsGodotDictionary()["id"].AsString() == slot_id)
				return v.AsGodotDictionary();
		return new GDict();
	}

	/// <summary>The other slots that cannot be filled together with `slot_id`.</summary>
	public string[] exclusive_partners(string slot_id)
	{
		var result = new List<string>();
		foreach (Variant g in exclusive)
		{
			string[] group = Strings(g);
			if (group.Contains(slot_id))
				result.AddRange(group.Where(other => other != slot_id && !result.Contains(other)));
		}
		return result.ToArray();
	}

	/// <summary>The HQ card, or null when the id is not in the unit data.</summary>
	public UnitData hq_unit() => GdApi.Unit(hq);
}
