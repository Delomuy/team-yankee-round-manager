class_name TestLab
extends VBoxContainer
## The Test range: two test units (A = yours, B = the enemy) whose every number can be changed, to try out every
## situation of the rules without building armies. It has three pages:
##   1. Choose a test: a combat scenario (tanks against tanks, ground to air, air to air, artillery, assaults ...)
##      with its units, sizes, situation and starting step chosen first, or a special rule (RuleTests) - every rule
##      the program applies has a ready-made test that can be rolled many times with and without the rule.
##   2. The two units in full (any number, weapon or special rule can still be changed) and "Start the test".
##   3. The normal round manager on the two units, with its explanations and the event log.

const KIND_NAMES := TestUnits.KIND_NAMES
const STEPS := TestUnits.STEP_NAMES
const WEAPON_ROWS := TestUnits.WEAPON_ROWS
const WEAPON_KINDS := ["Direct fire", "Artillery bombardment", "Salvo bombardment"]
const NUMBERS := TestUnits.NUMBERS
const PRESETS := TestUnits.PRESETS
const CARD_CHOICE := "Real card (type its id)"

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


func _init() -> void:
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_theme_constant_override("separation", 6)
	_home = _build_home()
	add_child(_home)
	_settings = _build_settings()
	_settings.visible = false
	add_child(_settings)
	_battle_holder = UIUtil.vbox(4)
	_battle_holder.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_battle_holder.visible = false
	add_child(_battle_holder)
	apply_preset(0, "Main battle tank")
	apply_preset(1, "Infantry platoon")
	_scen_list.select(0)
	_on_scenario_selected(0)
	_fill_rule_list()


func _show_page(page: Control) -> void:
	for p: Control in [_home, _settings, _battle_holder]:
		p.visible = p == page


# ------------------------------------------------------------------ page 1: choose a test

func _build_home() -> Control:
	var v: VBoxContainer = UIUtil.vbox(6)
	v.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var top: HBoxContainer = UIUtil.hbox(10)
	top.add_child(UIUtil.heading("Test range: choose what to test"))
	var spacer: Control = Control.new()
	spacer.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	top.add_child(spacer)
	top.add_child(UIUtil.button("Free test: fill in both units yourself >", _on_free_test))
	v.add_child(top)
	var tabs: TabContainer = TabContainer.new()
	tabs.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var scen: Control = _build_scenarios()
	scen.name = "Combat scenarios"
	tabs.add_child(scen)
	var rules: Control = _build_rules_page()
	rules.name = "Special rules"
	tabs.add_child(rules)
	v.add_child(tabs)
	return v


func _build_scenarios() -> Control:
	var h: HBoxContainer = UIUtil.hbox(10)
	h.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_scen_list = ItemList.new()
	_scen_list.custom_minimum_size = Vector2(330, 0)
	_scen_list.size_flags_vertical = Control.SIZE_EXPAND_FILL
	for s: Dictionary in TestUnits.SCENARIOS:
		_scen_list.add_item(str(s["name"]))
	_scen_list.item_selected.connect(_on_scenario_selected)
	h.add_child(_scen_list)
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_scen_box = UIUtil.vbox(8)
	_scen_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(_scen_box)
	h.add_child(scroll)
	return h


func _on_scenario_selected(index: int) -> void:
	var s: Dictionary = TestUnits.SCENARIOS[index]
	UIUtil.clear_children(_scen_box)
	_scen = {"scenario": s}
	_scen_box.add_child(UIUtil.heading(Lang.t(str(s["name"]))))
	_scen_box.add_child(UIUtil.note(str(s["text"])))
	_scen_box.add_child(UIUtil.note("Choose the units and how they start. 'Show the units' opens both units in full, where every number, "
			+ "weapon and special rule can still be changed; 'Start the test' goes straight to the round manager."))
	for side in 2:
		_scen_box.add_child(_scenario_side(side, s))
	var bar: HBoxContainer = UIUtil.hbox(8)
	bar.add_child(UIUtil.label("Start at:"))
	var step: OptionButton = UIUtil.option(STEPS)
	step.select(int(s.get("step", 3)))
	bar.add_child(step)
	_scen["step"] = step
	bar.add_child(UIUtil.label("Who plays:"))
	var player: OptionButton = UIUtil.option(["Unit A plays, B is the enemy", "Unit B plays, A is the enemy"])
	bar.add_child(player)
	_scen["player"] = player
	_scen_box.add_child(bar)
	var go: HBoxContainer = UIUtil.hbox(8)
	go.add_child(UIUtil.button("Show the units >", _on_scenario_units))
	var start: Button = UIUtil.button("Start the test", _on_scenario_start)
	start.custom_minimum_size = Vector2(180, 40)
	go.add_child(start)
	_scen_status = UIUtil.bold_label("", 13, UIUtil.BAD, HORIZONTAL_ALIGNMENT_LEFT)
	go.add_child(_scen_status)
	_scen_box.add_child(go)


