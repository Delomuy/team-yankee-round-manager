using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// The card editor (Cards > New card, and Edit card / Copy card in a card's window). It edits a dictionary in the unit
/// file format (UnitDatabase.unit_to_dict) and saves it with UnitDatabase.save_custom into data/&lt;prefix&gt;/&lt;prefix&gt;_custom_units.json.
///   Card:        id (new and copied cards only; a copy gets a free id such as TS123c), name, nation, kind of unit
///                (Armored / Ground / Air, which decides the fields below), card type, aircraft type, "transport card"
///   Ratings:     Is hit on, Skill, Courage, Morale, Rally / Remount, Assault, Counterattack, Save, Armour
///   Movement:    Tactical, Terrain, Cross-country, Road, Cross (-1 = Auto)
///   Rules:       special rules, army-list limits (copies, exclusive with, formation only)
///   Upgrades: text, points and how they are paid (once / each one picked / for every model, with what to count).
///   Weapons, Sizes and points (each size lists its models; a row linked to a transport card brings that transport
///   into the battle as its own unit), Upgrades, and the transport links.
/// Changing a card from the main files keeps the original: "Restore original" in the card window brings it back.
/// Layout: scenes/unit_editor.tscn (create with make()), with editor_section / editor_card / editor_rules / editor_size
/// / editor_upgrade / editor_transport / editor_carried .tscn; the rating rows and the weapon and armour grids, whose
/// fields depend on the card, are built here.
/// Modes: 0 NEW, 1 EDIT, 2 COPY (CardDefs.EditorMode for GDScript).
/// </summary>
[GlobalClass]
public partial class UnitEditor : ConfirmationDialog
{
	[Signal] public delegate void savedEventHandler(string id);

	public enum EditorMode { NEW, EDIT, COPY }    // CardDefs.EditorMode for GDScript (Window has a Mode)

	private static readonly string[] KINDS = { "Armoured", "Ground", "Air" };
	private static readonly string[] KIND_KEYS = { "armored", "ground", "air" };
	private static readonly Dictionary<string, string[]> TYPES = new()
	{
		["armored"] = new[] { "Tank Unit", "Unarmoured Tank Unit", "Tank Formation", "Tank Attachment", "Independent Tank Unit" },
		["ground"] = new[] { "Infantry Unit", "Infantry Formation", "Infantry Attachment", "Gun Unit" },
		["air"] = new[] { "Helicopter Aircraft Unit", "Strike Aircraft Unit" },
	};
	private const int AUTO = -1;                     // UnitDefs.AUTO

	public int edit_mode = (int)EditorMode.EDIT;
	public GDict _d = new();                         // the card being edited (unit file format)
	public string _original_id = "";
	public VBoxContainer _body;
	public Label _status;
	public GArray _nations = new();
	public GArray _transports = new();               // UnitData of every card that can carry passengers
	public GArray _link_units = new(); // cards to give this transport when saving (transport cards only)

	private static PackedScene SECTION => GD.Load<PackedScene>("res://scenes/editor_section.tscn");
	private static PackedScene CARD_FIELDS => GD.Load<PackedScene>("res://scenes/editor_card.tscn");
	private static PackedScene RULES => GD.Load<PackedScene>("res://scenes/editor_rules.tscn");
	private static PackedScene SIZE => GD.Load<PackedScene>("res://scenes/editor_size.tscn");
	private static PackedScene UPGRADE => GD.Load<PackedScene>("res://scenes/editor_upgrade.tscn");
	private static PackedScene TRANSPORT => GD.Load<PackedScene>("res://scenes/editor_transport.tscn");
	private static PackedScene CARRIED => GD.Load<PackedScene>("res://scenes/editor_carried.tscn");

	private static UnitDatabase DB => UnitDatabase.Instance;

	/// <summary>A new one (scenes/unit_editor.tscn); then call setup().</summary>
	public static UnitEditor make() => GD.Load<PackedScene>("res://scenes/unit_editor.tscn").Instantiate<UnitEditor>();

	// ---- Variant helpers (GDScript str() / int() / bool() of a dictionary value)

	private static string S(GDict d, string key, string def = "") =>
			d.TryGetValue(key, out Variant v) ? v.AsString() : def;

	private static int I(GDict d, string key, int def = 0) =>
			d.TryGetValue(key, out Variant v) ? (int)v.AsDouble() : def;

	private static double F(GDict d, string key, double def = 0) =>
			d.TryGetValue(key, out Variant v) ? v.AsDouble() : def;

	private static bool B(GDict d, string key, bool def = false) =>
			d.TryGetValue(key, out Variant v) ? v.AsBool() : def;

	private static GArray A(GDict d, string key) =>
			d.TryGetValue(key, out Variant v) ? ToArray(v) : new GArray();

	/// <summary>Array or PackedStringArray value as an Array (GDScript iterates both the same way).</summary>
	private static GArray ToArray(Variant v)
	{
		if (v.VariantType == Variant.Type.Array)
			return v.AsGodotArray();
		var a = new GArray();
		if (v.VariantType == Variant.Type.PackedStringArray)
			foreach (string s in v.AsStringArray())
				a.Add(s);
		return a;
	}

	private static string[] Strings(Variant v)
	{
		var outL = new List<string>();
		foreach (Variant x in ToArray(v))
			outL.Add(x.AsString());
		return outL.ToArray();
	}

	private static string TrimSuffix(string s, string suffix) => s.EndsWith(suffix) ? s[..^suffix.Length] : s;

