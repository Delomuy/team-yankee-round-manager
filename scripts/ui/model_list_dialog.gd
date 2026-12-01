class_name ModelListDialog
extends AcceptDialog
## "Model list..." (Import, export and print, ExportDialog): shows the models of an army and how many of each (ArmyModelList) as text that
## can be copied to the clipboard or saved as a .txt file.

var _army: Army
var _text: String = ""
var _status: Label


static func open(host: Node, army: Army) -> ModelListDialog:
	var d: ModelListDialog = ModelListDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build(army)
	d.popup_centered()
	UIUtil.settle_popup(d)
	return d


func _build(army: Army) -> void:
	_army = army
	_text = ArmyModelList.text(army)
	title = Lang.t("Model list")
	ok_button_text = Lang.t("Close")
	confirmed.connect(queue_free)
	canceled.connect(queue_free)
	add_button(Lang.t("Copy to clipboard"), false, "copy")
	add_button(Lang.t("Save as .txt..."), false, "save")
	custom_action.connect(_on_action)
	var v: VBoxContainer = UIUtil.vbox(8)
	var te: TextEdit = TextEdit.new()
	te.text = _text
	te.editable = false
	te.custom_minimum_size = Vector2(640, 460)
	te.add_theme_color_override("font_readonly_color", UIUtil.INK)
	v.add_child(te)
	_status = UIUtil.label("")
	UIUtil.wrap_label(_status, 640)
	v.add_child(_status)
	add_child(v)


func _on_action(action: StringName) -> void:
	if action == &"copy":
		DisplayServer.clipboard_set(_text)
		_status.text = Lang.t("Copied to the clipboard.")
		_status.add_theme_color_override("font_color", UIUtil.GOOD)
	elif action == &"save":
		_choose_file()


func _choose_file() -> void:
	var base: String = _army.army_name.validate_filename() if _army.army_name != "" else "army"
	UIUtil.file_dialog(self, Lang.t("Save model list"), ["*.txt ; Text files"], true, base + " models.txt", save_to)


## Writes the list to `path` (".txt" added when missing) and says so in the window.
func save_to(path: String) -> void:
	if path.get_extension().to_lower() != "txt":
		path += ".txt"
	var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		_status.text = Lang.t("Could not write %s") % path
		_status.add_theme_color_override("font_color", UIUtil.BAD)
		return
	f.store_string(_text)
	f.close()
	_status.text = Lang.t("Saved to %s") % path
	_status.add_theme_color_override("font_color", UIUtil.GOOD)
