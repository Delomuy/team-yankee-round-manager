class_name Combat
extends RefCounted
## Resolves shooting, bombardments and assaults. Every function works on UnitInstance / TeamState
## objects and writes what happened to the BattleState log (BBCode). Both halves are C#: the planning that rolls no
## dice in csharp/rules/CombatPlan.cs, the rolling and resolving in csharp/rules/CombatRolls.cs. The functions here
## forward to them; a rolling one waits for its RollJob (TYRules.job_result), so callers still `await` them.


# =========================================================================== helpers

static func _err(state: BattleState, msg: String) -> Dictionary:
	state.log_line("[color=#b35a00](!) %s[/color]" % TYRules.esc(msg))
	return {"ok": false, "error": msg}


## Hits are spread evenly over the teams, starting with `start` (the target team). Returns
## [{"team": TeamState, "count": int}] ordered by team.
static func _allocate(n_hits: int, teams: Array, start: int) -> Array:
	return CombatPlan.allocate(n_hits, teams, start)


# ------------------------------------------------------------------ dice shown in the dice tray

## Every save, armour save, Firepower and Remount die rolled since begin_rolls() is kept by CombatRolls for the dice
## animation: [{"group", "roll", "hit" (true = good for the one who rolls), "who"}].

## Call before resolving a shot, bombardment or assault roll, then show roll_groups() in the DiceTray.
static func begin_rolls() -> void:
	CombatRolls.begin_rolls()


static func _note(group: String, roll: int, good: bool, who: String) -> void:
	CombatRolls.note(group, roll, good, who)


## The dice of the last resolution as titled groups for DiceTray.play_groups(): the to-hit dice first, then the
## saves, armour saves, Firepower tests and Remount rolls that followed.
static func roll_groups(to_hit: Array, to_hit_title: String = "To hit  (green = hit)") -> Array:
	return CombatRolls.roll_groups(to_hit, to_hit_title)


# =========================================================================== one hit

## Resolves one hit on one team. rctx keys: facing ("front"/"side"/"top"), range_cm, bulletproof,
## reroll_saves, no_save (assault: no saves for Infantry or Unarmoured).
## Returns "destroyed", "bailed", "saved" (no effect) or "skip".
static func resolve_hit(state: BattleState, w: WeaponData, shooter: UnitInstance, target: UnitInstance,
		team: TeamState, rctx: Dictionary) -> String:
	return await TYRules.job_result(CombatRolls.resolve_hit(state, w, shooter, target, team, rctx))


## Rules p.37. Passengers ON a tank are hit every time the tank is hit (Infantry Save, no Bulletproof Cover).
## Passengers of a Destroyed transport each roll one Infantry Save; the survivors get out and are Pinned Down
## (in an aircraft they are Destroyed with it).
static func _hit_passengers(state: BattleState, w: WeaponData, shooter: UnitInstance, carrier: TeamState, hits: int, rctx: Dictionary) -> void:
	await TYRules.job_result(CombatRolls.hit_passengers(state, w, shooter, carrier, hits, rctx))


# =========================================================================== direct fire

## Works out (without rolling or logging) what a shot would need. Used for the live preview and by
## fire_weapon. ctx keys: range_cm, concealed, gone_to_ground, out_of_command, smoke, night,
## bulletproof, target_stationary, defensive, bombard.
## Returns {"ok": false, "error"} or {"ok": true, "w", "rof", "teams", "dice", "needed", "parts", "warnings"}.
static func plan_shot(shooter: UnitInstance, widx: int, teams_firing: int, target: UnitInstance,
		ctx: Dictionary) -> Dictionary:
	return CombatPlan.plan_shot(shooter, widx, teams_firing, target, ctx)


static func plan_text(plan: Dictionary) -> String:
	return CombatPlan.plan_text(plan)


## Rolls and resolves one shot. Also used for Defensive Fire in assaults (ctx.defensive = true).
## target_team_idx: index into target.alive_teams() that receives the first hit.
static func fire_weapon(state: BattleState, shooter: UnitInstance, widx: int, teams_firing: int,
		target: UnitInstance, target_team_idx: int, ctx: Dictionary) -> Dictionary:
	return await TYRules.job_result(CombatRolls.fire_weapon(state, shooter, widx, teams_firing, target, target_team_idx, ctx))


