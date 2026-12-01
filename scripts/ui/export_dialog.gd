class_name ExportDialog
extends AcceptDialog
## "Import, export and print" (start menu, the navigation bar's button, each army on the Armies overview): the one
## place for everything the program reads from or writes to files, and for adding nations. Each row says what it
## does and opens the window or file box that does it:
## Four tabs:
##   Print:       cards as an A4 PDF (CardPrintDialog), 3D print tokens (TokenPrintDialog)
##   Armies:      the model list of the army in the drop-down (ModelListDialog); every saved army as a .zip (export
##                / import, ArmyFiles); one saved army file (import)
##   Cards and nations: unit data and card pictures as .zip (export / import, DataTransfer), cards from FowList text
##                (CardImportDialog), New nation (NationDialog)
##   Folders:     the program's folders, each opened in the file explorer (ProgramFolders, also in Settings)
## After an import or a new nation every node of DATA_GROUP gets on_data_changed() (main.gd redraws its pages).

const WIDTH := 900.0
const DATA_GROUP := &"data_listeners"

var _army_opt: OptionButton
var _status: Label
var _army_buttons: Array = []         # buttons that need an army with units


static func open(host: Node, army: Army = null) -> ExportDialog:
	var d: ExportDialog = ExportDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build(army)
	d.popup_centered()
	UIUtil.settle_popup(d)
	return d


func _build(army: Army) -> void:
	title = Lang.t("Import, export and print")
	ok_button_text = Lang.t("Close")
	confirmed.connect(queue_free)
	canceled.connect(queue_free)
	var top: VBoxContainer = UIUtil.vbox(8)
	var v: VBoxContainer = top
	v.add_child(UIUtil.wrap_label(UIUtil.label(Lang.t("Everything the program prints, saves as a file or reads from one. Saving asks where and under which name; reading says what the file holds and asks before changing anything.")), WIDTH))

	var tabs: TabContainer = TabContainer.new()
	tabs.name = "Tabs"
	v.add_child(tabs)
	v = _tab(tabs, Lang.t("Print"))
	v.add_child(_row(Lang.t("Unit cards"),
			Lang.t("The cards of an army or a whole nation as an A4 PDF, 4 cards a page, front and back."),
			[["Print cards...", _print_cards]]))
	v.add_child(_row(Lang.t("Game tokens"),
			Lang.t("Two-colour tokens (Bailed Out, Pinned Down ...) as files for a 3D printer."),
			[["3D print tokens...", func() -> void: TokenPrintDialog.open(self)]]))

	v = _tab(tabs, Lang.t("Armies"))
	var army_row: HBoxContainer = UIUtil.hbox(8)
	army_row.add_child(UIUtil.label(Lang.t("Army")))
	_army_opt = OptionButton.new()
	var pick: int = 0
	for i in ArmyManager.roster.size():
		var a: Army = ArmyManager.roster[i]
		if a == army:
			pick = i
		_army_opt.add_item(Lang.t("Player %d: %s (%s)") % [i + 1, a.army_name, RulesDB.nation_label(a.nation)])
	if _army_opt.item_count > 0:
		_army_opt.select(pick)
	_army_opt.tooltip_text = Lang.t("The army whose cards are printed or whose models are listed")
	_army_opt.item_selected.connect(func(_i: int) -> void: _update())
	army_row.add_child(UIUtil.narrow(_army_opt, 420))
	v.add_child(army_row)
	v.add_child(_row(Lang.t("Model list"),
			Lang.t("Every model of the army and how many of each, to copy or save as a text file."),
			[["Model list...", _model_list]], true))
	v.add_child(_row(Lang.t("Saved armies"),
			Lang.t("Every army in the saved_army folder as one .zip file. Importing asks before replacing an army."),
			[["Export saved armies...", _choose_zip.bind("armies", true)],
			["Import saved armies...", _choose_zip.bind("armies", false)]]))
	v.add_child(_row(Lang.t("Export one army"),
			Lang.t("The army in the drop-down as one army file, under a name and description you choose for the file (the army keeps its own)."),
			[["Export army file...", _export_army_file]], true))
	v.add_child(_row(Lang.t("One saved army"),
			Lang.t("Copy a saved army file (from another computer, a friend ...) into the saved_army folder."),
			[["Import army file...", _choose_army_file]]))

	v = _tab(tabs, Lang.t("Cards and nations"))
	v.add_child(_row(Lang.t("Unit data"),
			Lang.t("Every unit file, your own cards, formations, added nations and weapons-per-model settings, as one .zip file."),
			[["Export unit data...", _choose_zip.bind("data", true)], ["Import unit data...", _choose_zip.bind("data", false)]]))
	v.add_child(_row(Lang.t("Card pictures"),
			Lang.t("Every card picture as one .zip file (pictures named after the card id, like TU102.png)."),
			[["Export card pictures...", _choose_zip.bind("images", true)],
			["Import card pictures...", _choose_zip.bind("images", false)]]))
	v.add_child(_row(Lang.t("Cards from FowList"),
			Lang.t("Make cards from text copied from FowList's list view, for any nation."),
			[["Import cards...", _import_cards]]))
	v.add_child(_row(Lang.t("Nations"),
			Lang.t("Add a nation that has no cards yet (its name, colour and file prefix)."),
			[["New nation...", _new_nation]]))

	v = _tab(tabs, Lang.t("Folders"))
	v.add_child(ProgramFolders.rows(WIDTH - 200.0, true))

	_status = UIUtil.wrap_label(UIUtil.label(""), WIDTH)
	top.add_child(_status)
	add_child(top)
	if army != null:
		tabs.current_tab = 1                        # opened for an army: its tab first
	_update()


