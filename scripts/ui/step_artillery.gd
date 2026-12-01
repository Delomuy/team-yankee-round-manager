class_name ArtilleryPanel
extends StepPanel
## Artillery Step, model against model (same way of working and layout as the Shooting step, no modes).
##   1. click the models that fire (same kind, same unit, with a bombardment weapon; a unit's name = all of them)
##   2. pick the weapon, set the distance to the Aiming Point and Range In (up to three attempts on the spotter's Skill)
##   3. 'Choose models under the Template...' (a window: army, then models; they may be from several units); set each target unit's situation
##   4. read the explanation and press FIRE: one die per model under the Template
## A model that cannot be chosen is refused with the reason in red.
## Also handles aircraft Salvo bombardments and Smoke Bombardments (no targets needed).

var _shooters: Array = []              # chosen TeamState of _shooter_unit (same kind)
var _shooter_unit: UnitInstance = null
var _targets: Array = []               # chosen enemy TeamState under the Template (any units)
var _situ: Dictionary = {}             # target UnitInstance -> {"gone_to_ground", "bulletproof"}
var _weapon: int = -1
var _spotters: Array = []
var _attempts: Dictionary = {}         # "unit_weapon" -> 1..3 (Ranged In) or -1 (failed)
var _problem: String = ""              # why the last click was refused (shown in red until the next good click)

var _hint: Label
var _error: Label
var _aim_spin: SpinBox                 # distance from the battery to the Aiming Point
var _aim_reach: Label
var _situ_box: VBoxContainer
var _own_box: VBoxContainer
var _targets_btn: Button
var _weapon_box: VBoxContainer
var _rules_label: RichTextLabel
var _spotter_opt: OptionButton
var _chk_night: CheckBox
var _chk_smoke: CheckBox
var _chk_repeat: CheckBox
var _chk_skip: CheckBox
var _chk_nospot: CheckBox
var _range_status: Label
var _preview: RichTextLabel
var _dice: DiceTray
var _result: Label
var _fire_btn: Button