	/// <summary>Opens `u` for editing (EDIT), as a copy (COPY) or, with u = null, a new card of `nation`.
	/// (GDScript default was nation "".)</summary>
	public UnitEditor setup(UnitData u, int p_mode, string nation)
	{
		edit_mode = p_mode;
		if (u != null)
		{
			_d = DB.unit_to_dict(u).Duplicate(true);
			_original_id = u.id.ToString();
		}
		else
			_d = _blank(nation);
		if (edit_mode == (int)EditorMode.COPY)
		{
			_d["id"] = DB.free_id(_original_id);
			_d["name"] = _d["name"].AsString() + Lang.T(" (copy)");
		}
		string t_edit = Lang.Fill(Lang.T("Edit card %s"), _original_id);
		string t_copy = Lang.Fill(Lang.T("Copy of card %s"), _original_id);
		Title = edit_mode == (int)EditorMode.NEW ? "New card" : edit_mode == (int)EditorMode.EDIT ? t_edit : t_copy;
		_nations = new GArray();
		foreach (string n in DB.get_nations())
			_nations.Add(n);
		_transports = DB.transport_cards();

		GetNode<PanelContainer>("%Paper").AddThemeStyleboxOverride("panel", Paper.style(new Color(0.97f, 0.96f, 0.93f), 12, 8));
		_status = GetNode<Label>("%Status");
		_body = GetNode<VBoxContainer>("%Body");
		GetOkButton().Pressed += _on_save_pressed;
		rebuild();
		return this;
	}

	private static GDict _new_option() => new GDict
	{
		{ "label", "" }, { "models", 1 }, { "transport_models", 0 }, { "points", 1 }, { "points_dynamic", 1 },
		{ "composition", new GArray { new GDict { { "count", 1 }, { "name", "" } } } },
	};

	public GDict _blank(string nation) => new GDict
	{
		{ "id", "" }, { "name", "New unit" }, { "nation", nation }, { "category", "armored" }, { "unit_type", "Tank Unit" },
		{ "special_rules", new GArray() }, { "tactical", 25 }, { "terrain_dash", 35 }, { "cross_dash", 50 }, { "road_dash", 60 }, { "cross_skill", 3 },
		{ "courage", 4 }, { "morale", 3 }, { "rally", 0 }, { "remount", 3 }, { "skill", 4 }, { "assault", 4 }, { "counterattack", 4 },
		{ "is_hit_on", 4 }, { "save", 0 }, { "armour_front", 0 }, { "armour_side", 0 }, { "armour_top", 0 },
		{ "options", new GArray { _new_option() } },
		{ "weapons", new GArray() }, { "max_copies", 1 }, { "exclusive_with", new GArray() }, { "formation_only", false }, { "hq", false },
	};

	/// <summary>The card as it would be saved now (for the smoke test and the save button).</summary>
	public GDict card() => _d;

	// ------------------------------------------------------------------ drawing

	public void rebuild()
	{
		UIUtil.clear_children(_body);
		string cat = _d["category"].AsString();
		_body.AddChild(_section("CARD"));
		_body.AddChild(_card_grid());
		_body.AddChild(_section("RATINGS"));
		_body.AddChild(_ratings(cat));
		if (cat == "armored")
		{
			_body.AddChild(_section("OTHER ARMOUR TYPES", "+ Add armour type", _on_add_armour));
			_body.AddChild(_armour_variants_box());
		}
		_body.AddChild(_section("MOVEMENT"));
		_body.AddChild(_movement());
		_body.AddChild(_section("SPECIAL RULES AND ARMY LIST"));
		_body.AddChild(_rules_box());
		_body.AddChild(_section("WEAPONS", "+ Add weapon", _on_add_weapon));
		_body.AddChild(_weapons_box());
		if (B(_d, "is_attachment"))
		{
			_body.AddChild(_section("UNITS THAT RIDE IN THIS TRANSPORT"));
			_body.AddChild(_carried_box());
		}
		else
		{
			_body.AddChild(_section("SIZES AND POINTS", "+ Add size", _on_add_option));
			_body.AddChild(UIUtil.note("Each size lists its models. A row linked to a transport card is the unit's transport: "
					+ "in a battle those vehicles become a unit of their own that the infantry can mount."));
			int n = _d["options"].AsGodotArray().Count;
			for (int i = 0; i < n; i++)
				_body.AddChild(_option_box(i));
			_body.AddChild(_section("TRANSPORT"));
			_body.AddChild(_transport_box());
			_body.AddChild(_section("UPGRADES", "+ Add upgrade", _on_add_upgrade));
			_body.AddChild(_upgrades_box());
		}
		_check();
	}

	/// <summary>A section heading with an optional button on the right (scenes/editor_section.tscn).</summary>
	private Control _section(string text, string button = "", Action handler = null)
	{
		var h = SECTION.Instantiate<HBoxContainer>();
		h.GetNode<Label>("%Title").Text = text;
		if (button != "")
		{
			var b = h.GetNode<Button>("%Action");
			b.Text = button;
			b.Visible = true;
			b.Pressed += handler;
		}
		return h;
	}

