using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// Every card drawn as a real card in a wrapping grid. A single click highlights a card; a double-click opens the
/// full unit card in a window, which is also where a picture is attached to the card or removed from it.
/// In the Library's Cards tab (card_editing) there is also "New card..." / "Deleted cards..." and the window has Edit card /
/// Copy card / Restore original / Delete card (UnitEditor, saved by UnitDatabase in
/// data/&lt;prefix&gt;/&lt;prefix&gt;_custom_units.json; Delete card asks first).
/// Other screens (the army editor) add their own pane next to the grid with add_child().
/// TILE_SIZE for GDScript: CardDefs.TILE_SIZE.
/// </summary>
[GlobalClass]
public partial class CardBrowser : HSplitContainer
{
	[Signal] public delegate void unit_selectedEventHandler(UnitData unit);
	[Signal] public delegate void unit_activatedEventHandler(UnitData unit);     // double-click
	[Signal] public delegate void army_card_returnedEventHandler(GDict payload);  // an army-list card was dragged back onto the grid
	/// <summary>The back button of set_back_text was pressed.</summary>
	[Signal] public delegate void back_requestedEventHandler();

	public static readonly Vector2 TILE_SIZE = new(220, 310);
	private const double BUILD_MS = 12.0;            // time per frame spent making card tiles (see _start_building)

	public UnitData selected = null;
	/// <summary>When true the cards can be dragged out of the grid (payload kind "catalog") and army cards dropped back on it.</summary>
	public bool drag_cards = false;
	/// <summary>When true (the Cards tab) a double-click opens the full card with the picture buttons.</summary>
	public bool open_on_activate = true;
	/// <summary>When false, Settings > Hide HQ units is ignored (the Formations section needs the HQ cards).</summary>
	public bool obey_hide_hq = true;
	/// <summary>When true (the Cards tab) there is a "New card" button and the card window has Edit / Copy / Delete.</summary>
	public bool card_editing = false;

	public GDict _tiles = new();                     // card id (StringName) -> CardTile
	public bool _built = false;                      // the tiles are created the first time the screen is shown
	public GArray _pending = new();                  // card ids still to get a tile (built a slice per frame)
	public int _place_at = 0;                        // where the last queued tile went in the grid
	public GDict _unavailable = new();               // card id -> why it is greyed out (set_unavailable)
	public CardTile _selected_tile = null;
	public OptionButton _nation_opt;
	public OptionButton _cat_opt;
	public LineEdit _search;
	public CheckBox _attach;
	public Label _count;
	public ScrollContainer _scroll;
	public HFlowContainer _grid;
	public AcceptDialog _card_dlg;                  // the open card window (null/freed when closed)
	public UnitData _card_unit;
	public VBoxContainer _card_box;                 // holds the UnitSheet inside that window
	public Label _card_hint;
	public Button _attach_btn;
	public Button _remove_btn;
	public FileDialog _file_dialog;
	public Button _new_btn;
	public HBoxContainer _tools;                    // New card / Deleted cards / Reload pictures (Cards tab only)
	public CheckBox _mine;                          // "Only my cards": the cards made or changed in the program
	public CheckBox _hide_hq;                       // Settings' "Hide HQ units", shown in the Cards tab
	public Button _back_btn;                        // "< Back to all nations" (Unit library > Cards only)
	public OptionButton _pic_opt;                   // PICTURE_FILTERS (Cards tab only)

	/// <summary>Choices of the picture filter (Cards tab), in this order: index 0 = no filter.</summary>
	private static readonly string[] PICTURE_FILTERS = { "All cards", "With a picture", "Without a picture" };

	private static UnitDatabase DB => UnitDatabase.Instance;

	/// <summary>A new one (scenes/card_browser.tscn).</summary>
	public static CardBrowser make() => GD.Load<PackedScene>("res://scenes/card_browser.tscn").Instantiate<CardBrowser>();

