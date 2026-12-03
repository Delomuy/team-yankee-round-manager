extends Node
## Open scenes/smoke_test.tscn and press F6 ("Run Current Scene").
## It builds every unit, plays a few random rounds of battle through the rules engine and builds every
## screen. Read the Output panel: "0 problems" means everything ran; any red error shows the faulty line.

var _checks: int = 0
var _problems: int = 0
var _thumbs_got: Array = []                 # thumbnails handed to _got_thumbnail (CardImages test)


## The rolling functions are coroutines (dice can be typed in by the user), so every test that rolls is awaited.
## The test always rolls by itself: "Type in every dice result myself" is switched off for this run (not saved).
func _ready() -> void:
	var keep_manual: bool = AppSettings.manual_dice()
	AppSettings.set_manual_dice(false, false)
	var keep_formations: bool = AppSettings.use_formations()
	AppSettings.set_use_formations(false, false)       # the tests make armies without formations
	seed(20260101)
	print("=== Team Yankee smoke test ===")
	# a frame between the tests lets Godot run the deferred calls and free the screens; doing everything in one frame
	# overflowed the message queue and crashed Godot after the test had finished
	_test_all_units()
	await get_tree().process_frame
	_test_card_images()
	_test_model_icons()
	_test_data_transfer()
	_test_card_print()
	_test_rules()
	_test_army_screens()
	await get_tree().process_frame
	await _test_rulebook()
	await get_tree().process_frame
	seed(20260101)          # again: things running in the frames above use random numbers; keep the battle repeatable
	var state: BattleState = await _test_battle()
	await get_tree().process_frame
	_test_screens(state)
	await get_tree().process_frame
	await get_tree().process_frame
	_test_menu()
	await get_tree().process_frame
	_test_formations()
	await get_tree().process_frame
	_test_formation_editor()
	await get_tree().process_frame
	_test_unit_editor()
	await get_tree().process_frame
	_test_upgrade_costs()
	_test_saved_armies()
	await get_tree().process_frame
	_test_card_import()
	await get_tree().process_frame
	_test_formations_section()
	await get_tree().process_frame
	_test_formation_folding()
	await get_tree().process_frame
	_test_compulsory_preselect()
	await get_tree().process_frame
	_test_tokens()
	await get_tree().process_frame
	_test_dice_input()
	await get_tree().process_frame
	_test_activations()
	await get_tree().process_frame
	await _test_battle_stats()
	await get_tree().process_frame
	_test_armour_variants()
	await get_tree().process_frame
	AppSettings.set_use_formations(keep_formations, false)
	AppSettings.set_manual_dice(keep_manual, false)
	print("=== finished: %d checks, %d problem(s) ===" % [_checks, _problems])


## Two armour types on one card (ArmoredUnitData.armour_variants): "Replace ... with ..." texts are read, bought
## replacements rename models and give them the variant's armour (rules engine, odds, explanation text), the field
## survives unit_to_dict / build_unit, the card window, tile and printed card draw it, and an army with the IPM1
## upgrade spawns IPM1 models. Uses a copy of TU102a, so it does not depend on the numbers in the unit files.
func _test_armour_variants() -> void:
	var r1: Dictionary = UnitInstance.replacement("Replace any or all M1 Abrams with IPM1 Abrams for +1 point per tank.")
	_check(str(r1.get("from", "")) == "M1 Abrams" and str(r1.get("to", "")) == "IPM1 Abrams" and not bool(r1.get("all", true)),
			"armour variants: 'Replace any or all M1 Abrams with IPM1 Abrams' read (got %s)" % str(r1))
	var r2: Dictionary = UnitInstance.replacement("Replace all M2 Bradley with M2A2 Bradley [TU205] for +1 point.")
	_check(str(r2.get("to", "")) == "M2A2 Bradley" and bool(r2.get("all", false)),
			"armour variants: 'Replace all M2 Bradley with M2A2 Bradley [TU205]' read (got %s)" % str(r2))
	var r3: Dictionary = UnitInstance.replacement("Replace any or all Chieftain tanks with Chieftain Stillbrew (TB102a) for +1 point each")
	_check(str(r3.get("from", "")) == "Chieftain" and str(r3.get("to", "")) == "Chieftain Stillbrew",
			"armour variants: Chieftain Stillbrew replacement read (got %s)" % str(r3))
	_check(UnitInstance.replacement("Fit up to three T-72 tanks with Mine Clearing Devices for +1 point.").is_empty(),
			"armour variants: a 'Fit ... with' upgrade is not a replacement")
	var base: UnitData = UnitDatabase.get_unit(&"TU102a")
	if base == null:
		print("  [armour variants] not tested: TU102a missing")
		return
	var d: Dictionary = UnitDatabase.unit_to_dict(base).duplicate(true)
	d["id"] = "TU102a_smoke"
	d["armour_variants"] = [{"name": "IPM1 Abrams", "front": 19.0, "side": 9.0, "top": 2.0, "rules": ["ERA"]}]
	var card: UnitData = UnitDatabase.build_unit(d)
	_check(card is ArmoredUnitData and (card as ArmoredUnitData).armour_of("ipm1  abrams", "front") == 19
			and (card as ArmoredUnitData).armour_of("M1 Abrams", "front") == int(card.get("armour_front")),
			"armour variants: the card reads the variant's armour by model name")
	var back: Dictionary = UnitDatabase.unit_to_dict(card)
	_check(back.get("armour_variants", []) == [{"name": "IPM1 Abrams", "front": 19, "side": 9, "top": 2, "rules": ["ERA"]}],
			"armour variants: unit_to_dict writes the variants back (got %s)" % str(back.get("armour_variants")))
	_check(not UnitDatabase.unit_to_dict(base).has("armour_variants") or not (base as ArmoredUnitData).armour_variants.is_empty(),
			"armour variants: cards without variants write no field")
	var opt: UnitOption = null
	for o: UnitOption in card.options:
		if o.models >= 3:
			opt = o
			break
	if opt == null:
		print("  [armour variants] not tested: TU102a has no size of 3+")
		return
	var u: UnitInstance = UnitInstance.create(card, opt, 1)
	u.set_code("TA")
	var text: String = ""
	for up: Dictionary in card.upgrades:
		if str(up.get("text", "")).contains("IPM1"):
			text = str(up["text"])
	var changed: int = u.apply_replacements([{"text": text, "qty": 2}])
	var m0: TeamState = u.teams[0]
	var last: TeamState = u.teams[u.teams.size() - 1]
	_check(changed == 2 and m0.variant == "IPM1 Abrams" and last.variant == "" and m0.team_name == "TA1 IPM1 Abrams",
			"armour variants: buying 2 IPM1 makes 2 models IPM1 Abrams (changed %d, %s / %s)" % [changed, m0.team_name, last.team_name])
	_check(u.armour("front", m0) == 19 and u.armour("side", m0) == 9 and u.armour("front", last) == int(card.get("armour_front")),
			"armour variants: each model uses its own armour")
	var heat: WeaponData = WeaponData.new()
	heat.weapon_name = "Test HEAT"
	heat.anti_tank = 20
	heat.firepower = 3
	heat.rules = PackedStringArray(["HEAT"])
	_check(u.armour_rules(m0).has("ERA") and not u.armour_rules(last).has("ERA")
			and TYRules.armour_value(u, "side", heat, m0) == 16,
			"armour variants: the variant's extra rule (ERA) counts for its model only")
	var gun: WeaponData = WeaponData.new()
	gun.weapon_name = "Test gun"
	gun.anti_tank = 20
	gun.firepower = 2
	var e_new: Dictionary = Odds.hit_effect(gun, u, u, m0, {"facing": "front", "range_cm": 20})
	var e_old: Dictionary = Odds.hit_effect(gun, u, u, last, {"facing": "front", "range_cm": 20})
	_check(float(e_new["destroy"]) < float(e_old["destroy"]), "armour variants: the odds use each model's armour")
	var mix: String = TYRules.armour_mix_text(u, [m0, last], "front", gun)
	_check(mix.contains("TA1 IPM1 Abrams") and mix.contains("19"), "armour variants: the shooting text names both armours (%s)" % mix)
	_check(TYRules.armour_mix_text(u, [m0], "front", gun) == "", "armour variants: no mixed text for one armour")
	var rows: Array = ArmoredUnitData.armour_rows(card)
	_check(rows.size() == 2 and str(rows[0]["name"]) == "M1 Abrams" and int(rows[1]["front"]) == 19,
			"armour variants: the card shows two armour rows (%s)" % str(rows))
	var cols: Array = ArmoredUnitData.armour_columns(card)
	_check(cols.size() == 3 and (cols[0] as PackedStringArray) == PackedStringArray(["M1 %d" % int(card.get("armour_front")), "IPM1 19"])
			and (cols[1] as PackedStringArray)[1] == "9", "armour variants: force-builder table cells 'M1 18' / 'IPM1 19' (%s)" % str(cols))
	_check(ArmoredUnitData.short_names(["M60 Patton", "M60 Patton (ERA)"]) == ["M60", "M60 (ERA)"]
			and ArmoredUnitData.short_names(["Challenger 2", "Challenger 2 (CAM)"]) == ["Challenger 2", "Challenger 2 (CAM)"]
			and ArmoredUnitData.short_names(["M3 Bradley", "M3A2 Bradley"]) == ["M3", "M3A2"],
			"armour variants: short names like the force builder")
	var sheet: UnitSheet = UnitSheet.make().setup(card, false, false, 0)
	add_child(sheet)
	sheet.queue_free()
	var tile: CardTile = CardTile.new()
	add_child(tile)
	tile.setup(card, Vector2(220, 300))
	tile.queue_free()
	var face: CardFace = CardFace.new().setup(card, false)
	add_child(face)
	face.queue_free()
	var view: String = CardView.build_bbcode(card, false)
	_check(view.contains("IPM1 Abrams") and view.contains("ERA"), "armour variants: the card text lists both armour types")
	var ed: UnitEditor = UnitEditor.make().setup(card, CardDefs.EditorMode.EDIT, "")
	add_child(ed)
	ed.finish()
	_check(ed.card().get("armour_variants", []) == back.get("armour_variants"), "armour variants: the card editor keeps them")
	(ed.card()["armour_variants"] as Array).append({"name": "", "front": 1, "side": 1, "top": 1})
	_check(ed.problem() != "", "armour variants: the card editor refuses an armour type without a model name")
	ed.queue_free()
	# an army that bought the upgrade spawns IPM1 models (the real card: no variant numbers needed)
	var idx: int = -1
	for i in base.upgrades.size():
		if str((base.upgrades[i] as Dictionary).get("text", "")).contains("IPM1"):
			idx = i
	var army: Army = Army.new()
	var e: ArmyEntry = ArmyEntry.new()
	e.unit_id = &"TU102a"
	e.option_index = base.options.size() - 1
	e.upgrades = {idx: 1}
	army.entries.append(e)
	ArmyManager.armies[99] = army
	var spawned: Array = ArmyManager.spawn_units(99)
	ArmyManager.armies.erase(99)
	ArmyManager._instances.erase(99)
	var ipm1: int = 0
	for su: UnitInstance in spawned:
		for t: TeamState in su.teams:
			if t.shown_kind() == "IPM1 Abrams":
				ipm1 += 1
	_check(idx >= 0 and ipm1 == 1, "armour variants: an army with 1 IPM1 bought spawns 1 IPM1 Abrams (got %d)" % ipm1)
	# real cards (numbers from forces.team-yankee.com, 2026-11-25): M3A2 in a size row, M2A2 transports by upgrade
	var m3: UnitData = UnitDatabase.get_unit(&"TU171")
	if m3 != null:
		for o: UnitOption in m3.options:
			var su: UnitInstance = UnitInstance.create(m3, o, 1)
			if su.teams[0].kind == "M3A2 Bradley":
				_check(su.armour("front", su.teams[0]) == 5 and su.armour_rules(su.teams[0]).has("Appliqué Armour")
						and not su.armour_rules(null).has("Appliqué Armour"),
						"armour variants: TU171 M3A2 Bradley is 5/4/1 with Appliqué, the M3 has none")
	var m2: UnitData = UnitDatabase.get_unit(&"TU204")
	if m2 != null:
		var up: int = -1
		for i in m2.upgrades.size():
			if str((m2.upgrades[i] as Dictionary).get("text", "")).contains("M2A2"):
				up = i
		var a2: Army = Army.new()
		var e2: ArmyEntry = ArmyEntry.new()
		e2.unit_id = &"TU204"
		e2.option_index = 0
		e2.upgrades = {up: 1}
		a2.entries.append(e2)
		ArmyManager.armies[99] = a2
		var sp2: Array = ArmyManager.spawn_units(99)
		ArmyManager.armies.erase(99)
		ArmyManager._instances.erase(99)
		var fronts: Array = []
		for su: UnitInstance in sp2:
			if su.transport_of != null:
				for t: TeamState in su.teams:
					fronts.append("%s %d" % [t.shown_kind(), su.armour("front", t)])
		_check(up >= 0 and not fronts.is_empty() and fronts.all(func(s: String) -> bool: return s == "M2A2 Bradley 5"),
				"armour variants: TU204 with the M2A2 upgrade gets M2A2 transports at front 5 (%s)" % str(fronts))
	var cam: UnitData = UnitDatabase.get_unit(&"TB302")
	if cam is ArmoredUnitData:
		_check((cam as ArmoredUnitData).armour_of("Challenger 2 (CAM)", "front") == 23,
				"armour variants: TB302 Challenger 2 (CAM) has front armour 23")


## Battle statistics: a tank platoon shoots a rifle platoon until it is gone; every kill is credited to the tanks, the
## battle ends by itself (one side left) and shows the end page, the record is saved in user://smoke_battle_stats,
## listed, summed up, ended again as a draw (same file), and the statistics window lists it.
func _test_battle_stats() -> void:
	BattleStats.set_dir_override("user://smoke_battle_stats")
	for old: Dictionary in BattleStats.list():
		BattleStats.delete(str(old["_path"]))
	var a_data: UnitData = TestUnits.unit_from_config(TestUnits.preset("Main battle tank"), 0)
	var b_data: UnitData = TestUnits.unit_from_config(TestUnits.preset("Infantry platoon"), 1)
	var a: UnitInstance = UnitInstance.create(a_data, a_data.options[0], 0)
	var b: UnitInstance = UnitInstance.create(b_data, b_data.options[0], 1)
	var st: BattleState = BattleState.new()
	st.setup_units(["Anna", "Ben"], [0, 1], [[a], [b]])
	st.stats = BattleStats.new()
	st.stats.begin(st)
	var screen: BattleScreen = BattleScreen.make()
	add_child(screen)
	screen.start(st)
	st.next_phase()
	_check(BattleStats.teams_alive(st).size() == 2 and not st.over, "battle stats: both sides alive at the start")
	var mg: int = 1
	var guard: int = 0
	while not b.is_destroyed() and guard < 80:
		guard += 1
		a.fired_weapons.clear()
		a.shot_this_turn = false
		for m: TeamState in a.teams:
			m.fired.clear()
		await Combat.fire_weapon(st, a, mg, a.teams.size(), b, 0, {"range_cm": 10, "facing": "front", "target_stationary": true})
	_check(b.is_destroyed(), "battle stats: the rifle platoon is shot to pieces (%d volleys)" % guard)
	var rec_a: Dictionary = st.stats.unit_record(a)
	var rec_b: Dictionary = st.stats.unit_record(b)
	_check(int(rec_a["kills"]) == b.teams.size() and int(rec_a["units_destroyed"]) == 1 and int(rec_a["dice"]) > 0
			and int(rec_a["hits"]) <= int(rec_a["dice"]) and int(rec_b["hits_taken"]) >= b.teams.size(),
			"battle stats: every kill and the unit are credited to the shooter (%d kills, %d units, %d dice, %d hits, %d hits taken)"
			% [rec_a["kills"], rec_a["units_destroyed"], rec_a["dice"], rec_a["hits"], rec_b["hits_taken"]])
	await get_tree().process_frame
	_check(st.over and screen.is_end_shown(), "battle stats: the battle ends by itself when one side is left and shows the end page")
	var saved: Array = BattleStats.list()
	_check(saved.size() == 1, "battle stats: the battle is saved (%d file(s))" % saved.size())
	if saved.size() == 1:
		var rec: Dictionary = saved[0]
		var res: Dictionary = rec["result"]
		_check(int(res["winner"]) == 0 and str(res["how"]) == "last", "battle stats: Anna wins as the last side standing")
		var aw: Array = BattleStats.awards(rec)
		_check(not aw.is_empty() and str(aw[0]["kind"]) == "best" and str(aw[0]["label"]) == a.label,
				"battle stats: the tanks are the Best unit (%s)" % (str(aw[0]["label"]) if not aw.is_empty() else "none"))
		var players: Array = rec["players"]
		_check(int(players[1]["units_lost"]) == 1 and int(players[1]["models_lost"]) == b.teams.size() and int(players[0]["kills"]) == b.teams.size(),
				"battle stats: losses and kills per side")
		_check(BattleStats.report_bbcode(rec).contains("Anna") and BattleStats.global_bbcode(saved).contains("Ben"),
				"battle stats: the battle page and the global statistics are written")
	screen.show_battle_page()
	_check(not screen.is_end_shown(), "battle stats: back to the battle")
	screen.finish_battle(-1, "draw")
	saved = BattleStats.list()
	_check(saved.size() == 1 and int((saved[0]["result"] as Dictionary)["winner"]) == -1, "battle stats: ending again replaces the same battle's file")
	var dlg: BattleStatsDialog = BattleStatsDialog.open(self)
	_check(dlg._list.item_count == 1 and dlg._report.get_parsed_text().strip_edges() != "", "battle stats: the statistics window lists the battle")
	dlg.queue_free()
	screen.queue_free()
	for old: Dictionary in BattleStats.list():
		BattleStats.delete(str(old["_path"]))
	BattleStats.set_dir_override("")


## The typed-in dice window (autoload DiceInput, a scene): its buttons answer, also through TYRules.
func _test_dice_input() -> void:
	var dialog: AcceptDialog = DiceInput.get_node("Dialog")
	var keys: Node = DiceInput.get_node("Dialog/Column/Keys")
	var press := func(n: int) -> void: (keys.get_node(str(n)) as Button).pressed.emit()
	var got: Array = []
	var handler := func(values: Array) -> void: got.append(values)
	DiceInput.Answered.connect(handler)
	DiceInput.Ask(3, "Smoke test", 4)
	press.call(6)
	press.call(2)
	_check(DiceInput.IsBusy() and dialog.get_ok_button().disabled and got.is_empty(), "dice: two of three entered is not enough")
	press.call(5)
	dialog.get_ok_button().pressed.emit()
	_check(got == [[6, 2, 5]] and not DiceInput.IsBusy(), "dice: the three results are returned (%s)" % str(got))
	DiceInput.Ask(4, "Smoke test", 0)
	press.call(3)
	(dialog.find_child("Roll", true, false) as Button).pressed.emit()
	_check(got.size() == 2 and (got[1] as Array).size() == 4 and int(got[1][0]) == 3, "dice: Roll for me keeps the typed die and rolls the rest")
	DiceInput.Answered.disconnect(handler)
	AppSettings.set_manual_dice(true, false)
	var rolled: Array = []
	var roll := func() -> void: rolled.append(await TYRules.d6("Smoke test", 4))
	roll.call()
	_check(rolled.is_empty() and dialog.visible, "dice: a rule waits for the typed die")
	press.call(4)
	_check(rolled == [4] and not dialog.visible, "dice: one die is taken as soon as it is pressed (%s)" % str(rolled))
	AppSettings.set_manual_dice(false, false)


