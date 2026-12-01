class_name UnitSheet
extends PanelContainer
## A unit card laid out like the Team Yankee force-builder page:
##   - a coloured title bar,
##   - on the left the purchase options (points badges) and the upgrades,
##   - on the right the unit-type line, the picture, the red Courage / Skill pills, Is Hit On and the save
##     (or the Front / Side / Top armour box), the movement table and the weapons table.
## Special rules are clickable (see RulePopup). On a narrow window the options move under the card.
##
## Every box sits on the parchment picture (see Paper). With `selectable` the purchase options are radio rows
## (clicking one selects that unit size and emits option_chosen) and every upgrade is a check box with its points
## (a "+N each" upgrade also has an "x n" box; upgrades_changed is emitted). The army editor uses this.
##
## Use:  var sheet := UnitSheet.new().setup(unit, ArmyManager.use_dynamic_points)

signal option_chosen(index: int)
signal upgrades_changed

const RED := Color(0.745, 0.122, 0.141)
const PAPER := Color(1, 1, 1)
const ZEBRA := Color(0.933, 0.933, 0.933)
const INK := Color(0.07, 0.07, 0.07)
const GOLD := Color(0.88, 0.66, 0.05)
const CLEAR := Color(0, 0, 0, 0)
const NARROW_BELOW := 760.0

var unit: UnitData
var _color: Color = Color(0.4, 0.4, 0.4)
var _dynamic: bool = false
var _root: VBoxContainer
var _body: BoxContainer
var _options: Control
var _card: Control
var _narrow: bool = false
var _selectable: bool = false
var _selected_option: int = 0
var _option_rows: Array = []             # the frame of each option row
var _radios: Array = []
var _up_checks: Array = []               # selectable sheet: one CheckBox per upgrade
var _up_spins: Array = []                # ... and its "x n" SpinBox (null for one-off upgrades)
var _group: ButtonGroup = ButtonGroup.new()

static var _bold_font: FontVariation


## Colour of a nation's cards (the same as its tile in the grid; American green is the web page's).
static func color_for(nation: String) -> Color:
	return CardTile.nation_color_for(nation)


static func _bold() -> Font:
	if _bold_font == null:
		_bold_font = FontVariation.new()
		_bold_font.base_font = ThemeDB.fallback_font
		_bold_font.variation_embolden = 0.9
	return _bold_font


func setup(u: UnitData, dynamic: bool = false, selectable: bool = false, option_index: int = 0) -> UnitSheet:
	unit = u
	_dynamic = dynamic
	_selectable = selectable and not u.options.is_empty()
	_selected_option = clampi(option_index, 0, maxi(u.options.size() - 1, 0))
	_color = color_for(u.nation)
	var page: MarginContainer = UIUtil.round_holder(self, 10, 10, 10, Color(0.97, 0.96, 0.93))     # rounded parchment page
	_root = UIUtil.vbox(8)
	page.add_child(_root)
	_root.add_child(_heading())
	_body = BoxContainer.new()
	_body.add_theme_constant_override("separation", 12)
	_root.add_child(_body)
	_options = _options_panel()
	_card = _card_column()
	_options.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_options.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
	_options.size_flags_stretch_ratio = 4.0
	_card.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_card.size_flags_stretch_ratio = 6.0
	_body.add_child(_options)
	_body.add_child(_card)
	resized.connect(func() -> void: set_narrow(size.x < NARROW_BELOW))
	_apply_option_styles()
	return self


## Index of the highlighted option (0 when the sheet is not selectable).
func selected_option() -> int:
	return _selected_option


func select_option(index: int) -> void:
	if index < 0 or index >= _option_rows.size():
		return
	_selected_option = index
	_apply_option_styles()
	_update_upgrade_limits()


## {upgrade index: how many} of the ticked upgrades (selectable sheets only).
func chosen_upgrades() -> Dictionary:
	var out: Dictionary = {}
	for i in _up_checks.size():
		if (_up_checks[i] as CheckBox).button_pressed:
			var spin: SpinBox = _up_spins[i]
			out[i] = int(spin.value) if spin != null else 1
	return out


