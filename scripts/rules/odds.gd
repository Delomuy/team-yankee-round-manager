class_name Odds
extends RefCounted
## Chances of a shot or bombardment, worked out before any die is rolled (rolls nothing, logs nothing).
## Follows the same rules as Combat: to hit (7+ / 8+ second roll), armour save (bounce / equal / penetrate),
## Firepower (with the re-roll against Aircraft), Infantry saves (Brutal, Bulletproof Cover), Bailed Out again =
## Remount test. Every model's hits are worked out exactly; models are treated as independent of each other (a volley
## gives its highest dice to the hardest to-hit numbers, and passengers riding on top are left out), so the result is
## an estimate. Used by the explanations of ShootingPanel and ArtilleryPanel.


## Chance of passing a test that needs `need`+ on one die (0 or less = cannot pass).
static func pass_chance(need: int) -> float:
	if need <= 0:
		return 0.0
	return clampf((7.0 - need) / 6.0, 0.0, 1.0)


## Chance of one to-hit die hitting on `needed`+ (7+ / 8+ = a 6, then 5+ / 6+).
static func hit_chance(needed: int) -> float:
	if needed <= 6:
		return clampf((7.0 - maxi(needed, 1)) / 6.0, 0.0, 1.0)
	if needed <= 8:
		return pass_chance(needed - 2) / 6.0
	return 0.0


## What one hit of weapon `w` does to model `m` of `target`. rctx as for Combat.resolve_hit (facing, range_cm,
## bulletproof). Returns {"destroy", "bail"} for a model that is in action, and "from_bailed" = chance a model that
## is already Bailed Out is Destroyed by the hit (it bails again and fails its Remount test).
static func hit_effect(w: WeaponData, shooter: UnitInstance, target: UnitInstance, m: TeamState, rctx: Dictionary) -> Dictionary:
	var fp: float = pass_chance(w.firepower)
	if Combat._fp_reroll_applies(w, shooter, target):
		fp *= fp                                         # successful Firepower tests are re-rolled
	var d: float = 0.0
	var b: float = 0.0
	if target.uses_armour():
		var facing: String = str(rctx.get("facing", "front"))
		var heat: bool = TYRules.weapon_has(w, "HEAT")
		var bonus: int = 1 if (int(rctx.get("range_cm", 0)) > TYRules.LONG_RANGE_CM and not heat) else 0
		var armour: int = TYRules.armour_value(target, facing, w, m) + bonus
		var equal: int = 0
		var less: int = 0
		for r in range(1, 7):
			if r + armour == w.anti_tank:
				equal += 1
			elif r + armour < w.anti_tank:
				less += 1
		d = less / 6.0 * fp
		b = equal / 6.0 * fp + less / 6.0 * (1.0 - fp)
	else:
		var save: int = target.save_value()
		if save <= 0:
			d = 1.0
		else:
			var ps: float = pass_chance(save)
			if TYRules.weapon_has(w, "Brutal") and (target.is_ground() or target.is_unarmoured()):
				ps *= ps                                 # successful saves are re-rolled
			var fail: float = 1.0 - ps
			var covered: bool = target.is_ground() and (bool(rctx.get("bulletproof", false)) or m.in_building or target.foxholes)
			d = fail * fp if (covered or target.is_air()) else fail
	var need: int = target.data.remount if target.data.remount > 0 else target.data.courage
	var remount: float = pass_chance(need)
	return {"destroy": d, "bail": b, "from_bailed": d + b * (1.0 - remount)}


## Chances of 0, 1, 2 ... hits from `n` dice that each hit with chance `p`.
static func hit_spread(n: int, p: float) -> Array:
	var dist: Array = [1.0]
	for i in n:
		var nxt: Array = []
		nxt.resize(dist.size() + 1)
		nxt.fill(0.0)
		for k in dist.size():
			nxt[k] += float(dist[k]) * (1.0 - p)
			nxt[k + 1] += float(dist[k]) * p
		dist = nxt
	return dist


static func _convolve(a: Array, b: Array) -> Array:
	var out: Array = []
	out.resize(a.size() + b.size() - 1)
	out.fill(0.0)
	for i in a.size():
		for j in b.size():
			out[i + j] += float(a[i]) * float(b[j])
	return out


## [in action, Bailed Out, Destroyed] after one more hit.
static func _one_hit(v: Array, eff: Dictionary) -> Array:
	var d: float = float(eff["destroy"])
	var b: float = float(eff["bail"])
	var fb: float = float(eff["from_bailed"])
	return [float(v[0]) * (1.0 - d - b), float(v[0]) * b + float(v[1]) * (1.0 - fb), float(v[2]) + float(v[0]) * d + float(v[1]) * fb]