## 3D-printable tokens: every token in both print directions gives two closed meshes that together fill the token,
## the outlines are all inside the token, and the files (3MF + STL + how-to) are written to user://smoke_tokens.
func _test_tokens() -> void:
	_check(TokenDesigns.font_name() != "", "tokens: the letters' font is found (%s)" % TokenDesigns.font_name())
	var tri: PackedInt32Array = Earcut.triangulate(PackedVector2Array([Vector2(0, 0), Vector2(10, 0), Vector2(10, 10), Vector2(0, 10)]),
			[PackedVector2Array([Vector2(3, 3), Vector2(6, 3), Vector2(6, 6), Vector2(3, 6)])])
	_check(tri.size() == 24, "tokens: a square with a square hole makes 8 triangles (%d)" % (tri.size() / 3))
	for id: String in TokenDesigns.ids():
		var d: Dictionary = TokenDesigns.design(id, 1.0, {})
		var flat: Dictionary = TokenMesh.flat(d)
		_check((d["marks"] as Array).size() >= 3 and int(flat["dropped"]) == 0,
				"tokens: %s has its texts and pictures inside the token" % id)
		var full: float = absf(TokenDesigns.area(d["outline"]))
		for down: bool in [false, true]:
			var m: Dictionary = TokenMesh.build(d, 0.6, 0.4, down)
			var cb: Dictionary = TokenMesh.check(m["background"])
			var cm: Dictionary = TokenMesh.check(m["marks"])
			_check(int(cb["open_edges"]) == 0 and int(cm["open_edges"]) == 0 and float(cm["volume"]) > 0.0
					and absf(float(cb["volume"]) + float(cm["volume"]) - full * 0.6) < 0.01,
					"tokens: %s%s gives two closed meshes that fill it (open %d / %d, %.2f + %.2f of %.2f mm3)"
					% [id, " (face down)" if down else "", cb["open_edges"], cm["open_edges"], cb["volume"], cm["volume"], full * 0.6])
	# Leader with an emblem: a made-up roundel (blue ring, white ring, red middle) on a transparent picture
	var roundel: Image = Image.create(120, 120, false, Image.FORMAT_RGBA8)
	for y in 120:
		for x in 120:
			var r: float = Vector2(x - 59.5, y - 59.5).length()
			roundel.set_pixel(x, y, Color(0.05, 0.15, 0.6) if r < 60 and r >= 40 else Color.WHITE if r < 40 and r >= 22
					else Color(0.8, 0.05, 0.1) if r < 22 else Color(0, 0, 0, 0))
	var analysis: Dictionary = TokenDesigns.leader_emblem(roundel, 1.0)
	var fils: Array = TokenEmblem.default_filaments(analysis, CardDefs.BACKGROUND_COLOUR, CardDefs.TEXT_COLOUR)
	_check((analysis["colours"] as Array).size() == 3 and fils.has(1) and fils.has(3),
			"tokens: the roundel has 3 colours, white on the background, blue on filament 3 (%s)" % str(fils))
	var leader: Dictionary = TokenDesigns.design("leader", 1.0, {"emblem": roundel, "filaments": fils})
	var lfull: float = absf(TokenDesigns.area(leader["outline"])) * 0.6
	for down: bool in [false, true]:
		var lm: Dictionary = TokenMesh.build(leader, 0.6, 0.4, down)
		var vol: float = 0.0
		var open: int = 0
		var used: Array = []
		for part: Dictionary in lm["parts"]:
			var c: Dictionary = TokenMesh.check(part["mesh"])
			vol += float(c["volume"])
			open += int(c["open_edges"])
			used.append(int(part["filament"]))
		_check(open == 0 and absf(vol - lfull) < 0.01 and used.size() >= 3 and used.has(3),
				"tokens: Leader with an emblem%s: closed parts on filaments %s that fill it (open %d, %.2f of %.2f mm3)"
				% [" (face down)" if down else "", str(used), open, vol, lfull])
	var dir: String = OS.get_user_data_dir().path_join("smoke_tokens")
	var res: Dictionary = TokenMesh.export_files(dir, [{"id": "bailed_out", "copies": 2}, {"id": "hq", "copies": 1},
			{"id": "leader", "copies": 1}], {"scale": 1.2, "thickness": 0.8, "depth": 0.2, "face_down": true,
			"extra": {"leader": {"emblem": roundel, "filaments": fils}}})
	var stl_count: int = 0
	for f: String in res["files"]:
		stl_count += 1 if f.ends_with(".stl") else 0
	_check(str(res["error"]) == "" and stl_count >= 7 and FileAccess.file_exists(dir.path_join(CardDefs.OUT_STL_DIR).path_join("Leader - filament 3.stl")),
			"tokens: 3MF, STL files (Leader filament 3 too) and the how-to written (%s)" % res["error"])
	_check(FileAccess.get_file_as_string(dir.path_join(CardDefs.OUT_README)).contains("Filament 3"),
			"tokens: the how-to names the Leader emblem's extra filament")
	var zip: ZIPReader = ZIPReader.new()
	if zip.open(dir.path_join(CardDefs.OUT_3MF)) == OK:
		var cfg: String = zip.read_file("Metadata/model_settings.config").get_string_from_utf8()
		var model: String = zip.read_file("3D/3dmodel.model").get_string_from_utf8()
		_check(cfg.count("<object ") == 4 and cfg.count('key="extruder" value="2"') == 4 and model.count("<item ") == 4
				and cfg.count('key="extruder" value="3"') == 1,
				"tokens: the 3MF has every copy as an object with its marks on filament 2, the emblem on 3")
		zip.close()
	else:
		_check(false, "tokens: the 3MF opens as a zip")
	var stl: PackedByteArray = FileAccess.get_file_as_bytes(dir.path_join(CardDefs.OUT_STL_DIR).path_join("HQ - marks.stl"))
	_check(stl.size() > 84 and stl.size() == 84 + 50 * stl.decode_u32(80), "tokens: an STL file has the right size for its triangles")
	for f: String in res["files"]:
		DirAccess.remove_absolute(f)
	DirAccess.remove_absolute(dir.path_join(CardDefs.OUT_STL_DIR))
	# a file name chosen by the user names the 3MF, the STL folder and the how-to
	var named: Dictionary = TokenMesh.export_files(dir, [{"id": "hq", "copies": 1}], {"name": "My game"})
	_check(str(named["error"]) == "" and FileAccess.file_exists(dir.path_join("My game.3mf"))
			and FileAccess.file_exists(dir.path_join("My game STL").path_join("HQ - marks.stl"))
			and FileAccess.get_file_as_string(dir.path_join("My game - how to print.txt")).contains("My game.3mf")
			and not FileAccess.file_exists(dir.path_join(CardDefs.OUT_3MF)),
			"tokens: the files take the name the user chose")
	for f: String in named["files"]:
		DirAccess.remove_absolute(f)
	DirAccess.remove_absolute(dir.path_join("My game STL"))
	DirAccess.remove_absolute(dir)
	# the printed look: strips 0.06 / 0.2 / 1 mm wide in filament 2 on a 10 mm square of filament 1
	var rect: Callable = func(x0: float, y0: float, x1: float, y1: float) -> PackedVector2Array:
		return PackedVector2Array([Vector2(x0, y0), Vector2(x1, y0), Vector2(x1, y1), Vector2(x0, y0), Vector2(x1, y1), Vector2(x0, y1)])
	var strips: PackedVector2Array = PackedVector2Array()
	strips.append_array(rect.call(-4.0, -4.0, -3.94, 4.0))
	strips.append_array(rect.call(-1.0, -4.0, -0.8, 4.0))
	strips.append_array(rect.call(2.0, -4.0, 3.0, 4.0))
	var sq: PackedVector2Array = PackedVector2Array([Vector2(-5, -5), Vector2(5, -5), Vector2(5, 5), Vector2(-5, 5)])
	var ras: Dictionary = TokenRaster.rasterize({"base": rect.call(-5.0, -5.0, 5.0, 5.0), "layers": {2: strips}}, sq, 0.02)
	var sim: Dictionary = TokenRaster.simulate(ras)
	var count_at: Callable = func(labels: PackedByteArray, x0: float, x1: float) -> int:
		var n: int = 0
		var y: int = int((0.0 - (ras["origin"] as Vector2).y) / 0.02)
		for x in int(ras["w"]):
			var mm: float = (ras["origin"] as Vector2).x + (x + 0.5) * 0.02
			if mm > x0 and mm < x1 and labels[y * int(ras["w"]) + x] == 2:
				n += 1
		return n
	var printed: PackedByteArray = sim["labels"]
	_check(count_at.call(ras["labels"], -4.2, -3.7) >= 2 and count_at.call(printed, -4.2, -3.7) == 0,
			"tokens: a 0.06 mm line is drawn but does not print")
	var w02: int = count_at.call(printed, -1.4, -0.4)
	_check(w02 > count_at.call(ras["labels"], -1.4, -0.4) and w02 * 0.02 >= 0.26,
			"tokens: a 0.2 mm line prints wider (%.2f mm)" % (w02 * 0.02))
	_check(count_at.call(printed, 1.5, 3.5) == count_at.call(ras["labels"], 1.5, 3.5),
			"tokens: a 1 mm line prints as drawn")
	var dlg: TokenPrintDialog = TokenPrintDialog.make()
	add_child(dlg)
	dlg._build()
	_check(dlg.picks().size() == CardDefs.TOKENS.size() and int(dlg.picks()[2]["copies"]) == 4
			and is_equal_approx(float(dlg.options()["thickness"]), 0.6), "tokens: the dialog ticks every token with the sheet's copies")
	dlg._on_action(&"none")
	_check(dlg.picks().is_empty() and dlg.get_ok_button().disabled, "tokens: nothing ticked = nothing to save")
	if not dlg._emblem_nations.is_empty():
		var nation: String = dlg._emblem_nations[0]
		dlg.set_emblem_nation(nation)
		_check(dlg.emblem_nation() == nation and dlg.leader_extra().has("emblem")
				and dlg._emblem_rows.get_child_count() == (dlg.leader_extra()["filaments"] as Array).size(),
				"tokens: the Leader can take %s's emblem, with a filament per colour" % nation)
		dlg.set_emblem_nation("")
		_check(dlg.leader_extra().is_empty(), "tokens: no emblem = the Leader's star")
	var p_round: TokenPreview = dlg._previews["bailed_out"]
	var p_wide: TokenPreview = dlg._previews["gone_to_ground"]
	_check(is_equal_approx(p_round.px_per_mm, p_wide.px_per_mm) and p_round.size_mm().x < p_wide.size_mm().x
			and p_wide.size_mm().x * p_wide.px_per_mm <= CardDefs.TOKEN_CARD_SIDE,
			"tokens: the pictures share one mm scale and fit their cards (%.0f / %.0f mm)" % [p_round.size_mm().x, p_wide.size_mm().x])
	dlg._scale.value = 150
	dlg.refresh_previews([])
	_check(absf(p_round.size_mm().x - 36.0) < 0.5 and p_wide.size_mm().x * p_wide.px_per_mm <= CardDefs.TOKEN_CARD_SIDE,
			"tokens: Size 150 % makes the pictures from 36 mm tokens, still on their cards")
	_check(dlg.filament_colours()[1] == CardDefs.BACKGROUND_COLOUR and dlg.filament_colours()[2] == CardDefs.TEXT_COLOUR
			and dlg.filament_colours()[2].v > 0.9, "tokens: by default white text on a red background")
	dlg._background_opt.select(1)
	dlg._background_opt.item_selected.emit(1)
	_check(dlg.filament_colours()[1] == CardDefs.BLUE_BACKGROUND, "tokens: Background > Blue sets filament 1 to blue")
	(dlg._pickers[1] as ColorPickerButton).color = Color.BLACK
	_check(dlg.filament_colours()[1] == Color.BLACK and dlg.options()["colours"][1] == Color.BLACK,
			"tokens: the chosen filament colours go to the pictures and the files")
	dlg.queue_free()
	# Export and print: the one window for every export (start menu, navigation bar, Armies overview)
	var ex: ExportDialog = ExportDialog.make()
	add_child(ex)
	var first: Army = ArmyManager.roster[0] if not ArmyManager.roster.is_empty() else null
	ex._build(first)
	_check(ex.army() == first and ex._army_buttons.size() == 2, "export window: starts on the army it was opened for")
	var ex_dir: String = "user://smoke_export"
	DirAccess.make_dir_recursive_absolute(ex_dir)
	var ex_res: Dictionary = ex.save_zip("armies", ex_dir.path_join("armies"))
	_check(str(ex_res["error"]) == "" and FileAccess.file_exists(ex_dir.path_join("armies.zip")),
			"export window: saved armies zip written (.zip added to the name)")
	var gs: GDScript = GDScript.new()
	gs.source_code = "extends Node\nvar heard: int = 0\nfunc on_data_changed() -> void:\n\theard += 1\n"
	gs.reload()
	var listener: Node = Node.new()
	listener.set_script(gs)
	add_child(listener)
	listener.add_to_group(CardDefs.DATA_GROUP)
	ex._data_changed()
	_check(int(listener.get("heard")) == 1, "export window: imports and new nations tell the pages to redraw")
	listener.queue_free()
	_check(ExportDialog._skipped_text(PackedStringArray(["a", "b"])).contains("a"), "export window: imports list what a zip left out")
	ex.queue_free()


## Unit limits, exclusive units, HQ / formation-only cards and formations (data/ussr/ussr_formation_data.json).
func _test_formations() -> void:
	var keep_limit: bool = AppSettings.limit_units()
	AppSettings.set_limit_units(true, false)
	var f: FormationData = FormationDB.get_formation("ussr_btr60_motor_rifle_battalion")
	_check(f != null and f.hq == "TS124a" and f.slots.size() == 9, "formations: the example BTR-60 battalion is loaded")
	_check(FormationDB.for_nation("Soviet").has(f), "formations: listed for their nation")
	var hq: UnitData = UnitDatabase.get_unit(&"TS124a")
	var arty: UnitData = UnitDatabase.get_unit(&"TS108")
	var tank: UnitData = UnitDatabase.get_unit(&"TS138")
	var other_tank: UnitData = UnitDatabase.get_unit(&"TS102")
	if f == null or hq == null or arty == null or tank == null or other_tank == null:
		print("not tested: formations (example cards missing)")
		AppSettings.set_limit_units(keep_limit, false)
		return
	_check(arty.max_copies == 2 and tank.max_copies == 1, "unit json: artillery 2 copies, tanks 1")

	var army: Army = Army.new()
	army.nation = "Soviet"
	# without formations: HQ cards are ordinary support units
	_check(army.support_problem(hq) == "", "without formations an HQ card can be taken as a support unit")
	# limits
	for i in 2:
		_check(army.support_problem(arty) == "", "limits: artillery copy %d allowed" % (i + 1))
		army.add_unit(arty.id, 0)
	_check(army.support_problem(arty) != "" and army.room_for(arty) == 0, "limits: a third artillery battery is refused")
	army.add_unit(tank.id, 0)
	_check(army.support_problem(tank) != "", "limits: a second copy of a tank company is refused")
	AppSettings.set_limit_units(false, false)
	_check(army.support_problem(tank) == "" and army.room_for(tank) > 100, "limits off: any number of copies")
	AppSettings.set_limit_units(true, false)
	# exclusive units (set here, the example data has none)
	var keep_ex: PackedStringArray = tank.exclusive_with
	tank.exclusive_with = PackedStringArray([String(other_tank.id)])
	_check(army.support_problem(other_tank) != "", "exclusive: a unit exclusive with one in the army is refused")
	tank.exclusive_with = keep_ex
	_check(army.support_problem(other_tank) == "", "exclusive: allowed again without the exclusion")
	# formation-only cards
	other_tank.formation_only = true
	_check(army.support_problem(other_tank) != "", "formation-only cards cannot be support units")
	other_tank.formation_only = false

	# with formations
	_check(army.set_use_formations(true) == "" and army.use_formations, "formations switched on for one army")
	_check(army.support_problem(hq) != "", "with formations the HQ card is only taken with its formation")
	var key: String = army.add_formation(f.id)
	_check(key != "" and army.formation_problems(key).size() == 3, "a new formation misses its HQ and two compulsory companies")
	_check(army.set_slot(key, "hq", hq.id, 0) != null, "the HQ leads the formation")
	_check(army.set_slot(key, "tanks", &"TS125a", 0) == null, "a slot only takes its own cards")
	var c1: ArmyEntry = army.set_slot(key, "company_1", &"TS125a", 0)
	army.set_slot(key, "company_2", &"TS125a", maxi(UnitDatabase.get_unit(&"TS125a").options.size() - 1, 0))
	_check(c1 != null and army.formation_problems(key).is_empty(), "formation complete with HQ and compulsory units")
	_check(army.set_slot(key, "tanks", tank.id, 0) != null, "a tank company fills the optional tank slot")
	_check(army.support_problem(tank) != "" and army.support_copies(tank.id) == 1, "formation units do not count: still one support T-80 company")
	_check(army.groups().size() == 2, "the Units page shows only the support units")
	_check(army.set_use_formations(false) != "", "formations cannot be switched off while the army has some")
	# exclusive slots (a test formation)
	var tf: FormationData = FormationData.from_dict({"id": "smoke_exclusive", "name": "Test", "hq": "TS124a",
			"slots": [{"id": "a", "units": ["TS138"]}, {"id": "b", "units": ["TS102"]}], "exclusive": [["a", "b"]]}, "Soviet")
	FormationDB.ensure_loaded()
	FormationDB.register_for_test(tf)
	var k2: String = army.add_formation(tf.id)
	army.set_slot(k2, "a", tank.id, 0)
	_check(army.slot_problem(k2, "b", other_tank.id) != "" and army.set_slot(k2, "b", other_tank.id, 0) == null, "exclusive slots: only one may be filled")
	army.remove_formation(k2)
	FormationDB.forget_for_test(tf.id)
	army.remove_formation(key)
	_check(army.formations.is_empty() and army.support_entries().size() == army.entries.size(), "removing a formation removes its units")

	# main formation chosen on the set-up page: HQ and single-card compulsory slots are filled at once
	var main_key: String = army.set_main_formation(f.id)
	_check(main_key != "" and army.formation_problems(main_key).is_empty(), "main formation: HQ and compulsory companies filled at once")
	_check(army.set_main_formation(f.id) == main_key, "main formation: choosing the same one keeps it")

	# the formation screen
	var keep_roster: Array[Army] = ArmyManager.roster.duplicate()
	var only: Array[Army] = [army]
	ArmyManager.roster = only
	var screen: FormationScreen = FormationScreen.make()
	add_child(screen)
	screen.open_player(0)
	_check(screen._top_flow.get_child_count() == 3 and screen._bottom_flow.get_child_count() == 7,
			"formation screen: HQ + 2 compulsory columns on top, 7 additional columns below (%d / %d)" % [
			screen._top_flow.get_child_count(), screen._bottom_flow.get_child_count()])
	screen._on_card_clicked(tank, main_key, "tanks", false)
	var tank_slot: ArmyEntry = army.slot_entry(main_key, "tanks")
	_check(tank_slot != null and tank_slot.unit_id == tank.id, "formation screen: clicking a card takes it")
	_check(screen._grey_reason(main_key, "tanks", other_tank, tank_slot) != "", "formation screen: the OR alternatives of a chosen card are greyed out")
	screen._on_card_clicked(other_tank, main_key, "tanks", false)
	_check(army.slot_entry(main_key, "tanks").unit_id == other_tank.id, "formation screen: clicking an OR alternative swaps the choice")
	other_tank.exclusive_with = PackedStringArray([String(arty.id)])
	_check(screen._grey_reason(main_key, "artillery", arty, null) != "", "formation screen: a card exclusive with a chosen unit is greyed out")
	other_tank.exclusive_with = PackedStringArray()
	screen.queue_free()
	ArmyManager.roster = keep_roster
	army.set_main_formation("")
	_check(army.formations.is_empty(), "main formation: unticking removes it")
	AppSettings.set_limit_units(keep_limit, false)


## The Formations section (FormationEditor): divisions, making a formation, saving and reading it back, deleting it.
## Saves go to user://smoke_formations so the real formation files are not touched.
func _test_formation_editor() -> void:
	var f: FormationData = FormationDB.get_formation("ussr_btr60_motor_rifle_battalion")
	_check(f != null and f.division == "228th Guards" and f.full_name() == "228th Guards - BTR-60 Motor Rifle Battalion",
			"formations: the BTR-60 battalion belongs to the 228th Guards")
	if f == null:
		return
	_check(FormationData.from_dict(f.to_dict(), f.nation).to_dict() == f.to_dict(), "formations: to_dict / from_dict round trip")
	_check(FormationDB.divisions("Soviet").has("228th Guards"), "formations: divisions listed per nation")
	# every HQ card leads a formation; the made ones are named after the card without "HQ"
	var hqs: Dictionary = {}
	for g: FormationData in FormationDB.for_nation(""):
		hqs[g.hq] = g
	var missing: PackedStringArray = []
	for u: UnitData in UnitDatabase.units.values():
		if u.is_hq() and not u.is_attachment and not hqs.has(String(u.id)):
			missing.append(String(u.id))
	_check(missing.is_empty(), "formations: every HQ card has a formation (missing: %s)" % ", ".join(missing))
	_check(FormationDB.name_from_hq("T-80 Shock Tank Company HQ") == "T-80 Shock Tank Company",
			"formations: a blank formation is named after its HQ card without 'HQ'")
	_check(FormationDB.name_from_hq("Challenger Armoured Squadron HQ (ROMOR)") == "Challenger Armoured Squadron (ROMOR)",
			"formations: HQ is taken out of the middle of a name too")
	var tab: FormationEditor = FormationEditor.make()
	add_child(tab)
	var keep_hide: bool = AppSettings.hide_hq()
	AppSettings.set_hide_hq(true, false)
	tab._browser.set_nation("Soviet")                  # the count is worked out without building the tiles
	var with_hq: String = tab._browser._count.text
	tab._browser.obey_hide_hq = true
	tab._browser.refresh()
	var without_hq: String = tab._browser._count.text
	_check(with_hq != without_hq, "formation editor: HQ cards are shown even with Hide HQ units on (%s, else %s)" % [with_hq, without_hq])
	AppSettings.set_hide_hq(keep_hide, false)
	remove_child(tab)
	tab.free()                  # at once: a queued free would still let its card grid build 250 tiles first

	var dir: String = "user://smoke_formations"
	FormationDB.set_save_dir_override(dir)
	var before: int = FormationDB.for_nation("Soviet").size()
	var ed: FormationEditor = FormationEditor.make()
	add_child(ed)
	_check(ed.nation() == "Soviet" and ed.current() != null, "formation editor: opens on the Soviet formations")
	ed.open_formation(f.id)
	ed._on_new()
	var nf: FormationData = ed.current()
	_check(nf != null and nf.nation == "Soviet" and FormationDB.for_nation("Soviet").size() == before + 1,
			"formation editor: New makes a formation")
	_check(nf.division == "228th Guards", "formation editor: a new formation keeps the division of the one shown")
	ed._on_name_changed("Smoke Battalion")
	ed._on_division_changed("1st Smoke Division")
	ed.set_hq("TS124a")
	ed.add_to_slot(0, "TS125a")
	ed._on_add_slot()
	ed.add_to_slot(1, "TS138")
	ed.add_to_slot(1, "TS102")
	ed.add_to_slot(1, "TS102")
	_check(nf.slots.size() == 2 and (nf.slots[1]["units"] as PackedStringArray).size() == 2,
			"formation editor: cards dropped on a slot become OR choices (no doubles)")
	ed._on_add_slot()
	ed._on_add_exclusive()
	ed._on_exclusive_toggled(true, 0, str(nf.slots[1]["id"]))
	ed._on_exclusive_toggled(true, 0, str(nf.slots[2]["id"]))
	_check(nf.exclusive.size() == 1 and (nf.exclusive[0] as PackedStringArray).size() == 2, "formation editor: exclusive group of two slots")
	ed._on_delete_slot(2)
	_check(nf.slots.size() == 2 and nf.exclusive.is_empty(), "formation editor: deleting a slot removes it from the exclusive groups")
	ed._on_move_slot(1, -1)
	_check((nf.slots[0]["units"] as PackedStringArray).has("TS138"), "formation editor: slots can be moved")
	ed._save()
	var path: String = FormationDB.save_path("Soviet")
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	var found: Dictionary = {}
	if typeof(parsed) == TYPE_DICTIONARY:
		for d in parsed.get("formations", []):
			if str(d.get("id", "")) == nf.id:
				found = d
	_check(path.begins_with(dir) and str(found.get("name", "")) == "Smoke Battalion" and str(found.get("division", "")) == "1st Smoke Division"
			and str(found.get("hq", "")) == "TS124a" and (found.get("slots", []) as Array).size() == 2,
			"formation editor: saved to the nation's file with name, division, HQ and slots")
	_check(typeof(parsed) == TYPE_DICTIONARY and parsed.has("_help"), "formation editor: the file keeps its _help notes")
	ed._delete_current()
	_check(FormationDB.get_formation(nf.id) == null and FormationDB.for_nation("Soviet").size() == before,
			"formation editor: Delete removes the formation")
	remove_child(ed)
	ed.free()
	FormationDB.set_save_dir_override("")
	DirAccess.remove_absolute(path)
	DirAccess.remove_absolute(dir)
	FormationDB.forget_loaded()
	_check(FormationDB.get_formation("ussr_btr60_motor_rifle_battalion") != null, "formations: real files read again after the test")


