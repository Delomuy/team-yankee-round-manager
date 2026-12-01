class_name TestUnits
extends RefCounted
## The units of the Test range as plain dictionaries ("configurations"), so that the Test range form, its
## scenarios and the special rule tests (RuleTests) all build their units the same way.
##
## A configuration: {"name", "kind" (Kind), the numbers of NUMBERS, "rules" (comma separated), "weapons": [[name,
## range, minimum range, ROF halted, ROF moving, Anti-tank, Firepower, 0 direct / 1 artillery / 2 salvo, weapon
## rules], ...] (at most WEAPON_ROWS), and optionally "situation": {"move" (UnitInstance.MoveMode), "dist",
## "bailed", "bogged", "pinned", "foxholes", "building", "shot"}}.

enum Kind { INFANTRY, TANK, UNARMOURED, HELICOPTER, STRIKE }
const KIND_NAMES := ["Infantry / gun teams", "Armoured tank", "Unarmoured vehicle", "Helicopter", "Strike aircraft"]
const WEAPON_ROWS := 3

## [field, label, min, max]. Labels are short (three pairs per row in the form).
const NUMBERS := [
	["models", "Models", 1, 12], ["is_hit_on", "Is Hit On", 2, 6], ["save", "Save", 0, 6],
	["armour_front", "Front", 0, 25], ["armour_side", "Side", 0, 25], ["armour_top", "Top", 0, 5],
	["skill", "Skill", 2, 6], ["courage", "Courage", 2, 6], ["rally", "Rally/Remount", 2, 6],
	["assault", "Assault", 0, 6], ["counterattack", "Counterattack", 0, 6],
	["cross_skill", "Cross", 0, 6],
	["tactical", "Tactical", 0, 100], ["terrain_dash", "Terrain", 0, 200],
	["cross_dash", "Cross-country", 0, 200], ["road_dash", "Road", 0, 200],
]

const SITUATION := {"move": 0, "dist": 0, "bailed": 0, "bogged": 0, "pinned": false, "foxholes": false, "building": false, "shot": false}