## Works out the chances. `entries`: [{"unit": UnitInstance, "model": TeamState, "shots": int, "p_hit": float,
## "eff": hit_effect(...)}] (a model may have several entries, e.g. shots from two units; they are taken in order).
## bombard = true: any hit Pins Down an Infantry / Unarmoured unit. Returns one Dictionary per target unit, in the
## order first met: {"unit", "models": [{"model", "dead", "out"}], "all_dead", "all_out", "expected", "pin" (-1 =
## cannot be / already Pinned Down), "whole" (every living model of the unit is targeted), "armour" (bool)}.
static func estimate(entries: Array, bombard: bool = false) -> Array:
	var units: Array = []
	var by_unit: Dictionary = {}
	for e in entries:
		var u: UnitInstance = e["unit"]
		if not by_unit.has(u):
			by_unit[u] = {"unit": u, "order": [], "state": {}, "hits": [1.0]}
			units.append(u)
		var rec: Dictionary = by_unit[u]
		var m: TeamState = e["model"]
		if not (rec["state"] as Dictionary).has(m):
			(rec["order"] as Array).append(m)
			rec["state"][m] = [0.0, 1.0, 0.0] if m.status == TeamState.Status.BAILED_OUT else [1.0, 0.0, 0.0]
		var spread: Array = hit_spread(int(e["shots"]), float(e["p_hit"]))
		rec["hits"] = _convolve(rec["hits"], spread)
		var v: Array = rec["state"][m]
		var after: Array = [0.0, 0.0, 0.0]
		var cur: Array = v
		for k in spread.size():
			for s in 3:
				after[s] += float(spread[k]) * float(cur[s])
			cur = _one_hit(cur, e["eff"])
		rec["state"][m] = after
	var out: Array = []
	for u: UnitInstance in units:
		var rec: Dictionary = by_unit[u]
		var res: Dictionary = {"unit": u, "models": [], "all_dead": 1.0, "all_out": 1.0, "expected": 0.0, "pin": -1.0,
				"armour": u.uses_armour()}
		for m: TeamState in rec["order"]:
			var v: Array = rec["state"][m]
			var dead: float = float(v[2])
			var knocked: float = float(v[1]) + float(v[2])
			(res["models"] as Array).append({"model": m, "dead": dead, "out": knocked})
			res["all_dead"] = float(res["all_dead"]) * dead
			res["all_out"] = float(res["all_out"]) * knocked
			res["expected"] = float(res["expected"]) + dead
		var living: int = 0
		for t: TeamState in u.teams:
			if t.is_alive() and not t.mounted():
				living += 1
		res["whole"] = living == (rec["order"] as Array).size()
		if u.can_be_pinned() and not u.pinned:
			var need: int = 1 if bombard else maxi((8 if u.teams.size() >= 12 else 5) - u.hits_taken, 0)
			var p: float = 0.0
			var hits: Array = rec["hits"]
			for k in hits.size():
				if k >= need:
					p += float(hits[k])
			res["pin"] = p
		out.append(res)
	return out


## Adds up several estimate() results of the same targets, each times its weight (e.g. one per Range In attempt;
## weights may add up to less than 1: the rest is "nothing happens").
static func mix(results: Array, weights: Array) -> Array:
	if results.is_empty():
		return []
	var out: Array = []
	for i in (results[0] as Array).size():
		var base: Dictionary = results[0][i]
		var r: Dictionary = {"unit": base["unit"], "whole": base["whole"], "armour": base["armour"], "models": [],
				"all_dead": 0.0, "all_out": 0.0, "expected": 0.0, "pin": -1.0 if float(base["pin"]) < 0.0 else 0.0}
		for j in (base["models"] as Array).size():
			(r["models"] as Array).append({"model": base["models"][j]["model"], "dead": 0.0, "out": 0.0})
		for n in results.size():
			var src: Dictionary = results[n][i]
			var wt: float = float(weights[n])
			for key in ["all_dead", "all_out", "expected"]:
				r[key] = float(r[key]) + wt * float(src[key])
			if float(r["pin"]) >= 0.0:
				r["pin"] = float(r["pin"]) + wt * float(src["pin"])
			for j in (r["models"] as Array).size():
				r["models"][j]["dead"] = float(r["models"][j]["dead"]) + wt * float(src["models"][j]["dead"])
				r["models"][j]["out"] = float(r["models"][j]["out"]) + wt * float(src["models"][j]["out"])
		out.append(r)
	return out


static func pct(p: float) -> String:
	if p <= 0.0:
		return "0%"
	if p >= 1.0:
		return "100%"
	if p < 0.01:
		return "<1%"
	if p > 0.99:
		return ">99%"
	return "%d%%" % roundi(p * 100.0)


const GOOD_COLOUR := "#1f7a2a"     # more than 66 %
const MID_COLOUR := "#a87a00"      # 33 % to 66 % (dark yellow: readable on the parchment)
const BAD_COLOUR := "#b02222"      # less than 33 %


## pct(p) coloured by how good it is for the shooter: green over 66 %, red under 33 %, yellow in between.
static func pct_coloured(p: float) -> String:
	var c: String = GOOD_COLOUR if p > 0.66 else (BAD_COLOUR if p < 0.33 else MID_COLOUR)
	return "[color=%s][b]%s[/b][/color]" % [c, pct(p)]


## The estimate as explanation lines (BBCode), one block per target unit.
static func bbcode(results: Array) -> String:
	var text: String = ""
	for r in results:
		var u: UnitInstance = r["unit"]
		var n: int = (r["models"] as Array).size()
		var what: String = Lang.t("the whole unit") if bool(r["whole"]) else (Lang.t("all %d chosen model(s)") % n)
		text += Lang.t("      %s: %s chance to destroy %s") % [TYRules.esc(u.label), pct_coloured(float(r["all_dead"])), what]
		if bool(r["armour"]):
			text += Lang.t(", %s to destroy or Bail Out every one") % pct_coloured(float(r["all_out"]))
		text += Lang.t("; about %.1f of %d destroyed") % [float(r["expected"]), n]
		if float(r["pin"]) >= 0.0:
			text += Lang.t("; Pinned Down: %s") % pct_coloured(float(r["pin"]))
		text += "\n"
		var per: PackedStringArray = []
		for mm in r["models"]:
			var s: String = "%s %s" % [(mm["model"] as TeamState).code, pct_coloured(float(mm["dead"]))]
			if bool(r["armour"]) and float(mm["out"]) > float(mm["dead"]) + 0.005:
				s += Lang.t(" (%s out)") % pct_coloured(float(mm["out"]))
			per.append(s)
		text += Lang.t("            each model destroyed: %s\n") % ", ".join(per)
	return text
