class_name MovementPanel
extends StepPanel
## Movement Step, model by model: only the kind of move is chosen (Stationary, Tactical, Terrain / Cross-Country /
## Road Dash; user request 2026-11-21, no distances), per model or for all models of a unit; Cross tests, where infantry is (on foot, in a building, in or on a vehicle). Movement Orders
## are given per unit.

const ORDERS := [
	["", "- no order -"],
	["blitz", "Blitz Move (Skill)"],
	["follow_me", "Follow Me! (Courage)"],
	["cross_here", "Cross Here"],
	["dig_in", "Dig In (Skill, instead of Moving)"],
]
const HEADERS := ["Model", "Movement", "Difficult terrain", "Where"]


func build() -> void:
	add_child(step_top("Movement Step", Lang.t("Every model moves on its own: press how it moved (Stationary, Tactical or one of the Dashes); "
			+ "'All models' sets the whole unit. The unit's distances are listed by its name in the same colours. Roll a Cross test when a model crosses Difficult Terrain: on a fail it stops there. "
			+ "Models that Dash cannot Shoot or Assault; models that moved shoot with Moving ROF. 'Where' puts infantry in a building, or in / "
			+ "on a vehicle: a model that gets out of a vehicle cannot get into one again this game."), []))
	for u: UnitInstance in state.friendly_living():
		_add_unit(u)


func _add_unit(u: UnitInstance) -> void:
	var v: VBoxContainer = UIUtil.vbox(4)
	# ---- the unit: name, movement order, "all models" shortcut
	var head: HBoxContainer = UIUtil.hbox(8)
	var name_btn: Button = Button.new()
	name_btn.text = unit_text(u)
	name_btn.flat = true
	UIUtil.ink_text(name_btn)
	name_btn.add_theme_font_override("font", UIUtil.bold_font())
	name_btn.alignment = HORIZONTAL_ALIGNMENT_LEFT
	name_btn.tooltip_text = "Click for the card"
	name_btn.pressed.connect(show_card.bind(u))
	head.add_child(name_btn)
	head.add_child(card_button(u, self))
	head.add_child(UIUtil.label("Order:"))
	var order_opt: OptionButton = OptionButton.new()
	var order_idx: int = 0
	for i in ORDERS.size():
		order_opt.add_item(str(ORDERS[i][1]))
		if ORDERS[i][0] == u.order:
			order_idx = i
	order_opt.select(order_idx)
	var order_result: Label = UIUtil.label("")
	var test_btn: Button = UIUtil.button("Test", _on_order_test.bind(u, order_result))
	test_btn.disabled = not (u.order in ["blitz", "follow_me", "dig_in"])
	order_opt.item_selected.connect(_on_order.bind(u, test_btn, order_result))
	head.add_child(order_opt)
	head.add_child(test_btn)
	head.add_child(order_result)
	v.add_child(head)
	v.add_child(_distances_row(u))

	# ---- its models
	var movers: Array = []
	for m: TeamState in u.teams:
		if m.is_alive() and m.is_active() and not m.mounted() and not m.bogged():
			movers.append(m)
	if movers.size() > 1:
		var all_row: HBoxContainer = UIUtil.hbox(6)
		var all_lbl: Label = UIUtil.label("All models:", Color(0.30, 0.22, 0.12))
		all_lbl.custom_minimum_size = Vector2(230, 0)
		all_row.add_child(all_lbl)
		all_row.add_child(_mode_buttons(u, movers, _common_mode(movers), true))
		v.add_child(all_row)
	var grid: GridContainer = GridContainer.new()
	grid.columns = HEADERS.size()
	grid.add_theme_constant_override("h_separation", 12)
	grid.add_theme_constant_override("v_separation", 4)
	for h in HEADERS:
		grid.add_child(UIUtil.label(str(h), Color(0.30, 0.22, 0.12)))
	for m in u.teams:
		if m.is_alive():
			_add_model_row(grid, u, m)
	v.add_child(grid)
	add_child(UIUtil.paper_frame(v, state.player_color(u.owner_id), 8, 8, 6, 2))


