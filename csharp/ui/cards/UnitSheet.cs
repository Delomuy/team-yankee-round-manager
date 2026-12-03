using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// A unit card laid out like the Team Yankee force-builder page:
///   - a coloured title bar,
///   - on the left the purchase options (points badges) and the upgrades,
///   - on the right the unit-type line, the picture, the red Courage / Skill pills, Is Hit On and the save
///     (or the Front / Side / Top armour box), the movement table and the weapons table.
/// Special rules are clickable (see RulePopup). On a narrow window the options move under the card.
///
/// Every box sits on the parchment picture (see Paper). With `selectable` the purchase options are radio rows
/// (clicking one selects that unit size and emits option_chosen) and every upgrade is a check box with its points
/// (a "+N each" upgrade also has an "x n" box; upgrades_changed is emitted). The army editor uses this.
///
/// Use:  var sheet := UnitSheet.make().setup(unit, ArmyManager.use_dynamic_points, false, 0)
/// Layout: scenes/unit_sheet.tscn, with sheet_option_row / sheet_upgrade_row / sheet_pill / sheet_stat .tscn; the
/// picture, the armour box and the tables are built here (their cells depend on the card).
/// UIActions (the Render picture question) is still GDScript.
/// </summary>
[GlobalClass]
public partial class UnitSheet : PanelContainer
{
	[Signal] public delegate void option_chosenEventHandler(int index);
	[Signal] public delegate void upgrades_changedEventHandler();

	private static readonly Color RED = new(0.745f, 0.122f, 0.141f);
	private static readonly Color PAPER = new(1, 1, 1);
	private static readonly Color ZEBRA = new(0.933f, 0.933f, 0.933f);
	private static readonly Color INK = new(0.07f, 0.07f, 0.07f);
	private static readonly Color GOLD = new(0.88f, 0.66f, 0.05f);
	private static readonly Color CLEAR = new(0, 0, 0, 0);
	private const double NARROW_BELOW = 760.0;
	private const int AIR = 2, GROUND = 1;                // UnitDefs.Category

	private const string UI_ACTIONS = "res://scripts/ui/ui_actions.gd";

	public UnitData unit;
	public Color _color = new(0.4f, 0.4f, 0.4f);
	public bool _dynamic = false;
	public BoxContainer _body;
	public Control _options;
	public Control _card;
	public bool _narrow = false;
	public bool _selectable = false;
	public int _selected_option = 0;
	public GArray _option_rows = new();             // the frame of each option row
	public GArray _radios = new();
	public GArray _up_checks = new();               // selectable sheet: one CheckBox per upgrade
	public GArray _up_spins = new();                // ... and its "x n" SpinBox (null for one-off upgrades)
	public ButtonGroup _group = new();
	public HFlowContainer _picture_bar = null;      // the picture buttons (moved beside the window's Close button)
	public GArray _docked = new();                  // those buttons while they are in the window's button row

	private static FontVariation _bold_font;

	private static PackedScene OPTION_ROW => GD.Load<PackedScene>("res://scenes/sheet_option_row.tscn");
	private static PackedScene UPGRADE_ROW => GD.Load<PackedScene>("res://scenes/sheet_upgrade_row.tscn");
	private static PackedScene STAT => GD.Load<PackedScene>("res://scenes/sheet_stat.tscn");

	/// <summary>A new one (scenes/unit_sheet.tscn); then call setup().</summary>
	public static UnitSheet make() => GD.Load<PackedScene>("res://scenes/unit_sheet.tscn").Instantiate<UnitSheet>();

	/// <summary>Colour of a nation's cards (the same as its tile in the grid; American green is the web page's).</summary>
	public static Color color_for(string nation) => CardTile.nation_color_for(nation);

	private static Font _bold()
	{
		if (_bold_font == null)
		{
			_bold_font = new FontVariation();
			_bold_font.BaseFont = ThemeDB.FallbackFont;
			_bold_font.VariationEmbolden = 0.9f;
		}
		return _bold_font;
	}

