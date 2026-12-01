class_name BattleStatsDialog
extends AcceptDialog
## The statistics of the saved battles (user request 2026-11-22; Settings > Battle statistics, and the end-of-battle
## page). Two tabs: "Past battles" = the list of every saved battle (BattleStats.list, newest first) and the
## end-of-battle page of the one picked (BattleStats.report_bbcode), with "Delete this battle..."; "Global statistics"
## = every saved battle together (BattleStats.global_bbcode).

const TAB_PAST := 0
const TAB_GLOBAL := 1

var _tabs: TabContainer
var _list: ItemList
var _report: RichTextLabel
var _global: RichTextLabel
var _records: Array = []


## Opens the window on `host`'s window, with the battle `select_id` picked ("" = the newest).
static func open(host: Node, select_id: String = "") -> BattleStatsDialog:
	var dlg: BattleStatsDialog = BattleStatsDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(dlg)
	dlg.refresh(select_id)
	dlg.popup_centered(Vector2i(1440, 800))
	return dlg


func _init() -> void:
	title = "Battle statistics"
	ok_button_text = "Close"
	add_button("Delete this battle...", false, "delete")
	add_button("Open folder", false, "folder")
	custom_action.connect(_on_action)
	confirmed.connect(queue_free)
	canceled.connect(queue_free)
	_tabs = TabContainer.new()
	_tabs.custom_minimum_size = Vector2(1400, 700)

	var past: HBoxContainer = UIUtil.hbox(10)
	var left: VBoxContainer = UIUtil.vbox(4)
	left.custom_minimum_size = Vector2(400, 0)
	left.add_child(UIUtil.bold_label("Saved battles, newest first", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	_list = ItemList.new()
	_list.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_list.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	_list.item_selected.connect(_show_battle)
	left.add_child(_list)
	past.add_child(left)
	_report = _rich()
	past.add_child(UIUtil.expand(UIUtil.paper_frame(_report, AppTheme.EDGE, 8, 12, 8, 2), true, true))
	_tabs.add_child(past)
	_tabs.set_tab_title(TAB_PAST, Lang.t("Past battles"))

	_global = _rich()
	var g: Control = UIUtil.paper_frame(_global, AppTheme.EDGE, 8, 12, 8, 2)
	_tabs.add_child(g)
	_tabs.set_tab_title(TAB_GLOBAL, Lang.t("Global statistics"))
	add_child(_tabs)


func _rich() -> RichTextLabel:
	var r: RichTextLabel = UIUtil.rich(300)
	r.add_theme_color_override("default_color", UIUtil.INK)
	r.size_flags_vertical = Control.SIZE_EXPAND_FILL
	r.selection_enabled = true
	return r


## Reads the saved battles again and picks `select_id` ("" = the newest).
func refresh(select_id: String = "") -> void:
	_records = BattleStats.list()
	_list.clear()
	var pick: int = 0
	for i in _records.size():
		var rec: Dictionary = _records[i]
		_list.add_item(BattleStats.summary_line(rec))
		_list.set_item_tooltip(i, str(rec.get("_path", "")).get_file())
		if str(rec.get("id", "")) == select_id:
			pick = i
	if _records.is_empty():
		_report.text = "[color=#555555]%s[/color]" % Lang.t("No battle has been saved yet. Battles are saved when they end (the 'End battle' button, or when only one side is left).")
	else:
		_list.select(pick)
		_show_battle(pick)
	_global.text = BattleStats.global_bbcode(_records)


func _show_battle(i: int) -> void:
	if i < 0 or i >= _records.size():
		return
	_report.text = BattleStats.report_bbcode(_records[i])
	_report.scroll_to_line(0)


## The picked battle (its record), or {} when none.
func selected_record() -> Dictionary:
	var sel: PackedInt32Array = _list.get_selected_items()
	if sel.is_empty() or sel[0] >= _records.size():
		return {}
	return _records[sel[0]]


## Shows "Past battles" or "Global statistics".
func show_tab(i: int) -> void:
	_tabs.current_tab = i


func _on_action(action: StringName) -> void:
	if action == &"folder":
		ProgramFolders.open(BattleStats.folder_global())
	elif action == &"delete":
		var rec: Dictionary = selected_record()
		if rec.is_empty():
			return
		var dlg: ConfirmationDialog = ConfirmationDialog.new()
		dlg.title = "Delete battle"
		dlg.dialog_text = Lang.t("Delete the statistics of this battle?\n%s\nThis cannot be undone.") % BattleStats.summary_line(rec)
		dlg.dialog_autowrap = true
		dlg.min_size = Vector2i(560, 0)
		dlg.ok_button_text = "Delete"
		dlg.confirmed.connect(func() -> void:
			BattleStats.delete(str(rec.get("_path", "")))
			refresh())
		dlg.confirmed.connect(dlg.queue_free)
		dlg.canceled.connect(dlg.queue_free)
		add_child(dlg)
		dlg.popup_centered()
