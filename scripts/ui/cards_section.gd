class_name CardsSection
extends VBoxContainer
## The Cards section of the main menu. Three pages:
##   1. Nations:   an "All nations" card and one card per nation (its colour, how many cards of each kind, the cards
##                 made or changed in the program, deleted cards), and "+ New nation" - like the Formations section
##   2. The cards: the card browser (CardBrowser, card_editing on) opened on the nation clicked ("All nations" = no
##                 nation filter); "< All nations" returns to page 1
##   3. Formation editing: a FormationEditor next to its own card grid (the browser's "Formation editing" button)

signal formations_changed

const NATION_CARD := Vector2(300, 170)

var browser: CardBrowser
var formation_editor: FormationEditor
var _nations_page: VBoxContainer
var _nation_flow: HFlowContainer


func _init() -> void:
	size_flags_vertical = Control.SIZE_EXPAND_FILL

	# ---- page 1: nations
	_nations_page = UIUtil.vbox(8)
	_nations_page.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_nations_page.add_child(UIUtil.heading("Cards of every nation"))
	_nations_page.add_child(UIUtil.note("Click a nation to see its cards, or 'All nations' to see every card. "
			+ "New cards, imports and formation editing are inside."))
	var transfer: HFlowContainer = HFlowContainer.new()
	transfer.add_theme_constant_override("h_separation", 6)
	var b: Button = UIUtil.button("Export unit data...", _choose_file.bind("data", true))
	b.tooltip_text = "Save every unit file, custom card, formation, added nation and weapons-per-model setting in one .zip file."
	transfer.add_child(b)
	b = UIUtil.button("Import unit data...", _choose_file.bind("data", false))
	b.tooltip_text = "Read a unit data .zip file. Its files replace the files of the same name; other files stay."
	transfer.add_child(b)
	var gap: Control = Control.new()
	gap.custom_minimum_size = Vector2(16, 0)
	transfer.add_child(gap)
	b = UIUtil.button("Export card pictures...", _choose_file.bind("images", true))
	b.tooltip_text = "Save every card picture in one .zip file."
	transfer.add_child(b)
	b = UIUtil.button("Import card pictures...", _choose_file.bind("images", false))
	b.tooltip_text = "Read a card pictures .zip file (pictures named after the card id, like TU102.png). They replace the pictures of those cards."
	transfer.add_child(b)
	var gap2: Control = Control.new()
	gap2.custom_minimum_size = Vector2(16, 0)
	transfer.add_child(gap2)
	b = UIUtil.button("Print cards of a nation...", func() -> void: CardPrintDialog.open(self, null, ""))
	b.tooltip_text = "Print every card of a nation (or of an army) as an A4 PDF; untick the ones you do not want"
	transfer.add_child(b)
	b = UIUtil.button("Flags and emblems...", func() -> void: FlagsEmblemsDialog.open(self))
	b.tooltip_text = "The nation flags and emblems used on printed cards (Armies > Print cards...)"
	transfer.add_child(b)
	_nations_page.add_child(transfer)
	_nation_flow = HFlowContainer.new()
	_nation_flow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_nation_flow.add_theme_constant_override("h_separation", 14)
	_nation_flow.add_theme_constant_override("v_separation", 14)
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.add_child(_nation_flow)
	_nations_page.add_child(scroll)
	add_child(_nations_page)

	# ---- page 2: the card browser
	browser = CardBrowser.new()
	browser.name = "CardList"
	browser.card_editing = true                        # New card, Import cards, New nation, Edit / Copy / Delete
	browser.size_flags_vertical = Control.SIZE_EXPAND_FILL
	browser.set_back_text("< All nations")
	browser.back_requested.connect(show_nations)
	browser.formation_mode_requested.connect(_on_formation_mode)
	add_child(browser)

	# ---- page 3: formation editing
	formation_editor = FormationEditor.new()
	formation_editor.name = "CardFormationEditor"
	formation_editor.set_back_text("< Back to the cards")
	formation_editor.back_requested.connect(func() -> void: _show(browser))
	formation_editor.formations_changed.connect(func() -> void: formations_changed.emit())
	add_child(formation_editor)
	show_nations()


func _show(page: Control) -> void:
	for p: Control in [_nations_page, browser, formation_editor]:
		p.visible = p == page


## Which page is shown: "nations", "cards" or "formations".
func page() -> String:
	if browser.visible:
		return "cards"
	if formation_editor.visible:
		return "formations"
	return "nations"


