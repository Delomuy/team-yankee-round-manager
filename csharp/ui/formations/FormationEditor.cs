using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The formation editor (Unit library &gt; Formations &gt; Edit formation / + New formation): create, change and delete
/// the formations every army can use (FormationDB).
///   top bar:  nation, formation drop-down ("Division - Name"), New, Duplicate, Delete
///   left:     the card selector (the same card grid as the Cards tab, every card of every nation; HQ cards are
///             shown even when Settings &gt; Hide HQ units is on)
///   right:    the formation: name, division, the HQ box, the slots (one column each), the exclusive groups
/// Drag a card from the selector onto the HQ box or onto a slot to add it; a slot with several cards is an OR choice.
/// A single click on a card in the selector selects it; "+ Selected card" on a slot adds that card without dragging.
/// Every change is saved at once to the nation's formation file (FormationDB.save_nation).
/// Layout: scenes/formation_editor.tscn (make()); the right pane's content is built here.
/// </summary>
[GlobalClass]
public partial class FormationEditor : VBoxContainer
{
	[Signal] public delegate void formations_changedEventHandler();
	/// <summary>"&lt; Back" was pressed (the owner shows the page it came from).</summary>
	[Signal] public delegate void back_requestedEventHandler();

	private static readonly Vector2 SLOT_CARD = new(150, 211);
	private static readonly string[] GROUPS = { "Headquarters", "Infantry", "Armour", "Tanks", "Artillery", "Anti-aircraft",
			"Anti-tank", "Recon", "Support", "Red Banner", "Aircraft" };

	public GArray _nations = new();             // nation names, same order as _nation_opt
	public OptionButton _nation_opt;
	public OptionButton _form_opt;
	public GArray _form_ids = new();
	public Label _status;
	public CardBrowser _browser;
	public VBoxContainer _body;                 // the right pane's content, rebuilt by refresh()
	public FormationData _f;                    // the formation being edited (the copy stored in FormationDB)
	public Timer _save_timer;
	public LineEdit _name_edit;
	public LineEdit _div_edit;
	public Label _problems;
	public Button _back_btn;

	/// <summary>A new one (scenes/formation_editor.tscn).</summary>
	public static FormationEditor make() =>
			GD.Load<PackedScene>("res://scenes/formation_editor.tscn").Instantiate<FormationEditor>();

