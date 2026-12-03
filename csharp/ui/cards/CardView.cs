using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// Plain-text (BBCode) version of a unit card, the number formatting helpers the card sheet uses, and the card pop-up.
/// Special rules on the card are links (RulesDB.link); connect the label with RulePopup.connect_label().
/// </summary>
[GlobalClass]
public partial class CardView : RefCounted
{
	private const int AUTO = -1;                          // UnitDefs.AUTO
	private const int AIR = 2;                            // UnitDefs.Category.AIR

	public static string _esc(string s) => s.Replace("[", "[lb]");

	public static string _stat(int v)
	{
		if (v == AUTO)
			return "Auto";
		if (v <= 0)
			return "-";
		return v + "+";
	}

	public static string _move(int cm)
	{
		if (cm == AUTO)
			return "Unlimited";
		if (cm <= 0)
			return "-";
		return Lang.Fill(Lang.T("%d\"/%dcm"), GdMath.Round(cm / 2.5), cm);
	}

	public static string _rof(WeaponData w, bool moving)
	{
		if (w.artillery)
			return "Artillery";
		if (w.salvo)
			return "Salvo";
		int v = moving ? w.rof_moving : w.rof_static;
		return v <= 0 ? "-" : v.ToString();
	}

	/// <summary>Table cells; `bold` = translated headers.</summary>
	public static string _cells(IEnumerable<string> cells, bool bold)
	{
		string s = "";
		foreach (string c in cells)
			s += "[cell]" + (bold ? "[b]" + Lang.t(c) + "[/b]" : c) + "[/cell]";
		return s;
	}

	public static string build_bbcode(UnitData u, bool dynamic)
	{
		string t = "";
		t += $"[font_size=24][b]{_esc(u.display_name)}[/b][/font_size]  [color=#6b6b6b]{_esc(u.id.ToString())}  -  {RulesDB.nation_label(u.nation)}[/color]\n";
		string kind = _esc(u.unit_type);
		if (u.special_rules.Length > 0)
			kind += ", " + RulesDB.links(u.special_rules, u.nation, true, false);       // clickable: see RulePopup
		t += $"[i]{kind}[/i]\n";
		if (u.is_attachment)
			t += Lang.T("[color=#8a5a00]Attachment: not bought on its own.[/color]\n");
		if (u.passengers > 0)
			t += Lang.Fill(Lang.T("Carries %d passenger team(s)\n"), u.passengers);
		t += "\n";

		t += "[table=5]";
		t += _cells(new[] { "Tactical", "Terrain Dash", "Cross C. Dash", "Road Dash", "Cross" }, true);
		t += _cells(new[] { _move(u.tactical), _move(u.terrain_dash), _move(u.cross_dash), _move(u.road_dash), _stat(u.cross_skill) }, false);
		t += "[/table]\n";

		var heads = new List<string> { "Courage", "Morale" };
		var vals = new List<string> { _stat(u.courage), _stat(u.morale) };
		if (u.rally > 0)
		{
			heads.Add("Rally");
			vals.Add(_stat(u.rally));
		}
		if (u.remount > 0)
		{
			heads.Add("Remount");
			vals.Add(_stat(u.remount));
		}
		heads.Add("Skill");
		vals.Add(_stat(u.skill));
		if (u.category != AIR)
		{
			heads.AddRange(new[] { "Assault", "Counterattack" });
			vals.AddRange(new[] { _stat(u.assault), _stat(u.counterattack) });
		}
		heads.Add("Is Hit On");
		vals.Add(_stat(u.is_hit_on));
		if (u.save > 0)
		{
			heads.Add("Save");
			vals.Add(_stat(u.save));
		}
		if (u is ArmoredUnitData)
		{
			heads.AddRange(new[] { "Front", "Side", "Top" });
			foreach (Variant c in ArmoredUnitData.armour_columns(u))   // "M1 18\nIPM1 19" like the force builder
				vals.Add(_esc(string.Join("\n", c.AsStringArray())));
		}
		t += $"[table={heads.Count}]";
		t += _cells(heads, true);
		t += _cells(vals, false);
		t += "[/table]\n";
		foreach (Variant rv in ArmoredUnitData.armour_rows(u))
		{
			GDict row = rv.AsGodotDictionary();
			GArray rules = row["rules"].AsGodotArray();
			if (rules.Count > 0)
			{
				var names = new string[rules.Count];
				for (int i = 0; i < rules.Count; i++)
					names[i] = rules[i].AsString();
				t += $"{_esc(row["name"].AsString())}: {RulesDB.links(names, u.nation, true, false)}\n";
			}
		}

		t += Lang.T("[b]Weapons[/b]\n[table=7]");
		t += _cells(new[] { "Weapon", "Range", "h. ROF", "m. ROF", "AT", "FP", "Notes" }, true);
		foreach (WeaponData w in u.weapons)
		{
			string rng = Lang.Fill(Lang.T("%dcm"), w.range_cm);
			if (w.range_cm_min > 0)
				rng = Lang.Fill(Lang.T("%d-%dcm"), w.range_cm_min, w.range_cm);
			t += _cells(new[] { _esc(w.weapon_name), rng, _rof(w, false), _rof(w, true),
					w.anti_tank > 0 ? w.anti_tank.ToString() : "-", _stat(w.firepower), RulesDB.links(w.rules, u.nation, true, false) }, false);
		}
		t += "[/table]\n";

		t += Lang.Fill(Lang.T("[b]Options[/b]  [color=#6b6b6b](%s points)[/color]\n[table=3]"), dynamic ? "dynamic" : "standard");
		t += _cells(new[] { "Teams", "Models", "Points" }, true);
		foreach (UnitOption o in u.options)
			t += _cells(new[] { _esc(o.label), o.models.ToString(), o.cost(dynamic).ToString() }, false);
		t += "[/table]\n";

		if (u.upgrades.Count > 0)
		{
			t += Lang.T("[b]Upgrades[/b]\n");
			for (int i = 0; i < u.upgrades.Count; i++)
			{
				GDict up = u.upgrades[i].AsGodotDictionary();
				string text = up.TryGetValue("text", out Variant tv) ? tv.ToString() : "";
				t += $"- {_esc(text)}  [color=#6b6b6b]({u.upgrade_price_text(i)})[/color]\n";
			}
		}
		if (u.notes.Length > 0)
		{
			t += Lang.T("[b]Notes[/b]\n");
			foreach (string n in u.notes)
				t += $"- {_esc(n)}\n";
		}
		return t;
	}

	/// <summary>Opens the card in a pop-up (the same sheet as the Cards tab). `host` is any node already in the scene tree.</summary>
	public static void popup(UnitData u, Node host)
	{
		var dlg = GD.Load<PackedScene>("res://scenes/card_popup.tscn").Instantiate<AcceptDialog>();
		dlg.Title = u.display_name;
		Vector2 room = host.GetViewport().GetVisibleRect().Size;
		var scroll = dlg.GetNode<ScrollContainer>("%Scroll");
		scroll.CustomMinimumSize = new Vector2((float)Math.Min(1060.0, room.X - 80.0), (float)Math.Min(700.0, room.Y - 140.0));
		UnitSheet sheet = UnitSheet.make().setup(u, ArmyManager.Instance.use_dynamic_points, false, 0);
		sheet.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		scroll.AddChild(sheet);
		host.AddChild(dlg);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
		UIUtil.fit_popup(dlg, scroll, sheet, room.Y - 140.0);       // no empty space under a short card
	}
}
