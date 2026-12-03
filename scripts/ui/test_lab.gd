class_name TestLab
extends VBoxContainer
## The Test range: two test units (A = yours, B = the enemy) whose every number can be changed, to try out every
## situation of the rules without building armies. It has three pages:
##   1. Choose a test: a combat scenario (tanks against tanks, ground to air, air to air, artillery, assaults ...)
##      with its units, sizes, situation and starting step chosen first, or a special rule (RuleTests) - every rule
##      the program applies has a ready-made test that can be rolled many times with and without the rule.
##   2. The two units in full (any number, weapon or special rule can still be changed) and "Start the test".
##   3. The normal round manager on the two units, with its explanations and the event log.
## Layout: scenes/test_range.tscn (create with make()), with test_side.tscn (a unit form), scenario_detail.tscn and
## scenario_side.tscn; lists that come from the code (steps, presets, kinds, moves) and the number / weapon rows are
## filled in here.

static var KIND_NAMES: Array = TestUnits.kind_names()
static var STEPS: Array = TestUnits.step_names()
static var WEAPON_ROWS: int = TestUnits.weapon_rows()
const WEAPON_KINDS := ["Direct fire", "Artillery bombardment", "Salvo bombardment"]
static var NUMBERS: Array = TestUnits.numbers()
static var PRESETS: Dictionary = TestUnits.presets()
const CARD_CHOICE := "Real card (type its id)"
const SCENARIO := preload("res://scenes/scenario_detail.tscn")

var state: BattleState
var _home: Control
var _settings: Control
var _battle_holder: VBoxContainer
var _sides: Array = [{}, {}]                 # per side: field key -> control
var _step_opt: OptionButton
var _player_opt: OptionButton
var _status: Label
var _form_title: Label

# scenario page
var _scen_list: ItemList
var _scen_box: VBoxContainer
var _scen: Dictionary = {}                   # controls of the scenario settings
var _scen_status: Label

# special rules page
var _rule_list: ItemList
var _rule_filter: LineEdit
var _rule_only_tested: CheckBox
var _rules_shown: Array = []                 # [{"name", "tested"}] in list order
var _rule_desc: RichTextLabel
var _rule_test_text: Label
var _rule_result: RichTextLabel
var _rule_buttons: Array = []
var _rule_test: Dictionary = {}


## A new one (scenes/test_range.tscn).
static func make() -> TestLab:
	return (load("res://scenes/test_range.tscn") as PackedScene).instantiate()


func _notification(what: int) -> void:
	if what != NOTIFICATION_SCENE_INSTANTIATED:
		return
	_home = %Home
	_settings = %Settings
	_battle_holder = %BattleHolder
	(%FreeTest as Button).pressed.connect(_on_free_test)
	# page 1: scenarios
	_scen_list = %ScenarioList
	for sc: Dictionary in TestUnits.scenarios():
		_scen_list.add_item(str(sc["name"]))
	_scen_list.item_selected.connect(_on_scenario_selected)
	_scen_box = %ScenarioBox
	# page 1: special rules
	_rule_filter = %RuleFilter
	_rule_filter.text_changed.connect(func(_t: String) -> void: _fill_rule_list())
	_rule_only_tested = %OnlyApplied
	_rule_only_tested.toggled.connect(func(_on: bool) -> void: _fill_rule_list())
	_rule_list = %RuleList
	_rule_list.item_selected.connect(_on_rule_selected)
	_rule_desc = %RuleText
	RulePopup.connect_label(_rule_desc)
	_rule_test_text = %RuleTest
	var cmp: Button = %Compare
	cmp.text = Lang.t("Roll it %d times with and without the rule") % RuleTests.trials()
	cmp.pressed.connect(_on_rule_compare)
	(%WithRule as Button).pressed.connect(_on_rule_open.bind(true))
	(%WithoutRule as Button).pressed.connect(_on_rule_open.bind(false))
	_rule_buttons = [cmp, %WithRule, %WithoutRule]
	_rule_result = %RuleResult
	# page 2: the two units
	(%BackToTests as Button).pressed.connect(func() -> void: _show_page(_home))
	_form_title = %FormTitle
	_step_opt = %Step
	for t in STEPS:
		_step_opt.add_item(str(t))
	_step_opt.select(3)
	_player_opt = %Player
	(%StartTest as Button).pressed.connect(_on_start)
	_status = %Status
	_setup_side(%SideA, 0, "UNIT A  (yours)", Color.html("#1f4f9a"))
	_setup_side(%SideB, 1, "UNIT B  (the enemy)", Color.html("#a82a1a"))
	apply_preset(0, "Main battle tank")
	apply_preset(1, "Infantry platoon")
	_scen_list.select(0)
	_on_scenario_selected(0)
	_fill_rule_list()