## Redraws the nation cards when they are shown (cards may have been made, imported or deleted elsewhere).
func refresh_page() -> void:
	if page() == "nations":
		show_nations()


# ------------------------------------------------------------------ page 1

func show_nations() -> void:
	UIUtil.clear_children(_nation_flow)
	var counts: Dictionary = {}               # nation -> [all, armored, ground, air, transports, yours]
	var total: int = 0
	for u: UnitData in UnitDatabase.units.values():
		if not counts.has(u.nation):
			counts[u.nation] = [0, 0, 0, 0, 0, 0]
		var c: Array = counts[u.nation]
		if u.is_attachment:
			c[4] += 1
		else:
			c[0] += 1
			c[1 + u.category] += 1
			total += 1
		if UnitDatabase.is_custom(String(u.id)):
			c[5] += 1
	var nations: Array = UnitDatabase.get_nations()
	_nation_flow.add_child(_all_card(nations.size(), total))
	for n: String in nations:
		_nation_flow.add_child(_nation_card(n, counts.get(n, [0, 0, 0, 0, 0, 0])))
	var add: Button = UIUtil.button("+ New nation", func() -> void:
		NationDialog.open(self, func(_n: String) -> void: show_nations()))
	add.custom_minimum_size = Vector2(200, 60)
	add.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
	_nation_flow.add_child(add)
	_show(_nations_page)