	/// <summary>Id, name, nation, kind, card type, aircraft type, transport card (scenes/editor_card.tscn).</summary>
	private Control _card_grid()
	{
		var box = CARD_FIELDS.Instantiate<VBoxContainer>();
		LineEdit id_edit = _bind_line(box.GetNode<LineEdit>("%Id"), "id");
		if (edit_mode == (int)EditorMode.EDIT)
		{
			id_edit.Editable = false;
			id_edit.TooltipText = "The id of an existing card cannot change (armies and formations use it). Use Copy card for a card with another id.";
		}
		else
			id_edit.TooltipText = "A unique code, e.g. TS123c. Armies and formations refer to the card by it.";
		_bind_line(box.GetNode<LineEdit>("%UnitName"), "name");
		var nat = box.GetNode<OptionButton>("%Nation");
		foreach (Variant n in _nations)
			UIUtil.add_nation_item(nat, n.AsString(), "");
		int at = _nations.IndexOf(_d["nation"].AsString());
		if (at < 0)
		{
			nat.AddItem(_d["nation"].AsString());
			_nations.Add(_d["nation"].AsString());
			at = _nations.Count - 1;
		}
		nat.Select(at);
		nat.ItemSelected += i =>
		{
			_d["nation"] = _nations[(int)i].AsString();
			_check();
		};
		box.GetNode<Button>("%NewNation").Pressed += () => NationDialog.open_with(this, _on_nation_created);
		var kind = box.GetNode<OptionButton>("%Kind");              // its items are KINDS, in that order
		kind.Select(Array.IndexOf(KIND_KEYS, _d["category"].AsString()));
		kind.ItemSelected += _on_kind_chosen;
		LineEdit tl = _bind_line(box.GetNode<LineEdit>("%UnitType"), "unit_type");
		var pick = box.GetNode<MenuButton>("%TypePick");
		foreach (string t in TYPES[_d["category"].AsString()])
			pick.GetPopup().AddItem(t);
		pick.GetPopup().IndexPressed += i =>
		{
			_d["unit_type"] = pick.GetPopup().GetItemText((int)i);
			tl.Text = _d["unit_type"].AsString();
		};
		bool is_air = _d["category"].AsString() == "air";
		box.GetNode<Control>("%AircraftLabel").Visible = is_air;
		box.GetNode<Control>("%Spacer1").Visible = !is_air;
		box.GetNode<Control>("%Spacer2").Visible = !is_air;
		var air = box.GetNode<OptionButton>("%Aircraft");
		air.Visible = is_air;
		if (is_air)
		{
			air.Select(S(_d, "aircraft_type", "helicopter") == "jet" ? 1 : 0);
			air.ItemSelected += i => _d["aircraft_type"] = new[] { "helicopter", "jet" }[(int)i];
		}
		var att = box.GetNode<CheckBox>("%Attachment");
		att.ButtonPressed = B(_d, "is_attachment");
		att.Toggled += _on_attachment_toggled;
		_bind_spin(box.GetNode<SpinBox>("%Passengers"), "passengers");
		return box;
	}

	private Control _ratings(string cat)
	{
		var fields = new List<(string, string, int, int)> { ("is_hit_on", "Is hit on", 1, 7), ("skill", "Skill", 0, 7),
				("courage", "Courage", 0, 7), ("morale", "Morale", 0, 7) };
		if (cat == "ground")
			fields.Add(("rally", "Rally", 0, 7));
		else
			fields.Add(("remount", "Remount", 0, 7));
		fields.AddRange(new[] { ("assault", "Assault", 0, 7), ("counterattack", "Counterattack", 0, 7), ("save", "Save", 0, 7) });
		if (cat == "armored")
			fields.AddRange(new[] { ("armour_front", "Armour front", 0, 30), ("armour_side", "Armour side", 0, 30),
					("armour_top", "Armour top", 0, 30) });
		VBoxContainer box = UIUtil.vbox(4);
		box.AddChild(_spin_flow(fields));
		box.AddChild(UIUtil.note("Ratings are the 'n+' numbers of the card (Skill 4+ = 4). 0 = the card does not have it. "
				+ "Save: infantry, aircraft and unarmoured vehicles."));
		return box;
	}

	/// <summary>Second armour types of one card (M1 and IPM1 Abrams, M3 and M3A2 Bradley): one row each, named after the
	/// model (a size row, or the model a "Replace ... with ..." upgrade brings).</summary>
	private Control _armour_variants_box()
	{
		VBoxContainer box = UIUtil.vbox(4);
		if (!_d.ContainsKey("armour_variants") || _d["armour_variants"].VariantType != Variant.Type.Array)
			_d["armour_variants"] = new GArray();
		GArray list = _d["armour_variants"].AsGodotArray();
		if (list.Count > 0)
		{
			var g = new GridContainer();
			g.Columns = 6;
			g.AddThemeConstantOverride("h_separation", 6);
			foreach (string h in new[] { "Model", "Front", "Side", "Top", "Extra armour rules (comma separated)", "" })
				g.AddChild(UIUtil.bold_label(h, 13, AppTheme.INK, HorizontalAlignment.Left));
			for (int i = 0; i < list.Count; i++)
			{
				int idx = i;
				GDict v = list[i].AsGodotDictionary();
				var n = new LineEdit();
				n.Text = S(v, "name");
				n.PlaceholderText = "IPM1 Abrams";
				n.CustomMinimumSize = new Vector2(200, 0);
				n.TextChanged += t =>
				{
					v["name"] = GdPath.Strip(t);
					_check();
				};
				g.AddChild(n);
				foreach (string key in new[] { "front", "side", "top" })
				{
					SpinBox s = UIUtil.small_spin(0, 30, F(v, key), 3);
					s.ValueChanged += x => v[key] = (int)x;
					g.AddChild(s);
				}
				var r = new LineEdit();
				r.Text = string.Join(", ", Strings(v.TryGetValue("rules", out Variant rv) ? rv : new GArray()));
				r.PlaceholderText = "ERA";
				r.CustomMinimumSize = new Vector2(200, 0);
				r.TextChanged += t => v["rules"] = _split(t);
				g.AddChild(r);
				g.AddChild(CardActions.button("X", () =>
				{
					list.RemoveAt(idx);
					rebuild();
				}));
			}
			box.AddChild(g);
		}
		box.AddChild(UIUtil.note("Only for a card whose models do not all have the same armour. The ratings above are for the "
				+ "other models. Model = the name in a size row, or the model a 'Replace ... with ...' upgrade brings "
				+ "(IPM1 Abrams): in a battle those models use these ratings."));
		return box;
	}