	public UnitSheet setup(UnitData u, bool dynamic, bool selectable, int option_index)
	{
		unit = u;
		_dynamic = dynamic;
		_selectable = selectable && u.options.Count > 0;
		_selected_option = Mathf.Clamp(option_index, 0, Mathf.Max(u.options.Count - 1, 0));
		_color = color_for(u.nation);
		_fill_heading();
		_body = GetNode<BoxContainer>("%Body");
		_options = GetNode<Control>("%Options");
		_card = GetNode<Control>("%Card");
		_fill_options();
		_fill_card();
		Resized += () => set_narrow(Size.X < NARROW_BELOW);
		_apply_option_styles();
		return this;
	}

	/// <summary>Index of the highlighted option (0 when the sheet is not selectable).</summary>
	public int selected_option() => _selected_option;

	public void select_option(int index)
	{
		if (index < 0 || index >= _option_rows.Count)
			return;
		_selected_option = index;
		_apply_option_styles();
		_update_upgrade_limits();
	}

	/// <summary>{upgrade index: how many} of the ticked upgrades (selectable sheets only).</summary>
	public GDict chosen_upgrades()
	{
		var outD = new GDict();
		for (int i = 0; i < _up_checks.Count; i++)
		{
			if (_up_checks[i].As<CheckBox>().ButtonPressed)
			{
				var spin = _up_spins[i].As<SpinBox>();
				outD[i] = spin != null ? (int)spin.Value : 1;
			}
		}
		return outD;
	}

	/// <summary>Ticks the given upgrades ({index: how many}) and un-ticks the others.</summary>
	public void set_upgrades(GDict ups)
	{
		_update_upgrade_limits();
		for (int i = 0; i < _up_checks.Count; i++)
		{
			bool on = ups.ContainsKey(i);
			_up_checks[i].As<CheckBox>().SetPressedNoSignal(on);
			var spin = _up_spins[i].As<SpinBox>();
			if (spin != null && on)
				spin.SetValueNoSignal(Mathf.Clamp(ups[i].AsDouble(), spin.MinValue, spin.MaxValue));
		}
	}

	/// <summary>The "x n" boxes cannot go above what the chosen size allows ("up to 2", or one per model).</summary>
	public void _update_upgrade_limits()
	{
		UnitOption o = unit.get_option(_selected_option);
		int models = o != null ? o.models : 1;
		for (int i = 0; i < _up_spins.Count; i++)
		{
			var spin = _up_spins[i].As<SpinBox>();
			if (spin == null)
				continue;
			bool was_max = spin.Value >= spin.MaxValue;
			spin.MaxValue = unit.upgrade_limit(i, models);
			spin.SetValueNoSignal(was_max ? spin.MaxValue : System.Math.Min(spin.Value, spin.MaxValue));
		}
	}

	/// <summary>Narrow: the card first, the options underneath it. Wide: options left, card right (as on the web page).</summary>
	public void set_narrow(bool narrow)
	{
		if (narrow == _narrow || _body == null)
			return;
		_narrow = narrow;
		_body.Vertical = narrow;
		_body.MoveChild(_card, narrow ? 0 : 1);
	}

	// ------------------------------------------------------------------ small builders

	private static StyleBoxFlat _style(Color bg, Color border, int border_w = 0, int radius = 6, int margin_h = 4, int margin_v = 2)
	{
		var s = new StyleBoxFlat();
		s.BgColor = bg;
		s.BorderColor = border;
		s.SetBorderWidthAll(border_w);
		s.SetCornerRadiusAll(radius);
		s.ContentMarginLeft = margin_h + border_w;
		s.ContentMarginRight = margin_h + border_w;
		s.ContentMarginTop = margin_v + border_w;
		s.ContentMarginBottom = margin_v + border_w;
		return s;
	}

	private static PanelContainer _panel(StyleBox style, Control child = null)
	{
		var p = new PanelContainer();
		p.AddThemeStyleboxOverride("panel", style);
		if (child != null)
			p.AddChild(child);
		return p;
	}