## Making, changing, copying and deleting cards (UnitEditor, UnitDatabase custom cards) and linking transports.
## Saves go to user://smoke_custom so the real files are not touched.
func _test_unit_editor() -> void:
	# every card survives a trip through the file format unchanged
	var bad: PackedStringArray = []
	for u: UnitData in UnitDatabase.units.values():
		var d: Dictionary = UnitDatabase.unit_to_dict(u)
		var back: UnitData = UnitDatabase.build_unit(d)
		if back == null or UnitDatabase.unit_to_dict(back) != d:
			bad.append(String(u.id))
	_check(bad.is_empty(), "card editor: every card is saved and read back unchanged (%s)" % ", ".join(bad))

	var dir: String = "user://smoke_custom"
	UnitDatabase.custom_dir_override = dir
	var keep_custom: Dictionary = UnitDatabase.custom_ids.duplicate()
	var rifle: UnitData = UnitDatabase.get_unit(&"TS125a")
	var shock: UnitData = UnitDatabase.get_unit(&"TS201")
	if rifle == null or shock == null or UnitDatabase.get_unit(&"TS126") == null:
		print("not tested: card editor (example cards missing)")
		UnitDatabase.custom_dir_override = ""
		return

	# copy: a free id, the transport link kept
	var ed: UnitEditor = UnitEditor.make().setup(rifle, CardDefs.EditorMode.COPY, "")
	_check(str(ed.card()["id"]) == "TS125ac" and ed.problem() == "", "card editor: a copy gets a free id (TS125a -> TS125ac)")
	ed.card()["id"] = "TS125a"
	_check(ed.problem() != "", "card editor: an id already used is refused")
	ed.card()["id"] = "TS125ac"
	_check(ed.save() == "", "card editor: the copy is saved")
	ed.free()
	var copy: GroundUnitData = UnitDatabase.get_unit(&"TS125ac") as GroundUnitData
	_check(copy != null and UnitDatabase.is_custom("TS125ac") and not UnitDatabase.has_original("TS125ac")
			and copy.options.size() == rifle.options.size() and copy.transport_ids == PackedStringArray(["TS126"]),
			"card editor: the copy has every size and still rides in BTR-60s (TS126)")

	# edit a card of the main files, then restore it
	ed = UnitEditor.make().setup(shock, CardDefs.EditorMode.EDIT, "")
	ed.card()["name"] = "Changed Shock HQ"
	ed.card()["armour_front"] = 21
	_check(ed.save() == "", "card editor: a main card is changed")
	ed.free()
	var changed: ArmoredUnitData = UnitDatabase.get_unit(&"TS201") as ArmoredUnitData
	_check(changed.display_name == "Changed Shock HQ" and changed.armour_front == 21 and UnitDatabase.is_custom("TS201")
			and UnitDatabase.has_original("TS201"), "card editor: the changed card replaces the original")
	UnitDatabase.remove_custom("TS201")
	_check(UnitDatabase.get_unit(&"TS201").display_name == shock.display_name and not UnitDatabase.is_custom("TS201"),
			"card editor: Restore original brings the main card back")

	# a new infantry card linked to a transport, then a new transport card linked to it
	ed = UnitEditor.make().setup(null, CardDefs.EditorMode.NEW, "Soviet")
	_check(ed.problem() != "", "card editor: a new card needs an id")
	ed.card()["id"] = "ZZ901"
	ed.card()["name"] = "Smoke Rifle Company"
	ed._on_kind_chosen(1)
	_check(str(ed.card()["category"]) == "ground" and str(ed.card()["unit_type"]) == "Infantry Unit",
			"card editor: changing the kind of unit changes the card type")
	ed.card()["options"][0]["composition"][0] = {"count": 6, "name": "AK-74 team"}
	ed._link_transport("TS126", 3)
	_check(ed.save() == "", "card editor: a new infantry card with a transport is saved")
	ed.free()
	var zz: GroundUnitData = UnitDatabase.get_unit(&"ZZ901") as GroundUnitData
	_check(zz != null and zz.options[0].models == 6 and zz.options[0].transport_models == 3
			and zz.transport_ids == PackedStringArray(["TS126"]) and zz.options[0].label == "6x AK-74 team + 3x BTR-60",
			"card editor: models, transport count, label and transport link are filled in")
	ed = UnitEditor.make().setup(null, CardDefs.EditorMode.NEW, "Soviet")
	ed.card()["id"] = "ZZ902"
	ed.card()["name"] = "Smoke Truck Transport"
	ed._on_attachment_toggled(true)
	ed.card()["passengers"] = 3
	ed._link_units.append("ZZ901")
	_check(ed.save() == "", "card editor: a new transport card is saved")
	ed.free()
	var truck: UnitData = UnitDatabase.get_unit(&"ZZ902")
	_check(truck != null and truck.is_attachment and truck.options.is_empty() and truck.special_rules.has("Passengers 3"),
			"card editor: a transport card has no sizes and gets 'Passengers 3'")
	zz = UnitDatabase.get_unit(&"ZZ901") as GroundUnitData
	_check(zz.transport_ids.has("ZZ902") and UnitDatabase.users_of_transport("ZZ902") == PackedStringArray(["ZZ901"]),
			"card editor: linking a transport card to a unit adds it to that unit's sizes")
	_check(UnitDatabase.transport_cards().has(truck), "card editor: the new transport can be picked by other cards")

	# the files: read back from disk
	var path: String = dir.path_join("ussr_custom_units.json")
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	var ids: PackedStringArray = []
	if typeof(parsed) == TYPE_DICTIONARY:
		for d in parsed.get("units", []):
			ids.append(str(d.get("id", "")))
	_check(ids.has("TS125ac") and ids.has("ZZ901") and ids.has("ZZ902") and not ids.has("TS201"),
			"card editor: the custom file holds the new and copied cards, not the restored one (%s)" % ", ".join(ids))

	# a card window with the edit buttons, and the grid follows the changes
	var browser: CardBrowser = CardBrowser.make()
	browser.card_editing = true
	add_child(browser)
	browser.open_card(UnitDatabase.get_unit(&"ZZ901"))
	_check(is_instance_valid(browser._card_dlg), "card editor: the card window opens with Edit / Copy / Delete")
	var uses: PackedStringArray = CardBrowser.card_uses("ZZ902")
	_check(uses.size() == 1, "card editor: deleting a transport warns that a card rides in it (%s)" % ", ".join(uses))

	# delete the test cards
	for id: String in ["ZZ901", "ZZ902", "TS125ac"]:
		UnitDatabase.remove_custom(id)
	_check(UnitDatabase.get_unit(&"ZZ901") == null and UnitDatabase.get_unit(&"TS125ac") == null
			and UnitDatabase.get_unit(&"TS125a") != null, "card editor: Delete card removes cards made in the program")

	# Delete card on a card of the original files: asks first, hides it, survives a reload, Restore brings it back
	var victim: UnitData = null
	for u: UnitData in UnitDatabase.query("Soviet", -1, false):
		if UnitDatabase.has_original(String(u.id)) and not UnitDatabase.is_custom(String(u.id)):
			victim = u
			break
	if victim == null:
		print("not tested: deleting an original card (no Soviet card)")
	else:
		var vid: String = String(victim.id)
		browser.open_card(victim)
		browser._on_delete_card()
		var ask: ConfirmationDialog = null
		for c in browser.get_children():
			if c is ConfirmationDialog and (c as ConfirmationDialog).title == "Delete card":
				ask = c
		_check(ask != null and UnitDatabase.get_unit(StringName(vid)) != null,
				"Delete card: a confirmation window opens and nothing is deleted before it is confirmed")
		if ask != null:
			ask.confirmed.emit()
		_check(UnitDatabase.get_unit(StringName(vid)) == null and UnitDatabase.is_deleted(vid)
				and not browser._tiles.has(StringName(vid)), "Delete card: confirming hides an original card (%s)" % vid)
		var saved = JSON.parse_string(FileAccess.get_file_as_string(dir.path_join("ussr_custom_units.json")))
		_check(typeof(saved) == TYPE_DICTIONARY and (saved.get("deleted", []) as Array).has(vid),
				"Delete card: the id is listed under \"deleted\" in the nation's custom file")
		UnitDatabase.units[StringName(vid)] = UnitDatabase.build_unit(UnitDatabase._base[vid])     # as if loaded again
		UnitDatabase.deleted_ids.erase(vid)
		UnitDatabase.load_custom(dir)
		_check(UnitDatabase.get_unit(StringName(vid)) == null and UnitDatabase.is_deleted(vid),
				"Delete card: reading the files again keeps the card hidden")
		_check(UnitDatabase.deleted_cards("Soviet").any(func(c: Dictionary) -> bool: return c["id"] == vid),
				"Deleted cards: the card is listed for its nation")
		UnitDatabase.restore_deleted(vid)
		saved = JSON.parse_string(FileAccess.get_file_as_string(dir.path_join("ussr_custom_units.json")))
		_check(UnitDatabase.get_unit(StringName(vid)) != null and not UnitDatabase.is_deleted(vid),
				"Deleted cards: Restore brings the card back")
		_check(not (saved.get("deleted", []) as Array).has(vid), "Deleted cards: Restore takes it off the \"deleted\" list")
		_check(not browser._built or browser._tiles.has(StringName(vid)), "Deleted cards: the restored card is in the grid again")
		browser._on_deleted_cards()                 # the Deleted cards window opens (freed with the browser)
	remove_child(browser)
	browser.free()
	UnitDatabase.custom_dir_override = ""
	UnitDatabase.custom_ids = keep_custom
	for f in DirAccess.get_files_at(dir):
		DirAccess.remove_absolute(dir.path_join(f))
	DirAccess.remove_absolute(dir)


## How the options (upgrades) are paid: once, for each one picked, or for every model they cover.
func _test_upgrade_costs() -> void:
	var cases: Array = [
		# [card, text starts with, size: index or -N = the size with N models, quantity picked, expected points, what]
		# (sizes are named by their models, so a card that lists them in another order still works)
		["TS201", "Add AT-11", 0, 1, 1, "once: HQ missile +1"],
		["TS138", "Add AT-11", -3, 1, 3, "per tank: 3x T-80 = 3 pts"],
		["TS138", "Add AT-11", -10, 1, 10, "per tank: 10x T-80 = 10 pts"],
		["TS138", "Fit up to three", -10, 1, 1, "once: mine clearing +1 for up to three tanks"],
		["TV133", "Replace all 240mm", -6, 1, 9, "per two aircraft: 6x Su-22 = 3x3 pts"],
		["TV133", "Replace all 240mm", -2, 1, 3, "per two aircraft: 2x Su-22 = 3 pts"],
		["TG137", "Replace the Milan", -9, 1, 2, "per Milan team: 2 Milan teams = 2 pts"],
		["TG137", "Replace the Milan", -6, 1, 1, "per Milan team: 1 Milan team = 1 pt"],
		["TB105", "Replace the Milan", -6, 1, 2, "per Milan team: the 2 teams of the other option = 2 pts"],
		["TS119a", "Add one Mi-8", -15, 1, 2, "every eight teams: 15 teams = 2 helicopters"],
		["TS119a", "Add one Mi-8", -7, 1, 1, "every eight teams: 7 teams = 1 helicopter"],
		["TU107a", "Arm all M109 with Laser", -6, 1, 6, "all M109 each: 6 pts for 6 guns"],
		["TU102a", "Replace any or all", 0, 2, 2, "any or all, per tank: 2 picked = 2 pts"],
	]
	for c in cases:
		var u: UnitData = UnitDatabase.get_unit(StringName(c[0]))
		var idx: int = -1
		var size: int = int(c[2])
		if u != null:
			for i in u.upgrades.size():
				if str((u.upgrades[i] as Dictionary).get("text", "")).begins_with(str(c[1])):
					idx = i
			if size < 0:
				var want: int = -size
				size = -1
				for k in u.options.size():
					if u.options[k].models == want:
						size = k
		if idx < 0 or size < 0 or size >= u.options.size():
			_check(false, "upgrade costs: %s '%s' (or its size) not found" % [c[0], c[1]])
			continue
		var got: int = u.upgrade_cost(idx, int(c[3]), u.options[size])
		_check(got == int(c[4]), "upgrade costs: %s %s (got %d)" % [c[0], c[5], got])
	var tu: UnitData = UnitDatabase.get_unit(&"TU102a")
	var tb: UnitData = UnitDatabase.get_unit(&"TB104a")
	if tu != null and tb != null:
		_check(tu.upgrade_limit(0, 4) == 4, "upgrade costs: 'any or all' can be picked once per tank")
		_check(tb.upgrade_limit(0, 9) == 2, "upgrade costs: 'up to two' (in words) allows two")
		_check(tu.upgrade_price_text(0) == "+1 pt each", "upgrade costs: the card shows '+1 pt each'")
	var t80: UnitData = UnitDatabase.get_unit(&"TS138")
	if t80 != null:
		_check(t80.upgrade_price_text(0) == "+1 pt per model" and t80.upgrade_limit(0, 10) == 1,
				"upgrade costs: per-tank shows '+1 pt per model' and has no 'how many' box")
		var e: ArmyEntry = ArmyEntry.new()
		e.unit_id = t80.id
		e.option_index = 7
		e.upgrades = {0: 1}
		_check(e.get_points() == t80.options[7].cost(ArmyManager.use_dynamic_points) + 10 and e.upgrade_lines()[0].contains("x10"),
				"upgrade costs: an army card of 10x T-80 with missiles pays 10 more (%s)" % ", ".join(e.upgrade_lines()))


## Saved armies (ArmyFiles, SavedArmiesPage) and Settings > Use formations. Files go to user://smoke_saved.
func _test_saved_armies() -> void:
	var dir: String = "user://smoke_saved"
	ArmyFiles.set_dir_override(dir)
	var keep_roster: Array[Army] = ArmyManager.roster.duplicate()
	var form: FormationData = FormationDB.get_formation("ussr_btr60_motor_rifle_battalion")
	var tank: UnitData = UnitDatabase.get_unit(&"TS138")
	if form == null or tank == null:
		print("not tested: saved armies (example data missing)")
		ArmyFiles.set_dir_override("")
		return

	# an army with a formation and an upgraded support unit
	var a: Army = Army.new()
	a.army_name = "Smoke Red"
	a.nation = "Soviet"
	a.points_limit = 100
	a.use_formations = true
	a.set_main_formation(form.id)
	a.add_unit(tank.id, 2, "", {0: 1})
	_check(ArmyFiles.file_name(a) == "Smoke Red_Soviet_army.json", "saved armies: file named NAME_NATION_army.json")
	_check(not a.is_saved() and ArmyFiles.save(a) == "" and FileAccess.file_exists(dir.path_join("Smoke Red_Soviet_army.json")),
			"saved armies: an army is saved in the saved_army folder")
	_check(a.is_saved(), "saved armies: it counts as saved")
	ArmyManager.use_dynamic_points = not ArmyManager.use_dynamic_points
	_check(a.is_saved(), "saved armies: the points switch does not make it 'changed'")
	ArmyManager.use_dynamic_points = not ArmyManager.use_dynamic_points
	a.points_limit = 120
	_check(not a.is_saved(), "saved armies: a change makes it 'changed since saved'")
	ArmyFiles.save(a)

	var res: Dictionary = ArmyFiles.load_file(a.saved_path)
	var b: Army = res["army"]
	_check(b != null and b.state_key() == a.state_key() and b.is_saved() and b.has_formation()
			and b.main_formation().id == form.id and b.total_points() == a.total_points(),
			"saved armies: loading gives the same army, formation, upgrades and points")
	var list: Array = ArmyFiles.list()
	_check(list.size() == 1 and str(list[0]["formation"]).contains("BTR-60") and int(list[0]["units"]) == a.entries.size(),
			"saved armies: the list shows name, formation and units")

	# an army without a formation
	var c: Army = Army.new()
	c.army_name = "Smoke/Blue_Team"
	c.nation = "American"
	var us_tank: UnitData = UnitDatabase.query("American", UnitDefs.Category.ARMORED, false)[0]
	c.add_unit(us_tank.id, 0)
	_check(ArmyFiles.file_name(c) == "Smoke-Blue-Team_American_army.json", "saved armies: characters a file name cannot hold become '-'")
	ArmyFiles.save(c)
	var c_res: Dictionary = ArmyFiles.load_file(c.saved_path)
	_check(c_res["army"] != null and not (c_res["army"] as Army).has_formation(), "saved armies: an army without a formation loads too")

	# renaming: the old file goes, the new one is written
	var old_path: String = c.saved_path
	c.army_name = "Smoke Blue"
	ArmyFiles.save(c)
	_check(not FileAccess.file_exists(old_path) and FileAccess.file_exists(c.saved_path), "saved armies: a renamed army replaces its old file")

	# a card that is gone is left out with a warning
	var broken: Dictionary = JSON.parse_string(a.to_json())
	(broken["entries"] as Array).append({"unit_id": "NOPE1", "option_index": 0, "upgrades": {}, "formation": "", "slot": "", "card": "Ghost"})
	var br: Dictionary = Army.from_dict(broken)
	_check(br["army"] != null and (br["warnings"] as PackedStringArray).size() == 1, "saved armies: a missing card is left out with a warning")

	# import from another folder
	var other: String = "user://smoke_saved_other"
	DirAccess.make_dir_recursive_absolute(other)
	var src: String = other.path_join("friend.json")
	var f: FileAccess = FileAccess.open(src, FileAccess.WRITE)
	var friend: Dictionary = JSON.parse_string(a.to_json())
	friend["army_name"] = "Smoke Friend"
	f.store_string(JSON.stringify(friend))
	f.close()
	var imp: Dictionary = ArmyFiles.import_file(src, "", "")
	_check(str(imp["error"]) == "" and str(imp["path"]).get_file() == "Smoke Friend_Soviet_army.json", "saved armies: a file from elsewhere is imported")

	# the page: load as a new player
	var only: Array[Army] = [Army.new(), Army.new()]
	ArmyManager.roster = only
	var page: SavedArmiesPage = SavedArmiesPage.make()
	add_child(page)
	page.refresh()
	_check(page._list.get_child_count() == 3, "saved armies page: lists the 3 saved armies")
	page.load_into(a.saved_path, 2)
	_check(ArmyManager.roster.size() == 3 and ArmyManager.roster[2].army_name == "Smoke Red" and ArmyManager.roster[2].is_saved(),
			"saved armies page: an army is loaded as a new player")

	# description: written into the file and the loaded army, without making it 'changed'
	var loaded: Army = ArmyManager.roster[2]
	_check(ArmyFiles.set_description(a.saved_path, "Fast attack\nwith BTRs") == "", "saved armies: description written")
	var with_text: Dictionary = ArmyFiles.load_file(a.saved_path)
	_check(with_text["army"] != null and (with_text["army"] as Army).description == "Fast attack\nwith BTRs"
			and (with_text["army"] as Army).total_points() == a.total_points(), "saved armies: description read back, army unchanged")
	_check(loaded.description == "Fast attack\nwith BTRs" and loaded.is_saved(), "saved armies: the loaded army gets it and stays saved")
	_check(not FileAccess.get_file_as_string(a.saved_path).contains(".0,"), "saved armies: rewritten file keeps whole numbers")
	var desc_found: bool = false
	for info: Dictionary in ArmyFiles.list():
		desc_found = desc_found or str(info["description"]) == "Fast attack\nwith BTRs"
	_check(desc_found, "saved armies: the list shows the description")
	page.refresh()

	# every saved army as one zip, and back
	var zip_path: String = "user://smoke_saved_armies.zip"
	var zr: Dictionary = ArmyFiles.export_zip(zip_path)
	_check(str(zr["error"]) == "" and int(zr["count"]) == 3, "saved armies zip: 3 armies exported")
	var zread: Dictionary = ArmyFiles.read_zip(zip_path)
	_check(str(zread["error"]) == "" and (zread["files"] as Dictionary).size() == 3 and (zread["replace"] as Array).size() == 3,
			"saved armies zip: read back, all 3 would replace existing files")
	ArmyFiles.delete(a.saved_path)
	zr = ArmyFiles.import_zip_files(zread["files"])
	_check(str(zr["error"]) == "" and int(zr["count"]) == 3 and FileAccess.file_exists(a.saved_path)
			and (ArmyFiles.load_file(a.saved_path)["army"] as Army).description == "Fast attack\nwith BTRs",
			"saved armies zip: imported into the folder with the description")
	DirAccess.remove_absolute(zip_path)

	# one army exported under its own name and description; the army keeps its own
	var one_path: String = "user://smoke_one_army.json"
	var own_name: String = a.army_name
	var own_desc: String = a.description
	_check(ArmyFiles.export_file(a, one_path, "Export Name", "Export text") == "", "army file export: written")
	var one: Army = ArmyFiles.load_file(one_path)["army"]
	_check(one != null and one.army_name == "Export Name" and one.description == "Export text"
			and one.total_points() == a.total_points() and one.entries.size() == a.entries.size(),
			"army file export: chosen name and description, same units")
	_check(a.army_name == own_name and a.description == own_desc, "army file export: the army keeps its name and description")
	DirAccess.remove_absolute(one_path)

	# repeated names: saved armies and players' armies, any case, any nation
	_check(ArmyFiles.name_key("Smoke/Red") == ArmyFiles.name_key("smoke-red"), "army names: compared like file names, any case")
	_check(ArmyFiles.name_use("smoke friend", null, "", []) != "" and ArmyFiles.name_use("Nobody Here 42", null, "", []) == "",
			"army names: a saved army's name is taken, a new one is free")
	_check(ArmyFiles.name_use("Smoke Red", loaded, loaded.saved_path, []) == "", "army names: an army's own name and file do not count")
	var named_check: Callable = func(n: String) -> String: return ArmyFiles.name_use(n, null, "", [])
	_check(ArmyNames.free_name("Smoke Red", named_check) == "Smoke Red (2)" and ArmyNames.free_name("Nobody Here 42", named_check) == "Nobody Here 42",
			"army names: a free name is suggested")
	var dup_name: String = ArmyManager.roster[0].army_name
	ArmyManager.roster[1].army_name = dup_name
	_check(ArmyBuilderScreen.repeated_names_problem() != "", "army names: two players with one name are refused")
	ArmyManager.roster[1].army_name = dup_name + " B"
	_check(ArmyBuilderScreen.repeated_names_problem() == "", "army names: different names are fine")
	# the name window: a used name cannot be OK'd, the suggestion can
	var nd: ArmyNameDialog = ArmyNameDialog.open(self, "Save army", "Save", "", "Smoke Friend", "", named_check, func(_n: String, _d: String) -> void: pass)
	_check(nd.get_ok_button().disabled and nd.problem() != "", "army name window: a repeated name is refused")
	nd.set_values(nd.suggestion(), "text")
	_check(not nd.get_ok_button().disabled and nd._name.text == "Smoke Friend (2)", "army name window: the free name is accepted")
	nd.queue_free()
	# saving from the page renames the army and writes the description
	page.save_player_as(2, "Smoke Red Renamed", "new text")
	_check(loaded.army_name == "Smoke Red Renamed" and FileAccess.file_exists(loaded.saved_path) and loaded.is_saved()
			and (ArmyFiles.load_file(loaded.saved_path)["army"] as Army).description == "new text"
			and not FileAccess.file_exists(a.saved_path), "saving: the chosen name and description are saved (old file replaced)")
	# importing a file whose name is used: under another name
	ArmyFiles.export_file(a, one_path, "Smoke Friend", "from a friend")
	var imp2: Dictionary = ArmyFiles.import_file(one_path, "Smoke Friend (2)", "renamed")
	var imp_army: Army = ArmyFiles.load_file(str(imp2["path"]))["army"] if str(imp2["error"]) == "" else null
	_check(imp_army != null and imp_army.army_name == "Smoke Friend (2)" and imp_army.description == "renamed"
			and FileAccess.file_exists(dir.path_join("Smoke Friend_Soviet_army.json")), "army import: under another name, the old one kept")
	DirAccess.remove_absolute(one_path)
	# a zip whose armies are all saved already: renamed, nothing replaced
	ArmyFiles.export_zip(zip_path)
	var zr2: Dictionary = ArmyFiles.read_zip(zip_path)
	var conflicts: Array = (zr2["replace"] as Array).duplicate()
	for cf: String in zr2["clash"]:
		if not cf in conflicts:
			conflicts.append(cf)
	_check(conflicts.size() == (zr2["files"] as Dictionary).size(), "armies zip: every name already used is found")
	var ren: Dictionary = ArmyFiles.rename_zip_files(zr2["files"], zr2["names"], conflicts)
	var all_free: bool = (ren["files"] as Dictionary).size() == (zr2["files"] as Dictionary).size()
	for file: String in ren["files"]:
		all_free = all_free and not FileAccess.file_exists(dir.path_join(file)) \
				and ArmyFiles.name_use(str(JSON.parse_string((ren["files"][file] as PackedByteArray).get_string_from_utf8())["army_name"]), null, "", []) == ""
	_check(all_free, "armies zip: renamed armies replace nothing and repeat no name")
	DirAccess.remove_absolute(zip_path)

	# Settings > Use formations
	var unsaved: Army = Army.new()
	unsaved.army_name = "Smoke Unsaved"
	unsaved.nation = "American"
	unsaved.add_unit(us_tank.id, 0)
	var nothing: Army = Army.new()
	nothing.nation = "Soviet"
	var r: Array[Army] = [ArmyManager.roster[2], unsaved, nothing]
	ArmyManager.roster = r
	_check(ArmyManager.armies_blocking_formations() == [unsaved], "use formations: an unsaved army without a formation blocks it")
	ArmyFiles.save(unsaved)
	_check(ArmyManager.armies_blocking_formations().is_empty(), "use formations: once saved it no longer blocks")
	AppSettings.set_use_formations(true, false)
	var closed: PackedStringArray = ArmyManager.apply_use_formations()
	_check(closed.size() == 2 and ArmyManager.roster.size() == 2 and ArmyManager.roster[0].army_name == "Smoke Red Renamed",
			"use formations: armies without a formation are closed (%s)" % ", ".join(closed))
	var all_have: bool = true
	for x: Army in ArmyManager.roster:
		all_have = all_have and x.has_formation()
	_check(all_have, "use formations: every army left (and the new one) has a formation")
	_check(ArmyFiles.load_file(c.saved_path)["army"] == null, "use formations: an army without a formation cannot be loaded")
	var bare: Army = Army.new()
	bare.nation = "Soviet"
	bare.add_unit(tank.id, 0)
	_check(bare.list_problems().size() > 0 and bare.list_problems()[0].contains("no formation"), "use formations: an army without one cannot fight")
	AppSettings.set_use_formations(false, false)

	remove_child(page)
	page.free()
	ArmyManager.roster = keep_roster
	ArmyFiles.set_dir_override("")
	for d: String in [dir, other]:
		for fn in DirAccess.get_files_at(d):
			DirAccess.remove_absolute(d.path_join(fn))
		DirAccess.remove_absolute(d)


const SAMPLE_CARDS := """Testland Rifle Company TL101
Infantry Unit
TACT. 	TERR. DASH 	CROSS C. DASH 	ROAD DASH 	CROSS
8"/20cm 	8"/20cm 	12"/30cm 	12"/30cm 	AUTO

    6x Rifle team
    3x Truck (TLV102) (4/dynamic: 3 points)
    9x Rifle team
    4x Truck (TLV102) (6 points)
Replace all rifles with assault rifles for +1 point per team
Add up to two mortar teams for +1 point each

weapon. 	Range 	h. ROF 	m. ROF 	AT 	FP 	Note
Rifle team 	16"/40cm 	2 	1 	2 	6 	Pinned ROF 1
Mortar 	8"/20cm - 40"/100cm 	ARTILLERY 	ARTILLERY 	2 	6 	Smoke Bombardment

COURAGE 4+
Morale 3+
Rally 4+
SKILL 4+
Assault 4+
Counterattack 4+
IS HIT ON 3+
Infantry 4+
Testland Truck TLV102
Tank Attachment, Passengers 3
TACT. 	TERR. DASH 	CROSS C. DASH 	ROAD DASH 	CROSS
10"/25cm 	12"/30cm 	16"/40cm 	36"/90cm 	4+
weapon. 	Range 	h. ROF 	m. ROF 	AT 	FP 	Note
COURAGE 4+
IS HIT ON 3+
FRONT 0
SIDE 0
TOP 0
"""