	private void _on_add_armour()
	{
		if (!_d.TryGetValue("armour_variants", out Variant av) || av.VariantType != Variant.Type.Array)
			_d["armour_variants"] = new GArray();
		_d["armour_variants"].AsGodotArray().Add(new GDict { { "name", "" }, { "front", I(_d, "armour_front") },
				{ "side", I(_d, "armour_side") }, { "top", I(_d, "armour_top") } });
		rebuild();
	}

	private Control _movement()
	{
		VBoxContainer box = UIUtil.vbox(4);
		box.AddChild(_spin_flow(new List<(string, string, int, int)> { ("tactical", "Tactical cm", -1, 300), ("terrain_dash", "Terrain dash cm", -1, 300),
				("cross_dash", "Cross-country dash cm", -1, 300), ("road_dash", "Road dash cm", -1, 300),
				("cross_skill", "Cross", -1, 7) }));
		box.AddChild(UIUtil.note("-1 = Auto / unlimited (aircraft, or a Cross the unit passes automatically)."));
		return box;
	}

	/// <summary>Special rules and the army-list limits (scenes/editor_rules.tscn).</summary>
	private Control _rules_box()
	{
		var g = RULES.Instantiate<GridContainer>();
		var rules = g.GetNode<LineEdit>("%Rules");
		rules.Text = string.Join(", ", Strings(_d.TryGetValue("special_rules", out Variant sr) ? sr : new GArray()));
		rules.TextChanged += t => _d["special_rules"] = _split(t);
		_bind_spin(g.GetNode<SpinBox>("%Copies"), "max_copies");
		var ex = g.GetNode<LineEdit>("%Exclusive");
		ex.Text = string.Join(", ", Strings(_d.TryGetValue("exclusive_with", out Variant ew) ? ew : new GArray()));
		ex.TextChanged += t => _d["exclusive_with"] = _split(t);
		var fo = g.GetNode<CheckBox>("%FormationOnly");
		fo.ButtonPressed = B(_d, "formation_only");
		fo.Toggled += on => _d["formation_only"] = on;
		var hq = g.GetNode<CheckBox>("%Hq");
		hq.ButtonPressed = _d.TryGetValue("hq", out Variant hv) ? hv.AsBool()
				: UnitData.guess_hq(S(_d, "unit_type"), S(_d, "name"));
		hq.Toggled += on => _d["hq"] = on;
		_d["hq"] = hq.ButtonPressed;
		return g;
	}

	// ---- weapons

	private static readonly (string key, string head, int kind)[] W_COLS =
	{
		("name", "Weapon", 0), ("range_cm_min", "Min cm", 1), ("range_cm", "Range cm", 1),
		("rof_static", "ROF halted", 1), ("rof_moving", "ROF moving", 1), ("salvo", "Salvo", 2),
		("artillery", "Artillery", 2), ("anti_tank", "AT", 1), ("firepower", "FP", 1), ("rules", "Rules (comma separated)", 3),
	};

	private Control _weapons_box()
	{
		GArray weapons = _d["weapons"].AsGodotArray();
		if (weapons.Count == 0)
			return UIUtil.note("No weapons. Press + Add weapon.");
		var g = new GridContainer();
		g.Columns = W_COLS.Length + 1;
		g.AddThemeConstantOverride("h_separation", 6);
		foreach (var c in W_COLS)
			g.AddChild(UIUtil.bold_label(c.head, 13, AppTheme.INK, HorizontalAlignment.Left));
		g.AddChild(new Control());
		for (int i = 0; i < weapons.Count; i++)
		{
			int idx = i;
			GDict w = weapons[i].AsGodotDictionary();
			foreach (var c in W_COLS)
			{
				string key = c.key;
				switch (c.kind)
				{
					case 0:
					{
						var l = new LineEdit();
						l.Text = S(w, key);
						l.CustomMinimumSize = new Vector2(230, 0);
						l.TextChanged += t =>
						{
							w[key] = GdPath.Strip(t);
							_check();
						};
						g.AddChild(l);
						break;
					}
					case 1:
					{
						SpinBox s = UIUtil.small_spin(0, 300, F(w, key), 3);
						s.ValueChanged += v => w[key] = (int)v;
						g.AddChild(s);
						break;
					}
					case 2:
					{
						CheckBox cb = UIUtil.check("", B(w, key));
						cb.Toggled += on => w[key] = on;
						g.AddChild(cb);
						break;
					}
					case 3:
					{
						var r = new LineEdit();
						r.Text = string.Join(", ", Strings(w.TryGetValue(key, out Variant rv) ? rv : new GArray()));
						r.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
						r.CustomMinimumSize = new Vector2(240, 0);
						r.TextChanged += t => w[key] = _split(t);
						g.AddChild(r);
						break;
					}
				}
			}
			g.AddChild(CardActions.button("X", () => _on_remove_row("weapons", idx)));
		}
		VBoxContainer box = UIUtil.vbox(4);
		box.AddChild(g);
		box.AddChild(UIUtil.note("ROF 0 = cannot fire in that state. FP is the 'n+' number (FP 3+ = 3). Salvo / Artillery: "
				+ "the card says SALVO or ARTILLERY instead of a ROF."));
		return box;
	}

