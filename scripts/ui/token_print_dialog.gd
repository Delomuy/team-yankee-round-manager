class_name TokenPrintDialog
extends AcceptDialog
## "3D print tokens" (Import, export and print, ExportDialog): the game tokens (TokenDesigns) shown as they will be printed, a tick box and a
## number of copies for each, size / thickness / colour depth / which face lies on the plate, the filament colours,
## and *Save files...*,
## which asks for a folder and writes the Bambu Studio 3MF, two STL files per token and a how-to text there
## (TokenMesh.export_files). The pictures are built like the files (size, emblem, filaments) and drawn at one mm scale
## in the chosen colours, as printed (TokenPreview / TokenRaster); a click opens one large (TokenViewDialog).

const CARD_SIDE := 150.0
const PX_PER_MM := 4.3            # card pictures at 100 %: the widest token (Gone to Ground, 33.6 mm) fills a card

var _checks: Dictionary = {}       # token id -> CheckBox
var _counts: Dictionary = {}       # token id -> SpinBox
var _scale: SpinBox
var _thickness: SpinBox
var _depth: SpinBox
var _face_down: CheckBox
var _summary: Label
var _status: Label
# Leader token: emblem of a nation, reduced to colours, each colour on a filament (1..4)
var _previews: Dictionary = {}     # token id -> TokenPreview
var _emblem_opt: OptionButton
var _emblem_nations: Array = []    # item index - 1 -> nation
var _emblem_img: Image
var _emblem_filaments: Array = []
var _emblem_rows: VBoxContainer
var _size_labels: Dictionary = {}  # token id -> Label (mm)
var _pickers: Dictionary = {}       # filament 1..4 -> ColorPickerButton
var _background_opt: OptionButton  # Red / Blue / Own colour (= whatever picker 1 holds)
const BACKGROUNDS := [TokenEmblem.BACKGROUND_COLOUR, TokenEmblem.BLUE_BACKGROUND]
var _refresh_timer: Timer


static func open(host: Node) -> TokenPrintDialog:
	var d: TokenPrintDialog = TokenPrintDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build()
	d.popup_centered()
	UIUtil.settle_popup(d)
	return d