func _show_page(page: Control) -> void:
	for p: Control in [_home, _settings, _battle_holder]:
		p.visible = p == page


# ------------------------------------------------------------------ page 1: choose a test

func _on_scenario_selected(index: int) -> void:
	var s: Dictionary = TestUnits.scenarios()[index]
	UIUtil.clear_children(_scen_box)
	_scen = {"scenario": s}
	var detail: VBoxContainer = SCENARIO.instantiate()          # scenes/scenario_detail.tscn
	(detail.get_node("%Title") as Label).text = Lang.t(str(s["name"]))
	(detail.get_node("%Text") as Label).text = str(s["text"])
	_scenario_side(detail.get_node("%SideA"), 0, s)
	_scenario_side(detail.get_node("%SideB"), 1, s)
	var step: OptionButton = detail.get_node("%Step")
	for t in STEPS:
		step.add_item(str(t))
	step.select(int(s.get("step", 3)))
	_scen["step"] = step
	_scen["player"] = detail.get_node("%Player")
	(detail.get_node("%ShowUnits") as Button).pressed.connect(_on_scenario_units)
	(detail.get_node("%Start") as Button).pressed.connect(_on_scenario_start)
	_scen_status = detail.get_node("%Status")
	_scen_box.add_child(detail)


## One side of a scenario (scenes/scenario_side.tscn): which unit, how many models, and its situation.
func _scenario_side(panel: PaperPanel, side: int, s: Dictionary) -> void:
	var key: String = "a" if side == 0 else "b"
	var f: Dictionary = {}
	_scen[key] = f
	var color: Color = Color.html("#1f4f9a") if side == 0 else Color.html("#a82a1a")
	panel.FrameColor = color
	var v: VBoxContainer = panel.get_node("%Body")
	v.add_child(UIUtil.title_bar("UNIT A  (yours)" if side == 0 else "UNIT B  (the enemy)", "", color, 16, ""))
	v.move_child(v.get_child(v.get_child_count() - 1), 0)
	var choices: Array = (s.get(key + "_choices", [s[key]]) as Array).duplicate()
	choices.append(CARD_CHOICE)
	var opt: OptionButton = panel.get_node("%Unit")
	for c in choices:
		opt.add_item(str(c))
	opt.select(maxi(choices.find(s[key]), 0))
	f["unit"] = opt
	var card: LineEdit = panel.get_node("%CardId")
	f["card"] = card
	var models: SpinBox = panel.get_node("%Models")
	_narrow_spin(models)
	models.value = float(TestUnits.preset(str(s[key])).get("models", 1))
	f["models"] = models
	opt.item_selected.connect(func(i: int) -> void:
		card.visible = opt.get_item_text(i) == CARD_CHOICE
		if PRESETS.has(opt.get_item_text(i)):
			models.value = float(TestUnits.preset(opt.get_item_text(i)).get("models", 1)))
	var sit: Dictionary = TestUnits.situation_defaults().duplicate()
	sit.merge(s.get(key + "_sit", {}) as Dictionary, true)
	var mv: OptionButton = panel.get_node("%Moved")
	for t in UnitDefs.MOVE_NAMES:
		mv.add_item(str(t))
	mv.select(int(sit["move"]))
	f["move"] = mv
	var dist: SpinBox = panel.get_node("%Distance")
	_narrow_spin(dist)
	dist.value = float(sit["dist"])
	f["dist"] = dist
	for spec in [["pinned", "%Pinned"], ["foxholes", "%Foxholes"], ["building", "%Building"]]:
		var cb: CheckBox = panel.get_node(str(spec[1]))
		cb.button_pressed = bool(sit[str(spec[0])])
		f[str(spec[0])] = cb


