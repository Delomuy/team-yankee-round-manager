using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The formation screen of one army (Armies &gt; overview &gt; Edit formation), laid out like the FowList force diagram.
/// Also the formation preview of the Formations section (open_preview: a scratch army, "Edit formation" button).
/// Only one card per choice is shown in full (see _featured): the chosen card, else the last one picked, else the
/// first that can be taken; all OR alternatives and exclusive slots are folded to one-line CardStrips, also before
/// anything is chosen. Click a strip to take that card, double-click to read it.
///   top bar:  "Formation:" drop-down (the formations of the army's main army; changing it replaces the formation)
///   top:      the HQ and the compulsory slots, always in the formation
///   bottom:   the additional (optional) slots
/// Every slot is a column of cards; the cards of one slot are OR choices with a red OR between them. A chosen card has
/// a gold outline; cards that cannot be taken now are greyed out: the other cards of a slot whose card is chosen,
/// the cards of a slot that is exclusive with a filled slot, and cards exclusive (unit file) with a unit in the army.
/// Click a card to choose it; click a chosen card to set its size and upgrades (and, for an additional unit, to
/// remove it). Clicking a greyed OR alternative of the same slot swaps the choice.
/// Layout: scenes/formation_screen.tscn (create with make()); each slot is a scenes/slot_column.tscn with the cards
/// added here, with or_tag.tscn between OR choices, card_strip.tscn for folded cards and missing_card.tscn for ids the
/// unit data lacks.
/// </summary>
[GlobalClass]
public partial class FormationScreen : VBoxContainer
{
	[Signal] public delegate void back_requestedEventHandler();
	/// <summary>Preview mode (Formations section): "Edit formation" was pressed.</summary>
	[Signal] public delegate void edit_requestedEventHandler(string formation_id);

	private static readonly Vector2 CARD = new(165, 232);
	private static PackedScene SLOT_COLUMN => GD.Load<PackedScene>("res://scenes/slot_column.tscn");
	private static PackedScene OR_TAG => GD.Load<PackedScene>("res://scenes/or_tag.tscn");
	private static PackedScene MISSING_CARD => GD.Load<PackedScene>("res://scenes/missing_card.tscn");

	public Army _army;
	public bool _preview;
	public GDict _last_pick = new();          // "formation id|slot id" -> card id last picked there (see _featured)
	public GDict _last_slot = new();          // "formation id|slot ids of an exclusive group" -> slot last picked from
	public Button _back_btn;
	public Button _edit_btn;
	public Button _clear_btn;
	public Label _title;
	public OptionButton _form_opt;
	public GArray _form_ids = new();
	public Label _points;
	public Label _status;
	public Label _problems;
	public HFlowContainer _top_flow;
	public HFlowContainer _bottom_flow;

