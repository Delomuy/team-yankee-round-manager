class_name BattleEndScreen
extends VBoxContainer
## The page shown when a battle ends (user request 2026-11-22): the result, every side's losses and shooting, the
## awards (Best unit, Deadliest unit ...), every unit and the units lost in order (BattleStats.report_bbcode). It sits
## inside the BattleScreen, which hides its own bars while it is shown. "Back to the battle" lets the players look at
## the battle again or play on; ending it again replaces the saved statistics of that battle.

signal back_to_battle
signal armies_requested

var record: Dictionary = {}
var _title: Control
var _title_holder: VBoxContainer
var _saved_note: Label
var _report: RichTextLabel


func _init() -> void:
	size_flags_horizontal = Control.SIZE_EXPAND_FILL
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_theme_constant_override("separation", 8)
	_title_holder = UIUtil.vbox(0)
	add_child(_title_holder)
	_report = UIUtil.rich(300)
	_report.add_theme_color_override("default_color", UIUtil.INK)
	_report.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var frame: Control = UIUtil.paper_frame(_report, AppTheme.EDGE, 8, 14, 10, 2)
	frame.size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_child(frame)
	var row: HBoxContainer = UIUtil.hbox(10)
	_saved_note = UIUtil.label("", UIUtil.MUTED)
	_saved_note.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_saved_note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	row.add_child(_saved_note)
	var back: Button = UIUtil.button("< Back to the battle", func() -> void: back_to_battle.emit())
	back.tooltip_text = "Look at the battle again or play on. Ending it again updates these statistics."
	row.add_child(back)
	row.add_child(UIUtil.button("Battle statistics...", func() -> void: BattleStatsDialog.open(self, str(record.get("id", "")))))
	row.add_child(UIUtil.button("Edit armies", func() -> void: armies_requested.emit()))
	add_child(UIUtil.paper_frame(row, AppTheme.EDGE, 6, 10, 4, 1))


## Shows `rec` (BattleStats.finish); `saved_path` = its file ("" = it could not be saved).
func show_record(rec: Dictionary, saved_path: String) -> void:
	record = rec
	UIUtil.clear_children(_title_holder)
	var winner: int = int((rec.get("result", {}) as Dictionary).get("winner", -1))
	var color: Color = AppTheme.BROWN
	if winner >= 0:
		for p in (rec.get("players", []) as Array).size():
			var pr: Dictionary = rec["players"][p]
			if int(pr["team"]) == winner:
				color = Color.html(str(pr["color"]))
				break
	_title = UIUtil.title_bar(Lang.t("Battle over"), Lang.t("after %d round(s)") % int(rec.get("rounds", 0)), color, 24)
	_title_holder.add_child(_title)
	_report.text = BattleStats.report_bbcode(rec)
	_report.scroll_to_line(0)
	_saved_note.text = (Lang.t("Saved with the other battles: Settings > Battle statistics. (%s)") % saved_path.get_file()) if saved_path != "" \
			else Lang.t("These statistics could not be saved.")
