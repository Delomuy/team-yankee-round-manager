class_name ShootingPanel
extends StepPanel
## Shooting Step, model against model. No modes: a click on one of your models chooses it as a shooter, a click on
## an enemy model (in the "Choose targets" window) aims a shot at it.
##   1. click the models that shoot: models of the same kind, from any of your units (a unit's name = all its models)
##   2. "Choose targets...": pick the enemy army (when there are several enemy players), then click the models shot
##      at; every click aims one shot, the + / - buttons on a chosen model (window or target row) aim more or fewer.
##      The shots can never be more than the combined ROF of the shooters. (User request 2026-11-21: enemy models
##      are not shown in the panel, so the step fits the screen without scrolling.)
##   3. pick the weapon, set the distance and situation of each target model, read the explanation, press FIRE
## A model that cannot be chosen is refused with the reason in red. The volley is split into parts (one shooting unit
## against target models of one unit in the same situation) by Combat.split_volley; each part is rolled with its own
## to-hit number. The dice tumble in the dice tray; every roll is also written to the event log.

const FACINGS := ["front", "side", "top"]

var _shooters: Array = []              # chosen TeamState (same kind, any of the player's units), in click order
var _shooter_unit: UnitInstance = null # unit of the first shooter: its card lists the weapons offered
var _targets: Array = []               # chosen enemy TeamState (any units), in click order
var _shots: Dictionary = {}            # target TeamState -> shots aimed at it
var _situ: Dictionary = {}             # target TeamState -> {"range_cm", "facing", "concealed", "gone_to_ground", "bulletproof"}
var _last_long: bool = false           # "More than 40cm" of a new target (the last one ticked)
var _weapon: int = -1                  # weapon index on _shooter_unit's card (other units: matched by name)
var _problem: String = ""              # why the last click was refused (shown in red until the next good click)
var _plan_error: String = ""           # why the volley cannot be fired as it is

var _hint: Label
var _error: Label
var _own_box: VBoxContainer
var _targets_btn: Button
var _weapon_box: VBoxContainer
var _rules_label: RichTextLabel
var _situ_box: VBoxContainer
var _chk_command: CheckBox
var _chk_smoke: CheckBox
var _chk_night: CheckBox
var _chk_fire_smoke: CheckBox
var _preview: RichTextLabel
var _dice: DiceTray
var _result: Label
var _fire_btn: Button