	/// <summary>Parchment box with a nation-coloured frame.</summary>
	private PanelContainer _framed(Control child, int radius = 8, int margin_h = 4, int margin_v = 2, int border = 2) =>
			UIUtil.paper_frame(child, _color, radius, margin_h, margin_v, border, Colors.White, new Color(0, 0, 0, 0));

	private static Label _label(string text, int font_size, Color color, bool bold = false,
			HorizontalAlignment align = HorizontalAlignment.Center)
	{
		var l = new Label();
		l.Text = text;
		l.HorizontalAlignment = align;
		l.AddThemeFontSizeOverride("font_size", font_size);
		l.AddThemeColorOverride("font_color", color);
		if (bold)
			l.AddThemeFontOverride("font", _bold());
		return l;
	}

	private static Label _wrap(Label l, double min_width = 80.0)
	{
		l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		l.CustomMinimumSize = new Vector2((float)min_width, 0);
		l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		return l;
	}

	private static RichTextLabel _rich(string bbcode, int font_size, bool centered)
	{
		var r = new RichTextLabel();
		r.BbcodeEnabled = true;
		r.FitContent = true;
		r.ScrollActive = false;
		r.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		r.CustomMinimumSize = new Vector2(70, 0);
		r.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		r.AddThemeColorOverride("default_color", INK);
		foreach (string key in new[] { "normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size" })
			r.AddThemeFontSizeOverride(key, font_size);
		r.Text = centered ? $"[center]{bbcode}[/center]" : bbcode;
		RulePopup.connect_label(r);
		return r;
	}

	/// <summary>A cell of a table: the grid behind the cells is the nation colour, so a 1px gap draws the coloured lines.</summary>
	private static PanelContainer _cell(Control content, Color bg, bool expand = false)
	{
		StyleBox style = _style(bg, CLEAR, 0, 0, 4, 2);
		if (bg == PAPER)
			style = Paper.style(Colors.White, 4, 2);
		else if (bg == ZEBRA)
			style = Paper.style(new Color(0.88f, 0.87f, 0.84f), 4, 2);
		PanelContainer p = _panel(style, content);
		if (expand)
			p.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		return p;
	}

	private PanelContainer _table_frame(GridContainer grid)
	{
		grid.AddThemeConstantOverride("h_separation", 1);
		grid.AddThemeConstantOverride("v_separation", 1);
		return UIUtil.paper_frame(grid, _color, 8, 2, 2, 2, Colors.White, _color);
	}

	private PanelContainer _head(string text, bool expand) =>
			_cell(_label(text.ToUpperInvariant(), 11, Colors.White, true), _color, expand);

	// ------------------------------------------------------------------ title bar

	private void _fill_heading()
	{
		GetNode<PanelContainer>("%Heading").AddThemeStyleboxOverride("panel", _style(_color, CLEAR, 0, 10, 8, 6));
		GetNode<Label>("%UnitName").Text = unit.display_name.ToUpperInvariant();
		GetNode<Label>("%UnitId").Text = $"{unit.id}  -  {RulesDB.nation_label(unit.nation)}";
		Texture2D icon = PrintAssets.emblem_icon(unit.nation, 128);
		Texture2D right = unit.is_hq() ? PrintAssets.hq_icon(128) : null;
		if (right == null)
			right = icon;
		var pairs = new (string, Texture2D)[] { ("%LeftEmblem", icon), ("%RightEmblem", right) };
		foreach (var (path, tex) in pairs)
		{
			var rect = GetNode<TextureRect>(path);
			rect.Texture = tex;
			rect.Visible = tex != null;
		}
	}

	// ------------------------------------------------------------------ left: options