## A page of the tab bar (Print / Armies / Cards and nations); its rows go in the returned box.
func _tab(tabs: TabContainer, tab_title: String) -> VBoxContainer:
	var page: VBoxContainer = UIUtil.vbox(6)
	tabs.add_child(page)
	tabs.set_tab_title(tabs.get_tab_count() - 1, tab_title)
	return page


## One row: name and what it does on the left, its buttons ([[text, action], ...]) on the right.
func _row(name_text: String, what: String, buttons: Array, needs_army: bool = false) -> Control:
	var row: HBoxContainer = UIUtil.hbox(8)
	var text: VBoxContainer = UIUtil.vbox(0)
	text.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	text.add_child(UIUtil.bold_label(name_text, 15, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	text.add_child(UIUtil.wrap_label(UIUtil.label(what, UIUtil.MUTED), WIDTH - 470.0))
	row.add_child(text)
	for _i in range(2 - buttons.size()):
		var gap: Control = Control.new()                # buttons line up in two columns
		gap.custom_minimum_size = Vector2(210, 0)
		row.add_child(gap)
	for bt: Array in buttons:
		var b: Button = UIUtil.button(str(bt[0]), bt[1])
		b.custom_minimum_size = Vector2(210, 0)
		b.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		row.add_child(b)
		if needs_army:
			_army_buttons.append(b)
	return UIUtil.paper_frame(row, AppTheme.EDGE, 6, 10, 3, 1)


## The army chosen in the drop-down (null when there is none).
func army() -> Army:
	var i: int = _army_opt.selected if _army_opt != null else -1
	return ArmyManager.roster[i] if i >= 0 and i < ArmyManager.roster.size() else null


func _update() -> void:
	var a: Army = army()
	for b: Button in _army_buttons:
		b.disabled = a == null or a.entries.is_empty()
		b.tooltip_text = Lang.t("This army has no units yet") if b.disabled else ""


func _print_cards() -> void:
	var a: Army = army()
	CardPrintDialog.open(self, a if a != null and not a.entries.is_empty() else null, "")


func _model_list() -> void:
	var a: Army = army()
	if a != null:
		ModelListDialog.open(self, a)


func _import_cards() -> void:
	var d: CardImportDialog = CardImportDialog.open(self)
	d.imported.connect(func(ids: PackedStringArray) -> void:
		_set_status(Lang.t("Imported %d card(s). ") % ids.size(), false)
		_data_changed())


func _new_nation() -> void:
	NationDialog.open(self, func(n: String) -> void:
		_set_status(Lang.t("Added the nation %s.") % RulesDB.nation_label(n), false)
		_data_changed())


## Tells every page that shows cards, nations, formations or saved armies to redraw (main.gd on_data_changed).
func _data_changed() -> void:
	if is_inside_tree():
		get_tree().call_group(DATA_GROUP, "on_data_changed")


# ------------------------------------------------------------------ .zip files

const ZIP_NAMES := {"data": "TY helper unit data.zip", "images": "TY helper card pictures.zip",
		"armies": "TY helper saved armies.zip"}
const ZIP_EXPORT_TITLES := {"data": "Export unit data", "images": "Export card pictures", "armies": "Export saved armies"}
const ZIP_IMPORT_TITLES := {"data": "Import unit data", "images": "Import card pictures", "armies": "Import saved armies"}


func _choose_zip(what: String, save: bool) -> void:
	var t: String = str(ZIP_EXPORT_TITLES[what] if save else ZIP_IMPORT_TITLES[what])
	UIUtil.file_dialog(self, Lang.t(t), ["*.zip ; Zip files"], save, str(ZIP_NAMES[what]),
			func(path: String) -> void:
				if save:
					save_zip(what, path)
				else:
					read_zip(what, path))


## Writes the "data", "images" or "armies" zip to `path` (".zip" added when missing) and says so in the window.
## -> {"count", "error"}
func save_zip(what: String, path: String) -> Dictionary:
	if path.get_extension().to_lower() != "zip":
		path += ".zip"
	var res: Dictionary
	match what:
		"data":
			res = DataTransfer.export_data(path)
		"images":
			res = DataTransfer.export_images(path)
		_:
			res = ArmyFiles.export_zip(path)
	if str(res["error"]) != "":
		_set_status(Lang.t("Export failed") + ": " + str(res["error"]), true)
	elif what == "images":
		_set_status(Lang.t("%d picture(s) saved in %s") % [int(res["count"]), path], false)
	else:
		_set_status(Lang.t("%d file(s) saved in %s") % [int(res["count"]), path], false)
	return res


## Reads a "data", "images" or "armies" zip, says what it holds and asks before writing anything.
func read_zip(what: String, path: String) -> void:
	var read: Dictionary
	match what:
		"data":
			read = DataTransfer.read_data_zip(path)
		"images":
			read = DataTransfer.read_images_zip(path)
		_:
			read = ArmyFiles.read_zip(path)
	var left_out: String = _skipped_text(PackedStringArray(read["skipped"]))
	if str(read["error"]) != "":
		_set_status(Lang.t("Import failed") + ": " + str(read["error"]) + left_out.replace("\n", " "), true)
		return
	var files: Dictionary = read["files"]
	var text: String
	match what:
		"data":
			text = Lang.t("The zip holds %d unit data file(s). They replace the files of the same name (cards, your own cards, formations, nations); other files stay as they are.") % files.size()
		"images":
			text = Lang.t("The zip holds %d card picture(s). They replace the pictures of those cards.") % files.size()
		_:
			_confirm_army_zip(read, left_out)
			return
	UIUtil.confirm(self, Lang.t(str(ZIP_IMPORT_TITLES[what])), text + left_out, Lang.t("Import"),
			write_import.bind(what, files))


## Saved armies zip: says what it holds; armies whose name is already used (a saved army or a player's army) are
## either given free names ("Red Guard (2)") or, when the saved file is the same (same name and nation), replace it.
func _confirm_army_zip(read: Dictionary, left_out: String) -> void:
	var files: Dictionary = read["files"]
	var names: Dictionary = read["names"]
	var replace: Array = read["replace"]
	var clash: Array = read["clash"]
	var text: String = Lang.t("The zip holds %d saved army file(s).") % files.size()
	var renamed: Array = read["renamed"]
	if not renamed.is_empty():
		text += "\n\n" + Lang.t("Armies with the same name inside the zip were renamed:") + "\n- " + "\n- ".join(PackedStringArray(renamed))
	var conflicts: Array = replace.duplicate()
	for f: String in clash:
		if not f in conflicts:
			conflicts.append(f)
	if conflicts.is_empty():
		UIUtil.confirm(self, Lang.t("Import saved armies"), text + left_out, Lang.t("Import"), write_import.bind("armies", files))
		return
	var shown: PackedStringArray = []
	for f: String in conflicts.slice(0, 15):
		shown.append(str(names.get(f, f)) + (Lang.t(" (same saved file)") if f in replace else ""))
	text += "\n\n" + Lang.t("These names are already used by a saved army or a player's army:") + "\n- " + "\n- ".join(shown) \
			+ ("\n- ..." if conflicts.size() > 15 else "")
	text += "\n\n" + Lang.t("Import them under free names (\"Name (2)\"), or replace the saved armies that have the same name and nation (the others are still renamed)?")
	var dlg: ConfirmationDialog = UIUtil.confirm(self, Lang.t("Import saved armies"), text + left_out,
			Lang.t("Import with new names"), func() -> void: import_army_zip(read, false))
	if not replace.is_empty():
		dlg.add_button(Lang.t("Replace same-named"), true, "replace")
		dlg.custom_action.connect(func(action: StringName) -> void:
			if action == &"replace":
				dlg.hide()
				dlg.queue_free()
				import_army_zip(read, true))


## Writes a saved armies zip read by ArmyFiles.read_zip: names already used become free ones; with `replace`, the
## armies whose saved file exists (same name and nation) replace it instead. -> {"count", "error"}
func import_army_zip(read: Dictionary, replace: bool) -> Dictionary:
	var which: Array = []
	for f: String in read["clash"]:
		if not (replace and f in read["replace"]):
			which.append(f)
	if not replace:
		for f: String in read["replace"]:
			if not f in which:
				which.append(f)
	var ren: Dictionary = ArmyFiles.rename_zip_files(read["files"], read["names"], which)
	var res: Dictionary = write_import("armies", ren["files"])
	var renamed: Array = ren["renamed"]
	if str(res["error"]) == "" and not renamed.is_empty():
		_set_status(_status.text + " " + Lang.t("Renamed: %s.") % ", ".join(PackedStringArray(renamed)), false)
	return res


## Writes what read_zip found. -> {"count", "error"}
func write_import(what: String, files: Dictionary) -> Dictionary:
	var res: Dictionary
	match what:
		"data":
			res = DataTransfer.import_data(files)
			UnitDatabase.reload_all()
		"images":
			res = DataTransfer.import_images(files)
		_:
			res = ArmyFiles.import_zip_files(files)
	if str(res["error"]) != "":
		_set_status(Lang.t("Import failed") + ": " + Lang.t("%d file(s) written before the problem.") % int(res["count"])
				+ " " + str(res["error"]), true)
	elif what == "data":
		_set_status(Lang.t("%d file(s) imported. The cards and formations were read again.") % int(res["count"]), false)
	elif what == "images":
		_set_status(Lang.t("%d picture(s) imported.") % int(res["count"]), false)
	else:
		_set_status(Lang.t("Imported %d saved army file(s). Load them into a player in Armies > Saved armies.") % int(res["count"]), false)
	_data_changed()
	return res


## The first entries of a zip that were left out, as extra lines for a message.
static func _skipped_text(skipped: PackedStringArray) -> String:
	if skipped.is_empty():
		return ""
	var shown: PackedStringArray = skipped.slice(0, 10)
	var out: String = "\n\n" + Lang.t("Left out (%d):") % skipped.size() + "\n- " + "\n- ".join(shown)
	if skipped.size() > shown.size():
		out += "\n- ..."
	return out


# ------------------------------------------------------------------ one saved army file

## Asks for the name and description the exported file gets (filled in with the army's own), then where to save it.
func _export_army_file() -> void:
	var a: Army = army()
	if a == null:
		return
	ArmyNameDialog.open(self, Lang.t("Export army file"), Lang.t("Save as..."),
			Lang.t("The file gets this name and description. The army in the program keeps its own."),
			a.army_name, a.description,
			func(n: String) -> String: return ArmyFiles.name_use(n, a, a.saved_path),
			func(n: String, desc: String) -> void:
				UIUtil.file_dialog(self, Lang.t("Export army file"), ["*.json ; Saved armies"], true,
						ArmyFiles.file_name_for(n, a.nation),
						func(path: String) -> void: export_army_file(a, path, n, desc)))


## Writes the army file (".json" added when missing) and says so in the window. Returns "" or the error text.
func export_army_file(a: Army, path: String, export_name: String, export_description: String) -> String:
	if path.get_extension().to_lower() != "json":
		path += ".json"
	var err: String = ArmyFiles.export_file(a, path, export_name, export_description)
	if err != "":
		_set_status(Lang.t("Export failed") + ": " + err, true)
	else:
		_set_status(Lang.t("Saved %s as %s") % [export_name, path], false)
	return err


func _choose_army_file() -> void:
	UIUtil.file_dialog(self, Lang.t("Import a saved army"), ["*.json ; Saved armies"], false, "", import_army_file)


## Copies a saved army file into the saved_army folder. When its name is already used (a saved army or a player's
## army), asks for another name (and description); when the saved file is the same (same name and nation), that
## window also offers to replace it.
func import_army_file(source: String) -> void:
	var res: Dictionary = ArmyFiles.load_file(source)
	var a: Army = res["army"]
	if a == null:
		_set_status(str(res["error"]), true)
		return
	var target: String = ArmyFiles.path_for(a)
	if ProjectSettings.globalize_path(target) == ProjectSettings.globalize_path(source):
		_set_status(Lang.t("That file is already in the saved_army folder."), false)
		return
	var used: String = ArmyFiles.name_use(a.army_name)
	if used == "":
		_copy_army_file(source)
		return
	var check: Callable = func(n: String) -> String: return ArmyFiles.name_use(n)
	var same_file: bool = FileAccess.file_exists(target)
	var d: ArmyNameDialog = ArmyNameDialog.open(self, Lang.t("Import a saved army"), Lang.t("Import"),
			Lang.t("The name %s is already used by %s. Import the army under another name%s.") % [a.army_name, used,
					Lang.t(", or replace the saved one") if same_file else ""],
			a.army_name, a.description, check,
			func(n: String, desc: String) -> void: _copy_army_file(source, n, desc),
			Lang.t("Replace the saved one") if same_file else "", _copy_army_file.bind(source))
	d.set_values(ArmyFiles.free_name(a.army_name, check), a.description)


func _copy_army_file(source: String, new_name: String = "", new_description: String = "") -> void:
	var r: Dictionary = ArmyFiles.import_file(source, new_name, new_description)
	if str(r["error"]) != "":
		_set_status(str(r["error"]), true)
	else:
		_set_status(Lang.t("Imported as %s. Load it into a player in Armies > Saved armies.") % str(r["path"]).get_file(), false)
	_data_changed()


func _set_status(text: String, bad: bool) -> void:
	_status.text = text
	UIUtil.set_color(_status, UIUtil.BAD if bad else UIUtil.GOOD)