## Cards read from FowList text (CardTextImport), new nations (NationDB) and importing them (CardImportDialog).
func _test_card_import() -> void:
	# the port gives the same cards as the Python converter for the Soviet text file
	var ussr: Dictionary = CardTextImport.parse(FileAccess.get_file_as_string("res://data/ussr/ussr_units.txt"), "Soviet")
	var same: int = 0
	var checked: int = 0
	for d: Dictionary in ussr["units"]:
		var u: UnitData = UnitDatabase.get_unit(StringName(str(d["id"])))
		if u == null or UnitDatabase.is_custom(String(u.id)):
			continue
		checked += 1
		var mine: Dictionary = UnitDatabase.unit_to_dict(UnitDatabase.build_unit(d))
		var theirs: Dictionary = UnitDatabase.unit_to_dict(u)
		var ok: bool = true
		for k in ["name", "category", "options", "weapons", "special_rules", "tactical", "courage", "skill", "is_hit_on"]:
			# through JSON on both sides: numbers read from a file are floats (3.0), the importer's are ints (3)
			var a: Variant = JSON.parse_string(JSON.stringify(mine.get(k)))
			var b: Variant = JSON.parse_string(JSON.stringify(theirs.get(k)))
			if JSON.stringify(a) != JSON.stringify(b):
				ok = false
		if ok:
			same += 1
	_check(checked > 40 and same >= checked - 2, "card import: the Soviet text gives the same cards as the converter (%d of %d)" % [same, checked])

	# three-letter card ids (Belgium TBE, Israel TIS, Sweden TSV): the infantry rides in its transport card
	for pair in [["TBE104", "TBE105"], ["TIS112", "TIS114"], ["TSV104", "TSV105"]]:
		var inf: GroundUnitData = UnitDatabase.get_unit(StringName(pair[0])) as GroundUnitData
		var linked: bool = false
		if inf != null and not inf.options.is_empty():
			for item in inf.options[0].composition:
				if str((item as Dictionary).get("unit_id", "")) == str(pair[1]):
					linked = true
		_check(inf != null and linked and inf.transport_ids.has(str(pair[1])) and inf.options[0].transport_models > 0,
				"unit data: %s rides in %s (three-letter card ids)" % [pair[0], pair[1]])

	# a sample of a new nation
	var res: Dictionary = CardTextImport.parse(SAMPLE_CARDS, "Testland")
	var cards: Array = res["units"]
	_check(cards.size() == 2, "card import: two cards read from the sample (%s)" % ", ".join(res["warnings"]))
	if cards.size() == 2:
		var rifle: Dictionary = cards[0]
		var truck: Dictionary = cards[1]
		var o0: Dictionary = rifle["options"][0]
		_check(str(rifle["id"]) == "TL101" and str(rifle["category"]) == "ground" and (rifle["options"] as Array).size() == 2
				and int(o0["models"]) == 6 and int(o0["transport_models"]) == 3 and int(o0["points"]) == 4 and int(o0["points_dynamic"]) == 3
				and str(o0["composition"][1]["unit_id"]) == "TLV102", "card import: sizes, dynamic points and the transport link")
		_check((rifle["transport_ids"] as Array) == ["TLV102"] and int(rifle["cross_skill"]) == -1 and int(rifle["save"]) == 4
				and int(rifle["rally"]) == 4, "card import: transport, Cross AUTO, Infantry save and Rally")
		var mortar: Dictionary = rifle["weapons"][1]
		_check(bool(mortar["artillery"]) and int(mortar["range_cm_min"]) == 20 and int(mortar["range_cm"]) == 100,
				"card import: artillery weapon with a minimum range")
		var ups: Array = rifle["upgrades"]
		_check(ups.size() == 2 and str(ups[0].get("per", "")) == "model" and bool(ups[1]["per_model"]),
				"card import: options paid per model / per each one picked")
		_check(bool(truck.get("is_attachment", false)) and int(truck.get("passengers", 0)) == 3, "card import: a transport card")

	# a new nation, its colour and label, then the cards imported into it
	var ndir: String = "user://smoke_nations"
	UnitDatabase.custom_dir_override = ndir          # also where NationDB keeps nations.json
	NationDB.forget_loaded()
	var keep_custom: Dictionary = UnitDatabase.custom_ids.duplicate()
	_check(NationDB.add_problem("Soviet", "x") != "", "nations: an existing nation cannot be added again")
	_check(NationDB.add("Testland", "Republic of Testland", "testland", Color.html("#123456")) == "", "nations: a new nation is added")
	_check(UnitDatabase.get_nations().has("Testland") and RulesDB.nation_label("Testland") == "Republic of Testland"
			and CardTile.nation_color_for("Testland").to_html(false) == "123456", "nations: listed, with its label and colour")
	NationDB.forget_loaded()
	_check(NationDB.is_added("Testland"), "nations: kept in nations.json")
	var dlg: CardImportDialog = CardImportDialog.make()
	add_child(dlg)
	dlg.set_nation("Testland")
	dlg.set_cards_text(SAMPLE_CARDS)
	dlg.read_cards()
	_check(dlg._found.size() == 2 and CardImportDialog.fate(dlg._found[0]) == "new", "card import window: reads the cards, both new")
	var n: int = dlg.import_ticked()
	_check(n == 2 and UnitDatabase.get_unit(&"TL101") != null and UnitDatabase.get_unit(&"TL101").nation == "Testland"
			and FileAccess.file_exists(ndir.path_join("testland_custom_units.json")), "card import window: cards saved in testland_custom_units.json")
	_check(NationDB.remove("Testland") != "", "nations: a nation with cards cannot be removed")
	UnitDatabase.remove_custom("TL101")
	UnitDatabase.remove_custom("TLV102")
	_check(NationDB.remove("Testland") == "" and not UnitDatabase.get_nations().has("Testland"), "nations: removed once its cards are gone")
	UnitDatabase.custom_ids = keep_custom
	UnitDatabase.custom_dir_override = ""
	NationDB.forget_loaded()
	UnitDatabase.nation_prefix.erase("Testland")
	for f in DirAccess.get_files_at(ndir):
		DirAccess.remove_absolute(ndir.path_join(f))
	DirAccess.remove_absolute(ndir)


## The Library's Formations tab: nation cards, formation cards, the preview with folded (compact) cards, the editor.
func _test_formations_section() -> void:
	var sec: FormationsSection = FormationsSection.make()
	add_child(sec)
	sec.show_nations()
	_check(sec.page() == "nations" and sec._nation_flow.get_child_count() == UnitDatabase.get_nations().size(),
			"formations: one card per nation (new nations: Import, export and print)")
	sec.show_nation("Soviet")
	_check(sec.page() == "nation" and sec._formation_flow.get_child_count() == FormationDB.for_nation("Soviet").size(),
			"formations: one card per Soviet formation")
	var f: FormationData = FormationDB.get_formation("ussr_btr60_motor_rifle_battalion")
	if f != null:
		sec.show_preview(f.id)
		_check(sec.page() == "preview" and sec._preview._army.main_formation().id == f.id and sec._preview._edit_btn.visible,
				"formations: a formation opens in the preview with Edit formation")
		var tanks: Dictionary = {}
		for s in f.slots:
			if (s["units"] as PackedStringArray).size() > 1:
				tanks = s
				break
		if not tanks.is_empty():
			var key: String = sec._preview._army.main_formation_key()
			var first: UnitData = UnitDatabase.get_unit(StringName((tanks["units"] as PackedStringArray)[0]))
			sec._preview._on_card_clicked(first, key, str(tanks["id"]), false)
			var strips: int = _count_type(sec._preview._bottom_flow, "CardStrip")
			_check(strips >= (tanks["units"] as PackedStringArray).size() - 1,
					"formations: after a choice the other cards of the slot are folded to one line (%d)" % strips)
			_check(sec._preview._army.slot_entry(key, str(tanks["id"])) != null and ArmyManager.roster.find(sec._preview._army) < 0,
					"formations: the preview army is a scratch army, not a player's")
		sec.open_editor("Soviet", f.id, false, true)
		_check(sec.page() == "editor" and sec._editor.current() != null and sec._editor.current().id == f.id,
				"formations: Edit formation opens the editor on it")
		sec._on_editor_back()
		_check(sec.page() == "preview", "formations: Back from the editor returns to the preview")
	remove_child(sec)
	sec.free()


## Folding in the formation screens: one card per choice in full, also before anything is chosen; the last pick wins.
func _test_formation_folding() -> void:
	var tf: FormationData = FormationData.from_dict({"id": "smoke_fold", "name": "Fold test", "hq": "TS124a",
			"slots": [{"id": "a", "units": ["TS138", "TS102"]}, {"id": "b", "units": ["TS111"]}, {"id": "c", "units": ["TS108"]}],
			"exclusive": [["b", "c"]]}, "Soviet")
	if UnitDatabase.get_unit(&"TS138") == null or UnitDatabase.get_unit(&"TS102") == null or UnitDatabase.get_unit(&"TS111") == null \
			or UnitDatabase.get_unit(&"TS108") == null or UnitDatabase.get_unit(&"TS124a") == null:
		print("not tested: formation folding (example cards missing)")
		return
	FormationDB.ensure_loaded()
	FormationDB.register_for_test(tf)
	var a: Army = Army.new()
	a.nation = "Soviet"
	a.use_formations = true
	var key: String = a.add_formation(tf.id)
	var scr: FormationScreen = FormationScreen.make()
	add_child(scr)
	scr.open_army(a, true)
	var cols: Array = scr._bottom_flow.get_children()          # slots a, b, c (all optional)
	_check(cols.size() == 3 and _full_card(cols[0]) == "TS138" and _count_type(cols[0], "CardStrip") == 1,
			"folding: nothing chosen, the first card of an OR slot is full, the other folded")
	_check(_full_card(cols[1]) == "TS111" and _full_card(cols[2]) == "" and _count_type(cols[2], "CardStrip") == 1,
			"folding: of two exclusive slots only the first shows a full card")
	scr._on_card_clicked(UnitDatabase.get_unit(&"TS102"), key, "a", false)
	a.clear_slot(key, "a")
	scr._on_card_clicked(UnitDatabase.get_unit(&"TS108"), key, "c", false)
	a.clear_slot(key, "c")
	scr.refresh()
	cols = scr._bottom_flow.get_children()
	_check(_full_card(cols[0]) == "TS102", "folding: after removing a choice the last card picked stays full")
	_check(_full_card(cols[1]) == "" and _full_card(cols[2]) == "TS108",
			"folding: in an exclusive group the slot last picked from shows its card")
	remove_child(scr)
	scr.free()
	FormationDB.forget_for_test(tf.id)


## Compulsory slots with several cards (OR) get their first card when the formation is chosen or its screen opens.
func _test_compulsory_preselect() -> void:
	if UnitDatabase.get_unit(&"TS138") == null or UnitDatabase.get_unit(&"TS102") == null or UnitDatabase.get_unit(&"TS124a") == null:
		print("not tested: compulsory preselection (example cards missing)")
		return
	var tf: FormationData = FormationData.from_dict({"id": "smoke_presel", "name": "Preselect test", "hq": "TS124a",
			"slots": [{"id": "a", "compulsory": true, "units": ["TS138", "TS102"]},
					{"id": "b", "compulsory": true, "units": ["NOPE1", "TS102"]},
					{"id": "c", "compulsory": false, "units": ["TS138", "TS102"]}]}, "Soviet")
	FormationDB.ensure_loaded()
	FormationDB.register_for_test(tf)
	var a: Army = Army.new()
	a.nation = "Soviet"
	a.use_formations = true
	var key: String = a.set_main_formation(tf.id)
	var sa: ArmyEntry = a.slot_entry(key, "a")
	var sb: ArmyEntry = a.slot_entry(key, "b")
	_check(sa != null and sa.unit_id == &"TS138", "compulsory OR slot: its first card is preselected")
	_check(sb != null and sb.unit_id == &"TS102", "compulsory OR slot: a card missing from the data is skipped")
	_check(a.slot_entry(key, "c") == null, "optional slots stay empty")
	# an army whose formation was added without filling (older armies): opening the screen fills it
	var old: Army = Army.new()
	old.nation = "Soviet"
	old.use_formations = true
	var k2: String = old.add_formation(tf.id)
	var scr: FormationScreen = FormationScreen.make()
	add_child(scr)
	scr.open_army(old, false)
	_check(old.slot_entry(k2, "hq") != null and old.slot_entry(k2, "a") != null and old.slot_entry(k2, "a").unit_id == &"TS138",
			"opening the formation screen fills empty compulsory slots")
	remove_child(scr)
	scr.free()
	FormationDB.forget_for_test(tf.id)


## The card id of the full CardTile in a formation column ("" = none).
func _full_card(n: Node) -> String:
	for ch in n.get_children():
		if ch is CardTile:
			return String((ch as CardTile).unit.id)
		var inner: String = _full_card(ch)
		if inner != "":
			return inner
	return ""


func _count_type(n: Node, cls: String) -> int:
	var c: int = 0
	for ch in n.get_children():
		if ch.get_script() != null and (ch.get_script() as Script).get_global_name() == cls:
			c += 1
		c += _count_type(ch, cls)
	return c


## The start menu, the settings screen and the settings themselves.
func _test_menu() -> void:
	var menu: CenterContainer = load("res://scenes/main_menu.tscn").instantiate()
	add_child(menu)
	var opened: Array = []
	menu.OpenRequested.connect(func(s: String) -> void: opened.append(s))
	(menu.get_node("Column/Sections/Settings") as Button).pressed.emit()
	_check(opened == ["Settings"], "menu: a button asks to open its section")
	menu.RefreshTitle()
	menu.queue_free()
	var settings: SettingsScreen = load("res://scenes/settings.tscn").instantiate()
	add_child(settings)

	# languages: one file per language in lang/; Spanish translates the interface, English is the text in the code
	var codes: Array = Lang.available().map(func(l: Dictionary) -> String: return str(l["code"]))
	_check(codes.size() >= 2 and codes[0] == "en" and codes.has("es"), "language: English first, Spanish listed (%s)" % ", ".join(codes))
	var en_keys: Dictionary = Lang.strings_of("en")
	var bad_keys: Array = Lang.strings_of("es").keys().filter(func(k) -> bool: return not en_keys.has(k))
	_check(bad_keys.is_empty(), "language: every Spanish text has its English key in lang/en.json (%s)" % ", ".join(bad_keys))
	var keep_lang: String = Lang.current()
	var n_es: int = Lang.apply("es")
	_check(n_es > 100 and tr("Cards") == "Cartas" and tr("Program settings") == "Ajustes del programa",
			"language: Spanish translates the interface (%d texts)" % n_es)
	_check(tr("Not a text of the program") == "Not a text of the program", "language: a text without a translation stays English")
	var lang_opt: OptionButton = settings.get_node("%Language")
	var display_opt: OptionButton = settings.get_node("%WindowMode")
	_check(settings.LanguageCodes().has("es") and lang_opt.item_count == settings.LanguageCodes().size(),
			"language: the Settings drop-down lists the languages")
	_check(display_opt.item_count == AppSettings.display_modes().size()
			and str(AppSettings.display_modes()[display_opt.selected][0]) == AppSettings.display_mode(),
			"settings: the Window drop-down shows the stored mode (%s)" % AppSettings.display_mode())
	var keep_mode: String = AppSettings.display_mode()
	AppSettings.set_display_mode("nonsense", false)
	_check(AppSettings.display_mode() == AppSettings.default_display(), "settings: an unknown window mode falls back to the default")
	AppSettings.set_display_mode(keep_mode, false)
	var dirs: Array = ProgramFolders.list()
	var dirs_ok: bool = dirs.size() == 8
	for d: Dictionary in dirs:
		dirs_ok = dirs_ok and str(d["path"]).is_absolute_path() and not str(d["path"]).begins_with("res://") \
				and not str(d["path"]).begins_with("user://")
	_check(dirs_ok, "program folders: 8 folders, as paths the file explorer understands")
	Lang.apply("en")
	_check(tr("Cards") == "Cards" and TranslationServer.get_locale().begins_with("en"), "language: back to English")
	Lang.apply(keep_lang)
	settings.queue_free()

	# Library: two tabs, Cards and Formations, each its own submenu starting on nation cards
	var lib: LibrarySection = LibrarySection.make()
	add_child(lib)
	var cs: CardsSection = lib.cards
	var n_nations: int = UnitDatabase.get_nations().size()
	_check(lib.current_tab() == CardDefs.TAB_CARDS and lib._tabs.get_tab_count() == 2
			and lib._tabs.get_tab_title(0) == "Cards" and lib._tabs.get_tab_title(1) == "Formations",
			"library: two tabs, Cards and Formations, opening on Cards")
	_check(cs.page() == "nations" and cs._nation_flow.get_child_count() == n_nations + 1,
			"library cards: opens on the nation cards (%d for %d nations)" % [cs._nation_flow.get_child_count(), n_nations])
	cs.show_cards("Soviet")
	_check(cs.page() == "cards" and cs.browser._current_nation() == "Soviet", "library cards: a nation card opens its cards")
	lib.show_tab(CardDefs.TAB_FORMATIONS)
	var fs = lib.formations                         # FormationsSection (GDScript; a Control to C#)
	_check(fs.visible and not cs.visible and fs.page() == "nations",
			"library: the Formations tab has its own nation cards")
	fs.show_nation("Soviet")
	lib.show_tab(CardDefs.TAB_CARDS)
	lib.show_tab(CardDefs.TAB_FORMATIONS)
	_check(cs.page() == "cards" and fs.page() == "nation", "library: each tab keeps its page while the other is shown")
	lib.show_tab(CardDefs.TAB_CARDS)
	cs.browser.back_requested.emit()
	_check(cs.page() == "nations", "library cards: '< Back to all nations' goes back to the nation cards")
	cs.show_cards("")
	_check(cs.page() == "cards" and cs.browser._current_nation() == "", "library cards: 'All nations' shows every card")
	lib.queue_free()
	AppSettings.set_manual_dice(true, false)
	_check(AppSettings.manual_dice(), "settings: dice input can be switched on")
	AppSettings.set_manual_dice(false, false)
	_check(not AppSettings.manual_dice(), "settings: and off again")

	# game options: Hide HQ units filters the card lists; No Morale and Formations are only remembered
	var hq: int = 0
	var plain: int = 0
	for u: UnitData in UnitDatabase.query("", -1, true):
		if u.is_hq():
			hq += 1
		else:
			plain += 1
	_check(hq > 0 and plain > 0, "settings: HQ cards are recognised (%d HQ, %d other)" % [hq, plain])
	var keep_hq: bool = AppSettings.hide_hq()
	var browser: CardBrowser = CardBrowser.make()
	add_child(browser)
	browser.set_nation("Soviet")                   # its cards are built first, the rest slotted in afterwards
	if not browser._built:
		browser._build_tiles()
	browser._build_some(INF)                       # finish a build started a slice at a time
	var in_order: bool = browser._grid.get_child_count() == UnitDatabase.units.size()
	for i in range(1, browser._grid.get_child_count()):
		if CardBrowser._card_before((browser._grid.get_child(i) as CardTile).unit, (browser._grid.get_child(i - 1) as CardTile).unit):
			in_order = false
	_check(in_order, "card grid: every card gets a tile, sorted, also when built a slice per frame")
	AppSettings.set_hide_hq(false, false)
	browser.refresh()
	var shown_all: String = browser._count.text
	AppSettings.set_hide_hq(true, false)
	browser.refresh()
	var shown_no_hq: String = browser._count.text
	_check(shown_all != shown_no_hq, "settings: Hide HQ units removes cards from the list (%s -> %s)" % [shown_all, shown_no_hq])
	AppSettings.set_hide_hq(keep_hq, false)
	browser.queue_free()
	var keep_morale: bool = AppSettings.no_morale()
	var keep_form: bool = AppSettings.use_formations()
	AppSettings.set_no_morale(true, false)
	AppSettings.set_use_formations(true, false)
	_check(AppSettings.no_morale() and AppSettings.use_formations(), "settings: No Morale and Use Formations are remembered")
	AppSettings.set_no_morale(keep_morale, false)
	AppSettings.set_use_formations(keep_form, false)
	var keep_hide: bool = AppSettings.hide_battle()
	AppSettings.set_hide_battle(true, false)
	var hide_menu: CenterContainer = load("res://scenes/main_menu.tscn").instantiate()
	_check(hide_menu.IsHidden("Battle") and hide_menu.IsHidden("Test range") and not hide_menu.IsHidden("Armies")
			and not hide_menu.ShowsSection("Battle") and hide_menu.ShowsSection("Armies"),
			"settings: Hide the Battle and Test range sections hides their menu buttons")
	AppSettings.set_hide_battle(false, false)
	hide_menu.RefreshSections()
	_check(hide_menu.ShowsSection("Test range"), "settings: unticking it shows them again")
	hide_menu.free()
	AppSettings.set_hide_battle(keep_hide, false)

	# a new roster: two armies, American and Soviet
	var keep_roster: Array[Army] = ArmyManager.roster.duplicate()
	ArmyManager.roster.clear()
	ArmyManager.set_player_count(2)
	_check(ArmyManager.roster.size() == 2 and ArmyManager.roster[0].nation == "American" and ArmyManager.roster[1].nation == "Soviet",
			"armies: the default roster is American and Soviet")
	ArmyManager.roster = keep_roster


## CardImages.request_thumbnail callback of the card picture test.
func _got_thumbnail(t: Texture2D) -> void:
	_thumbs_got.append(t)


func _check(cond: bool, msg: String) -> void:
	_checks += 1
	if not cond:
		_problems += 1
		push_error("CHECK FAILED: " + msg)
		print("  FAILED: ", msg)


