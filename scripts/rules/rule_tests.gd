class_name RuleTests
extends RefCounted
## One ready-made test per special rule the program applies (Test range > Special rules): two test units
## (TestUnits configurations) set up so that the rule makes a difference, built once WITH the rule and once WITHOUT.
## compare() fires the same shot (or bombardment, or Range In) many times both ways with random dice and reports the
## averages, so the effect of the rule can be seen in numbers; the same set-up can also be opened in the round
## manager to play it by hand. Rules that are only described (special_rules.json) but not applied can still be put
## on a test unit by hand (all_rules() lists every rule).

const TRIALS := 300

## "on": where the rule goes - "a_weapon" (A's first weapon, the one that fires), "a_unit" or "b_unit".
## "a" / "b": TestUnits preset, changed by "a_set" / "b_set" (keys of a configuration). "step": TestUnits.STEP_NAMES
## index. "sim": "shoot" (A's first weapon at every model of B), "bombard" (A's first weapon, every model of B under
## the Template), "range_in" (A spots for itself) or "" (no automatic comparison: play it). "ctx": shooting
## situation (Combat ctx keys). "volleys": shots in a row, one per turn. "text": what to look at.
const TESTS := [
	{"rule": "HEAT", "on": "a_weapon", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Recoilless rifle", 80, 0, 1, 1, 18, 3, 0, ""]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_front": 15}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 50, "facing": "front"},
		"text": "At 50cm the tank normally adds +1 to its armour for the long range. HEAT takes that away (and lets special armour count)."},
	{"rule": "Brutal", "on": "a_weapon", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Mortar", 40, 0, 2, 2, 2, 3, 0, ""]]},
		"b": "Infantry platoon", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20},
		"text": "Infantry and Unarmoured teams must re-roll successful saves against a Brutal weapon."},
	{"rule": "Guided", "on": "a_weapon", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 100, 20, 1, 1, 20, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 60, "facing": "front"},
		"text": "Guided weapons have no +1 to hit for shooting over 40cm (and cannot hit infantry unless it is stationary in Bulletproof Cover)."},
	{"rule": "Guided AA", "on": "a_weapon", "a": "Anti-aircraft missile team", "a_set": {"weapons": [["SAM launcher", 80, 20, 1, 1, 7, 4, 0, ""]]},
		"b": "Attack helicopter", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 50},
		"text": "Without the rule the launcher is an ordinary infantry weapon: ROF 1 at +1 against aircraft, long range +1, successful Firepower re-rolled. Guided AA removes all of that."},
	{"rule": "Dedicated AA", "on": "a_weapon", "a": "Anti-aircraft gun", "a_set": {"weapons": [["Quad 23mm AA gun", 60, 0, 4, 3, 7, 5, 0, ""]]},
		"b": "Attack helicopter", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30},
		"text": "Anti-aircraft weapons that are not Dedicated AA fire only ROF 1 at aircraft."},
	{"rule": "Anti-helicopter", "on": "a_weapon", "a": "Attack helicopter", "a_set": {"rules": "", "weapons": [["20mm gun", 20, 0, 3, 3, 5, 5, 0, ""]]},
		"b": "Attack helicopter", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 15},
		"text": "Air to air: an aircraft can only shoot at a helicopter with an Anti-helicopter weapon."},
	{"rule": "Radar", "on": "a_weapon", "a": "Anti-aircraft gun", "a_set": {"weapons": [["Quad 23mm AA gun", 40, 0, 4, 3, 7, 5, 0, "Dedicated AA"]]},
		"b": "Strike aircraft", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 60},
		"text": "Radar adds 30cm of range against aircraft and removes the long range penalty: at 60cm the 40cm gun only reaches with Radar."},
	{"rule": "Laser Rangefinder", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["120mm gun", 100, 0, 2, 2, 22, 2, 0, ""]]},
		"b": "Main battle tank", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 60, "facing": "front"},
		"text": "No +1 to hit for shooting over 40cm."},
	{"rule": "NLOS", "on": "a_weapon", "a": "Anti-tank missile team", "a_set": {"weapons": [["NLOS missile", 120, 20, 1, 1, 21, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 80, "facing": "front"},
		"text": "No +1 to hit for shooting over 40cm."},
	{"rule": "Accurate", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["105mm gun", 100, 0, 2, 1, 17, 2, 0, ""]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_front": 14}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 60, "facing": "front"},
		"text": "No +1 to hit for shooting over 40cm when the shooter did not move."},
	{"rule": "Stabiliser", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["105mm gun", 80, 0, 2, 1, 17, 2, 0, ""]],
			"situation": {"move": 1, "dist": 30}},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_front": 14}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20, "facing": "front"},
		"text": "The shooter moved 30cm. Only stabilised weapons can shoot after moving more than 25cm; Stabiliser does it at +1 to hit."},
	{"rule": "Advanced Stabiliser", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["120mm gun", 100, 0, 2, 2, 22, 2, 0, ""]],
			"situation": {"move": 1, "dist": 30}},
		"b": "Main battle tank", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20, "facing": "front"},
		"text": "The shooter moved 30cm. Advanced Stabiliser lets it shoot without the +1 that Stabiliser gives."},
	{"rule": "Slow Firing", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["Heavy gun", 80, 0, 1, 1, 18, 2, 0, ""]],
			"situation": {"move": 1, "dist": 10}},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_front": 14}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20, "facing": "front"},
		"text": "The shooter moved 10cm: a Slow Firing weapon gets +1 to hit after moving."},
	{"rule": "Overworked", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["Heavy gun", 80, 0, 1, 1, 18, 2, 0, ""]],
			"situation": {"move": 1, "dist": 10}},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_front": 14}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20, "facing": "front"},
		"text": "The shooter moved 10cm: an Overworked weapon gets +1 to hit after moving."},
	{"rule": "Pinned ROF 1", "on": "a_weapon", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Machine-gun team", 40, 0, 3, 2, 2, 6, 0, ""]],
			"situation": {"pinned": true}},
		"b": "Infantry platoon", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20},
		"text": "The shooters are Pinned Down, so they use their Moving ROF (2). Pinned ROF 1 cuts it to 1."},
	{"rule": "Heavy Weapon", "on": "a_weapon", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Heavy machine-gun", 40, 0, 3, 2, 4, 5, 0, ""]]},
		"b": "Attack helicopter", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20},
		"text": "Infantry weapons can shoot at helicopters at ROF 1; Heavy Weapons cannot."},
	{"rule": "Overhead Fire", "on": "a_weapon", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Light mortar", 40, 0, 2, 2, 1, 6, 0, ""]]},
		"b": "Attack helicopter", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20},
		"text": "Overhead Fire weapons cannot shoot at aircraft."},
	{"rule": "One Shot", "on": "a_weapon", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Rocket launcher", 20, 0, 1, 1, 14, 4, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 8}, "step": 3, "sim": "shoot", "volleys": 2, "ctx": {"range_cm": 15, "facing": "side"},
		"text": "The weapon fires in two turns in a row: a One Shot weapon fires only the first time."},
	{"rule": "Tandem Warhead", "on": "a_weapon", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 20, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "ERA", "armour_side": 9}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "The tank has ERA (side armour 16 against HEAT). A Tandem Warhead ignores ERA."},
	{"rule": "Thermal Imaging", "on": "a_unit", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["120mm gun", 100, 0, 2, 2, 22, 2, 0, ""]]},
		"b": "Main battle tank", "b_set": {"rules": ""}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20, "facing": "front", "smoke": true, "night": true},
		"text": "Shooting at night through Smoke: Thermal Imaging ignores both +1 penalties."},
	{"rule": "Scout", "on": "b_unit", "a": "Infantry platoon", "a_set": {"rules": "", "weapons": [["Machine-gun team", 40, 0, 3, 2, 2, 6, 0, ""]]},
		"b": "Infantry platoon", "b_set": {"rules": "", "situation": {"move": 1, "dist": 10}}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 20, "concealed": true},
		"text": "The target is Concealed and moved 10cm. A Scout stays Gone to Ground after moving: +2 to hit instead of +1."},
	{"rule": "Hunter-Killer", "on": "b_unit", "a": "Anti-aircraft gun", "a_set": {"weapons": [["Quad 23mm AA gun", 60, 0, 4, 3, 7, 5, 0, "Dedicated AA"]]},
		"b": "Attack helicopter", "b_set": {"rules": "", "situation": {"move": 1, "dist": 20}}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "concealed": true},
		"text": "The helicopter is Concealed and moved. A Hunter-Killer stays Gone to Ground after moving: +2 to hit instead of +1."},
	{"rule": "Observer", "on": "a_unit", "a": "Artillery battery", "a_set": {"rules": ""}, "b": "Infantry platoon", "b_set": {"rules": ""},
		"step": 4, "sim": "range_in",
		"text": "The battery spots for itself: Range In on its Skill (4+). An Observer ranges in on one less (3+)."},
	{"rule": "MLRS", "on": "a_unit", "a": "Rocket launcher battery", "a_set": {"rules": ""}, "b": "Infantry platoon", "b_set": {"rules": ""},
		"step": 4, "sim": "bombard",
		"text": "Each MLRS launcher counts as two weapons firing: 3 launchers = 6 weapons, which changes the to-hit number of the bombardment."},
	{"rule": "Chobham Armour", "on": "b_unit", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 8}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "Side shot with a HEAT missile: Chobham gives side armour 16 against HEAT."},
	{"rule": "ERA", "on": "b_unit", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 8}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "Side shot with a HEAT missile: ERA gives side armour 16 against HEAT (not against a Tandem Warhead)."},
	{"rule": "BDD Armour", "on": "b_unit", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 8}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "Side shot with a HEAT missile: BDD gives side armour 13 against HEAT."},
	{"rule": "Bazooka Skirts", "on": "b_unit", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 12, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 7}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "Side shot with a HEAT weapon: Bazooka Skirts give side armour 10 against HEAT."},
	{"rule": "Applique Armour", "on": "b_unit", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 8}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "Side shot with a HEAT missile: Appliqué armour gives armour 13 against HEAT (front and side)."},
	{"rule": "Slat Armour", "on": "b_unit", "a": "Anti-tank missile team", "a_set": {"weapons": [["Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT"]]},
		"b": "Main battle tank", "b_set": {"rules": "", "armour_side": 8}, "step": 3, "sim": "shoot", "ctx": {"range_cm": 30, "facing": "side"},
		"text": "Side shot with a HEAT missile: Slat armour gives armour 13 against HEAT (front and side)."},
	{"rule": "Smoke", "on": "a_weapon", "a": "Main battle tank", "a_set": {"rules": "", "weapons": [["120mm gun", 100, 0, 2, 2, 22, 2, 0, ""]]},
		"b": "Main battle tank", "b_set": {"rules": ""}, "step": 3, "sim": "",
		"text": "Play it: in the Shooting Step a weapon with Smoke can fire Smoke instead of shooting to hurt (the hits become Smoke on the target)."},
	{"rule": "Smoke Bombardment", "on": "a_weapon", "a": "Artillery battery", "a_set": {"weapons": [["155mm howitzer (bombardment)", 240, 0, 1, 1, 4, 2, 1, ""]]},
		"b": "Infantry platoon", "b_set": {"rules": ""}, "step": 4, "sim": "",
		"text": "Play it: in the Artillery Step the battery can fire a Smoke Bombardment once per game instead of a normal one."},
	{"rule": "Jump Jet", "on": "a_unit", "a": "Strike aircraft", "a_set": {"rules": ""}, "b": "Infantry platoon", "b_set": {"rules": ""},
		"step": 1, "sim": "",
		"text": "Play it: in the Starting Step strike aircraft arrive on a 4+; with Jump Jet on a 3+."},
	{"rule": "Passengers 2", "on": "a_unit", "a": "Infantry fighting vehicle (transport)", "a_set": {"rules": ""}, "b": "Infantry platoon", "b_set": {"rules": ""},
		"step": 0, "sim": "",
		"text": "Passengers N is how many infantry teams ride inside. The Test range has one unit per side, so try it in a battle from the Armies tab: an army with an infantry unit and its transports."},
]