func _build() -> void:
	title = Lang.t("3D print tokens")
	ok_button_text = Lang.t("Save files...")
	dialog_hide_on_ok = false
	confirmed.connect(_choose_dir)
	add_cancel_button(Lang.t("Close"))
	canceled.connect(queue_free)
	add_button(Lang.t("Tick all"), false, "all")
	add_button(Lang.t("Untick all"), false, "none")
	custom_action.connect(_on_action)

	var v: VBoxContainer = UIUtil.vbox(10)
	v.add_child(UIUtil.wrap_label(UIUtil.label(Lang.t("Tokens for a 3D printer in two colours: the background in filament 1, the text and pictures in filament 2, set into the face so it is flat. Made for a 0.4 mm nozzle and 0.2 mm layers. Tick the tokens, set how many of each, then save the files under a name of your choice and open the .3mf file in Bambu Studio. The Leader token can carry a nation's emblem: its colours go on filaments 3 and 4 (4 filaments at most), or share filament 1 or 2.")), 960))

	var flow: HFlowContainer = HFlowContainer.new()
	flow.add_theme_constant_override("h_separation", 10)
	flow.add_theme_constant_override("v_separation", 10)
	flow.custom_minimum_size = Vector2(960, 0)
	for t: Dictionary in TokenDesigns.TOKENS:
		flow.add_child(_token_card(t))
	v.add_child(flow)

	var opts: HFlowContainer = HFlowContainer.new()
	opts.add_theme_constant_override("h_separation", 14)
	opts.custom_minimum_size = Vector2(960, 0)
	_scale = UIUtil.spin(50, 200, 100, 5)
	_scale.suffix = "%"
	_scale.tooltip_text = Lang.t("Size compared with the original tokens (100 % = round tokens 24 mm across)")
	opts.add_child(_labelled(Lang.t("Size"), _scale))
	_thickness = UIUtil.spin(0.4, 3.0, TokenMesh.THICKNESS, 0.1)
	_thickness.suffix = "mm"
	opts.add_child(_labelled(Lang.t("Thickness"), _thickness))
	_depth = UIUtil.spin(0.1, 1.0, TokenMesh.COLOUR_DEPTH, 0.1)
	_depth.suffix = "mm"
	_depth.tooltip_text = Lang.t("How deep the second colour goes into the face (whole layers: 0.2 mm each)")
	opts.add_child(_labelled(Lang.t("Second colour depth"), _depth))
	_face_down = UIUtil.check(Lang.t("Coloured face on the plate (mirrored)"))
	_face_down.tooltip_text = Lang.t("Prints the face against the build plate: smooth face, crisp letters. The drawing is mirrored so it reads right when turned over.")
	opts.add_child(_face_down)
	v.add_child(opts)
	var colours_row: HFlowContainer = HFlowContainer.new()
	colours_row.add_theme_constant_override("h_separation", 10)
	colours_row.custom_minimum_size = Vector2(960, 0)
	_background_opt = UIUtil.option(["Red", "Blue", "Own colour"])
	_background_opt.tooltip_text = Lang.t("Background colour (filament 1); the text and pictures are white (filament 2). Pick any colour with the boxes beside it.")
	_background_opt.item_selected.connect(func(i: int) -> void:
		if i < BACKGROUNDS.size():
			(_pickers[1] as ColorPickerButton).color = BACKGROUNDS[i]
			_queue_refresh())
	colours_row.add_child(_labelled(Lang.t("Background"), _background_opt))
	colours_row.add_child(UIUtil.label(Lang.t("Filament colours")))
	var defaults: Dictionary = TokenPreview.default_colours()
	for fil in range(1, TokenEmblem.MAX_FILAMENTS + 1):
		var pick: ColorPickerButton = ColorPickerButton.new()
		pick.color = defaults[fil]
		pick.edit_alpha = false
		pick.custom_minimum_size = Vector2(44, 26)
		pick.tooltip_text = Lang.t("Colour of filament %d (for the pictures and the how-to text)") % fil
		pick.color_changed.connect(func(_c: Color) -> void:
			if fil == 1:
				_background_opt.select(BACKGROUNDS.find(pick.color) if BACKGROUNDS.has(pick.color) else BACKGROUNDS.size())
			_queue_refresh())
		colours_row.add_child(_labelled(str(fil), pick))
		_pickers[fil] = pick
	v.add_child(colours_row)
	_scale.value_changed.connect(func(_x: float) -> void: _queue_refresh())
	_refresh_timer = Timer.new()
	_refresh_timer.one_shot = true
	_refresh_timer.wait_time = 0.4
	_refresh_timer.timeout.connect(refresh_previews)
	add_child(_refresh_timer)
	_thickness.value_changed.connect(func(_x: float) -> void: _update_summary())
	_depth.value_changed.connect(func(_x: float) -> void: _update_summary())

	_summary = UIUtil.label("")
	v.add_child(_summary)
	_status = UIUtil.wrap_label(UIUtil.label(""), 960)
	v.add_child(_status)

	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.custom_minimum_size = Vector2(990, 640)
	scroll.add_child(v)
	add_child(scroll)
	refresh_previews()
	_update_summary()


func _token_card(t: Dictionary) -> Control:
	var id: String = t["id"]
	var col: VBoxContainer = UIUtil.vbox(4)
	var pic: TokenPreview = TokenPreview.new(CARD_SIDE)
	pic.clicked.connect(func() -> void:
		TokenViewDialog.open(self, Lang.t(str(t["name"])), pic.design, pic.colours))
	col.add_child(pic)
	_previews[id] = pic
	var mm: Label = UIUtil.label("", UIUtil.INK)
	mm.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	col.add_child(mm)
	_size_labels[id] = mm
	var cb: CheckBox = UIUtil.check(Lang.t(str(t["name"])), true)
	cb.toggled.connect(func(_on: bool) -> void: _update_summary())
	col.add_child(cb)
	var row: HBoxContainer = UIUtil.hbox(4)
	row.add_child(UIUtil.label(Lang.t("Copies")))
	var n: SpinBox = UIUtil.small_spin(1, 60, int(t["count"]), 2)
	n.value_changed.connect(func(_x: float) -> void: _update_summary())
	row.add_child(n)
	col.add_child(row)
	_checks[id] = cb
	_counts[id] = n
	if id == "leader":
		_emblem_controls(col)
	return UIUtil.paper_frame(col, AppTheme.EDGE, 6, 6, 4, 1)