	/// <summary>The layout is the scene; the formation pane is moved into the card selector, beside its cards.</summary>
	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_back_btn = GetNode<Button>("%Back");
		_nation_opt = GetNode<OptionButton>("%Nation");
		_form_opt = GetNode<OptionButton>("%Formation");
		_status = GetNode<Label>("%Status");
		_browser = GetNode<CardBrowser>("%Browser");
		_body = GetNode<VBoxContainer>("%Body");
		_save_timer = GetNode<Timer>("%SaveTimer");
		_back_btn.Pressed += () =>
		{
			_flush();
			EmitSignal(SignalName.back_requested);
		};
		_nation_opt.ItemSelected += i => _on_nation_chosen((int)i);
		_form_opt.ItemSelected += i => _on_formation_chosen((int)i);
		GetNode<Button>("%New").Pressed += _on_new;
		GetNode<Button>("%Duplicate").Pressed += _on_duplicate;
		GetNode<Button>("%Delete").Pressed += _on_delete;
		_browser.drag_cards = true;
		_browser.obey_hide_hq = false;                     // HQ cards are always shown here: every formation needs one
		var pane = GetNode<PanelContainer>("%Pane");
		pane.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(0.30f, 0.235f, 0.153f), AppTheme.CLEAR, 0, 8, 6, 6));
		RemoveChild(pane);
		pane.Owner = null;
		_browser.AddChild(pane);
		_save_timer.Timeout += _save;
	}

	public override void _Ready()
	{
		_fill_nations("Soviet");
		if (_nations.Count > 0)
		{
			_fill_formations("");
			_browser.CallDeferred(CardBrowser.MethodName.set_nation, nation());
		}
		VisibilityChanged += () =>
		{
			if (IsVisibleInTree())
				reload();
		};
	}

	/// <summary>The nation drop-down, with `select` picked (new nations may have been added since).</summary>
	private void _fill_nations(string select)
	{
		_nations = new GArray(UnitDatabase.Instance.get_nations());
		_nation_opt.Clear();
		foreach (Variant n in _nations)
			UIUtil.add_nation_item(_nation_opt, n.ToString(), "");
		int at = Mathf.Max(0, _nations.IndexOf(select));
		if (_nations.Count > 0)
			_nation_opt.Select(at);
	}

	/// <summary>Reads the lists again (the other formation editor, or the Formations pages, may have changed formations).</summary>
	public void reload()
	{
		string keep_nation = nation();
		string keep_id = _f != null ? _f.id : "";
		_fill_nations(keep_nation);
		_fill_formations(keep_id);
	}

	/// <summary>Shows the editor on `nation`, with formation `formation_id` open ("" = the first one of the nation).</summary>
	public void open_for(string p_nation, string formation_id)
	{
		_flush();
		_fill_nations(p_nation);
		_fill_formations(formation_id);
		_browser.set_nation(nation());
	}

	/// <summary>Shows the editor on `nation` and makes a new formation there.</summary>
	public void start_new(string p_nation)
	{
		open_for(p_nation, "");
		_on_new();
	}

	/// <summary>The text of the back button ("&lt; Back", "&lt; Cards" ...).</summary>
	public void set_back_text(string text) => _back_btn.Text = text;

	/// <summary>The nation picked in the top bar ("" when there is none).</summary>
	public string nation()
	{
		int i = _nation_opt.Selected;
		return i >= 0 && i < _nations.Count ? _nations[i].ToString() : "";
	}

	/// <summary>The formation being edited (null = none).</summary>
	public FormationData current() => _f;

	/// <summary>Fills the formation drop-down of the nation and opens `select_id` (or the first formation).</summary>
	private void _fill_formations(string select_id)
	{
		_form_opt.Clear();
		_form_ids.Clear();
		List<FormationData> list = FormationDB.for_nation(nation()).Select(x => x.As<FormationData>()).ToList();
		GdSort.SortCustom(list, (a, b) => GdMath.NaturalNoCaseCompare(a.full_name(), b.full_name()) < 0);
		foreach (FormationData f in list)
		{
			UIUtil.add_formation_item(_form_opt, f);
			_form_ids.Add(f.id);
		}
		int at = _form_ids.IndexOf(select_id);
		if (at < 0 && _form_ids.Count > 0)
			at = 0;
		if (at >= 0)
		{
			_form_opt.Select(at);
			open_formation(_form_ids[at].ToString());
		}
		else
		{
			_f = null;
			refresh();
		}
	}

	/// <summary>Opens a formation for editing.</summary>
	public void open_formation(string id)
	{
		_flush();
		_f = FormationDB.get_formation(id);
		int at = _form_ids.IndexOf(id);
		if (at >= 0 && _form_opt.Selected != at)
			_form_opt.Select(at);
		refresh();
	}

	// ------------------------------------------------------------------ the right pane

	public void refresh()
	{
		UIUtil.clear_children(_body);
		_name_edit = null;
		_div_edit = null;
		if (_f == null)
		{
			_body.AddChild(UIUtil.bold_label(Lang.Fill(Lang.T("No formations for %s yet."), RulesDB.nation_label(nation())), 18, UIUtil.INK, HorizontalAlignment.Center));
			_body.AddChild(UIUtil.note("Press New in the top bar to make one."));
			return;
		}

		var grid = new GridContainer();
		grid.Columns = 2;
		grid.AddThemeConstantOverride("h_separation", 8);
		grid.AddChild(UIUtil.label("Name:", UIUtil.INK));
		_name_edit = new LineEdit();
		_name_edit.Text = _f.name;
		_name_edit.PlaceholderText = "BTR-60 Motor Rifle Battalion";
		_name_edit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_name_edit.TextChanged += _on_name_changed;
		grid.AddChild(_name_edit);
		grid.AddChild(UIUtil.label("Division:", UIUtil.INK));
		HBoxContainer div_row = UIUtil.hbox(4);
		_div_edit = new LineEdit();
		_div_edit.Text = _f.division;
		_div_edit.PlaceholderText = "228th Guards";
		_div_edit.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_div_edit.TextChanged += _on_division_changed;
		div_row.AddChild(_div_edit);
		var pick = new MenuButton();
		pick.Text = "Pick...";
		pick.TooltipText = "Divisions already used by this nation's formations";
		pick.Flat = false;
		foreach (string d in FormationDB.divisions(nation()))
			pick.GetPopup().AddItem(d);
		pick.Disabled = pick.GetPopup().ItemCount == 0;
		pick.GetPopup().IndexPressed += idx => _on_division_picked((int)idx, pick);
		div_row.AddChild(pick);
		grid.AddChild(div_row);
		_body.AddChild(grid);
		_body.AddChild(UIUtil.note(Lang.Fill(Lang.T("Id: %s   (used inside saved armies; it does not change when the name changes)"), _f.id)));
		_problems = UIUtil.label("", UIUtil.BAD);
		_problems.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_body.AddChild(_problems);
		_update_problems();

		// ---- HQ
		_body.AddChild(UIUtil.bold_label("HEADQUARTERS", 18, AppTheme.BROWN, HorizontalAlignment.Left));
		_body.AddChild(_hq_box());

		// ---- slots
		HBoxContainer head = UIUtil.hbox(8);
		Label sl = UIUtil.bold_label("SLOTS", 18, AppTheme.BROWN, HorizontalAlignment.Left);
		sl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		head.AddChild(sl);
		head.AddChild(CardActions.button("+ Add slot", _on_add_slot));
		_body.AddChild(head);
		_body.AddChild(UIUtil.note("One slot holds ONE unit. Several cards in a slot are the OR choices. A unit that may be taken "
				+ "three times needs three slots. Black frame = compulsory, grey = optional (additional units)."));
		var flow = new HFlowContainer();
		flow.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		flow.AddThemeConstantOverride("h_separation", 10);
		flow.AddThemeConstantOverride("v_separation", 10);
		for (int i = 0; i < _f.slots.Count; i++)
			flow.AddChild(_slot_box(i));
		if (_f.slots.Count == 0)
			flow.AddChild(UIUtil.note("No slots yet. Press + Add slot."));
		_body.AddChild(flow);

		// ---- exclusive groups
		HBoxContainer ehead = UIUtil.hbox(8);
		Label el = UIUtil.bold_label("ONLY ONE OF (exclusive slots)", 18, AppTheme.BROWN, HorizontalAlignment.Left);
		el.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		ehead.AddChild(el);
		Button add_ex = CardActions.button("+ Add group", _on_add_exclusive);
		add_ex.Disabled = _f.slots.Count < 2;
		ehead.AddChild(add_ex);
		_body.AddChild(ehead);
		_body.AddChild(UIUtil.note("Tick the slots of which only one may be filled (e.g. Recon OR Anti-tank). A group needs at least two slots."));
		for (int gi = 0; gi < _f.exclusive.Count; gi++)
			_body.AddChild(_exclusive_row(gi));
	}

	private void _update_problems()
	{
		if (_problems == null || _f == null)
			return;
		string[] p = _f.problems();
		_problems.Text = p.Length == 0 ? "" : "To check: " + string.Join("; ", p);
		_problems.Visible = p.Length > 0;
	}

	/// <summary>The HQ box: one card, dropped from the selector.</summary>
	private Control _hq_box()
	{
		var zone = new DropZone();
		zone.accepts = "catalog";
		zone.dropped += _on_hq_dropped;
		zone.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(1, 1, 1, 0.35f), new Color(0.05f, 0.05f, 0.05f), 2, 10, 8, 6));
		zone.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
		VBoxContainer v = UIUtil.vbox(4);
		v.MouseFilter = MouseFilterEnum.Pass;
		if (_f.hq == "")
		{
			Label l = UIUtil.label("Drop the HQ card here", UIUtil.MUTED);
			l.CustomMinimumSize = new Vector2(SLOT_CARD.X, 60);
			l.HorizontalAlignment = HorizontalAlignment.Center;
			l.VerticalAlignment = VerticalAlignment.Center;
			l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			v.AddChild(l);
		}
		else
		{
			v.AddChild(_card(_f.hq));
			v.AddChild(CardActions.button("Remove", _on_hq_cleared));
		}
		Button b = CardActions.button("+ Selected card", _on_hq_selected);
		b.TooltipText = "Make the card selected on the left the HQ";
		v.AddChild(b);
		zone.AddChild(v);
		return zone;
	}

	/// <summary>One slot: group name, compulsory tick, move / delete buttons, its cards (OR) and the drop area.</summary>
	private Control _slot_box(int i)
	{
		GDict s = _f.slots[i].AsGodotDictionary();
		bool compulsory = s["compulsory"].AsBool();
		var zone = new DropZone();
		zone.accepts = "catalog";
		zone.dropped += payload => _on_slot_dropped(payload, i);
		Color border = compulsory ? new Color(0.05f, 0.05f, 0.05f) : new Color(0.55f, 0.55f, 0.55f);
		zone.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(1, 1, 1, 0.35f), border, 2, 10, 8, 6));
		VBoxContainer v = UIUtil.vbox(4);
		v.MouseFilter = MouseFilterEnum.Pass;
		v.CustomMinimumSize = new Vector2(SLOT_CARD.X, 0);

		HBoxContainer bar = UIUtil.hbox(2);
		bar.AddChild(UIUtil.bold_label($"{i + 1}.", 14, UIUtil.INK, HorizontalAlignment.Center));
		Button left = CardActions.button("<", () => _on_move_slot(i, -1));
		left.TooltipText = "Move this slot left";
		left.Disabled = i == 0;
		bar.AddChild(left);
		Button right = CardActions.button(">", () => _on_move_slot(i, 1));
		right.TooltipText = "Move this slot right";
		right.Disabled = i == _f.slots.Count - 1;
		bar.AddChild(right);
		var gap = new Control();
		gap.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		bar.AddChild(gap);
		Button del = CardActions.button("X", () => _on_delete_slot(i));
		del.TooltipText = "Delete this slot";
		bar.AddChild(del);
		v.AddChild(bar);

		HBoxContainer group_row = UIUtil.hbox(2);
		var group = new LineEdit();
		group.Text = s["group"].ToString();
		group.PlaceholderText = "Group (Infantry ...)";
		group.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		group.TextChanged += text => _on_group_changed(text, i);
		group_row.AddChild(group);
		var gpick = new MenuButton();
		gpick.Text = "v";
		gpick.Flat = false;
		gpick.TooltipText = "Common group names";
		foreach (string g in GROUPS)
			gpick.GetPopup().AddItem(g);
		gpick.GetPopup().IndexPressed += idx => _on_group_picked((int)idx, i);
		group_row.AddChild(gpick);
		v.AddChild(group_row);
		CheckBox comp = UIUtil.check("Compulsory", compulsory);
		comp.Toggled += on => _on_compulsory_toggled(on, i);
		v.AddChild(comp);

		string[] units = s["units"].AsStringArray();
		for (int k = 0; k < units.Length; k++)
		{
			if (k > 0)
				v.AddChild(_or_tag());
			v.AddChild(_card(units[k]));
			int kk = k;
			Button rm = CardActions.button("Remove", () => _on_remove_card(i, kk));
			rm.TooltipText = Lang.Fill(Lang.T("Take %s out of this slot"), units[k]);
			v.AddChild(rm);
		}
		Label hint = UIUtil.label(units.Length == 0 ? "Drop a card here" : "Drop another card here for OR", UIUtil.MUTED);
		hint.HorizontalAlignment = HorizontalAlignment.Center;
		hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		hint.CustomMinimumSize = new Vector2(SLOT_CARD.X, 40);
		v.AddChild(hint);
		Button add = CardActions.button("+ Selected card", () => _on_slot_selected(i));
		add.TooltipText = "Add the card selected on the left to this slot";
		v.AddChild(add);
		zone.AddChild(v);
		return zone;
	}

	/// <summary>A card of the formation (small), or a grey box when the id is not in the unit data.</summary>
	private Control _card(string uid)
	{
		UnitData u = UnitDatabase.Instance.get_unit(new StringName(uid));
		if (u == null)
		{
			var p = new PanelContainer();
			p.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(0.85f, 0.84f, 0.80f), new Color(0.6f, 0.6f, 0.6f), 2, 9, 8, 8));
			p.CustomMinimumSize = SLOT_CARD;
			Label l = UIUtil.label(Lang.Fill(Lang.T("%s\n\nno card in the unit data"), uid), UIUtil.MUTED);
			l.HorizontalAlignment = HorizontalAlignment.Center;
			l.VerticalAlignment = VerticalAlignment.Center;
			l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			p.AddChild(l);
			return p;
		}
		var tile = new CardTile();
		tile.setup(u, SLOT_CARD);
		tile.MouseFilter = MouseFilterEnum.Pass;
		tile.activated += _browser.open_card;
		return tile;
	}

	private static Control _or_tag()
	{
		var p = new PanelContainer();
		p.AddThemeStyleboxOverride("panel", AppTheme.box(AppTheme.RED, Colors.White, 2, 6, 6, 1));
		p.CustomMinimumSize = new Vector2(70, 0);
		p.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		p.MouseFilter = MouseFilterEnum.Pass;
		p.AddChild(UIUtil.bold_label("OR", 13, Colors.White, HorizontalAlignment.Center));
		return p;
	}

	/// <summary>One exclusive group: a tick box per slot and a delete button.</summary>
	private Control _exclusive_row(int gi)
	{
		string[] g = _f.exclusive[gi].AsStringArray();
		var row = new HFlowContainer();
		row.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		row.AddChild(UIUtil.bold_label(Lang.Fill(Lang.T("Group %d:"), gi + 1), 14, UIUtil.INK, HorizontalAlignment.Center));
		for (int i = 0; i < _f.slots.Count; i++)
		{
			string sid = _f.slots[i].AsGodotDictionary()["id"].ToString();
			CheckBox c = UIUtil.check(_slot_label(i), g.Contains(sid));
			c.Toggled += on => _on_exclusive_toggled(on, gi, sid);
			row.AddChild(c);
		}
		row.AddChild(CardActions.button("Delete group", () => _on_delete_exclusive(gi)));
		if (g.Length < 2)
			row.AddChild(UIUtil.label("tick at least two", UIUtil.WARN));
		return UIUtil.paper_frame(row, AppTheme.EDGE, 6, 8, 4, 1, Colors.White, new Color(0, 0, 0, 0));
	}

	/// <summary>"3. Red Banner (TS111 / TS110)" - how a slot is named in the exclusive groups.</summary>
	private string _slot_label(int i)
	{
		GDict s = _f.slots[i].AsGodotDictionary();
		string group = s["group"].ToString() != "" ? s["group"].ToString() : "slot";
		var names = new List<string>();
		foreach (string uid in s["units"].AsStringArray())
		{
			UnitData u = UnitDatabase.Instance.get_unit(new StringName(uid));
			names.Add(u != null ? u.display_name : uid);
		}
		string cards = names.Count == 0 ? "" : $" ({string.Join(" / ", names)})";
		if (cards.Length > 50)
			cards = cards.Substring(0, 47) + "...)";
		return $"{i + 1}. {group}{cards}";
	}

	// ------------------------------------------------------------------ saving

	/// <summary>Saves at once (structure changes) and tells the other screens.</summary>
	public void _save()
	{
		_save_timer.Stop();
		if (_f == null)
			return;
		FormationDB.put(_f);
		string err = FormationDB.save_nation(_f.nation);
		_status.Text = err != "" ? err : Lang.Fill(Lang.T("Saved to %s"), FormationDB.save_path(_f.nation));
		UIUtil.set_color(_status, err != "" ? UIUtil.BAD : UIUtil.MUTED);
		int at = _form_ids.IndexOf(_f.id);          // the HQ or a compulsory slot may have changed: new pictures
		if (at >= 0)
			_form_opt.SetItemIcon(at, ModelIcons.formation_strip(_f, 18, true, UIUtil.FORMATION_ITEM_ICON_W));
		EmitSignal(SignalName.formations_changed);
	}

	/// <summary>Saves a pending typed change before switching formation or nation.</summary>
	public void _flush()
	{
		if (!_save_timer.IsStopped())
			_save();
	}

	/// <summary>A structure change: save, redraw.</summary>
	private void _changed()
	{
		_save();
		refresh();
	}

	/// <summary>Text typed in a field: save a moment later, keep the focus where it is.</summary>
	private void _typed()
	{
		_save_timer.Start();
		_update_problems();
	}

	private void _relabel_current()
	{
		int at = _form_ids.IndexOf(_f.id);
		if (at >= 0)
			_form_opt.SetItemText(at, _f.full_name());
	}

	// ------------------------------------------------------------------ top bar

	public void _on_nation_chosen(int _idx)
	{
		_flush();
		_fill_formations("");
		_browser.set_nation(nation());
	}

	public void _on_formation_chosen(int idx)
	{
		if (idx >= 0 && idx < _form_ids.Count)
			open_formation(_form_ids[idx].ToString());
	}

	/// <summary>A new, empty formation of the nation in the top bar (the division of the formation being edited is kept).</summary>
	public void _on_new()
	{
		_flush();
		if (nation() == "")
			return;
		var f = new FormationData();
		f.nation = nation();
		f.name = "New formation";
		f.division = _f != null ? _f.division : "";
		f.id = FormationDB.new_id(f.nation, "formation");
		f.slots.Add(new GDict { { "id", "slot_1" }, { "group", "" }, { "compulsory", true }, { "units", new string[0] } });
		FormationDB.put(f);
		_f = f;
		_save();
		_fill_formations(f.id);
		_status.Text = "New formation made. Type its name and division, then drop the HQ and the slot cards.";
		if (_name_edit != null)
		{
			_name_edit.CallDeferred(Control.MethodName.GrabFocus);
			_name_edit.CallDeferred(LineEdit.MethodName.SelectAll);
		}
	}

	public void _on_duplicate()
	{
		_flush();
		if (_f == null)
			return;
		FormationData f = _f.duplicate_formation();
		f.name = _f.name + Lang.T(" (copy)");
		f.id = FormationDB.new_id(f.nation, f.name);
		FormationDB.put(f);
		_f = f;
		_save();
		_fill_formations(f.id);
		_status.Text = Lang.Fill(Lang.T("Copy made: %s"), f.full_name());
	}

	public void _on_delete()
	{
		if (_f == null)
			return;
		var dlg = new ConfirmationDialog();
		dlg.Title = "Delete formation";
		dlg.DialogText = Lang.Fill(Lang.T("Delete the formation \"%s\"?\nArmies that use it lose their formation."), _f.full_name());
		dlg.OkButtonText = "Delete";
		dlg.Confirmed += _delete_current;
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		AddChild(dlg);
		dlg.PopupCentered();
	}

	public void _delete_current()
	{
		if (_f == null)
			return;
		_save_timer.Stop();
		string gone = _f.full_name();
		string nat = _f.nation;
		FormationDB.remove(_f.id);
		_f = null;
		string err = FormationDB.save_nation(nat);
		EmitSignal(SignalName.formations_changed);
		_fill_formations("");
		_status.Text = err != "" ? err : Lang.Fill(Lang.T("Deleted: %s"), gone);
	}

	// ------------------------------------------------------------------ fields

	public void _on_name_changed(string text)
	{
		_f.name = GdPath.Strip(text);
		_relabel_current();
		_typed();
	}

	public void _on_division_changed(string text)
	{
		_f.division = GdPath.Strip(text);
		_relabel_current();
		_typed();
	}

	public void _on_division_picked(int idx, MenuButton pick)
	{
		_f.division = pick.GetPopup().GetItemText(idx);
		_relabel_current();
		_changed();
	}

	public void _on_group_changed(string text, int i)
	{
		_f.slots[i].AsGodotDictionary()["group"] = GdPath.Strip(text);
		_typed();
	}

	public void _on_group_picked(int idx, int i)
	{
		_f.slots[i].AsGodotDictionary()["group"] = GROUPS[idx];
		_changed();
	}

	public void _on_compulsory_toggled(bool on, int i)
	{
		_f.slots[i].AsGodotDictionary()["compulsory"] = on;
		_changed();
	}

	// ------------------------------------------------------------------ HQ and slots

	public void _on_hq_dropped(GDict payload) => set_hq(GdV.Str(payload, "unit_id"));

	public void _on_hq_selected()
	{
		if (_browser.selected == null)
		{
			_status.Text = "Click a card on the left first.";
			return;
		}
		set_hq(_browser.selected.id.ToString());
	}

	public void _on_hq_cleared()
	{
		_f.hq = "";
		_changed();
	}

	/// <summary>Makes `uid` the HQ card.</summary>
	public void set_hq(string uid)
	{
		if (_f == null || uid == "")
			return;
		_f.hq = uid;
		_changed();
		_status.Text = Lang.Fill(Lang.T("HQ set to %s."), _card_name(uid));
	}

	public void _on_add_slot()
	{
		string group = _f.slots.Count > 0 ? _f.slots[_f.slots.Count - 1].AsGodotDictionary()["group"].ToString() : "";
		_f.slots.Add(new GDict { { "id", _f.new_slot_id() }, { "group", group }, { "compulsory", false }, { "units", new string[0] } });
		_changed();
	}

	public void _on_delete_slot(int i)
	{
		_f.remove_slot(_f.slots[i].AsGodotDictionary()["id"].ToString());
		_changed();
	}

	public void _on_move_slot(int i, int delta)
	{
		int j = i + delta;
		if (j < 0 || j >= _f.slots.Count)
			return;
		Variant s = _f.slots[i];
		_f.slots[i] = _f.slots[j];
		_f.slots[j] = s;
		_changed();
	}

	public void _on_slot_dropped(GDict payload, int i) => add_to_slot(i, GdV.Str(payload, "unit_id"));

	public void _on_slot_selected(int i)
	{
		if (_browser.selected == null)
		{
			_status.Text = "Click a card on the left first.";
			return;
		}
		add_to_slot(i, _browser.selected.id.ToString());
	}

	/// <summary>Adds card `uid` to slot `i` as one more OR choice.</summary>
	public void add_to_slot(int i, string uid)
	{
		if (_f == null || uid == "" || i < 0 || i >= _f.slots.Count)
			return;
		GDict slot = _f.slots[i].AsGodotDictionary();
		var units = new List<string>(slot["units"].AsStringArray());
		if (units.Contains(uid))
		{
			_status.Text = Lang.Fill(Lang.T("%s is already in this slot."), _card_name(uid));
			return;
		}
		units.Add(uid);
		slot["units"] = units.ToArray();
		_changed();
		_status.Text = Lang.Fill(Lang.T("%s added to slot %d."), _card_name(uid), i + 1);
	}

	public void _on_remove_card(int i, int k)
	{
		GDict slot = _f.slots[i].AsGodotDictionary();
		var units = new List<string>(slot["units"].AsStringArray());
		units.RemoveAt(k);
		slot["units"] = units.ToArray();
		_changed();
	}

	private static string _card_name(string uid)
	{
		UnitData u = UnitDatabase.Instance.get_unit(new StringName(uid));
		return u != null ? u.display_name : uid;
	}

	// ------------------------------------------------------------------ exclusive groups

	public void _on_add_exclusive()
	{
		_f.exclusive.Add(new string[0]);
		refresh();          // not saved until it has two slots (a group of fewer is dropped when the file is read)
	}

	public void _on_delete_exclusive(int gi)
	{
		_f.exclusive.RemoveAt(gi);
		_changed();
	}

	public void _on_exclusive_toggled(bool on, int gi, string sid)
	{
		var g = new List<string>(_f.exclusive[gi].AsStringArray());
		if (on && !g.Contains(sid))
			g.Add(sid);
		else if (!on && g.Contains(sid))
			g.RemoveAt(g.IndexOf(sid));
		_f.exclusive[gi] = g.ToArray();
		_changed();
	}
}
