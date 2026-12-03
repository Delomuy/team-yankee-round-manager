using System;
using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Big window with a card's 3D model (ModelView) and every view setting beside it: camera angle (with quick angles),
/// height, distance, lens, the light, shadows, ground, colours, slow turning, wireframe, and Save picture.
/// Settings are shared with the small view in the card window and kept between runs (ModelView.set_setting).
/// Use: ModelViewerDialog.open(host, unit). Layout: scenes/model_viewer_dialog.tscn; the settings are rows of
/// scenes/setting_slider.tscn and setting_colour.tscn made from the lists below.
/// </summary>
[GlobalClass]
public partial class ModelViewerDialog : AcceptDialog
{
	/// <summary>[setting, label, min, max, step]; an empty label = a heading</summary>
	private static readonly (string Key, string Label, double Min, double Max, double Step)[] SLIDERS =
	{
		("Camera", "", 0, 0, 0),
		("yaw", "Angle around the model", -180.0, 180.0, 1.0),
		("pitch", "Camera height", -30.0, 89.0, 1.0),
		("zoom", "Distance", 0.2, 6.0, 0.05),
		("fov", "Lens (field of view)", 5.0, 90.0, 1.0),
		("Model", "", 0, 0, 0),
		("turret_yaw", "Turret direction (0 = as on the card)", -180.0, 180.0, 1.0),
		("gun_elevation", "Gun elevation (degrees, + = up)", -15.0, 60.0, 1.0),
		("Light", "", 0, 0, 0),
		("light_yaw", "Light direction (0 = as on the card)", -180.0, 180.0, 1.0),
		("light_energy", "Light strength", 0.0, 3.0, 0.05),
		("ambient", "Ambient light", 0.0, 2.0, 0.05),
		("exposure", "Exposure", 0.3, 3.0, 0.05),
		("Scene", "", 0, 0, 0),
		("spin_speed", "Turning speed", 2.0, 120.0, 1.0),
	};
	/// <summary>[fix key, label, min, max, step]: metres in the turret's own directions, degrees, x the lid cut</summary>
	private static readonly (string Key, string Label, double Min, double Max, double Step)[] COMMANDER_SLIDERS =
	{
		("forward", "Commander forward / back (m)", -1.5, 1.5, 0.01),
		("right", "Commander right / left (m)", -1.5, 1.5, 0.01),
		("up", "Commander up / down (m)", -1.0, 1.0, 0.01),
		("turn", "Commander turned (degrees, + = left)", -180.0, 180.0, 1.0),
		("lid", "Hole of the open hatch (x the lid)", 0.0, 2.5, 0.05),
	};
	private static readonly (string Key, string Text)[] CHECKS =
	{
		("card_angle", "Open every card at its picture's angle"),
		("card_turret", "Turret turned as on the card picture"),
		("shadows", "Shadows"),
		("ground", "Ground"),
		("card_sky", "The card picture's sky"),
		("card_grass", "Moss like the card pictures"),
		("grass_cards", "Grass cards (off = moss like the card pictures)"),
		("auto_rotate", "Turn slowly"),
		("wireframe", "Wireframe"),
	};
	/// <summary>[button, yaw, pitch] ("Card" = the card picture's own angle)</summary>
	private static readonly (string Name, double Yaw, double Pitch)[] ANGLES =
	{
		("Card", 0.0, 0.0),
		("Front", 0.0, 10.0),
		("Right", -90.0, 10.0),
		("Back", 180.0, 10.0),
		("Left", 90.0, 10.0),
		("Top", -90.0, 89.0),
	};

	public UnitData unit;
	public ModelView view;
	private readonly Dictionary<string, HSlider> _sliders = new();        // setting -> slider
	private readonly Dictionary<string, Label> _values = new();           // setting -> Label with the number
	private readonly Dictionary<string, CheckBox> _checks = new();
	private readonly Dictionary<string, ColorPickerButton> _colors = new();
	private Label _limits_label;                                           // the main gun's traverse / elevation limits

	private const string SLIDER_ROW = "res://scenes/setting_slider.tscn";
	private const string COLOUR_ROW = "res://scenes/setting_colour.tscn";