func _all_card(nations: int, cards: int) -> Control:
	var v: VBoxContainer = UIUtil.vbox(4)
	v.custom_minimum_size = NATION_CARD - Vector2(20, 20)
	v.add_child(UIUtil.title_bar(Lang.t("All nations"), "", AppTheme.BROWN, 20))
	v.add_child(UIUtil.bold_label(Lang.t("%d cards") % cards, 16, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	v.add_child(UIUtil.label(Lang.t("%d nations") % nations, Color(0.35, 0.35, 0.35)))
	return UIUtil.clickable_card(v, AppTheme.BROWN, show_cards.bind(""), "Every card of every nation")


func _nation_card(n: String, c: Array) -> Control:
	var v: VBoxContainer = UIUtil.vbox(4)
	v.custom_minimum_size = NATION_CARD - Vector2(20, 20)
	var color: Color = CardTile.nation_color_for(n)
	v.add_child(UIUtil.title_bar(RulesDB.nation_label(n), "", color, 20, n))
	v.add_child(UIUtil.bold_label(Lang.t("%d cards") % int(c[0]), 16, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	v.add_child(UIUtil.label(Lang.t("%d armoured, %d ground, %d air") % [int(c[1]), int(c[2]), int(c[3])], Color(0.35, 0.35, 0.35)))
	if int(c[4]) > 0:
		v.add_child(UIUtil.label(Lang.t("%d transports") % int(c[4]), Color(0.35, 0.35, 0.35)))
	var extra: PackedStringArray = []
	if int(c[5]) > 0:
		extra.append(Lang.t("%d made or changed by you") % int(c[5]))
	var gone: int = UnitDatabase.deleted_cards(n).size()
	if gone > 0:
		extra.append(Lang.t("%d deleted") % gone)
	if NationDB.is_added(n):
		extra.append(Lang.t("added nation"))
	if not extra.is_empty():
		var l: Label = UIUtil.label(", ".join(extra), AppTheme.BROWN)
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		l.custom_minimum_size = Vector2(NATION_CARD.x - 30.0, 0)
		v.add_child(l)
	return UIUtil.clickable_card(v, color, show_cards.bind(n), Lang.t("Open the cards of %s") % RulesDB.nation_label(n))


# ------------------------------------------------------------------ export / import (.zip, DataTransfer)

## Opens a file explorer for exporting (`save` true) or importing the "data" or "images" zip.
func _choose_file(what: String, save: bool) -> void:
	var fd: FileDialog = FileDialog.new()
	fd.access = FileDialog.ACCESS_FILESYSTEM
	fd.use_native_dialog = true
	fd.filters = PackedStringArray(["*.zip ; Zip files"])
	if save:
		fd.file_mode = FileDialog.FILE_MODE_SAVE_FILE
		fd.title = Lang.t("Export unit data") if what == "data" else Lang.t("Export card pictures")
		fd.current_file = "TY helper unit data.zip" if what == "data" else "TY helper card pictures.zip"
	else:
		fd.file_mode = FileDialog.FILE_MODE_OPEN_FILE
		fd.title = Lang.t("Import unit data") if what == "data" else Lang.t("Import card pictures")
	fd.file_selected.connect(func(path: String) -> void:
		fd.queue_free()
		if save:
			_export(what, path)
		else:
			_import(what, path))
	fd.canceled.connect(fd.queue_free)
	add_child(fd)
	fd.popup_centered_ratio(0.7)


func _export(what: String, path: String) -> void:
	if path.get_extension().to_lower() != "zip":
		path += ".zip"
	var res: Dictionary = DataTransfer.export_data(path) if what == "data" else DataTransfer.export_images(path)
	if str(res["error"]) != "":
		_message(Lang.t("Export failed"), str(res["error"]))
	elif what == "data":
		_message(Lang.t("Unit data exported"), Lang.t("%d file(s) saved in %s") % [int(res["count"]), path])
	else:
		_message(Lang.t("Card pictures exported"), Lang.t("%d picture(s) saved in %s") % [int(res["count"]), path])


## Reads the zip, says what it holds and asks before writing anything.
func _import(what: String, path: String) -> void:
	var data: bool = what == "data"
	var read: Dictionary = DataTransfer.read_data_zip(path) if data else DataTransfer.read_images_zip(path)
	var skipped: PackedStringArray = PackedStringArray(read["skipped"])
	if str(read["error"]) != "":
		_message(Lang.t("Import failed"), str(read["error"]) + _skipped_text(skipped))
		return
	var files: Dictionary = read["files"]
	var text: String
	if data:
		text = Lang.t("The zip holds %d unit data file(s). They replace the files of the same name (cards, your own cards, formations, nations); other files stay as they are.") % files.size()
	else:
		text = Lang.t("The zip holds %d card picture(s). They replace the pictures of those cards.") % files.size()
	var dlg: ConfirmationDialog = ConfirmationDialog.new()
	dlg.title = Lang.t("Import unit data") if data else Lang.t("Import card pictures")
	dlg.dialog_text = text + _skipped_text(skipped)
	dlg.dialog_autowrap = true
	dlg.min_size = Vector2i(520, 0)
	dlg.ok_button_text = "Import"
	dlg.confirmed.connect(func() -> void:
		dlg.queue_free()
		_write_import(data, files))
	dlg.canceled.connect(dlg.queue_free)
	add_child(dlg)
	dlg.popup_centered()


func _write_import(data: bool, files: Dictionary) -> void:
	var res: Dictionary = DataTransfer.import_data(files) if data else DataTransfer.import_images(files)
	if data:
		UnitDatabase.reload_all()
		show_nations()
		formations_changed.emit()
	if str(res["error"]) != "":
		_message(Lang.t("Import failed"), Lang.t("%d file(s) written before the problem.") % int(res["count"]) + "\n" + str(res["error"]))
	elif data:
		_message(Lang.t("Unit data imported"), Lang.t("%d file(s) imported. The cards and formations were read again.") % int(res["count"]))
	else:
		_message(Lang.t("Card pictures imported"), Lang.t("%d picture(s) imported.") % int(res["count"]))


## The first entries of the zip that were left out, as extra lines for a message.
static func _skipped_text(skipped: PackedStringArray) -> String:
	if skipped.is_empty():
		return ""
	var shown: PackedStringArray = skipped.slice(0, 10)
	var out: String = "\n\n" + Lang.t("Left out (%d):") % skipped.size() + "\n- " + "\n- ".join(shown)
	if skipped.size() > shown.size():
		out += "\n- ..."
	return out


func _message(title: String, text: String) -> void:
	var dlg: AcceptDialog = AcceptDialog.new()
	dlg.title = title
	dlg.dialog_text = text
	dlg.dialog_autowrap = true
	dlg.min_size = Vector2i(460, 0)
	dlg.confirmed.connect(dlg.queue_free)
	dlg.canceled.connect(dlg.queue_free)
	add_child(dlg)
	dlg.popup_centered()


# ------------------------------------------------------------------ pages 2 and 3

## Opens the card browser on `nation` ("" = all nations).
func show_cards(nation: String) -> void:
	_show(browser)
	browser.set_nation(nation)


## The browser's "Formation editing": the formation editor takes the place of the card list (Back returns to it).
func _on_formation_mode(nation: String) -> void:
	_show(formation_editor)
	formation_editor.open_for(nation if nation != "" else formation_editor.nation())
