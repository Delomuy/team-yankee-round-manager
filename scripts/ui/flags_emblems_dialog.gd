class_name FlagsEmblemsDialog
extends AcceptDialog
## "Flags and emblems...": the flag behind a nation's printed cards and its emblems (PrintAssets). A nation can have
## several emblems (e.g. the US army star and the navy emblem); the default one is printed beside every card name,
## and a card can use another one (card window > "Emblem when printed"). Opened from the Cards section and from
## CardPrintDialog.

var _nation_opt: OptionButton
var _nations: Array = []
var _flag_rect: TextureRect
var _flag_note: Label
var _emblems: HFlowContainer
var _status: Label
var _file_dialog: FileDialog
var _picking: String = ""               # "flag" or "emblems"


static func open(host: Node, nation: String = "") -> FlagsEmblemsDialog:
	var d: FlagsEmblemsDialog = FlagsEmblemsDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(d)     # inside an open dialog: its child
	d.select_nation(nation)
	d.popup_centered()
	d.shrink_to_content()
	return d


## Fits the window to its content inside the screen (UIUtil.settle_popup).
func shrink_to_content() -> void:
	UIUtil.settle_popup(self)


func _init() -> void:
	title = Lang.t("Flags and emblems")
	ok_button_text = "Close"
	confirmed.connect(queue_free)
	canceled.connect(queue_free)
	var v: VBoxContainer = UIUtil.vbox(10)
	v.custom_minimum_size = Vector2(760, 0)
	var note: Label = UIUtil.note("The flag fills the background of a nation's printed cards; an emblem is printed on both sides of the "
			+ "card name. A nation can have several emblems: the default one is used, and a card window ('Emblem when printed') "
			+ "can pick another one for that card. Pictures are kept in the assets folder.")
	UIUtil.wrap_label(note, 760)
	v.add_child(note)
	var top: HBoxContainer = UIUtil.hbox(8)
	top.add_child(UIUtil.label("Nation"))
	_nation_opt = OptionButton.new()
	for n: String in UnitDatabase.get_nations():
		_nations.append(n)
		UIUtil.add_nation_item(_nation_opt, n)
	_nation_opt.item_selected.connect(func(_i: int) -> void: refresh())
	top.add_child(UIUtil.narrow(_nation_opt, 260))
	v.add_child(top)

	v.add_child(UIUtil.bold_label("FLAG", 16, AppTheme.BROWN, HORIZONTAL_ALIGNMENT_LEFT))
	var flag_row: HBoxContainer = UIUtil.hbox(10)
	_flag_rect = TextureRect.new()
	_flag_rect.custom_minimum_size = Vector2(240, 140)
	_flag_rect.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	_flag_rect.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	flag_row.add_child(UIUtil.paper_frame(_flag_rect, AppTheme.EDGE, 6, 4, 4, 1))
	var flag_btns: VBoxContainer = UIUtil.vbox(6)
	flag_btns.add_child(UIUtil.button("Choose flag...", _pick.bind("flag")))
	flag_btns.add_child(UIUtil.button("Remove flag", func() -> void:
		PrintAssets.clear_flag(nation())
		refresh()))
	_flag_note = UIUtil.note("")
	flag_btns.add_child(_flag_note)
	flag_row.add_child(flag_btns)
	v.add_child(flag_row)

	v.add_child(UIUtil.bold_label("EMBLEMS", 16, AppTheme.BROWN, HORIZONTAL_ALIGNMENT_LEFT))
	_emblems = HFlowContainer.new()
	_emblems.add_theme_constant_override("h_separation", 10)
	_emblems.add_theme_constant_override("v_separation", 10)
	v.add_child(_emblems)
	v.add_child(UIUtil.button("Add emblems...", _pick.bind("emblems")))
	_status = UIUtil.label("")
	UIUtil.wrap_label(_status, 760)
	v.add_child(_status)
	add_child(v)


func nation() -> String:
	return str(_nations[_nation_opt.selected]) if _nation_opt.selected >= 0 and _nation_opt.selected < _nations.size() else ""


func select_nation(n: String) -> void:
	var i: int = _nations.find(n)
	if i >= 0:
		_nation_opt.select(i)
	refresh()


func refresh() -> void:
	var n: String = nation()
	var flag: Texture2D = PrintAssets.flag_texture(n)
	_flag_rect.texture = flag
	_flag_note.text = "No flag yet: the cards get a plain background in the nation colour." if flag == null else ""
	UIUtil.clear_children(_emblems)
	var names: PackedStringArray = PrintAssets.emblems(n)
	if names.is_empty():
		_emblems.add_child(UIUtil.note("No emblems yet: the card names are printed without one."))
	var group: ButtonGroup = ButtonGroup.new()
	var default_name: String = PrintAssets.default_emblem(n)
	for e: String in names:
		var tile: VBoxContainer = UIUtil.vbox(4)
		var pic: TextureRect = TextureRect.new()
		pic.texture = PrintAssets.emblem_texture(n, e)
		pic.custom_minimum_size = Vector2(90, 90)
		pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		var back: PanelContainer = PanelContainer.new()       # emblems are often white: show them on the nation colour
		var sb: StyleBoxFlat = StyleBoxFlat.new()
		sb.bg_color = CardTile.nation_color_for(n)
		sb.set_corner_radius_all(8)
		sb.set_content_margin_all(6)
		back.add_theme_stylebox_override("panel", sb)
		back.add_child(pic)
		tile.add_child(back)
		tile.add_child(UIUtil.bold_label(e, 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_CENTER))
		var def: CheckBox = UIUtil.check("Default", e == default_name)
		def.button_group = group
		def.toggled.connect(func(on: bool) -> void:
			if on:
				PrintAssets.set_default_emblem(n, e))
		tile.add_child(def)
		tile.add_child(UIUtil.button("Remove", func() -> void:
			PrintAssets.remove_emblem(n, e)
			refresh()))
		_emblems.add_child(UIUtil.paper_frame(tile, AppTheme.EDGE, 6, 6, 6, 1))
	if visible:
		shrink_to_content()


func _pick(what: String) -> void:
	_picking = what
	if _file_dialog == null:
		_file_dialog = FileDialog.new()
		_file_dialog.access = FileDialog.ACCESS_FILESYSTEM
		_file_dialog.use_native_dialog = true
		_file_dialog.filters = PackedStringArray(["*.png, *.jpg, *.jpeg, *.webp, *.svg ; Images"])
		_file_dialog.file_selected.connect(func(p: String) -> void: _chosen(PackedStringArray([p])))
		_file_dialog.files_selected.connect(_chosen)
		add_child(_file_dialog)
	_file_dialog.file_mode = FileDialog.FILE_MODE_OPEN_FILE if what == "flag" else FileDialog.FILE_MODE_OPEN_FILES
	_file_dialog.title = Lang.t("Choose the flag of %s") % RulesDB.nation_label(nation()) if what == "flag" \
			else Lang.t("Choose emblems of %s") % RulesDB.nation_label(nation())
	_file_dialog.popup_centered_ratio(0.7)


func _chosen(paths: PackedStringArray) -> void:
	var n: String = nation()
	var errors: PackedStringArray = []
	if _picking == "flag" and not paths.is_empty():
		var err: String = PrintAssets.set_flag(n, paths[0])
		if err != "":
			errors.append(err)
	elif _picking == "emblems":
		for p: String in paths:
			var res: Dictionary = PrintAssets.add_emblem(n, p)
			if str(res["error"]) != "":
				errors.append(str(res["error"]))
	_status.text = "\n".join(errors)
	UIUtil.set_color(_status, UIUtil.BAD)
	refresh()