	private void _fill_options()
	{
		GetNode<PaperPanel>("%Options").FrameColor = _color;
		GetNode<Label>("%OptionsName").Text = unit.display_name.ToUpperInvariant();
		if (unit.is_attachment)
			GetNode<Control>("%AttachmentNote").Visible = true;
		else if (_selectable)
			GetNode<Control>("%SelectHint").Visible = true;
		var rows = GetNode<VBoxContainer>("%OptionRows");
		for (int i = 0; i < unit.options.Count; i++)
			rows.AddChild(_option_row(unit.options[i], i));
		rows.Visible = rows.GetChildCount() > 0;
		if (unit.upgrades.Count > 0)
		{
			GetNode<Control>("%UpgradesTitle").Visible = true;
			var ups = GetNode<VBoxContainer>("%Upgrades");
			ups.Visible = true;
			for (int i = 0; i < unit.upgrades.Count; i++)
			{
				GDict up = unit.upgrades[i].AsGodotDictionary();
				string suffix = $"  ({unit.upgrade_price_text(i)})";
				string text = (_selectable ? "" : "- ") + (up.TryGetValue("text", out Variant tv) ? tv.ToString() : "") + suffix;
				if (_selectable)
					ups.AddChild(_upgrade_row(i, text, unit.upgrade_kind(i) == "choice"));
				else
					ups.AddChild(_wrap(_label(text, 12, INK, false, HorizontalAlignment.Left), 120.0));
			}
			_update_upgrade_limits();
		}
		if (unit.notes.Length > 0)
		{
			GetNode<Control>("%NotesTitle").Visible = true;
			var notes = GetNode<VBoxContainer>("%Notes");
			notes.Visible = true;
			foreach (string n in unit.notes)
				notes.AddChild(_wrap(_label("- " + n, 12, INK, false, HorizontalAlignment.Left), 120.0));
		}
	}

	/// <summary>A selectable sheet's upgrade (scenes/sheet_upgrade_row.tscn): a tick box, the text, and "x n" for "+N each".</summary>
	private Control _upgrade_row(int index, string text, bool per_model)
	{
		var row = UPGRADE_ROW.Instantiate<HBoxContainer>();
		var cb = row.GetNode<CheckBox>("%Tick");
		cb.Toggled += _on_upgrade_toggled;
		_up_checks.Add(cb);
		row.GetNode<Label>("%Text").Text = text;
		var spin = row.GetNode<SpinBox>("%Count");
		if (per_model)
		{
			spin.Visible = true;
			spin.ValueChanged += _on_upgrade_qty_changed;
		}
		else
		{
			row.RemoveChild(spin);
			spin.Free();
			spin = null;
		}
		_up_spins.Add(spin);
		return row;
	}

	private void _on_upgrade_toggled(bool on) => EmitSignal(SignalName.upgrades_changed);

	private void _on_upgrade_qty_changed(double v) => EmitSignal(SignalName.upgrades_changed);

	/// <summary>One size with its points badge (scenes/sheet_option_row.tscn); a radio row on a selectable sheet.</summary>
	private Control _option_row(UnitOption o, int index)
	{
		var lines = new List<string>();
		if (o.composition.Count == 0)
			lines.AddRange(o.label.Split(" + "));
		else
		{
			foreach (Variant c in o.composition)
			{
				GDict part = c.AsGodotDictionary();
				int count = part.TryGetValue("count", out Variant cv) ? cv.AsInt32() : 1;
				string name = part.TryGetValue("name", out Variant nv) ? nv.ToString() : "";
				lines.Add($"{count}x {name}");
			}
		}
		var frame = OPTION_ROW.Instantiate<PaperPanel>();
		frame.FrameColor = _color;
		if (_selectable)
		{
			var radio = frame.GetNode<CheckBox>("%Radio");
			radio.Visible = true;
			radio.ButtonGroup = _group;
			radio.Toggled += on => _on_radio_toggled(on, index);
			_radios.Add(radio);
		}
		frame.GetNode<Label>("%Models").Text = string.Join("\n", lines);
		frame.GetNode<PanelContainer>("%Badge").AddThemeStyleboxOverride("panel", _style(_color, CLEAR, 0, 6, 8, 2));
		frame.GetNode<Label>("%Points").Text = Lang.Fill(Lang.T("%d POINTS"), o.cost(_dynamic));
		if (_selectable)
		{
			frame.MouseDefaultCursorShape = CursorShape.PointingHand;
			frame.GuiInput += ev => _on_row_input(ev, index);
		}
		_option_rows.Add(frame);
		return frame;
	}