## Name shown for a kind of move: "Stationary" for Halted (user wording), else the rule name.
static func mode_name(mode: int) -> String:
	if mode == FAST_TACTICAL:
		return Lang.t("Tactical over %dcm") % TYRules.STAB_LIMIT_CM
	return Lang.t("Stationary") if mode == UnitInstance.MoveMode.HALTED else Lang.t(UnitInstance.MOVE_NAMES[mode])


## A choice of the move buttons only (not a UnitInstance.MoveMode): a Tactical move longer than TYRules.STAB_LIMIT_CM,
## for units that can move that far at Tactical and have a Stabiliser / Advanced Stabiliser weapon (user request
## 2026-11-22). The model gets MoveMode.TACTICAL and its full Tactical distance, so only stabilised weapons shoot.
const FAST_TACTICAL := 100


## Do `models` of unit `u` get the "Tactical over 25cm" button? Only when the unit moves more than 25cm at Tactical
## (not Aircraft: they have no Tactical limit and are not held by it) and every one of those models carries a
## Stabiliser / Advanced Stabiliser weapon itself (its own weapons, not just any weapon on the card). No models given
## = every living model of the unit.
static func has_fast_tactical(u: UnitInstance, models: Array = []) -> bool:
	if u.is_air():
		return false
	var lim: int = u.movement_limit(UnitInstance.MoveMode.TACTICAL)
	if lim >= 0 and lim <= TYRules.STAB_LIMIT_CM:
		return false
	var list: Array = models
	if list.is_empty():
		list = u.alive_teams()
	if list.is_empty():
		return false
	for m: TeamState in list:
		if not model_stabilised(u, m):
			return false
	return true


## Does model `m` have a Stabiliser / Advanced Stabiliser weapon among the weapons it fires?
static func model_stabilised(u: UnitInstance, m: TeamState) -> bool:
	for wi in m.weapons:
		if int(wi) >= u.data.weapons.size():
			continue
		var w: WeaponData = u.data.weapons[int(wi)]
		if TYRules.weapon_has(w, "Stabiliser") or TYRules.weapon_has(w, "Advanced Stabiliser"):
			return true
	return false


## The button that matches how model `m` moved (FAST_TACTICAL for a Tactical move over the limit).
static func choice_of(m: TeamState) -> int:
	if m.move_mode == UnitInstance.MoveMode.TACTICAL and m.move_distance > TYRules.STAB_LIMIT_CM:
		return FAST_TACTICAL
	return m.move_mode


## The choice every model in `models` has, or -1 when they differ.
func _common_mode(models: Array) -> int:
	var mode: int = -2
	for m: TeamState in models:
		if mode == -2:
			mode = choice_of(m)
		elif mode != choice_of(m):
			return -1
	return mode


