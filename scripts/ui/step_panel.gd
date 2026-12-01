class_name StepPanel
extends VBoxContainer
## Base class for the panels of the round manager (one per step of the turn).

var state: BattleState


func setup(s: BattleState) -> void:
	state = s
	build()


## Subclasses create their controls here.
func build() -> void:
	pass


func show_card(u: UnitInstance) -> void:
	CardView.popup(u.data, self)


func unit_text(u: UnitInstance) -> String:
	return "%s  [%d/%d]" % [u.label, u.active_teams().size(), u.total_teams()]


func player_title(step: String) -> String:
	return "%s - %s" % [Lang.t(step), state.active_name()]


# ------------------------------------------------------------------ where a model is (used by the Movement step)

## Vehicle models of the same player that are still alive.
func carriers_of(owner_id: int) -> Array:
	var out: Array = []
	for u: UnitInstance in state.living(owner_id):
		for t in u.teams:
			if t.is_vehicle and t.is_alive():
				out.append(t)
	return out


## The drop-down of one infantry model: On foot / In a building / Inside X / On top of X.
## A model that got out of a vehicle during the game cannot get into a vehicle again (buildings are still allowed).
func place_option(u: UnitInstance, t: TeamState) -> OptionButton:
	var opt: OptionButton = OptionButton.new()
	opt.custom_minimum_size = Vector2(230, 0)
	var choices: Array = [["foot", null, false], ["building", null, false]]
	opt.add_item("On foot")
	opt.add_item("In a building")
	var current: int = 1 if t.in_building and not t.mounted() else 0
	for c: TeamState in carriers_of(u.owner_id):
		for top in [false, true]:
			var on_top: bool = top
			var here: bool = t.mounted() and t.carrier == c and t.on_top == on_top
			var free: int = state.free_places(c, on_top)
			if not here and (free <= 0 or (on_top and not c.rides_on_top_ok)):
				continue
			if here:
				current = choices.size()
			choices.append(["carrier", c, on_top])
			opt.add_item(Lang.t("%s %s  (%d free)") % ["On top of" if on_top else "Inside", c.team_name, free])
	opt.select(current)
	opt.tooltip_text = "Where this model is. A Team cannot Mount and Dismount in the same turn, and dismounts before its Transport moves."
	opt.item_selected.connect(_on_place_chosen.bind(t, choices))
	return opt


func _on_place_chosen(index: int, t: TeamState, choices: Array) -> void:
	var choice: Array = choices[index]
	match String(choice[0]):
		"foot":
			state.set_in_building(t, false)
			state.mount(t, null)
		"building":
			state.set_in_building(t, true)
		_:
			state.mount(t, choice[1], bool(choice[2]))
	rebuild.call_deferred()


func rebuild() -> void:
	UIUtil.clear_children(self)
	build()


# ------------------------------------------------------------------ model grids (Artillery and Assault steps)

## A titled parchment box for a grid of model tiles; add the content to `box`. It grows with its tiles (the step
## panel scrolls as a whole: a scroll area of its own here gave the step two or three scrollbars). `height` is kept
## as the smallest height so an empty grid still shows where the models go.
func grid_frame(title: String, box: VBoxContainer, color: Color, height: float = 120.0) -> Control:
	var v: VBoxContainer = UIUtil.vbox(4)
	v.add_child(UIUtil.title_bar(title, "", color, 14))
	box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	box.custom_minimum_size = Vector2(0, minf(height, 120.0))
	v.add_child(box)
	var frame: PanelContainer = UIUtil.paper_frame(v, color, 10, 6, 6, 2)
	frame.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	return frame


## A small "Card" button that opens the unit's card (put beside a unit's name).
static func card_button(u: UnitInstance, host: Node) -> Button:
	var b: Button = UIUtil.button("Card", func() -> void: CardView.popup(u.data, host))
	b.add_theme_font_size_override("font_size", 11)
	b.custom_minimum_size = Vector2(0, 22)
	b.focus_mode = Control.FOCUS_NONE
	b.tooltip_text = "Show the unit's card"
	return b


## The heading of a unit above its model tiles, with a "Card" button beside it. With `on_unit` the name is a flat
## button: a click calls on_unit(u) (used to choose every model of the unit at once).
func unit_heading(u: UnitInstance, on_unit: Callable = Callable()) -> Control:
	var row: HBoxContainer = UIUtil.hbox(6)
	row.add_child(_unit_name(u, on_unit))
	row.add_child(card_button(u, self))
	return row