	private void _on_radio_toggled(bool on, int index)
	{
		if (on)
			_choose(index);
	}

	private void _on_row_input(InputEvent ev, int index)
	{
		if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
			_choose(index);
	}

	private void _choose(int index)
	{
		_selected_option = index;
		_apply_option_styles();
		_update_upgrade_limits();
		EmitSignal(SignalName.option_chosen, index);
	}

	/// <summary>Gold, thicker frame and a ticked radio button on the chosen row.</summary>
	private void _apply_option_styles()
	{
		for (int i = 0; i < _option_rows.Count; i++)
		{
			bool chosen = _selectable && i == _selected_option;
			var frame = _option_rows[i].As<PaperPanel>();
			frame.FrameColor = chosen ? GOLD : _color;
			frame.Outline = chosen ? 4 : 2;
			if (i < _radios.Count)
				_radios[i].As<CheckBox>().SetPressedNoSignal(chosen);
		}
	}

	// ------------------------------------------------------------------ right: the card

	private void _fill_card()
	{
		var parts = new List<string> { unit.unit_type.ToUpperInvariant() };
		parts.AddRange(_rule_links());
		var types = GetNode<RichTextLabel>("%Types");
		types.Text = $"[center][b]• {string.Join(" • ", parts)} •[/b][/center]";
		RulePopup.connect_label(types);
		var top = GetNode<HBoxContainer>("%Top");
		Control pic = _picture();
		top.AddChild(pic);
		top.MoveChild(pic, 0);
		GetNode<PaperPanel>("%Pills").FrameColor = _color;
		_fill_pills();
		GetNode<VBoxContainer>("%Stats").AddChild(unit is ArmoredUnitData ? _armour_box() : _hit_save_boxes());
		_card.AddChild(_movement_table());
		_card.AddChild(_weapons_table());
	}

	private string[] _rule_links()
	{
		var outL = new List<string>();
		foreach (string r in unit.special_rules)
			outL.Add(RulesDB.link(r, unit.nation, true, true));
		return outL.ToArray();
	}

	/// <summary>The card's 3D model when it has one (CardModels; turned with the mouse), else its picture.</summary>
	private Control _picture()
	{
		if (ModelView.available() && CardModels.has_model(unit.id.ToString()))
			return _model_picture();
		return _flat_picture();
	}