## Laid out to fit the screen without scrolling the page: your models on the left (they scroll on their own when
## there are many), the chosen targets, the explanation and FIRE on the right. Enemy models are not shown here: they
## are picked in the "Choose targets..." window (army first when there are several enemy players, then models).
func build() -> void:
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_child(step_top("Shooting Step", Lang.t("Click your models that shoot (all of one kind, from any of your units), then choose the enemy models they "
			+ "shoot at with 'Choose targets...'. Click a unit's name to take all of its models. Every click on an enemy model aims one "
			+ "shot; + and - aim more or fewer. Tick the range and situation of each target, pick the weapon and press FIRE. "
			+ "Bombardments (Artillery / Salvo) are handled in the next step."),
			[UIUtil.button("Start again", _on_reset), UIUtil.button("Clear targets", _on_clear_targets)]))
	_hint = UIUtil.bold_label("", 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	_hint.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	add_child(_hint)
	_error = UIUtil.bold_label("", 13, UIUtil.BAD, HORIZONTAL_ALIGNMENT_LEFT)
	_error.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_error.visible = false
	add_child(_error)

	var body: HBoxContainer = UIUtil.hbox(12)
	body.size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_child(body)

	# ---- left: your models, then the weapon
	var left: VBoxContainer = UIUtil.vbox(4)
	left.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	left.size_flags_stretch_ratio = 0.85
	var own_scroll: ScrollContainer = ScrollContainer.new()
	own_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	own_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_own_box = UIUtil.vbox(4)
	var own_frame: Control = grid_frame("YOUR MODELS  (click the ones that shoot)", _own_box, AppTheme.BROWN)
	own_scroll.add_child(own_frame)
	left.add_child(own_scroll)
	left.add_child(UIUtil.bold_label("Weapon", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	_weapon_box = UIUtil.vbox(2)
	left.add_child(_weapon_box)
	_rules_label = UIUtil.rich(0)
	_rules_label.fit_content = true
	_rules_label.add_theme_color_override("default_color", UIUtil.INK)
	RulePopup.connect_label(_rules_label)
	left.add_child(_rules_label)
	body.add_child(left)

	# ---- right: targets, volley ticks, explanation, FIRE
	var right: VBoxContainer = UIUtil.vbox(6)
	right.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	right.size_flags_vertical = Control.SIZE_EXPAND_FILL
	right.size_flags_stretch_ratio = 1.15
	var tv: VBoxContainer = UIUtil.vbox(4)
	var t_head: HBoxContainer = UIUtil.hbox(8)
	var t_title: Label = UIUtil.bold_label("TARGETS: range and situation of each", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	t_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	t_head.add_child(t_title)
	_targets_btn = UIUtil.button("Choose targets...", open_targets)
	_targets_btn.tooltip_text = "Opens a window with the enemy models: choose the army (when there are several), then the models shot at."
	t_head.add_child(_targets_btn)
	tv.add_child(t_head)
	var situ_scroll: ScrollContainer = ScrollContainer.new()
	situ_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	situ_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	situ_scroll.custom_minimum_size = Vector2(0, 120)
	_situ_box = UIUtil.vbox(3)
	_situ_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	situ_scroll.add_child(_situ_box)
	tv.add_child(situ_scroll)
	tv.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var t_frame: PanelContainer = UIUtil.paper_frame(tv, AppTheme.RED, 8, 8, 6, 2)
	t_frame.size_flags_vertical = Control.SIZE_EXPAND_FILL
	right.add_child(t_frame)

	var volley: HFlowContainer = HFlowContainer.new()
	volley.add_theme_constant_override("h_separation", 12)
	volley.add_child(UIUtil.bold_label("Every shot:", 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	_chk_command = UIUtil.check("Shooter moved Out of Command (+1)")
	_chk_smoke = UIUtil.check("Shooting through Smoke (+1)")
	_chk_night = UIUtil.check("Night (+1)")
	_chk_fire_smoke = UIUtil.check("Fire Smoke instead (special rule Smoke: hits place Smoke, no damage)")
	_chk_fire_smoke.visible = false
	for c: CheckBox in [_chk_command, _chk_smoke, _chk_night, _chk_fire_smoke]:
		ink_check(c)
		c.toggled.connect(_on_situation_toggled)
		volley.add_child(c)
	right.add_child(volley)

	_preview = UIUtil.rich(120)
	_preview.scroll_active = true
	_preview.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_preview.size_flags_stretch_ratio = 1.6
	_preview.add_theme_color_override("default_color", UIUtil.INK)
	var p_frame: PanelContainer = UIUtil.paper_frame(_preview, AppTheme.EDGE, 8, 10, 6, 2)
	p_frame.size_flags_vertical = Control.SIZE_EXPAND_FILL
	p_frame.size_flags_stretch_ratio = 1.6
	right.add_child(p_frame)

	var fire_row: HBoxContainer = UIUtil.hbox(10)
	_fire_btn = UIUtil.button("FIRE!", _on_fire)
	_fire_btn.custom_minimum_size = Vector2(140, 44)
	_fire_btn.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
	fire_row.add_child(_fire_btn)
	var res_box: VBoxContainer = UIUtil.vbox(2)
	res_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_result = UIUtil.bold_label("", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	_result.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	res_box.add_child(_result)
	_dice = DiceTray.new()
	res_box.add_child(_dice)
	fire_row.add_child(res_box)
	right.add_child(fire_row)
	body.add_child(right)
	_refresh()


# ------------------------------------------------------------------ the target window

## "Choose targets...": the window with the enemy models (StepPanel.open_picker): the army first when there are several
## enemy players (the one already shot at is shown first), then a click on a model aims one shot at it.
func open_targets() -> void:
	if _shooters.is_empty():
		_after_click("First click your models that shoot (gold frame), then choose the enemy models they shoot at.")
		return
	if enemy_players().is_empty():
		_after_click("No enemy model is left to shoot at.")
		return
	var first: int = state.unit_of(_targets[0]).owner_id if not _targets.is_empty() else _pick_player
	open_picker(Lang.t("Choose targets"), Lang.t("Click the models shot at (a unit's name = all its models)"), first,
			func(box: VBoxContainer, units: Array) -> void: _fill_grid(box, units, false), _refresh)
	_refresh()


# ------------------------------------------------------------------ choosing

func _clear_choice() -> void:
	_shooters.clear()
	_shooter_unit = null
	_targets.clear()
	_shots.clear()
	_situ.clear()
	_weapon = -1
	_problem = ""


func _on_reset() -> void:
	_clear_choice()
	_refresh()


func _on_clear_targets() -> void:
	_targets.clear()
	_shots.clear()
	_situ.clear()
	_problem = ""
	_refresh()


## Why model `m` of unit `u` cannot shoot in this step ("" = it can). Checked when it is clicked, so a wrong choice is
## refused at once instead of only when FIRE is pressed.
func shooter_problem(u: UnitInstance, m: TeamState) -> String:
	if not m.is_active():
		return Lang.t("%s is %s and cannot shoot.") % [m.code, m.status_text().to_lower()]
	if m.mounted():
		return Lang.t("%s is being carried by %s and cannot shoot.") % [m.code, m.carrier.code]
	if m.bogged():
		return Lang.t("%s is Bogged Down and cannot Shoot until its next turn.") % m.code
	if m.move_mode >= UnitInstance.MoveMode.TERRAIN_DASH:
		return Lang.t("%s Dashed this turn and cannot Shoot.") % m.code
	if u.order == "follow_me" or u.order == "cross_here":
		return Lang.t("Teams that used Follow Me! / Cross Here cannot Shoot this turn.")
	if u.is_strike_aircraft() and not u.air_arrived:
		return Lang.t("%s has not arrived yet (roll for Strike Aircraft in the Starting Step).") % u.label
	if u.pinned and u.can_be_pinned() and m.move_mode != UnitInstance.MoveMode.HALTED:
		return Lang.t("%s is Pinned Down and moved: Pinned Down Infantry and Unarmoured teams that Move cannot Shoot at all.") % m.code
	var any_weapon: bool = false
	var any_free: bool = false
	for wi in m.weapons:
		if int(wi) >= u.data.weapons.size() or TYRules.is_bombardment(u.data.weapons[int(wi)]):
			continue
		any_weapon = true
		if not m.fired.has(int(wi)) and Combat.fire_limit(u, m, int(wi)) == "":
			any_free = true
	if not any_weapon:
		return Lang.t("%s has no direct-fire weapon (Artillery and Salvo weapons fire in the Artillery step).") % m.code
	if not any_free:
		return Lang.t("%s already fired this turn.") % m.code
	return ""


## A model of the team playing was clicked: it joins the shooters (or leaves them). Returns "" or why not.
func pick_shooter(u: UnitInstance, m: TeamState) -> String:
	if _shooters.has(m):
		_shooters.erase(m)
		_shooter_unit = state.unit_of(_shooters[0]) if not _shooters.is_empty() else null
		return ""
	var problem: String = shooter_problem(u, m)
	if problem != "":
		return problem
	if not _shooters.is_empty():
		var first: TeamState = _shooters[0]
		if m.kind != first.kind:
			return Lang.t("Only models of the same kind shoot together (the chosen ones are %s). Fire, then shoot again with the others.") % first.kind
		if _weapon >= 0 and Combat.weapon_index(u, m, _weapon_name()) < 0:
			return Lang.t("%s cannot fire %s.") % [m.code, _weapon_name()]
	if _shooters.is_empty():
		_shooter_unit = u
	_shooters.append(m)
	return ""


## The name of unit `u` was clicked: every model of it that can shoot joins (all of one kind: the kind already
## chosen, else the first that can shoot). If they are all chosen already, they leave. Returns "" or why not.
func pick_unit_shooters(u: UnitInstance) -> String:
	var kind: String = (_shooters[0] as TeamState).kind if not _shooters.is_empty() else ""
	var first_problem: String = ""
	var pool: Array = []
	for m: TeamState in u.teams:
		if kind != "" and m.kind != kind:
			continue
		var p: String = shooter_problem(u, m)
		if p != "":
			if first_problem == "":
				first_problem = p
			continue
		if kind == "":
			kind = m.kind
		if m.kind == kind:
			pool.append(m)
	if pool.is_empty():
		if first_problem == "" and not _shooters.is_empty():
			return Lang.t("%s has no %s to add (only models of the same kind shoot together).") % [u.label, kind]
		return Lang.t("No model of %s can shoot now: %s") % [u.label, first_problem]
	var all_in: bool = true
	for m: TeamState in pool:
		if not _shooters.has(m):
			all_in = false
	for m: TeamState in pool:
		if all_in or not _shooters.has(m):
			var p: String = pick_shooter(u, m)
			if p != "":
				return p
	return ""


## An enemy model was clicked: one shot is aimed at it (a second click drops it). Returns "" or why not.
func pick_target(u: UnitInstance, m: TeamState) -> String:
	if _targets.has(m):
		_targets.erase(m)
		_shots.erase(m)
		_situ.erase(m)
		return ""
	if _shooters.is_empty():
		return "First click your models that shoot (gold frame), then the enemy models they shoot at."
	if not m.is_alive():
		return Lang.t("%s is already destroyed.") % m.code
	if m.mounted():
		return Lang.t("%s is being carried by %s: shoot at the vehicle.") % [m.code, m.carrier.code]
	if _weapon < 0:
		return "The chosen models have no direct-fire weapon in common, so they cannot shoot together."
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	# most lenient cover (Guided weapons need a halted target in cover): the tick box below may still refuse it
	var elig: Dictionary = TYRules.target_eligibility(_shooter_unit, w, u, m.move_mode == UnitInstance.MoveMode.HALTED, true)
	if not elig["ok"]:
		return Lang.t("%s cannot be shot at with %s: %s") % [m.code, w.weapon_name, str(elig["reason"])]
	var limit: int = max_shots()
	if limit <= 0:
		return "The chosen weapon cannot fire now (it has no ROF for how these models moved)."
	if shots_total() >= limit:
		return Lang.t("All %d shots are already aimed (%d model(s) x ROF). Use - on a target to free one.") % [limit, _shooters.size()]
	_situ[m] = _default_situ(u, m)
	_targets.append(m)
	_shots[m] = 1
	return ""


## The name of enemy unit `u` was clicked: one shot at each of its models (as long as shots are left); if they are all
## chosen already, they are dropped. Returns "" or why not (models added before the problem stay).
func pick_unit_targets(u: UnitInstance) -> String:
	var pool: Array = []
	for m: TeamState in u.teams:
		if m.is_alive() and not m.mounted():
			pool.append(m)
	if pool.is_empty():
		return Lang.t("%s has no model that can be shot at.") % u.label
	var all_in: bool = true
	for m: TeamState in pool:
		if not _targets.has(m):
			all_in = false
	for m: TeamState in pool:
		if all_in or not _targets.has(m):
			var p: String = pick_target(u, m)
			if p != "":
				return p
	return ""


## The situation a new target starts with: that of another chosen model of its unit, else sensible defaults.
func _default_situ(u: UnitInstance, m: TeamState) -> Dictionary:
	for o: TeamState in _targets:
		if o != m and u.teams.has(o) and _situ.has(o):
			return (_situ[o] as Dictionary).duplicate()
	return {
		"in_range": true,                        # Within weapon range (user request 2026-11-21: no distances)
		"long": _last_long,                      # More than 40cm
		"facing": 0,
		"concealed": u.is_ground() and m.move_mode == UnitInstance.MoveMode.HALTED,
		"gone_to_ground": u.is_gone_to_ground(),
		"bulletproof": false,                    # buildings and Foxholes count as Bulletproof Cover by themselves
	}


## Every chosen target (and the ones chosen next) within range, more than 40cm away when `cm` is.
func set_all_ranges(cm: int) -> void:
	_last_long = cm > TYRules.LONG_RANGE_CM
	for m in _situ:
		_situ[m]["in_range"] = true
		_situ[m]["long"] = _last_long


## The distance the rules get for target model `m`, made from its two tick boxes: within range and not more than
## 40cm = 20cm (at least the weapon's minimum range), more than 40cm = 41cm (at least the minimum range), not within
## range = one more than the weapon reaches (refused by range_problem first).
func range_cm(m: TeamState) -> int:
	var s: Dictionary = _situ[m] if _situ.has(m) else _default_situ(state.unit_of(m), m)
	var w_min: int = 0
	if _shooter_unit != null and _weapon >= 0:
		w_min = (_shooter_unit.data.weapons[_weapon] as WeaponData).range_cm_min
	if not bool(s["in_range"]):
		return maxi(max_range(m), w_min) + 1
	if bool(s["long"]):
		return maxi(TYRules.LONG_RANGE_CM + 1, w_min)
	return maxi(mini(20, TYRules.LONG_RANGE_CM), w_min)


## Why target model `m` cannot be shot at for its range ticks ("" = it can).
func range_problem(m: TeamState) -> String:
	if not _situ.has(m) or _shooter_unit == null or _weapon < 0:
		return ""
	var s: Dictionary = _situ[m]
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	if not bool(s["in_range"]):
		return Lang.t("%s is not within range of %s (tick In range when it is).") % [m.code, w.weapon_name]
	if bool(s["long"]) and max_range(m) <= TYRules.LONG_RANGE_CM:
		return Lang.t("%s reaches only %dcm, so %s cannot be more than 40cm away.") % [w.weapon_name, max_range(m), m.code]
	if not bool(s["long"]) and w.range_cm_min > TYRules.LONG_RANGE_CM:
		return Lang.t("%s needs targets at least %dcm away: tick More than 40cm.") % [w.weapon_name, w.range_cm_min]
	return ""


## "within range, more than 40cm" for the explanation.
func range_text(m: TeamState) -> String:
	var s: Dictionary = _situ[m] if _situ.has(m) else _default_situ(state.unit_of(m), m)
	if not bool(s["in_range"]):
		return Lang.t("out of range")
	return Lang.t("more than 40cm") if bool(s["long"]) else Lang.t("40cm or less")


## The units the chosen targets belong to, in the order they were first clicked.
func target_units() -> Array:
	var out: Array = []
	for m: TeamState in _targets:
		var u: UnitInstance = state.unit_of(m)
		if u != null and not out.has(u):
			out.append(u)
	return out


func _weapon_name() -> String:
	if _shooter_unit == null or _weapon < 0 or _weapon >= _shooter_unit.data.weapons.size():
		return ""
	return (_shooter_unit.data.weapons[_weapon] as WeaponData).weapon_name


## The most shots the chosen models have with the chosen weapon (models x ROF, every shooting unit added up).
func max_shots() -> int:
	if _shooters.is_empty() or _weapon < 0:
		return 0
	var total: int = 0
	for g in Combat.volley_groups(state, _shooters, _weapon_name()):
		total += int(g["capacity"])
	return total


## How far the chosen weapon reaches against target model `m` (0 = no weapon chosen).
func max_range(m: TeamState) -> int:
	if _shooter_unit == null or _weapon < 0:
		return 0
	return TYRules.max_range(_shooter_unit.data.weapons[_weapon], state.unit_of(m))


func shots_total() -> int:
	var total: int = 0
	for m in _shots:
		total += int(_shots[m])
	return total


## + / - on a chosen target. Returns "" or why it was refused.
func change_shots(m: TeamState, delta: int) -> String:
	if not _targets.has(m):
		return ""
	if delta > 0:
		var limit: int = max_shots()
		if shots_total() >= limit:
			return Lang.t("No shots left: %d model(s) x ROF = %d shots, all aimed.") % [_shooters.size(), limit]
		_shots[m] = int(_shots[m]) + 1
	else:
		_shots[m] = int(_shots[m]) - 1
		if int(_shots[m]) <= 0:
			_shots.erase(m)
			_targets.erase(m)
			_situ.erase(m)
	return ""


## Fewer shots available (another weapon, a shooter dropped ...): take the extra ones away, last target first.
## Without shooters or a weapon the targets are kept, so choosing the shooters again does not lose them.
func _trim_shots() -> void:
	if _shooters.is_empty() or _weapon < 0:
		return
	var limit: int = max_shots()
	var i: int = _targets.size() - 1
	while shots_total() > limit and i >= 0:
		var m: TeamState = _targets[i]
		var over: int = shots_total() - limit
		var take: int = mini(over, int(_shots[m]))
		_shots[m] = int(_shots[m]) - take
		if int(_shots[m]) <= 0:
			_shots.erase(m)
			_situ.erase(m)
			_targets.remove_at(i)
		i -= 1


func _after_click(problem: String) -> void:
	_problem = problem
	_refresh()


func _on_shots_changed(m: TeamState, delta: int) -> void:
	_after_click(change_shots(m, delta))


func _on_own_clicked(m: TeamState, u: UnitInstance) -> void:
	_after_click(pick_shooter(u, m))


func _on_enemy_clicked(m: TeamState, u: UnitInstance) -> void:
	_after_click(pick_target(u, m))


func _on_own_unit_clicked(u: UnitInstance) -> void:
	_after_click(pick_unit_shooters(u))


func _on_enemy_unit_clicked(u: UnitInstance) -> void:
	_after_click(pick_unit_targets(u))


# ------------------------------------------------------------------ distance and situation of each target

## One row per chosen target model: distance, armour hit, Concealed, Gone to Ground, Bulletproof Cover.
func _fill_situ() -> void:
	UIUtil.clear_children(_situ_box)
	if _targets.is_empty():
		_situ_box.add_child(UIUtil.note("Press 'Choose targets...' and click enemy models: each one gets a row here for its range and situation."))
		return
	for m: TeamState in _targets:
		if _situ_box.get_child_count() > 0:
			_situ_box.add_child(HSeparator.new())
		_situ_box.add_child(_situ_row(m))


func _situ_row(m: TeamState) -> Control:
	var u: UnitInstance = state.unit_of(m)
	var s: Dictionary = _situ[m]
	var row: HFlowContainer = HFlowContainer.new()
	row.add_theme_constant_override("h_separation", 10)
	row.add_theme_constant_override("v_separation", 2)
	var name_lbl: Label = UIUtil.bold_label("%s  %s" % [m.code, m.kind], 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	name_lbl.custom_minimum_size = Vector2(170, 0)
	name_lbl.clip_text = true
	name_lbl.tooltip_text = u.label
	name_lbl.mouse_filter = Control.MOUSE_FILTER_PASS
	row.add_child(name_lbl)
	var shots: HBoxContainer = UIUtil.hbox(2)                 # - x2 + : shots aimed at this model (- to 0 drops it)
	var minus: Button = UIUtil.button("-", _on_shots_changed.bind(m, -1))
	minus.tooltip_text = "One shot fewer at this model (none = it is no longer a target)"
	shots.add_child(minus)
	var n_lbl: Label = UIUtil.bold_label("x%d" % int(_shots.get(m, 1)), 13, UIUtil.BAD)
	n_lbl.custom_minimum_size = Vector2(28, 0)
	shots.add_child(n_lbl)
	var plus: Button = UIUtil.button("+", _on_shots_changed.bind(m, 1))
	plus.tooltip_text = "One more shot at this model"
	shots.add_child(plus)
	row.add_child(shots)

	var dist: HBoxContainer = UIUtil.hbox(4)
	var in_range: CheckBox = ink_check(UIUtil.check("In range", bool(s["in_range"])))
	in_range.tooltip_text = "The model is within the range of the chosen weapon (and not inside its minimum range)."
	dist.add_child(in_range)
	var far: CheckBox = ink_check(UIUtil.check("Over 40cm (+1)", bool(s["long"])))
	far.tooltip_text = "The model is more than 40cm away: +1 to hit, and +1 armour unless the weapon is HEAT."
	dist.add_child(far)
	var reach: Label = UIUtil.label("")
	dist.add_child(reach)
	_show_reach(reach, m)
	in_range.toggled.connect(func(on: bool) -> void:
		_situ[m]["in_range"] = on
		_show_reach(reach, m)
		_update_preview())
	far.toggled.connect(func(on: bool) -> void:
		_situ[m]["long"] = on
		_last_long = on
		_show_reach(reach, m)
		_update_preview())
	row.add_child(dist)

	if u.uses_armour():
		var fr: HBoxContainer = UIUtil.hbox(4)
		fr.add_child(UIUtil.label("Armour hit:"))
		var opt: OptionButton = UIUtil.option(["Front", "Side", "Top"])
		opt.select(int(s["facing"]))
		opt.item_selected.connect(func(i: int) -> void: _set_situ(m, "facing", i))
		fr.add_child(opt)
		row.add_child(fr)
	var conc: CheckBox = ink_check(UIUtil.check("Concealed (+1)", bool(s["concealed"])))
	conc.toggled.connect(func(on: bool) -> void: _set_situ(m, "concealed", on))
	row.add_child(conc)
	var gone: CheckBox = ink_check(UIUtil.check("Gone to Ground", bool(s["gone_to_ground"])))
	gone.tooltip_text = "Gone to Ground: +2 to hit together with Concealed."
	gone.tooltip_text = "Gone to Ground: +2 to hit together with Concealed."
	gone.toggled.connect(func(on: bool) -> void: _set_situ(m, "gone_to_ground", on))
	row.add_child(gone)
	if u.is_ground():
		var cover: CheckBox = ink_check(UIUtil.check("Bulletproof Cover", bool(s["bulletproof"])))
		if m.in_building or u.foxholes:
			cover.set_pressed_no_signal(true)
			cover.disabled = true
			cover.tooltip_text = "In a building or Foxholes: Bulletproof Cover by itself."
		else:
			cover.tooltip_text = "Infantry in Bulletproof Cover: a failed save still needs the weapon's Firepower to destroy it."
			cover.toggled.connect(func(on: bool) -> void: _set_situ(m, "bulletproof", on))
		row.add_child(cover)
	if _targets.size() > 1:
		var same: Button = UIUtil.button("Copy to all", _copy_situ.bind(m))
		same.tooltip_text = "Give every chosen target this range and situation (armour hit only to armoured ones)."
		row.add_child(same)
	return row


## "max 80cm" next to a distance, red when the target is out of range or inside the minimum range.
func _show_reach(l: Label, m: TeamState) -> void:
	var top: int = max_range(m)
	if top <= 0:
		l.text = ""
		return
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	l.text = Lang.t("(max %dcm)") % top if w.range_cm_min <= 0 else Lang.t("(%d-%dcm)") % [w.range_cm_min, top]
	var bad: bool = range_problem(m) != ""
	if bad:
		l.text += "  " + Lang.t("CANNOT BE SHOT")
	UIUtil.set_color(l, UIUtil.BAD if bad else UIUtil.MUTED)


func _set_situ(m: TeamState, key: String, value: Variant) -> void:
	if _situ.has(m):
		_situ[m][key] = value
	_update_preview()


func _copy_situ(from: TeamState) -> void:
	var s: Dictionary = _situ[from]
	for m: TeamState in _targets:
		if m == from:
			continue
		var keep_facing: int = int(_situ[m]["facing"])
		_situ[m] = s.duplicate()
		if not state.unit_of(m).uses_armour():
			_situ[m]["facing"] = keep_facing
	_problem = ""
	_refresh()


# ------------------------------------------------------------------ drawing

func _refresh() -> void:
	_fill_weapons()
	_trim_shots()
	_fill_situ()
	_fill_grid(_own_box, state.friendly_living(), true)
	refresh_picker(Lang.t("%d of %d shots aimed. Click a chosen model again to drop it, + / - for more or fewer shots.") % [shots_total(), max_shots()], _problem)
	_targets_btn.disabled = _shooters.is_empty()
	if _shooters.is_empty():
		_hint.text = "Click your models that shoot (gold frame): all of one kind, from any of your units. A unit's name takes all of its models."
	elif _targets.is_empty():
		_hint.text = Lang.t("%d model(s) chosen to shoot. Now press 'Choose targets...' and click the enemy models they shoot at.") % _shooters.size()
	else:
		_hint.text = Lang.t("%d of %d shots aimed: + and - on a target for more or fewer. Set each target's range and situation, then FIRE.") % [shots_total(), max_shots()]
	_update_preview()


## Every unit as a heading (click = all its models) with its models as a grid of tiles under it.
func _fill_grid(box: VBoxContainer, units: Array, own: bool) -> void:
	UIUtil.clear_children(box)
	for u: UnitInstance in units:
		box.add_child(unit_heading(u, _on_own_unit_clicked if own else _on_enemy_unit_clicked))
		var flow: HFlowContainer = HFlowContainer.new()
		flow.add_theme_constant_override("h_separation", 5)
		flow.add_theme_constant_override("v_separation", 5)
		for m in u.teams:
			var tile: ModelTile = ModelTile.new().setup(u, m, state.player_color(u.owner_id))
			if own:
				tile.set_mark(ModelTile.Mark.SHOOTER if _shooters.has(m) else ModelTile.Mark.NONE)
				tile.clicked.connect(_on_own_clicked.bind(u))
			else:
				tile.set_mark(ModelTile.Mark.TARGET if _targets.has(m) else ModelTile.Mark.NONE)
				tile.set_shots(int(_shots.get(m, 0)))
				tile.shots_changed.connect(_on_shots_changed)
				tile.clicked.connect(_on_enemy_clicked.bind(u))
			flow.add_child(tile)
		box.add_child(flow)
	if units.is_empty():
		box.add_child(UIUtil.note("Nobody left."))


## The weapons the chosen models have (radio buttons): the first model's direct-fire weapons that every chosen
## model can fire (matched by name across units).
func _fill_weapons() -> void:
	UIUtil.clear_children(_weapon_box)
	if _shooters.is_empty():
		_weapon = -1
		_weapon_box.add_child(UIUtil.note("Choose the models that shoot: their weapons appear here."))
		_rules_label.text = ""
		_fit_smoke()
		return
	var first: TeamState = _shooters[0]
	var options: Array = []
	for wi in first.weapons:
		if int(wi) >= _shooter_unit.data.weapons.size():
			continue
		var w0: WeaponData = _shooter_unit.data.weapons[int(wi)]
		if TYRules.is_bombardment(w0):
			continue
		var everyone: bool = true
		for m: TeamState in _shooters:
			if Combat.weapon_index(state.unit_of(m), m, w0.weapon_name) < 0:
				everyone = false
		if everyone:
			options.append(int(wi))
	if not options.has(_weapon):
		_weapon = options[0] if not options.is_empty() else -1
	if options.is_empty():
		_weapon_box.add_child(UIUtil.note("These models have no direct-fire weapon in common (set it with 'Weapons per model...' on the unit)."))
	var group: ButtonGroup = ButtonGroup.new()
	for wi: int in options:
		var w: WeaponData = _shooter_unit.data.weapons[wi]
		var rng: String = Lang.t("%dcm") % w.range_cm
		if w.range_cm_min > 0:
			rng = Lang.t("%d-%dcm") % [w.range_cm_min, w.range_cm]
		var fired: int = 0
		for m: TeamState in _shooters:
			if m.fired.has(Combat.weapon_index(state.unit_of(m), m, w.weapon_name)):
				fired += 1
		var cb: CheckBox = ink_check(CheckBox.new())
		cb.button_group = group
		cb.text = Lang.t("%s   range %s, ROF %s halted / %s moving, Anti-tank %d, Firepower %s%s") % [w.weapon_name, rng,
				str(w.rof_static) if w.rof_static > 0 else "-", str(w.rof_moving) if w.rof_moving > 0 else "-",
				w.anti_tank, TYRules.needed_text(w.firepower), "   (ALREADY FIRED)" if fired > 0 else ""]
		cb.set_pressed_no_signal(wi == _weapon)
		cb.pressed.connect(_on_weapon_chosen.bind(wi))
		_weapon_box.add_child(cb)
	_rules_label.text = RulesDB.summary_bbcode(_shooter_unit.data, _shooter_unit.data.weapons[_weapon] if _weapon >= 0 else null)
	_fit_smoke()


func _on_weapon_chosen(wi: int) -> void:
	_weapon = wi
	_problem = ""
	_refresh()


## "Fire Smoke instead" only for a weapon with the Smoke rule.
func _fit_smoke() -> void:
	var can_smoke: bool = _weapon >= 0 and _shooter_unit != null and TYRules.weapon_has(_shooter_unit.data.weapons[_weapon], "Smoke")
	_chk_fire_smoke.visible = can_smoke
	if not can_smoke:
		_chk_fire_smoke.set_pressed_no_signal(false)


func _on_situation_toggled(_on: bool) -> void:
	_update_preview()


## The shooting ctx against target model `m`: its own distance, facing and cover; the volley ticks are shared.
func _ctx_model(m: TeamState) -> Dictionary:
	var u: UnitInstance = state.unit_of(m)
	var s: Dictionary = _situ[m] if _situ.has(m) else _default_situ(u, m)
	return {
		"range_cm": range_cm(m),
		"facing": str(FACINGS[int(s["facing"])]),
		"concealed": bool(s["concealed"]),
		"gone_to_ground": bool(s["gone_to_ground"]),
		"out_of_command": _chk_command.button_pressed,
		"smoke": _chk_smoke.button_pressed,
		"night": _chk_night.button_pressed,
		"bulletproof": bool(s["bulletproof"]),
		"target_stationary": m.move_mode == UnitInstance.MoveMode.HALTED,
		"fire_smoke": _chk_fire_smoke.visible and _chk_fire_smoke.button_pressed,
	}


## target TeamState -> ctx, for Combat.plan_volley / fire_volley.
func _ctx_for() -> Dictionary:
	var out: Dictionary = {}
	for m: TeamState in _targets:
		out[m] = _ctx_model(m)
	return out


## Shots aimed at each chosen target, in the order of _targets.
func _shot_list() -> Array:
	var out: Array = []
	for m in _targets:
		out.append(int(_shots.get(m, 1)))
	return out


## Target models of one unit share a part of the volley only when their situation is the same.
func _split() -> Dictionary:
	var keys: Array = []
	for m: TeamState in _targets:
		keys.append(str(_ctx_model(m)))
	return Combat.split_volley(state, _shooters, _weapon_name(), _targets, _shot_list(), keys)


## Plans the whole volley without rolling: {"ok", "error", "plans"} plus "split".
func plan() -> Dictionary:
	var split: Dictionary = _split()
	for m: TeamState in _targets:
		var rp: String = range_problem(m)
		if rp != "":
			return {"ok": false, "error": rp, "plans": [], "split": split}
	var p: Dictionary = Combat.plan_volley(split, _ctx_for())
	p["split"] = split
	return p


# ------------------------------------------------------------------ explanation

func _show_error() -> void:
	var msg: String = _problem
	if msg == "" and _plan_error != "":
		msg = Lang.t("Cannot fire: %s") % _plan_error
	_error.text = msg
	_error.visible = msg != ""


func _update_preview() -> void:
	if _preview == null:
		return
	_plan_error = ""
	if _shooters.is_empty() or _targets.is_empty() or _weapon < 0:
		_preview.text = "[color=#444444]The explanation of the shot appears here once the shooters, the targets and the weapon are chosen.[/color]"
		_fire_btn.disabled = true
		_show_error()
		return
	var p: Dictionary = plan()
	_fire_btn.disabled = not p["ok"]
	if not p["ok"]:
		_plan_error = str(p["error"])
	_preview.text = explain(p)
	_show_error()


func _part_codes(part: Dictionary) -> String:
	var codes: PackedStringArray = []
	for m: TeamState in part["targets"]:
		codes.append(m.code)
	return ", ".join(codes)


## What the numbers mean, step by step. `p` is the result of plan().
func explain(p: Dictionary) -> String:
	if not p["ok"]:
		return Lang.t("[color=#a04000][b]Cannot fire:[/b] %s[/color]") % TYRules.esc(str(p["error"]))
	var plans: Array = p["plans"]
	var parts: Array = p["split"]["parts"]
	var groups: Array = p["split"]["groups"]
	var first: Dictionary = plans[0]
	var w: WeaponData = first["w"]
	var top: int = max_shots()
	var ctx_for: Dictionary = _ctx_for()

	# 1. dice
	var per_unit: PackedStringArray = []
	for g in groups:
		per_unit.append(Lang.t("%s: %d model(s), %d shot(s)") % [(g["unit"] as UnitInstance).code, (g["models"] as Array).size(), int(g["capacity"])])
	var text: String = Lang.t("[b]1. How many dice:[/b] models x ROF = at most [b]%d shots[/b] (%s); you aimed [b]%d[/b], so %d dice are rolled   [color=#555555](ROF = shots per model. Halted ROF if the model did not move, Moving ROF if it moved, is Pinned Down, tried to Dig In or is an aircraft.)[/color]\n") % [
			top, ", ".join(per_unit), shots_total(), shots_total()]

	# 2. to hit, one line per part
	text += Lang.t("[b]2. To hit:[/b]\n")
	for i in plans.size():
		var pl: Dictionary = plans[i]
		var part: Dictionary = parts[i]
		var aimed: int = 0
		for n in part["shots"]:
			aimed += int(n)
		var c: Dictionary = Combat.part_ctx(ctx_for, part)
		text += Lang.t("      %s -> %s (%s, %s): %d dice need [b]%s[/b]   [color=#555555](%s)[/color]\n") % [
				TYRules.esc((part["shooter"] as UnitInstance).code), TYRules.esc((part["target"] as UnitInstance).label), _part_codes(part),
				range_text(part["targets"][0]), aimed, TYRules.needed_text(pl["needed"]), TYRules.esc(", ".join(pl["parts"]))]
		if int(pl["needed"]) > 6:
			text += Lang.t("      [color=#555555]More than 6: roll a 6, then roll again and get %d+.[/color]\n") % (int(pl["needed"]) - 2)

	# 3. effect of a hit, per group of targets in the same situation
	if bool(_ctx_model(_targets[0])["fire_smoke"]):
		text += Lang.t("[b]3. Every hit[/b] places a Smoke ball on the target instead of doing damage (special rule Smoke). Shots into, through or out of Smoke get +1 to hit.\n")
	else:
		var seen: Dictionary = {}
		for part in parts:
			var line: String = _explain_hit(part["target"], w, Combat.part_ctx(ctx_for, part), part["targets"], parts.size() > 1)
			if not seen.has(line):
				seen[line] = true
				text += line

	# 4. who takes the hits
	var codes: PackedStringArray = []
	for m: TeamState in _targets:
		codes.append("%s x%d" % [m.code, int(_shots.get(m, 1))])
	text += Lang.t("[b]4. Who takes the hits:[/b] each model takes the hits of the shots aimed at it: %s. ") % ", ".join(codes)
	var spare: int = top - shots_total()
	if spare > 0:
		text += Lang.t("[color=#a04000]%d shot(s) not aimed yet: press + on a target or click another model.[/color] ") % spare
	text += Lang.t("5 hits on a unit in one turn Pin Down infantry and guns.")
	text += Lang.t("\n[b]5. Which weapons can fire:[/b] an Infantry model fires one of its weapons per turn; a Tank or Aircraft fires all its MGs or one other weapon.")
	if not bool(_ctx_model(_targets[0])["fire_smoke"]):
		text += Lang.t("\n[b]6. Chances (estimate before rolling):[/b]\n") + Odds.bbcode(chances(p)).trim_suffix("\n")

	var notes: Array = []
	var warnings: Array = []
	for pl in plans:
		for n in pl.get("notes", []):
			if not notes.has(n):
				notes.append(n)
		for wm in pl["warnings"]:
			if not warnings.has(wm):
				warnings.append(wm)
	if not notes.is_empty():
		text += Lang.t("\n[color=#1b5fa8][b]Special rules applied:[/b] %s[/color]") % TYRules.esc("; ".join(notes))
	var riders: int = 0
	for tm: TeamState in _targets:
		riders += state.passengers(tm, true).size()
	if riders > 0:
		text += Lang.t("\n[color=#1b5fa8]%d infantry model(s) ride on top of the targets: they are hit every time their tank is hit (Infantry Save, no cover).[/color]") % riders
	for wmsg in warnings:
		text += "\n[color=#a04000](!) %s[/color]" % TYRules.esc(str(wmsg))
	return text


## Odds.estimate of the planned volley `p` (from plan(), must be ok): one entry per target model of every part.
func chances(p: Dictionary) -> Array:
	var entries: Array = []
	var ctx_for: Dictionary = _ctx_for()
	var parts: Array = p["split"]["parts"]
	for i in parts.size():
		var part: Dictionary = parts[i]
		var pl: Dictionary = p["plans"][i]
		var c: Dictionary = Combat.part_ctx(ctx_for, part)
		var rctx: Dictionary = {"facing": str(c.get("facing", "front")), "range_cm": int(c.get("range_cm", 0)),
				"bulletproof": bool(c.get("bulletproof", false))}
		var t: UnitInstance = part["target"]
		for j in (part["targets"] as Array).size():
			var m: TeamState = part["targets"][j]
			entries.append({"unit": t, "model": m, "shots": int(part["shots"][j]), "p_hit": Odds.hit_chance(int(pl["needed"])),
					"eff": Odds.hit_effect(pl["w"], part["shooter"], t, m, rctx)})
	return Odds.estimate(entries)


## Step 3 of the explanation for target models `tms` of unit `t` in situation `c`: what a hit on them does.
func _explain_hit(t: UnitInstance, w: WeaponData, c: Dictionary, tms: Array, named: bool) -> String:
	var codes: PackedStringArray = []
	for tm: TeamState in tms:
		codes.append(tm.code)
	var head: String = Lang.t("[b]3. Every hit on %s:[/b]") % ", ".join(codes) if named else "[b]3. Every hit:[/b]"
	if t.uses_armour():
		var facing: String = str(c["facing"])
		var first: TeamState = tms[0] if not tms.is_empty() else null
		var armour: int = TYRules.armour_value(t, facing, w, first)
		var text: String = Lang.t("%s the target rolls a die and adds its %s armour %d. Compared with the weapon's Anti-tank %d:\n") % [head, facing, armour, w.anti_tank]
		var mixed: String = TYRules.armour_mix_text(t, tms, facing, w)
		if mixed != "":
			text += "      " + mixed + "\n"
		text += Lang.t("      higher = no effect   |   equal = Firepower %s bails it out   |   lower = Firepower %s destroys it, otherwise bailed out\n") % [
				TYRules.needed_text(w.firepower), TYRules.needed_text(w.firepower)]
		text += Lang.t("      [color=#555555]So it shrugs the hit off on a roll of %d or more (+1 armour beyond %dcm, not against HEAT).[/color]\n") % [
				maxi(w.anti_tank - armour + 1, 1), TYRules.LONG_RANGE_CM]
		return text
	var extra: String = ""
	var in_cover: bool = bool(c["bulletproof"]) or t.foxholes
	for tm: TeamState in tms:
		in_cover = in_cover or tm.in_building
	if t.is_air() or (in_cover and t.is_ground()):
		extra = Lang.t(" %s: after a failed save the shooter must still pass Firepower %s to destroy it.") % [
				"Aircraft" if t.is_air() else "Bulletproof Cover (building, Foxholes or ticked)", TYRules.needed_text(w.firepower)]
	if TYRules.weapon_has(w, "Brutal") and (t.is_ground() or t.is_unarmoured()):
		extra += Lang.t(" Special rule Brutal: successful saves are rolled again.")
	return Lang.t("%s the target model rolls its Save %s. A failed save destroys the model.%s\n") % [head, TYRules.needed_text(t.save_value()), extra]


# ------------------------------------------------------------------ fire

func _on_fire() -> void:
	fire()


## Rolls the volley. Returns the result of Combat.fire_volley plus "plan" (the plan of its first part).
## Coroutine (the dice may be typed in by the user): call it with await.
func fire() -> Dictionary:
	if _shooters.is_empty() or _targets.is_empty() or _weapon < 0:
		_problem = "Choose the shooters, the targets and the weapon first."
		_show_error()
		return {"ok": false}
	for m: TeamState in _targets:
		if range_problem(m) != "":
			_problem = range_problem(m)
			_show_error()
			return {"ok": false}
	Combat.begin_rolls()
	_fire_btn.disabled = true                                    # no second press while dice are being typed in
	var res: Dictionary = await Combat.fire_volley(state, _split(), _ctx_for())
	if not res["ok"]:
		_result.text = str(res.get("error", ""))
		_update_preview()
		return res
	res["plan"] = res["plans"][0]
	_dice.play_groups(Combat.roll_groups(res["results"]))        # to hit, then saves / armour, then Firepower
	var needs: PackedStringArray = []
	for pl in res["plans"]:
		var nt: String = TYRules.needed_text(pl["needed"])
		if not needs.has(nt):
			needs.append(nt)
	_result.text = Lang.t("%d dice needing %s: %d hit(s)  ->  %d destroyed, %d bailed out   (details in the event log)") % [
			(res["results"] as Array).size(), " / ".join(needs), res["hits"], res["destroyed"], res["bailed"]]
	_clear_choice()
	_refresh()
	_hint.text = "Done. Click your next models that shoot."
	return res