const PRESETS := {
	"Infantry platoon": {"name": "Rifle platoon", "kind": Kind.INFANTRY, "models": 5, "is_hit_on": 4, "save": 3, "skill": 4, "courage": 4,
		"rally": 4, "assault": 4, "counterattack": 4, "cross_skill": 0, "tactical": 20, "terrain_dash": 20, "cross_dash": 30, "road_dash": 30,
		"rules": "", "weapons": [
			["Rifle team", 20, 0, 2, 1, 1, 6, 0, "Pinned ROF 1"],
			["Dragon missile", 80, 20, 1, 0, 18, 3, 0, "Guided, HEAT"],
			["LAW anti-tank", 10, 0, 1, 1, 12, 5, 0, "HEAT, Slow Firing"]]},
	"Anti-tank missile team": {"name": "Missile section", "kind": Kind.INFANTRY, "models": 3, "is_hit_on": 3, "save": 3, "skill": 4, "courage": 4,
		"rally": 4, "assault": 6, "counterattack": 4, "cross_skill": 0, "tactical": 20, "terrain_dash": 20, "cross_dash": 30, "road_dash": 30,
		"rules": "", "weapons": [
			["TOW missile", 100, 20, 1, 0, 21, 2, 0, "Guided, HEAT, Heavy Weapon"]]},
	"Anti-aircraft missile team": {"name": "SAM section", "kind": Kind.INFANTRY, "models": 3, "is_hit_on": 3, "save": 3, "skill": 4, "courage": 4,
		"rally": 4, "assault": 6, "counterattack": 4, "cross_skill": 0, "tactical": 20, "terrain_dash": 20, "cross_dash": 30, "road_dash": 30,
		"rules": "", "weapons": [
			["Stinger SAM", 80, 20, 1, 1, 7, 4, 0, "Guided AA"]]},
	"Main battle tank": {"name": "Tank platoon", "kind": Kind.TANK, "models": 3, "is_hit_on": 4, "save": 0, "armour_front": 18, "armour_side": 8,
		"armour_top": 2, "skill": 4, "courage": 4, "rally": 3, "assault": 4, "counterattack": 4, "cross_skill": 2, "tactical": 35,
		"terrain_dash": 40, "cross_dash": 60, "road_dash": 70, "rules": "Thermal Imaging, Chobham Armour", "weapons": [
			["120mm gun", 100, 0, 2, 2, 22, 2, 0, "Advanced Stabiliser, Laser Rangefinder, Smoke"],
			["7.62mm MG", 40, 0, 3, 3, 2, 6, 0, ""],
			[".50 cal AA MG", 50, 0, 3, 2, 4, 5, 0, ""]]},
	"Infantry fighting vehicle (transport)": {"name": "IFV platoon", "kind": Kind.TANK, "models": 3, "is_hit_on": 4, "save": 0, "armour_front": 5,
		"armour_side": 3, "armour_top": 1, "skill": 4, "courage": 4, "rally": 3, "assault": 0, "counterattack": 0, "cross_skill": 3,
		"tactical": 25, "terrain_dash": 35, "cross_dash": 50, "road_dash": 60, "rules": "Passengers 2, Thermal Imaging", "weapons": [
			["25mm gun", 60, 0, 3, 2, 8, 5, 0, "Stabiliser, Anti-helicopter"],
			["Missile", 120, 20, 1, 0, 21, 3, 0, "Guided, HEAT, Tandem Warhead"],
			["7.62mm MG", 40, 0, 3, 3, 2, 6, 0, ""]]},
	"Artillery battery": {"name": "SP howitzer battery", "kind": Kind.TANK, "models": 3, "is_hit_on": 4, "save": 0, "armour_front": 2,
		"armour_side": 1, "armour_top": 1, "skill": 4, "courage": 4, "rally": 3, "assault": 0, "counterattack": 0, "cross_skill": 3,
		"tactical": 25, "terrain_dash": 35, "cross_dash": 45, "road_dash": 55, "rules": "", "weapons": [
			["155mm howitzer (bombardment)", 240, 0, 1, 1, 4, 2, 1, "Smoke Bombardment"],
			["155mm howitzer (direct)", 60, 0, 1, 1, 14, 1, 0, "Brutal, Slow Firing"],
			[".50 cal AA MG", 50, 0, 3, 2, 4, 5, 0, ""]]},
	"Rocket launcher battery": {"name": "Rocket launcher battery", "kind": Kind.TANK, "models": 3, "is_hit_on": 4, "save": 0, "armour_front": 1,
		"armour_side": 1, "armour_top": 0, "skill": 4, "courage": 4, "rally": 3, "assault": 0, "counterattack": 0, "cross_skill": 3,
		"tactical": 25, "terrain_dash": 35, "cross_dash": 45, "road_dash": 55, "rules": "MLRS", "weapons": [
			["Rocket launcher (salvo)", 200, 0, 1, 1, 4, 5, 2, ""]]},
	"Anti-aircraft gun": {"name": "AA platoon", "kind": Kind.TANK, "models": 2, "is_hit_on": 4, "save": 0, "armour_front": 1, "armour_side": 1,
		"armour_top": 0, "skill": 4, "courage": 4, "rally": 3, "assault": 0, "counterattack": 0, "cross_skill": 3, "tactical": 25,
		"terrain_dash": 35, "cross_dash": 50, "road_dash": 60, "rules": "", "weapons": [
			["Quad 23mm AA gun", 60, 0, 4, 3, 7, 5, 0, "Dedicated AA, Radar"]]},
	"Truck (unarmoured)": {"name": "Truck section", "kind": Kind.UNARMOURED, "models": 2, "is_hit_on": 3, "save": 4, "skill": 5, "courage": 5,
		"rally": 5, "assault": 0, "counterattack": 0, "cross_skill": 4, "tactical": 20, "terrain_dash": 20, "cross_dash": 40, "road_dash": 80,
		"rules": "Passengers 2", "weapons": [[".50 cal AA MG", 50, 0, 3, 2, 4, 5, 0, ""]]},
	"Attack helicopter": {"name": "Attack helicopter flight", "kind": Kind.HELICOPTER, "models": 2, "is_hit_on": 4, "save": 4, "skill": 4,
		"courage": 4, "rally": 3, "assault": 0, "counterattack": 0, "cross_skill": 0, "tactical": 0, "terrain_dash": 0, "cross_dash": 0,
		"road_dash": 0, "rules": "Hunter-Killer", "weapons": [
			["Guided missile", 120, 20, 1, 1, 21, 3, 0, "Guided, HEAT"],
			["20mm gun", 20, 0, 3, 3, 5, 5, 0, "Anti-helicopter"]]},
	"Strike aircraft": {"name": "Strike aircraft flight", "kind": Kind.STRIKE, "models": 2, "is_hit_on": 4, "save": 5, "skill": 4, "courage": 4,
		"rally": 3, "assault": 0, "counterattack": 0, "cross_skill": 0, "tactical": 0, "terrain_dash": 0, "cross_dash": 0, "road_dash": 0,
		"rules": "", "weapons": [
			["30mm gun", 20, 0, 0, 3, 11, 5, 0, ""],
			["Bombs", 20, 0, 1, 1, 5, 2, 2, ""]]},
}