	// ---- sizes

	/// <summary>One size: label, points, its model rows (scenes/editor_size.tscn).</summary>
	private Control _option_box(int i)
	{
		GDict o = _d["options"].AsGodotArray()[i].AsGodotDictionary();
		var box = SIZE.Instantiate<PaperPanel>();
		box.FrameColor = AppTheme.EDGE;
		box.GetNode<Label>("%SizeTitle").Text = Lang.Fill(Lang.T("Size %d"), i + 1);
		var lab = box.GetNode<LineEdit>("%SizeLabel");
		lab.Text = S(o, "label");
		lab.TextChanged += t => o["label"] = GdPath.Strip(t);
		var pts = box.GetNode<SpinBox>("%Points");
		pts.Value = F(o, "points");
		pts.ValueChanged += val => o["points"] = (int)val;
		var dyn = box.GetNode<SpinBox>("%Dynamic");
		dyn.Value = o.TryGetValue("points_dynamic", out Variant pd) ? pd.AsDouble() : F(o, "points");
		dyn.ValueChanged += val => o["points_dynamic"] = (int)val;
		var del = box.GetNode<Button>("%DeleteSize");
		del.Disabled = _d["options"].AsGodotArray().Count <= 1;
		del.Pressed += () => _on_remove_row("options", i);

		GArray comp = o["composition"].AsGodotArray();
		var g = box.GetNode<GridContainer>("%Models");
		for (int k = 0; k < comp.Count; k++)
		{
			int kk = k;
			GDict item = comp[k].AsGodotDictionary();
			SpinBox cnt = UIUtil.small_spin(1, 99, F(item, "count", 1), 3);
			cnt.ValueChanged += val => item["count"] = (int)val;
			g.AddChild(cnt);
			var nm = new LineEdit();
			nm.Text = S(item, "name");
			nm.PlaceholderText = "model, e.g. M1A1 Abrams or AK-74 team";
			nm.CustomMinimumSize = new Vector2(320, 0);
			nm.TextChanged += t => item["name"] = GdPath.Strip(t);
			g.AddChild(nm);
			g.AddChild(_transport_picker(item, nm));
			g.AddChild(CardActions.button("X", () => _on_remove_model(i, kk)));
		}
		box.GetNode<Button>("%AddModels").Pressed += () => _on_add_model(i, false);
		box.GetNode<Button>("%AddTransport").Pressed += () => _on_add_model(i, true);
		return box;
	}

	/// <summary>The "Transport card" drop-down of one model row: none = models of this unit, else the transport card they are.</summary>
	private OptionButton _transport_picker(GDict item, LineEdit name_edit)
	{
		var opt = new OptionButton();
		opt.AddItem("models of this unit");
		var ids = new List<string> { "" };
		string cur = S(item, "unit_id");
		foreach (Variant tv in _transports)
		{
			var t = tv.As<UnitData>();
			opt.AddItem(Lang.Fill(Lang.T("transport: %s (%s, %s)"), t.display_name, t.id.ToString(), RulesDB.nation_label(t.nation)));
			ids.Add(t.id.ToString());
		}
		if (cur != "" && !ids.Contains(cur))
		{
			opt.AddItem(Lang.Fill(Lang.T("transport: %s (not a known card)"), cur));
			ids.Add(cur);
		}
		opt.Select(ids.IndexOf(cur));
		UIUtil.narrow(opt, 360);
		opt.TooltipText = "Link the row to a transport card: those vehicles come into the battle as the unit's transport.";
		opt.ItemSelected += idx =>
		{
			string tid = ids[(int)idx];
			if (tid == "")
				item.Remove("unit_id");
			else
			{
				item["unit_id"] = tid;
				UnitData t = DB.get_unit(new StringName(tid));
				if (t != null && GdPath.Strip(name_edit.Text) == "")
				{
					item["name"] = TrimSuffix(t.display_name, " Transport");
					name_edit.Text = item["name"].AsString();
				}
			}
			_check();
		};
		return opt;
	}

	/// <summary>The default transport: shows which transport cards the sizes use and adds one to every size.</summary>
	private Control _transport_box()
	{
		var v = TRANSPORT.Instantiate<VBoxContainer>();
		List<string> used = _used_transports();
		var names = new List<string>();
		foreach (string tid in used)
		{
			UnitData t = DB.get_unit(new StringName(tid));
			names.Add($"{(t != null ? t.display_name : "?")} ({tid})");
		}
		v.GetNode<Label>("%RidesIn").Text = Lang.T("Rides in: ") + (names.Count > 0 ? string.Join(", ", names) : "no transport linked");
		var opt = v.GetNode<OptionButton>("%Transport");
		var ids = new List<string>();
		string nation = _d["nation"].AsString();
		foreach (Variant tv in _transports)
		{
			var t = tv.As<UnitData>();
			if (t.nation == nation)
			{
				opt.AddItem($"{t.display_name} ({t.id})");
				ids.Add(t.id.ToString());
			}
		}
		foreach (Variant tv in _transports)
		{
			var t = tv.As<UnitData>();
			if (t.nation != nation)
			{
				opt.AddItem($"{t.display_name} ({t.id}, {RulesDB.nation_label(t.nation)})");
				ids.Add(t.id.ToString());
			}
		}
		var cnt = v.GetNode<SpinBox>("%Count");
		var b = v.GetNode<Button>("%AddToEvery");
		b.Pressed += () =>
		{
			if (opt.Selected >= 0)
				_link_transport(ids[opt.Selected], (int)cnt.Value);
		};
		b.Disabled = ids.Count == 0;
		return v;
	}

