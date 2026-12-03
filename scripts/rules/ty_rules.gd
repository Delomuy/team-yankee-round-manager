class_name TYRules
extends RefCounted
## Dice and rule helpers for Team Yankee. The core rules follow the rulebook text (Rules_clean.txt: Starting,
## Movement, Transports, Shooting, Saves, Pinned Down, Smoke and Artillery, pages 28-56); the special rules come from
## the Complete Special Rules download. Whenever a special rule changes a number, its name is put in the explanation.
## The dice are C# (csharp/rules/DiceRolls.cs) and so are the rules that roll nothing (csharp/rules/ShootingRules.cs);
## the functions here forward to them. A roll is a RollJob: job_result() waits for it when the dice are typed in.

const LONG_RANGE_CM: int = 40        # "range over 16"/40cm"          (as ShootingRules.LongRange)
const STAB_LIMIT_CM: int = 25        # "moves more than 10"/25cm"     (as ShootingRules.StabLimit)
const RADAR_BONUS_CM: int = 30       # Radar range at Aircraft        (as ShootingRules.RadarBonus)
const AUTO: int = -1                 # same marker the converter uses for AUTO / Unlimited

# ------------------------------------------------------------------ dice

## IMPORTANT: d6(), dice(), roll_to_hit(), score_dice(), roll_test() and cross_test() are coroutines: when
## Settings > "Type in every dice result myself" is on they wait for the user (autoload DiceInput). Always call them
## with `await`, and `await` every function that calls them. With the setting off they return at once.

## Waits for a roll made in C# (DiceRolls, CombatRolls) and returns what it gives: at once when the program rolled,
## after the player answered when the dice are typed in.
static func job_result(job: RollJob) -> Variant:
	if not job.finished:
		await job.done
	return job.result


## One die. `what` / `needed` are shown to the user when the results are typed in.
static func d6(what: String = "", needed: int = 0) -> int:
	return int(await job_result(DiceRolls.d6_job(what, needed)))


## `count` dice at once (one question to the user for all of them).
static func dice(count: int, what: String = "", needed: int = 0) -> Array:
	return await job_result(DiceRolls.dice_job(count, what, needed))


## Rolls `count` dice needing `needed` or more. Scores of 7+ need a 6 followed by 5+, 8+ needs 6 then 6.
## Returns {"results": [{"roll","second","hit"}...], "hits": int}
static func roll_to_hit(count: int, needed: int, what: String = "To hit") -> Dictionary:
	return await job_result(DiceRolls.roll_to_hit_job(count, needed, what))


## Scores already rolled dice ({"roll"} entries, changed in place) against `needed`+ and rolls the second dice of
## 7+ / 8+ for every 6 (one batch). Returns the number of hits.
static func score_dice(results: Array, needed: int, what: String = "To hit") -> int:
	return int(await job_result(DiceRolls.score_dice_job(results, needed, what)))


## Whether a die that showed `r` hits on `needed`+ (a 3+ is passed by a 3, 4, 5 or 6). For 7+ / 8+ a 6 must be
## followed by a `second` roll of 5+ / 6+ (0 = no second roll made). Returns {"roll", "second", "hit"}. Rolls nothing.
static func hit_from_roll(r: int, needed: int, second: int = 0) -> Dictionary:
	if needed <= 6:
		return {"roll": r, "second": 0, "hit": r >= needed}
	if needed > 8 or r < 6:
		return {"roll": r, "second": 0, "hit": false}
	return {"roll": r, "second": second, "hit": second >= needed - 2}


## Rolls a single test needing `needed`+. needed == AUTO passes automatically, needed <= 0 is "not possible".
static func roll_test(needed: int, what: String = "Test") -> Dictionary:
	return await job_result(DiceRolls.roll_test_job(needed, what))


static func cross_test(u: UnitInstance) -> Dictionary:
	return await job_result(DiceRolls.cross_test_job(u))

# ------------------------------------------------------------------ text helpers

static func needed_text(n: int) -> String:
	return DiceRolls.NeededText(n)


static func fmt_dice(results: Array) -> String:
	return DiceRolls.FmtDice(results)


static func esc(s: String) -> String:
	return s.replace("[", "[lb]")


# ------------------------------------------------------------------ rules that roll nothing (ShootingRules)

static func cross_number(u: UnitInstance) -> int:
	return ShootingRules.cross_number(u)


static func weapons_firing_modifier(weapons: int) -> int:
	return ShootingRules.weapons_firing_modifier(weapons)


static func bombard_needed(shooter: UnitInstance, w: WeaponData, target: UnitInstance, weapons: int, ctx: Dictionary) -> Dictionary:
	return ShootingRules.bombard_needed(shooter, w, target, weapons, ctx)


static func norm(s: String) -> String:
	return ShootingRules.norm(s)


static func weapon_has(w: WeaponData, rule: String) -> bool:
	return ShootingRules.weapon_has(w, rule)


static func unit_has(u: UnitData, rule: String) -> bool:
	return ShootingRules.unit_has(u, rule)


static func is_aa_weapon(w: WeaponData) -> bool:
	return ShootingRules.is_aa_weapon(w)


static func is_mg(w: WeaponData) -> bool:
	return ShootingRules.is_mg(w)


static func is_aa_mg(w: WeaponData) -> bool:
	return ShootingRules.is_aa_mg(w)


static func is_bombardment(w: WeaponData) -> bool:
	return ShootingRules.is_bombardment(w)


static func default_teams_for_weapon(u: UnitInstance, w: WeaponData) -> int:
	return ShootingRules.default_teams_for_weapon(u, w)


static func special_armour_vs_heat(u: UnitInstance, facing: String, w: WeaponData, model: TeamState = null) -> int:
	return ShootingRules.special_armour_vs_heat(u, facing, w, model)


static func armour_rule(target: UnitInstance, facing: String, w: WeaponData, model: TeamState = null) -> String:
	return ShootingRules.armour_rule(target, facing, w, model)


static func armour_value(target: UnitInstance, facing: String, w: WeaponData, model: TeamState = null) -> int:
	return ShootingRules.armour_value(target, facing, w, model)


static func armour_mix_text(target: UnitInstance, models: Array, facing: String, w: WeaponData) -> String:
	return ShootingRules.armour_mix_text(target, models, facing, w)


static func target_eligibility(shooter: UnitInstance, w: WeaponData, target: UnitInstance,
		target_stationary: bool, bulletproof: bool) -> Dictionary:
	return ShootingRules.target_eligibility(shooter, w, target, target_stationary, bulletproof)


static func max_range(w: WeaponData, target: UnitInstance) -> int:
	return ShootingRules.max_range(w, target)


static func effective_rof(shooter: UnitInstance, w: WeaponData, defensive: bool = false) -> int:
	return ShootingRules.effective_rof(shooter, w, defensive)


static func to_hit_needed(shooter: UnitInstance, w: WeaponData, target: UnitInstance, ctx: Dictionary,
		rof_one_penalty: bool) -> Dictionary:
	return ShootingRules.to_hit_needed(shooter, w, target, ctx, rof_one_penalty)