## The rulebook rules, on the two configurable units of the Test range.
func _test_rulebook() -> void:
	var lab: TestLab = TestLab.make()
	add_child(lab)
	for preset in TestLab.PRESETS:
		lab.apply_preset(0, preset)
		var made: UnitData = lab.make_unit(0)
		_check(made != null and not made.weapons.is_empty() and made.options.size() == 1, "test preset '%s' builds a unit" % preset)
	lab.apply_preset(0, "Main battle tank")
	lab.apply_preset(1, "Infantry platoon")
	for step in TestLab.STEPS.size():
		var st0: BattleState = lab.start_test(step, step % 2)
		_check(st0 != null and st0.units.size() == 2 and (st0.in_setup() == (step == 0)), "test range starts at '%s'" % TestLab.STEPS[step])
		if step > 0:
			_check(st0.phase == step - 1 and st0.active_players() == [step % 2], "test range: right step and player for '%s'" % TestLab.STEPS[step])
	var st: BattleState = lab.start_test(3, 0)
	var tank: UnitInstance = st.units[0][0]
	var inf: UnitInstance = st.units[1][0]
	_check(BattleState.type_letter(tank) == "T" and BattleState.type_letter(inf) == "I", "test units get their type letters")

	# a 3+ is passed by a 3 or more
	_check(TYRules.hit_from_roll(3, 3)["hit"] and TYRules.hit_from_roll(6, 3)["hit"] and not TYRules.hit_from_roll(2, 3)["hit"],
			"3+: a 3 passes, a 2 fails")
	_check(not TYRules.hit_from_roll(5, 7)["hit"], "7+: anything but a 6 fails")
	# volley dice: the highest results go to the hardest to-hit number
	var fake_parts: Array = [{"shots": [3]}, {"shots": [2]}, {"shots": [3]}]
	var fake_plans: Array = [{"needed": 3}, {"needed": 5}, {"needed": 4}]
	var fake_target: UnitInstance = st.units[1][0]
	for fp in fake_parts:
		fp["target"] = fake_target
	var given: Array = await Combat.volley_dice(st, fake_parts, fake_plans)
	var lowest_hard: int = 7
	for r in given[1]:
		lowest_hard = mini(lowest_hard, int(r))
	var highest_mid: int = 0
	var lowest_mid: int = 7
	for r in given[2]:
		highest_mid = maxi(highest_mid, int(r))
		lowest_mid = mini(lowest_mid, int(r))
	var highest_easy: int = 0
	for r in given[0]:
		highest_easy = maxi(highest_easy, int(r))
	_check((given[0] as Array).size() == 3 and (given[1] as Array).size() == 2 and (given[2] as Array).size() == 3,
			"volley dice: every part gets its number of dice")
	_check(lowest_hard >= highest_mid and lowest_mid >= highest_easy, "volley dice: 5+ gets the best dice, then 4+, then 3+")

	# number of weapons firing (artillery)
	_check(TYRules.weapons_firing_modifier(1) == 1 and TYRules.weapons_firing_modifier(3) == 0
			and TYRules.weapons_firing_modifier(5) == -1 and TYRules.weapons_firing_modifier(7) == -2, "weapons firing: +1 / 0 / -1 / -2")
	var th: Dictionary = TYRules.bombard_needed(tank, tank.data.weapons[0], inf, 5, {"attempt": 3, "gone_to_ground": true})
	_check(int(th["needed"]) == inf.data.is_hit_on - 1 + 2 + 1, "bombardment to hit: Is Hit On, -1 five guns, +2 third attempt, +1 Gone to Ground")
	_check(int(TYRules.bombard_needed(tank, tank.data.weapons[0], inf, 7, {"gone_to_ground": false})["needed"]) >= 2, "a bombardment never hits on a 1")

	# chances shown before shooting (Odds)
	_check(is_equal_approx(Odds.hit_chance(4), 0.5) and is_equal_approx(Odds.hit_chance(7), 2.0 / 36.0)
			and is_equal_approx(Odds.hit_chance(8), 1.0 / 36.0) and Odds.hit_chance(9) == 0.0, "odds: to hit 4+ / 7+ / 8+ / 9+")
	var odd_w := WeaponData.new()
	odd_w.weapon_name = "odds test gun"
	odd_w.anti_tank = tank.armour("front") + 3
	odd_w.firepower = 3
	var eff_t: Dictionary = Odds.hit_effect(odd_w, inf, tank, tank.teams[0], {"facing": "front", "range_cm": 10})
	_check(is_equal_approx(float(eff_t["destroy"]), 2.0 / 6.0 * 4.0 / 6.0)
			and is_equal_approx(float(eff_t["bail"]), 1.0 / 6.0 * 4.0 / 6.0 + 2.0 / 6.0 * 2.0 / 6.0), "odds: armour save, equal = bail on Firepower")
	var eff_i: Dictionary = Odds.hit_effect(odd_w, tank, inf, inf.teams[0], {"range_cm": 10})
	_check(is_equal_approx(float(eff_i["destroy"]), 1.0 - Odds.pass_chance(inf.save_value())), "odds: Infantry Save without cover")
	var est: Array = Odds.estimate([{"unit": inf, "model": inf.teams[0], "shots": 2, "p_hit": 0.5,
			"eff": {"destroy": 1.0, "bail": 0.0, "from_bailed": 1.0}}], false)
	_check(est.size() == 1 and is_equal_approx(float(est[0]["all_dead"]), 0.75) and is_equal_approx(float(est[0]["pin"]), 0.0),
			"odds: two shots at 4+ that always kill = 75%, no pin from 2 dice")
	var mixed: Array = Odds.mix([est, est], [0.5, 0.25])
	_check(is_equal_approx(float(mixed[0]["all_dead"]), 0.75 * 0.75), "odds: Range In attempts mixed by their chance")

	# movement: Tactical over 25cm (the test tank moves 35cm at Tactical and has a stabilised gun)
	var mp: MovementPanel = MovementPanel.new()
	add_child(mp)
	mp.setup(st)
	var mover: TeamState = tank.teams[tank.teams.size() - 1]
	_check(MovementPanel.has_fast_tactical(tank, []) and not MovementPanel.has_fast_tactical(inf, []), "Tactical over 25cm: offered to the stabilised tank only")
	var keep_w: Array = mover.weapons.duplicate()
	var plain_only: Array = []
	for wi in keep_w:
		var pw: WeaponData = tank.data.weapons[int(wi)]
		if not (TYRules.weapon_has(pw, "Stabiliser") or TYRules.weapon_has(pw, "Advanced Stabiliser")):
			plain_only.append(wi)
	mover.weapons = plain_only
	_check(not MovementPanel.has_fast_tactical(tank, [mover]) and not MovementPanel.has_fast_tactical(tank, [])
			and MovementPanel.has_fast_tactical(tank, [tank.teams[0]]),
			"Tactical over 25cm: not for a model without a stabilised weapon (nor for All models then)")
	mover.weapons = keep_w
	mp.set_mode(tank, mover, BattleDefs.FAST_TACTICAL)
	_check(mover.move_mode == UnitDefs.MoveMode.TACTICAL and mover.move_distance > TYRules.STAB_LIMIT_CM
			and MovementPanel.choice_of(mover) == BattleDefs.FAST_TACTICAL, "Tactical over 25cm: Tactical at full distance")
	var stab_w: int = -1
	var plain_w: int = -1
	for wi in mover.weapons:
		var ww: WeaponData = tank.data.weapons[int(wi)]
		if TYRules.weapon_has(ww, "Stabiliser") or TYRules.weapon_has(ww, "Advanced Stabiliser"):
			stab_w = int(wi)
		elif not TYRules.is_bombardment(ww):
			plain_w = int(wi)
	var near: Dictionary = {"range_cm": 20, "facing": "front"}
	_check(stab_w < 0 or Combat.plan_models(tank, [mover], stab_w, inf, [inf.teams[0]], near)["ok"], "Tactical over 25cm: the stabilised gun still shoots")
	_check(plain_w < 0 or not Combat.plan_models(tank, [mover], plain_w, inf, [inf.teams[0]], near)["ok"], "Tactical over 25cm: an unstabilised weapon cannot shoot")
	mp.set_mode(tank, mover, UnitDefs.MoveMode.TACTICAL)
	_check(MovementPanel.choice_of(mover) == UnitDefs.MoveMode.TACTICAL and mover.move_distance <= TYRules.STAB_LIMIT_CM, "Tactical: back to 25cm or less")
	mp.set_mode(tank, mover, UnitDefs.MoveMode.HALTED)
	mp.queue_free()

	# which weapons can fire
	var ctx: Dictionary = {"range_cm": 20, "facing": "front"}
	var gun: TeamState = tank.teams[0]
	var first: Dictionary = await Combat.fire_models(st, tank, [gun], 0, inf, [inf.teams[0]], ctx)
	_check(first["ok"], "the tank fires its main gun")
	_check(Combat.fire_limit(tank, gun, 1) != "", "a tank that fired its gun cannot also fire an MG")
	var mg: TeamState = tank.teams[1]
	var mg_shot: Dictionary = await Combat.fire_models(st, tank, [mg], 1, inf, [inf.teams[1]], ctx)
	_check(mg_shot["ok"], "another tank fires an MG")
	_check(Combat.fire_limit(tank, mg, 2) == "" and Combat.fire_limit(tank, mg, 0) != "", "all MGs may fire, but not the gun as well")
	var rifle: TeamState = inf.teams[2]
	rifle.fired[0] = true
	_check(Combat.fire_limit(inf, rifle, 2) != "", "an infantry team fires only one of its weapons")
	rifle.fired.clear()

	# Pinned Down
	inf.pinned = true
	inf.move_mode = UnitDefs.MoveMode.TACTICAL
	_check(not Combat.plan_shot(inf, 0, 1, tank, {"range_cm": 10})["ok"], "Pinned Down infantry that moved cannot shoot")
	inf.move_mode = UnitDefs.MoveMode.HALTED
	var pinned_plan: Dictionary = Combat.plan_shot(inf, 0, 1, tank, {"range_cm": 10})
	_check(pinned_plan["ok"] and int(pinned_plan["rof"]) == 1 and not (pinned_plan["notes"] as Array).is_empty(), "Pinned Down infantry shoots with Moving ROF and the rule is named")
	_check(Combat.bombard_problem(inf) != "", "Pinned Down infantry cannot bombard")
	inf.pinned = false
	tank.move_mode = UnitDefs.MoveMode.TACTICAL
	_check(Combat.bombard_problem(tank) != "", "a unit that moved cannot bombard")
	tank.move_mode = UnitDefs.MoveMode.HALTED

	# Bogged Down
	gun.fired.clear()
	gun.cross_failed = true
	_check(not Combat.plan_models(tank, [gun], 0, inf, [inf.teams[0]], ctx)["ok"], "a Bogged Down model cannot shoot")
	tank.begin_turn()
	_check(not gun.bogged(), "Bogged Down models free themselves at the start of their turn")

	# special rules are named
	var far: Dictionary = Combat.plan_shot(tank, 0, 1, inf, {"range_cm": 60})
	_check(far["ok"] and ", ".join(far["parts"]).contains("Laser Rangefinder"), "Laser Rangefinder is named when it removes the long range penalty")
	var smoke: Dictionary = Combat.plan_shot(tank, 0, 1, inf, {"range_cm": 20, "smoke": true})
	_check(", ".join(smoke["parts"]).contains("Thermal Imaging") and int(smoke["needed"]) == inf.data.is_hit_on, "Thermal Imaging is named and ignores Smoke")
	var smoked: Dictionary = await Combat.fire_models(st, tank, [tank.teams[2]], 0, inf, [inf.teams[0]], {"range_cm": 20, "fire_smoke": true})
	_check(smoked["ok"] and int(smoked["destroyed"]) == 0, "firing Smoke does no damage")

	# foxholes and cross here
	inf.foxholes = true
	inf.teams[0].move_mode = UnitDefs.MoveMode.TACTICAL
	inf.sync_movement()
	_check(not inf.foxholes, "Foxholes are lost when the unit moves")
	tank.order = "cross_here"
	_check(TYRules.cross_number(tank) == maxi(tank.data.cross_skill - 1, 2), "Cross Here lowers the Cross number by 1")
	tank.order = ""

	# passengers: riders are hit with their tank; passengers of a destroyed transport save or die
	var c_data: UnitData = lab.make_unit(0)
	var i_data: UnitData = lab.make_unit(1)
	var carrier_unit: UnitInstance = UnitInstance.create(c_data, c_data.options[0], 0)
	var riders: UnitInstance = UnitInstance.create(i_data, i_data.options[0], 0)
	var enemy: UnitInstance = UnitInstance.create(lab.make_unit(0), c_data.options[0], 1)
	var st2: BattleState = BattleState.new()
	st2.setup_units(["A", "B"], [0, 1], [[carrier_unit, riders], [enemy]])
	var c: TeamState = carrier_unit.teams[0]
	_check(c.rides_on_top_ok and st2.free_places(c, true) == 3, "three infantry teams can ride on an armoured tank")
	for i in 4:
		st2.mount(riders.teams[i], c, true)
	_check(st2.passengers(c, true).size() == 3, "the fourth rider does not fit")
	_check(riders.teams[4].carrier == null and st2.mount_problem(riders.teams[4], c, false) != "", "no seats inside a tank without Passengers")
	await Combat._hit_passengers(st2, enemy.data.weapons[1], enemy, c, 2, {"facing": "front", "range_cm": 20})
	_check(riders.hits_taken == 2 * 3, "the three riders on top are each hit every time their tank is hit")
	c.capacity = 2
	riders.teams[4].carrier = c
	c.status = UnitDefs.Status.DESTROYED
	await Combat._hit_passengers(st2, enemy.data.weapons[0], enemy, c, 1, {"facing": "front", "range_cm": 20})
	_check(not riders.teams[4].mounted() and (not riders.teams[4].is_alive() or riders.pinned), "a passenger of a destroyed transport saves (and is Pinned Down) or is destroyed")
	await _test_range_scenarios(lab)
	await _test_rule_tests(lab)
	lab.queue_free()
	_test_step_skipping()


## Every combat scenario of the Test range fills the form and starts at its step.
func _test_range_scenarios(lab: TestLab) -> void:
	for i in TestUnits.scenarios().size():
		var s: Dictionary = TestUnits.scenarios()[i]
		lab._on_scenario_selected(i)
		_check(lab.use_scenario(), "scenario '%s' fills the unit form" % s["name"])
		var a_cfg: Dictionary = lab.get_config(0)
		_check(str(a_cfg["name"]) == str(TestUnits.preset(str(s["a"]))["name"]), "scenario '%s' puts its unit A in the form" % s["name"])
		var st: BattleState = lab.start_test(int(s["step"]), 0)
		_check(st != null and st.units.size() == 2 and not (st.units[0][0] as UnitInstance).teams.is_empty(), "scenario '%s' starts" % s["name"])
		await get_tree().process_frame
	lab._on_scenario_selected(1)
	var fox: Dictionary = lab.scenario_configs()[1]
	_check(bool((fox["situation"] as Dictionary)["foxholes"]), "the infantry scenario starts the enemy in Foxholes")


## Every special rule test: both units build, the rule makes a difference that needs no dice (to-hit number, ROF,
## whether the shot is allowed, armour, Range In number), and the comparison runs both ways.
## Steps the team playing has no unit for are skipped by BattleState.advance (the battle screen's button).
func _test_step_skipping() -> void:
	var test: Dictionary = {}
	for t: Dictionary in RuleTests.tests():
		if str(t["rule"]) == "MLRS":                      # A = rocket launcher battery, B = infantry platoon
			test = t
	if test.is_empty():
		print("not tested: step skipping (no MLRS rule test)")
		return
	var built: Array = RuleTests.build(test, true)
	var state: BattleState = built[0]
	while state.in_setup() or state.active_team() != state.team_of((built[1] as UnitInstance).owner_id):
		state.next_phase()
	_check(state.skip_reason(BattleDefs.Phase.ARTILLERY) == "", "skipping: a rocket battery's team keeps its Artillery step")
	while state.active_team() == state.team_of((built[1] as UnitInstance).owner_id):
		state.next_phase()                                # to the infantry's turn
	_check(state.skip_reason(BattleDefs.Phase.ARTILLERY) != "", "skipping: infantry alone has no Artillery step")
	_check(state.skip_reason(BattleDefs.Phase.MOVEMENT) == "", "skipping: the Movement step is never skipped")
	while state.phase != BattleDefs.Phase.SHOOTING:
		state.next_phase()
	_check(state.next_stop() == BattleDefs.Phase.ASSAULT, "skipping: after Shooting the button leads to Assault")
	state.advance()
	_check(state.phase == BattleDefs.Phase.ASSAULT, "skipping: advance() jumps over the Artillery step")
	var saw: bool = false
	for line in state.log_history:
		saw = saw or str(line).contains("skipped")
	_check(saw, "skipping: the skipped step is written in the log")
	for i in 12:                                          # whatever happens, advance() never stops on a skipped step
		state.advance()
		_check(state.skip_reason(state.phase) == "", "skipping: advance() stops on a step with something to do")


func _test_rule_tests(lab: TestLab) -> void:
	_check(RuleTests.all_rules().size() > RuleTests.tests().size(), "the rule list also has the rules that are only described")
	for test: Dictionary in RuleTests.tests():
		var rule: String = str(test["rule"])
		var w: Array = RuleTests.build(test, true)
		var wo: Array = RuleTests.build(test, false)
		var has_it: bool = false
		var uw: UnitInstance = w[1] if str(test["on"]) != "b_unit" else w[2]
		has_it = TYRules.unit_has(uw.data, rule) or TYRules.weapon_has(uw.data.weapons[0], rule)
		var uwo: UnitInstance = wo[1] if str(test["on"]) != "b_unit" else wo[2]
		var lacks: bool = not TYRules.unit_has(uwo.data, rule)
		for wd: WeaponData in uwo.data.weapons:
			lacks = lacks and not TYRules.weapon_has(wd, rule)
		_check(has_it and lacks, "rule test '%s': the rule is on the unit only in the 'with' version" % rule)
		var sim: String = str(test.get("sim", ""))
		if sim == "":
			lab.use_rule_test(test, true)
			_check(lab.make_unit(0) != null and lab.make_unit(1) != null, "rule test '%s' opens in the unit form" % rule)
			continue
		var diff: bool = false
		if sim == "range_in":
			diff = int(Combat.range_in_needed(w[1], w[1])["needed"]) != int(Combat.range_in_needed(wo[1], wo[1])["needed"])
		elif sim == "bombard":
			var n_with: int = (w[1] as UnitInstance).teams.size() * (2 if TYRules.unit_has((w[1] as UnitInstance).data, "MLRS") else 1)
			var n_wo: int = (wo[1] as UnitInstance).teams.size() * (2 if TYRules.unit_has((wo[1] as UnitInstance).data, "MLRS") else 1)
			diff = TYRules.bombard_needed(w[1], (w[1] as UnitInstance).data.weapons[0], w[2], n_with, {})["needed"] \
					!= TYRules.bombard_needed(wo[1], (wo[1] as UnitInstance).data.weapons[0], wo[2], n_wo, {})["needed"]
		else:
			var plans: Array = []
			var armour: Array = []
			for built: Array in [w, wo]:
				var a: UnitInstance = built[1]
				var b: UnitInstance = built[2]
				var ctx: Dictionary = {"range_cm": 20, "facing": "front", "gone_to_ground": b.is_gone_to_ground(), "target_stationary": not b.moved()}
				ctx.merge(test.get("ctx", {}) as Dictionary, true)
				for m: TeamState in a.teams:
					if not m.weapons.has(0):
						m.weapons.append(0)
				var p: Dictionary = Combat.plan_models(a, a.teams, 0, b, b.teams, ctx)
				plans.append("%s|%s|%s|%s|%s" % [p["ok"], p.get("needed", 0), p.get("rof", 0), p.get("error", ""), ", ".join(p.get("notes", []))])
				armour.append(TYRules.armour_value(b, str(ctx["facing"]), a.data.weapons[0]) if b.uses_armour() else 0)
			diff = plans[0] != plans[1] or armour[0] != armour[1] or int(test.get("volleys", 1)) > 1
		_check(diff, "rule test '%s': the rule changes the numbers" % rule)
		var res: Dictionary = await TYRules.job_result(RuleTests.compare(test, 6))
		_check(res["ok"] and int((res["with"] as Dictionary)["trials"]) == 6 and RuleTests.result_bbcode(test, res).contains(rule),
				"rule test '%s': the comparison runs both ways" % rule)
		await get_tree().process_frame
	var one_shot: Dictionary = await TYRules.job_result(RuleTests.compare(RuleTests.find_test("One Shot"), 4))
	_check(str((one_shot["with"] as Dictionary)["error"]) != "" and str((one_shot["without"] as Dictionary)["error"]) == "",
			"One Shot: the second turn cannot fire only with the rule")
	_check(not AppSettings.manual_dice(), "the rule comparison puts the dice setting back")
	lab.use_rule_test(RuleTests.free_test("Assault 4+"), true)
	_check(TYRules.unit_has(lab.make_unit(0), "Assault 4+"), "a described-only rule is put on unit A for a free test")


func _test_all_units() -> void:
	var dummy_unit: UnitData = UnitDatabase.get_unit(&"TU102a")
	if dummy_unit == null:
		dummy_unit = UnitDatabase.query("", UnitDefs.Category.ARMORED, false)[0]
	var dummy: UnitInstance = UnitInstance.create(dummy_unit, dummy_unit.options[0], 1)
	var cards: int = 0
	for u: UnitData in UnitDatabase.units.values():
		cards += 1
		_check(CardView.build_bbcode(u, false).length() > 20, "card text for %s" % u.id)
		var tile: CardTile = CardTile.new()
		tile.setup(u, CardDefs.TILE_SIZE)
		_check(tile.unit == u, "card tile for %s" % u.id)
		tile.free()
		var sheet: UnitSheet = UnitSheet.make().setup(u, u.id.hash() % 2 == 0, false, 0)
		sheet.set_narrow(true)
		sheet.set_narrow(false)
		_check(sheet.find_children("*", "RichTextLabel", true, false).size() >= 1, "card sheet for %s has its rule labels" % u.id)
		var shows_assault: bool = false
		for l in sheet.find_children("*", "Label", true, false):
			if (l as Label).text.begins_with("ASSAULT"):
				shows_assault = true
		_check(shows_assault == (u.category != UnitDefs.Category.AIR), "%s: Assault / Counterattack shown only for ground units" % u.id)
		if u.category != UnitDefs.Category.AIR:
			_check(CardView.build_bbcode(u, false).contains("Counterattack"), "%s: legacy card text keeps Counterattack" % u.id)
		sheet.free()
		if not u.options.is_empty():
			var pick: UnitSheet = UnitSheet.make().setup(u, false, true, u.options.size() - 1)
			_check(pick.selected_option() == u.options.size() - 1, "sheet of %s starts on the given size" % u.id)
			pick.select_option(0)
			_check(pick.selected_option() == 0, "sheet of %s changes size" % u.id)
			pick.free()
		if u.is_attachment:
			continue
		_check(u.options.size() > 0, "%s has options" % u.id)
		for o: UnitOption in u.options:
			var inst: UnitInstance = UnitInstance.create(u, o, 0)
			_check(inst.total_teams() > 0, "%s / %s has teams" % [u.id, o.label])
			for wi in u.weapons.size():
				Combat.plan_shot(inst, wi, 1, dummy, {"range_cm": 20})
	print("units checked: %d cards, %d nations" % [cards, UnitDatabase.get_nations().size()])
	_check(cards > 0, "unit database is not empty")


## The fowlist.com silhouettes of tools/fetch_icons.py: every card named in card_icons.json gets a picture.
func _test_model_icons() -> void:
	var path: String = "%s/%s/%s" % [ModelIcons.res_dir(), ModelIcons.fowlist_dir(), ModelIcons.map_file()]
	if not FileAccess.file_exists(path):
		print("  model icons: no card_icons.json (tools/fetch_icons.py not run), not tested")
		return
	var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(path))
	_check(data is Dictionary and (data as Dictionary).get("icons") is Dictionary, "card_icons.json has an icons map")
	if not (data is Dictionary):
		return
	var icons: Dictionary = (data as Dictionary).get("icons", {})
	var missing: Array = []
	var seen: Dictionary = {}
	for id: Variant in icons:
		if seen.has(icons[id]):        # one card per picture is enough to know the file loads
			continue
		seen[icons[id]] = true
		if ModelIcons.site_icon(String(id)) == null:
			missing.append("%s (%s)" % [id, icons[id]])
	_check(missing.is_empty(), "every fowlist icon loads; not: %s" % [", ".join(missing)])
	var any_id: String = String(icons.keys()[0]) if not icons.is_empty() else ""
	if any_id != "":
		var tex: Texture2D = ModelIcons.get_icon(any_id, "T")
		_check(tex != null and tex.get_width() > 0, "get_icon gives the fowlist icon of %s" % any_id)
	# formations: a strip of the HQ / compulsory units' pictures, 18 px high, in the drop-downs
	var strips: int = 0
	var formations: Array = FormationDB.for_nation("Soviet")
	for f: FormationData in formations:
		var s: Texture2D = ModelIcons.formation_strip(f, 18, false, 0)
		if s != null:
			strips += 1
			_check(s.get_height() == 18 and s.get_width() >= 18, "formation strip of %s is 18 px high" % f.id)
	_check(formations.is_empty() or strips > 0, "Soviet formations get pictures (%d of %d)" % [strips, formations.size()])
	var opt: OptionButton = OptionButton.new()
	for f: FormationData in formations:
		UIUtil.add_formation_item(opt, f)
	_check(opt.item_count == formations.size(), "add_formation_item adds one entry per formation")
	opt.free()


