class_name ModelViewerDialog
extends AcceptDialog
## Big window with a card's 3D model (ModelView) and every view setting beside it: camera angle (with quick angles),
## height, distance, lens, the light, shadows, ground, colours, slow turning, wireframe, and Save picture.
## Settings are shared with the small view in the card window and kept between runs (ModelView.set_setting).
## Use: ModelViewerDialog.open(host, unit)

const SLIDERS := [
	# [setting, label, min, max, step]
	["Camera", "", 0, 0, 0],
	["yaw", "Angle around the model", -180.0, 180.0, 1.0],
	["pitch", "Camera height", -30.0, 89.0, 1.0],
	["zoom", "Distance", 0.2, 6.0, 0.05],
	["fov", "Lens (field of view)", 5.0, 90.0, 1.0],
	["Model", "", 0, 0, 0],
	["turret_yaw", "Turret direction (0 = as on the card)", -180.0, 180.0, 1.0],
	["gun_elevation", "Gun elevation (degrees, + = up)", -15.0, 60.0, 1.0],
	["Light", "", 0, 0, 0],
	["light_yaw", "Light direction (0 = as on the card)", -180.0, 180.0, 1.0],
	["light_energy", "Light strength", 0.0, 3.0, 0.05],
	["ambient", "Ambient light", 0.0, 2.0, 0.05],
	["exposure", "Exposure", 0.3, 3.0, 0.05],
	["Scene", "", 0, 0, 0],
	["spin_speed", "Turning speed", 2.0, 120.0, 1.0],
]
const COMMANDER_SLIDERS := [
	# [fix key, label, min, max, step]: metres in the turret's own directions, degrees, x the lid cut
	["forward", "Commander forward / back (m)", -1.5, 1.5, 0.01],
	["right", "Commander right / left (m)", -1.5, 1.5, 0.01],
	["up", "Commander up / down (m)", -1.0, 1.0, 0.01],
	["turn", "Commander turned (degrees, + = left)", -180.0, 180.0, 1.0],
	["lid", "Hole of the open hatch (x the lid)", 0.0, 2.5, 0.05],
]
const CHECKS := [
	["card_angle", "Open every card at its picture's angle"],
	["card_turret", "Turret turned as on the card picture"],
	["shadows", "Shadows"],
	["ground", "Ground"],
	["card_sky", "The card picture's sky"],
	["card_grass", "Moss like the card pictures"],
	["grass_cards", "Grass cards (off = moss like the card pictures)"],
	["auto_rotate", "Turn slowly"],
	["wireframe", "Wireframe"],
]
const ANGLES := [
	# [button, yaw, pitch] ("Card" = the card picture's own angle)
	["Card", 0.0, 0.0],
	["Front", 0.0, 10.0],
	["Right", -90.0, 10.0],
	["Back", 180.0, 10.0],
	["Left", 90.0, 10.0],
	["Top", -90.0, 89.0],
]

var unit: UnitData
var view: ModelView
var _sliders: Dictionary = {}           # setting -> HSlider
var _values: Dictionary = {}            # setting -> Label with the number
var _checks: Dictionary = {}            # setting -> CheckBox
var _colors: Dictionary = {}            # setting -> ColorPickerButton
var _limits_label: Label                # the main gun's traverse / elevation limits


static func open(host: Node, u: UnitData) -> ModelViewerDialog:
	var dlg: ModelViewerDialog = ModelViewerDialog.new()
	dlg.setup(u, host.get_viewport().get_visible_rect().size)
	(host.get_tree().root if host.is_inside_tree() else host).add_child(dlg)
	dlg.popup_centered()
	UIUtil.settle_popup(dlg)
	return dlg


func setup(u: UnitData, room: Vector2) -> ModelViewerDialog:
	unit = u
	title = Lang.t("3D model - %s") % u.display_name
	ok_button_text = "Close"
	confirmed.connect(queue_free)
	canceled.connect(queue_free)
	var body: HBoxContainer = UIUtil.hbox(10)
	body.custom_minimum_size = Vector2(minf(1400.0, room.x - 80.0), minf(760.0, room.y - 140.0))
	add_child(body)
	var left: VBoxContainer = UIUtil.vbox(4)
	UIUtil.expand(left, true, true)
	body.add_child(left)
	view = ModelView.new().setup(String(u.id))
	left.add_child(ModelView.framed(view))
	var hint: Label = UIUtil.label("Drag to turn, right-drag to move, wheel to zoom, double-click to centre. Click a soldier, then click him again to change his model or pose.", UIUtil.MUTED)
	hint.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS    # one line: no wrapping (see UIUtil.settle_popup)
	hint.custom_minimum_size = Vector2(200, 0)
	left.add_child(hint)
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.custom_minimum_size = Vector2(330, 0)
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(scroll)
	var side: VBoxContainer = UIUtil.vbox(6)
	side.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(side)
	_build_settings(side)
	view.settings_applied.connect(_sync)
	view.model_loaded.connect(func(_ok: bool) -> void: _sync())     # the gun limits come with the model
	_sync()
	return self


