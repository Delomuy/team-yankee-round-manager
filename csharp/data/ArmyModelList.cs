using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The models of an army as a plain list ("6x M1A1 Abrams"), to know which miniatures to bring. Counts every model of
/// the chosen sizes (transports included) plus the models that ticked "Add ..." upgrades bring ("Add 1x M47 Dragon
/// missile team", "Add a PKM LMG team &amp; BTR-D (TS159)"). Upgrades that change weapons ("Add AT-11 Sniper missiles")
/// add no models. Shown and saved as text by ModelListDialog (Armies overview, *Model list...*).
/// </summary>
[GlobalClass]
public partial class ArmyModelList : RefCounted
{
	/// <summary>"Add 2x Name (TS1) &amp; Other (TS2) for +1 point." -&gt; the part between "Add" and "for" (Godot's RegEx,
	/// as before).</summary>
	private static readonly RegEx AddRe = RegEx.CreateFromString("^\\s*Add\\s+(.+?)\\s+for\\s+[+\\d]");
	/// <summary>One part: optional "2x" / "a" / "an", the name, optional card reference in brackets.</summary>
	private static readonly RegEx PartRe = RegEx.CreateFromString("^(?:(\\d+)\\s*x\\s+|(?:a|an)\\s+)?(.+?)\\s*(?:\\(([A-Z]{1,3}\\d+[a-z0-9-]*)\\))?$");

	/// <summary>[{"name", "count"}] for the whole army, in order of first appearance.</summary>
	public static GArray models(Army army)
	{
		var totals = new Dictionary<string, int>();
		var order = new List<string>();
		foreach (ArmyEntry e in army.entries)
			foreach (Variant mv in entry_models(e))
			{
				GDict m = mv.AsGodotDictionary();
				string n = m["name"].AsString();
				if (!totals.ContainsKey(n))
				{
					totals[n] = 0;
					order.Add(n);
				}
				totals[n] += m["count"].AsInt32();
			}
		var result = new GArray();
		foreach (string n in order)
			result.Add(new GDict { { "name", n }, { "count", totals[n] } });
		return result;
	}

	/// <summary>The models of one army entry: its size's composition plus models added by ticked upgrades.</summary>
	public static GArray entry_models(ArmyEntry e)
	{
		var result = new GArray();
		UnitData u = e.get_unit();
		UnitOption o = e.get_option();
		if (u == null || o == null)
			return result;
		foreach (Variant cv in o.composition)
		{
			GDict cd = cv.AsGodotDictionary();
			string n = (cd.TryGetValue("name", out Variant nv) ? nv.AsString() : "").StripEdges();
			if (n != "")
				result.Add(new GDict { { "name", n }, { "count", cd.TryGetValue("count", out Variant c) ? c.AsInt32() : 1 } });
		}
		foreach (Variant idx in e.upgrades.Keys)
		{
			int i = idx.AsInt32();
			if (i < 0 || i >= u.upgrades.Count || u.upgrade_kind(i) == "model")
				continue;                               // per-model upgrades change what the models carry
			int qty = System.Math.Max(e.upgrades[idx].AsInt32(), 1);
			GDict up = u.upgrades[i].AsGodotDictionary();
			foreach (Variant mv in upgrade_models(up.TryGetValue("text", out Variant t) ? t.AsString() : ""))
			{
				GDict m = mv.AsGodotDictionary();
				result.Add(new GDict { { "name", m["name"] }, { "count", m["count"].AsInt32() * qty } });
			}
		}
		return result;
	}

	/// <summary>Models an upgrade text adds: [{"name", "count"}], empty when it adds none. The first part counts only
	/// with a number ("1x"), a card reference or a name with "team"; parts after "&amp;" only when the first counts.</summary>
	public static GArray upgrade_models(string text)
	{
		var result = new GArray();
		RegExMatch m = AddRe.Search(text);
		if (m == null)
			return result;
		string[] parts = m.GetString(1).Split('&');
		for (int k = 0; k < parts.Length; k++)
		{
			RegExMatch p = PartRe.Search(parts[k].StripEdges());
			if (p == null)
				return result;
			string name = p.GetString(2).StripEdges();
			bool hasCount = p.GetString(1) != "";
			if (k == 0 && !(hasCount || p.GetString(3) != "" || name.ToLower().Contains("team")))
				return result;
			if (name == "")
				continue;
			result.Add(new GDict { { "name", name }, { "count", hasCount ? p.GetString(1).ToInt() : 1 } });
		}
		return result;
	}

	/// <summary>The list as text: heading, every model with its count, then the units with their models.</summary>
	public static string text(Army army)
	{
		var lines = new List<string>();
		string head = army.army_name != "" ? army.army_name : Lang.T("Army");
		if (army.nation != "")
			head += " - " + RulesDB.nation_label(army.nation);
		lines.Add(head + "  " + Lang.Fill(Lang.T("(%d pts)"), army.total_points()));
		lines.Add("");
		lines.Add(Lang.T("MODELS"));
		int total = 0;
		foreach (Variant mv in models(army))
		{
			GDict m = mv.AsGodotDictionary();
			lines.Add($"{m["count"].AsInt32()}x {m["name"].AsString()}");
			total += m["count"].AsInt32();
		}
		lines.Add(Lang.Fill(Lang.T("Total: %d models"), total));
		lines.Add("");
		lines.Add(Lang.T("UNITS"));
		foreach (ArmyEntry e in army.entries)
		{
			UnitData u = e.get_unit();
			if (u == null)
			{
				lines.Add("? " + e.unit_id);
				continue;
			}
			var parts = new List<string>();
			foreach (Variant mv in entry_models(e))
			{
				GDict m = mv.AsGodotDictionary();
				parts.Add($"{m["count"].AsInt32()}x {m["name"].AsString()}");
			}
			lines.Add($"{u.display_name} ({u.id}, {e.get_points()} pts): {string.Join(", ", parts)}");
			foreach (string up in e.upgrade_lines())
				lines.Add("    + " + up);
		}
		return string.Join("\n", lines) + "\n";
	}
}