	/// <summary>Transport cards: which units ride in it, and a way to link more (scenes/editor_carried.tscn).</summary>
	private Control _carried_box()
	{
		var v = CARRIED.Instantiate<VBoxContainer>();
		string[] users = edit_mode == (int)EditorMode.EDIT ? DB.users_of_transport(_d["id"].AsString()) : Array.Empty<string>();
		var names = new List<string>();
		foreach (string uid in users)
		{
			UnitData u = DB.get_unit(new StringName(uid));
			names.Add($"{(u != null ? u.display_name : "?")} ({uid})");
		}
		v.GetNode<Label>("%UsedBy").Text = Lang.T("Used by: ") + (names.Count > 0 ? string.Join(", ", names) : "no unit yet");
		var pending = v.GetNode<VBoxContainer>("%Pending");
		foreach (Variant uid in _link_units)
			pending.AddChild(UIUtil.label(Lang.Fill(Lang.T("Will be linked when you save: %s"), uid.AsString()), UIUtil.GOOD));
		pending.Visible = _link_units.Count > 0;
		var opt = v.GetNode<OptionButton>("%Unit");
		var ids = new List<string>();
		foreach (UnitData u in DB.query(_d["nation"].AsString(), -1, false))
		{
			string uid = u.id.ToString();
			if (Array.IndexOf(users, uid) < 0 && !_link_units.Contains(uid) && uid != _d["id"].AsString())
			{
				opt.AddItem($"{u.display_name} ({uid})");
				ids.Add(uid);
			}
		}
		var b = v.GetNode<Button>("%Link");
		b.Pressed += () =>
		{
			if (opt.Selected >= 0)
			{
				_link_units.Add(ids[opt.Selected]);
				rebuild();
			}
		};
		b.Disabled = ids.Count == 0;
		return v;
	}

	// ---- upgrades

	private Control _upgrades_box()
	{
		GArray ups = A(_d, "upgrades");
		if (ups.Count == 0)
			return UIUtil.note("No upgrades.");
		VBoxContainer box = UIUtil.vbox(6);
		for (int i = 0; i < ups.Count; i++)
			box.AddChild(_upgrade_box(ups[i].AsGodotDictionary(), i));
		return box;
	}

	/// <summary>One upgrade: text, points, how it is paid and, for "every model", what to count (scenes/editor_upgrade.tscn).</summary>
	private Control _upgrade_box(GDict up, int i)
	{
		var v = UPGRADE.Instantiate<VBoxContainer>();
		var t = v.GetNode<LineEdit>("%Text");
		t.Text = S(up, "text");
		t.TextChanged += s => up["text"] = GdPath.Strip(s);
		var c = v.GetNode<SpinBox>("%Cost");
		c.Value = F(up, "cost");
		c.ValueChanged += val => up["cost"] = (int)val;
		var kind = v.GetNode<OptionButton>("%Kind");               // its items are UPGRADE_KINDS, in that order
		kind.Select(_upgrade_kind_index(up));
		kind.ItemSelected += idx => _on_upgrade_kind_chosen((int)idx, up);
		v.GetNode<Button>("%Remove").Pressed += () => _on_remove_row("upgrades", i);
		if (S(up, "per") == "model")
		{
			v.GetNode<Control>("%CountRow").Visible = true;
			var word = v.GetNode<LineEdit>("%CountModels");
			word.Text = S(up, "count_models");
			word.TextChanged += s =>
			{
				if (GdPath.Strip(s) == "")
					up.Remove("count_models");
				else
					up["count_models"] = GdPath.Strip(s);
			};
			var fixedS = v.GetNode<SpinBox>("%Fixed");
			fixedS.Value = F(up, "count");
			fixedS.ValueChanged += val =>
			{
				if ((int)val <= 0)
					up.Remove("count");
				else
					up["count"] = (int)val;
			};
			var group = v.GetNode<SpinBox>("%Group");
			group.Value = F(up, "group", 1);
			group.ValueChanged += val =>
			{
				if ((int)val <= 1)
					up.Remove("group");
				else
					up["group"] = (int)val;
			};
		}
		return v;
	}

	public static int _upgrade_kind_index(GDict up)
	{
		if (S(up, "per") == "model")
			return 2;
		return B(up, "per_model") ? 1 : 0;
	}

	private void _on_upgrade_kind_chosen(int idx, GDict up)
	{
		up["per_model"] = idx == 1;
		if (idx == 2)
			up["per"] = "model";
		else
			foreach (string k in new[] { "per", "count_models", "count", "group" })
				up.Remove(k);
		rebuild();
	}

	// ---- small builders

	private SpinBox _spin(string key, int lo, int hi)
	{
		SpinBox s = UIUtil.small_spin(lo, hi, F(_d, key), 3);
		s.ValueChanged += v => _d[key] = (int)v;
		return s;
	}

	/// <summary>A LineEdit of a scene bound to field `key` of the card.</summary>
	private LineEdit _bind_line(LineEdit l, string key)
	{
		l.Text = S(_d, key);
		l.TextChanged += t =>
		{
			_d[key] = GdPath.Strip(t);
			_check();
		};
		return l;
	}

	/// <summary>A SpinBox of a scene bound to field `key` of the card (room for three digits, like UIUtil.small_spin).</summary>
	private SpinBox _bind_spin(SpinBox sp, string key)
	{
		sp.GetLineEdit().AddThemeConstantOverride("minimum_character_width", 3);
		sp.Value = F(_d, key);
		sp.ValueChanged += v => _d[key] = (int)v;
		return sp;
	}