	public static ModelViewerDialog open(Node host, UnitData u)
	{
		var dlg = GD.Load<PackedScene>("res://scenes/model_viewer_dialog.tscn").Instantiate<ModelViewerDialog>();
		dlg.setup(u, host.GetViewport().GetVisibleRect().Size);
		(host.IsInsideTree() ? host.GetTree().Root : host).AddChild(dlg);
		dlg.PopupCentered();
		UIUtil.settle_popup(dlg);
		return dlg;
	}

	public ModelViewerDialog setup(UnitData u, Vector2 room)
	{
		unit = u;
		Title = Lang.Fill(Lang.T("3D model - %s"), u.display_name);
		Confirmed += QueueFree;
		Canceled += QueueFree;
		GetNode<HBoxContainer>("%Body").CustomMinimumSize = new Vector2((float)Math.Min(1400.0, room.X - 80.0),
				(float)Math.Min(760.0, room.Y - 140.0));
		view = new ModelView().setup(u.id.ToString());
		view.SetAnchorsPreset(Control.LayoutPreset.FullRect);          // anchored in a plain Control: see ModelView.framed
		GetNode<Control>("%ViewHolder").AddChild(view);
		var side = GetNode<VBoxContainer>("%Side");
		_build_settings(side);
		view.settings_applied += _sync;
		view.model_loaded += _ => _sync();                                // the gun limits come with the model
		_sync();
		return this;
	}

	private void _build_settings(VBoxContainer side)
	{
		OptionButton picker = ModelView.team_picker(view);
		if (picker != null)                          // infantry card: its team options, each on its own base
		{
			side.AddChild(UIUtil.bold_label("Team", 14, AppTheme.INK, HorizontalAlignment.Left));
			UIUtil.narrow(picker, 300.0);
			side.AddChild(picker);
		}
		side.AddChild(UIUtil.bold_label("Quick angles", 14, AppTheme.INK, HorizontalAlignment.Left));
		var angles = new HFlowContainer();
		foreach (var a in ANGLES)
		{
			if (a.Name == "Card")
				angles.AddChild(CardActions.button("Card", () => view.use_card_angle(true)));
			else
			{
				double yaw = a.Yaw, pitch = a.Pitch;
				angles.AddChild(CardActions.button(a.Name, () => _set_angle(yaw, pitch)));
			}
		}
		side.AddChild(angles);
		foreach (var s in SLIDERS)
		{
			string key = s.Key;
			if (s.Label == "")
			{
				side.AddChild(UIUtil.bold_label(key, 14, AppTheme.INK, HorizontalAlignment.Left));
				if (key == "Scene")
				{
					_add_checks(side);
					_add_color(side, "sky_top", "Sky colour (top)");
					_add_color(side, "sky_horizon", "Sky colour (horizon)");
					_add_color(side, "ground_color", "Ground colour");
				}
				continue;
			}
			VBoxContainer row = _slider_row(side, s);
			var val = row.GetNode<Label>("%Value");
			var sl = row.GetNode<HSlider>("%Slider");
			sl.ValueChanged += v => _on_slider(v, key);
			sl.DragEnded += _ => ModelView.save();
			_sliders[key] = sl;
			_values[key] = val;
			if (key == "gun_elevation")                 // the real vehicle's limits (the model stops there)
			{
				_limits_label = UIUtil.wrap_label(UIUtil.label("", UIUtil.MUTED), 300.0);
				side.AddChild(_limits_label);
			}
		}
		if (CardModels.has_commander(unit.id.ToString()))
			_add_commander(side);
		side.AddChild(new HSeparator());
		// two even columns: a flow row in the scrolled side panel took its height from an older width, and the
		// wrapped buttons ran over the text below it
		var grid = new GridContainer();
		grid.Columns = 2;
		grid.AddThemeConstantOverride("h_separation", 4);
		grid.AddThemeConstantOverride("v_separation", 4);
		foreach (Button b in new[] { CardActions.button("Centre the model", () => view.recentre()),
				CardActions.button("Reset all settings", () =>
				{
					ModelView.reset_all();
					view.use_card_angle(true);
					ModelView.reload_all();
				}) })
		{
			b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			b.ClipText = true;
			grid.AddChild(b);
		}
		side.AddChild(grid);
		// the window's actions beside its Close button (like the card window)
		Button ok = GetOkButton();
		int at = ok.GetIndex();
		Button printing = CardActions.button("Export 3D print...", () => { });
		printing.TooltipText = "The 3D models for printing in a .zip: vehicle + bases (.3mf), each infantryman (.obj)";
		printing.Pressed += () => PrintExport.ask_and_export(this, unit, printing);
		foreach (Button b in new[] { CardActions.button("Save picture...", _on_save_picture), printing })
		{
			b.FocusMode = Control.FocusModeEnum.None;
			ok.GetParent().AddChild(b);
			ok.GetParent().MoveChild(b, at);
			at += 1;
		}
		side.AddChild(UIUtil.wrap_label(UIUtil.label("The settings are kept for every card and also used by the small 3D view in the card window.", UIUtil.MUTED), 300.0));
	}