## One toggle button per kind of move (Stationary, Tactical, Tactical over 25cm when the unit has it, the three
## Dashes), coloured as MODE_COLOURS; kinds the card cannot do are greyed out. Pressing one sets it for every model
## in `models`.
func _mode_buttons(u: UnitInstance, models: Array, current: int, whole_unit: bool) -> HBoxContainer:
	var box: HBoxContainer = UIUtil.hbox(4)
	var group: ButtonGroup = ButtonGroup.new()
	group.allow_unpress = false
	var fast: bool = has_fast_tactical(u, models)
	var choices: Array = [UnitInstance.MoveMode.HALTED, UnitInstance.MoveMode.TACTICAL]
	if fast:
		choices.append(FAST_TACTICAL)
	choices.append_array([UnitInstance.MoveMode.TERRAIN_DASH, UnitInstance.MoveMode.CROSS_DASH, UnitInstance.MoveMode.ROAD_DASH])
	for mode: int in choices:
		var b: Button = Button.new()
		b.toggle_mode = true
		b.button_group = group
		b.text = mode_name(mode)
		if fast and mode == UnitInstance.MoveMode.TACTICAL:
			b.text = Lang.t("Tactical up to %dcm") % TYRules.STAB_LIMIT_CM
		b.add_theme_font_size_override("font_size", 13)
		b.set_pressed_no_signal(mode == current)
		var lim: int = u.movement_limit(UnitInstance.MoveMode.TACTICAL if mode == FAST_TACTICAL else mode)
		b.disabled = mode != UnitInstance.MoveMode.HALTED and lim == 0
		if b.disabled:
			b.tooltip_text = "This card cannot move this way."
		elif mode == FAST_TACTICAL:
			b.tooltip_text = Lang.t("Tactical move of more than %dcm (up to %s): only weapons with Stabiliser or Advanced Stabiliser can shoot (Stabiliser: +1 to hit), and the team cannot Assault.") % [
					TYRules.STAB_LIMIT_CM, Lang.t("no limit") if lim < 0 else "%d cm" % lim]
		elif mode != UnitInstance.MoveMode.HALTED:
			b.tooltip_text = mode_name(mode) + " " + (Lang.t("no limit") if lim < 0 else "%d cm" % lim)
		# not chosen: parchment with a border and text in the move's colour; chosen: filled with it, white text
		var col: Color = FAST_COLOUR if mode == FAST_TACTICAL else MODE_COLOURS[mode]
		var off: StyleBoxFlat = StyleBoxFlat.new()
		off.bg_color = Color(0.98, 0.95, 0.88)
		off.border_color = col
		off.set_border_width_all(2)
		off.set_corner_radius_all(4)
		off.content_margin_left = 8
		off.content_margin_right = 8
		off.content_margin_top = 3
		off.content_margin_bottom = 3
		var hover: StyleBoxFlat = off.duplicate()
		hover.bg_color = Color(0.93, 0.88, 0.76)
		var on: StyleBoxFlat = off.duplicate()
		on.bg_color = col
		var grey: StyleBoxFlat = off.duplicate()
		grey.border_color = Color(0.70, 0.66, 0.60)
		b.add_theme_stylebox_override("normal", off)
		b.add_theme_stylebox_override("hover", hover)
		b.add_theme_stylebox_override("focus", StyleBoxEmpty.new())
		b.add_theme_stylebox_override("pressed", on)
		b.add_theme_stylebox_override("hover_pressed", on)
		b.add_theme_stylebox_override("disabled", grey)
		b.add_theme_color_override("font_color", col)
		b.add_theme_color_override("font_hover_color", col)
		b.add_theme_color_override("font_focus_color", col)
		b.add_theme_color_override("font_pressed_color", Color.WHITE)
		b.add_theme_color_override("font_hover_pressed_color", Color.WHITE)
		b.add_theme_color_override("font_disabled_color", Color(0.65, 0.61, 0.55))
		b.pressed.connect(_on_mode_pressed.bind(mode, u, models, whole_unit))
		box.add_child(b)
	return box


func _on_mode_pressed(mode: int, u: UnitInstance, models: Array, whole_unit: bool) -> void:
	for m: TeamState in models:
		set_mode(u, m, mode)
	state.touch()
	if whole_unit or (models.size() == 1 and u.teams.size() > 1):
		rebuild.call_deferred()                          # the model rows / the All models row follow


## Sets how model `m` moved. Only the kind of move is chosen: Stationary = 0 cm, Tactical = its Tactical distance
## but at most TYRules.STAB_LIMIT_CM (so it still shoots without a Stabiliser), FAST_TACTICAL = Tactical at its full
## distance (more than the limit), a Dash = that Dash's distance.
func set_mode(u: UnitInstance, m: TeamState, mode: int) -> void:
	if choice_of(m) == mode:
		return
	if mode == FAST_TACTICAL:
		m.move_mode = UnitInstance.MoveMode.TACTICAL
		m.move_distance = maxi(u.slider_limit(UnitInstance.MoveMode.TACTICAL), TYRules.STAB_LIMIT_CM + 1)
		u.sync_movement()
		_log_mode(u, m)
		return
	m.move_mode = mode
	if mode == UnitInstance.MoveMode.HALTED:
		m.move_distance = 0
	elif mode == UnitInstance.MoveMode.TACTICAL:
		m.move_distance = mini(u.slider_limit(mode), TYRules.STAB_LIMIT_CM)
	else:
		m.move_distance = u.slider_limit(mode)
	u.sync_movement()
	_log_mode(u, m)