## A number box with room for three digits (UIUtil.small_spin for a box placed in a scene).
func _narrow_spin(sp: SpinBox) -> void:
	sp.get_line_edit().add_theme_constant_override("minimum_character_width", 3)


## The two configurations the scenario page describes ([] with a message in the status line when a card id is wrong).
func scenario_configs() -> Array:
	var out: Array = []
	for side in 2:
		var f: Dictionary = _scen["a" if side == 0 else "b"]
		var opt: OptionButton = f["unit"]
		var choice: String = opt.get_item_text(opt.selected)
		var cfg: Dictionary
		if choice == CARD_CHOICE:
			var id: String = (f["card"] as LineEdit).text.strip_edges()
			var u: UnitData = UnitDatabase.get_unit(StringName(id))
			if u == null:
				_scen_status.text = Lang.t("There is no card with the id '%s' (the id is shown on every card, e.g. TU102).") % id
				return []
			cfg = TestUnits.config_from_card(u)
		else:
			cfg = TestUnits.preset(choice)
		cfg["models"] = int((f["models"] as SpinBox).value)
		cfg["situation"] = {"move": (f["move"] as OptionButton).selected, "dist": int((f["dist"] as SpinBox).value),
			"pinned": (f["pinned"] as CheckBox).button_pressed, "foxholes": (f["foxholes"] as CheckBox).button_pressed,
			"building": (f["building"] as CheckBox).button_pressed}
		out.append(cfg)
	_scen_status.text = ""
	return out


## Fills the unit form from the scenario page. Returns false when a card id is wrong.
func use_scenario() -> bool:
	var cfgs: Array = scenario_configs()
	if cfgs.is_empty():
		return false
	for side in 2:
		set_config(side, cfgs[side])
	_step_opt.select((_scen["step"] as OptionButton).selected)
	_player_opt.select((_scen["player"] as OptionButton).selected)
	_form_title.text = Lang.t("Scenario: %s") % Lang.t(str((_scen["scenario"] as Dictionary)["name"]))
	return true


func _on_scenario_units() -> void:
	if use_scenario():
		_show_page(_settings)


func _on_scenario_start() -> void:
	if use_scenario():
		_on_start()


func _on_free_test() -> void:
	_form_title.text = "Free test"
	_show_page(_settings)


# ------------------------------------------------------------------ page 1, tab 2: special rules

func _fill_rule_list() -> void:
	_rule_list.clear()
	_rules_shown = []
	var find: String = _rule_filter.text.strip_edges().to_lower()
	for r: Dictionary in RuleTests.all_rules():
		if _rule_only_tested.button_pressed and not bool(r["tested"]):
			continue
		if find != "" and not str(r["name"]).to_lower().contains(find):
			continue
		_rules_shown.append(r)
		var i: int = _rule_list.add_item(str(r["name"]))
		if not bool(r["tested"]):
			_rule_list.set_item_custom_fg_color(i, Color(0.45, 0.42, 0.38))
			_rule_list.set_item_tooltip(i, Lang.t("Only described: the program does not apply this rule yet."))