func _scenario_side(side: int, s: Dictionary) -> Control:
	var key: String = "a" if side == 0 else "b"
	var f: Dictionary = {}
	_scen[key] = f
	var v: VBoxContainer = UIUtil.vbox(6)
	var color: Color = Color.html("#1f4f9a") if side == 0 else Color.html("#a82a1a")
	v.add_child(UIUtil.title_bar("UNIT A  (yours)" if side == 0 else "UNIT B  (the enemy)", "", color, 16))
	var row: HBoxContainer = UIUtil.hbox(6)
	row.add_child(UIUtil.label("Unit:"))
	var choices: Array = (s.get(key + "_choices", [s[key]]) as Array).duplicate()
	choices.append(CARD_CHOICE)
	var opt: OptionButton = UIUtil.narrow(UIUtil.option(choices), 280)
	opt.select(maxi(choices.find(s[key]), 0))
	row.add_child(opt)
	f["unit"] = opt
	var card: LineEdit = LineEdit.new()
	card.placeholder_text = "card id, e.g. TU102"
	card.custom_minimum_size = Vector2(150, 0)
	card.visible = false
	row.add_child(card)
	f["card"] = card
	row.add_child(UIUtil.label("Models:"))
	var models: SpinBox = UIUtil.small_spin(1, 12, float(TestUnits.preset(str(s[key])).get("models", 1)))
	row.add_child(models)
	f["models"] = models
	opt.item_selected.connect(func(i: int) -> void:
		card.visible = opt.get_item_text(i) == CARD_CHOICE
		if PRESETS.has(opt.get_item_text(i)):
			models.value = float(TestUnits.preset(opt.get_item_text(i)).get("models", 1)))
	v.add_child(row)
	var sit: Dictionary = TestUnits.SITUATION.duplicate()
	sit.merge(s.get(key + "_sit", {}) as Dictionary, true)
	var row2: HFlowContainer = HFlowContainer.new()
	row2.add_theme_constant_override("h_separation", 12)
	row2.add_child(UIUtil.label("It moved:"))
	var mv: OptionButton = UIUtil.option(UnitInstance.MOVE_NAMES)
	mv.select(int(sit["move"]))
	row2.add_child(mv)
	f["move"] = mv
	row2.add_child(UIUtil.label("Distance cm:"))
	var dist: SpinBox = UIUtil.small_spin(0, 200, float(sit["dist"]))
	row2.add_child(dist)
	f["dist"] = dist
	for spec in [["pinned", "Pinned Down"], ["foxholes", "In Foxholes"], ["building", "In a building"]]:
		var cb: CheckBox = UIUtil.check(str(spec[1]), bool(sit[str(spec[0])]))
		row2.add_child(cb)
		f[str(spec[0])] = cb
	v.add_child(row2)
	return UIUtil.paper_frame(v, color, 10, 8, 6, 2)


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