	/// <summary>A new one (scenes/formation_screen.tscn).</summary>
	public static FormationScreen make() =>
			GD.Load<PackedScene>("res://scenes/formation_screen.tscn").Instantiate<FormationScreen>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_back_btn = GetNode<Button>("%Back");
		_back_btn.Pressed += _on_back;
		_title = GetNode<Label>("%Title");
		_clear_btn = GetNode<Button>("%ClearChoices");
		_clear_btn.Pressed += () =>
		{
			FormationData f = _army?.main_formation();
			if (f != null)
			{
				_army.set_main_formation("");
				_army.set_main_formation(f.id);
				refresh();
			}
		};
		_edit_btn = GetNode<Button>("%EditFormation");
		_edit_btn.Pressed += () =>
		{
			FormationData f = _army?.main_formation();
			if (f != null)
				EmitSignal(SignalName.edit_requested, f.id);
		};
		_form_opt = GetNode<OptionButton>("%Formation");
		_form_opt.ItemSelected += i => _on_formation_chosen((int)i);
		_points = GetNode<Label>("%Points");
		_status = GetNode<Label>("%Status");
		_problems = GetNode<Label>("%Problems");
		_top_flow = GetNode<HFlowContainer>("%TopFlow");
		_bottom_flow = GetNode<HFlowContainer>("%BottomFlow");
	}

	/// <summary>Shows the formation of roster player `index`.</summary>
	public void open_player(int index) => open_army(ArmyManager.Instance.roster[index], false);

	/// <summary>Preview of a formation (Formations section): a scratch army of the formation's nation, so cards can be
	/// clicked to try out choices and see the points; nothing is kept. "Edit formation" asks to open the formation editor.</summary>
	public void open_preview(string formation_id)
	{
		FormationData f = FormationDB.get_formation(formation_id);
		if (f == null)
			return;
		var a = new Army();
		a.army_name = "Preview";
		a.nation = f.nation;
		a.use_formations = true;
		a.set_main_formation(formation_id);
		open_army(a, true);
	}

	/// <summary>Shows `army`'s formation. `preview` = a scratch army of the Formations section (see open_preview).</summary>
	public void open_army(Army army, bool preview)
	{
		_army = army;
		_preview = preview;
		_back_btn.Text = preview ? "< Back to the formations" : "< Back to armies";
		_edit_btn.Visible = preview;
		_clear_btn.Visible = preview;
		_army.use_formations = true;
		_status.Text = preview ? "Preview: click cards to try out choices and see the points. Nothing is saved." : "";
		_form_opt.Clear();
		_form_ids.Clear();
		foreach (Variant v in FormationDB.for_nation(_army.nation))
		{
			var f = v.As<FormationData>();
			UIUtil.add_formation_item(_form_opt, f);
			_form_ids.Add(f.id);
		}
		FormationData current = _army.main_formation();
		if (current == null && _form_ids.Count > 0)
		{
			_army.set_main_formation(_form_ids[0].ToString());
			current = _army.main_formation();
		}
		int at = current != null ? _form_ids.IndexOf(current.id) : -1;
		if (at >= 0)
			_form_opt.Select(at);
		if (current != null)                           // empty compulsory slots get their first card (also older armies)
			_army.autofill_formation(_army.main_formation_key());
		refresh();
	}

	public void refresh()
	{
		UIUtil.clear_children(_top_flow);
		UIUtil.clear_children(_bottom_flow);
		if (_army == null)
			return;
		FormationData f = _army.main_formation();
		string key = _army.main_formation_key();
		_title.Text = _preview ? Lang.Fill(Lang.T("%s  -  formation preview"), RulesDB.nation_label(_army.nation))
				: Lang.Fill(Lang.T("%s  -  formation"), _army.army_name);
		if (f == null)
		{
			_points.Text = "";
			_problems.Text = Lang.Fill(Lang.T("There are no formations for %s yet (Unit library > Formations)."), RulesDB.nation_label(_army.nation));
			return;
		}
		_points.Text = _preview ? Lang.Fill(Lang.T("Chosen: %d pts"), _army.formation_points(key))
				: Lang.Fill(Lang.T("Formation %d pts   Army %d pts"), _army.formation_points(key), _army.total_points());
		string[] problems = _army.formation_problems(key);
		_problems.Text = problems.Length == 0 ? "" : "Missing: " + string.Join("; ", problems);
		_problems.Visible = problems.Length > 0;
		_top_flow.AddChild(_slot_column(key, "hq", "Headquarters", new[] { f.hq }, true, "HQ"));
		foreach (Variant sv in f.slots)
		{
			GDict s = sv.AsGodotDictionary();
			bool compulsory = s["compulsory"].AsBool();
			Control col = _slot_column(key, s["id"].ToString(), s["group"].ToString(), s["units"].AsStringArray(), compulsory,
					compulsory ? "Compulsory" : "Optional");
			(compulsory ? _top_flow : _bottom_flow).AddChild(col);
		}
		if (_bottom_flow.GetChildCount() == 0)
			_bottom_flow.AddChild(UIUtil.note("This formation has no additional units."));
	}

	// ------------------------------------------------------------------ one slot = one column of OR choices

	private Control _slot_column(string key, string slot_id, string group, string[] choices, bool compulsory, string tag)
	{
		var column = SLOT_COLUMN.Instantiate<PaperPanel>();           // scenes/slot_column.tscn
		column.FrameColor = compulsory ? new Color(0.05f, 0.05f, 0.05f) : new Color(0.55f, 0.55f, 0.55f);
		var v = column.GetNode<VBoxContainer>("%Cards");
		column.GetNode<Label>("%Group").Text = group.ToUpperInvariant();
		column.GetNode<Label>("%Tag").Text = tag;
		ArmyEntry e = _army.slot_entry(key, slot_id);
		string featured = _featured(key, slot_id, choices, e);
		for (int i = 0; i < choices.Length; i++)
		{
			if (i > 0)
				v.AddChild(_or_tag());
			UnitData u = UnitDatabase.Instance.get_unit(new StringName(choices[i]));
			if (u == null)
			{
				v.AddChild(_missing_card(choices[i]));
				continue;
			}
			bool chosen = e != null && e.unit_id == u.id;
			string why = chosen ? "" : _grey_reason(key, slot_id, u, e);
			if (u.id.ToString() != featured)
			{
				// every card but the featured one is folded to one line (OR alternatives, exclusive slots ...);
				// a folded card that can be taken still takes it when clicked
				CardStrip strip = CardStrip.make().setup(u, CARD.X, why);
				strip.clicked += cu => _on_card_clicked(cu, key, slot_id, compulsory);
				strip.activated += cu => CardView.popup(cu, this);
				v.AddChild(strip);
				continue;
			}
			var tile = new CardTile();
			tile.setup(u, CARD);
			tile.set_selected(chosen);
			if (chosen)
			{
				UnitOption o = e.get_option();
				tile.set_footer(Lang.Fill(Lang.T("%s  -  %d pts"), o != null ? o.label : "?", e.get_points()),
						Lang.Fill(Lang.T("Chosen. Click to change the size and upgrades%s."), compulsory ? "" : " or to remove it"));
			}
			tile.clicked += cu => _on_card_clicked(cu, key, slot_id, compulsory);
			tile.activated += cu => CardView.popup(cu, this);
			v.AddChild(tile);
		}
		return column;
	}

	/// <summary>The one card of a slot shown in full ("" = none, the whole slot is folded):
	///   - the chosen card;
	///   - nothing when an exclusive partner slot is filled (the slot cannot be used);
	///   - in an "only one of" group with no slot filled, only one slot shows a card: the slot last picked from, else the
	///     group's first slot;
	///   - in that slot: the card last picked there if it can still be taken, else the first card that can be taken.</summary>
	private string _featured(string key, string slot_id, string[] choices, ArmyEntry e)
	{
		if (e != null)
			return e.unit_id.ToString();
		FormationData f = _army.formation_data(key);
		if (f != null && slot_id != "hq")
		{
			GArray group = _exclusive_group(f, slot_id);
			if (group.Count > 1)
			{
				foreach (Variant sid in group)
					if (_army.slot_entry(key, sid.ToString()) != null)
						return "";
				string lead = GdV.Str(_last_slot, $"{f.id}|{_join(",", group)}");
				if (!group.Contains(lead))
					lead = group[0].ToString();
				if (lead != slot_id)
					return "";
			}
		}
		string fid = f != null ? f.id : "";
		string last = GdV.Str(_last_pick, $"{fid}|{slot_id}");
		string first_free = "";
		foreach (string uid in choices)
		{
			UnitData u = UnitDatabase.Instance.get_unit(new StringName(uid));
			if (u == null || _grey_reason(key, slot_id, u, null) != "")
				continue;
			if (uid == last)
				return uid;
			if (first_free == "")
				first_free = uid;
		}
		return first_free;
	}

	private static string _join(string sep, GArray a)
	{
		var parts = new string[a.Count];
		for (int i = 0; i < a.Count; i++)
			parts[i] = a[i].ToString();
		return string.Join(sep, parts);
	}

	/// <summary>Every slot that is "only one of" with `slot_id` (and the slot itself), in the formation's slot order.</summary>
	private static GArray _exclusive_group(FormationData f, string slot_id)
	{
		var members = new GDict { { slot_id, true } };
		bool grew = true;
		while (grew)                              // partners of partners belong to the same choice too
		{
			grew = false;
			foreach (Variant sid in members.Keys)
			{
				foreach (string p in f.exclusive_partners(sid.ToString()))
				{
					if (!members.ContainsKey(p))
					{
						members[p] = true;
						grew = true;
					}
				}
			}
		}
		var output = new GArray();
		foreach (Variant s in f.slots)
		{
			string id = s.AsGodotDictionary()["id"].ToString();
			if (members.ContainsKey(id))
				output.Add(id);
		}
		return output;
	}

	/// <summary>Remembers the card picked in a slot (and the slot picked in its exclusive group), so that card stays the
	/// one shown in full when the slot is emptied again.</summary>
	private void _remember_pick(string key, string slot_id, UnitData u)
	{
		FormationData f = _army.formation_data(key);
		if (f == null || slot_id == "hq")
			return;
		_last_pick[$"{f.id}|{slot_id}"] = u.id.ToString();
		GArray group = _exclusive_group(f, slot_id);
		if (group.Count > 1)
			_last_slot[$"{f.id}|{_join(",", group)}"] = slot_id;
	}

	/// <summary>Why an unchosen card is greyed out ("" = it can be taken).</summary>
	public string _grey_reason(string key, string slot_id, UnitData u, ArmyEntry e)
	{
		if (e != null)
			return "another card of this slot is chosen (OR). Click to take this one instead.";
		if (slot_id != "hq")
		{
			string p = _army.slot_problem(key, slot_id, u.id);
			if (p != "")
				return p;
		}
		return _army.army_clash(u);
	}

	/// <summary>The red OR between two choices of a slot (scenes/or_tag.tscn).</summary>
	private static Control _or_tag() => OR_TAG.Instantiate<Control>();

	/// <summary>A card id named in the formation file that is not in the unit data (scenes/missing_card.tscn).</summary>
	private static Control _missing_card(string uid)
	{
		var p = MISSING_CARD.Instantiate<PanelContainer>();
		p.GetNode<Label>("%Text").Text = Lang.Fill(Lang.T("%s\n\nno card in the unit data yet"), uid);
		p.TooltipText = Lang.Fill(Lang.T("Card %s is named in the formation file but is not in data/*_units.json."), uid);
		return p;
	}

	// ------------------------------------------------------------------ clicks

	public void _on_card_clicked(UnitData u, string key, string slot_id, bool compulsory)
	{
		ArmyEntry e = _army.slot_entry(key, slot_id);
		if (e != null && e.unit_id == u.id)
		{
			_open_card(key, slot_id, u, e.option_index, e.upgrades, !compulsory);
			return;
		}
		if (e == null)                                  // an empty slot: anything blocking it?
		{
			string why = _grey_reason(key, slot_id, u, null);
			if (why != "")
			{
				_status.Text = why;
				return;
			}
		}
		else                                            // an OR alternative of a filled slot: swap, unless the new card clashes
		{
			string clash = _army.army_clash(u, e);
			if (clash != "")
			{
				_status.Text = clash;
				return;
			}
		}
		if (_army.set_slot(key, slot_id, u.id, 0) == null)
			_status.Text = _army.slot_problem(key, slot_id, u.id);
		else
		{
			_status.Text = Lang.Fill(Lang.T("%s added to the formation."), u.display_name);
			_remember_pick(key, slot_id, u);
		}
		refresh();
	}

	/// <summary>The card window for a chosen card: size and upgrades (one copy); additional units can also be removed here.</summary>
	private void _open_card(string key, string slot_id, UnitData u, int option_index, GDict upgrades, bool removable)
	{
		UnitEditDialog dlg = UnitEditDialog.make().setup(u, option_index, upgrades, 1, false);
		dlg.set_max_copies(1);
		dlg.OkButtonText = "Apply";
		if (removable)
		{
			dlg.AddButton("Remove from formation", true, "remove");
			dlg.CustomAction += action => _on_card_action(action, dlg, key, slot_id, u);
		}
		AddChild(dlg);
		dlg.applied += (oi, ups, count) => _on_card_applied(oi, ups, count, key, slot_id, u);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
	}

	public void _on_card_applied(int option_index, GDict upgrades, int _count, string key, string slot_id, UnitData u)
	{
		_army.set_slot(key, slot_id, u.id, option_index, upgrades);
		_status.Text = Lang.Fill(Lang.T("%s changed."), u.display_name);
		refresh();
	}

	public void _on_card_action(StringName action, UnitEditDialog dlg, string key, string slot_id, UnitData u)
	{
		if (action == "remove")
		{
			_army.clear_slot(key, slot_id);
			_status.Text = Lang.Fill(Lang.T("%s removed from the formation."), u.display_name);
			dlg.Hide();
			dlg.QueueFree();
			refresh();
		}
	}

	public void _on_formation_chosen(int idx)
	{
		if (_army == null || idx < 0 || idx >= _form_ids.Count)
			return;
		string fid = _form_ids[idx].ToString();
		FormationData old = _army.main_formation();
		if (old != null && old.id == fid)
			return;
		_army.set_main_formation(fid);
		_status.Text = Lang.Fill(Lang.T("Formation changed to %s (the units of the old formation were removed)."), _form_opt.GetItemText(idx));
		refresh();
	}

	private void _on_back() => EmitSignal(SignalName.back_requested);
}