func _unit_name(u: UnitInstance, on_unit: Callable) -> Control:
	var info: String = u.label
	if u.moved():
		info += "   (" + Lang.t(UnitInstance.MOVE_NAMES[u.move_mode]) + ")"
	if u.pinned:
		info += Lang.t("   PINNED")
	if not on_unit.is_valid():
		return UIUtil.bold_label(info, 12, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	var b: Button = Button.new()
	b.flat = true
	b.text = info + "   " + Lang.t("(click: all models)")
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	b.add_theme_font_size_override("font_size", 12)
	b.add_theme_font_override("font", UIUtil.bold_font())
	UIUtil.ink_text(b)
	b.tooltip_text = "Click the unit's name to choose all of its models (click again to drop them)."
	b.mouse_filter = Control.MOUSE_FILTER_PASS
	b.pressed.connect(on_unit.bind(u))
	return b


## Fills `box` with every unit as a heading and its models as tiles. `chosen` = the models that get the frame `mark`
## (ModelTile.Mark); `on_click` is called with (model, unit); `on_unit` (optional) with (unit) when its name is clicked.
func fill_models(box: VBoxContainer, units: Array, chosen: Array, mark: int, on_click: Callable,
		on_unit: Callable = Callable()) -> void:
	UIUtil.clear_children(box)
	for u: UnitInstance in units:
		box.add_child(unit_heading(u, on_unit))
		var flow: HFlowContainer = HFlowContainer.new()
		flow.add_theme_constant_override("h_separation", 5)
		flow.add_theme_constant_override("v_separation", 5)
		for m in u.teams:
			var tile: ModelTile = ModelTile.new().setup(u, m, state.player_color(u.owner_id))
			tile.set_mark(mark if chosen.has(m) else ModelTile.Mark.NONE)
			tile.clicked.connect(on_click.bind(u))
			flow.add_child(tile)
		box.add_child(flow)
	if units.is_empty():
		box.add_child(UIUtil.note("Nobody here."))


# ------------------------------------------------------------------ the target window (Shooting and Artillery steps)

var _pick_dlg: AcceptDialog = null     # the target window while it is open
var _pick_player: int = -1             # the enemy army shown in it
var _pick_box: VBoxContainer
var _pick_hint: Label
var _pick_error: Label
var _pick_fill: Callable               # fill(box, units): puts the units' model tiles in the window
var _pick_close: Callable              # called when the window is closed


## The enemy players that still have units, in turn order.
func enemy_players() -> Array:
	var out: Array = []
	for u: UnitInstance in state.enemy_living():
		if not out.has(u.owner_id):
			out.append(u.owner_id)
	return out


## Opens a window with the enemy models (user request 2026-11-21: they are not shown in the step itself). With several
## enemy players their armies are buttons on top; `first_player` is shown first (-1 = the first army). `fill(box, units)`
## draws the chosen army's units, `on_close()` runs when the window closes. Call refresh_picker after every click.
## `title` and `intro` are shown as given: pass Lang.t("...").
func open_picker(title: String, intro: String, first_player: int, fill: Callable, on_close: Callable) -> void:
	var players: Array = enemy_players()
	if players.is_empty():
		return
	_pick_player = first_player if players.has(first_player) else int(players[0])
	_pick_fill = fill
	_pick_close = on_close
	if is_instance_valid(_pick_dlg):
		_pick_dlg.queue_free()
	_pick_dlg = AcceptDialog.new()
	_pick_dlg.title = title
	_pick_dlg.ok_button_text = "Done"
	_pick_dlg.exclusive = false                       # the units' Card buttons open windows of their own
	var v: VBoxContainer = UIUtil.vbox(6)
	if players.size() > 1:
		v.add_child(UIUtil.bold_label("1. Which army?", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
		var row: HBoxContainer = UIUtil.hbox(8)
		var group: ButtonGroup = ButtonGroup.new()
		for p in players:
			var b: Button = UIUtil.button(str(state.player_names[int(p)]), _on_pick_player.bind(int(p)))
			b.toggle_mode = true
			b.button_group = group
			b.set_pressed_no_signal(int(p) == _pick_player)
			row.add_child(b)
		v.add_child(row)
		intro = Lang.t("2. %s") % intro
	v.add_child(UIUtil.bold_label(intro, 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	_pick_hint = UIUtil.bold_label("", 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	v.add_child(_pick_hint)
	_pick_error = UIUtil.bold_label("", 13, UIUtil.BAD, HORIZONTAL_ALIGNMENT_LEFT)
	_pick_error.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_pick_error.custom_minimum_size = Vector2(860, 0)
	_pick_error.visible = false
	v.add_child(_pick_error)
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.custom_minimum_size = Vector2(880, 420)
	_pick_box = UIUtil.vbox(4)
	_pick_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(_pick_box)
	v.add_child(scroll)
	_pick_dlg.add_child(v)
	add_child(_pick_dlg)
	_pick_dlg.confirmed.connect(close_picker)
	_pick_dlg.canceled.connect(close_picker)
	_fill_picker()
	_pick_dlg.popup_centered()


func picker_open() -> bool:
	return is_instance_valid(_pick_dlg)


func close_picker() -> void:
	if is_instance_valid(_pick_dlg):
		_pick_dlg.queue_free()
	_pick_dlg = null
	if _pick_close.is_valid():
		_pick_close.call()


func _on_pick_player(p: int) -> void:
	_pick_player = p
	_fill_picker()


func _fill_picker() -> void:
	if not picker_open():
		return
	var units: Array = []
	for u: UnitInstance in state.enemy_living():
		if u.owner_id == _pick_player:
			units.append(u)
	_pick_fill.call(_pick_box, units)


## Redraws the open window with `hint` (black) and `problem` (red, "" = none).
func refresh_picker(hint: String, problem: String) -> void:
	if not picker_open():
		return
	_fill_picker()
	_pick_hint.text = hint
	_pick_error.text = problem
	_pick_error.visible = problem != ""


## A step heading with a "How it works" button that shows `help` (already translated: pass Lang.t("...")), and `buttons`
## on the right. The help used to be a paragraph under the heading; as a button the step fits on one screen.
func step_top(title: String, help: String, buttons: Array) -> HBoxContainer:
	var top: HBoxContainer = UIUtil.hbox(8)
	var head: Label = UIUtil.heading(player_title(title))
	head.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.mouse_filter = Control.MOUSE_FILTER_PASS
	head.tooltip_text = help
	top.add_child(head)
	var how: Button = UIUtil.button("How it works", func() -> void: UIUtil.message(self, Lang.t(title), help))
	how.tooltip_text = help
	top.add_child(how)
	for b in buttons:
		top.add_child(b)
	return top


## Dark text for a check box / radio button on the parchment.
func ink_check(cb: CheckBox) -> CheckBox:
	for key in ["font_color", "font_pressed_color", "font_hover_color", "font_hover_pressed_color", "font_focus_color"]:
		cb.add_theme_color_override(key, UIUtil.INK)
	return cb