func _add_model_row(grid: GridContainer, u: UnitInstance, m: TeamState) -> void:
	var can_move: bool = m.is_active() and not m.mounted() and not m.bogged()
	var name_lbl: Label = UIUtil.bold_label(m.team_name, 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	name_lbl.custom_minimum_size = Vector2(230, 0)
	name_lbl.clip_text = true
	grid.add_child(name_lbl)

	if m.mounted():
		grid.add_child(UIUtil.label(Lang.t("carried: moves with %s") % m.carrier.code, Color(0.10, 0.37, 0.66)))
		grid.add_child(UIUtil.label(""))
	else:
		if can_move:
			grid.add_child(_mode_buttons(u, [m], choice_of(m), false))
		else:
			var mode: Label = UIUtil.label("")
			_show_mode(m, mode)
			mode.text += "  " + (Lang.t("(Bogged Down)") if m.bogged() else Lang.t("(cannot move)"))
			grid.add_child(mode)

		var cross_box: HBoxContainer = UIUtil.hbox(6)
		var cross_btn: Button = Button.new()
		cross_btn.text = Lang.t("Cross (%s)") % TYRules.needed_text(TYRules.cross_number(u))
		cross_btn.tooltip_text = "Cross Check when the model enters or starts in Difficult Going. A fail = Bogged Down until its next turn."
		cross_btn.disabled = not can_move
		var cross_result: Label = UIUtil.label("")
		if m.cross_failed:
			cross_result.text = "BOGGED DOWN"
			UIUtil.set_color(cross_result, UIUtil.BAD)
		cross_btn.pressed.connect(_on_cross.bind(u, m, cross_result))
		cross_box.add_child(cross_btn)
		cross_box.add_child(cross_result)
		grid.add_child(cross_box)

	if not m.is_vehicle and u.is_ground():
		grid.add_child(place_option(u, m))
	else:
		grid.add_child(UIUtil.label(""))


## Colour of each kind of move: the move buttons and the distances row.
const MODE_COLOURS := [Color(0.35, 0.30, 0.25), Color(0.13, 0.50, 0.17), Color(0.80, 0.60, 0.05),
		Color(0.85, 0.40, 0.05), Color(0.70, 0.13, 0.13)]
const FAST_COLOUR := Color(0.05, 0.40, 0.45)     # Tactical over 25cm (teal: between Tactical green and the Dashes)


func _show_mode(m: TeamState, lbl: Label) -> void:
	lbl.text = mode_name(choice_of(m))
	UIUtil.set_color(lbl, FAST_COLOUR if choice_of(m) == FAST_TACTICAL else MODE_COLOURS[m.move_mode])


## "Tactical 35 cm, Terrain Dash 40 cm, ..." (kinds the card cannot do left out).
func _distances_text(u: UnitInstance) -> String:
	var parts: PackedStringArray = []
	for mode: int in range(UnitInstance.MoveMode.TACTICAL, UnitInstance.MoveMode.ROAD_DASH + 1):
		var lim: int = u.movement_limit(mode)
		if lim != 0:
			parts.append(Lang.t(UnitInstance.MOVE_NAMES[mode]) + " " + (Lang.t("no limit") if lim < 0 else "%d cm" % lim))
	return ", ".join(parts)


## One coloured entry per kind of move, matching the bands under the sliders.
func _distances_row(u: UnitInstance) -> HFlowContainer:
	var row: HFlowContainer = HFlowContainer.new()
	row.add_theme_constant_override("h_separation", 14)
	row.add_child(UIUtil.label("Distances:", Color(0.30, 0.22, 0.12)))
	for mode: int in range(UnitInstance.MoveMode.TACTICAL, UnitInstance.MoveMode.ROAD_DASH + 1):
		var lim: int = u.movement_limit(mode)
		if lim == 0:
			continue
		var text: String = Lang.t(UnitInstance.MOVE_NAMES[mode]) + " " + (Lang.t("no limit") if lim < 0 else "%d cm" % lim)
		var lbl: Label = UIUtil.bold_label(text, 13, MODE_COLOURS[mode], HORIZONTAL_ALIGNMENT_LEFT)
		row.add_child(lbl)
	return row


func _log_mode(u: UnitInstance, m: TeamState) -> void:
	var idx: int = m.move_mode
	var note: String = Lang.t(" (Dash: cannot Shoot or Assault)") if idx >= UnitInstance.MoveMode.TERRAIN_DASH else ""
	if choice_of(m) == FAST_TACTICAL:
		note = Lang.t(" (only Stabiliser / Advanced Stabiliser weapons can shoot; cannot Assault)")
	state.log_line(Lang.t("%s %s moves: %s%s") % [state.tag(u), TYRules.esc(m.code), mode_name(choice_of(m)), note])




func _on_cross(u: UnitInstance, m: TeamState, result: Label) -> void:
	var r: Dictionary = await TYRules.roll_test(TYRules.cross_number(u), Lang.t("Cross Check for %s (%s)") % [m.code, u.label])
	var who: String = "%s %s" % [state.tag(u), TYRules.esc(m.code)]
	if u.order == "cross_here" and u.data.cross_skill > 0:
		who += Lang.t(" (Cross Here order: Cross number reduced by 1)")
	if r["auto"]:
		result.text = "Auto: no roll"
		UIUtil.set_color(result, UIUtil.GOOD)
		state.log_line(Lang.t("%s Cross test: Auto (no roll needed)") % who)
		return
	if r["ok"]:
		result.text = Lang.t("%d vs %s: crossed") % [r["roll"], TYRules.needed_text(r["needed"])]
		UIUtil.set_color(result, UIUtil.GOOD)
		state.log_line(Lang.t("%s Cross test: rolled %d vs %s -> [color=#1f7a2a][b]crosses[/b][/color]") % [
				who, r["roll"], TYRules.needed_text(r["needed"])])
	else:
		m.cross_failed = true
		u.sync_movement()
		result.text = Lang.t("%d vs %s: BOGGED DOWN") % [r["roll"], TYRules.needed_text(r["needed"])]
		UIUtil.set_color(result, UIUtil.BAD)
		state.log_line(Lang.t("%s Cross Check: rolled %d vs %s -> [color=#b02222][b]BOGGED DOWN[/b][/color]: it stops and cannot Move, Shoot or Assault until the start of its next turn, when it frees itself.") % [
				who, r["roll"], TYRules.needed_text(r["needed"])])
		rebuild.call_deferred()
	state.touch()


func _on_order(idx: int, u: UnitInstance, test_btn: Button, order_result: Label) -> void:
	u.order = str(ORDERS[idx][0])
	u.order_failed = false
	order_result.text = ""
	test_btn.disabled = not (u.order in ["blitz", "follow_me", "dig_in"])
	if u.order == "cross_here":
		state.log_line(Lang.t("%s issues Cross Here: teams within 15cm of the Leader reduce their Cross rating by 1 (they cannot Shoot this turn).") % state.tag(u))
	elif u.order != "":
		state.log_line(Lang.t("%s issues a Movement Order: %s") % [state.tag(u), Lang.t(str(ORDERS[idx][1]))])
	state.touch()


func _on_order_test(u: UnitInstance, result: Label) -> void:
	var needed: int = u.data.courage if u.order == "follow_me" else u.data.skill
	var stat: String = "Courage" if u.order == "follow_me" else "Skill"
	var r: Dictionary = await TYRules.roll_test(needed, Lang.t("%s test for the Movement Order of %s") % [stat, u.label])
	u.order_failed = not r["ok"]
	var effect: String = ""
	match u.order:
		"blitz":
			effect = "teams may Move up to 10cm at Tactical (if they stay put they Shoot at Halted ROF)" if r["ok"] \
					else "teams cannot Dash and suffer +1 to hit when Shooting"
		"follow_me":
			effect = "Leader moves 10cm, then teams may follow 10cm; they cannot Shoot this turn" if r["ok"] \
					else "no extra move; teams that are In Command still cannot Shoot"
		"dig_in":
			effect = "Foxholes dug: Bulletproof Cover until the teams Move" if r["ok"] else "failed to dig in"
			effect += Lang.t("; either way the teams Shoot with Moving ROF and cannot fire a Bombardment")
			if r["ok"] and u.is_ground():
				u.foxholes = true
	result.text = Lang.t("%d vs %s: %s") % [r["roll"], TYRules.needed_text(needed), "OK" if r["ok"] else "FAILED"]
	UIUtil.set_color(result, UIUtil.GOOD if r["ok"] else UIUtil.BAD)
	state.log_line(Lang.t("%s %s test (%s): rolled %d vs %s -> %s - %s") % [
			state.tag(u), stat, str(u.order), r["roll"], TYRules.needed_text(needed),
			"[color=#1f7a2a]passed[/color]" if r["ok"] else "[color=#b02222]failed[/color]", effect])
	state.touch()