	/// <summary>The card picture (the default), and the live 3D model in its place once "3D model" is pressed (made then:
	/// nothing is loaded before). The buttons go beside the window's Close button (_dock_buttons); without such a
	/// window they stay under the picture.</summary>
	private Control _model_picture()
	{
		string id = unit.id.ToString();
		var stack = new Control();
		stack.CustomMinimumSize = new Vector2(260, 200);
		stack.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		stack.SizeFlagsVertical = SizeFlags.ExpandFill;
		var pic = new TextureRect();
		pic.Texture = CardImages.get_texture(id);
		pic.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
		pic.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
		pic.SetAnchorsPreset(LayoutPreset.FullRect);
		UIUtil.round_texture(pic, 6.0);
		stack.AddChild(pic);
		Label none = _label("No picture yet", 12, new Color(0.45f, 0.45f, 0.45f));
		none.HorizontalAlignment = HorizontalAlignment.Center;
		none.VerticalAlignment = VerticalAlignment.Center;
		none.SetAnchorsPreset(LayoutPreset.FullRect);
		none.Visible = pic.Texture == null;
		stack.AddChild(none);
		VBoxContainer column = UIUtil.vbox(4);
		column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		column.AddChild(stack);
		var bar = new HFlowContainer();
		bar.AddThemeConstantOverride("h_separation", 4);
		bar.AddThemeConstantOverride("v_separation", 4);
		bar.Alignment = FlowContainer.AlignmentMode.End;
		Control view = null;                               // the 3D view and its team picker, made on demand
		Control picker = null;
		var swap = new Button();
		swap.Text = "3D model";
		swap.TooltipText = "Show the card's 3D model instead of its picture (and back)";
		swap.FocusMode = FocusModeEnum.None;
		swap.Pressed += () =>
		{
			if (view == null)
			{
				var mv = new ModelView().setup(id);
				view = mv;
				view.SetAnchorsPreset(LayoutPreset.FullRect);
				stack.AddChild(view);
				OptionButton p = ModelView.team_picker(mv);
				if (p != null)
				{
					UIUtil.narrow(p, 0.0);
					p.SizeFlagsHorizontal = SizeFlags.ExpandFill;
					column.AddChild(p);
					column.MoveChild(p, 1);
					picker = p;
				}
				view.Visible = false;
			}
			bool show_3d = !view.Visible;
			view.Visible = show_3d;
			pic.Visible = !show_3d;
			none.Visible = !show_3d && pic.Texture == null;
			if (picker != null)
				picker.Visible = show_3d;
			swap.Text = show_3d ? "Picture" : "3D model";
		};
		bar.AddChild(swap);
		var render = new Button();
		render.Text = "Render picture";
		render.TooltipText = "Make the card's picture from its 3D model: the card's own camera angle, sky and ground, "
				+ "with the turret, gun, team and soldiers as set now (replaces the card's current picture)";
		render.FocusMode = FocusModeEnum.None;
		render.Pressed += () =>
		{
			Callable go = Callable.From(() => _render_picture(render, pic, none));
			if (pic.Texture != null)
				GD.Load<GDScript>(UI_ACTIONS).Call("confirm", this, "Render picture",
						Lang.Fill(Lang.T("Replace the picture of %s with a new render of its 3D model?"), unit.display_name), "Replace", go);
			else
				go.Call();
		};
		bar.AddChild(render);
		var printing = new Button();
		printing.Text = "Export 3D print...";
		printing.TooltipText = "Save the 3D models (no paint) in a .zip named after the unit: the vehicle and the "
				+ "infantry bases in a .3mf for filament printing, every different infantryman as an .obj for resin printing";
		printing.FocusMode = FocusModeEnum.None;
		printing.Pressed += () => PrintExport.ask_and_export(this, unit, printing);
		bar.AddChild(printing);
		var big = new Button();
		big.Text = "3D view...";
		big.TooltipText = "Bigger 3D view with the camera angle, light and other settings";
		big.FocusMode = FocusModeEnum.None;
		big.Pressed += () => ModelViewerDialog.open(this, unit);
		bar.AddChild(big);
		column.AddChild(bar);
		_picture_bar = bar;
		PanelContainer holder = _framed(column, 8, 2, 2);
		holder.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		return holder;
	}

	public override void _Notification(int what)
	{
		if (what == NotificationEnterTree)
			Callable.From(_dock_buttons).CallDeferred();
		else if (what == NotificationPredelete)
			_undock_buttons();
	}

	/// <summary>Moves the picture buttons into the button row of the window the sheet is shown in, before its Close button.</summary>
	public void _dock_buttons()
	{
		if (_picture_bar == null || !IsInstanceValid(_picture_bar) || !IsInsideTree() || _docked.Count > 0)
			return;
		AcceptDialog dlg = null;
		Node n = GetParent();
		while (n != null)
		{
			if (n is AcceptDialog ad)
			{
				dlg = ad;
				break;
			}
			n = n.GetParent();
		}
		if (dlg == null)
			return;
		Button ok = dlg.GetOkButton();
		Node row = ok.GetParent();
		int at = ok.GetIndex();
		foreach (Node b in _picture_bar.GetChildren())
		{
			_picture_bar.RemoveChild(b);
			row.AddChild(b);
			row.MoveChild(b, at);
			at += 1;
			_docked.Add(b);
		}
		_picture_bar.Visible = false;
	}