	/// <summary>A wrapping row of "Label [spin]" pairs: (key, label, min, max).</summary>
	private Control _spin_flow(List<(string, string, int, int)> fields)
	{
		var f = new HFlowContainer();
		f.AddThemeConstantOverride("h_separation", 14);
		f.AddThemeConstantOverride("v_separation", 6);
		foreach (var (key, label, lo, hi) in fields)
		{
			HBoxContainer h = UIUtil.hbox(4);
			h.AddChild(UIUtil.label(label, AppTheme.INK));
			h.AddChild(_spin(key, lo, hi));
			f.AddChild(h);
		}
		return f;
	}

	public static GArray _split(string text)
	{
		var outA = new GArray();
		foreach (string part in text.Split(",", StringSplitOptions.RemoveEmptyEntries))
		{
			string p = GdPath.Strip(part);
			if (p != "")
				outA.Add(p);
		}
		return outA;
	}

	// ------------------------------------------------------------------ changes

	/// <summary>A nation was added from the card editor: the card belongs to it now.</summary>
	private void _on_nation_created(string nation)
	{
		_nations = new GArray();
		foreach (string n in DB.get_nations())
			_nations.Add(n);
		_d["nation"] = nation;
		rebuild();
	}

	private void _on_kind_chosen(long idx)
	{
		string cat = KIND_KEYS[idx];
		if (cat == _d["category"].AsString())
			return;
		_d["category"] = cat;
		string[] types = TYPES[cat];
		if (Array.IndexOf(types, _d["unit_type"].AsString()) < 0)
			_d["unit_type"] = types[0];
		if (cat == "air")
		{
			_d["aircraft_type"] = S(_d, "aircraft_type", "helicopter");
			foreach (string k in new[] { "tactical", "terrain_dash", "cross_dash", "road_dash", "cross_skill" })
				_d[k] = AUTO;
		}
		rebuild();
	}

	private void _on_attachment_toggled(bool on)
	{
		_d["is_attachment"] = on;
		if (on)
		{
			_d["options"] = new GArray();
			string cat = _d["category"].AsString();
			if (TYPES.ContainsKey(cat) && cat != "air")
				_d["unit_type"] = cat == "armored" ? "Tank Attachment" : "Infantry Attachment";
		}
		else if (_d["options"].AsGodotArray().Count == 0)
			_d["options"] = new GArray { _new_option() };
		rebuild();
	}

	private void _on_add_weapon()
	{
		_d["weapons"].AsGodotArray().Add(new GDict { { "name", "" }, { "range_cm_min", 0 }, { "range_cm", 40 }, { "rof_static", 1 },
				{ "rof_moving", 1 }, { "salvo", false }, { "artillery", false }, { "anti_tank", 0 }, { "firepower", 6 }, { "rules", new GArray() } });
		rebuild();
	}

	private void _on_add_option()
	{
		GArray opts = _d["options"].AsGodotArray();
		GDict o = opts.Count > 0 ? opts[opts.Count - 1].AsGodotDictionary().Duplicate(true) : _new_option();
		o["label"] = "";
		opts.Add(o);
		rebuild();
	}

	private void _on_add_model(int i, bool transport)
	{
		var item = new GDict { { "count", 1 }, { "name", "" } };
		if (transport && _transports.Count > 0)
		{
			List<string> used = _used_transports();
			string tid = used.Count > 0 ? used[0] : _first_transport_of_nation();
			UnitData t = DB.get_unit(new StringName(tid));
			item["unit_id"] = tid;
			item["name"] = t != null ? TrimSuffix(t.display_name, " Transport") : "";
		}
		_d["options"].AsGodotArray()[i].AsGodotDictionary()["composition"].AsGodotArray().Add(item);
		rebuild();
	}

	private void _on_remove_model(int i, int k)
	{
		_d["options"].AsGodotArray()[i].AsGodotDictionary()["composition"].AsGodotArray().RemoveAt(k);
		rebuild();
	}

	private void _on_add_upgrade()
	{
		if (!_d.ContainsKey("upgrades"))
			_d["upgrades"] = new GArray();
		_d["upgrades"].AsGodotArray().Add(new GDict { { "text", "" }, { "cost", 1 }, { "per_model", false } });
		rebuild();
	}

	private void _on_remove_row(string key, int i)
	{
		_d[key].AsGodotArray().RemoveAt(i);
		rebuild();
	}

	private string _first_transport_of_nation()
	{
		foreach (Variant tv in _transports)
		{
			var t = tv.As<UnitData>();
			if (t.nation == _d["nation"].AsString())
				return t.id.ToString();
		}
		return _transports[0].As<UnitData>().id.ToString();
	}

	private List<string> _used_transports()
	{
		var outL = new List<string>();
		foreach (Variant o in A(_d, "options"))
			foreach (Variant item in o.AsGodotDictionary()["composition"].AsGodotArray())
			{
				string tid = S(item.AsGodotDictionary(), "unit_id");
				if (tid != "" && !outL.Contains(tid))
					outL.Add(tid);
			}
		return outL;
	}

	/// <summary>Adds `count` vehicles of transport `tid` to every size that has no row of it yet.</summary>
	public void _link_transport(string tid, int count)
	{
		UnitData t = DB.get_unit(new StringName(tid));
		foreach (Variant ov in _d["options"].AsGodotArray())
		{
			GDict o = ov.AsGodotDictionary();
			bool has = false;
			foreach (Variant item in o["composition"].AsGodotArray())
				if (S(item.AsGodotDictionary(), "unit_id") == tid)
					has = true;
			if (!has)
				o["composition"].AsGodotArray().Add(new GDict { { "count", count },
						{ "name", t != null ? TrimSuffix(t.display_name, " Transport") : tid }, { "unit_id", tid } });
		}
		rebuild();
	}