## Laid out like the Shooting step so it fits the screen: your models and the weapon on the left; spotting, the
## models under the Template (chosen in a window), the explanation and FIRE on the right.
func build() -> void:
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_child(step_top("Artillery Step", Lang.t("Click your models that fire (same kind, same unit; a unit's name takes all of them). Pick the weapon, set the "
			+ "distance to the Aiming Point and Range In. Then choose every enemy model under the Template. Teams that Moved (except "
			+ "Aircraft) or are Pinned Down (except Armoured Tanks) cannot bombard. Danger Close: no Artillery Template within 10cm of "
			+ "friendly teams (15cm for Salvo). Tanks use Top armour; Infantry and Unarmoured units that are hit are Pinned Down."),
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

	# ---- left: your models, weapon
	var left: VBoxContainer = UIUtil.vbox(4)
	left.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	left.size_flags_stretch_ratio = 0.85
	var own_scroll: ScrollContainer = ScrollContainer.new()
	own_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	own_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_own_box = UIUtil.vbox(4)
	own_scroll.add_child(grid_frame("YOUR MODELS  (click the ones that bombard)", _own_box, AppTheme.BROWN))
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

	# ---- right: spotting and ranging in, targets, explanation, FIRE
	var right: VBoxContainer = UIUtil.vbox(6)
	right.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	right.size_flags_vertical = Control.SIZE_EXPAND_FILL
	right.size_flags_stretch_ratio = 1.15
	var srow: HBoxContainer = UIUtil.hbox(6)
	srow.add_child(UIUtil.label("Spotting team from:"))
	_spotter_opt = OptionButton.new()
	_spotter_opt.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_spotter_opt.clip_text = true
	srow.add_child(_spotter_opt)
	srow.add_child(UIUtil.label("Distance to the Aiming Point:"))
	_aim_spin = UIUtil.small_spin(0, 999, 60, 3)
	_aim_spin.suffix = "cm"
	_aim_spin.tooltip_text = "Distance from the bombarding models to the Aiming Point (the centre of the Template), in cm."
	_aim_spin.value_changed.connect(func(_v: float) -> void: _update_preview())
	srow.add_child(_aim_spin)
	_aim_reach = UIUtil.label("")
	srow.add_child(_aim_reach)
	right.add_child(srow)
	var checks: HFlowContainer = HFlowContainer.new()
	checks.add_theme_constant_override("h_separation", 12)
	_chk_repeat = ink_check(UIUtil.check("Repeat Bombardment on the Ranged In marker"))
	_chk_repeat.tooltip_text = "Repeat Bombardment on the Ranged In marker: Ranges In at once, no penalty."
	_chk_skip = ink_check(UIUtil.check("No ranging needed (Aircraft)"))
	_chk_nospot = ink_check(UIUtil.check("Not in Line of Sight of the Spotting Team (+1)"))
	_chk_smoke = ink_check(UIUtil.check("Through Smoke (+1)"))
	_chk_night = ink_check(UIUtil.check("Night (+1)"))
	for c: CheckBox in [_chk_repeat, _chk_skip, _chk_nospot, _chk_smoke, _chk_night]:
		c.toggled.connect(_on_option_toggled)
		checks.add_child(c)
	right.add_child(checks)
	var rrow: HBoxContainer = UIUtil.hbox(8)
	rrow.add_child(UIUtil.button("Roll to Range In", _on_range_in))
	_range_status = UIUtil.bold_label("Not Ranged In yet", 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	rrow.add_child(_range_status)
	right.add_child(rrow)

	var tv: VBoxContainer = UIUtil.vbox(4)
	tv.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var t_head: HBoxContainer = UIUtil.hbox(8)
	var t_title: Label = UIUtil.bold_label("UNDER THE TEMPLATE: situation of each unit", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	t_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	t_head.add_child(t_title)
	_targets_btn = UIUtil.button("Choose models under the Template...", open_targets)
	_targets_btn.tooltip_text = "Opens a window with the enemy models: choose the army (when there are several), then every model under the Template."
	t_head.add_child(_targets_btn)
	tv.add_child(t_head)
	var situ_scroll: ScrollContainer = ScrollContainer.new()
	situ_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	situ_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	situ_scroll.custom_minimum_size = Vector2(0, 70)
	_situ_box = UIUtil.vbox(3)
	_situ_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	situ_scroll.add_child(_situ_box)
	tv.add_child(situ_scroll)
	var t_frame: PanelContainer = UIUtil.paper_frame(tv, AppTheme.RED, 8, 8, 6, 2)
	t_frame.size_flags_vertical = Control.SIZE_EXPAND_FILL
	right.add_child(t_frame)

	_preview = UIUtil.rich(100)
	_preview.scroll_active = true
	_preview.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_preview.add_theme_color_override("default_color", UIUtil.INK)
	var p_frame: PanelContainer = UIUtil.paper_frame(_preview, AppTheme.EDGE, 8, 10, 6, 2)
	p_frame.size_flags_vertical = Control.SIZE_EXPAND_FILL
	p_frame.size_flags_stretch_ratio = 1.6
	right.add_child(p_frame)
	var fire_row: HBoxContainer = UIUtil.hbox(10)
	_fire_btn = UIUtil.button("FIRE bombardment!", _on_fire)
	_fire_btn.custom_minimum_size = Vector2(200, 44)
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
	_spotters = state.friendly_living()
	for u: UnitInstance in _spotters:
		_spotter_opt.add_item(Lang.t("%s (Skill %s)") % [u.label, TYRules.needed_text(u.data.skill)])
	_refresh()


## "Choose models under the Template...": the window with the enemy models (StepPanel.open_picker).
func open_targets() -> void:
	if enemy_players().is_empty():
		_after_click("No enemy model is left.")
		return
	var first: int = state.unit_of(_targets[0]).owner_id if not _targets.is_empty() else _pick_player
	open_picker(Lang.t("Models under the Template"), Lang.t("Click every model under the Template (a unit's name = all its models)"), first,
			func(box: VBoxContainer, units: Array) -> void:
				fill_models(box, units, _targets, ModelTile.Mark.TARGET, _on_enemy_clicked, _on_enemy_unit_clicked),
			_refresh)
	_refresh()


# ------------------------------------------------------------------ helpers

## The bombardment weapons a model can fire (indexes into its unit's weapons).
static func bombard_weapons(u: UnitInstance, m: TeamState) -> Array:
	var out: Array = []
	for wi in m.weapons:
		if int(wi) < u.data.weapons.size() and TYRules.is_bombardment(u.data.weapons[int(wi)]):
			out.append(int(wi))
	return out


func _key() -> String:
	return "%d_%d" % [_shooter_unit.get_instance_id() if _shooter_unit != null else 0, _weapon]


func attempt() -> int:
	return int(_attempts.get(_key(), 0))


func _is_smoke() -> bool:
	return _shooter_unit != null and _weapon >= 0 and TYRules.weapon_has(_shooter_unit.data.weapons[_weapon], "Smoke Bombardment")


## The target models grouped by their unit: [[unit, [models]], ...].
func _groups() -> Array:
	var out: Array = []
	for u: UnitInstance in state.enemy_living():
		var mine: Array = []
		for m in _targets:
			if u.teams.has(m):
				mine.append(m)
		if not mine.is_empty():
			out.append([u, mine])
	return out


# ------------------------------------------------------------------ choosing

func _on_reset() -> void:
	_shooters.clear()
	_shooter_unit = null
	_targets.clear()
	_situ.clear()
	_weapon = -1
	_problem = ""
	_refresh()


func _on_clear_targets() -> void:
	_targets.clear()
	_situ.clear()
	_problem = ""
	_refresh()


## Why model `m` of unit `u` cannot bombard ("" = it can).
func shooter_problem(u: UnitInstance, m: TeamState) -> String:
	if not m.is_active():
		return Lang.t("%s is %s and cannot bombard.") % [m.code, m.status_text().to_lower()]
	if m.mounted():
		return Lang.t("%s is being carried by %s and cannot bombard.") % [m.code, m.carrier.code]
	if bombard_weapons(u, m).is_empty():
		return Lang.t("%s has no Artillery or Salvo weapon.") % m.code
	var problem: String = Combat.bombard_problem(u)
	if problem != "":
		return problem
	if not m.fired.is_empty():
		return Lang.t("%s already fired this turn: a Bombardment is fired instead of its other weapons.") % m.code
	return ""


## A model of the team playing was clicked: it joins the battery (or leaves it). Returns "" or why not.
func pick_shooter(u: UnitInstance, m: TeamState) -> String:
	if _shooters.has(m):
		_shooters.erase(m)
		if _shooters.is_empty():
			_shooter_unit = null
		return ""
	var problem: String = shooter_problem(u, m)
	if problem != "":
		return problem
	if not _shooters.is_empty():
		var first: TeamState = _shooters[0]
		if u != _shooter_unit or m.kind != first.kind:
			return Lang.t("Only models of the same kind from the same unit bombard together (%s are %s).") % [_shooter_unit.code, first.kind]
	_shooter_unit = u
	_shooters.append(m)
	if _shooters.size() == 1:
		_chk_skip.set_pressed_no_signal(u.is_air())
		for i in _spotters.size():
			if _spotters[i] == u:
				_spotter_opt.select(i)
	return ""


## The name of unit `u` was clicked: every model of it that can bombard joins (one kind: the one already chosen,
## else the first that can); if they are all chosen already, they leave. Returns "" or why not.
func pick_unit_shooters(u: UnitInstance) -> String:
	if not _shooters.is_empty() and u != _shooter_unit:
		return Lang.t("Only models of the same kind from the same unit bombard together (%s are %s).") % [_shooter_unit.code, (_shooters[0] as TeamState).kind]
	var kind: String = (_shooters[0] as TeamState).kind if not _shooters.is_empty() else ""
	var first_problem: String = ""
	var pool: Array = []
	for m: TeamState in u.teams:
		if kind != "" and m.kind != kind:
			continue
		if _shooters.has(m):
			pool.append(m)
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
		return Lang.t("No model of %s can bombard now: %s") % [u.label, first_problem]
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


## An enemy model was clicked: it is (or is no longer) under the Template.
func pick_target(u: UnitInstance, m: TeamState) -> String:
	if _targets.has(m):
		_targets.erase(m)
		_prune_situ()
		return ""
	if _shooters.is_empty():
		return "First click your models that bombard (gold frame), then the enemy models under the Template."
	if u.is_air():
		return "A Bombardment only hits Tank, Infantry and Landed Aircraft teams, not flying Aircraft."
	if not m.is_alive():
		return Lang.t("%s is already destroyed.") % m.code
	if m.mounted():
		return Lang.t("%s is being carried by %s: choose the vehicle.") % [m.code, m.carrier.code]
	if _is_smoke():
		return "A Smoke Bombardment needs no targets: press FIRE to place the Smoke Screen."
	_targets.append(m)
	if not _situ.has(u):
		_situ[u] = {"gone_to_ground": u.is_gone_to_ground(), "bulletproof": false}
	return ""


## The name of enemy unit `u` was clicked: all its models are under the Template (or, if they all are already, none).
func pick_unit_targets(u: UnitInstance) -> String:
	var pool: Array = []
	for m: TeamState in u.teams:
		if m.is_alive() and not m.mounted():
			pool.append(m)
	if pool.is_empty():
		return Lang.t("%s has no model that can be hit.") % u.label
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


## Forgets the situation of target units that no longer have a model under the Template.
func _prune_situ() -> void:
	var keep: Dictionary = {}
	for g in _groups():
		keep[g[0]] = true
	for u in _situ.keys():
		if not keep.has(u):
			_situ.erase(u)


func _after_click(problem: String) -> void:
	_problem = problem
	_refresh()


func _on_own_clicked(m: TeamState, u: UnitInstance) -> void:
	_after_click(pick_shooter(u, m))


func _on_enemy_clicked(m: TeamState, u: UnitInstance) -> void:
	_after_click(pick_target(u, m))


func _on_own_unit_clicked(u: UnitInstance) -> void:
	_after_click(pick_unit_shooters(u))


func _on_enemy_unit_clicked(u: UnitInstance) -> void:
	_after_click(pick_unit_targets(u))


## Is the Aiming Point within the weapon's range? Returns "" or why not.
func range_problem() -> String:
	if _shooter_unit == null or _weapon < 0:
		return ""
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	var d: int = int(_aim_spin.value)
	if w.range_cm > 0 and d > w.range_cm:
		return Lang.t("Out of range: the Aiming Point is %dcm away, %s reaches %dcm.") % [d, w.weapon_name, w.range_cm]
	if d < w.range_cm_min:
		return Lang.t("Inside minimum range: %s needs the Aiming Point at least %dcm away.") % [w.weapon_name, w.range_cm_min]
	return ""


## One row per unit under the Template: its models, Gone to Ground, Bulletproof Cover.
func _fill_situ() -> void:
	UIUtil.clear_children(_situ_box)
	var groups: Array = _groups()
	if groups.is_empty():
		_situ_box.add_child(UIUtil.note("Press 'Choose models under the Template...': each unit under it gets a row here for its situation."))
		return
	for g in groups:
		var u: UnitInstance = g[0]
		var s: Dictionary = _situ[u]
		var codes: PackedStringArray = []
		for m: TeamState in g[1]:
			codes.append(m.code)
		var row: HFlowContainer = HFlowContainer.new()
		row.add_theme_constant_override("h_separation", 10)
		var name_lbl: Label = UIUtil.bold_label("%s  (%s)" % [u.label, ", ".join(codes)], 13, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
		name_lbl.custom_minimum_size = Vector2(300, 0)
		name_lbl.clip_text = true
		name_lbl.tooltip_text = name_lbl.text
		row.add_child(name_lbl)
		var gone: CheckBox = ink_check(UIUtil.check("Gone to Ground (+1 to hit)", bool(s["gone_to_ground"])))
		gone.toggled.connect(func(on: bool) -> void:
			_situ[u]["gone_to_ground"] = on
			_update_preview())
		row.add_child(gone)
		if u.is_ground():
			var cover: CheckBox = ink_check(UIUtil.check("Bulletproof Cover", bool(s["bulletproof"])))
			if u.foxholes:
				cover.set_pressed_no_signal(true)
				cover.disabled = true
				cover.tooltip_text = "In Foxholes: Bulletproof Cover by itself (models in buildings too)."
			else:
				cover.tooltip_text = "Infantry in Bulletproof Cover: a failed save still needs the weapon's Firepower to destroy it (models in buildings count by themselves)."
				cover.toggled.connect(func(on: bool) -> void:
					_situ[u]["bulletproof"] = on
					_update_preview())
			row.add_child(cover)
		_situ_box.add_child(row)


func _on_option_toggled(_on: bool) -> void:
	_update_preview()


# ------------------------------------------------------------------ drawing

func _refresh() -> void:
	_fill_weapons()
	_prune_situ()
	_fill_situ()
	fill_models(_own_box, state.friendly_living(), _shooters, ModelTile.Mark.SHOOTER, _on_own_clicked, _on_own_unit_clicked)
	refresh_picker(Lang.t("%d model(s) under the Template. Click a chosen model again to drop it.") % _targets.size(), _problem)
	if _shooters.is_empty():
		_hint.text = "Click your models that bombard (gold frame): one kind, one unit. A unit's name takes all of its models."
	elif _targets.is_empty() and not _is_smoke():
		_hint.text = Lang.t("%d model(s) chosen. Pick the weapon, set the distance and Range In, then press 'Choose models under the Template...'.") % _shooters.size()
	elif _is_smoke():
		_hint.text = "Smoke Bombardment: Range In, then FIRE to place the Smoke Screen."
	else:
		_hint.text = Lang.t("%d model(s) under the Template. Set each unit's situation, Range In and FIRE.") % _targets.size()
	_update_status()
	_update_preview()


func _show_error(plan_error: String) -> void:
	var msg: String = _problem
	if msg == "" and plan_error != "":
		msg = Lang.t("Cannot fire: %s") % plan_error
	_error.text = msg
	_error.visible = msg != ""


func _fill_weapons() -> void:
	UIUtil.clear_children(_weapon_box)
	if _shooters.is_empty():
		_weapon = -1
		_weapon_box.add_child(UIUtil.note("Choose the models that bombard: their Artillery / Salvo weapons appear here."))
		_rules_label.text = ""
		return
	var options: Array = bombard_weapons(_shooter_unit, _shooters[0])
	if not options.has(_weapon):
		_weapon = options[0] if not options.is_empty() else -1
		_fit_aim()
	var group: ButtonGroup = ButtonGroup.new()
	for wi: int in options:
		var w: WeaponData = _shooter_unit.data.weapons[wi]
		var state_text: String = ""
		if _shooter_unit.used_once.has(wi):
			state_text = "   (USED)"
		else:
			for m: TeamState in _shooters:
				if m.fired.has(wi):
					state_text = "   (ALREADY FIRED)"
		var cb: CheckBox = ink_check(CheckBox.new())
		cb.button_group = group
		cb.text = Lang.t("%s   %s, Anti-tank %d, Firepower %s%s%s") % [w.weapon_name, "Artillery" if w.artillery else "Salvo", w.anti_tank,
				TYRules.needed_text(w.firepower), ("   " + ", ".join(w.rules)) if not w.rules.is_empty() else "", state_text]
		cb.set_pressed_no_signal(wi == _weapon)
		cb.pressed.connect(_on_weapon_chosen.bind(wi))
		_weapon_box.add_child(cb)
	_rules_label.text = RulesDB.summary_bbcode(_shooter_unit.data, _shooter_unit.data.weapons[_weapon] if _weapon >= 0 else null)


func _on_weapon_chosen(wi: int) -> void:
	_weapon = wi
	_problem = ""
	_fit_aim()
	_refresh()


## Another weapon: a distance it cannot reach is moved into its range (a distance that fits is kept).
func _fit_aim() -> void:
	if _shooter_unit == null or _weapon < 0 or _aim_spin == null:
		return
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	var top: int = w.range_cm if w.range_cm > 0 else 999
	_aim_spin.set_value_no_signal(clampi(int(_aim_spin.value), w.range_cm_min, maxi(top, w.range_cm_min)))


func _update_status() -> void:
	UIUtil.set_color(_range_status, UIUtil.INK)
	if _shooter_unit == null or _weapon < 0:
		_range_status.text = "Choose models and a weapon"
		return
	var a: int = attempt()
	if a > 0:
		_range_status.text = Lang.t("Ranged In on attempt %d (To Hit +%d)") % [a, a - 1]
		UIUtil.set_color(_range_status, UIUtil.GOOD)
	elif a < 0:
		_range_status.text = "Failed to Range In: no bombardment this turn"
		UIUtil.set_color(_range_status, UIUtil.BAD)
	else:
		_range_status.text = "Not Ranged In yet"


# ------------------------------------------------------------------ explanation

func weapons_firing() -> int:
	var n: int = _shooters.size()
	if _shooter_unit != null and TYRules.unit_has(_shooter_unit.data, "MLRS"):
		n *= 2
	return n


func _update_preview() -> void:
	if _preview == null:
		return
	_fire_btn.disabled = true
	_show_reach()
	if _shooters.is_empty() or _weapon < 0:
		_preview.text = "[color=#444444]The explanation of the bombardment appears here once the models and the weapon are chosen.[/color]"
		_show_error("")
		return
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	var a: int = attempt()
	var firing: int = weapons_firing()
	var mod: int = TYRules.weapons_firing_modifier(firing)
	var too_far: String = range_problem()
	_show_error(too_far)
	var text: String = ""
	if too_far != "":
		text += Lang.t("[color=#a04000][b]Cannot fire:[/b] %s[/color]\n") % TYRules.esc(too_far)
	text += Lang.t("[b]1. Weapons firing:[/b] %d, which changes the score to hit by %+d  [color=#555555](1-2 weapons +1, 3-4 none, 5-6 -1, 7 or more -2%s)[/color]\n") % [
			firing, mod, "; special rule MLRS: each launcher counts as two" if firing != _shooters.size() else ""]
	if a <= 0:
		var sp: UnitInstance = _spotter()
		var ri: Dictionary = Combat.range_in_needed(sp, _shooter_unit)
		if int(ri["needed"]) > 0:
			text += Lang.t("[b]2. Range In:[/b] [color=#a04000]not done yet.[/color] The Spotting Team gets up to three attempts needing [b]%s[/b] (%s). Ranging In on the 2nd attempt gives +1 to hit, on the 3rd +2.\n") % [
					TYRules.needed_text(int(ri["needed"])), TYRules.esc(", ".join(ri["parts"]))]
		else:
			text += Lang.t("[b]2. Range In:[/b] [color=#a04000]%s Choose another Spotting Team.[/color]\n") % TYRules.esc(str(ri.get("error", "")))
	else:
		text += Lang.t("[b]2. Ranged In[/b] on attempt %d%s.\n") % [a, "" if a == 1 else Lang.t(" (+%d to hit)") % (a - 1)]
	if _is_smoke():
		text += Lang.t("[b]3. Smoke Bombardment[/b] (special rule): no targets and no Danger Close; a Smoke Screen %dcm long (10cm per weapon). Once per game. It blocks Line of Sight beyond 15cm and gives +1 to hit through it.") % (firing * 10)
		_fire_btn.disabled = a <= 0 or too_far != ""
		_preview.text = text
		return
	if _targets.is_empty():
		text += Lang.t("[b]3. Targets:[/b] [color=#a04000]click every enemy model under the Template.[/color]")
		_preview.text = text
		return
	text += Lang.t("[b]3. To hit:[/b] one die for every model under the Template (%d dice):\n") % _targets.size()
	for g in _groups():
		var t: UnitInstance = g[0]
		var codes: PackedStringArray = []
		for m: TeamState in g[1]:
			codes.append(m.code)
		var th: Dictionary = TYRules.bombard_needed(_shooter_unit, w, t, firing, _ctx(maxi(a, 1), false, t))
		var line: String = Lang.t("      %s (%s): hit on [b]%s[/b]  [color=#555555](%s)[/color]\n") % [TYRules.esc(t.label), ", ".join(codes),
				TYRules.needed_text(int(th["needed"])), TYRules.esc(", ".join(th["parts"]))]
		if t.uses_armour():
			var models: Array = g[1]
			var armour: int = TYRules.armour_value(t, "top", w, models[0] if not models.is_empty() else null)
			line += Lang.t("            each hit: die + Top armour %d against Anti-tank %d (more = no effect, equal = Firepower %s bails out, less = Firepower %s destroys, else bailed out)") % [
					armour, w.anti_tank, TYRules.needed_text(w.firepower), TYRules.needed_text(w.firepower)]
			var mixed: String = TYRules.armour_mix_text(t, models, "top", w)
			if mixed != "":
				line += "\n            " + mixed
		else:
			line += Lang.t("            each hit: Save %s; in Bulletproof Cover (building, Foxholes) the shooter must also pass Firepower %s. Hit Infantry and Unarmoured units are Pinned Down.") % [
					TYRules.needed_text(t.save_value()), TYRules.needed_text(w.firepower)]
		text += line + "\n"
	var ch: Dictionary = chances()
	if not (ch["results"] as Array).is_empty():
		text += Lang.t("[b]4. Chances (estimate before rolling%s):[/b]\n") % str(ch["note"]) + Odds.bbcode(ch["results"])
	_fire_btn.disabled = a <= 0 or too_far != ""
	_preview.text = text.strip_edges()


## Odds.estimate of the bombardment on the chosen models: {"results", "note"}. Not Ranged In yet = the chances of
## Ranging In on each attempt (with its to-hit penalty) are included; failed to Range In = no results.
func chances() -> Dictionary:
	var none: Dictionary = {"results": [], "note": ""}
	if _shooter_unit == null or _weapon < 0 or _targets.is_empty() or _is_smoke():
		return none
	var a: int = attempt()
	if a < 0:
		return none
	var weights: Array = [1.0]
	var attempts: Array = [a]
	var note: String = ""
	if a == 0 and not (_chk_repeat.button_pressed or _chk_skip.button_pressed):
		var ri: Dictionary = Combat.range_in_needed(_spotter(), _shooter_unit)
		var q: float = Odds.pass_chance(int(ri["needed"]))
		if q <= 0.0:
			return none
		weights = [q, (1.0 - q) * q, (1.0 - q) * (1.0 - q) * q]
		attempts = [1, 2, 3]
		note = Lang.t(", including Ranging In: %s") % Odds.pct(q + (1.0 - q) * q + (1.0 - q) * (1.0 - q) * q)
	elif a == 0:
		attempts = [1]
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	var lists: Array = []
	for at: int in attempts:
		var entries: Array = []
		for g in _groups():
			var t: UnitInstance = g[0]
			var c: Dictionary = _ctx(at, false, t)
			var p_hit: float = Odds.hit_chance(int(TYRules.bombard_needed(_shooter_unit, w, t, weapons_firing(), c)["needed"]))
			var rctx: Dictionary = {"facing": "top", "range_cm": 0, "bulletproof": bool(c["bulletproof"])}
			for m: TeamState in g[1]:
				entries.append({"unit": t, "model": m, "shots": 1, "p_hit": p_hit,
						"eff": Odds.hit_effect(w, _shooter_unit, t, m, rctx)})
		lists.append(Odds.estimate(entries, true))
	return {"results": Odds.mix(lists, weights), "note": note}


## "(16-180cm)" next to the distance, red when the Aiming Point is out of range.
func _show_reach() -> void:
	if _aim_reach == null:
		return
	if _shooter_unit == null or _weapon < 0:
		_aim_reach.text = ""
		return
	var w: WeaponData = _shooter_unit.data.weapons[_weapon]
	if w.range_cm <= 0:
		_aim_reach.text = ""
		return
	_aim_reach.text = Lang.t("(max %dcm)") % w.range_cm if w.range_cm_min <= 0 else Lang.t("(%d-%dcm)") % [w.range_cm_min, w.range_cm]
	var bad: bool = range_problem() != ""
	if bad:
		_aim_reach.text += "  " + Lang.t("OUT OF RANGE")
	UIUtil.set_color(_aim_reach, UIUtil.BAD if bad else UIUtil.MUTED)


func _spotter() -> UnitInstance:
	if _spotter_opt.selected >= 0 and _spotter_opt.selected < _spotters.size():
		return _spotters[_spotter_opt.selected]
	return _shooter_unit


## The bombardment ctx against target unit `u` (its own Gone to Ground and cover; the other ticks are shared).
func _ctx(a: int, later_unit: bool, u: UnitInstance = null) -> Dictionary:
	var c: Dictionary = {"attempt": a, "no_los": _chk_nospot.button_pressed, "smoke": _chk_smoke.button_pressed,
			"night": _chk_night.button_pressed, "bulletproof": false, "continue": later_unit}
	if u != null and _situ.has(u):
		c["gone_to_ground"] = bool(_situ[u]["gone_to_ground"])
		c["bulletproof"] = bool(_situ[u]["bulletproof"])
	return c


# ------------------------------------------------------------------ range in and fire

func _warn(msg: String) -> void:
	_problem = msg
	_show_error("")
	state.log_line("[color=#b35a00](!) %s[/color]" % TYRules.esc(msg))


func _on_range_in() -> void:
	range_in()


## Coroutine (the dice may be typed in by the user): call it with await.
func range_in() -> void:
	if _shooter_unit == null or _weapon < 0:
		_warn("Choose the models that bombard and their weapon first.")
		return
	var u: UnitInstance = _shooter_unit
	var w: WeaponData = u.data.weapons[_weapon]
	for m: TeamState in _shooters:
		if m.fired.has(_weapon):
			_warn(Lang.t("%s already bombarded or fired ranging shots with that weapon this turn.") % m.code)
			return
	var a: int = 0
	if _chk_repeat.button_pressed:
		a = 1
		state.log_line(Lang.t("%s Repeat Bombardment with %s: it is already Ranged In on its Aiming Point, so it Ranges In at once with no penalty.") % [state.tag(u), TYRules.esc(w.weapon_name)])
	elif _chk_skip.button_pressed:
		a = 1
		state.log_line(Lang.t("%s bombards with %s without Ranging In (Aircraft).") % [state.tag(u), TYRules.esc(w.weapon_name)])
	else:
		var spotter: UnitInstance = _spotter()
		var ri: Dictionary = Combat.range_in_needed(spotter, u)
		if int(ri["needed"]) <= 0:
			_warn(str(ri.get("error", "This team cannot spot.")))
			return
		spotter.spotted_this_turn = true
		a = await Combat.range_in(state, spotter, int(ri["needed"]), Lang.t("%s with %s; %s") % [u.label, w.weapon_name, ", ".join(ri["parts"])])
		if a == 0:                  # ranging shots only: these models may not Shoot this turn
			for m: TeamState in _shooters:
				m.fired[_weapon] = true
			u.fired_weapons[_weapon] = true
			u.bombarded_this_turn = true
			u.shot_this_turn = true
	_attempts[_key()] = a if a > 0 else -1
	_problem = ""
	state.touch()
	_refresh()


func _on_fire() -> void:
	fire()


## Resolves the bombardment on every chosen model, unit by unit. Returns the number of hits (-1 = not fired).
## Coroutine (the dice may be typed in by the user): call it with await.
func fire() -> int:
	if _shooter_unit == null or _weapon < 0:
		_warn("Choose the models that bombard and their weapon first.")
		return -1
	var a: int = attempt()
	if a <= 0:
		_warn("Range In first (the weapon must be Ranged In before it can bombard).")
		return -1
	var too_far: String = range_problem()
	if too_far != "":
		_warn(too_far)
		return -1
	if _is_smoke():
		Combat.smoke_bombard(state, _shooter_unit, _weapon, weapons_firing())
		for m: TeamState in _shooters:
			m.fired[_weapon] = true
		_result.text = "Smoke screen placed."
		_finish()
		return 0
	if _targets.is_empty():
		_warn("Press 'Choose targets' and click the models under the Template.")
		return -1
	Combat.begin_rolls()
	var all_results: Array = []
	var hits: int = 0
	var destroyed: int = 0
	var bailed: int = 0
	var first: bool = true
	for g in _groups():
		var ctx: Dictionary = _ctx(a, not first, g[0])
		var res: Dictionary = await Combat.bombard_models(state, _shooter_unit, _shooters, _weapon, g[0], g[1], ctx)
		if not res["ok"]:
			if first:
				_result.text = str(res.get("error", ""))
				return -1
			continue
		first = false
		all_results.append_array(res["results"])
		hits += int(res["hits"])
		destroyed += int(res["destroyed"])
		bailed += int(res["bailed"])
	_dice.play_groups(Combat.roll_groups(all_results))
	_result.text = Lang.t("%d dice: %d hit(s)  ->  %d destroyed, %d bailed out   (details in the event log)") % [all_results.size(), hits, destroyed, bailed]
	_finish()
	return hits


func _finish() -> void:
	_shooters.clear()
	_shooter_unit = null
	_targets.clear()
	_situ.clear()
	_weapon = -1
	_problem = ""
	state.touch()
	_refresh()
	_hint.text = "Done. Click the next models that bombard."