## Leader card: "Emblem" drop-down (none = a star, or any nation with an emblem) and a row per emblem colour.
func _emblem_controls(col: VBoxContainer) -> void:
	var row: HBoxContainer = UIUtil.hbox(4)
	row.add_child(UIUtil.label(Lang.t("Emblem")))
	_emblem_opt = OptionButton.new()
	_emblem_opt.add_item(Lang.t("None (star)"))
	_emblem_nations = []
	for nation: String in UnitDatabase.get_nations():
		if PrintAssets.nation_emblem(nation) != null:
			UIUtil.add_nation_item(_emblem_opt, nation)
			_emblem_nations.append(nation)
	UIUtil.narrow(_emblem_opt, 130)
	_emblem_opt.tooltip_text = Lang.t("The nation's emblem (Flags and emblems in the Unit library), in at most 4 filaments in all")
	_emblem_opt.item_selected.connect(func(_i: int) -> void: set_emblem_nation(emblem_nation()))
	row.add_child(_emblem_opt)
	col.add_child(row)
	_emblem_rows = UIUtil.vbox(2)
	col.add_child(_emblem_rows)


## The nation whose emblem the Leader token shows ("" = none).
func emblem_nation() -> String:
	var i: int = _emblem_opt.selected if _emblem_opt != null else 0
	return str(_emblem_nations[i - 1]) if i > 0 and i - 1 < _emblem_nations.size() else ""


## Puts a nation's emblem on the Leader token ("" = the star): colours found, filaments chosen, preview redrawn.
func set_emblem_nation(nation: String) -> void:
	if _emblem_opt != null:
		var idx: int = _emblem_nations.find(nation) + 1
		if _emblem_opt.selected != idx:
			_emblem_opt.select(idx)
	_emblem_img = null
	_emblem_filaments = []
	if nation != "":
		var tex: Texture2D = PrintAssets.nation_emblem(nation)
		if tex != null:
			_emblem_img = tex.get_image()
			var cols: Dictionary = filament_colours()
			_emblem_filaments = TokenEmblem.default_filaments(TokenDesigns.leader_emblem(_emblem_img), cols[1], cols[2])
	_refresh_emblem()


func _refresh_emblem() -> void:
	if _emblem_rows != null:
		UIUtil.clear_children(_emblem_rows)
		if _emblem_img != null:
			var colours: Array = TokenDesigns.leader_emblem(_emblem_img)["colours"]
			for i in colours.size():
				var row: HBoxContainer = UIUtil.hbox(4)
				var sw: ColorRect = ColorRect.new()
				sw.color = colours[i]
				sw.custom_minimum_size = Vector2(22, 22)
				sw.tooltip_text = "#" + (colours[i] as Color).to_html(false)
				row.add_child(sw)
				var opt: OptionButton = OptionButton.new()
				for f in range(1, TokenEmblem.MAX_FILAMENTS + 1):
					opt.add_item(Lang.t("Filament %d") % f + (Lang.t(" (background)") if f == 1 else Lang.t(" (text)") if f == 2 else ""))
				opt.select(int(_emblem_filaments[i]) - 1)
				UIUtil.narrow(opt, 140)
				opt.tooltip_text = opt.get_item_text(opt.selected)
				opt.item_selected.connect(func(sel: int) -> void:
					_emblem_filaments[i] = sel + 1
					_refresh_emblem())
				row.add_child(opt)
				_emblem_rows.add_child(row)
	if _emblem_img != null and not _pickers.is_empty():
		var fc: Dictionary = TokenEmblem.filament_colours(TokenDesigns.leader_emblem(_emblem_img), _emblem_filaments)
		for fil: int in fc:
			if fil >= 3:
				(_pickers[fil] as ColorPickerButton).color = fc[fil]
	refresh_previews(["leader"])
	_update_summary()


## What TokenDesigns.design needs for the Leader token ({} = the star).
func leader_extra() -> Dictionary:
	if _emblem_img == null:
		return {}
	return {"emblem": _emblem_img, "filaments": _emblem_filaments.duplicate()}