static func find_test(rule_name: String) -> Dictionary:
	for t: Dictionary in TESTS:
		if TYRules.norm(str(t["rule"])) == TYRules.norm(rule_name):
			return t
	return {}


## Every rule a test can be about: the rules with a ready-made test first, then every other rule that has a
## description (RulesDB), sorted. [{"name", "tested": bool}].
static func all_rules() -> Array:
	var out: Array = []
	var seen: Dictionary = {}
	for t: Dictionary in TESTS:
		out.append({"name": str(t["rule"]), "tested": true})
		seen[RulesDB.make_key(str(t["rule"]))] = true
	var others: Array = []
	for n in RulesDB.names():
		var k: String = RulesDB.make_key(n)
		if seen.has(k) or seen.has(RulesDB.make_key(n.trim_suffix("s"))):
			continue
		seen[k] = true
		others.append(n)
	others.sort_custom(func(a: String, b: String) -> bool: return a.naturalnocasecmp_to(b) < 0)
	for n in others:
		out.append({"name": n, "tested": false})
	return out


## A test for a rule that has no ready-made one: the rule is put on unit A (a main battle tank) against infantry.
static func free_test(rule_name: String) -> Dictionary:
	return {"rule": rule_name, "on": "a_unit", "a": "Main battle tank", "a_set": {"rules": ""}, "b": "Infantry platoon", "b_set": {"rules": ""},
		"step": 3, "sim": "",
		"text": "The program does not apply this rule by itself yet: it is put on unit A so you can see it on the card and in the explanations, and play its effect by hand."}