func _on_rule_selected(index: int) -> void:
	var r: Dictionary = _rules_shown[index]
	var rule_name: String = str(r["name"])
	_rule_test = RuleTests.find_test(rule_name) if bool(r["tested"]) else RuleTests.free_test(rule_name)
	_rule_desc.text = RulesDB.describe_bbcode(rule_name, "")
	var cfgs: Array = RuleTests.configs(_rule_test, true)
	var where: String = Lang.t("on the first weapon of unit A") if str(_rule_test["on"]) == "a_weapon" \
			else (Lang.t("on unit B") if str(_rule_test["on"]) == "b_unit" else Lang.t("on unit A"))
	_rule_test_text.text = Lang.t("Unit A: %s. Unit B: %s. The rule is put %s. Starts at: %s.") % [
			str((cfgs[0] as Dictionary)["name"]), str((cfgs[1] as Dictionary)["name"]), where, Lang.t(STEPS[int(_rule_test["step"])])] \
			+ "\n" + Lang.t(str(_rule_test["text"]))
	_rule_result.text = ""
	(_rule_buttons[0] as Button).disabled = str(_rule_test.get("sim", "")) == ""
	(_rule_buttons[1] as Button).disabled = false
	(_rule_buttons[2] as Button).disabled = false


func _on_rule_compare() -> void:
	if _rule_test.is_empty():
		return
	var res: Dictionary = await TYRules.job_result(RuleTests.compare(_rule_test, RuleTests.trials()))
	_rule_result.text = RuleTests.result_bbcode(_rule_test, res)


## Opens the unit form on the test of the selected rule, with or without the rule.
func use_rule_test(test: Dictionary, with_rule: bool) -> void:
	var cfgs: Array = RuleTests.configs(test, with_rule)
	for side in 2:
		set_config(side, cfgs[side])
	_step_opt.select(int(test["step"]))
	_player_opt.select(0)
	_form_title.text = (Lang.t("Special rule test: %s (with the rule)") if with_rule else Lang.t("Special rule test: %s (without the rule)")) % str(test["rule"]) \
			+ "  -  " + Lang.t(str(test["text"]))


func _on_rule_open(with_rule: bool) -> void:
	if _rule_test.is_empty():
		return
	use_rule_test(_rule_test, with_rule)
	_show_page(_settings)


# ------------------------------------------------------------------ page 2: the two units

## A unit form (scenes/test_side.tscn): fills in its lists and its number and weapon rows.
func _setup_side(panel: PaperPanel, side: int, title: String, color: Color) -> void:
	var f: Dictionary = {}
	_sides[side] = f
	panel.FrameColor = color
	var v: VBoxContainer = panel.get_node("%Body")
	v.add_child(UIUtil.title_bar(title, "", color, 16, ""))
	v.move_child(v.get_child(v.get_child_count() - 1), 0)

	var preset: OptionButton = panel.get_node("%Preset")
	for k in PRESETS.keys():
		preset.add_item(str(k))
	preset.item_selected.connect(_on_preset_chosen.bind(side, preset))
	var card: LineEdit = panel.get_node("%CardId")
	(panel.get_node("%CopyCard") as Button).pressed.connect(_on_copy_card.bind(side, card))
	f["name"] = panel.get_node("%UnitName")
	var kind: OptionButton = panel.get_node("%Kind")
	for k in KIND_NAMES:
		kind.add_item(str(k))
	f["kind"] = kind
	var grid: GridContainer = panel.get_node("%Numbers")       # three "label [number]" pairs per row
	for row in NUMBERS:
		grid.add_child(UIUtil.label(str(row[1]), UIDefs.INK))
		var spin: SpinBox = UIUtil.small_spin(float(row[2]), float(row[3]), float(row[2]), 3)
		grid.add_child(spin)
		f[str(row[0])] = spin
	f["rules"] = panel.get_node("%Rules")

	var wgrid: GridContainer = panel.get_node("%Weapons")       # its header row is in the scene
	var weapons: Array = []
	for i in WEAPON_ROWS:
		var w: Dictionary = {}
		var wn: LineEdit = LineEdit.new()
		wn.custom_minimum_size = Vector2(96, 0)
		wn.placeholder_text = "(no weapon)"
		wgrid.add_child(wn)
		w["name"] = wn
		for spec in [["range", 0, 400], ["min", 0, 100], ["rof_h", 0, 8], ["rof_m", 0, 8], ["at", 0, 30], ["fp", 1, 6]]:
			var sp: SpinBox = UIUtil.small_spin(float(spec[1]), float(spec[2]), float(spec[1]), 3)
			wgrid.add_child(sp)
			w[str(spec[0])] = sp
		var wk: OptionButton = UIUtil.narrow(UIUtil.option(WEAPON_KINDS), 86)
		wgrid.add_child(wk)
		w["kind"] = wk
		var wr: LineEdit = LineEdit.new()
		wr.custom_minimum_size = Vector2(70, 0)
		wr.tooltip_text = "Weapon rules, comma separated"
		wr.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		wr.placeholder_text = "HEAT, Guided, Brutal ..."
		wgrid.add_child(wr)
		w["rules"] = wr
		weapons.append(w)
	f["weapons"] = weapons

	var mv: OptionButton = panel.get_node("%Moved")
	for t in UnitDefs.MOVE_NAMES:
		mv.add_item(str(t))
	f["s_move"] = mv
	f["s_dist"] = panel.get_node("%Distance")
	f["s_bailed"] = panel.get_node("%Bailed")
	f["s_bogged"] = panel.get_node("%Bogged")
	f["s_pinned"] = panel.get_node("%Pinned")
	f["s_foxholes"] = panel.get_node("%Foxholes")
	f["s_building"] = panel.get_node("%Building")
	f["s_shot"] = panel.get_node("%Shot")