	/// <summary>The layout is the scene; this finds its nodes and connects them as soon as the scene exists.</summary>
	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_back_btn = GetNode<Button>("%Back");
		_nation_opt = GetNode<OptionButton>("%Nation");
		_cat_opt = GetNode<OptionButton>("%Category");
		_search = GetNode<LineEdit>("%Search");
		_tools = GetNode<HBoxContainer>("%Tools");
		_new_btn = GetNode<Button>("%NewCard");
		_pic_opt = GetNode<OptionButton>("%PictureFilter");
		_attach = GetNode<CheckBox>("%Attachments");
		_mine = GetNode<CheckBox>("%OnlyMine");
		_hide_hq = GetNode<CheckBox>("%HideHq");
		_scroll = GetNode<ScrollContainer>("%Scroll");
		_grid = GetNode<HFlowContainer>("%Grid");
		_count = GetNode<Label>("%Count");
		foreach (string item in new[] { "All types", "Armoured", "Ground", "Air" })
			_cat_opt.AddItem(item);
		foreach (string item in PICTURE_FILTERS)
			_pic_opt.AddItem(item);
		_back_btn.Pressed += () => EmitSignal(SignalName.back_requested);
		_new_btn.Pressed += _on_new_card;
		GetNode<Button>("%DeletedCards").Pressed += _on_deleted_cards;
		GetNode<Button>("%ReloadPictures").Pressed += reload_pictures;
		_pic_opt.ItemSelected += i => refresh();
		_hide_hq.ButtonPressed = AppSettings.hide_hq();
		_hide_hq.Toggled += on =>
		{
			AppSettings.set_hide_hq(on, true);           // remembered; the army editor's list filters again when it is shown
			refresh();
		};
		var grid_bg = GetNode<DropZone>("%GridBack");   // army cards dropped on the grid are taken out of the army
		grid_bg.accepts = "army";
		grid_bg.dropped += payload => EmitSignal(SignalName.army_card_returned, payload);
		_nation_opt.ItemSelected += i => refresh();
		_cat_opt.ItemSelected += i => refresh();
		_search.TextChanged += t => refresh();
		_attach.Toggled += b => refresh();
		_mine.Toggled += b => refresh();
	}

	public override void _Ready()
	{
		_nation_opt.AddItem("All nations");
		foreach (string n in DB.get_nations())
			UIUtil.add_nation_item(_nation_opt, n, n);   // the text stays the nation name (the filter reads it)
		_tools.Visible = card_editing;
		_mine.Visible = card_editing;
		_hide_hq.Visible = card_editing && obey_hide_hq;
		DB.Connect(UnitDatabase.SignalName.cards_changed, new Callable(this, MethodName.update_card));
		DB.Connect(UnitDatabase.SignalName.reloaded, new Callable(this, MethodName._on_database_reloaded));
		VisibilityChanged += _on_visibility_changed;
		GetWindow().Connect(Window.SignalName.FilesDropped, new Callable(this, MethodName._on_files_dropped));
		refresh();
		Callable.From(_build_if_visible).CallDeferred();
	}

	/// <summary>A tab nobody opens costs nothing: its 700 cards are only built when it is first shown.</summary>
	public void _build_if_visible()
	{
		if (_built || !IsVisibleInTree())
			return;
		Node n = this;
		while (n != null)                         // a screen freed right after it was made never builds its cards
		{
			if (n.IsQueuedForDeletion())
				return;
			n = n.GetParent();
		}
		_start_building();
	}

	/// <summary>Every tile at once (the smoke test; the screens use _start_building).</summary>
	public void _build_tiles()
	{
		_start_building();
		while (_pending.Count > 0)
			_build_some(double.PositiveInfinity);
	}

	/// <summary>Builds the tiles a slice per frame (BUILD_MS each) so the screen opens at once: the cards that match the
	/// filters come first, the others are slotted in at their place afterwards.</summary>
	public void _start_building()
	{
		if (_built)
			return;
		_built = true;
		var units = new List<UnitData>();
		foreach (Variant v in DB.units.Values)
			units.Add(v.As<UnitData>());
		GdSort.SortCustom(units, _card_before);
		var first = new GArray();
		var later = new GArray();
		GDict allowed = _allowed_ids();
		foreach (UnitData u in units)
			(allowed.ContainsKey(u.id) ? first : later).Add(u.id);
		_pending = first + later;
		_place_at = 0;
		_build_some(BUILD_MS);
		var cb = new Callable(this, MethodName._on_build_frame);
		if (_pending.Count > 0 && !GetTree().IsConnected(SceneTree.SignalName.ProcessFrame, cb))
			GetTree().Connect(SceneTree.SignalName.ProcessFrame, cb);
	}

	public void _on_build_frame()
	{
		if (!IsInsideTree() || IsQueuedForDeletion())
			return;
		_build_some(BUILD_MS);
		var cb = new Callable(this, MethodName._on_build_frame);
		if (_pending.Count == 0 && GetTree().IsConnected(SceneTree.SignalName.ProcessFrame, cb))
			GetTree().Disconnect(SceneTree.SignalName.ProcessFrame, cb);
	}

	/// <summary>Makes tiles from the queue for up to `ms` milliseconds. Each goes in at its sorted place.</summary>
	public void _build_some(double ms)
	{
		ulong start = Time.GetTicksMsec();
		GDict allowed = _allowed_ids();
		UnitData prev = null;
		while (_pending.Count > 0 && (double)(Time.GetTicksMsec() - start) < ms)
		{
			StringName id = _pending[0].AsStringName();
			_pending.RemoveAt(0);
			UnitData u = DB.get_unit(id);
			if (u == null || _tiles.ContainsKey(id))     // deleted, or made meanwhile by update_card
				continue;
			if (prev != null && _card_before(u, prev))  // the second sorted run begins
				_place_at = 0;
			prev = u;
			int count = _grid.GetChildCount();
			_place_at = Math.Min(_place_at, count);
			while (_place_at < count && _card_before(_grid.GetChild<CardTile>(_place_at).unit, u))
				_place_at += 1;
			CardTile tile = _make_tile(u);
			tile.Visible = allowed.ContainsKey(id);
			_grid.AddChild(tile);
			_grid.MoveChild(tile, _place_at);
			_place_at += 1;
			_tiles[id] = tile;
			if (selected != null && selected.id == id)
			{
				_selected_tile = tile;
				tile.set_selected(true);
			}
			string why = _unavailable.TryGetValue(id, out Variant w) ? w.AsString() : "";
			if (why != "")
				tile.set_greyed(true, why);
		}
	}

	private CardTile _make_tile(UnitData u)
	{
		var tile = new CardTile();
		tile.setup(u, TILE_SIZE);
		tile.clicked += select_unit;
		tile.activated += _on_tile_activated;
		if (drag_cards)
			tile.drag_payload = new GDict { { "kind", "catalog" }, { "unit_id", u.id } };
		return tile;
	}

	/// <summary>Redraws one card after it was made, changed, restored or deleted (UnitDatabase.cards_changed).</summary>
	public void update_card(string id)
	{
		var sid = new StringName(id);
		UnitData u = DB.get_unit(sid);
		if (u != null && _nation_opt.ItemCount - 1 != DB.get_nations().Count)
			_refresh_nations();                       // the card brought a nation the filter does not list yet
		if (_selected_tile != null && IsInstanceValid(_selected_tile) && _selected_tile.unit.id == sid)
			_clear_selection();
		if (_built)
		{
			CardTile old = _tiles.TryGetValue(sid, out Variant ov) ? ov.As<CardTile>() : null;
			if (old != null)
			{
				_tiles.Remove(sid);
				_grid.RemoveChild(old);
				old.QueueFree();
			}
			if (u != null)
			{
				CardTile tile = _make_tile(u);
				int at = 0;
				foreach (Node c in _grid.GetChildren())
					if (_card_before(((CardTile)c).unit, u))
						at += 1;
				_grid.AddChild(tile);
				_grid.MoveChild(tile, at);
				_tiles[sid] = tile;
			}
			set_unavailable(_unavailable);
		}
		refresh();
		if (IsInstanceValid(_card_dlg) && _card_unit != null && _card_unit.id == sid)
		{
			if (u == null)
				_card_dlg.QueueFree();
			else
				open_card(u);                     // again: the buttons depend on whether the card is changed or new
		}
	}

	/// <summary>Every card was read again (unit data imported): throws away all tiles and builds them again when shown.</summary>
	public void _on_database_reloaded()
	{
		_clear_selection();
		if (IsInstanceValid(_card_dlg))
			_card_dlg.QueueFree();
		foreach (Node c in _grid.GetChildren())
		{
			_grid.RemoveChild(c);
			c.QueueFree();
		}
		_tiles.Clear();
		_pending.Clear();
		_built = false;
		_refresh_nations();
		_build_if_visible();
	}

	/// <summary>Greys out the cards that cannot be taken: card id -> reason (shown in the tooltip).</summary>
	public void set_unavailable(GDict reasons)
	{
		_unavailable = reasons;
		foreach (Variant id in _tiles.Keys)
		{
			string why = reasons.TryGetValue(id, out Variant w) ? w.AsString() : "";
			_tiles[id].As<CardTile>().set_greyed(why != "", why);
		}
	}

	/// <summary>Grid order: nation, then Armored / Ground / Air, then name.</summary>
	public static bool _card_before(UnitData a, UnitData b)
	{
		if (a.nation != b.nation)
			return string.CompareOrdinal(a.nation, b.nation) < 0;
		if (a.category != b.category)
			return a.category < b.category;
		return string.CompareOrdinal(a.display_name, b.display_name) < 0;
	}

	// ------------------------------------------------------------------ filtering

	/// <summary>Shows only the cards that match the filters (the tiles are built once and just hidden).</summary>
	public void refresh()
	{
		GDict allowed = _allowed_ids();
		foreach (Variant id in _tiles.Keys)
			_tiles[id].As<CardTile>().Visible = allowed.ContainsKey(id);
		_count.Text = Lang.Fill(Lang.T("%d card(s)"), allowed.Count);
		if (selected != null && !allowed.ContainsKey(selected.id))
			_clear_selection();
	}

	/// <summary>Card id -> true for every card that matches the filters.</summary>
	public GDict _allowed_ids()
	{
		string nation = _current_nation();
		int cat = _cat_opt.Selected - 1;              // 0 = all types -> -1; then ARMORED, GROUND, AIR
		string q = GdPath.Strip(_search.Text).ToLowerInvariant();
		var allowed = new GDict();
		bool hide_hq = obey_hide_hq && AppSettings.hide_hq();
		int pic = card_editing ? _pic_opt.Selected : 0;
		foreach (UnitData u in DB.query(nation, cat, _attach.ButtonPressed))
		{
			if (hide_hq && u.is_hq())
				continue;
			string sid = u.id.ToString();
			if (q != "" && !(u.display_name.ToLowerInvariant().Contains(q) || sid.ToLowerInvariant().Contains(q)))
				continue;
			if (_mine.ButtonPressed && !DB.is_custom(sid))
				continue;
			if (pic != 0 && CardImages.has_image(sid) != (pic == 1))   // 1 = with a picture, 2 = without
				continue;
			allowed[u.id] = true;
		}
		return allowed;
	}

	/// <summary>Shows a back button at the start of the filter row ("" hides it); it emits back_requested.</summary>
	public void set_back_text(string text)
	{
		_back_btn.Text = text;
		_back_btn.Visible = text != "";
	}

	/// <summary>Picks a nation in the filter ("" = all nations).</summary>
	public void set_nation(string nation)
	{
		int idx = 0;
		for (int i = 0; i < _nation_opt.ItemCount; i++)
			if (_nation_opt.GetItemText(i) == nation)
				idx = i;
		_nation_opt.Select(idx);
		refresh();
	}

	/// <summary>Updates the points text and pictures on every card (after the points switch or a new picture).</summary>
	public void refresh_tiles()
	{
		foreach (Variant t in _tiles.Values)
		{
			var tile = t.As<CardTile>();
			tile.refresh_points();
			tile.refresh_image();
		}
	}

	/// <summary>"Reload pictures": forgets every loaded card picture, lists the picture folders again and redraws the cards.</summary>
	public void reload_pictures()
	{
		CardImages.forget_all();
		CardModels.forget_all();   // 3D models too
		refresh_tiles();
		if (IsInstanceValid(_card_dlg))
			_fill_card();
		refresh();                                // the picture filter reads the new folder listing
		_count.Text = Lang.Fill(Lang.T("Pictures reloaded: %d card(s) have one. "), CardImages.picture_count())
				+ Lang.Fill(Lang.T("%d card(s)"), _allowed_ids().Count);
	}

	private void _on_visibility_changed()
	{
		if (!IsVisibleInTree())
			return;
		if (!_built)
			_start_building();
		else
		{
			refresh_tiles();                      // pictures may have been attached in the other tab
			refresh();                            // Settings > Hide HQ units may have changed
		}
	}

	// ------------------------------------------------------------------ selection

	public void select_unit(UnitData u)
	{
		if (_selected_tile != null && IsInstanceValid(_selected_tile))
			_selected_tile.set_selected(false);
		_selected_tile = _tiles.TryGetValue(u.id, out Variant t) ? t.As<CardTile>() : null;
		if (_selected_tile != null)
			_selected_tile.set_selected(true);
		selected = u;
		EmitSignal(SignalName.unit_selected, u);
	}

	public void _clear_selection()
	{
		if (_selected_tile != null && IsInstanceValid(_selected_tile))
			_selected_tile.set_selected(false);
		_selected_tile = null;
		selected = null;
	}

	private void _on_tile_activated(UnitData u)
	{
		select_unit(u);
		if (open_on_activate)
			open_card(u);
		EmitSignal(SignalName.unit_activated, u);
	}

	// ------------------------------------------------------------------ the card window

	/// <summary>Opens the full unit card in a window with the "Attach picture" / "Remove picture" buttons (scenes/card_window.tscn).</summary>
	public void open_card(UnitData u)
	{
		if (IsInstanceValid(_card_dlg))
			_card_dlg.QueueFree();
		_card_unit = u;
		var dlg = GD.Load<PackedScene>("res://scenes/card_window.tscn").Instantiate<AcceptDialog>();
		_card_dlg = dlg;
		dlg.Title = u.display_name;
		Vector2 room = GetViewport().GetVisibleRect().Size;
		_attach_btn = dlg.GetNode<Button>("%Attach");
		_attach_btn.Pressed += _on_attach_pressed;
		_remove_btn = dlg.GetNode<Button>("%Remove");
		_remove_btn.Pressed += _on_remove_pressed;
		dlg.GetNode<Button>("%WeaponsPerModel").Pressed += _on_model_weapons_pressed;
		if (card_editing)
		{
			string id = u.id.ToString();
			dlg.GetNode<Control>("%Gap").Visible = true;
			var edit = dlg.GetNode<Button>("%Edit");
			edit.Visible = true;
			edit.Pressed += () => _on_edit_card((int)UnitEditor.EditorMode.EDIT);
			var copy = dlg.GetNode<Button>("%Copy");
			copy.Visible = true;
			copy.TooltipText = Lang.Fill(Lang.T("Make a new card from this one, with its own id (e.g. %sc)."), id);
			copy.Pressed += () => _on_edit_card((int)UnitEditor.EditorMode.COPY);
			var undo = dlg.GetNode<Button>("%Restore");
			undo.Visible = DB.is_custom(id) && DB.has_original(id);
			undo.Pressed += _on_restore_card;
			var del = dlg.GetNode<Button>("%Delete");
			del.Visible = true;
			del.Pressed += _on_delete_card;
			if (DB.has_original(id))
				del.TooltipText = "Delete this card (asks first). A card of the original files can be brought back with 'Deleted cards...' under the filters.";
			else
				del.TooltipText = "Delete this card (asks first). It was made in the program, so this cannot be undone.";
		}
		string[] emblem_names = PrintAssets.emblems(u.nation);
		if (card_editing && emblem_names.Length > 1)
		{
			string card_id = u.id.ToString();
			dlg.GetNode<Control>("%EmblemRow").Visible = true;
			var eopt = dlg.GetNode<OptionButton>("%Emblem");
			eopt.AddItem(Lang.Fill(Lang.T("Nation default (%s)"), PrintAssets.default_emblem(u.nation)));
			foreach (string e in emblem_names)
				eopt.AddItem(e);
			int own = Array.IndexOf(emblem_names, PrintAssets.card_choice(card_id));
			eopt.Select(own >= 0 ? own + 1 : 0);
			eopt.ItemSelected += i => PrintAssets.set_card_choice(card_id, i == 0 ? "" : emblem_names[i - 1]);
		}
		_card_hint = dlg.GetNode<Label>("%Hint");
		var scroll = dlg.GetNode<ScrollContainer>("%Scroll");
		scroll.CustomMinimumSize = new Vector2((float)Math.Min(1060.0, room.X - 80.0), (float)Math.Min(640.0, room.Y - 220.0));
		_card_box = dlg.GetNode<VBoxContainer>("%CardBox");
		_file_dialog = dlg.GetNode<FileDialog>("%PictureFile");
		_file_dialog.FileSelected += _on_image_chosen;
		AddChild(dlg);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		_fill_card();
		dlg.PopupCentered();
		UIUtil.fit_popup(dlg, scroll, _card_box, room.Y - 220.0);
	}

	// ------------------------------------------------------------------ making and changing cards (UnitEditor)

	/// <summary>The nation picked in the filter ("" = all nations).</summary>
	public string _current_nation() => _nation_opt.Selected > 0 ? _nation_opt.GetItemText(_nation_opt.Selected) : "";

	private void _on_new_card()
	{
		string nation = _current_nation();
		if (nation == "" && DB.get_nations().Count > 0)
			nation = DB.get_nations()[0];
		open_editor(null, (int)UnitEditor.EditorMode.NEW, nation);
	}

	/// <summary>A nation may have been added or imported elsewhere (Import, export and print): lists it in the nation filter.</summary>
	public void refresh_nations() => _refresh_nations();

	/// <summary>Fills the nation filter again (a nation may have been added or got its first cards).</summary>
	public void _refresh_nations()
	{
		string keep = _current_nation();
		_nation_opt.Clear();
		_nation_opt.AddItem("All nations");
		foreach (string n in DB.get_nations())
			UIUtil.add_nation_item(_nation_opt, n, n);
		set_nation(keep);
	}

	private void _on_edit_card(int mode)
	{
		if (_card_unit != null)
			open_editor(_card_unit, mode, "");
	}

	/// <summary>Opens the card editor. The saved card is shown in the grid (and its window opened for a new or copied card).
	/// (GDScript default was nation "".)</summary>
	public UnitEditor open_editor(UnitData u, int mode, string nation)
	{
		UnitEditor ed = UnitEditor.make().setup(u, mode, nation);
		AddChild(ed);
		ed.Canceled += ed.QueueFree;
		ed.saved += id => _on_card_saved(id, mode);
		ed.PopupCentered();
		return ed;
	}

	private void _on_card_saved(string id, int mode)
	{
		UnitData u = DB.get_unit(new StringName(id));
		if (u == null)
			return;
		if (u.is_attachment && !_attach.ButtonPressed)
			_attach.ButtonPressed = true;          // a new transport card would otherwise be hidden
		if (mode != (int)UnitEditor.EditorMode.EDIT)
		{
			select_unit(u);
			open_card(u);
		}
	}

	/// <summary>"Restore original": throws away the changes to a card of the main files (asks first).</summary>
	public void _on_restore_card()
	{
		if (_card_unit == null)
			return;
		string id = _card_unit.id.ToString();
		_confirm("Restore original", Lang.Fill(Lang.T("Throw away your changes to %s (%s) and use the original card again?"),
				_card_unit.display_name, id), "Restore", () => DB.remove_custom(id));
	}

	/// <summary>"Delete card...": asks first, naming the formations, armies and cards that still use it.</summary>
	public void _on_delete_card()
	{
		if (_card_unit == null)
			return;
		string id = _card_unit.id.ToString();
		string text = Lang.Fill(Lang.T("Delete the card %s (%s)?"), _card_unit.display_name, id);
		if (DB.has_original(id))
			text += Lang.T("\n\nIt comes from the original card files: it is hidden, not erased, and 'Deleted cards...' ")
					+ Lang.T("(under the filters) brings it back.") + (DB.is_custom(id) ? " Your changes to it are lost." : "");
		else
			text += Lang.T("\n\nYou made it in the program, so this cannot be undone.");
		string[] uses = card_uses(id);
		if (uses.Length > 0)
			text += Lang.T("\n\nIt is still used by:\n- ") + string.Join("\n- ", uses) + Lang.T("\nThose will show it as a missing card.");
		_confirm("Delete card", text, "Delete", () =>
		{
			string err = DB.delete_card(id);
			if (err != "")
				_count.Text = err;
		});
	}

	/// <summary>A yes / no window; `on_yes` runs only when the user presses `yes_text`.</summary>
	private ConfirmationDialog _confirm(string title, string text, string yes_text, Action on_yes)
	{
		var dlg = new ConfirmationDialog();
		dlg.Title = title;
		dlg.DialogText = text;
		dlg.DialogAutowrap = true;
		dlg.MinSize = new Vector2I(460, 0);
		dlg.OkButtonText = yes_text;
		dlg.Confirmed += on_yes;
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		AddChild(dlg);
		dlg.PopupCentered();
		return dlg;
	}

	/// <summary>"Deleted cards...": the deleted cards of the original files (of the nation in the filter), each with Restore.</summary>
	public void _on_deleted_cards()
	{
		string nation = _current_nation();
		var dlg = new AcceptDialog();
		dlg.Title = Lang.T("Deleted cards") + (nation != "" ? $" - {RulesDB.nation_label(nation)}" : "");
		dlg.OkButtonText = "Close";
		Vector2 room = GetViewport().GetVisibleRect().Size;
		var scroll = new ScrollContainer();
		scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
		scroll.CustomMinimumSize = new Vector2(520, 360);
		VBoxContainer list = UIUtil.vbox(4);
		list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		scroll.AddChild(list);
		dlg.AddChild(scroll);
		void fill()
		{
			foreach (Node c in list.GetChildren())
				c.QueueFree();
			GArray cards = DB.deleted_cards(nation);
			if (cards.Count == 0)
				list.AddChild(UIUtil.note(Lang.Fill(Lang.T("No deleted cards%s."),
						nation != "" ? Lang.Fill(Lang.T(" for %s"), RulesDB.nation_label(nation)) : "")));
			foreach (Variant cv in cards)
			{
				GDict c = cv.AsGodotDictionary();
				HBoxContainer row = UIUtil.hbox(6);
				Label lbl = UIUtil.label($"{c["id"].AsString()}  {c["name"].AsString()}  ({RulesDB.nation_label(c["nation"].AsString())})", AppTheme.INK);
				lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
				lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
				row.AddChild(lbl);
				string cid = c["id"].AsString();
				row.AddChild(CardActions.button("Restore", () =>
				{
					DB.restore_deleted(cid);
					fill();
				}));
				list.AddChild(row);
			}
		}
		fill();
		AddChild(dlg);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
		UIUtil.fit_popup(dlg, scroll, list, room.Y - 220.0);
	}

	/// <summary>Where a card is used: formations, the armies being built and cards that ride in it (for the delete warning).</summary>
	public static string[] card_uses(string id)
	{
		var outL = new List<string>();
		foreach (Variant fv in FormationDB.for_nation(""))
		{
			var f = fv.As<FormationData>();
			bool named = f.hq == id;
			foreach (Variant s in f.slots)
				if (Array.IndexOf(s.AsGodotDictionary()["units"].AsStringArray(), id) >= 0)
					named = true;
			if (named)
				outL.Add(Lang.Fill(Lang.T("formation %s"), f.full_name()));
		}
		foreach (Army a in ArmyManager.Instance.roster)
			foreach (ArmyEntry e in a.entries)
				if (e.unit_id.ToString() == id)
				{
					outL.Add(Lang.Fill(Lang.T("army %s"), a.army_name));
					break;
				}
		foreach (string uid in DB.users_of_transport(id))
			outL.Add(Lang.Fill(Lang.T("card %s (its transport)"), uid));
		return outL.ToArray();
	}

	/// <summary>Which weapons each kind of model of this card can fire (used by the round manager).</summary>
	public void _on_model_weapons_pressed()
	{
		if (_card_unit == null)
			return;
		ModelWeaponsDialog dlg = ModelWeaponsDialog.make().setup(_card_unit);
		AddChild(dlg);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
	}

	/// <summary>(Re)draws the sheet and the picture buttons inside the card window.</summary>
	public void _fill_card()
	{
		if (!IsInstanceValid(_card_dlg) || _card_unit == null)
			return;
		UIUtil.clear_children(_card_box);
		string id = _card_unit.id.ToString();
		UnitSheet sheet = UnitSheet.make().setup(_card_unit, ArmyManager.Instance.use_dynamic_points, false, 0);
		sheet.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_card_box.AddChild(sheet);
		bool has_pic = CardImages.get_texture(id) != null;
		_card_hint.Text = has_pic ? "" : Lang.Fill(Lang.T("No picture yet. Press 'Attach picture...' or drop an image file onto the window (saved as %s/%s.png)."),
				CardImages.save_dir(), id);
		_remove_btn.Disabled = !has_pic;
	}

	// ------------------------------------------------------------------ pictures

	private void _on_attach_pressed()
	{
		if (_card_unit != null && IsInstanceValid(_file_dialog))
			_file_dialog.PopupCenteredRatio(0.7f);
	}

	private void _on_image_chosen(string path) => _set_picture(path);

	public void _on_files_dropped(string[] files)
	{
		if (!IsInstanceValid(_card_dlg) || _card_unit == null || !_card_dlg.Visible)
			return;
		foreach (string f in files)
		{
			if (Array.IndexOf(CardImages.extensions(), GdPath.Ext(f).ToLowerInvariant()) >= 0)
			{
				_set_picture(f);
				return;
			}
		}
	}

	private void _set_picture(string path)
	{
		if (_card_unit == null)
			return;
		Error err = CardImages.set_image(_card_unit.id.ToString(), path);
		_after_picture_change();
		if (err != Error.Ok)
			_card_hint.Text = Lang.Fill(Lang.T("Could not use that file as a picture (error %d). Try a PNG, JPG or WEBP image."), (int)err);
	}

	private void _on_remove_pressed()
	{
		if (_card_unit == null)
			return;
		CardImages.clear_image(_card_unit.id.ToString());
		_after_picture_change();
	}

	private void _after_picture_change()
	{
		CardTile tile = _tiles.TryGetValue(_card_unit.id, out Variant t) ? t.As<CardTile>() : null;
		if (tile != null)
			tile.refresh_image();
		_fill_card();
		refresh();
	}
}