## The filament colours chosen in the window: {1..4: Color}.
func filament_colours() -> Dictionary:
	var out: Dictionary = TokenPreview.default_colours()
	for fil: int in _pickers:
		out[fil] = (_pickers[fil] as ColorPickerButton).color
	return out


func _queue_refresh() -> void:
	if _refresh_timer != null and _refresh_timer.is_inside_tree():
		_refresh_timer.start()
	else:
		refresh_previews()


## Rebuilds the pictures (all, or the tokens in ids) like the files: the window's size and emblem, one mm scale
## for every card, the chosen colours.
func refresh_previews(ids: Array = []) -> void:
	var scale: float = _scale.value / 100.0 if _scale != null else 1.0
	var px: float = minf(PX_PER_MM, PX_PER_MM / scale)
	var cols: Dictionary = filament_colours()
	for t: Dictionary in TokenDesigns.TOKENS:
		var id: String = t["id"]
		if not _previews.has(id) or (not ids.is_empty() and not ids.has(id)):
			continue
		var pic: TokenPreview = _previews[id]
		pic.px_per_mm = px
		pic.show_design(TokenDesigns.design(id, scale, leader_extra() if id == "leader" else {}), cols)
		var mm: Vector2 = pic.size_mm()
		(_size_labels[id] as Label).text = "%.0f x %.0f mm" % [mm.x, mm.y]


func _labelled(text: String, c: Control) -> HBoxContainer:
	var row: HBoxContainer = UIUtil.hbox(4)
	row.add_child(UIUtil.label(text))
	row.add_child(c)
	return row


## The ticked tokens and their copies: [{"id", "copies"}].
func picks() -> Array:
	var out: Array = []
	for t: Dictionary in TokenDesigns.TOKENS:
		var id: String = t["id"]
		if (_checks[id] as CheckBox).button_pressed:
			out.append({"id": id, "copies": int((_counts[id] as SpinBox).value)})
	return out


func options() -> Dictionary:
	return {"scale": _scale.value / 100.0, "thickness": _thickness.value, "depth": minf(_depth.value, _thickness.value - 0.1),
			"face_down": _face_down.button_pressed, "extra": {"leader": leader_extra()},
			"colours": filament_colours()}


func _update_summary() -> void:
	if _summary == null:
		return
	var n: int = 0
	var leader: bool = false
	for p: Dictionary in picks():
		n += int(p["copies"])
		leader = leader or p["id"] == "leader"
	var filaments: int = 2
	if leader:
		for f: Variant in _emblem_filaments:
			filaments = maxi(filaments, int(f))
	_summary.text = Lang.t("%d tokens on the plate. Background %.1f mm, second colour %.1f mm.") % [n,
			_thickness.value - minf(_depth.value, _thickness.value - 0.1), minf(_depth.value, _thickness.value - 0.1)] \
			+ " " + Lang.t("Filaments: %d.") % filaments
	get_ok_button().disabled = n == 0


func _on_action(action: StringName) -> void:
	for id: String in _checks:
		(_checks[id] as CheckBox).button_pressed = action == &"all"


## Asks where to save and under which name: the user names the .3mf; the STL folder and how-to text take that name too.
func _choose_dir() -> void:
	UIUtil.file_dialog(self, Lang.t("Save the token files as"), ["*.3mf ; 3MF"], true, TokenMesh.OUT_3MF,
			func(path: String) -> void:
				save_to(path.get_base_dir(), path.get_file().get_basename() if path.get_extension().to_lower() == "3mf" else path.get_file()))


## Writes the files into `dir`, named after `file_name` (no extension), and says so in the window.
## -> TokenMesh.export_files result.
func save_to(dir: String, file_name: String = TokenMesh.OUT_NAME) -> Dictionary:
	_status.text = Lang.t("Making the files...")
	var opts: Dictionary = options()
	opts["name"] = file_name
	var res: Dictionary = TokenMesh.export_files(dir, picks(), opts)
	if str(res["error"]) != "":
		_status.text = str(res["error"])
		_status.add_theme_color_override("font_color", UIUtil.BAD)
	else:
		_status.text = Lang.t("Saved %d files in %s. Open \"%s\" in Bambu Studio.") % [(res["files"] as Array).size(), dir,
				TokenMesh.out_names(file_name)["3mf"]]
		_status.add_theme_color_override("font_color", UIUtil.GOOD)
	return res