const STEP_NAMES := ["Round 0 (transport set-up)", "Starting Step", "Movement Step", "Shooting Step", "Artillery Step", "Assault Step"]

## Ready-made match-ups of the Test range. "a" / "b" = the preset each side starts with, "a_choices" / "b_choices"
## = the presets offered for that side on the scenario page, "step" = index into STEP_NAMES, "a_sit" / "b_sit" =
## the situation each side starts in.
const SCENARIOS := [
	{"name": "Tanks against tanks", "text": "Direct fire of tank guns at armoured tanks: front and side armour, Anti-tank against armour, Firepower, Bailed Out.",
		"a": "Main battle tank", "b": "Main battle tank", "step": 3,
		"a_choices": ["Main battle tank", "Infantry fighting vehicle (transport)", "Anti-aircraft gun"],
		"b_choices": ["Main battle tank", "Infantry fighting vehicle (transport)", "Truck (unarmoured)"]},
	{"name": "Infantry against infantry", "text": "Rifles and machine-guns at infantry: Infantry Saves, Bulletproof Cover (Foxholes, buildings), Pinned Down after 5 hits.",
		"a": "Infantry platoon", "b": "Infantry platoon", "step": 3,
		"a_choices": ["Infantry platoon", "Anti-tank missile team"], "b_choices": ["Infantry platoon", "Anti-tank missile team"],
		"b_sit": {"foxholes": true}},
	{"name": "Tanks against infantry", "text": "Tank guns and MGs at infantry teams: what Firepower does against infantry in cover.",
		"a": "Main battle tank", "b": "Infantry platoon", "step": 3,
		"a_choices": ["Main battle tank", "Infantry fighting vehicle (transport)"], "b_choices": ["Infantry platoon", "Anti-tank missile team"]},
	{"name": "Infantry against tanks", "text": "Infantry anti-tank weapons (HEAT, Guided missiles) at armoured tanks: special armour and side shots.",
		"a": "Anti-tank missile team", "b": "Main battle tank", "step": 3,
		"a_choices": ["Anti-tank missile team", "Infantry platoon"], "b_choices": ["Main battle tank", "Infantry fighting vehicle (transport)", "Truck (unarmoured)"]},
	{"name": "Ground to air: against helicopters", "text": "Anti-aircraft guns and missiles at helicopters: Dedicated AA, Guided AA, ROF 1 for other weapons, Firepower re-rolls.",
		"a": "Anti-aircraft gun", "b": "Attack helicopter", "step": 3,
		"a_choices": ["Anti-aircraft gun", "Anti-aircraft missile team", "Infantry platoon", "Main battle tank"], "b_choices": ["Attack helicopter"]},
	{"name": "Ground to air: against strike aircraft", "text": "Only anti-aircraft weapons can shoot at strike aircraft; Radar adds range.",
		"a": "Anti-aircraft gun", "b": "Strike aircraft", "step": 3,
		"a_choices": ["Anti-aircraft gun", "Anti-aircraft missile team", "Main battle tank"], "b_choices": ["Strike aircraft"]},
	{"name": "Air to ground: helicopters", "text": "Attack helicopters with guided missiles at tanks, or guns at infantry.",
		"a": "Attack helicopter", "b": "Main battle tank", "step": 3,
		"a_choices": ["Attack helicopter"], "b_choices": ["Main battle tank", "Infantry fighting vehicle (transport)", "Infantry platoon", "Truck (unarmoured)"]},
	{"name": "Air to ground: strike aircraft", "text": "Strike aircraft arrive in the Starting Step, then shoot or drop bombs (Artillery Step).",
		"a": "Strike aircraft", "b": "Infantry platoon", "step": 1,
		"a_choices": ["Strike aircraft"], "b_choices": ["Infantry platoon", "Main battle tank", "Truck (unarmoured)"]},
	{"name": "Air to air: helicopters", "text": "Helicopters shoot at helicopters: only Anti-helicopter weapons can.",
		"a": "Attack helicopter", "b": "Attack helicopter", "step": 3, "a_choices": ["Attack helicopter"], "b_choices": ["Attack helicopter"]},
	{"name": "Artillery against infantry", "text": "Range In with a spotter, bombard infantry under the Template: automatic Pin Down, Bulletproof Cover.",
		"a": "Artillery battery", "b": "Infantry platoon", "step": 4,
		"a_choices": ["Artillery battery", "Rocket launcher battery"], "b_choices": ["Infantry platoon", "Anti-tank missile team"]},
	{"name": "Artillery against tanks", "text": "Bombardments hit armoured tanks on their Top armour.",
		"a": "Artillery battery", "b": "Main battle tank", "step": 4,
		"a_choices": ["Artillery battery", "Rocket launcher battery"], "b_choices": ["Main battle tank", "Infantry fighting vehicle (transport)", "Truck (unarmoured)"]},
	{"name": "Assault: infantry against infantry", "text": "Charge, Defensive Fire, assault rolls and Counterattack between infantry.",
		"a": "Infantry platoon", "b": "Infantry platoon", "step": 5, "a_choices": ["Infantry platoon"], "b_choices": ["Infantry platoon", "Anti-tank missile team"]},
	{"name": "Assault: tanks against infantry", "text": "Tanks assault infantry: Defensive Fire at the tanks' side armour, infantry hitting top armour.",
		"a": "Main battle tank", "b": "Infantry platoon", "step": 5,
		"a_choices": ["Main battle tank", "Infantry fighting vehicle (transport)"], "b_choices": ["Infantry platoon", "Anti-tank missile team"]},
	{"name": "Movement and Cross Checks", "text": "Tactical moves, Dashes, Cross Checks (Bogged Down) and movement orders.",
		"a": "Main battle tank", "b": "Infantry platoon", "step": 2,
		"a_choices": ["Main battle tank", "Infantry fighting vehicle (transport)", "Infantry platoon", "Truck (unarmoured)"], "b_choices": ["Infantry platoon", "Main battle tank"]},
]