func _test_card_images() -> void:
	var id: String = "SMOKE_TEST_CARD"
	CardImages.clear_image(id)
	_check(CardImages.get_texture(id) == null, "a card without a picture has no texture")
	var img: Image = Image.create_empty(900, 500, false, Image.FORMAT_RGBA8)
	img.fill(Color(0.8, 0.2, 0.2))
	var src: String = "user://smoke_picture.png"
	_check(img.save_png(src) == OK, "test picture written")
	_check(CardImages.set_image(id, src) == OK, "picture attached to a card")
	var tex: Texture2D = CardImages.get_texture(id)
	_check(tex != null and tex.get_width() == 900, "attached picture loads at full size")
	var thumb: Texture2D = CardImages.get_thumbnail(id)
	_check(thumb != null and thumb.get_width() == CardImages.thumb_width(), "thumbnail is shrunk")
	CardImages.clear_image(id)
	_check(CardImages.get_texture(id) == null, "picture removed again")
	# a file put in the folder by hand: found only after Reload pictures (forget_all), thumbnail made on a thread
	var by_hand: String = CardImages.save_dir().path_join(id + ".png")
	img.save_png(by_hand)
	_check(not CardImages.has_image(id), "a picture added by hand is not seen before Reload pictures")
	CardImages.forget_all()
	_check(CardImages.has_image(id), "Reload pictures finds a picture added by hand")
	_thumbs_got.clear()
	var got: Array = _thumbs_got
	var at_once: bool = CardImages.request_thumbnail(id, _got_thumbnail)   # a plain method: C# gets lambdas as null
	for i in 200:                                  # up to 2 s for the worker thread
		if CardImages.jobs_done():
			break
		OS.delay_msec(10)
	CardImages._collect()
	_check(not at_once and got.size() == 1 and got[0] != null and (got[0] as Texture2D).get_width() == CardImages.thumb_width(),
			"thumbnail made on a worker thread")
	CardImages.clear_image(id)
	_check(not CardImages.has_image(id), "picture added by hand removed again")
	DirAccess.remove_absolute(src)
	print("card pictures saved in: ", CardImages.save_dir())


## Export / import of the unit data and card pictures as .zip files (DataTransfer). Everything is written to
## user://smoke_transfer; nothing is imported into the real folders and nothing is reloaded.
func _test_data_transfer() -> void:
	var dir: String = "user://smoke_transfer"
	DirAccess.make_dir_recursive_absolute(dir)
	var zip: String = dir.path_join("data.zip")
	var files: Dictionary = DataTransfer.data_files()
	_check(files.has("data/ussr/ussr_units.json") and files.has("data/ussr/ussr_formation_data.json"),
			"unit data export lists the Soviet unit and formation files")
	_check(not files.has("data/rules/special_rules.json"), "unit data export leaves out the rule texts")
	var res: Dictionary = DataTransfer.export_data(zip)
	_check(res["error"] == "" and int(res["count"]) == files.size(), "unit data zip written (%d files)" % int(res["count"]))
	var read: Dictionary = DataTransfer.read_data_zip(zip)
	var got: Dictionary = read["files"]
	_check(read["error"] == "" and got.size() == files.size() and (read["skipped"] as Array).is_empty(),
			"unit data zip read back whole (%d files)" % got.size())
	var out: String = dir.path_join("imported")
	res = DataTransfer.import_data(got, out)
	var same: bool = FileAccess.get_file_as_string(out.path_join("ussr/ussr_units.json")) \
			== FileAccess.get_file_as_string("res://data/ussr/ussr_units.json")
	_check(res["error"] == "" and int(res["count"]) == got.size() and same, "unit data imported into a test folder unchanged")
	_check(DataTransfer.data_path_problem("ussr/ussr_units.json") == "" and DataTransfer.data_path_problem("nations.json") == "",
			"unit data paths accepted")
	_check(DataTransfer.data_path_problem("../ussr_units.json") != "" and DataTransfer.data_path_problem("ussr/us_units.json") != ""
			and DataTransfer.data_path_problem("ussr/ussr_units.exe") != "" and DataTransfer.data_path_problem("a/b/c_x.json") != "",
			"wrong unit data paths refused")
	_check(DataTransfer.prefix_of_file("ussr_custom_units.json") == "ussr" and DataTransfer.prefix_of_file("us_units.txt") == "us"
			and DataTransfer.prefix_of_file("us_formation_data.json") == "us", "nation prefix from a file name")

	# card pictures: a zip with one good picture, one broken one and a stray file
	var img: Image = Image.create_empty(40, 30, false, Image.FORMAT_RGBA8)
	img.fill(Color(0.2, 0.6, 0.2))
	var pics: String = dir.path_join("pictures.zip")
	var packer: ZIPPacker = ZIPPacker.new()
	_check(packer.open(pics) == OK, "test pictures zip opened")
	for entry: Array in [["card_images/SMOKE1.png", img.save_png_to_buffer()], ["card_images/SMOKE2.jpg", "no picture".to_utf8_buffer()],
			["readme.txt", "hello".to_utf8_buffer()]]:
		packer.start_file(entry[0])
		packer.write_file(entry[1])
		packer.close_file()
	packer.close()
	read = DataTransfer.read_images_zip(pics)
	got = read["files"]
	_check(got.size() == 1 and got.has("SMOKE1.png") and (read["skipped"] as Array).size() == 2,
			"pictures zip: the picture taken, the broken and stray files left out (%s / %s)" % [got.keys(), read["skipped"]])
	var img_dir: String = dir.path_join("images")
	res = DataTransfer.import_images(got, img_dir)
	var back: Image = Image.load_from_file(img_dir.path_join("SMOKE1.png"))
	_check(res["error"] == "" and back != null and back.get_width() == 40, "picture imported into a test folder")
	var exported: Dictionary = DataTransfer.image_files()
	res = DataTransfer.export_images(dir.path_join("all_pictures.zip"))
	_check((exported.is_empty() and res["error"] != "") or (res["error"] == "" and int(res["count"]) == exported.size()),
			"card pictures zip written (%d pictures)" % int(res["count"]))
	_remove_tree(dir)


## Printed cards: page layout (CardPrint), the PDF writer (PdfDocument), flags and emblems (PrintAssets, in
## user://smoke_print) and the text wrapping of CardFace. Drawing the faces needs a window, so it is not run here.
func _test_card_print() -> void:
	var pages: Array = CardPrint.layout(5, true, false, Vector2.ZERO)
	_check(pages.size() == 4 and (pages[0]["faces"] as Array).size() == 4 and (pages[3]["faces"] as Array).size() == 1,
			"print: 5 cards double-sided = pages of 4 fronts, each followed by its backs")
	for long_edge: bool in [false, true]:
		var lp: Array = CardPrint.layout(4, true, long_edge, Vector2.ZERO)
		var lined_up: bool = true
		for i in 4:
			var f: Dictionary = lp[0]["faces"][i]
			var b: Dictionary = lp[1]["faces"][i]
			var fr: Rect2 = f["rect"]
			var br: Rect2 = b["rect"]
			var want: Rect2 = fr
			if long_edge:
				want.position.y = CardDefs.PAGE_MM.y - fr.end.y
			else:
				want.position.x = CardDefs.PAGE_MM.x - fr.end.x
			lined_up = lined_up and int(f["card"]) == int(b["card"]) and not bool(f["back"]) and bool(b["back"]) \
					and br.is_equal_approx(want)
		_check(lined_up, "print: every back sits behind its front (sheet turned over its %s edge)" % ("long" if long_edge else "short"))
	var spots: Array = CardPrint.places()
	var gap_x: float = (spots[1] as Rect2).position.x - (spots[0] as Rect2).end.x
	var gap_y: float = (spots[2] as Rect2).position.y - (spots[0] as Rect2).end.y
	_check(is_equal_approx(gap_x, 5.0) and is_equal_approx(gap_y, 5.0) and is_equal_approx(CardDefs.BLEED_MM * 2.0, 5.0)
			and is_equal_approx(CardDefs.FACE_BLEED, CardDefs.BLEED_MM * 10.0)
			and Rect2(Vector2.ZERO, CardDefs.PAGE_MM).encloses((spots[3] as Rect2).grow(CardDefs.BLEED_MM)),
			"print: cards 5 mm apart, their flags reach 2.5 mm past the cut lines and meet, all on the page")
	# the back shift: backs move, fronts stay; as seen from the front the shift goes the way of the slider
	var unshifted: Array = CardPrint.layout(4, true, false, Vector2.ZERO)
	var shifted: Array = CardPrint.layout(4, true, false, CardPrint.back_shift(Vector2(1.0, 0.5), false))
	var fr0: Rect2 = unshifted[0]["faces"][0]["rect"]
	var b_plain: Rect2 = unshifted[1]["faces"][0]["rect"]
	var b_shift: Rect2 = shifted[1]["faces"][0]["rect"]
	_check((shifted[0]["faces"][0]["rect"] as Rect2).is_equal_approx(fr0)
			and is_equal_approx(b_shift.position.x - b_plain.position.x, -1.0) and is_equal_approx(b_shift.position.y - b_plain.position.y, 0.5),
			"print: the back shift moves only the backs (short edge: 1 mm right seen from the front = 1 mm left on the back page)")
	_check(CardPrint.back_shift(Vector2(1.0, 0.5), true).is_equal_approx(Vector2(1.0, -0.5)),
			"print: turned over the long edge, up / down swaps instead")
	var mark: Image = Image.create_empty(20, 10, false, Image.FORMAT_RGB8)
	mark.set_pixel(0, 0, Color.RED)
	_check(CardPrint.seen_from_front(mark, false).get_pixel(19, 0).r > 0.9 and CardPrint.seen_from_front(mark, true).get_pixel(0, 9).r > 0.9,
			"print: the back page seen through the sheet is mirrored along the edge it is turned over")
	var inside: bool = true
	var no_overlap: bool = true
	for p: Dictionary in pages + CardPrint.layout(3, false, false, Vector2.ZERO):
		var seen: Array = []
		for f: Dictionary in p["faces"]:
			var r: Rect2 = f["rect"]
			inside = inside and Rect2(Vector2.ZERO, p["size"]).encloses(r) and r.size.is_equal_approx(Vector2(110, 80))
			for o: Rect2 in seen:
				no_overlap = no_overlap and not o.intersects(r)
			seen.append(r)
	_check(inside and no_overlap, "print: every card is 11 x 8 cm, inside the A4 page, none overlapping")
	var single: Array = CardPrint.layout(3, false, false, Vector2.ZERO)
	_check(single.size() == 2 and (single[0]["size"] as Vector2).x > (single[0]["size"] as Vector2).y and (single[0]["faces"] as Array).size() == 4
			and (single[1]["faces"] as Array).size() == 2, "print: single-sided = landscape pages, 2 cards with front and back side by side")
	var us: Array = CardPrint.cards_of_nation("American")
	_check(us.size() > 10 and (us[0]["unit"] as UnitData).nation == "American",
			"print: every card of a nation (%d American)" % us.size())
	_check(CardPrint.render_problem() != "", "print: drawing cards headless is refused with a reason")

	# the cards of an army: one per card, plus transports with their own card
	var army: Army = Army.new()
	var carried: UnitData = null
	for u: UnitData in UnitDatabase.units.values():
		for o: UnitOption in u.options:
			for c in o.composition:
				if str((c as Dictionary).get("unit_id", "")) != "" and UnitDatabase.get_unit(StringName(str(c["unit_id"]))) != null:
					carried = u
		if carried != null:
			break
	if carried != null:
		var oi: int = 0
		for i in carried.options.size():
			for c in carried.options[i].composition:
				if str((c as Dictionary).get("unit_id", "")) != "":
					oi = i
		army.add_unit(carried.id, oi)
		army.add_unit(carried.id, oi)
		_check(CardPrint.cards_of(army, false).size() == 2 and CardPrint.cards_of(army, true).size() == 3,
				"print: one card per card (+ its transport card), or one per unit")
		# model list: two copies of the same size give twice its models
		var per_unit: int = 0
		for c in carried.options[oi].composition:
			per_unit += int((c as Dictionary).get("count", 1))
		var listed: int = 0
		for m: Dictionary in ArmyModelList.models(army):
			listed += int(m["count"])
		_check(listed == 2 * per_unit and ArmyModelList.text(army).contains("x "),
				"model list: %d models listed for two copies of %d" % [listed, per_unit])

	# model list: models added by upgrades
	var added: Array = ArmyModelList.upgrade_models("Add a PKM LMG team & BTR-D (TS159) for +1 point.")
	_check(added.size() == 2 and str(added[0]["name"]) == "PKM LMG team" and str(added[1]["name"]) == "BTR-D",
			"model list: 'Add a team & transport' adds both models")
	added = ArmyModelList.upgrade_models("Add 4x Pickup Trucks (TU183) for +1 point.")
	_check(added.size() == 1 and int(added[0]["count"]) == 4 and str(added[0]["name"]) == "Pickup Trucks",
			"model list: 'Add 4x ...' adds four models")
	_check(ArmyModelList.upgrade_models("Add AT-11 Sniper missile for +1 point.").is_empty()
			and ArmyModelList.upgrade_models("Add AT-11 Sniper missiles to all T-80 tanks for +1 point per tank.").is_empty(),
			"model list: weapon upgrades add no models")

	# PDF writer
	var img: Image = Image.create_empty(120, 87, false, Image.FORMAT_RGB8)
	img.fill(Color(0.3, 0.5, 0.2))
	var pdf: PdfDocument = PdfDocument.new()
	var im: int = pdf.add_jpeg(img.save_jpg_to_buffer(0.9), 120, 87)
	for i in 2:
		var p: int = pdf.add_page(595.276, 841.89)
		pdf.draw_image(p, im, 127.56, 500, 340.16, 246.61)
		pdf.stroke_rect(p, 127.56, 500, 340.16, 246.61, 0.6, 0.3)
	var bytes: PackedByteArray = pdf.to_bytes()
	for i in bytes.size():                     # the JPEG bytes: keep offsets, make them readable as text
		if bytes[i] == 0 or bytes[i] >= 128:
			bytes[i] = 63
	var text: String = bytes.get_string_from_ascii()
	_check(text.begins_with("%PDF-1.4") and text.contains("/Count 2") and text.strip_edges().ends_with("%%EOF"), "pdf: header, 2 pages, end marker")
	var sx: int = int(text.substr(text.rfind("startxref") + 10).split("\n")[0])
	var good: bool = text.substr(sx, 4) == "xref"
	var xlines: PackedStringArray = text.substr(sx).split("\n")
	var n: int = int(xlines[1].split(" ")[1])
	for i in range(1, n):
		var off: int = int(xlines[2 + i].substr(0, 10))
		good = good and text.substr(off, ("%d 0 obj" % i).length()) == "%d 0 obj" % i
	_check(good and n == 1 + 2 + 1 + 4, "pdf: the cross-reference table points at every object")
	_check(text.count("/Im0 Do") == 2 and text.count(" re S") == 2 and not text.contains("/Length 0 >>"),
			"pdf: every page draws its picture and cut line (pages were white when this was empty)")
	_check(PdfDocument._n(12.5) == "12.5" and PdfDocument._n(3.0) == "3" and PdfDocument._n(0.0001) == "0", "pdf: numbers written plainly")

	# flags and emblems
	var dir: String = "user://smoke_print"
	PrintAssets.set_dir_override(dir)
	PrintAssets.forget_loaded()
	var pic: String = "user://smoke_print_pic.png"
	img.save_png(pic)
	_check(PrintAssets.flag_texture("American") == null and PrintAssets.set_flag("American", pic) == ""
			and PrintAssets.flag_texture("American") != null, "print assets: a flag is stored and found")
	var e1: Dictionary = PrintAssets.add_emblem("American", pic, "Army")
	var e2: Dictionary = PrintAssets.add_emblem("American", pic, "Army")
	var svg_path: String = "user://smoke_print_star.svg"
	var svg: FileAccess = FileAccess.open(svg_path, FileAccess.WRITE)
	svg.store_string('<svg xmlns="http://www.w3.org/2000/svg" width="40" height="20" viewBox="0 0 40 20">'
			+ '<circle cx="10" cy="10" r="9" fill="white"/><polygon points="30,1 33,19 25,7 37,7 27,19" fill="#fff"/></svg>')
	svg.close()
	var vec: Dictionary = PrintAssets.add_emblem("American", svg_path, "Navy")
	var vec_tex: Texture2D = PrintAssets.emblem_texture("American", "Navy")
	_check(str(vec["error"]) == "" and vec_tex != null and absi(vec_tex.get_width() - PrintAssets.svg_side()) <= 16 and absi(vec_tex.get_height() - PrintAssets.svg_side() / 2) <= 16,
			"print assets: an SVG emblem is drawn sharp (%s)" % [vec_tex.get_size() if vec_tex != null else vec])
	PrintAssets.remove_emblem("American", "Navy")
	# files put in the folders by hand, named after the nation (name / prefix), SVG straight from the folder
	PrintAssets.clear_flag("American")                  # the flag set above (flags/us.png) would be found first
	DirAccess.copy_absolute(svg_path, dir.path_join("emblems").path_join("American.svg"))
	DirAccess.make_dir_recursive_absolute(dir.path_join("flags"))
	DirAccess.copy_absolute(pic, dir.path_join("flags").path_join("U-S.png"))
	PrintAssets.forget_loaded()
	var hand: Texture2D = PrintAssets.emblem_texture("American", "American")
	_check(PrintAssets.emblems("American").has("American") and hand != null and absi(hand.get_width() - PrintAssets.svg_side()) <= 16,
			"print assets: an SVG put in assets/emblems by hand, named after the nation, is found and drawn sharp")
	_check(PrintAssets.flag_texture("American") != null and PrintAssets.flag_path("American").get_file() == "U-S.png",
			"print assets: a flag put in assets/flags by hand, named after the nation prefix, is found")
	PrintAssets.remove_emblem("American", "American")
	DirAccess.remove_absolute(dir.path_join("flags").path_join("U-S.png"))
	PrintAssets.forget_loaded()
	PrintAssets.set_flag("American", pic)                # back for the card face checks below
	DirAccess.remove_absolute(svg_path)
	var bad_svg: String = "user://smoke_print_bad.svg"
	var bf: FileAccess = FileAccess.open(bad_svg, FileAccess.WRITE)
	bf.store_string("not an svg")
	bf.close()
	_check(str(PrintAssets.add_emblem("American", bad_svg, "")["error"]) != "", "print assets: a broken SVG is refused with a reason")
	DirAccess.remove_absolute(bad_svg)
	_check(str(e1["name"]) == "Army" and str(e2["name"]) == "Army-2" and PrintAssets.emblems("American").size() == 2,
			"print assets: several emblems per nation, names kept apart (%s, %s, %s)" % [e1, e2, PrintAssets.emblems("American")])
	var a10: UnitData = UnitDatabase.get_unit(&"TU112")
	if a10 != null:
		_check(PrintAssets.emblem_for(a10) == "Army", "print assets: the first emblem is the default")
		PrintAssets.set_default_emblem("American", "Army-2")
		_check(PrintAssets.emblem_for(a10) == "Army-2", "print assets: another default emblem")
		PrintAssets.set_card_choice("TU112", "Army")
		PrintAssets.forget_loaded()
		_check(PrintAssets.emblem_for(a10) == "Army", "print assets: a card's own emblem is kept (also after reloading)")
		PrintAssets.remove_emblem("American", "Army")
		_check(PrintAssets.emblem_for(a10) == "Army-2" and PrintAssets.emblems("American").size() == 1,
				"print assets: removing an emblem falls back to the default")
		var plain: Dictionary = PrintAssets.picture_layout("TU112")
		PrintAssets.set_picture_layout("TU112", 0.75, 40.4, -20.0)
		PrintAssets.forget_loaded()
		var lay: Dictionary = PrintAssets.picture_layout("TU112")
		_check(is_equal_approx(float(plain["scale"]), 1.0) and is_equal_approx(float(lay["scale"]), 0.75)
				and is_equal_approx(float(lay["x"]), 40.0) and is_equal_approx(float(lay["y"]), -20.0),
				"print assets: a card's picture size and place are kept (also after reloading)")
		var moved: CardFace = CardFace.new().setup(a10, false)
		_check(is_equal_approx(moved.picture_scale, 0.75) and moved.picture_offset.is_equal_approx(Vector2(40, -20)),
				"card face: uses the card's picture size and place")
		moved.free()
		PrintAssets.set_picture_layout("TU112", 1.0, 0.0, 0.0)
		_check(not FileAccess.get_file_as_string(dir.path_join(PrintAssets.choices_file())).contains("\"pictures\": {\n    \"TU112\""),
				"print assets: back to the default removes the card's entry")
		var review: CardReviewDialog = CardReviewDialog.open(self, [{"unit": a10}], [UIUtil.check("x", true)], Callable())
		review._size.value = 1.4
		review._close()
		_check(is_equal_approx(float(PrintAssets.picture_layout("TU112")["scale"]), 1.4), "review window: the size slider is saved for the card")
		PrintAssets.set_picture_layout("TU112", 1.0, 0.0, 0.0)
		var face: CardFace = CardFace.new().setup(a10, true)
		_check(face.flag != null and face.emblem != null and face.size == CardDefs.FACE_SIZE, "card face: gets the flag and the emblem")
		face.free()
		var rules: Array = CardFace.card_rules(a10)
		_check(rules.has("HEAT") and rules.has("One Shot") and (not RulesDB.has("Strike Aircraft", "") or rules.has("Strike Aircraft")),
				"card face: the back lists the card's and its weapons' rules (%s)" % ", ".join(rules))
	PrintAssets.clear_flag("American")
	_check(PrintAssets.flag_texture("American") == null, "print assets: flag removed")
	PrintAssets.set_dir_override("")
	PrintAssets.forget_loaded()
	DirAccess.remove_absolute(pic)
	_remove_tree(dir)

	# text wrapping
	var f: Font = CardFace.font("regular")
	var lines: Array = CardFace.wrap_runs([["Brutal:", CardFace.font("bold_italic"), Color.BLACK],
			[" Infantry and Unarmoured Tank Teams re-roll successful Saves against Brutal Weapons.", f, Color.BLACK]], 300, 20)
	var fits: bool = lines.size() > 1
	var words: int = 0
	for line: Array in lines:
		for item: Array in line:
			words += 1
		var last: Array = line[line.size() - 1]
		fits = fits and float(last[0]) + (last[2] as Font).get_string_size(String(last[1]), HORIZONTAL_ALIGNMENT_LEFT, -1, 20).x <= 300.5
	_check(fits and words == 12, "card face: rule text wraps inside its box without losing words")
	_check(CardFace.first_sentence("One. Two.") == "One." and CardFace.save_title(a10 if a10 != null else UnitData.new()) != "",
			"card face: short rule text and save title")


func _remove_tree(path: String) -> void:
	for sub in DirAccess.get_directories_at(path):
		_remove_tree(path.path_join(sub))
	for file in DirAccess.get_files_at(path):
		DirAccess.remove_absolute(path.path_join(file))
	DirAccess.remove_absolute(path)


func _test_rules() -> void:
	_check(RulesDB.count() >= 100, "special rules loaded from the PDF data (%d)" % RulesDB.count())
	_check(RulesDB.has("Brutal", ""), "Brutal has a description")
	_check(RulesDB.has("Assault +1", "Soviet") and RulesDB.has("Assault 5+", "American"), "Assault +1 / 5+ find 'Assault #'")
	_check(RulesDB.has("Passengers 2", "Soviet"), "Passengers 2 finds 'Passengers #'")
	_check(RulesDB.has("ERA", "Soviet"), "ERA finds 'ERA Armour'")
	_check(RulesDB.has("Advanced Stabiliser", ""), "Advanced Stabiliser finds 'Advanced Stabilisers'")
	_check(RulesDB.has("Infra-Red (IR)", "") and RulesDB.has("Appliqué Armour", "American"), "brackets and accents are ignored")
	_check(not RulesDB.has("No Such Rule 123", ""), "an unknown rule is reported as unknown")
	_check(RulesDB.describe_bbcode("No Such Rule 123", "").contains("extra_rules.json"), "unknown rule text says how to add one")
	var unresolved: Dictionary = {}
	var seen: int = 0
	for u: UnitData in UnitDatabase.units.values():
		var names: Array = Array(u.special_rules)
		for w: WeaponData in u.weapons:
			names.append_array(Array(w.rules))
		for n in names:
			seen += 1
			var text: String = RulesDB.describe_bbcode(String(n), u.nation)
			_check(text.length() > 30, "rule text for %s on %s" % [n, u.id])
			if not RulesDB.has(String(n), u.nation):
				unresolved[String(n)] = true
		_check(RulesDB.summary_bbcode(u, u.weapons[0] if not u.weapons.is_empty() else null).length() > 5, "rule summary for %s" % u.id)
	var missing: Array = unresolved.keys()
	missing.sort()
	print("rule names on cards: %d uses, %d without a description: %s" % [seen, missing.size(), ", ".join(PackedStringArray(missing))])
	# the pop-up itself (opened on this node, then closed again)
	_check(RulePopup.handle_meta("rule|Brutal|", self), "rule link opens the pop-up")
	_check(not RulePopup.handle_meta("https://example.com", self), "other links are ignored")
	for c in get_children():
		if c is AcceptDialog:
			c.queue_free()
	_test_rule_library()