## Ticks the given upgrades ({index: how many}) and un-ticks the others.
func set_upgrades(ups: Dictionary) -> void:
	_update_upgrade_limits()
	for i in _up_checks.size():
		var on: bool = ups.has(i)
		(_up_checks[i] as CheckBox).set_pressed_no_signal(on)
		var spin: SpinBox = _up_spins[i]
		if spin != null and on:
			spin.set_value_no_signal(clampf(float(ups[i]), spin.min_value, spin.max_value))


## The "x n" boxes cannot go above what the chosen size allows ("up to 2", or one per model).
func _update_upgrade_limits() -> void:
	var o: UnitOption = unit.get_option(_selected_option)
	var models: int = o.models if o != null else 1
	for i in _up_spins.size():
		var spin: SpinBox = _up_spins[i]
		if spin == null:
			continue
		var was_max: bool = spin.value >= spin.max_value
		spin.max_value = unit.upgrade_limit(i, models)
		spin.set_value_no_signal(spin.max_value if was_max else minf(spin.value, spin.max_value))


## Narrow: the card first, the options underneath it. Wide: options left, card right (as on the web page).
func set_narrow(narrow: bool) -> void:
	if narrow == _narrow or _body == null:
		return
	_narrow = narrow
	_body.vertical = narrow
	_body.move_child(_card, 0 if narrow else 1)


# ------------------------------------------------------------------ small builders

func _style(bg: Color, border: Color = CLEAR, border_w: int = 0, radius: int = 6, margin_h: int = 4, margin_v: int = 2) -> StyleBoxFlat:
	var s: StyleBoxFlat = StyleBoxFlat.new()
	s.bg_color = bg
	s.border_color = border
	s.set_border_width_all(border_w)
	s.set_corner_radius_all(radius)
	s.content_margin_left = margin_h + border_w
	s.content_margin_right = margin_h + border_w
	s.content_margin_top = margin_v + border_w
	s.content_margin_bottom = margin_v + border_w
	return s


func _panel(style: StyleBox, child: Control = null) -> PanelContainer:
	var p: PanelContainer = PanelContainer.new()
	p.add_theme_stylebox_override("panel", style)
	if child != null:
		p.add_child(child)
	return p


## Parchment box with a nation-coloured frame.
## Its content is cut to the rounded shape, so pictures and tables get rounded corners too.
func _framed(child: Control, radius: int = 8, margin_h: int = 4, margin_v: int = 2, border: int = 2) -> PanelContainer:
	return UIUtil.paper_frame(child, _color, radius, margin_h, margin_v, border)


func _label(text: String, font_size: int = 13, color: Color = INK, bold: bool = false,
		align: HorizontalAlignment = HORIZONTAL_ALIGNMENT_CENTER) -> Label:
	var l: Label = Label.new()
	l.text = text
	l.horizontal_alignment = align
	l.add_theme_font_size_override("font_size", font_size)
	l.add_theme_color_override("font_color", color)
	if bold:
		l.add_theme_font_override("font", _bold())
	return l


func _wrap(l: Label, min_width: float = 80.0) -> Label:
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size = Vector2(min_width, 0)
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	return l


func _rich(bbcode: String, font_size: int, centered: bool) -> RichTextLabel:
	var r: RichTextLabel = RichTextLabel.new()
	r.bbcode_enabled = true
	r.fit_content = true
	r.scroll_active = false
	r.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	r.custom_minimum_size = Vector2(70, 0)
	r.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	r.add_theme_color_override("default_color", INK)
	for key in ["normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size"]:
		r.add_theme_font_size_override(key, font_size)
	r.text = ("[center]%s[/center]" % bbcode) if centered else bbcode
	RulePopup.connect_label(r)
	return r


## A cell of a table: the grid behind the cells is the nation colour, so a 1px gap draws the coloured lines.
func _cell(content: Control, bg: Color, expand: bool = false) -> PanelContainer:
	var style: StyleBox = _style(bg, CLEAR, 0, 0, 4, 2)
	if bg == PAPER:
		style = Paper.style(Color.WHITE, 4, 2)
	elif bg == ZEBRA:
		style = Paper.style(Color(0.88, 0.87, 0.84), 4, 2)
	var p: PanelContainer = _panel(style, content)
	if expand:
		p.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	return p


