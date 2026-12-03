using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// One player's army list. On the left the card selector (the same card grid as the Cards tab), on the right the army
/// as small cards. Drag a card from the selector onto the list to add one copy (the whole card follows the mouse) and
/// drag a card from the list back onto the selector to take one copy out. Double-click a card (in the selector or in
/// the list) to open the full card, where the size, the upgrades and the number of copies are chosen. The same unit
/// bought several times is one card with "xN" in a black circle.
/// "Remove selected" is a mode: click cards to mark copies (red circle top left), then press Accept.
/// The list holds the support units (outside the formation; the formation is edited on the FormationScreen). They obey
/// Army.support_problem (Settings &gt; Limit unit quantities, exclusive units, formation-only and HQ cards); the cards the
/// army cannot take are greyed out in the selector. Layout: scenes/army_editor.tscn (make()).
/// </summary>
[GlobalClass]
public partial class ArmyEditor : VBoxContainer
{
	[Signal] public delegate void back_requestedEventHandler();
	[Signal] public delegate void changedEventHandler();

	private static readonly Vector2 SMALL_TILE = new(165, 232);

	public Army _army;
	public DropZone _pane;
	public CardBrowser _browser;
	public Label _title;
	public LineEdit _name_edit;
	public SpinBox _limit;
	public Label _totals;
	public Label _status;
	public HFlowContainer _list;
	public Label _empty_hint;
	public Button _accept_btn;
	public Button _remove_btn;
	public Label _mode_hint;
	public bool _removing;
	public GDict _remove_counts = new();      // card key (ArmyEntry.make_key) -> copies marked for removal
	public GDict _groups_by_key = new();      // card key -> {"unit_id", "option_index", "upgrades", "key", "count"}
	public GDict _tiles = new();              // card key -> CardTile
	public Label _problems;

	/// <summary>A new editor (scenes/army_editor.tscn).</summary>
	public static ArmyEditor make() => GD.Load<PackedScene>("res://scenes/army_editor.tscn").Instantiate<ArmyEditor>();