## Model-to-model shooting: `models` (models of `shooter` that all have weapon `widx`) shoot at `target_models`
## (models of `target`). ctx.shots (optional) = how many shots (dice) go at each target model, in the same order;
## their total cannot exceed the combined ROF. Without it every die is rolled and the hits are spread over the
## target models in the order given.
## Returns {"ok": false, "error"} or {"ok": true, "plan", "results" (the to-hit dice), "hits", "destroyed", "bailed"}.
static func fire_models(state: BattleState, shooter: UnitInstance, models: Array, widx: int,
		target: UnitInstance, target_models: Array, ctx: Dictionary) -> Dictionary:
	return await TYRules.job_result(CombatRolls.fire_models(state, shooter, models, widx, target, target_models, ctx))


## "Which weapons can fire" (rules p.38): a Tank or Aircraft Team fires all of its MGs OR one other weapon; an
## Infantry Team fires only one of its weapons. Returns why model `m` cannot fire weapon `widx` as well ("" = it can).
static func fire_limit(shooter: UnitInstance, m: TeamState, widx: int) -> String:
	return CombatPlan.fire_limit(shooter, m, widx)


## The most shots these models can fire with weapon `widx` right now: models x ROF (the ROF of how THEY moved).
static func max_shots(shooter: UnitInstance, models: Array, widx: int) -> int:
	return CombatPlan.max_shots(shooter, models, widx)


## plan_shot for chosen models (no rolling). Same result keys as plan_shot.
static func plan_models(shooter: UnitInstance, models: Array, widx: int, target: UnitInstance, target_models: Array,
		ctx: Dictionary) -> Dictionary:
	return CombatPlan.plan_models(shooter, models, widx, target, target_models, ctx)


# =========================================================================== volleys over several units

## The index of the weapon called `weapon_name` among the weapons model `m` of unit `u` can fire (-1 = none).
## Weapons are matched by name so that models of the same kind from different cards fire together.
static func weapon_index(u: UnitInstance, m: TeamState, weapon_name: String) -> int:
	return CombatPlan.weapon_index(u, m, weapon_name)


## The shooting models grouped by unit, in the order they were picked:
## [{"unit": UnitInstance, "models": Array, "widx": int, "capacity": int (models x ROF)}].
static func volley_groups(state: BattleState, shooters: Array, weapon_name: String) -> Array:
	return CombatPlan.volley_groups(state, shooters, weapon_name)


## Splits a volley into parts with one shooting unit and one target unit each, the shape fire_models takes.
## shooters: models of one kind from any of the player's units; targets: models of any enemy units, shots[i] aimed
## at targets[i]. The shots are handed to the shooting units in the order they were picked, each up to its
## models x ROF. `keys` (optional, one per target): targets of one unit with different keys go into different parts
## (each target model has its own range and situation; the key says which models share one).
## Returns {"ok", "error", "groups" (volley_groups), "parts": [{"group", "shooter", "models", "widx",
## "target", "targets", "shots"}]}.
static func split_volley(state: BattleState, shooters: Array, weapon_name: String, targets: Array, shots: Array,
		keys: Array = []) -> Dictionary:
	return CombatPlan.split_volley(state, shooters, weapon_name, targets, shots, keys)


## The shooting ctx of one part of a volley: ctx_for keyed by the part's first target model, else by its target unit.
static func part_ctx(ctx_for: Dictionary, part: Dictionary) -> Dictionary:
	return CombatPlan.part_ctx(ctx_for, part)


## Plans every part of a split volley (no rolling). ctx_for: target TeamState (or target UnitInstance) -> shooting
## ctx (range, facing, concealed ...) for it. Returns {"ok", "error", "plans" (one per part, same order)}.
static func plan_volley(split: Dictionary, ctx_for: Dictionary) -> Dictionary:
	return CombatPlan.plan_volley(split, ctx_for)


## Rolls the to-hit dice of a whole volley at once and hands them out: the highest results go to the part with the
## highest to-hit number, the next to the next, and so on (parts needing the same number keep their order).
## Returns one Array of first-die results per part (same order as `parts`).
static func volley_dice(state: BattleState, parts: Array, plans: Array) -> Array:
	return await TYRules.job_result(CombatRolls.volley_dice(state, parts, plans))