	private static string _fix_text(string key, double value) =>
			key == "turn" ? Lang.Fill("%d°", GdMath.Round(value)) : Lang.Fill("%.2f", value);

	/// <summary>HQ cards: the commander in his hatch is placed automatically; these move him by hand where that went wrong
	/// (CardModels.set_commander_fix: kept for every HQ card of this vehicle model, the lid cut follows him).</summary>
	private void _add_commander(VBoxContainer side)
	{
		string id = unit.id.ToString();
		side.AddChild(UIUtil.bold_label("Commander", 14, AppTheme.INK, HorizontalAlignment.Left));
		CheckBox show_cb = UIUtil.check("Commander in the hatch", CardModels.commander_fix(id)["show"].AsBool());
		side.AddChild(show_cb);
		var sliders = new Dictionary<string, HSlider>();
		var labels = new Dictionary<string, Label>();
		void change(string key, Variant value, bool store)
		{
			GDict fix = CardModels.commander_fix(id);
			fix[key] = value;
			CardModels.set_commander_fix(id, fix, store);
			ModelView.refit_commanders();
			if (labels.TryGetValue(key, out Label l))
				l.Text = _fix_text(key, value.AsDouble());
		}
		show_cb.Toggled += on => change("show", on, true);
		foreach (var s in COMMANDER_SLIDERS)
		{
			string key = s.Key;
			VBoxContainer row = _slider_row(side, s);
			var val = row.GetNode<Label>("%Value");
			var sl = row.GetNode<HSlider>("%Slider");
			sl.Value = CardModels.commander_fix(id)[key].AsDouble();
			val.Text = _fix_text(key, sl.Value);
			sl.ValueChanged += v => change(key, v, false);     // saved when let go
			sl.DragEnded += _ => change(key, sl.Value, true);
			sliders[key] = sl;
			labels[key] = val;
		}
		side.AddChild(CardActions.button("Commander back to the automatic place", () =>
		{
			GDict start = CardModels.commander_fix_default();
			CardModels.set_commander_fix(id, start.Duplicate(), true);
			foreach (var kv in sliders)
			{
				kv.Value.SetValueNoSignal(start[kv.Key].AsDouble());
				labels[kv.Key].Text = kv.Key == "turn" ? Lang.Fill("%d°", 0) : Lang.Fill("%.2f", start[kv.Key].AsDouble());
			}
			show_cb.SetPressedNoSignal(true);
			ModelView.refit_commanders();
		}));
		side.AddChild(UIUtil.wrap_label(UIUtil.label("Kept for every HQ card with this vehicle model.", UIUtil.MUTED), 300.0));
	}

	private void _add_checks(VBoxContainer side)
	{
		foreach (var c in CHECKS)
		{
			string key = c.Key;
			CheckBox cb = UIUtil.check(c.Text, ModelView.setting(key).AsBool());
			cb.Toggled += on =>
			{
				ModelView.set_setting(key, on, true);      // card_turret: turned live by apply_settings
				if (key == "card_angle" && on)
					view.use_card_angle(true);
			};
			side.AddChild(cb);
			_checks[key] = cb;
		}
	}