func _table_frame(grid: GridContainer) -> PanelContainer:
	grid.add_theme_constant_override("h_separation", 1)
	grid.add_theme_constant_override("v_separation", 1)
	return UIUtil.paper_frame(grid, _color, 8, 2, 2, 2, Color.WHITE, _color)      # the colour shows through the 1px gaps; the margin keeps the square cells inside the rounded corners


func _head(text: String, expand: bool) -> PanelContainer:
	return _cell(_label(text.to_upper(), 11, Color.WHITE, true), _color, expand)


# ------------------------------------------------------------------ title bar

func _heading() -> Control:
	var v: VBoxContainer = UIUtil.vbox(0)
	v.add_child(_label("TEAM YANKEE", 12, Color(1, 1, 1, 0.85)))
	v.add_child(_label(unit.display_name.to_upper(), 26, Color.WHITE, true))
	v.add_child(_label("%s  -  %s" % [String(unit.id), RulesDB.nation_label(unit.nation)], 12, Color(1, 1, 1, 0.7)))
	var icon: Texture2D = PrintAssets.emblem_icon(unit.nation, 128)     # the nation's emblem on both sides, as printed
	var right: Texture2D = PrintAssets.hq_icon(128) if unit.is_hq() else null   # HQ cards: the HQ emblem on the right
	if right == null:
		right = icon
	if icon == null and right == null:
		return _panel(_style(_color, CLEAR, 0, 10, 8, 6), v)
	var h: HBoxContainer = UIUtil.hbox(10)
	if icon != null:
		h.add_child(UIUtil.emblem_rect(icon, 60))
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(v)
	h.add_child(UIUtil.emblem_rect(right, 60))
	return _panel(_style(_color, CLEAR, 0, 10, 8, 6), h)


# ------------------------------------------------------------------ left: options

func _options_panel() -> Control:
	var v: VBoxContainer = UIUtil.vbox(4)
	var outer: PanelContainer = _framed(v, 10, 4, 4)
	v.add_child(_label(unit.display_name.to_upper(), 16, INK, true))
	if unit.is_attachment:
		v.add_child(_wrap(_label("Attachment: not bought on its own.", 12, Color(0.5, 0.3, 0.0), false)))
	elif _selectable:
		v.add_child(_wrap(_label("Click the size you want and tick the upgrades you want.", 11, Color(0.35, 0.35, 0.35), false)))
	for i in unit.options.size():
		v.add_child(_option_row(unit.options[i], i))
	if not unit.upgrades.is_empty():
		v.add_child(_label("OPTIONS", 14, INK, true, HORIZONTAL_ALIGNMENT_LEFT))
		for i in unit.upgrades.size():
			var up: Dictionary = unit.upgrades[i]
			var suffix: String = "  (%s)" % unit.upgrade_price_text(i)
			var text: Label = _wrap(_label("%s%s%s" % ["" if _selectable else "- ", str(up.get("text", "")), suffix], 12, INK, false, HORIZONTAL_ALIGNMENT_LEFT), 120.0)
			if _selectable:
				v.add_child(_upgrade_row(i, text, unit.upgrade_kind(i) == "choice"))
			else:
				v.add_child(text)
		_update_upgrade_limits()
	if not unit.notes.is_empty():
		v.add_child(_label("NOTES", 14, INK, true, HORIZONTAL_ALIGNMENT_LEFT))
		for n in unit.notes:
			v.add_child(_wrap(_label("- " + str(n), 12, INK, false, HORIZONTAL_ALIGNMENT_LEFT), 120.0))
	return outer


func _upgrade_row(index: int, text: Label, per_model: bool) -> Control:
	var row: HBoxContainer = UIUtil.hbox(6)
	var cb: CheckBox = CheckBox.new()
	cb.focus_mode = Control.FOCUS_NONE
	cb.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
	cb.toggled.connect(_on_upgrade_toggled)
	_up_checks.append(cb)
	row.add_child(cb)
	row.add_child(text)
	var spin: SpinBox = null
	if per_model:
		spin = UIUtil.spin(1, 1, 1)
		spin.prefix = "x "
		spin.tooltip_text = "How many of them"
		spin.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
		spin.value_changed.connect(_on_upgrade_qty_changed)
		row.add_child(spin)
	_up_spins.append(spin)
	return row


func _on_upgrade_toggled(_on: bool) -> void:
	upgrades_changed.emit()


func _on_upgrade_qty_changed(_v: float) -> void:
	upgrades_changed.emit()