static func _without(text: String, rule_name: String) -> String:
	var keep: PackedStringArray = []
	for r in TestUnits.split(text):
		if TYRules.norm(r) != TYRules.norm(rule_name):
			keep.append(r)
	return ", ".join(keep)


static func _with(text: String, rule_name: String) -> String:
	var rest: String = _without(text, rule_name)
	return rule_name if rest == "" else rest + ", " + rule_name


## The two configurations [A, B] of a test, with or without its rule.
static func configs(test: Dictionary, with_rule: bool) -> Array:
	var a: Dictionary = TestUnits.preset(str(test["a"]))
	a.merge((test.get("a_set", {}) as Dictionary).duplicate(true), true)
	var b: Dictionary = TestUnits.preset(str(test["b"]))
	b.merge((test.get("b_set", {}) as Dictionary).duplicate(true), true)
	var rule_name: String = str(test["rule"])
	var on: String = str(test.get("on", "a_unit"))
	var mark: String = Lang.t("with %s") % rule_name if with_rule else Lang.t("without %s") % rule_name
	if on == "b_unit":
		b["rules"] = _with(str(b.get("rules", "")), rule_name) if with_rule else _without(str(b.get("rules", "")), rule_name)
		b["name"] = "%s (%s)" % [str(b["name"]), mark]
	else:
		if on == "a_unit":
			a["rules"] = _with(str(a.get("rules", "")), rule_name) if with_rule else _without(str(a.get("rules", "")), rule_name)
		var ws: Array = a.get("weapons", [])
		for i in ws.size():
			var row: Array = ws[i]
			if on == "a_weapon" and i == 0 and with_rule:
				row[8] = _with(str(row[8]), rule_name)
			else:
				row[8] = _without(str(row[8]), rule_name)
		a["name"] = "%s (%s)" % [str(a["name"]), mark]
	return [a, b]