	/// <summary>The buttons go with the sheet (the card window draws a new sheet for another card in the same window).</summary>
	public void _undock_buttons()
	{
		foreach (Variant b in _docked)
		{
			GodotObject o = b.AsGodotObject();
			if (IsInstanceValid(o))
				((Node)o).QueueFree();
		}
		_docked.Clear();
	}

	/// <summary>"Render picture": renders the card picture from the 3D model (ModelView.render_picture), saves it as the
	/// card's picture (CardImages.set_image_data) and shows it in `pic`.</summary>
	private void _render_picture(Button button, TextureRect pic, Control none)
	{
		button.Disabled = true;
		button.Text = "Rendering...";
		string id = unit.id.ToString();
		ModelView.render_picture(id, this, Callable.From<Image>(img =>
		{
			if (!IsInstanceValid(button))
			{
				if (img != null)
					CardImages.set_image_data(id, img);
				return;
			}
			button.Disabled = false;
			button.Text = "Render picture";
			Error err = img != null ? CardImages.set_image_data(id, img) : Error.CantCreate;
			if (err != Error.Ok)
			{
				UIUtil.message(this, "Render picture", Lang.Fill(Lang.T("Could not make the picture (error %d)."), (int)err));
				return;
			}
			pic.Texture = CardImages.get_texture(id);
			none.Visible = pic.Visible && pic.Texture == null;
		}));
	}

	private Control _flat_picture()
	{
		Control content;
		Texture2D tex = CardImages.get_texture(unit.id.ToString());
		if (tex != null)
		{
			var pic = new TextureRect();
			pic.Texture = tex;
			pic.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
			pic.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
			UIUtil.round_texture(pic, 6.0);
			content = pic;
		}
		else
			content = _wrap(_label("No picture yet", 12, new Color(0.45f, 0.45f, 0.45f)), 60.0);
		PanelContainer holder = _framed(content, 8, 2, 2);
		holder.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		holder.CustomMinimumSize = new Vector2(120, 150);
		return holder;
	}

	/// <summary>One red pill and the lines under it (scenes/sheet_pill.tscn, two of them in the sheet).</summary>
	private void _fill_pill(Control column, string title, int value, List<(string, int)> lines)
	{
		column.GetNode<Label>("%Value").Text = $"{title} {CardView._stat(value)}";
		foreach (var (name, v) in lines)
			column.AddChild(_label($"{name} {CardView._stat(v)}", 11, INK, true));
	}

	private void _fill_pills()
	{
		var left_lines = new List<(string, int)> { ("MORALE", unit.morale) };
		if (unit.rally > 0)
			left_lines.Add(("RALLY", unit.rally));
		if (unit.remount > 0)
			left_lines.Add(("REMOUNT", unit.remount));
		_fill_pill(GetNode<Control>("%Courage"), "COURAGE", unit.courage, left_lines);
		var skill_lines = new List<(string, int)>();
		if (unit.category != AIR)
			skill_lines = new List<(string, int)> { ("ASSAULT", unit.assault), ("COUNTERATTACK", unit.counterattack) };
		_fill_pill(GetNode<Control>("%Skill"), "SKILL", unit.skill, skill_lines);
	}

	/// <summary>A titled number (scenes/sheet_stat.tscn): Is hit on, Save.</summary>
	private Control _stat_box(string title, string value)
	{
		var box = STAT.Instantiate<PaperPanel>();
		box.FrameColor = _color;
		box.GetNode<PanelContainer>("%TitleBox").AddThemeStyleboxOverride("panel", _style(_color, CLEAR, 0, 7, 2, 2));
		box.GetNode<Label>("%Title").Text = title.ToUpperInvariant();
		box.GetNode<Label>("%Value").Text = value;
		return box;
	}

	private Control _hit_save_boxes()
	{
		HBoxContainer h = UIUtil.hbox(4);
		h.AddChild(_stat_box("Is hit on", CardView._stat(unit.is_hit_on)));
		if (unit.save > 0)
		{
			string title = "Save";
			if (unit.category == AIR)
				title = "Aircraft Save";
			else if (unit.category == GROUND)
				title = "Infantry Save";
			h.AddChild(_stat_box(title, CardView._stat(unit.save)));
		}
		return h;
	}