func _option_row(o: UnitOption, index: int) -> Control:
	var lines: PackedStringArray = []
	if o.composition.is_empty():
		lines = o.label.split(" + ")
	else:
		for c in o.composition:
			var part: Dictionary = c
			lines.append("%dx %s" % [int(part.get("count", 1)), str(part.get("name", ""))])
	var row: HBoxContainer = UIUtil.hbox(6)
	if _selectable:
		var radio: CheckBox = CheckBox.new()
		radio.button_group = _group
		radio.focus_mode = Control.FOCUS_NONE
		radio.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		radio.toggled.connect(_on_radio_toggled.bind(index))
		_radios.append(radio)
		row.add_child(radio)
	row.add_child(_wrap(_label("\n".join(lines), 13, INK, true, HORIZONTAL_ALIGNMENT_LEFT), 120.0))
	var badge: PanelContainer = _panel(_style(_color, CLEAR, 0, 6, 8, 2),
			_label(Lang.t("%d POINTS") % o.cost(_dynamic), 12, Color.WHITE, true))
	badge.size_flags_vertical = Control.SIZE_SHRINK_END
	row.add_child(badge)
	var frame: PanelContainer = _framed(row, 7, 4, 3)
	if _selectable:
		frame.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
		frame.gui_input.connect(_on_row_input.bind(index))
	_option_rows.append(frame)
	return frame


func _on_radio_toggled(on: bool, index: int) -> void:
	if on:
		_choose(index)


func _on_row_input(event: InputEvent, index: int) -> void:
	var mb: InputEventMouseButton = event as InputEventMouseButton
	if mb != null and mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
		_choose(index)


func _choose(index: int) -> void:
	_selected_option = index
	_apply_option_styles()
	_update_upgrade_limits()
	option_chosen.emit(index)


## Gold, thicker frame and a ticked radio button on the chosen row.
func _apply_option_styles() -> void:
	for i in _option_rows.size():
		var chosen: bool = _selectable and i == _selected_option
		var frame: PanelContainer = _option_rows[i]
		var outline: Panel = frame.get_meta("border") as Panel
		outline.add_theme_stylebox_override("panel", UIUtil.border_style(GOLD if chosen else _color, 4 if chosen else 2, 7))
		if i < _radios.size():
			(_radios[i] as CheckBox).set_pressed_no_signal(chosen)


# ------------------------------------------------------------------ right: the card

func _card_column() -> Control:
	var v: VBoxContainer = UIUtil.vbox(8)
	var parts: PackedStringArray = [unit.unit_type.to_upper()]
	parts.append_array(_rule_links())
	v.add_child(_rich("[b]• %s •[/b]" % " • ".join(parts), 12, true))
	var top: HBoxContainer = UIUtil.hbox(8)
	top.add_child(_picture())
	var stats: VBoxContainer = UIUtil.vbox(6)
	stats.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	stats.add_child(_pills())
	stats.add_child(_armour_box() if unit.get("armour_front") != null else _hit_save_boxes())
	top.add_child(stats)
	v.add_child(top)
	v.add_child(_movement_table())
	v.add_child(_weapons_table())
	return v


func _rule_links() -> PackedStringArray:
	var out: PackedStringArray = []
	for r in unit.special_rules:
		out.append(RulesDB.link(r, unit.nation, true, true))
	return out


## The card's 3D model when it has one (CardModels; turned with the mouse), else its picture.
func _picture() -> Control:
	if ModelView.available() and CardModels.has_model(String(unit.id)):
		return _model_picture()
	return _flat_picture()