## A fresh battle with the two units of a test: [state, unit A, unit B].
static func build(test: Dictionary, with_rule: bool) -> Array:
	var cfgs: Array = configs(test, with_rule)
	var units: Array = []
	for side in 2:
		var data: UnitData = TestUnits.unit_from_config(cfgs[side], side)
		ModelWeapons.clear_override(data)
		units.append(UnitInstance.new(data, data.options[0], side))
	var st: BattleState = BattleState.new()
	st.setup_units(["A", "B"], [0, 1], [[units[0]], [units[1]]], ["#1f4f9a", "#a82a1a"])
	for side in 2:
		TestUnits.apply_situation(units[side], cfgs[side])
	return [st, units[0], units[1]]


## Fires the test `trials` times with the rule and `trials` times without it (random dice, even when the dice are
## normally typed in). Returns {"ok", "with": summary, "without": summary}; a summary = {"trials", "fired" (shots
## that could be made), "error" (why not, first one), "plan" (the explanation of the first shot), "hits",
## "destroyed", "bailed" (averages per trial), "ranged" (Range In: share per attempt 1-3, [0] = failed)}.
static func compare(test: Dictionary, trials: int = TRIALS) -> Dictionary:
	var manual: bool = AppSettings.manual_dice()
	AppSettings.set_manual_dice(false, false)
	var out: Dictionary = {"ok": str(test.get("sim", "")) != "", "with": {}, "without": {}}
	if out["ok"]:
		out["with"] = await _run(test, true, trials)
		out["without"] = await _run(test, false, trials)
	AppSettings.set_manual_dice(manual, false)
	return out