## A copy of a preset (an empty unit for an unknown name).
static func preset(preset_name: String) -> Dictionary:
	if PRESETS.has(preset_name):
		return (PRESETS[preset_name] as Dictionary).duplicate(true)
	return {"name": "Test unit", "kind": Kind.INFANTRY, "weapons": []}


static func scenario(scenario_name: String) -> Dictionary:
	for s: Dictionary in SCENARIOS:
		if str(s["name"]) == scenario_name:
			return s
	return {}


## A configuration's situation with every key filled in.
static func situation(cfg: Dictionary) -> Dictionary:
	var out: Dictionary = SITUATION.duplicate()
	out.merge(cfg.get("situation", {}) as Dictionary, true)
	return out


static func split(text: String) -> PackedStringArray:
	var out: PackedStringArray = []
	for part in text.split(","):
		if part.strip_edges() != "":
			out.append(part.strip_edges())
	return out


## A real card as a test configuration.
static func config_from_card(u: UnitData) -> Dictionary:
	var kind: int = Kind.INFANTRY
	if u.category == UnitData.Category.ARMORED:
		kind = Kind.UNARMOURED if u.unit_type.to_lower().contains("unarmoured") else Kind.TANK
	elif u.category == UnitData.Category.AIR:
		kind = Kind.HELICOPTER if str(u.get("aircraft_type")) == "helicopter" else Kind.STRIKE
	var cfg: Dictionary = {"name": u.display_name, "kind": kind, "models": u.options[0].models if not u.options.is_empty() else 1,
		"is_hit_on": u.is_hit_on, "save": u.save, "skill": u.skill, "courage": u.courage,
		"rally": u.remount if u.remount > 0 else u.rally, "assault": u.assault, "counterattack": u.counterattack,
		"cross_skill": maxi(u.cross_skill, 0), "tactical": maxi(u.tactical, 0), "terrain_dash": maxi(u.terrain_dash, 0),
		"cross_dash": maxi(u.cross_dash, 0), "road_dash": maxi(u.road_dash, 0), "rules": ", ".join(u.special_rules),
		"armour_front": int(u.get("armour_front")) if u.get("armour_front") != null else 0,
		"armour_side": int(u.get("armour_side")) if u.get("armour_side") != null else 0,
		"armour_top": int(u.get("armour_top")) if u.get("armour_top") != null else 0}
	var ws: Array = []
	for w in u.weapons:
		if ws.size() < WEAPON_ROWS:
			ws.append([w.weapon_name, w.range_cm, w.range_cm_min, w.rof_static, w.rof_moving, w.anti_tank, maxi(w.firepower, 1),
					1 if w.artillery else (2 if w.salvo else 0), ", ".join(w.rules)])
	cfg["weapons"] = ws
	return cfg