func _build_settings(side: VBoxContainer) -> void:
	var picker: OptionButton = ModelView.team_picker(view)
	if picker != null:                          # infantry card: its team options, each on its own base
		side.add_child(UIUtil.bold_label("Team", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
		UIUtil.narrow(picker, 300.0)
		side.add_child(picker)
	side.add_child(UIUtil.bold_label("Quick angles", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	var angles: HFlowContainer = HFlowContainer.new()
	for a: Array in ANGLES:
		if String(a[0]) == "Card":
			angles.add_child(UIUtil.button("Card", func() -> void: view.use_card_angle()))
		else:
			angles.add_child(UIUtil.button(String(a[0]), _set_angle.bind(float(a[1]), float(a[2]))))
	side.add_child(angles)
	for s: Array in SLIDERS:
		var key: String = s[0]
		if String(s[1]) == "":
			side.add_child(UIUtil.bold_label(key, 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
			if key == "Scene":
				_add_checks(side)
				_add_color(side, "sky_top", "Sky colour (top)")
				_add_color(side, "sky_horizon", "Sky colour (horizon)")
				_add_color(side, "ground_color", "Ground colour")
			continue
		var head: HBoxContainer = UIUtil.hbox(4)
		var name_l: Label = UIUtil.label(String(s[1]))
		name_l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		head.add_child(name_l)
		var val: Label = UIUtil.label("")
		head.add_child(val)
		side.add_child(head)
		var sl: HSlider = HSlider.new()
		sl.min_value = float(s[2])
		sl.max_value = float(s[3])
		sl.step = float(s[4])
		sl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		sl.value_changed.connect(_on_slider.bind(key))
		sl.drag_ended.connect(func(_changed: bool) -> void: ModelView.save())
		side.add_child(sl)
		_sliders[key] = sl
		_values[key] = val
		if key == "gun_elevation":                 # the real vehicle's limits (the model stops there)
			_limits_label = UIUtil.wrap_label(UIUtil.label("", UIUtil.MUTED), 300.0)
			side.add_child(_limits_label)
	if CardModels.has_commander(String(unit.id)):
		_add_commander(side)
	side.add_child(HSeparator.new())
	# two even columns: a flow row in the scrolled side panel took its height from an older width, and the
	# wrapped buttons ran over the text below it
	var row: GridContainer = GridContainer.new()
	row.columns = 2
	row.add_theme_constant_override("h_separation", 4)
	row.add_theme_constant_override("v_separation", 4)
	for b: Button in [UIUtil.button("Centre the model", func() -> void: view.recentre()),
			UIUtil.button("Reset all settings", func() -> void:
				ModelView.reset_all()
				view.use_card_angle()
				ModelView.reload_all())]:
		b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		b.clip_text = true
		row.add_child(b)
	side.add_child(row)
	# the window's actions beside its Close button (like the card window)
	var ok: Button = get_ok_button()
	var at: int = ok.get_index()
	var printing: Button = UIUtil.button("Export 3D print...", func() -> void: pass)
	printing.tooltip_text = "The 3D models for printing in a .zip: vehicle + bases (.3mf), each infantryman (.obj)"
	printing.pressed.connect(func() -> void: PrintExport.ask_and_export(self, unit, printing))
	for b: Button in [UIUtil.button("Save picture...", _on_save_picture), printing]:
		b.focus_mode = Control.FOCUS_NONE
		ok.get_parent().add_child(b)
		ok.get_parent().move_child(b, at)
		at += 1
	side.add_child(UIUtil.wrap_label(UIUtil.label("The settings are kept for every card and also used by the small 3D view in the card window.", UIUtil.MUTED), 300.0))


## HQ cards: the commander in his hatch is placed automatically; these move him by hand where that went wrong
## (CardModels.set_commander_fix: kept for every HQ card of this vehicle model, the lid cut follows him).
func _add_commander(side: VBoxContainer) -> void:
	var id: String = String(unit.id)
	side.add_child(UIUtil.bold_label("Commander", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	var show_cb: CheckBox = UIUtil.check("Commander in the hatch", bool(CardModels.commander_fix(id)["show"]))
	side.add_child(show_cb)
	var sliders: Dictionary = {}
	var labels: Dictionary = {}
	var change: Callable = func(key: String, value: Variant, store: bool) -> void:
		var fix: Dictionary = CardModels.commander_fix(id)
		fix[key] = value
		CardModels.set_commander_fix(id, fix, store)
		ModelView.refit_commanders()
		if labels.has(key):
			(labels[key] as Label).text = ("%d°" % roundi(float(value))) if key == "turn" else ("%.2f" % float(value))
	show_cb.toggled.connect(func(on: bool) -> void: change.call("show", on, true))
	for s: Array in COMMANDER_SLIDERS:
		var key: String = s[0]
		var head: HBoxContainer = UIUtil.hbox(4)
		var name_l: Label = UIUtil.label(String(s[1]))
		name_l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		head.add_child(name_l)
		var val: Label = UIUtil.label("")
		head.add_child(val)
		side.add_child(head)
		var sl: HSlider = HSlider.new()
		sl.min_value = float(s[2])
		sl.max_value = float(s[3])
		sl.step = float(s[4])
		sl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		sl.value = float(CardModels.commander_fix(id)[key])
		val.text = ("%d°" % roundi(sl.value)) if key == "turn" else ("%.2f" % sl.value)
		sl.value_changed.connect(func(v: float) -> void: change.call(key, v, false))     # saved when let go
		sl.drag_ended.connect(func(_c: bool) -> void: change.call(key, sl.value, true))
		side.add_child(sl)
		sliders[key] = sl
		labels[key] = val
	side.add_child(UIUtil.button("Commander back to the automatic place", func() -> void:
		CardModels.set_commander_fix(id, CardModels.COMMANDER_FIX.duplicate())
		for k: String in sliders:
			(sliders[k] as HSlider).set_value_no_signal(float(CardModels.COMMANDER_FIX[k]))
			(labels[k] as Label).text = ("%d°" % 0) if k == "turn" else ("%.2f" % float(CardModels.COMMANDER_FIX[k]))
		show_cb.set_pressed_no_signal(true)
		ModelView.refit_commanders()))
	side.add_child(UIUtil.wrap_label(UIUtil.label("Kept for every HQ card with this vehicle model.", UIUtil.MUTED), 300.0))


func _add_checks(side: VBoxContainer) -> void:
	for c: Array in CHECKS:
		var cb: CheckBox = UIUtil.check(String(c[1]), bool(ModelView.setting(String(c[0]))))
		cb.toggled.connect(func(on: bool) -> void:
			ModelView.set_setting(String(c[0]), on)      # card_turret: turned live by apply_settings
			if String(c[0]) == "card_angle" and on:
				view.use_card_angle())
		side.add_child(cb)
		_checks[c[0]] = cb


func _add_color(side: VBoxContainer, key: String, text: String) -> void:
	var h: HBoxContainer = UIUtil.hbox(6)
	var l: Label = UIUtil.label(text)
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(l)
	var picker: ColorPickerButton = ColorPickerButton.new()
	picker.edit_alpha = false
	picker.custom_minimum_size = Vector2(70, 26)
	picker.color = ModelView.setting(key)
	picker.color_changed.connect(func(c: Color) -> void: ModelView.set_setting(key, c, false))
	picker.popup_closed.connect(func() -> void: ModelView.save())
	h.add_child(picker)
	side.add_child(h)
	_colors[key] = picker


func _on_slider(value: float, key: String) -> void:
	ModelView.set_setting(key, value, false)     # saved when the slider is let go


func _set_angle(yaw: float, pitch: float) -> void:
	ModelView.set_setting("yaw", yaw, false)
	ModelView.set_setting("pitch", pitch)


## Shows the current settings (they also change when the model is turned with the mouse).
func _sync() -> void:
	for key: String in _sliders:
		var v: float = float(ModelView.setting(key))
		(_sliders[key] as HSlider).set_value_no_signal(v)
		var step: float = (_sliders[key] as HSlider).step
		(_values[key] as Label).text = ("%d" % roundi(v)) if step >= 1.0 else ("%.2f" % v)
	for key: String in _checks:
		(_checks[key] as CheckBox).set_pressed_no_signal(bool(ModelView.setting(key)))
	for key: String in _colors:
		(_colors[key] as ColorPickerButton).color = ModelView.setting(key)
	if _limits_label != null:
		_limits_label.text = limits_text(view.gun_limits())


## "Traverse 360 deg, gun -10 to +20 deg" for the model's gun limits ("" without them).
static func limits_text(lim: Dictionary) -> String:
	if lim.is_empty():
		return ""
	var y: Array = lim.get("yaw", [-180.0, 180.0])
	var p: Array = lim.get("pitch", [0.0, 0.0])
	var trav: String = "360°" if float(y[1]) - float(y[0]) >= 360.0 else \
			("fixed" if is_zero_approx(float(y[1]) - float(y[0])) else "%d° to %d°" % [roundi(float(y[0])), roundi(float(y[1]))])
	return Lang.t("Real vehicle: traverse %s, gun %+d° to %+d°%s") % [trav, roundi(float(p[0])), roundi(float(p[1])),
			Lang.t(" (less over the hull)") if lim.has("table") else ""]


func _on_save_picture() -> void:
	var img: Image = view.snapshot()
	if img == null or img.is_empty():
		return
	UIUtil.file_dialog(self, "Save picture", ["*.png ; PNG pictures"], true, "%s_3d.png" % String(unit.id),
			func(path: String) -> void:
				if not path.to_lower().ends_with(".png"):
					path += ".png"
				var err: Error = img.save_png(path)
				if err != OK:
					UIUtil.message(self, "Save picture", Lang.t("Could not save the picture (error %d).") % err))