# ------------------------------------------------------------------ filling the form

func _on_preset_chosen(index: int, side: int, opt: OptionButton) -> void:
	apply_preset(side, opt.get_item_text(index))


## Puts a preset into the form of a side (0 = A, 1 = B).
func apply_preset(side: int, preset_name: String) -> void:
	if PRESETS.has(preset_name):
		set_config(side, TestUnits.preset(preset_name))


func _on_copy_card(side: int, edit: LineEdit) -> void:
	var u: UnitData = UnitDatabase.get_unit(StringName(edit.text.strip_edges()))
	if u == null:
		_status.text = Lang.t("There is no card with the id '%s' (the id is shown on every card, e.g. TU102).") % edit.text.strip_edges()
		return
	_status.text = ""
	set_config(side, TestUnits.config_from_card(u))


## A real card as a test configuration.
static func config_from_card(u: UnitData) -> Dictionary:
	return TestUnits.config_from_card(u)


## Writes a configuration (see TestUnits) into the form. Its "situation", when it has one, replaces the situation.
func set_config(side: int, cfg: Dictionary) -> void:
	var f: Dictionary = _sides[side]
	(f["name"] as LineEdit).text = str(cfg.get("name", "Test unit"))
	(f["kind"] as OptionButton).select(int(cfg.get("kind", 0)))
	for row in NUMBERS:
		(f[str(row[0])] as SpinBox).value = float(cfg.get(str(row[0]), row[2]))
	(f["rules"] as LineEdit).text = str(cfg.get("rules", ""))
	var ws: Array = cfg.get("weapons", [])
	var rows: Array = f["weapons"]
	for i in rows.size():
		var w: Dictionary = rows[i]
		var src: Array = ws[i] if i < ws.size() else ["", 0, 0, 0, 0, 0, 1, 0, ""]
		(w["name"] as LineEdit).text = str(src[0])
		(w["range"] as SpinBox).value = float(src[1])
		(w["min"] as SpinBox).value = float(src[2])
		(w["rof_h"] as SpinBox).value = float(src[3])
		(w["rof_m"] as SpinBox).value = float(src[4])
		(w["at"] as SpinBox).value = float(src[5])
		(w["fp"] as SpinBox).value = float(src[6])
		(w["kind"] as OptionButton).select(int(src[7]))
		(w["rules"] as LineEdit).text = str(src[8])
	if cfg.has("situation"):
		var s: Dictionary = TestUnits.situation(cfg)
		(f["s_move"] as OptionButton).select(int(s["move"]))
		(f["s_dist"] as SpinBox).value = float(s["dist"])
		(f["s_bailed"] as SpinBox).value = float(s["bailed"])
		(f["s_bogged"] as SpinBox).value = float(s["bogged"])
		(f["s_pinned"] as CheckBox).button_pressed = bool(s["pinned"])
		(f["s_foxholes"] as CheckBox).button_pressed = bool(s["foxholes"])
		(f["s_building"] as CheckBox).button_pressed = bool(s["building"])
		(f["s_shot"] as CheckBox).button_pressed = bool(s["shot"])