## The Special rules section: list of every rule, search by name / inside the texts, every national version shown.
func _test_rule_library() -> void:
	var lib: RuleLibrary = load(RuleLibrary.SCENE_PATH).instantiate()
	add_child(lib)
	var all_n: int = RulesDB.names().size()
	_check(lib.shown_names().size() == all_n and all_n > 50, "rule library: lists every rule (%d)" % all_n)
	_check(lib.shown_text().contains("Rule library"), "rule library: opens with what it is for")
	# core rules (data/rules/core_rules.json): nested menus + search
	var n_core: int = CoreRulesDB.count()
	_check(n_core > 100 and lib.shown_topics().size() == n_core, "rule library: lists every core rule topic (%d)" % n_core)
	var empty_topics: Array = CoreRulesDB.all_topics().filter(func(t: Dictionary) -> bool:
		return String(t["text"]) == "" and (t["children"] as Array).is_empty())
	_check(empty_topics.is_empty(), "core rules: every topic has a text or sub-topics (%d empty)" % empty_topics.size())
	_check(lib.select_topic("shooting/saves/armour-save") and lib.shown_text().contains("Anti-tank")
			and lib.shown_text().contains("Rulebook, page 46"), "rule library: a core rule shows its text and page")
	_check(lib.select_topic("terrain/terrain-features") and lib.shown_text().contains("Bulletproof Cover")
			and lib.shown_text().contains("Lakes, ponds, swamps"), "rule library: the terrain features show as a table")
	_check(CoreRulesDB.search_text("terrain/terrain-features").contains("high embankments"),
			"core rules: table cells are searched")
	_check(lib.select_menu("Artillery") and lib.shown_text().contains("Ranging In"),
			"rule library: clicking a menu lists what is inside it")
	lib.search("bogged", false)
	_check(lib.shown_topics().has("movement/difficult-going-and-bogged-down") and lib.shown_topics().size() < n_core,
			"rule library: search finds the Bogged Down rule (%d topics)" % lib.shown_topics().size())
	lib.search("artillery", false)
	var arty: int = CoreRulesDB.all_topics().filter(func(t: Dictionary) -> bool:
		return String(t["id"]).begins_with("artillery")).size()
	_check(lib.shown_topics().filter(func(id: String) -> bool: return id.begins_with("artillery")).size() == arty,
			"rule library: a matching chapter shows everything inside it (%d)" % arty)
	lib.search("6 followed by 5+", true)
	_check(lib.shown_topics().has("shooting/roll-to-hit/targets-needing-7-or-more"),
			"rule library: searching the texts finds a core rule")
	lib.search("", false, true)
	_check(lib.shown_topics().has("shooting/roll-to-hit/score-to-hit") and not lib.shown_topics().has("morale/unit-morale"),
			"rule library: 'Only rules the program applies' keeps played core rules only")
	lib.search("", false)
	lib.search("brut")
	_check(lib.shown_names().has("Brutal") and lib.shown_names().size() < all_n, "rule library: search by name finds Brutal")
	_check(lib.select_rule("Brutal") and lib.shown_text().contains("Brutal") and lib.shown_text().length() > 60,
			"rule library: a click shows the explanation")
	lib.search("appliqu")
	_check(lib.shown_names().any(func(n: String) -> bool: return RulesDB.make_key(n) == "applique armour"),
			"rule library: accents are ignored when searching")
	var multi: String = ""
	for n: String in RulesDB.names():
		if RulesDB.versions(n).size() > 1:
			multi = n
			break
	if multi != "":
		lib.search(multi)
		lib.select_rule(multi)
		var ver: int = RulesDB.versions(multi).size()
		_check(lib.shown_text().contains("%d versions" % ver), "rule library: %s shows all %d versions" % [multi, ver])
	lib.search("zzqx no such rule")
	_check(lib.shown_names().is_empty(), "rule library: nonsense finds nothing")
	var words: PackedStringArray = String((RulesDB.versions("Brutal")[0] as Dictionary)["text"]).split(" ", false)
	var phrase: String = " ".join(words.slice(0, mini(4, words.size())))      # words of Brutal's text, not its name
	lib.search(phrase, false)
	var by_name: bool = lib.shown_names().has("Brutal")
	lib.search(phrase, true)
	_check(not by_name and lib.shown_names().has("Brutal"), "rule library: searching the texts finds '%s' in Brutal" % phrase)
	lib.search("smoke", false)
	var n_name: int = lib.shown_names().size()
	lib.search("smoke", true)
	_check(lib.shown_names().size() >= n_name, "rule library: searching the texts never finds fewer (%d >= %d)" % [lib.shown_names().size(), n_name])
	# where the code applies a rule (RuleCode)
	var heat: Array = RuleCode.refs("HEAT")
	_check(heat.any(func(r: Dictionary) -> bool: return String(r["path"]).ends_with("rules/CombatRolls.cs") and not bool(r["test"])),
			"rule code: HEAT is found in CombatRolls.cs (%d places)" % heat.size())
	_check(RuleCode.refs("Advanced Stabilisers").size() > 0 or RuleCode.refs("Advanced Stabiliser").size() > 0,
			"rule code: the card spelling 'Advanced Stabiliser' meets the PDF's rule name")
	var bad_line: bool = false
	for r: Dictionary in heat:
		var lines: PackedStringArray = FileAccess.get_file_as_string(String(r["path"])).split("\n")
		if int(r["line"]) < 1 or int(r["line"]) > lines.size() or not lines[int(r["line"]) - 1].contains("HEAT"):
			bad_line = true
	_check(not bad_line, "rule code: every HEAT place points at a line naming HEAT")
	lib.search("heat")
	lib.select_rule("HEAT")
	_check(lib.shown_text().contains("In the program's code") and lib.shown_text().contains("csharp/rules/CombatRolls.cs:"),
			"rule library: HEAT lists its places in the code")
	lib.search("", false, true)
	var applied: int = lib.shown_names().size()
	_check(applied > 10 and applied < all_n and lib.shown_names().has("HEAT"),
			"rule library: 'Only rules the program applies' lists %d of %d" % [applied, all_n])
	var unused: String = ""
	for n: String in RulesDB.names():
		if RuleCode.refs(n).is_empty():
			unused = n
			break
	if unused != "":
		lib.search(unused)
		lib.select_rule(unused)
		_check(lib.shown_text().contains("only described here"), "rule library: %s says the program does not apply it" % unused)
	lib.search("")
	lib.show_intro()
	_check(lib.shown_text().contains("Rule library"), "rule library: shows its purpose again")
	lib.queue_free()


func _test_army_screens() -> void:
	_check(AppTheme.build() != null, "theme builds")
	ArmyManager.set_player_count(3)
	_check(ArmyManager.roster.size() == 3, "three players in the roster")
	ArmyManager.set_player_count(2)
	_check(ArmyManager.roster.size() == 2, "roster shrinks to two players")
	ArmyManager.set_player_count(3)
	var nations: Array = UnitDatabase.get_nations()
	var army: Army = ArmyManager.roster[0]
	army.nation = String(nations[0])
	army.army_name = "Test army"
	army.points_limit = 500
	var pool: Array = UnitDatabase.query(army.nation, -1, false)
	var u: UnitData = pool[0]
	army.add_unit(u.id, 0)
	army.add_unit(u.id, 0)
	army.add_unit(u.id, 0)
	var other: UnitData = pool[pool.size() - 1]
	army.add_unit(other.id, 0)
	_check(army.entries.size() == 4, "army has four entries")
	_check(army.groups().size() == (1 if other.id == u.id else 2), "repeated units are one group")
	_check(army.count_of(u.id, 0) == (4 if other.id == u.id else 3), "count of a repeated unit")
	var counts: Array = army.category_counts()
	_check(int(counts[0]) + int(counts[1]) + int(counts[2]) == 4, "unit types add up to the number of units")
	_check(army.total_models() > 0, "army has models")
	var block: PlayerBlock = PlayerBlock.make(0, army)
	_check(block.get_child_count() > 0, "player block is built")
	block.free()

	var builder: ArmyBuilderScreen = ArmyBuilderScreen.make()
	add_child(builder)
	var players: int = ArmyManager.roster.size()
	builder._on_add_player()
	_check(ArmyManager.roster.size() == players + 1, "plus button adds a player")
	builder._on_remove_player()
	_check(ArmyManager.roster.size() == players, "minus button removes a player")
	var editor: ArmyEditor = ArmyEditor.make()
	add_child(editor)
	army.entries.clear()
	editor.open_player(0)
	var multi: UnitData = null
	for c: UnitData in pool:
		if c.options.size() >= 1 and not c.is_attachment:
			multi = c
			break
	editor._add(multi, 0, 3)
	_check(army.count_of(multi.id, 0) == 3, "editor adds three copies")
	var key: String = "%s|%d" % [multi.id, 0]
	editor._on_remove_toggled(true)
	editor._on_tile_clicked(multi, key)
	editor._on_tile_clicked(multi, key)
	editor._on_tile_right_clicked(multi, key)
	editor._on_tile_clicked(multi, key)
	editor._on_accept()
	_check(army.count_of(multi.id, 0) == 1, "remove mode removed the two marked copies")
	editor._on_army_card_returned({"kind": "army", "unit_id": multi.id, "option_index": 0})
	_check(army.entries.is_empty(), "dragging a card back removes a copy")
	editor._add(multi, 0, 2)
	editor._on_clear()
	_check(army.entries.is_empty(), "clear army empties the list")
	_test_upgrades(army, editor)
	editor.queue_free()
	builder.queue_free()
	for c in get_children():
		if c is AcceptDialog:
			c.queue_free()
	ArmyManager.roster.clear()


## Upgrades are ticked with check boxes, cost points, and make a different card from the plain unit.
func _test_upgrades(army: Army, editor: ArmyEditor) -> void:
	var paid: UnitData = null
	var idx: int = -1
	for c: UnitData in UnitDatabase.units.values():
		if c.options.is_empty():
			continue
		for i in c.upgrades.size():
			if int((c.upgrades[i] as Dictionary).get("cost", 0)) > 0:
				paid = c
				idx = i
				break
		if paid != null:
			break
	if paid == null:
		_check(false, "some unit has a paid upgrade")
		return
	var base: int = paid.options[0].cost(ArmyManager.use_dynamic_points)
	var cost: int = paid.upgrade_cost(idx, 1, paid.options[0])
	var dlg: UnitEditDialog = UnitEditDialog.make().setup(paid, 0, {}, 1, true)
	add_child(dlg)
	_check(dlg.price_each() == base, "card window: price without upgrades is the size price")
	dlg._sheet._up_checks[idx].button_pressed = true
	var ticked: Dictionary = dlg.chosen_upgrades()
	_check(ticked.has(idx), "card window: ticked upgrade is returned")
	_check(dlg.price_each() == base + paid.upgrade_cost(idx, int(ticked[idx]), paid.options[0]), "card window: ticked upgrade adds its points")
	dlg.queue_free()
	var keep_limit: bool = AppSettings.limit_units()
	AppSettings.set_limit_units(false, false)          # copies and upgrades are tested here, not the limits
	army.entries.clear()
	editor._add(paid, 0, 1)
	editor._add(paid, 0, 2, {idx: 1})
	_check(army.groups().size() == 2, "same unit with and without upgrade are two cards")
	_check(army.count_of(paid.id, 0, {idx: 1}) == 2 and army.count_of(paid.id, 0) == 1, "count by upgrade choice")
	_check(army.total_points() == base + 2 * (base + cost), "army total includes upgrade points (%d)" % army.total_points())
	editor._on_unit_applied(0, {}, 3, paid, ArmyEntry.make_key(paid.id, 0, {idx: 1}))
	_check(army.count_of(paid.id, 0) == 4 and army.count_of(paid.id, 0, {idx: 1}) == 0, "editing a card replaces it (3 copies, no upgrade)")
	# with limits on, an edit past max_copies is refused and the card stays as it was
	army.entries.clear()
	AppSettings.set_limit_units(true, false)
	editor._add(paid, 0, 1, {idx: 1})
	editor._on_unit_applied(0, {}, paid.max_copies + 1, paid, ArmyEntry.make_key(paid.id, 0, {idx: 1}))
	_check(army.count_of(paid.id, 0, {idx: 1}) == 1 and army.count_of(paid.id, 0) == 0, "limits: an edit past max_copies is refused, the card is kept")
	AppSettings.set_limit_units(keep_limit, false)
	army.entries.clear()
	editor._add(paid, 0, 1, {idx: 1})
	_check(army.remove_copies(paid.id, 0, 5, {idx: 1}) == 1 and army.entries.is_empty(), "remove only the upgraded copies")
	army.entries.clear()
	editor._refresh()
	for c in get_children():
		if c is AcceptDialog:
			c.queue_free()


## Cards of the original unit files only: the cards and nations the user makes in the program (custom files) must not
## change the random battle (a different army once sent it down a path that flooded the log and crashed Godot).
func _base_pool(nation: String) -> Array:
	var out: Array = []
	for u: UnitData in UnitDatabase.query(nation, -1, false):
		var id: String = String(u.id)
		if UnitDatabase.has_original(id) and not UnitDatabase.is_custom(id):
			out.append(u)
	return out


## The nations of the random battle: the first eight nations only, so nations fetched later (tools/fetch_fowlist.py)
## do not change the battle (see _base_pool).
const BATTLE_NATIONS: Array[String] = ["American", "Belgian", "British", "EastGerman", "Israeli", "Soviet", "Swedish",
		"WestGerman"]


func _base_nations() -> Array[String]:
	var out: Array[String] = []
	for n in UnitDatabase.get_nations():
		if BATTLE_NATIONS.has(n) and not _base_pool(n).is_empty():
			out.append(n)
	return out


## Alternating activations (BattleState.activation_mode): one unit at a time, players alternate, HQ units last,
## a player with nothing left is passed over, the round ends when every unit has acted; the battle screen's picker.
func _test_activations() -> void:
	ArmyManager.clear()
	var nations: Array[String] = _base_nations()
	_make_army(0, nations[0], 4)
	_make_army(1, nations[1 % nations.size()], 2)
	var army0: Army = ArmyManager.armies.get(0)
	for d: UnitData in UnitDatabase.query(nations[0], -1, false):
		if d.is_hq() and not d.options.is_empty():
			army0.add_unit(d.id, 0)
			break
	var st: BattleState = BattleState.new()
	st.activation_mode = true
	st.setup(["P1", "P2"], [0, 1])
	st.next_phase()
	_check(st.round_number == 1 and st.active_unit == null and st.active_player == 0, "activations: round 1 starts with player 1 choosing a unit")
	_check(st.friendly_living().is_empty() and st.skip_reason(BattleDefs.Phase.STARTING) == "", "activations: nothing acts before a unit is chosen")
	var total: int = st.waiting_units(0).size() + st.waiting_units(1).size()
	var hq: UnitInstance = null
	for u: UnitInstance in st.waiting_units(0):
		if u.data.is_hq():
			hq = u
	if hq != null and st.waiting_units(0).size() > 1:
		_check(st.activation_problem(hq) != "", "activations: an HQ unit cannot act before the other units of its army")
	else:
		print("activations: HQ rule not tested (no HQ card in %s)" % nations[0])
	var acts: int = 0
	var alternates: bool = true
	var hq_early: bool = false
	var only_unit: bool = true
	var last: int = -1
	var guard: int = 0
	while st.round_number == 1 and guard < 400:
		guard += 1
		if st.active_unit != null:
			st.advance()
			continue
		var p: int = st.active_player
		if last >= 0 and p == last and not st.waiting_units(1 - last).is_empty():
			alternates = false
		var picked: UnitInstance = null
		for u: UnitInstance in st.waiting_units(p):
			if st.activation_problem(u) == "":
				picked = u
				break
		if picked == null:
			break
		if picked.data.is_hq():
			for o: UnitInstance in st.waiting_units(p):
				if not o.data.is_hq():
					hq_early = true
		if not st.activate(picked):
			break
		for f: UnitInstance in st.friendly_living():
			if f != picked and f.transport_of != picked:
				only_unit = false
		for e: UnitInstance in st.enemy_living():
			if e.owner_id == p:
				only_unit = false
		st.skip_empty_steps()
		acts += 1
		last = p
	_check(acts == total and st.round_number == 2, "activations: every unit acted once, then round 2 began (%d of %d)" % [acts, total])
	_check(alternates, "activations: the players alternate while both have units left")
	_check(not hq_early, "activations: HQ units act last")
	_check(only_unit, "activations: only the chosen unit (and its transports) acts")
	_check(st.active_unit == null and st.activated.is_empty() and st.active_player == 0, "activations: round 2 starts with player 1 choosing again")
	# the battle screen: a picker while choosing, the Next button disabled until a unit is chosen
	var scr: BattleScreen = BattleScreen.make()
	add_child(scr)
	scr.start(st)
	_check(scr._next_btn.disabled and scr._step_holder.get_child_count() > 0, "activations: the battle screen asks for a unit")
	for u: UnitInstance in st.waiting_units(0):
		if st.activate(u):
			break
	_check(not scr._next_btn.disabled and st.active_unit != null, "activations: Next step works once a unit acts")
	scr.queue_free()


func _make_army(p: int, nation: String, n: int) -> void:
	var army: Army = Army.new()
	army.army_name = "%s army" % nation
	var pool: Array = _base_pool(nation)
	for i in n:
		var u: UnitData = pool[randi() % pool.size()]
		army.add_unit(u.id, randi() % u.options.size())
	ArmyManager.register_army(p, army)


func _test_battle() -> BattleState:
	var nations: Array[String] = _base_nations()
	# team bookkeeping for every layout: 2v2, 3v1, 2v1, 1v1v1, 2v1v1, free-for-all
	for layout in [[0, 1], [0, 0, 1, 1], [0, 0, 0, 1], [0, 0, 1], [0, 1, 2], [0, 0, 1, 2], [0, 1, 2, 3], [1, 3, 1]]:
		var teams: Array = layout
		ArmyManager.clear()
		var names: Array = []
		for p in teams.size():
			_make_army(p, nations[randi() % nations.size()], 3)
			names.append("P%d" % (p + 1))
		var st: BattleState = BattleState.new()
		st.setup(names, teams)
		var distinct: Dictionary = {}
		for t in teams:
			distinct[t] = true
		_check(st.turn_order.size() == distinct.size(), "layout %s: one turn per team" % str(teams))
		var all_units: int = 0
		for list in st.units:
			all_units += (list as Array).size()
		_check(all_units >= 3 * teams.size() and st.friendly_living().size() + st.enemy_living().size() == all_units, "layout %s: every unit is friend or enemy" % str(teams))
		for u: UnitInstance in st.enemy_living():
			_check(st.are_enemies(u.owner_id, int(st.active_players()[0])), "layout %s: enemies are in another team" % str(teams))
		_check(st.in_setup(), "layout %s: the battle starts with round 0" % str(teams))
		st.next_phase()
		_check(st.round_number == 1 and st.phase == BattleDefs.Phase.STARTING, "layout %s: round 1 follows round 0" % str(teams))
		var first: int = st.active_team()
		for i in 5 * st.turn_order.size():
			st.next_phase()
		_check(st.active_team() == first and st.round_number == 2, "layout %s: round 2 starts with the first team again" % str(teams))
	_check(ArmyBuilderScreen.battle_problem([0], [0]) != "", "one player cannot fight")

	# a full 2v2 battle with random actions
	ArmyManager.clear()
	for p in 4:
		_make_army(p, nations[randi() % nations.size()], 6)
	ArmyManager.battle_teams = [0, 1, 0, 1]
	var state: BattleState = BattleState.new()
	state.setup(["Alpha", "Bravo", "Charlie", "Delta"], ArmyManager.battle_teams)
	_check(state.units.size() == 4 and state.units[3].size() >= 6, "four armies were created")
	_test_models(state)
	await _test_setup_round(state)
	state.next_phase()                             # round 0 -> round 1
	_test_model_movement(state)
	await _test_model_shooting(state)
	await _test_model_artillery(state)
	await _test_model_assault(state)
	var shots: int = 0
	for turn in 6:                                 # three full rounds
		for phase in 5:
			for u: UnitInstance in state.friendly_living():
				match state.phase:
					BattleDefs.Phase.MOVEMENT:
						u.move_mode = randi() % 5
						u.move_distance = randi() % 40
						await TYRules.cross_test(u)
					BattleDefs.Phase.SHOOTING:
						shots += await _random_shot(state, u)
					BattleDefs.Phase.ARTILLERY:
						await _random_bombardment(state, u)
					BattleDefs.Phase.ASSAULT:
						await _random_assault(state, u)
			state.next_phase()
	print("random shots that were legal: %d, log lines: %d" % [shots, state.log_history.size()])
	for p in state.player_count():
		for u: UnitInstance in state.units[p]:
			_check(u.alive_teams().size() <= u.total_teams(), "team counts of %s" % u.label)
	return state


## Models: unique codes, weapons per model, riding in and on vehicles.
func _test_models(state: BattleState) -> void:
	_check(BattleState.unit_letters(0) == "A" and BattleState.unit_letters(25) == "Z" and BattleState.unit_letters(26) == "AA", "unit letters A..Z, AA")
	var codes: Dictionary = {}
	var models: int = 0
	for list in state.units:
		for u: UnitInstance in list:
			_check(u.code != "" and u.label.contains(u.code), "%s has a unit code" % u.label)
			_check("ITACHP".contains(BattleState.type_letter(u)), "%s has a type letter" % u.label)
			_check(u.is_air() == (BattleState.type_letter(u) in ["H", "P"]), "%s: H and P are the aircraft" % u.label)
			for i in u.teams.size():
				var m: TeamState = u.teams[i]
				models += 1
				codes[m.code] = true
				_check(m.code == "%s%d" % [u.code, i + 1], "model code %s" % m.code)
				for wi in m.weapons:
					_check(int(wi) >= 0 and int(wi) < u.data.weapons.size(), "weapons of %s exist" % m.code)
			for wi in u.data.weapons.size():
				_check(TYRules.default_teams_for_weapon(u, u.data.weapons[wi]) <= u.teams.size(), "models firing weapon %d of %s" % [wi, u.label])
	_check(codes.size() == models, "every model has its own code (%d models)" % models)
	_check(state.find_model(String(codes.keys()[0])) != null, "a model is found by its code")
	# every card: each kind of model gets weapons, and what is specified by hand is used
	for c: UnitData in UnitDatabase.units.values():
		for kind in ModelWeapons.kinds(c):
			var w: Array = ModelWeapons.weapons_for(c, kind)
			_check(c.weapons.is_empty() or not w.is_empty(), "%s / %s fires something" % [c.id, kind])
	var card: UnitData = null
	for c: UnitData in UnitDatabase.units.values():
		if c.weapons.size() >= 2:
			card = c
			break
	var kind0: String = ModelWeapons.kinds(card)[0]
	ModelWeapons.set_override(card, kind0, [1])
	_check(ModelWeapons.weapons_for(card, kind0) == [1], "weapons specified by hand are used")
	var wd: ModelWeaponsDialog = ModelWeaponsDialog.make().setup(card)
	_check(wd.chosen(kind0) == [1], "weapons window shows what was specified")
	wd.free()
	ModelWeapons.clear_override(card)
	_check(not ModelWeapons.has_override(card, kind0), "back to the automatic guess")
	# riding: inside up to the card's Passengers, on top up to 3
	var foot: Array = []
	var carrier: TeamState = null
	for u: UnitInstance in state.units[0]:
		foot.append_array(u.foot_teams())
		for m in u.teams:
			if m.is_vehicle and not m.is_aircraft and carrier == null:
				carrier = m
	if carrier != null and foot.size() >= 1:
		var inside: int = 0
		var on_top: int = 0
		for m: TeamState in foot:
			if state.mount(m, carrier, false):
				inside += 1
			elif state.mount(m, carrier, true):
				on_top += 1
		_check(inside <= carrier.capacity and on_top <= UnitDefs.RIDERS_ON_TOP, "vehicle carries %d inside, %d on top" % [inside, on_top])
		_check(inside == mini(carrier.capacity, foot.size()), "inside places are filled first")
		for m: TeamState in foot:
			state.mount(m, null)
		_check(state.passengers(carrier, false).is_empty() and state.passengers(carrier, true).is_empty(), "everybody got out")
	else:
		print("  (no ground vehicle + infantry in the random army: riding not tested)")