	private Control _armour_box()
	{
		VBoxContainer v = UIUtil.vbox(3);
		PanelContainer pill = UIUtil.paper_frame(_label(Lang.Fill(Lang.T("IS HIT ON %s"), CardView._stat(unit.is_hit_on)), 13, INK, true),
				CLEAR, 10, 10, 2, 0, Colors.White, new Color(0, 0, 0, 0));
		pill.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		v.AddChild(pill);
		var grid = new GridContainer();
		grid.Columns = 3;
		grid.AddThemeConstantOverride("h_separation", 2);
		grid.AddThemeConstantOverride("v_separation", 2);
		foreach (string h in new[] { "Front", "Side", "Top" })
			grid.AddChild(_cell(_label(h.ToUpperInvariant(), 11, Colors.White, true), _color, true));
		GArray cols = ArmoredUnitData.armour_columns(unit);
		int lines = cols[0].AsStringArray().Length;
		foreach (Variant c in cols)
			grid.AddChild(_cell(_label(string.Join("\n", c.AsStringArray()), lines < 2 ? 16 : 14, INK, true), PAPER, true));
		v.AddChild(grid);
		string notes = ArmoredUnitData.armour_rules_note(unit);
		if (notes != "")
		{
			Label note = _label(notes, 10, Colors.White, true);
			note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			note.CustomMinimumSize = new Vector2(120, 0);
			v.AddChild(note);
		}
		return _panel(_style(_color, _color, 2, 10, 4, 4), v);
	}

	// ------------------------------------------------------------------ tables

	private Control _movement_table()
	{
		var grid = new GridContainer();
		grid.Columns = 5;
		foreach (string h in new[] { "Tactical", "Terrain Dash", "Cross Country Dash", "Road Dash", "Cross" })
			grid.AddChild(_head(h, true));
		string cross = CardView._stat(unit.cross_skill).ToUpperInvariant();
		foreach (string v in new[] { CardView._move(unit.tactical), CardView._move(unit.terrain_dash), CardView._move(unit.cross_dash),
				CardView._move(unit.road_dash), cross })
			grid.AddChild(_cell(_label(v, 14, INK, true), PAPER, true));
		return _table_frame(grid);
	}

	public static string _range_text(WeaponData w)
	{
		string far = CardView._move(w.range_cm);
		if (w.range_cm_min > 0)
			return $"{CardView._move(w.range_cm_min)}-\n{far}";
		return far;
	}

	private Control _weapons_table()
	{
		var grid = new GridContainer();
		grid.Columns = 7;
		string[] heads = { "Weapon", "Range", "ROF Halted", "ROF Moving", "Anti-tank", "Firepower", "Notes" };
		for (int i = 0; i < heads.Length; i++)
			grid.AddChild(_head(heads[i], i == 0 || i == 6));
		bool odd = false;
		foreach (WeaponData w in unit.weapons)
		{
			Color bg = odd ? ZEBRA : PAPER;
			odd = !odd;
			grid.AddChild(_cell(_wrap(_label(w.weapon_name, 13, INK, true, HorizontalAlignment.Left), 90.0), bg, true));
			grid.AddChild(_cell(_label(_range_text(w), 13, INK, true), bg));
			grid.AddChild(_cell(_label(CardView._rof(w, false), 13, INK, true), bg));
			grid.AddChild(_cell(_label(CardView._rof(w, true), 13, INK, true), bg));
			grid.AddChild(_cell(_label(w.anti_tank > 0 ? w.anti_tank.ToString() : "-", 13, INK, true), bg));
			grid.AddChild(_cell(_label(CardView._stat(w.firepower), 13, INK, true), bg));
			string notes = "";
			if (w.rules.Length > 0)
				notes = $"[i]{RulesDB.links(w.rules, unit.nation, true, false)}[/i]";
			grid.AddChild(_cell(_rich(notes, 12, false), bg, true));
		}
		return _table_frame(grid);
	}
}