static func _run(test: Dictionary, with_rule: bool, trials: int) -> Dictionary:
	var sim: String = str(test.get("sim", ""))
	var s: Dictionary = {"trials": trials, "fired": 0, "error": "", "plan": "", "hits": 0.0, "destroyed": 0.0, "bailed": 0.0,
		"ranged": [0.0, 0.0, 0.0, 0.0], "volleys": int(test.get("volleys", 1))}
	for t in trials:
		var built: Array = build(test, with_rule)
		var st: BattleState = built[0]
		var a: UnitInstance = built[1]
		var b: UnitInstance = built[2]
		if sim == "range_in":
			var need: Dictionary = Combat.range_in_needed(a, a)
			if int(need["needed"]) <= 0:
				s["error"] = str(need.get("error", ""))
				continue
			if t == 0:
				s["plan"] = Lang.t("Range In on %s (%s)") % [TYRules.needed_text(int(need["needed"])), ", ".join(need["parts"])]
			var attempt: int = await Combat.range_in(st, a, int(need["needed"]), "test")
			s["ranged"][attempt] = float(s["ranged"][attempt]) + 1.0
			s["fired"] = int(s["fired"]) + 1
			continue
		for v in int(s["volleys"]):
			if v > 0:
				a.begin_turn()
				for m: TeamState in a.teams:
					m.fired.clear()
				a.fired_weapons.clear()
			var shooters: Array = []
			for m: TeamState in a.teams:
				if m.is_active() and not m.mounted():
					if not m.weapons.has(0):
						m.weapons.append(0)
					shooters.append(m)
			var targets: Array = []
			for m: TeamState in b.teams:
				if m.is_alive() and not m.mounted():
					targets.append(m)
			if targets.is_empty():
				break
			var res: Dictionary
			if sim == "bombard":
				res = await Combat.bombard_models(st, a, shooters, 0, b, targets, {"attempt": 1})
			else:
				var ctx: Dictionary = {"range_cm": 20, "facing": "front", "gone_to_ground": b.is_gone_to_ground(),
					"target_stationary": not b.moved()}
				ctx.merge(test.get("ctx", {}) as Dictionary, true)
				if t == 0 and v == 0:
					s["plan"] = Combat.plan_text(Combat.plan_models(a, shooters, 0, b, targets, ctx))
				res = await Combat.fire_models(st, a, shooters, 0, b, targets, ctx)
			if not res["ok"]:
				if str(s["error"]) == "":
					s["error"] = (Lang.t("turn %d: ") % (v + 1) if int(s["volleys"]) > 1 else "") + str(res["error"])
				continue
			if t == 0 and v == 0 and sim == "bombard":
				s["plan"] = Lang.t("hit on %s") % TYRules.needed_text(int(res.get("needed", 0)))
			s["fired"] = int(s["fired"]) + 1
			s["hits"] = float(s["hits"]) + float(res["hits"])
			s["destroyed"] = float(s["destroyed"]) + float(res["destroyed"])
			s["bailed"] = float(s["bailed"]) + float(res["bailed"])
	for key in ["hits", "destroyed", "bailed"]:
		s[key] = float(s[key]) / float(maxi(trials, 1))
	for i in 4:
		s["ranged"][i] = float(s["ranged"][i]) / float(maxi(trials, 1))
	return s


## The comparison as BBCode for a RichTextLabel.
static func result_bbcode(test: Dictionary, res: Dictionary) -> String:
	if not res["ok"]:
		return Lang.t("[i]No automatic comparison for this rule: open the test and play it.[/i]")
	var rule_name: String = str(test["rule"])
	var out: String = Lang.t("[b]%d tries each way, random dice.[/b]") % int(res["with"]["trials"]) + "\n"
	for key in ["with", "without"]:
		var s: Dictionary = res[key]
		out += "\n[b]%s[/b]\n" % (Lang.t("WITH %s") % rule_name if key == "with" else Lang.t("WITHOUT %s") % rule_name)
		if str(s["plan"]) != "":
			out += "   " + str(s["plan"]) + "\n"
		if str(test.get("sim", "")) == "range_in":
			out += Lang.t("   Ranged In: first attempt %d%%, second %d%%, third %d%%, failed %d%%") % [
					roundi(float(s["ranged"][1]) * 100.0), roundi(float(s["ranged"][2]) * 100.0),
					roundi(float(s["ranged"][3]) * 100.0), roundi(float(s["ranged"][0]) * 100.0)] + "\n"
			continue
		if int(s["fired"]) == 0:
			out += "   [color=#b35a00]%s[/color]\n" % TYRules.esc(Lang.t("Cannot fire: %s") % str(s["error"]))
			continue
		if str(s["error"]) != "":
			out += "   [color=#b35a00]%s[/color]\n" % TYRules.esc(Lang.t("Sometimes cannot fire: %s") % str(s["error"]))
		out += Lang.t("   on average per try: [b]%.2f[/b] hits, [b]%.2f[/b] models destroyed, [b]%.2f[/b] Bailed Out") % [
				float(s["hits"]), float(s["destroyed"]), float(s["bailed"])] + "\n"
	return out