func _build_rules_page() -> Control:
	var h: HBoxContainer = UIUtil.hbox(10)
	h.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var left: VBoxContainer = UIUtil.vbox(4)
	left.custom_minimum_size = Vector2(330, 0)
	_rule_filter = LineEdit.new()
	_rule_filter.placeholder_text = "Find a rule..."
	_rule_filter.text_changed.connect(func(_t: String) -> void: _fill_rule_list())
	left.add_child(_rule_filter)
	_rule_only_tested = UIUtil.check("Only rules the program applies", false)
	_rule_only_tested.toggled.connect(func(_on: bool) -> void: _fill_rule_list())
	left.add_child(_rule_only_tested)
	_rule_list = ItemList.new()
	_rule_list.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_rule_list.item_selected.connect(_on_rule_selected)
	left.add_child(_rule_list)
	left.add_child(UIUtil.note("Rules in grey only have a description: the program does not apply them yet."))
	h.add_child(left)

	var right: VBoxContainer = UIUtil.vbox(8)
	right.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	right.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_rule_desc = UIUtil.rich(160)
	_rule_desc.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_rule_desc.size_flags_stretch_ratio = 1.0
	RulePopup.connect_label(_rule_desc)
	right.add_child(_rule_desc)
	right.add_child(UIUtil.bold_label("The test", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	_rule_test_text = UIUtil.note("Pick a rule on the left.")
	right.add_child(_rule_test_text)
	var bar: HFlowContainer = HFlowContainer.new()
	bar.add_theme_constant_override("h_separation", 8)
	var cmp: Button = UIUtil.button(Lang.t("Roll it %d times with and without the rule") % RuleTests.TRIALS, _on_rule_compare)
	bar.add_child(cmp)
	var with_btn: Button = UIUtil.button("Open the test with the rule >", _on_rule_open.bind(true))
	bar.add_child(with_btn)
	var without_btn: Button = UIUtil.button("Open the test without the rule >", _on_rule_open.bind(false))
	bar.add_child(without_btn)
	_rule_buttons = [cmp, with_btn, without_btn]
	for b: Button in _rule_buttons:
		b.disabled = true
	right.add_child(bar)
	_rule_result = UIUtil.rich(180)
	_rule_result.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_rule_result.size_flags_stretch_ratio = 1.0
	right.add_child(_rule_result)
	h.add_child(right)
	return h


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
	_rule_desc.text = RulesDB.describe_bbcode(rule_name)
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
	var res: Dictionary = await RuleTests.compare(_rule_test)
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

func _build_settings() -> Control:
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	var v: VBoxContainer = UIUtil.vbox(8)
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var top: HBoxContainer = UIUtil.hbox(10)
	top.add_child(UIUtil.button("< Back to the tests", func() -> void: _show_page(_home)))
	top.add_child(UIUtil.heading("Test range: the two test units"))
	v.add_child(top)
	_form_title = UIUtil.bold_label("", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	_form_title.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(_form_title)
	var how: Label = UIUtil.note("Change anything you like: pick a preset or copy a real card, then change any number, weapon or special rule "
			+ "(special rules are typed as on the cards, separated by commas, e.g. 'Thermal Imaging, Passengers 2'), and the situation each "
			+ "unit is in. Press 'Start the test': the normal round manager opens on the two units; every panel explains its numbers before "
			+ "you roll, and the event log shows each roll and each special rule that was applied. 'Test settings' brings you back here.")
	how.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(how)

	var bar: HBoxContainer = UIUtil.hbox(8)
	bar.add_child(UIUtil.label("Start at:"))
	_step_opt = UIUtil.option(STEPS)
	_step_opt.select(3)
	bar.add_child(_step_opt)
	bar.add_child(UIUtil.label("Who plays:"))
	_player_opt = UIUtil.option(["Unit A plays, B is the enemy", "Unit B plays, A is the enemy"])
	bar.add_child(_player_opt)
	var go: Button = UIUtil.button("Start the test", _on_start)
	go.custom_minimum_size = Vector2(180, 40)
	bar.add_child(go)
	_status = UIUtil.bold_label("", 13, UIUtil.BAD, HORIZONTAL_ALIGNMENT_LEFT)
	bar.add_child(_status)
	v.add_child(bar)

	var cols: HBoxContainer = UIUtil.hbox(10)
	cols.add_child(_build_side(0, "UNIT A  (yours)", Color.html("#1f4f9a")))
	cols.add_child(_build_side(1, "UNIT B  (the enemy)", Color.html("#a82a1a")))
	v.add_child(cols)
	scroll.add_child(v)
	return scroll


func _build_side(side: int, title: String, color: Color) -> Control:
	var f: Dictionary = {}
	_sides[side] = f
	var v: VBoxContainer = UIUtil.vbox(6)
	v.add_child(UIUtil.title_bar(title, "", color, 16))

	var top: HBoxContainer = UIUtil.hbox(6)
	top.add_child(UIUtil.label("Preset:"))
	var preset: OptionButton = UIUtil.narrow(UIUtil.option(PRESETS.keys()), 190)
	preset.item_selected.connect(_on_preset_chosen.bind(side, preset))
	top.add_child(preset)
	top.add_child(UIUtil.label("or card id:"))
	var card: LineEdit = LineEdit.new()
	card.placeholder_text = "e.g. TU102"
	card.custom_minimum_size = Vector2(100, 0)
	top.add_child(card)
	top.add_child(UIUtil.button("Copy card", _on_copy_card.bind(side, card)))
	v.add_child(top)

	var head: HBoxContainer = UIUtil.hbox(6)
	head.add_child(UIUtil.label("Name"))
	var name_edit: LineEdit = LineEdit.new()
	name_edit.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(name_edit)
	f["name"] = name_edit
	head.add_child(UIUtil.label("Type"))
	var kind: OptionButton = UIUtil.narrow(UIUtil.option(KIND_NAMES), 170)
	head.add_child(kind)
	f["kind"] = kind
	v.add_child(head)
	var grid: GridContainer = GridContainer.new()          # three "label [number]" pairs per row
	grid.columns = 6
	grid.add_theme_constant_override("h_separation", 6)
	grid.add_theme_constant_override("v_separation", 4)
	for row in NUMBERS:
		grid.add_child(UIUtil.label(str(row[1])))
		var spin: SpinBox = UIUtil.small_spin(float(row[2]), float(row[3]), float(row[2]))
		grid.add_child(spin)
		f[str(row[0])] = spin
	v.add_child(grid)
	v.add_child(UIUtil.note("Front / Side / Top = armour. Save, Assault, Counterattack 0 = none; Cross 0 = no check. "
			+ "Tactical, Terrain, Cross-country and Road are the move and dash distances in cm."))

	v.add_child(UIUtil.label("Special rules of the unit (comma separated):"))
	var rules: LineEdit = LineEdit.new()
	rules.placeholder_text = "Thermal Imaging, Passengers 2, Scout, Observer, ERA ..."
	v.add_child(rules)
	f["rules"] = rules

	v.add_child(UIUtil.bold_label("Weapons  (ROF 0 = cannot fire in that state; minimum range for missiles)", 12, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	var wgrid: GridContainer = GridContainer.new()
	wgrid.columns = 9
	wgrid.add_theme_constant_override("h_separation", 3)
	wgrid.add_theme_constant_override("v_separation", 4)
	for h in ["Name", "Range", "Min", "ROF H", "ROF M", "AT", "FP", "Fire", "Weapon rules"]:
		var hl: Label = UIUtil.label(str(h), Color(0.30, 0.22, 0.12))
		hl.add_theme_font_size_override("font_size", 13)
		wgrid.add_child(hl)
	var weapons: Array = []
	for i in WEAPON_ROWS:
		var w: Dictionary = {}
		var wn: LineEdit = LineEdit.new()
		wn.custom_minimum_size = Vector2(96, 0)
		wn.placeholder_text = "(no weapon)"
		wgrid.add_child(wn)
		w["name"] = wn
		for spec in [["range", 0, 400], ["min", 0, 100], ["rof_h", 0, 8], ["rof_m", 0, 8], ["at", 0, 30], ["fp", 1, 6]]:
			var sp: SpinBox = UIUtil.small_spin(float(spec[1]), float(spec[2]), float(spec[1]))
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
	v.add_child(wgrid)

	v.add_child(UIUtil.bold_label("Situation when the test starts", 12, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	var sit: GridContainer = GridContainer.new()
	sit.columns = 4
	sit.add_theme_constant_override("h_separation", 10)
	sit.add_theme_constant_override("v_separation", 4)
	sit.add_child(UIUtil.label("It moved:"))
	var mv: OptionButton = UIUtil.option(UnitInstance.MOVE_NAMES)
	sit.add_child(mv)
	f["s_move"] = mv
	sit.add_child(UIUtil.label("Distance cm:"))
	var dist: SpinBox = UIUtil.spin(0, 200, 0)
	sit.add_child(dist)
	f["s_dist"] = dist
	sit.add_child(UIUtil.label("Bailed Out models:"))
	var bailed: SpinBox = UIUtil.spin(0, 12, 0)
	sit.add_child(bailed)
	f["s_bailed"] = bailed
	sit.add_child(UIUtil.label("Bogged Down models:"))
	var bogged: SpinBox = UIUtil.spin(0, 12, 0)
	sit.add_child(bogged)
	f["s_bogged"] = bogged
	v.add_child(sit)
	var checks: HFlowContainer = HFlowContainer.new()
	checks.add_theme_constant_override("h_separation", 12)
	for spec in [["s_pinned", "Pinned Down"], ["s_foxholes", "In Foxholes"], ["s_building", "In a building"], ["s_shot", "Already shot (not Gone to Ground)"]]:
		var cb: CheckBox = UIUtil.check(str(spec[1]))
		checks.add_child(cb)
		f[str(spec[0])] = cb
	v.add_child(checks)

	var frame: PanelContainer = UIUtil.paper_frame(v, color, 10, 8, 6, 2)
	frame.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	frame.size_flags_stretch_ratio = 1.0                    # A and B share the width equally
	return frame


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
		units.append(UnitInstance.new(data, data.options[0], side))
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
	var screen: BattleScreen = BattleScreen.new()
	screen.back_text = "Test settings"
	_battle_holder.add_child(screen)
	screen.start(state)
	screen.back_requested.connect(_show_settings)
	_show_page(_battle_holder)
	return state


func _show_settings() -> void:
	_show_page(_settings)