## Rolls a whole volley: checks every part first, then fires them one after the other. Shooting models that got no
## shot are marked as fired as well (they were chosen to shoot). Call Combat.begin_rolls() first.
## Returns {"ok", "error", "plans", "results" (all to-hit dice), "hits", "destroyed", "bailed"}.
static func fire_volley(state: BattleState, split: Dictionary, ctx_for: Dictionary) -> Dictionary:
	return await TYRules.job_result(CombatRolls.fire_volley(state, split, ctx_for))


## Defensive Fire against an assaulting unit: Halted ROF (Moving if Pinned Down), hits Side armour.
static func defensive_fire(state: BattleState, defender: UnitInstance, widx: int, teams: int,
		attacker: UnitInstance) -> Dictionary:
	return await TYRules.job_result(CombatRolls.defensive_fire(state, defender, widx, teams, attacker))


# =========================================================================== artillery

## Rolls to Range In: up to three attempts on the spotter's Skill. Returns {"attempt": 1..3, or 0 if failed}.
static func range_in(state: BattleState, spotter: UnitInstance, needed: int, label: String) -> int:
	return int(await TYRules.job_result(CombatRolls.range_in(state, spotter, needed, label)))


## One group of teams under the Template. ctx: attempt (1-3), no_spotter (bool), repeat (bool).
static func bombard_group(state: BattleState, shooter: UnitInstance, widx: int, weapons_firing: int,
		target: UnitInstance, teams_under: int, ctx: Dictionary) -> Dictionary:
	return await TYRules.job_result(CombatRolls.bombard_group(state, shooter, widx, weapons_firing, target, teams_under, ctx))


## Model-based bombardment: `models` of `shooter` fire bombardment weapon `widx`; `under` = the models of `target`
## that are under the Template (one die each). Call once per enemy unit under the Template (ctx.continue = true for
## the second and later units, so One Shot weapons are not refused).
static func bombard_models(state: BattleState, shooter: UnitInstance, models: Array, widx: int,
		target: UnitInstance, under: Array, ctx: Dictionary) -> Dictionary:
	return await TYRules.job_result(CombatRolls.bombard_models(state, shooter, models, widx, target, under, ctx))


## The models of `target` in `under_models` are under the Template: one die each (rules p.53-54).
## ctx: attempt (1-3), no_los, smoke, night, gone_to_ground, continue (second and later units of one bombardment).
static func bombard_under(state: BattleState, shooter: UnitInstance, widx: int, weapons_firing: int,
		target: UnitInstance, under_models: Array, ctx: Dictionary) -> Dictionary:
	return await TYRules.job_result(CombatRolls.bombard_under(state, shooter, widx, weapons_firing, target, under_models, ctx))


## Why this unit cannot fire a Bombardment now ("" = it can). Rules p.51: not after Moving (unless Aircraft), not
## while Pinned Down (unless an Armoured Tank Team), not after a Dig In order.
static func bombard_problem(shooter: UnitInstance) -> String:
	return CombatPlan.bombard_problem(shooter)


## Score the Spotting Team needs to Range In (rules p.53): the worse Skill of the spotter and the artillery unit,
## one less for an Observer. Returns {"needed", "parts"}; needed 0 = this team cannot spot (see "error").
static func range_in_needed(spotter: UnitInstance, battery: UnitInstance) -> Dictionary:
	return CombatPlan.range_in_needed(spotter, battery)


static func smoke_bombard(state: BattleState, shooter: UnitInstance, widx: int, weapons_firing: int) -> Dictionary:
	return CombatRolls.smoke_bombard(state, shooter, widx, weapons_firing)


# =========================================================================== assault

## The Top-armour attack every Infantry team can make in an Assault: Anti-tank 2, Firepower 1+.
static func assault_top_weapon() -> WeaponData:
	return CombatPlan.assault_top_weapon()


static func contact_remaining(contact: Array) -> int:
	return CombatPlan.contact_remaining(contact)


## Assaulting teams roll to hit and the hits are resolved against the defenders in contact.
## w / facing: the weapon an attack on a tank uses ("side" with its Anti-tank, or "top" with AT 2 / FP 1+).
static func assault_attack(state: BattleState, attacker: UnitInstance, att_teams: int, defender: UnitInstance,
		contact: Array, needed: int, w: WeaponData, facing: String) -> Dictionary:
	return await TYRules.job_result(CombatRolls.assault_attack(state, attacker, att_teams, defender, contact, needed, w, facing))