	// ------------------------------------------------------------------ checking and saving

	/// <summary>What stops the card from being saved ("" = nothing).</summary>
	public string problem()
	{
		string id = S(_d, "id");
		if (id == "")
			return "Type a card id.";
		if (id.Contains(' ') || id.Contains('"'))
			return "The card id cannot contain spaces or quotes.";
		if (edit_mode != (int)EditorMode.EDIT && DB.get_unit(new StringName(id)) != null)
			return Lang.Fill(Lang.T("Card id %s is already used by %s. Choose another id."), id, DB.get_unit(new StringName(id)).display_name);
		if (S(_d, "name") == "")
			return "Type a name.";
		if (!B(_d, "is_attachment") && _d["options"].AsGodotArray().Count == 0)
			return "Add at least one size (or tick 'Transport / attachment card').";
		foreach (Variant o in A(_d, "options"))
		{
			GArray comp = o.AsGodotDictionary()["composition"].AsGodotArray();
			if (comp.Count == 0)
				return "Every size needs at least one row of models.";
			foreach (Variant item in comp)
				if (S(item.AsGodotDictionary(), "name") == "")
					return "Every row of models needs a name.";
		}
		foreach (Variant w in _d["weapons"].AsGodotArray())
			if (S(w.AsGodotDictionary(), "name") == "")
				return "Every weapon needs a name.";
		if (_d["category"].AsString() == "armored")
			foreach (Variant v in A(_d, "armour_variants"))
				if (GdPath.Strip(S(v.AsGodotDictionary(), "name")) == "")
					return "Every other armour type needs the name of its model.";
		return "";
	}

	public void _check()
	{
		string p = problem();
		_status.Text = p;
		GetOkButton().Disabled = p != "";
	}

	/// <summary>Fills in what follows from the rest: model counts and labels of the sizes, the card's transport fields and
	/// the Passengers rule.</summary>
	public void finish()
	{
		foreach (Variant ov in A(_d, "options"))
		{
			GDict o = ov.AsGodotDictionary();
			int models = 0;
			int vehicles = 0;
			var parts = new List<string>();
			foreach (Variant iv in o["composition"].AsGodotArray())
			{
				GDict it = iv.AsGodotDictionary();
				if (S(it, "unit_id") != "")
					vehicles += I(it, "count", 1);
				else
					models += I(it, "count", 1);
				parts.Add($"{I(it, "count", 1)}x {S(it, "name")}");
			}
			o["models"] = Math.Max(models, 1);
			o["transport_models"] = vehicles;
			if (S(o, "label") == "")
				o["label"] = string.Join(" + ", parts);
		}
		List<string> used = _used_transports();
		if (used.Count == 0)
		{
			foreach (string k in new[] { "transport_id", "transport_name", "transport_ids" })
				_d.Remove(k);
		}
		else
		{
			UnitData t = DB.get_unit(new StringName(used[0]));
			_d["transport_id"] = used[0];
			_d["transport_name"] = t != null ? TrimSuffix(t.display_name, " Transport") : used[0];
			var ta = new GArray();
			foreach (string s in used)
				ta.Add(s);
			_d["transport_ids"] = ta;
		}
		var rules = new GArray();
		GArray old = A(_d, "special_rules");
		foreach (Variant r in old)
			if (!r.AsString().StartsWith("Passengers"))
				rules.Add(r);
		int pas = I(_d, "passengers");
		if (pas > 0)
			rules.Add(Lang.Fill(Lang.T("Passengers %d"), pas));
		else
			_d.Remove("passengers");
		_d["special_rules"] = rules;
		if (!B(_d, "is_attachment"))
			_d.Remove("is_attachment");
		GArray variants = DB.clean_armour_variants(_d.TryGetValue("armour_variants", out Variant av) ? av : new GArray());
		if (variants.Count == 0 || _d["category"].AsString() != "armored")
			_d.Remove("armour_variants");
		else
			_d["armour_variants"] = variants;
	}

	/// <summary>Saves the card (and the units linked to a transport card). Returns "" or the error text.</summary>
	public string save()
	{
		string p = problem();
		if (p != "")
			return p;
		finish();
		string err = DB.save_custom(_d);
		if (err != "")
			return err;
		string id = _d["id"].AsString();
		if (edit_mode == (int)EditorMode.COPY && CardImages.find_path(_original_id) != "" && CardImages.find_path(id) == "")
			CardImages.set_image(id, ProjectSettings.GlobalizePath(CardImages.find_path(_original_id)));
		foreach (Variant uv in _link_units)
		{
			string uid = uv.AsString();
			UnitData u = DB.get_unit(new StringName(uid));
			if (u == null)
				continue;
			UnitEditor other = make().setup(u, (int)EditorMode.EDIT, "");
			other._link_transport(id, 1);
			string e2 = other.save();
			other.Free();
			if (e2 != "")
				return Lang.Fill(Lang.T("%s saved, but linking %s failed: %s"), id, uid, e2);
		}
		EmitSignal(SignalName.saved, id);
		return "";
	}

	private void _on_save_pressed()
	{
		string err = save();
		if (err != "")
		{
			_status.Text = err;
			return;
		}
		Hide();
		QueueFree();
	}
}
