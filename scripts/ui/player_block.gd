class_name PlayerBlock
extends PanelContainer
## One player's summary on the Armies overview: name, main army, number of units, points, models and
## the split between Armored / Ground / Air. Click the block to open that player's army list.

signal opened(index: int)

const CATEGORY_NAMES := ["Armoured", "Ground", "Air"]
const NODES := ["Armoured", "Ground", "Air"]   # node names in the scene

var index: int = 0
var _army: Army


## A new block (scenes/player_block.tscn) showing roster player `player_index`.
static func make(player_index: int, army: Army) -> PlayerBlock:
	return (load("res://scenes/player_block.tscn") as PackedScene).instantiate().setup(player_index, army)


func setup(player_index: int, army: Army) -> PlayerBlock:
	index = player_index
	_army = army
	var color: Color = UnitSheet.color_for(_army.nation) if _army.nation != "" else Color(0.4, 0.4, 0.4)
	(%TitleBar as PanelContainer).add_theme_stylebox_override("panel", AppTheme.box(color, UIDefs.CLEAR, 0, 10, 8, 6))
	(%Caption as Label).text = Lang.t("PLAYER %d") % (index + 1)
	(%Title as Label).text = Lang.t(_army.army_name).to_upper()
	var icon: Texture2D = PrintAssets.emblem_icon(_army.nation, 104) if _army.nation != "" else null
	for side: TextureRect in [%LeftEmblem, %RightEmblem]:
		side.texture = icon
		side.visible = icon != null
	(%Body as Control).set("FrameColor", color)
	_fill()
	_pass_mouse(self)
	return self


func _fill() -> void:
	var total: int = _army.total_points()
	_set_value("MainArmy", RulesDB.nation_label(_army.nation) if _army.nation != "" else Lang.t("not chosen"))
	if _army.use_formations:
		var support: int = _army.support_entries().size()
		_set_value("Units", Lang.t("%d  (formation %d, support %d)") % [_army.entries.size(), _army.entries.size() - support, support])
	else:
		_set_value("Units", Lang.t("%d  (%d different)") % [_army.entries.size(), _army.groups().size()])
	var pts: String = "%d" % total
	var pts_color: Color = UIDefs.INK
	if _army.points_limit > 0:
		pts += " / %d" % _army.points_limit
		pts_color = UIDefs.GOOD if total <= _army.points_limit else UIDefs.BAD
	_set_value("Points", pts, pts_color)
	var left: int = _army.points_limit - total
	(%Body.get_node("Rows/PointsLeft") as Control).visible = _army.points_limit > 0
	_set_value("PointsLeft", (Lang.t("%d left") % left) if left >= 0 else (Lang.t("%d over the limit") % -left), pts_color)
	_set_value("Models", str(_army.total_models()))
	# the bar split by the number of units of each type, and its legend
	var counts: Array = _army.category_counts()
	var points: Array = _army.category_points()
	var any: bool = false
	for i in 3:
		var seg: ColorRect = %Body.get_node("Rows/Bar/" + NODES[i])
		seg.visible = int(counts[i]) > 0
		seg.size_flags_stretch_ratio = maxf(float(counts[i]), 0.001)
		any = any or seg.visible
		var col: Node = %Body.get_node("Rows/Legend/" + NODES[i])
		(col.get_node("Name") as Label).text = Lang.t(String(CATEGORY_NAMES[i])).to_upper()
		(col.get_node("Count") as Label).text = Lang.t("%d unit(s)") % int(counts[i])
		(col.get_node("Points") as Label).text = Lang.t("%d pts") % int(points[i])
	(%Body.get_node("Rows/Bar/Empty") as Control).visible = not any


func _set_value(row: String, value: String, value_color: Color = UIDefs.INK) -> void:
	var l: Label = %Body.get_node("Rows/" + row + "/Value")
	l.text = value
	l.add_theme_color_override("font_color", value_color)


func _gui_input(event: InputEvent) -> void:
	var mb: InputEventMouseButton = event as InputEventMouseButton
	if mb != null and mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
		opened.emit(index)


## Everything inside the block lets the click through to the block itself.
func _pass_mouse(node: Node) -> void:
	for c in node.get_children():
		var ctl: Control = c as Control
		if ctl != null:
			ctl.mouse_filter = Control.MOUSE_FILTER_PASS
		_pass_mouse(c)