## The card picture (the default), and the live 3D model in its place once "3D model" is pressed (made then:
## nothing is loaded before). The buttons - "3D model" / "Picture", "Render picture", "Export 3D print..."
## (PrintExport), "3D view..." (ModelViewerDialog: bigger, with the camera / light settings) - go beside the
## window's Close button (_dock_buttons); without such a window (not shown in a dialog) they stay under the picture.
func _model_picture() -> Control:
	var id: String = String(unit.id)
	var stack: Control = Control.new()
	stack.custom_minimum_size = Vector2(260, 200)
	stack.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	stack.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var pic: TextureRect = TextureRect.new()                    # the card picture (shown first)
	pic.texture = CardImages.get_texture(id)
	pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	pic.set_anchors_preset(Control.PRESET_FULL_RECT)
	UIUtil.round_texture(pic, 6.0)
	stack.add_child(pic)
	var none: Label = _label("No picture yet", 12, Color(0.45, 0.45, 0.45))
	none.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	none.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	none.set_anchors_preset(Control.PRESET_FULL_RECT)
	none.visible = pic.texture == null
	stack.add_child(none)
	var column: VBoxContainer = UIUtil.vbox(4)
	column.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	column.add_child(stack)
	var bar: HFlowContainer = HFlowContainer.new()              # used only when there is no Close button to join
	bar.add_theme_constant_override("h_separation", 4)
	bar.add_theme_constant_override("v_separation", 4)
	bar.alignment = FlowContainer.ALIGNMENT_END
	var state: Dictionary = {"view": null, "picker": null}     # the 3D view and its team picker, made on demand
	var swap: Button = Button.new()
	swap.text = "3D model"
	swap.tooltip_text = "Show the card's 3D model instead of its picture (and back)"
	swap.focus_mode = Control.FOCUS_NONE
	swap.pressed.connect(func() -> void:
		var view: ModelView = state["view"]
		if view == null:                                       # first time: the live view (loads the model now)
			view = ModelView.new().setup(id)
			view.set_anchors_preset(Control.PRESET_FULL_RECT)   # anchored, not in a container: see ModelView.framed
			stack.add_child(view)
			state["view"] = view
			var picker: OptionButton = ModelView.team_picker(view)   # infantry: which team option is on the base
			if picker != null:
				UIUtil.narrow(picker, 0.0)
				picker.size_flags_horizontal = Control.SIZE_EXPAND_FILL
				column.add_child(picker)
				column.move_child(picker, 1)
				state["picker"] = picker
			view.visible = false
		var show_3d: bool = not view.visible
		view.visible = show_3d
		pic.visible = not show_3d
		none.visible = not show_3d and pic.texture == null
		if state["picker"] != null:
			(state["picker"] as Control).visible = show_3d
		swap.text = "Picture" if show_3d else "3D model")
	bar.add_child(swap)
	var render: Button = Button.new()
	render.text = "Render picture"
	render.tooltip_text = "Make the card's picture from its 3D model: the card's own camera angle, sky and ground, " \
			+ "with the turret, gun, team and soldiers as set now (replaces the card's current picture)"
	render.focus_mode = Control.FOCUS_NONE
	render.pressed.connect(func() -> void:
		var go: Callable = func() -> void: _render_picture(render, pic, none)
		if pic.texture != null:
			UIUtil.confirm(self, "Render picture", Lang.t("Replace the picture of %s with a new render of its 3D model?")
					% unit.display_name, "Replace", go)
		else:
			go.call())
	bar.add_child(render)
	var printing: Button = Button.new()
	printing.text = "Export 3D print..."
	printing.tooltip_text = "Save the 3D models (no paint) in a .zip named after the unit: the vehicle and the " \
			+ "infantry bases in a .3mf for filament printing, every different infantryman as an .obj for resin printing"
	printing.focus_mode = Control.FOCUS_NONE
	printing.pressed.connect(func() -> void: PrintExport.ask_and_export(self, unit, printing))
	bar.add_child(printing)
	var big: Button = Button.new()
	big.text = "3D view..."
	big.tooltip_text = "Bigger 3D view with the camera angle, light and other settings"
	big.focus_mode = Control.FOCUS_NONE
	big.pressed.connect(func() -> void: ModelViewerDialog.open(self, unit))
	bar.add_child(big)
	column.add_child(bar)
	_picture_bar = bar
	var holder: PanelContainer = _framed(column, 8, 2, 2)
	holder.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	return holder


var _picture_bar: HFlowContainer = null       # the picture buttons (moved beside the window's Close button)
var _docked: Array = []                       # those buttons while they are in the window's button row


func _notification(what: int) -> void:
	if what == NOTIFICATION_ENTER_TREE:
		_dock_buttons.call_deferred()
	elif what == NOTIFICATION_PREDELETE:
		_undock_buttons()