## Round 0: the screen shows the set-up panel; dropping infantry on a carrier mounts it.
func _test_setup_round(state: BattleState) -> void:
	var screen: BattleScreen = BattleScreen.make()
	add_child(screen)
	screen.start(state)
	var panel: DeployPanel = null
	for c in screen._step_holder.get_children():
		if c is DeployPanel:
			panel = c
	_check(panel != null, "round 0 shows the set-up panel")
	if panel != null:
		for p in state.player_count():
			var foot: TeamState = null
			var carrier: TeamState = null
			for u: UnitInstance in state.units[p]:
				for m in u.teams:
					if m.is_vehicle and not m.is_aircraft and carrier == null:
						carrier = m
					elif not m.is_vehicle and u.is_ground() and foot == null:
						foot = m
			if foot != null and carrier != null:
				_check(panel.place(foot, carrier.code, true) and foot.mounted() and foot.on_top, "%s rides on top of %s" % [foot.code, carrier.code])
				_check(panel.place(foot, "", false) and not foot.mounted(), "%s is back on foot" % foot.code)
	_check(ModelTile.new().setup(state.units[0][0], state.units[0][0].teams[0], state.player_color(0)).model != null, "model tile builds")
	var tray: DiceTray = DiceTray.new()
	var five: Dictionary = await TYRules.roll_to_hit(5, 4)
	tray.play(five["results"])
	tray.finish()
	_check(tray.die_count() == 5, "dice tray shows one die per roll")
	Combat.begin_rolls()
	Combat._note("save", 3, true, "IA1")
	Combat._note("armour", 2, false, "TA1")
	Combat._note("firepower", 5, true, "gun")
	var four: Dictionary = await TYRules.roll_to_hit(4, 4)
	var groups: Array = Combat.roll_groups(four["results"])
	tray.play_groups(groups)
	tray.finish()
	_check(groups.size() == 4 and tray.die_count() == 7, "dice tray also shows the save, armour and Firepower dice")
	tray.free()
	screen.queue_free()


## Movement is per model; the unit counts as its fastest model. No remounting, buildings.
func _test_model_movement(state: BattleState) -> void:
	while state.phase != BattleDefs.Phase.MOVEMENT:
		state.next_phase()
	var panel: MovementPanel = MovementPanel.new()
	add_child(panel)
	panel.setup(state)
	_check(panel.find_children("*", "HSlider", true, false).is_empty(), "movement panel: no distance sliders (only the kind of move)")
	var u: UnitInstance = state.friendly_living()[0]
	var m: TeamState = u.teams[0]
	var stationary: int = 0
	for b: Node in panel.find_children("*", "Button", true, false):
		if (b as Button).text == "Stationary":
			stationary += 1
	_check(stationary >= 1, "movement panel: a Stationary button per model")
	_check(panel._distances_text(u).contains("Tactical") or u.movement_limit(UnitDefs.MoveMode.TACTICAL) == 0,
			"movement panel lists the unit's distances")
	var tac: int = u.slider_limit(UnitDefs.MoveMode.TACTICAL)
	panel.set_mode(u, m, UnitDefs.MoveMode.TACTICAL)
	_check(m.move_mode == UnitDefs.MoveMode.TACTICAL and m.move_distance == mini(tac, TYRules.STAB_LIMIT_CM),
			"Tactical: no more than the unstabilised shooting limit")
	_check(u.move_mode == UnitDefs.MoveMode.TACTICAL, "the unit counts as its fastest model")
	if u.teams.size() > 1:
		_check(u.teams[1].move_mode == UnitDefs.MoveMode.HALTED, "the other models did not move")
	if u.movement_limit(UnitDefs.MoveMode.ROAD_DASH) != 0:
		panel.set_mode(u, m, UnitDefs.MoveMode.ROAD_DASH)
		_check(u.is_dash() and m.move_distance == u.slider_limit(UnitDefs.MoveMode.ROAD_DASH), "Road Dash: the unit Dashed")
	panel.set_mode(u, m, UnitDefs.MoveMode.HALTED)
	_check(m.move_distance == 0 and not u.moved(), "Stationary = did not move")
	panel.set_mode(u, m, UnitDefs.MoveMode.TACTICAL)
	# a Team cannot Mount and Dismount in the same turn; buildings stay possible
	for list in state.units:
		for unit: UnitInstance in list:
			for foot in unit.foot_teams():
				var carrier: TeamState = null
				for c in panel.carriers_of(unit.owner_id):
					if state.free_places(c, true) > 0 and c.move_mode == UnitDefs.MoveMode.HALTED:
						carrier = c
				if carrier == null or not unit.is_ground():
					continue
				_check(state.mount(foot, carrier, true), "%s mounts %s" % [foot.code, carrier.code])
				_check(not state.mount(foot, null) and foot.mounted(), "%s cannot dismount in the turn it mounted" % foot.code)
				foot.mounted_this_turn = false             # as if a turn went by
				carrier.move_mode = UnitDefs.MoveMode.TACTICAL
				_check(state.mount_problem(foot, null) != "", "%s cannot dismount after its transport moved" % foot.code)
				carrier.move_mode = UnitDefs.MoveMode.HALTED
				_check(state.mount(foot, null) and not foot.mounted(), "%s dismounts before its transport moves" % foot.code)
				_check(not state.mount(foot, carrier, true), "%s cannot mount again in the turn it dismounted" % foot.code)
				foot.dismounted_this_turn = false
				_check(state.set_in_building(foot, true) and foot.in_building, "%s can still enter a building" % foot.code)
				state.set_in_building(foot, false)
				panel.queue_free()
				return
	panel.queue_free()


## Model against model: choose shooters, choose targets, fire.
func _test_model_shooting(state: BattleState) -> void:
	while state.phase != BattleDefs.Phase.SHOOTING:
		state.next_phase()
	var panel: ShootingPanel = ShootingPanel.new()
	add_child(panel)
	panel.setup(state)
	var fired: int = 0
	for u: UnitInstance in state.friendly_living():
		if u.is_air():
			continue
		var m: TeamState = u.teams[0]
		panel._on_reset()
		# a ground target: most weapons cannot shoot at aircraft, and the panel refuses such a target
		var enemy: UnitInstance = null
		for e: UnitInstance in state.enemy_living():
			if not e.is_air():
				enemy = e
				break
		if enemy == null:
			continue
		_check(panel.pick_target(enemy, enemy.alive_teams()[0]) != "", "no target before a shooter is chosen")
		if panel.pick_shooter(u, m) != "":
			_check(panel.shooter_problem(u, m) != "" or panel._shooters.size() > 0, "a refused shooter says why")
			continue
		if u.teams.size() > 1 and u.teams[1].kind != m.kind:
			_check(panel.pick_shooter(u, u.teams[1]) != "", "models of another kind cannot join the shot")
		panel._refresh()
		panel.set_all_ranges(10)
		if panel.pick_target(enemy, enemy.alive_teams()[0]) != "":
			_check(panel._targets.is_empty(), "a refused target is not chosen")
			continue
		panel._refresh()
		var top: int = panel.max_shots()
		var tm: TeamState = panel._targets[0]
		for i in top + 3:
			panel.change_shots(tm, 1)
		_check(panel.shots_total() == maxi(top, 1) or top == 0, "shots stop at the combined ROF (%d)" % top)
		_check(top == 0 or panel.change_shots(tm, 1) != "", "one shot too many is refused")
		_check(panel.max_range(tm) >= 1, "the target row knows the weapon's range")
		panel._refresh()
		var rows: int = 0
		for ch in panel._situ_box.get_children():
			if ch is HFlowContainer:
				rows += 1
		_check(rows == panel._targets.size(), "one situation row per target model")
		panel.open_targets()
		_check(panel.picker_open() and panel._pick_box.get_child_count() > 0, "Choose targets opens the window with the enemy models")
		panel.close_picker()
		_check(not panel.picker_open(), "the target window closes with Done")
		var plan: Dictionary = panel.plan() if panel._weapon >= 0 else {"ok": false, "error": "no weapon"}
		_check(panel.explain(plan).length() > 10, "the shot is explained")
		if plan["ok"]:
			_check(panel.explain(plan).contains("Chances (estimate before rolling)"), "the shot shows its chances before rolling")
			var res: Dictionary = await TYRules.job_result(panel.fire())
			_check(res["ok"] and m.fired.has(u.data.weapons.find(res["plan"]["w"])), "%s fired and is marked as fired" % m.code)
			fired += 1
		if fired >= 3:
			break
	print("model-to-model shots fired: %d" % fired)
	_test_unit_picks(state, panel)
	await _test_volley_two_units(state, panel)
	panel.queue_free()


## One volley at models of two different enemy units (and, when the army has them, shooters of one kind from two units).
func _test_volley_two_units(state: BattleState, panel: ShootingPanel) -> void:
	var enemies: Array = []
	for e: UnitInstance in state.enemy_living():
		if not e.is_air() and e.alive_teams().size() > 0:
			enemies.append(e)
	if enemies.size() < 2:
		print("not tested: volley at two enemy units (fewer than two enemy ground units left)")
		return
	for u: UnitInstance in state.friendly_living():
		if u.is_air():
			continue
		for m: TeamState in u.teams:
			if not m.is_active() or m.mounted() or not m.fired.is_empty():
				continue
			panel._on_reset()
			if panel.pick_shooter(u, m) != "":
				continue
			# another model of the same kind from a different unit joins, if there is one
			var other_unit: bool = false
			for u2: UnitInstance in state.friendly_living():
				if u2 == u or other_unit:
					continue
				for m2: TeamState in u2.teams:
					if m2.kind == m.kind and m2.is_active() and not m2.mounted() and m2.fired.is_empty():
						other_unit = panel.pick_shooter(u2, m2) == ""
						break
			panel._refresh()
			if panel._weapon < 0 or panel.max_shots() < 2:
				continue
			var e1: UnitInstance = enemies[0]
			var e2: UnitInstance = enemies[1]
			panel.set_all_ranges(10)                          # new targets start at this range
			if panel.pick_target(e1, e1.alive_teams()[0]) != "" or panel.pick_target(e2, e2.alive_teams()[0]) != "":
				continue                                      # this weapon cannot shoot at one of them (e.g. Guided)
			_check(panel.target_units().size() == 2, "volley: two target units")
			var t1: TeamState = panel._targets[0]
			var can_far: bool = panel.max_range(t1) > TYRules.LONG_RANGE_CM
			if can_far:
				panel._situ[t1]["long"] = true
			_check(not can_far or (int(panel._ctx_for()[t1]["range_cm"]) > TYRules.LONG_RANGE_CM
					and int(panel._ctx_for()[panel._targets[1]]["range_cm"]) <= TYRules.LONG_RANGE_CM),
					"volley: each target keeps its own range ticks")
			panel._situ[panel._targets[1]]["in_range"] = false
			_check(not panel.plan()["ok"] and panel.range_problem(panel._targets[1]) != "", "volley: a target not within range is refused")
			panel._situ[panel._targets[1]]["in_range"] = true
			var p: Dictionary = panel.plan()
			_check(panel.explain(p).length() > 10, "volley: explained")
			if not p["ok"]:
				print("volley not fired: %s" % str(p["error"]))
				return
			_check((p["split"]["parts"] as Array).size() >= 2, "volley: split into one part per target unit")
			var c1: Dictionary = Combat.part_ctx(panel._ctx_for(), p["split"]["parts"][0])
			_check(not can_far or int(c1["range_cm"]) > TYRules.LONG_RANGE_CM, "volley: a part is planned at its targets' own range")
			var res: Dictionary = await TYRules.job_result(panel.fire())
			_check(res["ok"] and m.fired.size() > 0, "volley: fired at two units%s" % (" with shooters of two units" if other_unit else ""))
			return
	print("not tested: volley at two enemy units (no shooter with 2+ shots)")


## A click on a unit's name chooses all of its models that can shoot (one kind), a second click drops them.
func _test_unit_picks(state: BattleState, panel: ShootingPanel) -> void:
	for u: UnitInstance in state.friendly_living():
		panel._on_reset()
		if panel.pick_unit_shooters(u) != "":
			continue
		var kinds: Dictionary = {}
		for m: TeamState in panel._shooters:
			kinds[m.kind] = true
		_check(not panel._shooters.is_empty() and kinds.size() == 1, "unit name: %s's models of one kind are chosen" % u.code)
		for m: TeamState in u.teams:
			if m.kind == (panel._shooters[0] as TeamState).kind and panel.shooter_problem(u, m) == "":
				_check(panel._shooters.has(m), "unit name: %s is chosen with its unit" % m.code)
		_check(panel.pick_unit_shooters(u) == "" and panel._shooters.is_empty(), "unit name clicked again: its models are dropped")
		panel._on_reset()
		return
	print("not tested: choosing a whole unit (nobody can shoot)")


## Artillery with models: choose the battery's models, range in, choose the models under the Template, fire.
func _test_model_artillery(state: BattleState) -> void:
	while state.phase != BattleDefs.Phase.ARTILLERY:
		state.next_phase()
	var panel: ArtilleryPanel = ArtilleryPanel.new()
	add_child(panel)
	panel.setup(state)
	var enemy: UnitInstance = state.enemy_living()[0]
	_check(panel.pick_target(enemy, enemy.teams[0]) != "", "artillery: targets cannot be picked before the battery")
	var done: bool = false
	for u: UnitInstance in state.friendly_living():
		for m in u.teams:
			if done or u.is_strike_aircraft() or not m.is_active() or m.mounted() or ArtilleryPanel.bombard_weapons(u, m).is_empty() \
					or Combat.bombard_problem(u) != "" or not m.fired.is_empty():
				continue
			panel._on_reset()
			_check(panel.pick_shooter(u, m) == "", "artillery: %s is chosen to bombard" % m.code)
			panel._refresh()
			if panel._weapon >= 0:
				var bw: WeaponData = u.data.weapons[panel._weapon]
				if bw.range_cm > 0:
					var keep: float = panel._aim_spin.value
					panel._aim_spin.value = bw.range_cm + 10
					_check(panel.range_problem() != "" and panel._fire_btn.disabled, "artillery: an Aiming Point out of range is refused")
					panel._aim_spin.value = keep
			var early: int = 0
			if panel._weapon >= 0:
				early = await TYRules.job_result(panel.fire())
			_check(panel._weapon >= 0 and early == -1, "artillery: cannot fire before ranging in")
			panel._chk_skip.button_pressed = true          # no ranging needed, so the test always gets to fire
			await TYRules.job_result(panel.range_in())
			_check(panel.attempt() == 1, "artillery: ranged in")
			_check(panel.range_problem() == "", "artillery: the starting distance is within the weapon's range")
			var under: int = 0
			for t: UnitInstance in state.enemy_living():
				if under < 2 and panel.pick_target(t, t.alive_teams()[0]) == "":
					under += 1
			panel._refresh()
			if not panel._is_smoke():
				var fired_hits: int = await TYRules.job_result(panel.fire())
				_check(fired_hits >= 0 and m.fired.has(ArtilleryPanel.bombard_weapons(u, m)[0]), "artillery: %s bombarded %d unit(s)" % [m.code, under])
			done = true
	if not done:
		print("  (no bombardment weapon in the random army: model artillery not tested)")
	# the rules function itself, on any unit
	var any: UnitInstance = state.friendly_living()[0]
	var target: UnitInstance = state.enemy_living()[0]
	var res: Dictionary = {"ok": true, "results": []}
	if not any.data.weapons.is_empty():
		res = await Combat.bombard_under(state, any, 0, 3, target, target.alive_teams().slice(0, 2), {"attempt": 1})
	_check(not res["ok"] or (res["results"] as Array).size() <= 2, "one die per model under the Template")
	panel.queue_free()


## Assault with models: choose attackers and defenders, charge, defensive fire, roll, check.
func _test_model_assault(state: BattleState) -> void:
	while state.phase != BattleDefs.Phase.ASSAULT:
		state.next_phase()
	var panel: AssaultPanel = AssaultPanel.new()
	add_child(panel)
	panel.setup(state)
	_check(not panel.charge(), "assault: cannot charge before choosing models")
	var fought: bool = false
	for u: UnitInstance in state.friendly_living():
		if fought:
			break
		panel._on_reset()
		panel._on_attackers_pressed()
		var picked: int = 0
		for m in u.teams:
			if panel.pick_attacker(u, m) == "":
				picked += 1
		if picked == 0:
			continue
		panel._on_defenders_pressed()
		var d: UnitInstance = null
		for e: UnitInstance in state.enemy_living():
			if d == null and not e.is_air() and panel.pick_defender(e, e.alive_teams()[0]) == "":
				d = e
		if d == null:
			continue
		var other: UnitInstance = state.friendly_living()[-1]
		_check(other == u or panel.pick_attacker(other, other.teams[0]) != "", "assault: attackers cannot be changed while choosing defenders")
		_check(panel.charge(), "assault: %s charges %s" % [u.code, d.code])
		panel._refresh()
		await TYRules.job_result(panel.defensive_fire(panel._def_weapons.keys()))
		if not panel._over:
			var res: Dictionary = await TYRules.job_result(panel.roll_hits())
			_check(res["ok"], "assault: the assaulting models roll")
			var outcome: String = await TYRules.job_result(panel.check_over())
			_check(outcome in ["won", "broke_off", "counterattack"], "assault: outcome %s" % outcome)
			if outcome == "counterattack":
				var counter_hits: int = await TYRules.job_result(panel.defensive_fire([0]))
				_check(panel._att == d and counter_hits == 0, "assault: roles swap, no Defensive Fire in a Counterattack")
				await TYRules.job_result(panel.roll_hits())
		fought = true
	if not fought:
		print("  (nobody could assault in the random army: model assault not tested)")
	panel.queue_free()


func _random_shot(state: BattleState, u: UnitInstance) -> int:
	var targets: Array = state.enemy_living()
	if targets.is_empty() or u.data.weapons.is_empty():
		return 0
	var t: UnitInstance = targets[randi() % targets.size()]
	var wi: int = randi() % u.data.weapons.size()
	var ctx: Dictionary = {"range_cm": 5 + randi() % 80, "facing": ["front", "side", "top"][randi() % 3],
			"concealed": randi() % 2 == 0, "gone_to_ground": randi() % 2 == 0}
	var res: Dictionary = await Combat.fire_weapon(state, u, wi, 1 + randi() % 4, t, 0, ctx)
	return 1 if res["ok"] else 0


func _random_bombardment(state: BattleState, u: UnitInstance) -> void:
	var targets: Array = state.enemy_living()
	if targets.is_empty():
		return
	for wi in u.data.weapons.size():
		if not TYRules.is_bombardment(u.data.weapons[wi]):
			continue
		var attempt: int = await Combat.range_in(state, u, maxi(u.data.skill, 2), "smoke test")
		if attempt > 0:
			var t: UnitInstance = targets[randi() % targets.size()]
			await Combat.bombard_group(state, u, wi, 1 + randi() % 6, t, 1 + randi() % 4, {"attempt": attempt})
		return


func _random_assault(state: BattleState, u: UnitInstance) -> void:
	var targets: Array = state.enemy_living()
	if targets.is_empty() or u.is_air() or u.active_teams().is_empty():
		return
	var d: UnitInstance = targets[randi() % targets.size()]
	var contact: Array = d.alive_teams().slice(0, 2)
	await Combat.assault_attack(state, u, 2, d, contact, 4, Combat.assault_top_weapon(), "top")
	if not d.data.weapons.is_empty():
		await Combat.defensive_fire(state, d, 0, 1, u)


## Admin mode of the battle screen: on / off, kill / revive a model, Moved and Shot by hand (all undone afterwards).
func _test_admin(screen: BattleScreen, state: BattleState) -> void:
	var u: UnitInstance = null
	var m: TeamState = null
	for list in state.units:
		for cand: UnitInstance in list:
			for t in cand.teams:
				if u == null and t.status == UnitDefs.Status.OK and not t.weapons.is_empty() and not t.is_vehicle and not t.mounted():
					u = cand
					m = t
	if u == null:
		print("  (admin mode not tested: no model with weapons left)")
		return
	screen.toggle_admin()
	_check(screen.admin_mode, "admin: the button turns admin mode on")
	var one: Array[TeamState] = [m]
	screen._admin_set_status(u, one, UnitDefs.Status.DESTROYED)
	_check(not m.is_alive(), "admin: kill a model")
	screen._admin_set_status(u, one, UnitDefs.Status.OK)
	_check(m.status == UnitDefs.Status.OK, "admin: revive a model")
	var was_mode: int = m.move_mode
	var was_dist: int = m.move_distance
	screen._admin_set_moved(u, one, true)
	_check(m.move_mode != UnitDefs.MoveMode.HALTED and u.moved(), "admin: mark a model as moved")
	screen._admin_set_moved(u, one, false)
	_check(m.move_mode == UnitDefs.MoveMode.HALTED, "admin: mark a model as not moved")
	m.move_mode = was_mode
	m.move_distance = was_dist
	u.sync_movement()
	var was_fired: Dictionary = m.fired.duplicate()
	var was_unit: Dictionary = u.fired_weapons.duplicate()
	var was_shot: bool = u.shot_this_turn
	screen._admin_set_shot(u, one, true)
	_check(not m.fired.is_empty() and u.shot_this_turn, "admin: mark a model as having shot")
	screen._admin_set_shot(u, u.teams, false)
	_check(m.fired.is_empty() and not u.shot_this_turn, "admin: mark a unit as not having shot")
	m.fired = was_fired
	u.fired_weapons = was_unit
	u.shot_this_turn = was_shot
	screen._admin_changed()
	screen.toggle_admin()
	_check(not screen.admin_mode, "admin: a second press turns admin mode off")


## A double-click on a model tile opens its unit's card and leaves the choice as it was (two clicks in all).
func _test_tile_double_click(state: BattleState) -> void:
	var u: UnitInstance = null
	for list in state.units:
		for cand: UnitInstance in list:
			if not cand.teams.is_empty():
				u = cand
	if u == null:
		print("  (tile double-click not tested: no unit)")
		return
	var tile: ModelTile = ModelTile.new().setup(u, u.teams[0], Color.GRAY)
	add_child(tile)
	var clicks: Array = [0]
	tile.clicked.connect(func(_m: TeamState) -> void: clicks[0] += 1)
	var before: int = get_window().get_child_count()
	for step in [[true, false], [false, false], [true, true], [false, false]]:     # press, release, double press, release
		var ev: InputEventMouseButton = InputEventMouseButton.new()
		ev.button_index = MOUSE_BUTTON_LEFT
		ev.pressed = step[0]
		ev.double_click = step[1]
		tile._gui_input(ev)
	var card: AcceptDialog = null
	for i in range(before, get_window().get_child_count()):
		if get_window().get_child(i) is AcceptDialog:
			card = get_window().get_child(i)
	_check(card != null and card.title == u.data.display_name, "double-clicking a model tile opens its unit's card")
	_check(clicks[0] == 2, "a double-click counts as two clicks, so a chosen model is unchosen again (clicks %d)" % clicks[0])
	if card != null:
		card.queue_free()
	tile.queue_free()


func _test_screens(state: BattleState) -> void:
	var screen: BattleScreen = BattleScreen.make()
	add_child(screen)
	screen.start(state)
	for i in 12:                                   # walks through every step panel
		state.next_phase()
	_check(true, "battle screen built every step panel")
	_check(screen._tabs.get_tab_count() == 3 and screen._tabs.current_tab == BattleDefs.TAB_STEP,
			"battle screen has the Armies / Current step / Event log tabs, the step shown first")
	screen.show_tab(BattleDefs.TAB_LOG)
	_check(screen._log.is_visible_in_tree() and screen._log.get_parsed_text().strip_edges() != "",
			"Event log tab shows the battle's lines")
	screen.show_tab(BattleDefs.TAB_STEP)
	_test_tile_double_click(state)
	_test_admin(screen, state)
	screen.queue_free()
	var browser: CardBrowser = CardBrowser.make()
	add_child(browser)
	var first: UnitData = UnitDatabase.query("", -1, false)[0]
	browser.select_unit(first)
	browser.refresh_tiles()
	_check(browser.selected == first, "card browser selects a card")
	browser.open_card(first)
	_check(is_instance_valid(browser._card_dlg) and browser._card_box.get_child_count() == 1, "double-click opens the full card window")
	_check(browser._attach_btn != null and browser._remove_btn != null, "card window has the picture buttons")
	browser.queue_free()