## Builds the UnitData a configuration describes. `side` 0 = A, 1 = B (only used for the card id).
static func unit_from_config(cfg: Dictionary, side: int) -> UnitData:
	var kind: int = int(cfg.get("kind", Kind.INFANTRY))
	var u: UnitData
	match kind:
		Kind.TANK, Kind.UNARMOURED:
			var a: ArmoredUnitData = ArmoredUnitData.new()
			a.armour_front = int(cfg.get("armour_front", 0))
			a.armour_side = int(cfg.get("armour_side", 0))
			a.armour_top = int(cfg.get("armour_top", 0))
			a.unit_type = "Unarmoured Tank Unit" if kind == Kind.UNARMOURED else "Tank Unit"
			u = a
		Kind.HELICOPTER, Kind.STRIKE:
			var air: AirUnitData = AirUnitData.new()
			air.aircraft_type = "helicopter" if kind == Kind.HELICOPTER else "jet"
			air.unit_type = "Helicopter Unit" if kind == Kind.HELICOPTER else "Strike Aircraft Unit"
			u = air
		_:
			u = GroundUnitData.new()
			u.unit_type = "Infantry Unit"
	u.id = StringName("TEST_A" if side == 0 else "TEST_B")
	var shown: String = str(cfg.get("name", "")).strip_edges()
	u.display_name = shown if shown != "" else "Test unit"
	u.nation = "Test"
	for row in NUMBERS:
		var key: String = str(row[0])
		if key == "models" or key == "rally" or key.begins_with("armour"):
			continue
		u.set(key, int(cfg.get(key, row[2])))
	u.rally = int(cfg.get("rally", 2))
	u.remount = u.rally
	u.morale = u.courage
	if kind == Kind.HELICOPTER or kind == Kind.STRIKE:      # aircraft move anywhere
		u.tactical = UnitData.AUTO
		u.terrain_dash = UnitData.AUTO
		u.cross_dash = UnitData.AUTO
		u.road_dash = UnitData.AUTO
	if u.cross_skill <= 0:
		u.cross_skill = UnitData.AUTO
	u.special_rules = split(str(cfg.get("rules", "")))
	var weapons: Array[WeaponData] = []
	for item in (cfg.get("weapons", []) as Array):
		var src: Array = item
		var wname: String = str(src[0]).strip_edges()
		if wname == "":
			continue
		var w: WeaponData = WeaponData.new()
		w.weapon_name = wname
		w.range_cm = int(src[1])
		w.range_cm_min = int(src[2])
		w.rof_static = int(src[3])
		w.rof_moving = int(src[4])
		w.anti_tank = int(src[5])
		w.firepower = int(src[6])
		w.artillery = int(src[7]) == 1
		w.salvo = int(src[7]) == 2
		w.rules = split(str(src[8]))
		weapons.append(w)
	u.weapons = weapons
	var o: UnitOption = UnitOption.new()
	o.models = int(cfg.get("models", 1))
	o.label = "%dx %s" % [o.models, u.display_name]
	o.composition = [{"count": o.models, "name": u.display_name}]
	var options: Array[UnitOption] = [o]
	u.options = options
	return u


## Puts a unit in the situation of its configuration (how it moved, Pinned Down, Foxholes, building, Bailed Out
## and Bogged Down models, already shot).
static func apply_situation(u: UnitInstance, cfg: Dictionary) -> void:
	var s: Dictionary = situation(cfg)
	var mode: int = int(s["move"])
	var dist: int = int(s["dist"])
	for i in u.teams.size():
		var m: TeamState = u.teams[i]
		m.move_mode = mode
		m.move_distance = 0 if mode == UnitInstance.MoveMode.HALTED else mini(dist, u.slider_limit(mode))
		if i < int(s["bailed"]) and u.uses_armour():
			m.status = TeamState.Status.BAILED_OUT
		elif i < int(s["bailed"]) + int(s["bogged"]):
			m.cross_failed = true
		if bool(s["building"]) and not m.is_vehicle:
			m.in_building = true
	u.sync_movement()
	u.pinned = bool(s["pinned"]) and u.can_be_pinned()
	u.foxholes = bool(s["foxholes"]) and u.is_ground()
	u.shot_this_turn = bool(s["shot"])