## The configuration the form of a side shows, situation included.
func get_config(side: int) -> Dictionary:
	var f: Dictionary = _sides[side]
	var cfg: Dictionary = {"name": (f["name"] as LineEdit).text, "kind": (f["kind"] as OptionButton).selected,
		"rules": (f["rules"] as LineEdit).text}
	for row in NUMBERS:
		cfg[str(row[0])] = int((f[str(row[0])] as SpinBox).value)
	var ws: Array = []
	for item in (f["weapons"] as Array):
		var w: Dictionary = item
		ws.append([(w["name"] as LineEdit).text, int((w["range"] as SpinBox).value), int((w["min"] as SpinBox).value),
				int((w["rof_h"] as SpinBox).value), int((w["rof_m"] as SpinBox).value), int((w["at"] as SpinBox).value),
				int((w["fp"] as SpinBox).value), (w["kind"] as OptionButton).selected, (w["rules"] as LineEdit).text])
	cfg["weapons"] = ws
	cfg["situation"] = {"move": (f["s_move"] as OptionButton).selected, "dist": int((f["s_dist"] as SpinBox).value),
		"bailed": int((f["s_bailed"] as SpinBox).value), "bogged": int((f["s_bogged"] as SpinBox).value),
		"pinned": (f["s_pinned"] as CheckBox).button_pressed, "foxholes": (f["s_foxholes"] as CheckBox).button_pressed,
		"building": (f["s_building"] as CheckBox).button_pressed, "shot": (f["s_shot"] as CheckBox).button_pressed}
	return cfg


## Builds the UnitData the form of a side describes.
func make_unit(side: int) -> UnitData:
	return TestUnits.unit_from_config(get_config(side), side)


# ------------------------------------------------------------------ page 3: the test itself

func _on_start() -> void:
	start_test(_step_opt.selected, _player_opt.selected)


## Builds the two units, opens the round manager at `step` (index into STEPS) with player `active` (0 = A) playing,
## and puts both units in the situation chosen on the form.
func start_test(step: int, active: int) -> BattleState:
	_status.text = ""
	var units: Array = []
	var cfgs: Array = []
	for side in 2:
		cfgs.append(get_config(side))
		var data: UnitData = TestUnits.unit_from_config(cfgs[side], side)
		ModelWeapons.clear_override(data)
		units.append(UnitInstance.create(data, data.options[0], side))
	state = BattleState.new()
	state.setup_units(["A: " + units[0].data.display_name, "B: " + units[1].data.display_name], [0, 1], [[units[0]], [units[1]]], ["#1f4f9a", "#a82a1a"])
	state.log_line(Lang.t("[color=#1b5fa8][b]Test range.[/b] Start: %s, %s plays. Every roll and every special rule that is applied is written here.[/color]") % [
			Lang.t(STEPS[step]), "A" if active == 0 else "B"])
	if _form_title.text != "":
		state.log_line("[color=#1b5fa8]%s[/color]" % TYRules.esc(_form_title.text))
	if step > 0:
		state.next_phase()                           # round 0 -> round 1, A's Starting Step
		if active == 1:
			for i in 5:
				state.next_phase()                   # A's turn passes: B's Starting Step
		for i in step - 1:
			state.next_phase()
	for side in 2:
		TestUnits.apply_situation(units[side], cfgs[side])
	state.touch()
	UIUtil.clear_children(_battle_holder)
	var screen: BattleScreen = BattleScreen.make()
	screen.back_text = "Test settings"
	_battle_holder.add_child(screen)
	screen.start(state)
	screen.back_requested.connect(_show_settings)
	_show_page(_battle_holder)
	return state


func _show_settings() -> void:
	_show_page(_settings)