## Moves the picture buttons into the button row of the window the sheet is shown in, before its Close button.
func _dock_buttons() -> void:
	if _picture_bar == null or not is_instance_valid(_picture_bar) or not is_inside_tree() or not _docked.is_empty():
		return
	var dlg: AcceptDialog = null
	var n: Node = get_parent()
	while n != null:
		if n is AcceptDialog:
			dlg = n
			break
		n = n.get_parent()
	if dlg == null:
		return
	var ok: Button = dlg.get_ok_button()
	var row: Node = ok.get_parent()
	var at: int = ok.get_index()
	for b: Node in _picture_bar.get_children():
		_picture_bar.remove_child(b)
		row.add_child(b)
		row.move_child(b, at)
		at += 1
		_docked.append(b)
	_picture_bar.visible = false


## The buttons go with the sheet (the card window draws a new sheet for another card in the same window).
func _undock_buttons() -> void:
	for b: Variant in _docked:
		if is_instance_valid(b):
			(b as Node).queue_free()
	_docked.clear()


## "Render picture": renders the card picture from the 3D model (ModelView.render_picture), saves it as the card's
## picture (CardImages.set_image_data) and shows it in `pic`.
func _render_picture(button: Button, pic: TextureRect, none: Control) -> void:
	button.disabled = true
	button.text = "Rendering..."
	var id: String = String(unit.id)
	ModelView.render_picture(id, self, func(img: Image) -> void:
		if not is_instance_valid(button):
			if img != null:                          # the window was closed meanwhile: still keep the picture
				CardImages.set_image_data(id, img)
			return
		button.disabled = false
		button.text = "Render picture"
		var err: Error = CardImages.set_image_data(id, img) if img != null else ERR_CANT_CREATE
		if err != OK:
			UIUtil.message(self, "Render picture", Lang.t("Could not make the picture (error %d).") % err)
			return
		pic.texture = CardImages.get_texture(id)
		none.visible = pic.visible and pic.texture == null)


func _flat_picture() -> Control:
	var content: Control
	var tex: Texture2D = CardImages.get_texture(String(unit.id))
	if tex != null:
		var pic: TextureRect = TextureRect.new()
		pic.texture = tex
		pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		UIUtil.round_texture(pic, 6.0)
		content = pic
	else:
		content = _wrap(_label("No picture yet", 12, Color(0.45, 0.45, 0.45)), 60.0)
	var holder: PanelContainer = _framed(content, 8, 2, 2)      # the parchment shows behind the picture
	holder.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	holder.custom_minimum_size = Vector2(120, 150)
	return holder


func _pill_column(title: String, value: int, lines: Array) -> Control:
	var v: VBoxContainer = UIUtil.vbox(1)
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	v.add_child(_panel(_style(RED, CLEAR, 0, 8, 4, 2), _label("%s %s" % [title, CardView._stat(value)], 14, Color.WHITE, true)))
	for pair in lines:
		var p: Array = pair
		v.add_child(_label("%s %s" % [String(p[0]), CardView._stat(int(p[1]))], 11, INK, true))
	return v


func _pills() -> Control:
	var left_lines: Array = [["MORALE", unit.morale]]
	if unit.rally > 0:
		left_lines.append(["RALLY", unit.rally])
	if unit.remount > 0:
		left_lines.append(["REMOUNT", unit.remount])
	var h: HBoxContainer = UIUtil.hbox(2)
	h.add_child(_pill_column("COURAGE", unit.courage, left_lines))
	var skill_lines: Array = []
	if unit.category != UnitData.Category.AIR:           # aircraft and helicopters do not assault; ground units always show them
		skill_lines = [["ASSAULT", unit.assault], ["COUNTERATTACK", unit.counterattack]]
	h.add_child(_pill_column("SKILL", unit.skill, skill_lines))
	return _framed(h, 8, 2, 2)


func _stat_box(title: String, value: String) -> Control:
	var v: VBoxContainer = UIUtil.vbox(0)
	v.add_child(_panel(_style(_color, CLEAR, 0, 7, 2, 2), _label(title.to_upper(), 11, Color.WHITE, true)))
	v.add_child(_label(value, 22, INK, true))
	var box: PanelContainer = _framed(v, 8, 2, 2)
	box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	return box


