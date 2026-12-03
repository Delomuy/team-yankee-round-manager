class_name UIActions
extends RefCounted
## The UIUtil helpers that take a callback (a button, a question window, a file box, a clickable card). They stay
## GDScript while their callers are GDScript: C# receives GDScript lambdas as null. Everything else is in UIUtil (C#).


## A native file explorer to save (`save` true) or open one file; `on_selected(path)` gets the chosen path. The
## window frees itself when closed. `filters` like "*.zip ; Zip files". Every export and import uses it.
static func file_dialog(host: Node, title: String, filters: Array, save: bool, current_file: String,
		on_selected: Callable) -> FileDialog:
	var fd: FileDialog = FileDialog.new()
	fd.access = FileDialog.ACCESS_FILESYSTEM
	fd.use_native_dialog = true
	fd.file_mode = FileDialog.FILE_MODE_SAVE_FILE if save else FileDialog.FILE_MODE_OPEN_FILE
	fd.title = title
	fd.filters = PackedStringArray(filters)
	if save and current_file != "":
		fd.current_file = current_file
	fd.file_selected.connect(func(path: String) -> void:
		fd.queue_free()
		on_selected.call(path))
	fd.canceled.connect(fd.queue_free)
	host.add_child(fd)
	fd.popup_centered_ratio(0.7)
	return fd


## A question window: `ok` runs `action`, Cancel does nothing (frees itself). Added to the root window, so it also
## works from a hidden page.
static func confirm(host: Node, title: String, text: String, ok: String, action: Callable) -> ConfirmationDialog:
	var dlg: ConfirmationDialog = ConfirmationDialog.new()
	dlg.title = title
	dlg.dialog_text = text
	dlg.dialog_autowrap = true
	dlg.min_size = Vector2i(520, 0)
	dlg.ok_button_text = ok
	dlg.confirmed.connect(action)
	dlg.confirmed.connect(dlg.queue_free)
	dlg.canceled.connect(dlg.queue_free)
	(host.get_tree().root if host.is_inside_tree() else host).add_child(dlg)
	dlg.popup_centered()
	return dlg


static func button(text: String, handler: Callable) -> Button:
	var b := Button.new()
	b.text = text
	b.pressed.connect(handler)
	return b


## A framed card that runs `action` when clicked (the nation and formation cards of the Cards and Formations sections).
static func clickable_card(content: Control, color: Color, action: Callable, tip: String) -> PanelContainer:
	var frame: PanelContainer = UIUtil.paper_frame(content, color, 10, 10, 8, 2, Color.WHITE, Color(0, 0, 0, 0))
	frame.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	frame.tooltip_text = tip
	frame.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
	_ignore_mouse(content)
	frame.gui_input.connect(func(ev: InputEvent) -> void:
		var mb: InputEventMouseButton = ev as InputEventMouseButton
		if mb != null and mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
			action.call())
	return frame


static func _ignore_mouse(n: Node) -> void:
	if n is Control:
		(n as Control).mouse_filter = Control.MOUSE_FILTER_IGNORE
	for c in n.get_children():
		_ignore_mouse(c)
