class_name ProgramFolders
extends RefCounted
## The folders where the program keeps its files, and opening them in the system's file explorer. Shown in Settings
## (Program folders) and in Import, export and print (Folders tab). Run from the editor most files live in the
## project (res://); an exported program writes to its user folder (user://), see each class's save_dir / folder.


## [{"name", "what", "path"}]: every folder, as an absolute path the system understands.
static func list() -> Array:
	var editor: bool = OS.has_feature("editor")
	var program: String = ProjectSettings.globalize_path("res://") if editor else OS.get_executable_path().get_base_dir()
	var out: Array = [
		{"name": "Program", "what": "Where the program itself is.", "path": program},
		{"name": "Unit data", "what": "Cards, your own cards, formations and added nations, one folder per nation.",
				"path": ProjectSettings.globalize_path("res://data" if editor else "user://custom_units")},
		{"name": "Saved armies", "what": "One file per saved army.", "path": ArmyFiles.folder_global()},
		{"name": "Battle statistics", "what": "One file per battle that has ended.", "path": BattleStats.folder_global()},
		{"name": "Card pictures", "what": "Pictures named after the card id, like TU102.png.",
				"path": ProjectSettings.globalize_path(CardImages.save_dir())},
		{"name": "Model icons", "what": "Icons of the models in battle.",
				"path": ProjectSettings.globalize_path(ModelIcons.save_dir())},
		{"name": "Flags and emblems", "what": "Used on printed cards and in the program.",
				"path": ProjectSettings.globalize_path(PrintAssets.save_dir())},
		{"name": "Settings and logs", "what": "settings.cfg, the title picture and the run logs (logs/godot.log).",
				"path": OS.get_user_data_dir()},
	]
	return out


## Opens `path` in the file explorer (made first when it does not exist yet). -> "" or what went wrong.
static func open(path: String) -> String:
	if not DirAccess.dir_exists_absolute(path):
		var err: Error = DirAccess.make_dir_recursive_absolute(path)
		if err != OK:
			return Lang.t("Could not make the folder %s (error %d)") % [path, err]
	var e: Error = OS.shell_open(path)
	return "" if e == OK else Lang.t("Could not open %s (error %d)") % [path, e]


## One row per folder: name, what is in it, its path and an Open button. `width` = the space for the texts;
## `compact`: what is in it only as the tooltip (the Import, export and print window must fit the screen).
static func rows(width: float, compact: bool = false) -> VBoxContainer:
	var v: VBoxContainer = UIUtil.vbox(2 if compact else 4)
	var status: Label = UIUtil.label("", UIUtil.BAD)
	for f: Dictionary in list():
		var row: HBoxContainer = UIUtil.hbox(8)
		var text: VBoxContainer = UIUtil.vbox(0)
		text.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		text.add_child(UIUtil.bold_label(Lang.t(str(f["name"])), 15, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
		if compact:
			text.tooltip_text = Lang.t(str(f["what"]))
		else:
			text.add_child(UIUtil.wrap_label(UIUtil.label(Lang.t(str(f["what"])), UIUtil.MUTED), width))
		var p: Label = UIUtil.wrap_label(UIUtil.label(str(f["path"]), AppTheme.BROWN), width)
		p.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
		text.add_child(p)
		row.add_child(text)
		var path: String = f["path"]
		var b: Button = UIUtil.button("Open folder", func() -> void: status.text = open(path))
		b.custom_minimum_size = Vector2(160, 0)
		b.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		row.add_child(b)
		v.add_child(UIUtil.paper_frame(row, AppTheme.EDGE, 6, 10, 3, 1))
	UIUtil.wrap_label(status, width)
	v.add_child(status)
	return v