	/// <summary>The layout is the scene; the army list (a drop zone) is moved into the card selector, beside its cards.</summary>
	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_title = GetNode<Label>("%Title");
		_name_edit = GetNode<LineEdit>("%NameEdit");
		_limit = GetNode<SpinBox>("%Limit");
		_status = GetNode<Label>("%Status");
		_browser = GetNode<CardBrowser>("%Browser");
		_pane = GetNode<DropZone>("%ArmyPane");
		_totals = GetNode<Label>("%Totals");
		_problems = GetNode<Label>("%Problems");
		_empty_hint = GetNode<Label>("%EmptyHint");
		_list = GetNode<HFlowContainer>("%List");
		_mode_hint = GetNode<Label>("%ModeHint");
		_accept_btn = GetNode<Button>("%Accept");
		_remove_btn = GetNode<Button>("%Remove");
		GetNode<Button>("%Back").Pressed += _on_back;
		_name_edit.TextChanged += _on_name_changed;
		_limit.ValueChanged += _on_limit_changed;
		_accept_btn.Pressed += _on_accept;
		_remove_btn.Toggled += _on_remove_toggled;
		GetNode<Button>("%Clear").Pressed += _on_clear;
		_browser.drag_cards = true;
		_browser.open_on_activate = false;                 // double-click opens the army editor's own window (no picture buttons)
		_browser.unit_activated += _on_catalog_activated;
		_browser.army_card_returned += _on_army_card_returned;
		_pane.accepts = "catalog";
		_pane.dropped += _on_catalog_dropped;
		_pane.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(0.30f, 0.235f, 0.153f), AppTheme.CLEAR, 0, 8, 6, 6));
		RemoveChild(_pane);
		_pane.Owner = null;
		_browser.AddChild(_pane);
	}

	/// <summary>Shows the army of roster player `index` (the card selector starts on that player's main army).</summary>
	public void open_player(int index)
	{
		_army = ArmyManager.Instance.roster[index];
		_leave_remove_mode();
		_name_edit.Text = _army.army_name;
		_limit.SetValueNoSignal(_army.points_limit);
		_status.Text = "";
		_browser.set_nation(_army.nation);
		Color frame = _army.nation != "" ? UnitSheet.color_for(_army.nation) : AppTheme.BROWN;
		_pane.AddThemeStyleboxOverride("panel", AppTheme.box(frame, AppTheme.CLEAR, 0, 8, 6, 6));
		_refresh();
	}

	// ------------------------------------------------------------------ the list

	public void _refresh()
	{
		UIUtil.clear_children(_list);
		_tiles.Clear();
		_groups_by_key.Clear();
		GArray groups = _army.groups();
		_empty_hint.Visible = groups.Count == 0;
		foreach (Variant item in groups)
		{
			CardTile tile = _make_tile(item.AsGodotDictionary());
			if (tile != null)
				_list.AddChild(tile);
		}
		_update_header();
		_update_unavailable();
	}

	/// <summary>Greys out in the card selector every card this army cannot take now (exclusive with a unit in the army,
	/// limit reached, formation-only, an HQ while the army uses a formation). Attachments are left alone.</summary>
	private void _update_unavailable()
	{
		var reasons = new GDict();
		foreach (Variant v in UnitDatabase.Instance.units.Values)
		{
			var u = v.As<UnitData>();
			if (u.options.Count == 0)
				continue;
			string why = _army.support_problem(u, 1);
			if (why == "")
				why = _army.army_clash(u);                 // also units exclusive with one in the formation
			if (why != "")
				reasons[u.id] = why;
		}
		_browser.set_unavailable(reasons);
	}

	private CardTile _make_tile(GDict g)
	{
		UnitData u = UnitDatabase.Instance.get_unit(new StringName(g["unit_id"].ToString()));
		int oi = g["option_index"].AsInt32();
		if (u == null || u.get_option(oi) == null)
			return null;
		UnitOption o = u.get_option(oi);
		int count = g["count"].AsInt32();
		GDict ups = g["upgrades"].AsGodotDictionary();
		string key = g["key"].ToString();
		_groups_by_key[key] = g;
		var tile = new CardTile();
		tile.setup(u, SMALL_TILE);
		tile.set_count(count);
		int each = o.cost(ArmyManager.Instance.use_dynamic_points);
		string tip = Lang.T("Size: ") + o.label;
		var up_lines = new List<string>();
		foreach (Variant idx in ups.Keys)
		{
			int n = ups[idx].AsInt32();
			each += u.upgrade_cost(idx.AsInt32(), n, o);
			up_lines.Add(GdV.Str(u.upgrades[idx.AsInt32()].AsGodotDictionary(), "text") + (n > 1 ? $" x{n}" : ""));
		}
		if (up_lines.Count > 0)
			tip += Lang.T("\nUpgrades:\n- ") + string.Join("\n- ", up_lines);
		string pts = Lang.Fill(Lang.T("%d pts"), each);
		if (ups.Count > 0)
			pts += Lang.T(" (+upg)");
		tile.set_footer(pts + (count > 1 ? " each" : ""), tip);
		tile.drag_payload = new GDict { { "kind", "army" }, { "unit_id", u.id }, { "option_index", oi }, { "upgrades", ups } };
		tile.set_remove_count(GdV.Get(_remove_counts, key, 0).AsInt32());
		tile.clicked += unit => _on_tile_clicked(unit, key);
		tile.right_clicked += unit => _on_tile_right_clicked(unit, key);
		tile.activated += unit => _on_tile_activated(unit, key);
		_tiles[key] = tile;
		return tile;
	}

	private void _update_header()
	{
		_title.Text = $"{_army.army_name}  -  {RulesDB.nation_label(_army.nation)}";
		int total = _army.total_points();
		int support = _army.support_entries().Count;
		int in_form = _army.entries.Count - support;
		string text = Lang.Fill(Lang.T("Total: %d pts   (%d units)"), total, support);
		if (_army.use_formations)
		{
			FormationData f = _army.main_formation();
			text = Lang.Fill(Lang.T("Total: %d pts   (formation %s: %d units; %d support units)"), total, f != null ? f.full_name() : "not chosen", in_form, support);
		}
		string[] problems = _army.list_problems();
		_problems.Text = problems.Length == 0 ? "" : "To fix: " + string.Join(";  ", problems);
		_problems.Visible = problems.Length > 0;
		if (_army.points_limit > 0)
		{
			int left = _army.points_limit - total;
			text += Lang.Fill(Lang.T("   -   limit %d: %s"), _army.points_limit,
					left >= 0 ? Lang.Fill(Lang.T("%d left"), left) : Lang.Fill(Lang.T("%d OVER"), -left));
		}
		_totals.Text = text;
		_totals.AddThemeColorOverride("font_color", _army.points_limit > 0 && total > _army.points_limit ? new Color(1, 0.55f, 0.5f) : Colors.White);
	}

	// ------------------------------------------------------------------ adding

	public void _on_catalog_dropped(GDict payload)
	{
		UnitData u = UnitDatabase.Instance.get_unit(new StringName(GdV.Str(payload, "unit_id")));
		if (u == null)
			return;
		string problem = _army.support_problem(u, 1);
		if (problem != "")
		{
			_status.Text = problem;
			return;
		}
		_add(u, 0, 1);
	}

	public void _add(UnitData u, int option_index, int count) => _add(u, option_index, count, new GDict());

	public void _add(UnitData u, int option_index, int count, GDict upgrades)
	{
		for (int i = 0; i < count; i++)
			_army.add_unit(u.id, option_index, "", upgrades);
		string extra = upgrades.Count > 0 ? Lang.Fill(Lang.T(" with %d upgrade(s)"), upgrades.Count) : "";
		_status.Text = Lang.Fill(Lang.T("Added %dx %s (%s)%s."), count, u.display_name, u.options[option_index].label, extra);
		_refresh();
		EmitSignal(SignalName.changed);
	}

	/// <summary>Double-click on a card in the selector: the full card opens, ready to be added with the size / upgrades /
	/// copies chosen.</summary>
	public void _on_catalog_activated(UnitData u)
	{
		string problem = _army.support_problem(u, 1);
		if (problem != "")
		{
			_status.Text = problem;
			CardView.popup(u, this);                    // it cannot be bought here, but the card can still be read
			return;
		}
		_open_edit(u, 0, new GDict(), 1, "");
	}

	/// <summary>Opens the card window. `edit_key` = "" adds a new card; otherwise it changes the army card with that key.</summary>
	private void _open_edit(UnitData u, int option_index, GDict upgrades, int count, string edit_key)
	{
		UnitEditDialog dlg = UnitEditDialog.make().setup(u, option_index, upgrades, count, edit_key == "");
		if (AppSettings.limit_units())
			dlg.set_max_copies(_army.room_for(u) + (edit_key != "" ? count : 0));
		AddChild(dlg);
		dlg.applied += (oi, ups, n) => _on_unit_applied(oi, ups, n, u, edit_key);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
	}

	public void _on_unit_applied(int option_index, GDict upgrades, int count, UnitData u, string edit_key)
	{
		GDict old = new();
		if (edit_key != "" && _groups_by_key.ContainsKey(edit_key))
		{
			old = _groups_by_key[edit_key].AsGodotDictionary();
			_army.remove_copies(new StringName(old["unit_id"].ToString()), old["option_index"].AsInt32(), old["count"].AsInt32(), old["upgrades"].AsGodotDictionary());
		}
		string problem = _army.support_problem(u, count);
		if (problem != "")
		{
			if (old.Count > 0)                          // put the card back as it was
			{
				for (int i = 0; i < old["count"].AsInt32(); i++)
					_army.add_unit(new StringName(old["unit_id"].ToString()), old["option_index"].AsInt32(), "", old["upgrades"].AsGodotDictionary());
			}
			_status.Text = problem;
			_refresh();
			return;
		}
		_add(u, option_index, count, upgrades);
	}

	// ------------------------------------------------------------------ taking cards out

	/// <summary>An army card was dragged back onto the card selector: one copy leaves the army.</summary>
	public void _on_army_card_returned(GDict payload)
	{
		var id = new StringName(GdV.Str(payload, "unit_id"));
		if (_army.remove_copies(id, GdV.Get(payload, "option_index", 0).AsInt32(), 1, GdV.Get(payload, "upgrades", new GDict()).AsGodotDictionary()) > 0)
		{
			UnitData u = UnitDatabase.Instance.get_unit(id);
			_status.Text = Lang.Fill(Lang.T("Removed one %s."), u != null ? u.display_name : id.ToString());
			_refresh();
			EmitSignal(SignalName.changed);
		}
	}

	public void _on_remove_toggled(bool on)
	{
		_removing = on;
		_remove_counts.Clear();
		_accept_btn.Visible = on;
		_mode_hint.Visible = on;
		_remove_btn.Text = on ? "Cancel removal" : "Remove selected";
		foreach (Variant t in _tiles.Values)
			t.As<CardTile>().set_remove_count(0);
	}

	private void _leave_remove_mode()
	{
		if (_remove_btn.ButtonPressed)
			_remove_btn.ButtonPressed = false;          // runs _on_remove_toggled(false)
		else
			_on_remove_toggled(false);
	}

	public void _on_tile_clicked(UnitData _unit, string key)
	{
		if (!_removing)
			return;
		int have = _groups_by_key[key].AsGodotDictionary()["count"].AsInt32();
		int now = GdV.Get(_remove_counts, key, 0).AsInt32();
		_set_marked(key, now < have ? now + 1 : 0);            // one more copy; past the last one it starts again at 0
	}

	public void _on_tile_right_clicked(UnitData _unit, string key)
	{
		if (_removing)
			_set_marked(key, Mathf.Max(GdV.Get(_remove_counts, key, 0).AsInt32() - 1, 0));
	}

	private void _set_marked(string key, int n)
	{
		if (n <= 0)
			_remove_counts.Remove(key);
		else
			_remove_counts[key] = n;
		_tiles[key].As<CardTile>().set_remove_count(n);
	}

	public void _on_accept()
	{
		int removed = 0;
		foreach (Variant key in _remove_counts.Keys)
		{
			GDict g = _groups_by_key[key].AsGodotDictionary();
			removed += _army.remove_copies(new StringName(g["unit_id"].ToString()), g["option_index"].AsInt32(), _remove_counts[key].AsInt32(), g["upgrades"].AsGodotDictionary());
		}
		_leave_remove_mode();
		_status.Text = removed > 0 ? Lang.Fill(Lang.T("Removed %d card(s)."), removed) : "Nothing was marked.";
		_refresh();
		if (removed > 0)
			EmitSignal(SignalName.changed);
	}

	public void _on_clear()
	{
		_leave_remove_mode();
		foreach (ArmyEntry e in _army.support_entries())     // the formation is kept (it is edited on the formation screen)
			_army.entries.Remove(e);
		_status.Text = _army.use_formations ? "Support units cleared." : "Army cleared.";
		_refresh();
		EmitSignal(SignalName.changed);
	}

	/// <summary>Double-click on an army card: the full card opens with its current size, upgrades and number of copies.</summary>
	public void _on_tile_activated(UnitData u, string key)
	{
		if (_removing || !_groups_by_key.ContainsKey(key))
			return;
		GDict g = _groups_by_key[key].AsGodotDictionary();
		_open_edit(u, g["option_index"].AsInt32(), g["upgrades"].AsGodotDictionary(), g["count"].AsInt32(), key);
	}

	// ------------------------------------------------------------------ header controls

	public void _on_name_changed(string text)
	{
		if (_army == null)
			return;
		_army.army_name = GdPath.Strip(text) != "" ? text : "Player";
		_update_header();
		string used = ArmyFiles.name_use(_army.army_name, _army, _army.saved_path, new GArray());
		_status.Text = used != "" ? Lang.Fill(Lang.T("This name is already used by %s."), used) : "";
		if (used != "")
			_name_edit.AddThemeColorOverride("font_color", UIUtil.BAD);
		else
			_name_edit.RemoveThemeColorOverride("font_color");
	}

	public void _on_limit_changed(double v)
	{
		if (_army == null)
			return;
		_army.points_limit = (int)v;
		_update_header();
	}

	public void _on_back()
	{
		_leave_remove_mode();
		EmitSignal(SignalName.back_requested);
	}
}