func _hit_save_boxes() -> Control:
	var h: HBoxContainer = UIUtil.hbox(4)
	h.add_child(_stat_box("Is hit on", CardView._stat(unit.is_hit_on)))
	var save: Variant = unit.get("save")
	if save != null and int(save) > 0:
		var title: String = "Save"
		if unit.category == UnitData.Category.AIR:
			title = "Aircraft Save"
		elif unit.category == UnitData.Category.GROUND:
			title = "Infantry Save"
		h.add_child(_stat_box(title, CardView._stat(int(save))))
	return h


func _armour_box() -> Control:
	var v: VBoxContainer = UIUtil.vbox(3)
	var pill: PanelContainer = UIUtil.paper_frame(_label(Lang.t("IS HIT ON %s") % CardView._stat(unit.is_hit_on), 13, INK, true),
			CLEAR, 10, 10, 2, 0)
	pill.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	v.add_child(pill)
	var grid: GridContainer = GridContainer.new()
	grid.columns = 3
	grid.add_theme_constant_override("h_separation", 2)
	grid.add_theme_constant_override("v_separation", 2)
	for h in ["Front", "Side", "Top"]:
		grid.add_child(_cell(_label(String(h).to_upper(), 11, Color.WHITE, true), _color, true))
	# like the official force builder: one line per armour type inside each cell, the short name before the Front
	# value ("M1 18" / "IPM1 19", then "8" / "10")
	var cols: Array = ArmoredUnitData.armour_columns(unit)
	var lines: int = (cols[0] as PackedStringArray).size()
	for c: PackedStringArray in cols:
		grid.add_child(_cell(_label("\n".join(c), 16 if lines < 2 else 14, INK, true), PAPER, true))
	v.add_child(grid)
	var notes: String = ArmoredUnitData.armour_rules_note(unit)
	if notes != "":
		var note: Label = _label(notes, 10, Color.WHITE, true)
		note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		note.custom_minimum_size = Vector2(120, 0)
		v.add_child(note)
	return _panel(_style(_color, _color, 2, 10, 4, 4), v)


# ------------------------------------------------------------------ tables

func _movement_table() -> Control:
	var grid: GridContainer = GridContainer.new()
	grid.columns = 5
	for h in ["Tactical", "Terrain Dash", "Cross Country Dash", "Road Dash", "Cross"]:
		var head: PanelContainer = _head(String(h), true)
		grid.add_child(head)
	var cross: String = CardView._stat(unit.cross_skill).to_upper()
	for v in [CardView._move(unit.tactical), CardView._move(unit.terrain_dash), CardView._move(unit.cross_dash),
			CardView._move(unit.road_dash), cross]:
		grid.add_child(_cell(_label(String(v), 14, INK, true), PAPER, true))
	return _table_frame(grid)


static func _range_text(w: WeaponData) -> String:
	var far: String = CardView._move(w.range_cm)
	if w.range_cm_min > 0:
		return "%s-\n%s" % [CardView._move(w.range_cm_min), far]
	return far


func _weapons_table() -> Control:
	var grid: GridContainer = GridContainer.new()
	grid.columns = 7
	var heads: Array = ["Weapon", "Range", "ROF Halted", "ROF Moving", "Anti-tank", "Firepower", "Notes"]
	for i in heads.size():
		grid.add_child(_head(String(heads[i]), i == 0 or i == 6))
	var odd: bool = false
	for w: WeaponData in unit.weapons:
		var bg: Color = ZEBRA if odd else PAPER
		odd = not odd
		grid.add_child(_cell(_wrap(_label(w.weapon_name, 13, INK, true, HORIZONTAL_ALIGNMENT_LEFT), 90.0), bg, true))
		grid.add_child(_cell(_label(_range_text(w), 13, INK, true), bg))
		grid.add_child(_cell(_label(CardView._rof(w, false), 13, INK, true), bg))
		grid.add_child(_cell(_label(CardView._rof(w, true), 13, INK, true), bg))
		grid.add_child(_cell(_label(str(w.anti_tank) if w.anti_tank > 0 else "-", 13, INK, true), bg))
		grid.add_child(_cell(_label(CardView._stat(w.firepower), 13, INK, true), bg))
		var notes: String = ""
		if not w.rules.is_empty():
			notes = "[i]%s[/i]" % RulesDB.links(w.rules, unit.nation, true)
		grid.add_child(_cell(_rich(notes, 12, false), bg, true))
	return _table_frame(grid)