	private void _add_color(VBoxContainer side, string key, string text)
	{
		var h = GD.Load<PackedScene>(COLOUR_ROW).Instantiate<HBoxContainer>();     // scenes/setting_colour.tscn
		h.GetNode<Label>("%SettingName").Text = text;
		var picker = h.GetNode<ColorPickerButton>("%Picker");
		picker.Color = ModelView.setting(key).AsColor();
		picker.ColorChanged += c => ModelView.set_setting(key, c, false);
		picker.PopupClosed += ModelView.save;
		side.AddChild(h);
		_colors[key] = picker;
	}

	/// <summary>A setting's name, its number and its slider (scenes/setting_slider.tscn), added to `side`.</summary>
	private static VBoxContainer _slider_row(VBoxContainer side, (string Key, string Label, double Min, double Max, double Step) s)
	{
		var row = GD.Load<PackedScene>(SLIDER_ROW).Instantiate<VBoxContainer>();
		row.GetNode<Label>("%SettingName").Text = s.Label;
		var sl = row.GetNode<HSlider>("%Slider");
		sl.MinValue = s.Min;
		sl.MaxValue = s.Max;
		sl.Step = s.Step;
		side.AddChild(row);
		return row;
	}

	private static void _on_slider(double value, string key) => ModelView.set_setting(key, value, false);   // saved when let go

	private static void _set_angle(double yaw, double pitch)
	{
		ModelView.set_setting("yaw", yaw, false);
		ModelView.set_setting("pitch", pitch, true);
	}

	/// <summary>Shows the current settings (they also change when the model is turned with the mouse).</summary>
	private void _sync()
	{
		foreach (var kv in _sliders)
		{
			double v = ModelView.setting(kv.Key).AsDouble();
			kv.Value.SetValueNoSignal(v);
			_values[kv.Key].Text = kv.Value.Step >= 1.0 ? Lang.Fill("%d", GdMath.Round(v)) : Lang.Fill("%.2f", v);
		}
		foreach (var kv in _checks)
			kv.Value.SetPressedNoSignal(ModelView.setting(kv.Key).AsBool());
		foreach (var kv in _colors)
			kv.Value.Color = ModelView.setting(kv.Key).AsColor();
		if (_limits_label != null)
			_limits_label.Text = limits_text(view.gun_limits());
	}

	/// <summary>"Traverse 360 deg, gun -10 to +20 deg" for the model's gun limits ("" without them).</summary>
	public static string limits_text(GDict lim)
	{
		if (lim.Count == 0)
			return "";
		GArray y = lim.TryGetValue("yaw", out Variant yv) ? yv.AsGodotArray() : new GArray { -180.0, 180.0 };
		GArray p = lim.TryGetValue("pitch", out Variant pv) ? pv.AsGodotArray() : new GArray { 0.0, 0.0 };
		double y0 = y[0].AsDouble(), y1 = y[1].AsDouble();
		string trav = y1 - y0 >= 360.0 ? "360°"
				: (Math.Abs(y1 - y0) < 0.00001 ? "fixed" : Lang.Fill("%d° to %d°", GdMath.Round(y0), GdMath.Round(y1)));
		return Lang.Fill(Lang.T("Real vehicle: traverse %s, gun %+d° to %+d°%s"), trav, GdMath.Round(p[0].AsDouble()),
				GdMath.Round(p[1].AsDouble()), lim.ContainsKey("table") ? Lang.T(" (less over the hull)") : "");
	}

	private void _on_save_picture()
	{
		Image img = view.snapshot();
		if (img == null || img.IsEmpty())
			return;
		CardActions.file_dialog(this, "Save picture", new[] { "*.png ; PNG pictures" }, true, unit.id + "_3d.png", path =>
		{
			if (!path.ToLower().EndsWith(".png", StringComparison.Ordinal))
				path += ".png";
			Error err = img.SavePng(path);
			if (err != Error.Ok)
				UIUtil.message(this, "Save picture", Lang.Fill(Lang.T("Could not save the picture (error %d)."), (long)err));
		});
	}
}
