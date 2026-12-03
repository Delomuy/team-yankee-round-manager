using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The half of Combat that rolls: one hit (saves, armour, Firepower, Bailed Out / Remount, passengers), shots of
/// chosen models, volleys over several units, Defensive Fire, Ranging In, bombardments, Smoke Bombardments and
/// assaults. Everything is written to the battle's event log. The planning (no dice) is CombatPlan.
///
/// The async methods may wait for typed-in dice (DiceRolls). GDScript calls the snake_case functions, which return a
/// RollJob; Combat (scripts/rules/combat.gd) waits for it, so its callers still `await Combat.fire_models(...)`.
/// </summary>
[GlobalClass]
public partial class CombatRolls : RefCounted
{
	private const int Ok = 0, BailedOut = 1, Destroyed = 2;   // UnitDefs.Status
	private const int LongRange = 40;                         // TYRules.LONG_RANGE_CM

	// ------------------------------------------------------------------ dice shown in the dice tray

	private static readonly string[][] RollGroups =
	{
		new[] { "save", "Saves  (green = saved)" },
		new[] { "armour", "Armour saves: die + armour against Anti-tank  (green = bounced off)" },
		new[] { "firepower", "Firepower  (green = passed)" },
		new[] { "remount", "Bailed Out again: Remount  (green = stays in the fight)" },
	};

	/// <summary>Every save, armour save, Firepower and Remount die since begin_rolls(), for the dice animation.</summary>
	private static GArray _rolled = new();

	public static void begin_rolls() => _rolled = new GArray();

	public static void note(string group, int roll, bool good, string who) =>
			_rolled.Add(new GDict { { "group", group }, { "roll", roll }, { "hit", good }, { "second", 0 }, { "who", who } });

	/// <summary>The dice of the last resolution as titled groups for DiceTray.play_groups(): the to-hit dice first,
	/// then the saves, armour saves, Firepower tests and Remount rolls that followed.</summary>
	public static GArray roll_groups(GArray to_hit, string to_hit_title)
	{
		var result = new GArray();
		if (to_hit.Count > 0)
			result.Add(new GDict { { "title", to_hit_title }, { "dice", to_hit } });
		foreach (string[] g in RollGroups)
		{
			var dice = new GArray();
			foreach (Variant r in _rolled)
				if (r.AsGodotDictionary()["group"].AsString() == g[0])
					dice.Add(r);
			if (dice.Count > 0)
				result.Add(new GDict { { "title", g[1] }, { "dice", dice } });
		}
		return result;
	}

	// ------------------------------------------------------------------ helpers

	private static string Esc(string s) => DiceRolls.Esc(s);

	private static string Need(int n) => DiceRolls.NeededText(n);

	private static bool Has(WeaponData w, string rule) => ShootingRules.weapon_has(w, rule);

	private static bool B(GDict d, string key) => d.TryGetValue(key, out Variant v) && v.AsBool();

	private static int I(GDict d, string key, int fallback = 0) => d.TryGetValue(key, out Variant v) ? v.AsInt32() : fallback;

	private static string S(GDict d, string key, string fallback) => d.TryGetValue(key, out Variant v) ? v.AsString() : fallback;

	private static GArray A(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.AsGodotArray() : new GArray();

	/// <summary>Godot's clampi: the value, else min, else max (max wins when min &gt; max).</summary>
	private static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);

	private static GArray Models(IEnumerable<TeamState> list) => new(list.Select(m => (Variant)m));

	private static IEnumerable<TeamState> Each(GArray list)
	{
		foreach (Variant v in list)
			yield return v.As<TeamState>();
	}

	private static GDict Err(BattleState state, string message)
	{
		state.log_line($"[color=#b35a00](!) {Esc(message)}[/color]");
		return new GDict { { "ok", false }, { "error", message } };
	}

	private static void StatsRoll(BattleState state, UnitInstance shooter, int dice, int hits) =>
			state.stats?.record_roll(shooter, dice, hits);

	// ------------------------------------------------------------------ one hit

	private static async Task<GDict> FpTest(WeaponData w, UnitInstance shooter, UnitInstance target)
	{
		int need = w.firepower;
		int r = await DiceRolls.D6(Lang.Fill(Lang.T("Firepower test of %s against %s"), w.weapon_name, target.label), need);
		bool ok = need > 0 && r >= need;
		note("firepower", r, ok, w.weapon_name);
		string text = Lang.Fill(Lang.T("Firepower %d vs %s"), r, Need(need));
		if (ok && ShootingRules.fp_reroll_applies(w, shooter, target))
		{
			int r2 = await DiceRolls.D6(Lang.Fill(Lang.T("Firepower re-roll of %s against Aircraft (successful tests are re-rolled)"), w.weapon_name), need);
			ok = r2 >= need;
			note("firepower", r2, ok, w.weapon_name + " (re-roll)");
			text += Lang.Fill(Lang.T(" (Infantry and AA MGs re-roll successful Firepower against Aircraft: %d)"), r2);
		}
		text += ok ? " passed" : " failed";
		return new GDict { { "ok", ok }, { "text", text } };
	}

	private static async Task<string> Bail(BattleState state, UnitInstance target, TeamState team)
	{
		if (team.status == BailedOut)
		{
			// "If Bailed Out again, pass Motivation (or Remount) or Destroyed."
			int need = target.data.remount > 0 ? target.data.remount : target.data.courage;
			int r = await DiceRolls.D6(Lang.Fill(Lang.T("Remount test for %s (Bailed Out again)"), team.code), need);
			note("remount", r, need > 0 && r >= need, team.code);
			if (need > 0 && r >= need)
			{
				state.log_line(Lang.Fill(Lang.T("     already bailed out: Remount test %d vs %s passed, stays bailed out"), r, Need(need)));
				return "bailed";
			}
			team.status = Destroyed;
			state.log_line(Lang.Fill(Lang.T("     already bailed out: Remount test %d vs %s failed -> [color=#b02222][b]DESTROYED[/b][/color]"), r, Need(need)));
			return "destroyed";
		}
		team.status = BailedOut;
		state.log_line(Lang.T("     [color=#8a5a00][b]BAILED OUT[/b][/color]"));
		return "bailed";
	}

	/// <summary>Resolves one hit on one team. rctx keys: facing, range_cm, bulletproof, reroll_saves, no_save
	/// (assault). Returns "destroyed", "bailed", "saved" (no effect) or "skip".</summary>
	public static async Task<string> ResolveHit(BattleState state, WeaponData w, UnitInstance shooter, UnitInstance target,
			TeamState team, GDict rctx)
	{
		if (team.status == Destroyed)
			return "skip";
		string tag = $"[b]{Esc(team.team_name)}[/b]";
		if (target.uses_armour())
			return await ArmourSave(state, w, shooter, target, team, rctx, tag);
		if (B(rctx, "no_save"))
		{
			team.status = Destroyed;
			state.log_line(Lang.Fill(Lang.T("   - %s: no save allowed -> [color=#b02222][b]DESTROYED[/b][/color]"), tag));
			return "destroyed";
		}
		int save = target.save_value();
		if (save <= 0)
		{
			team.status = Destroyed;
			state.log_line(Lang.Fill(Lang.T("   - %s: no save -> [color=#b02222][b]DESTROYED[/b][/color]"), tag));
			return "destroyed";
		}
		int r = await DiceRolls.D6(Lang.Fill(Lang.T("Save for %s (hit by %s)"), team.code, w.weapon_name), save);
		bool saved = r >= save;
		note("save", r, saved, team.code);
		string text = Lang.Fill(Lang.T("Save %d vs %s"), r, Need(save));
		bool reroll = B(rctx, "reroll_saves");
		string whyReroll = "successful save re-rolled";
		if (Has(w, "Brutal") && (target.is_ground() || target.is_unarmoured()))
		{
			reroll = true;
			whyReroll = "special rule Brutal: successful save re-rolled";
		}
		if (saved && reroll)
		{
			int r2 = await DiceRolls.D6(Lang.Fill(Lang.T("Save re-roll for %s (%s)"), team.code, whyReroll), save);
			saved = r2 >= save;
			note("save", r2, saved, team.code + " (re-roll)");
			text += $" ({whyReroll}: {r2})";
		}
		if (saved)
		{
			state.log_line($"   - {tag}: {text} -> unharmed");
			return "saved";
		}
		bool covered = target.is_ground() && (B(rctx, "bulletproof") || team.in_building || target.foxholes);
		if (covered || target.is_air())
		{
			string why = "";
			if (covered)
				why = Lang.Fill(Lang.T("in Bulletproof Cover%s, "), team.in_building ? " (building)" : (target.foxholes ? " (Foxholes)" : ""));
			GDict fp = await FpTest(w, shooter, target);
			if (fp["ok"].AsBool())
			{
				team.status = Destroyed;
				state.log_line(Lang.Fill(Lang.T("   - %s: %s failed, %s%s -> [color=#b02222][b]DESTROYED[/b][/color]"), tag, text, why, fp["text"].AsString()));
				return "destroyed";
			}
			state.log_line(Lang.Fill(Lang.T("   - %s: %s failed, %s%s -> survives"), tag, text, why, fp["text"].AsString()));
			return "saved";
		}
		team.status = Destroyed;
		state.log_line(Lang.Fill(Lang.T("   - %s: %s failed -> [color=#b02222][b]DESTROYED[/b][/color]"), tag, text));
		return "destroyed";
	}

	private static async Task<string> ArmourSave(BattleState state, WeaponData w, UnitInstance shooter, UnitInstance target,
			TeamState team, GDict rctx, string tag)
	{
		string facing = S(rctx, "facing", "front");
		int rng = I(rctx, "range_cm");
		bool heat = Has(w, "HEAT");
		int armour = ShootingRules.armour_value(target, facing, w, team);
		int bonus = rng > LongRange && !heat ? 1 : 0;
		int at = w.anti_tank;
		int bounce = at - armour - bonus + 1;               // the die that makes the hit bounce off ("needs" only if 2..6)
		int roll = await DiceRolls.D6(Lang.Fill(Lang.T("Armour save for %s: die + %s armour %d must beat Anti-tank %d of %s"),
				team.code, facing, armour + bonus, at, w.weapon_name), bounce >= 2 && bounce <= 6 ? bounce : 0);
		int total = roll + armour + bonus;
		note("armour", roll, total > at, $"{team.code}: {roll} + {armour + bonus} = {total} against {at}");
		string notes = "";
		string special = ShootingRules.armour_rule(target, facing, w, team);
		if (special != "")
			notes += Lang.Fill(Lang.T(", special rule %s against HEAT"), special);
		if (bonus > 0)
			notes += Lang.Fill(Lang.T(", +1 range over %dcm"), LongRange);
		else if (rng > LongRange && heat)
			notes += Lang.T(", special rule HEAT: no +1 for long range");
		string head = Lang.Fill(Lang.T("   - %s (%s armour %d%s): D6 %d + %d = %d vs Anti-tank %d"),
				tag, facing, armour, notes, roll, armour + bonus, total, at);
		if (total > at)
		{
			state.log_line(head + Lang.T(" -> [color=#666666]no effect[/color]"));
			return "saved";
		}
		GDict fp = await FpTest(w, shooter, target);
		string fpText = fp["text"].AsString();
		if (total == at)
		{
			if (fp["ok"].AsBool())
			{
				state.log_line(head + " -> equal, " + fpText);
				return await Bail(state, target, team);
			}
			state.log_line(head + " -> equal, " + fpText + Lang.T(" -> no effect"));
			return "saved";
		}
		if (fp["ok"].AsBool())
		{
			team.status = Destroyed;
			state.log_line(head + " -> penetrated, " + fpText + " -> [color=#b02222][b]DESTROYED[/b][/color]");
			return "destroyed";
		}
		state.log_line(head + " -> penetrated, " + fpText);
		return await Bail(state, target, team);
	}

	private static async Task<GDict> ResolveAllocation(BattleState state, WeaponData w, UnitInstance shooter, UnitInstance target,
			GArray alloc, GDict rctx)
	{
		GDict before = state.stats != null ? BattleStats.snapshot(state) : new GDict();
		GDict res = await ResolveAllocationInner(state, w, shooter, target, alloc, rctx);
		if (state.stats != null)
		{
			int n = alloc.Sum(e => e.AsGodotDictionary()["count"].AsInt32());
			state.stats.credit(state, shooter, w.weapon_name, target, n, before);
		}
		return res;
	}

	private static async Task<GDict> ResolveAllocationInner(BattleState state, WeaponData w, UnitInstance shooter, UnitInstance target,
			GArray alloc, GDict rctx)
	{
		int destroyed = 0, bailed = 0;
		foreach (Variant ev in alloc)
		{
			GDict entry = ev.AsGodotDictionary();
			TeamState team = entry["team"].As<TeamState>();
			int n = entry["count"].AsInt32();
			for (int h = 0; h < n; h++)
			{
				string res = await ResolveHit(state, w, shooter, target, team, rctx);
				if (res == "destroyed")
					destroyed++;
				else if (res == "bailed")
					bailed++;
				if (team.status == Destroyed)
				{
					if (h < n - 1)
						state.log_line(Lang.Fill(Lang.T("     (%d further hit(s) on the destroyed team are wasted)"), n - 1 - h));
					break;
				}
			}
			await HitPassengers(state, w, shooter, team, n, rctx);
		}
		if (target.is_destroyed())
			state.log_line(Lang.Fill(Lang.T("   [b][color=#b04a10]%s is completely destroyed![/color][/b]"), state.tag(target)));
		return new GDict { { "destroyed", destroyed }, { "bailed", bailed } };
	}

	/// <summary>Rules p.37. Passengers ON a tank are hit every time the tank is hit (Infantry Save, no Bulletproof
	/// Cover). Passengers of a Destroyed transport each roll one Infantry Save; the survivors get out and are Pinned
	/// Down (in an aircraft they are Destroyed with it).</summary>
	public static async Task HitPassengers(BattleState state, WeaponData w, UnitInstance shooter, TeamState carrier, int hits, GDict rctx)
	{
		if (!carrier.is_vehicle)
			return;
		GArray riders = carrier.is_alive() ? state.passengers(carrier, true) : new GArray();
		foreach (TeamState r in Each(riders))
		{
			UnitInstance ru = state.unit_of(r);
			if (ru == null)
				continue;
			state.log_line(Lang.Fill(Lang.T("     %s rides on top of %s: it is hit as well (%d hit(s), Infantry Save, no Bulletproof Cover)"),
					Esc(r.code), Esc(carrier.code), hits));
			GDict c2 = rctx.Duplicate();
			c2["bulletproof"] = false;
			c2["no_save"] = false;
			for (int h = 0; h < hits; h++)
				if (r.is_alive())
					await ResolveHit(state, w, shooter, ru, r, c2);
			if (ru.register_hits(hits))
				state.log_line(Lang.Fill(Lang.T("     [color=#8a5a00]%s is Pinned Down![/color]"), state.tag(ru)));
		}
		if (carrier.is_alive())
			return;
		var inside = new List<(UnitInstance Unit, TeamState Model)>();
		foreach (Variant list in state.units)
			foreach (Variant uv in list.AsGodotArray())
			{
				UnitInstance u = uv.As<UnitInstance>();
				foreach (TeamState t in u.teams)
					if (t.carrier == carrier && t.is_alive())
						inside.Add((u, t));
			}
		foreach (var (pu, pm) in inside)
		{
			if (carrier.is_aircraft)
			{
				pm.status = Destroyed;
				state.log_line(Lang.Fill(Lang.T("     passenger %s is [color=#b02222][b]DESTROYED[/b][/color] with its aircraft"), Esc(pm.code)));
				continue;
			}
			int save = pu.save_value();
			int roll = await DiceRolls.D6(Lang.Fill(Lang.T("Save for passenger %s (its transport %s is Destroyed)"), pm.code, carrier.code), save);
			note("save", roll, save > 0 && roll >= save, pm.code + " (passenger)");
			if (save > 0 && roll >= save)
			{
				pm.dismount();
				if (pu.can_be_pinned())
					pu.pinned = true;
				state.log_line(Lang.Fill(Lang.T("     passenger %s: its transport is Destroyed, Infantry Save %d vs %s -> survives, gets out and is Pinned Down"),
						Esc(pm.code), roll, Need(save)));
			}
			else
			{
				pm.status = Destroyed;
				state.log_line(Lang.Fill(Lang.T("     passenger %s: its transport is Destroyed, Infantry Save %d vs %s -> [color=#b02222][b]DESTROYED[/b][/color]"),
						Esc(pm.code), roll, Need(save)));
			}
		}
	}

	// ------------------------------------------------------------------ direct fire

	private static GDict ResolveContext(GDict ctx, int rng) => new()
	{
		{ "facing", S(ctx, "facing", "front") }, { "range_cm", rng }, { "bulletproof", B(ctx, "bulletproof") }, { "reroll_saves", false },
	};

	/// <summary>Rolls and resolves one shot of a whole unit. Also used for Defensive Fire (ctx.defensive = true).
	/// target_team_idx: index into target.alive_teams() that receives the first hit.</summary>
	public static async Task<GDict> FireWeapon(BattleState state, UnitInstance shooter, int widx, int teams_firing,
			UnitInstance target, int target_team_idx, GDict ctx)
	{
		GDict plan = CombatPlan.plan_shot(shooter, widx, teams_firing, target, ctx);
		if (!plan["ok"].AsBool())
			return Err(state, plan["error"].AsString());
		WeaponData w = plan["w"].As<WeaponData>();
		bool defensive = B(ctx, "defensive");
		int rng = I(ctx, "range_cm");
		state.log_line("");
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] %s %s with %s at %dcm: %s"), state.tag(shooter),
				defensive ? Lang.T("fires Defensive Fire at") : Lang.T("shoots at"), state.tag(target), Esc(w.weapon_name), rng,
				CombatPlan.plan_text(plan)));
		GDict roll = await DiceRolls.RollToHit(plan["dice"].AsInt32(), plan["needed"].AsInt32(),
				Lang.Fill(Lang.T("%s: %s at %s with %s"), defensive ? "Defensive Fire" : "To hit", shooter.label, target.label, w.weapon_name));
		int hits = roll["hits"].AsInt32();
		GArray results = roll["results"].AsGodotArray();
		state.log_line(Lang.Fill(Lang.T("   dice: %s  ->  [b]%d hit(s)[/b]"), DiceRolls.FmtDice(results), hits));
		StatsRoll(state, shooter, results.Count, hits);
		if (!defensive)
		{
			shooter.fired_weapons[widx] = true;
			shooter.shot_this_turn = true;
		}
		if (Has(w, "One Shot"))
			shooter.used_once[widx] = true;
		int destroyed = 0, bailed = 0;
		if (hits > 0)
		{
			if (target.register_hits(hits))
				state.log_line(Lang.Fill(Lang.T("   [color=#8a5a00]%s is Pinned Down![/color]"), state.tag(target)));
			GArray alive = Models(target.alive_teams());
			int start = Clamp(target_team_idx, 0, Math.Max(alive.Count - 1, 0));
			GDict res = await ResolveAllocation(state, w, shooter, target, CombatPlan.allocate(hits, alive, start), ResolveContext(ctx, rng));
			destroyed = res["destroyed"].AsInt32();
			bailed = res["bailed"].AsInt32();
		}
		state.touch();
		return new GDict { { "ok", true }, { "hits", hits }, { "destroyed", destroyed }, { "bailed", bailed } };
	}

	/// <summary>Model-to-model shooting: `models` (of `shooter`, all with weapon `widx`) shoot at `target_models` (of
	/// `target`). ctx.shots = shots at each target model (in order), ctx.rolls = first dice already rolled by a volley.
	/// Returns {"ok": false, "error"} or {"ok": true, "plan", "results", "hits", "destroyed", "bailed"}.</summary>
	public static async Task<GDict> FireModels(BattleState state, UnitInstance shooter, GArray models, int widx,
			UnitInstance target, GArray target_models, GDict ctx)
	{
		GDict plan = CombatPlan.plan_models(shooter, models, widx, target, target_models, ctx);
		if (!plan["ok"].AsBool())
			return Err(state, plan["error"].AsString());
		WeaponData w = plan["w"].As<WeaponData>();
		int rng = I(ctx, "range_cm");
		string codes = string.Join(", ", Each(models).Select(m => m.code));
		string tcodes = string.Join(", ", Each(target_models).Select(m => m.code));
		state.log_line("");
		bool defensive = B(ctx, "defensive");
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] (%s) %s %s (%s) with %s at %dcm: %s"), state.tag(shooter), codes,
				defensive ? Lang.T("fires Defensive Fire at") : Lang.T("shoots at"), state.tag(target), tcodes,
				Esc(w.weapon_name), rng, CombatPlan.plan_text(plan)));
		GArray shots = A(ctx, "shots");
		var perTarget = new List<int>();                 // hits on each target model (only with ctx.shots)
		GArray allResults = new();
		int hits = 0;
		GArray given = A(ctx, "rolls");                  // first dice already rolled by fire_volley (volley_dice)
		string what = Lang.Fill(Lang.T("To hit: %s (%s) at %s with %s"), shooter.label, codes, target.label, w.weapon_name);
		int needed = plan["needed"].AsInt32();
		if (shots.Count == target_models.Count && shots.Count > 0)
		{
			int total = shots.Sum(n => n.AsInt32());
			if (given.Count < total)                     // all the dice of this shot in one go
			{
				GArray more = await DiceRolls.Dice(total - given.Count, what, needed);
				given = given.Duplicate();
				given.AddRange(more);
			}
			var diceList = new GArray();
			for (int k = 0; k < total; k++)
				diceList.Add(new GDict { { "roll", given[k].AsInt32() }, { "second", 0 }, { "hit", false } });
			await DiceRolls.ScoreDice(diceList, needed, what);
			int next = 0;
			for (int i = 0; i < target_models.Count; i++)
			{
				int count = shots[i].AsInt32();
				var part = new GArray();
				for (int k = next; k < Math.Min(next + count, diceList.Count); k++)
					part.Add(diceList[k]);
				next += count;
				int partHits = part.Count(d => d.AsGodotDictionary()["hit"].AsBool());
				allResults.AddRange(part);
				hits += partHits;
				perTarget.Add(partHits);
				state.log_line(Lang.Fill(Lang.T("   %d shot(s) at %s: %s  ->  [b]%d hit(s)[/b]"), count, target_models[i].As<TeamState>().code,
						DiceRolls.FmtDice(part), partHits));
			}
		}
		else
		{
			GDict roll = await DiceRolls.RollToHit(plan["dice"].AsInt32(), needed, what);
			allResults = roll["results"].AsGodotArray();
			hits = roll["hits"].AsInt32();
			state.log_line(Lang.Fill(Lang.T("   dice: %s  ->  [b]%d hit(s)[/b]"), DiceRolls.FmtDice(allResults), hits));
		}
		StatsRoll(state, shooter, allResults.Count, hits);
		if (!defensive)
		{
			foreach (TeamState m in Each(models))
				m.fired[widx] = true;
			shooter.fired_weapons[widx] = true;
			shooter.shot_this_turn = true;
		}
		if (Has(w, "One Shot"))
			shooter.used_once[widx] = true;
		int destroyed = 0, bailed = 0;
		if (B(ctx, "fire_smoke"))                        // Firing Smoke (rules p.50): hits place Smoke instead of damage
		{
			state.log_line(Lang.Fill(Lang.T("   [color=#1b5fa8]special rule Smoke: %d hit(s) = %d Smoke ball(s) on the target; no damage. Shots into, through or out of them get +1 to hit. Remove them at the start of your next turn.[/color]"), hits, hits));
			state.touch();
			return new GDict { { "ok", true }, { "plan", plan }, { "results", allResults }, { "hits", hits }, { "destroyed", 0 }, { "bailed", 0 } };
		}
		if (hits > 0)
		{
			if (target.register_hits(hits))
				state.log_line(Lang.Fill(Lang.T("   [color=#8a5a00]%s is Pinned Down (%d hits this step)![/color]"), state.tag(target), target.hits_taken));
			GArray alive = Models(Each(target_models).Where(m => m.is_alive()));
			GArray alloc = CombatPlan.allocate(hits, alive, 0);
			if (perTarget.Count > 0)
			{
				alloc = new GArray();
				for (int i = 0; i < target_models.Count; i++)
					if (perTarget[i] > 0)
						alloc.Add(new GDict { { "team", target_models[i] }, { "count", perTarget[i] } });
			}
			GDict res = await ResolveAllocation(state, w, shooter, target, alloc, ResolveContext(ctx, rng));
			destroyed = res["destroyed"].AsInt32();
			bailed = res["bailed"].AsInt32();
		}
		state.touch();
		return new GDict { { "ok", true }, { "plan", plan }, { "results", allResults }, { "hits", hits }, { "destroyed", destroyed }, { "bailed", bailed } };
	}

	// ------------------------------------------------------------------ volleys over several units

	/// <summary>Rolls the to-hit dice of a whole volley at once and hands them out: the highest results go to the part
	/// with the highest to-hit number (parts needing the same number keep their order). One Array of first-die results
	/// per part.</summary>
	public static async Task<GArray> VolleyDice(BattleState state, GArray parts, GArray plans)
	{
		var counts = new List<int>();
		int total = 0;
		foreach (Variant p in parts)
		{
			int n = p.AsGodotDictionary()["shots"].AsGodotArray().Sum(s => s.AsInt32());
			counts.Add(n);
			total += n;
		}
		var asked = new List<string>();
		for (int i = 0; i < parts.Count; i++)
			asked.Add(Lang.Fill(Lang.T("%d at %s needing %s"), counts[i], parts[i].AsGodotDictionary()["target"].As<UnitInstance>().label,
					Need(plans[i].AsGodotDictionary()["needed"].AsInt32())));
		int oneNeed = plans.Count > 0 ? plans[0].AsGodotDictionary()["needed"].AsInt32() : 0;
		foreach (Variant pl in plans)
			if (pl.AsGodotDictionary()["needed"].AsInt32() != oneNeed)
				oneNeed = 0;                             // several numbers: no single "needs" line
		GArray pool = (await DiceRolls.Dice(total, Lang.Fill(Lang.T("To hit, the whole volley: %s. The highest results go to the hardest numbers."),
				string.Join("; ", asked)), oneNeed)).Duplicate();
		pool.Sort();
		pool.Reverse();
		var order = Enumerable.Range(0, parts.Count).ToList();
		int NeedOf(int i) => plans[i].AsGodotDictionary()["needed"].AsInt32();
		GdSort.SortCustom(order, (a, b) => NeedOf(a) != NeedOf(b) ? NeedOf(a) > NeedOf(b) : a < b);
		var result = new GArray();
		result.Resize(parts.Count);
		int at = 0;
		var needs = new List<int>();
		foreach (int idx in order)
		{
			var mine = new GArray();
			for (int k = at; k < Math.Min(at + counts[idx], pool.Count); k++)
				mine.Add(pool[k]);
			mine.Shuffle();          // same to-hit number inside a part: no target model should get the best dice first
			result[idx] = mine;
			at += counts[idx];
			needs.Add(NeedOf(idx));
		}
		if (needs.Distinct().Count() > 1)
		{
			state.log_line("");
			state.log_line(Lang.Fill(Lang.T("[b]Volley:[/b] %d dice rolled together: %s. The highest results go to the hardest to-hit numbers first."),
					total, string.Join(" ", pool.Select(r => r.AsInt32().ToString()))));
		}
		return result;
	}

	/// <summary>Rolls a whole volley: checks every part first, then fires them one after the other. Shooting models
	/// that got no shot are marked as fired as well. {"ok", "error", "plans", "results", "hits", "destroyed",
	/// "bailed"}.</summary>
	public static async Task<GDict> FireVolley(BattleState state, GDict split, GDict ctx_for)
	{
		GDict check = CombatPlan.plan_volley(split, ctx_for);
		if (!check["ok"].AsBool())
			return Err(state, check["error"].AsString());
		var results = new GArray();
		int hits = 0, destroyed = 0, bailed = 0;
		GArray parts = split["parts"].AsGodotArray();
		GArray rollsFor = await VolleyDice(state, parts, check["plans"].AsGodotArray());
		for (int i = 0; i < parts.Count; i++)
		{
			GDict part = parts[i].AsGodotDictionary();
			GDict c = CombatPlan.part_ctx(ctx_for, part);
			c["shots"] = part["shots"];
			c["volley"] = true;
			c["rolls"] = rollsFor[i];
			GDict res = await FireModels(state, part["shooter"].As<UnitInstance>(), part["models"].AsGodotArray(), part["widx"].AsInt32(),
					part["target"].As<UnitInstance>(), part["targets"].AsGodotArray(), c);
			if (!res["ok"].AsBool())
				continue;
			results.AddRange(res["results"].AsGodotArray());
			hits += res["hits"].AsInt32();
			destroyed += res["destroyed"].AsInt32();
			bailed += res["bailed"].AsInt32();
		}
		foreach (Variant gv in split["groups"].AsGodotArray())
		{
			GDict g = gv.AsGodotDictionary();
			UnitInstance u = g["unit"].As<UnitInstance>();
			int wi = g["widx"].AsInt32();
			foreach (TeamState m in Each(g["models"].AsGodotArray()))
				m.fired[wi] = true;
			u.fired_weapons[wi] = true;
			u.shot_this_turn = true;
		}
		state.touch();
		return new GDict
		{
			{ "ok", true }, { "error", "" }, { "plans", check["plans"] }, { "results", results }, { "hits", hits },
			{ "destroyed", destroyed }, { "bailed", bailed },
		};
	}

	/// <summary>Defensive Fire against an assaulting unit: Halted ROF (Moving if Pinned Down), hits Side armour.</summary>
	public static Task<GDict> DefensiveFire(BattleState state, UnitInstance defender, int widx, int teams, UnitInstance attacker) =>
			FireWeapon(state, defender, widx, teams, attacker, 0, new GDict
			{
				{ "defensive", true }, { "range_cm", 10 }, { "facing", "side" }, { "concealed", false }, { "gone_to_ground", false },
				{ "target_stationary", false },
			});

	// ------------------------------------------------------------------ artillery

	/// <summary>Rolls to Range In: up to three attempts. Returns the attempt (1..3), or 0 when it failed.</summary>
	public static async Task<int> RangeIn(BattleState state, UnitInstance spotter, int needed, string label)
	{
		state.log_line("");
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] tries to Range In (%s): needs %s per attempt"), state.tag(spotter), Esc(label), Need(needed)));
		for (int attempt = 1; attempt <= 3; attempt++)
		{
			GDict t = await DiceRolls.RollTest(needed, Lang.Fill(Lang.T("Range In, attempt %d of 3: %s spots (%s)"), attempt, spotter.label, label));
			if (t["ok"].AsBool())
			{
				state.log_line(Lang.Fill(Lang.T("   attempt %d: rolled %d -> [color=#1f7a2a][b]Ranged In[/b][/color]%s"), attempt, t["roll"].AsInt32(),
						attempt == 1 ? "" : $" (To Hit +{attempt - 1})"));
				return attempt;
			}
			state.log_line(Lang.Fill(Lang.T("   attempt %d: rolled %d -> [color=#b02222]missed[/color]"), attempt, t["roll"].AsInt32()));
		}
		state.log_line(Lang.T("   [color=#b02222]Failed to Range In - the battery fired ranging shots only.[/color]"));
		return 0;
	}

	/// <summary>One group of teams under the Template (the first `teams_under` living teams of `target`).</summary>
	public static async Task<GDict> BombardGroup(BattleState state, UnitInstance shooter, int widx, int weapons_firing,
			UnitInstance target, int teams_under, GDict ctx)
	{
		if (target == null || target.is_destroyed())
			return Err(state, "Pick a living target.");
		var alive = target.alive_teams().ToList();
		int n = Clamp(teams_under, 1, alive.Count);
		return await BombardUnder(state, shooter, widx, weapons_firing, target, Models(alive.Take(n)), ctx);
	}

	/// <summary>Model-based bombardment: `models` of `shooter` fire bombardment weapon `widx` at the models of
	/// `target` in `under` (one die each). ctx.continue = true for the second and later units of one bombardment.</summary>
	public static async Task<GDict> BombardModels(BattleState state, UnitInstance shooter, GArray models, int widx,
			UnitInstance target, GArray under, GDict ctx)
	{
		if (models.Count == 0)
			return Err(state, "Pick the models that bombard.");
		foreach (TeamState m in Each(models))
		{
			if (!m.is_active() || m.mounted())
				return Err(state, Lang.Fill(Lang.T("%s cannot bombard (bailed out, destroyed or being carried)."), m.code));
			if (!m.weapons.Contains(widx))
				return Err(state, Lang.Fill(Lang.T("%s does not have that weapon."), m.code));
		}
		int firing = models.Count;
		if (ShootingRules.unit_has(shooter.data, "MLRS"))
			firing *= 2;                                  // each MLRS launcher counts as two weapons firing
		GDict res = await BombardUnder(state, shooter, widx, firing, target, under, ctx);
		if (res["ok"].AsBool())
			foreach (TeamState m in Each(models))
				m.fired[widx] = true;
		return res;
	}

	/// <summary>The models of `target` in `under_models` are under the Template: one die each (rules p.53-54). ctx:
	/// attempt (1-3), no_los, smoke, night, gone_to_ground, bulletproof, continue.</summary>
	public static async Task<GDict> BombardUnder(BattleState state, UnitInstance shooter, int widx, int weapons_firing,
			UnitInstance target, GArray under_models, GDict ctx)
	{
		if (widx < 0 || widx >= shooter.data.weapons.Count)
			return Err(state, "Pick a bombardment weapon first.");
		if (target == null || target.is_destroyed())
			return Err(state, "Pick a living target.");
		var alive = Each(under_models).Where(m => m.is_alive()).ToList();
		if (alive.Count == 0)
			return Err(state, Lang.Fill(Lang.T("No living model of %s is under the Template."), target.label));
		WeaponData w = shooter.data.weapons[widx];
		if (target.is_air())
			return Err(state, "A Bombardment only hits Tank, Infantry and Landed Aircraft teams, not flying Aircraft.");
		string problem = CombatPlan.bombard_problem(shooter);
		if (problem != "")
			return Err(state, problem);
		if (Has(w, "One Shot") && shooter.used_once.ContainsKey(widx) && !B(ctx, "continue"))
			return Err(state, Lang.Fill(Lang.T("%s is One Shot and has already been used."), w.weapon_name));

		GDict th = ShootingRules.bombard_needed(shooter, w, target, weapons_firing, ctx);
		int needed = th["needed"].AsInt32();
		int under = alive.Count;
		state.log_line("");
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] bombards %s with %s (%d weapon(s) firing): %d model(s) under the Template, one die each, hit on [b]%s[/b] [color=#6b6b6b](%s)[/color]"),
				state.tag(shooter), state.tag(target), Esc(w.weapon_name), weapons_firing, under, Need(needed),
				Esc(string.Join(", ", th["parts"].AsGodotArray().Select(p => p.AsString())))));
		if (ShootingRules.unit_has(shooter.data, "MLRS"))
			state.log_line(Lang.T("   [color=#1b5fa8]Special rule MLRS: each launcher counts as two weapons firing.[/color]"));
		GDict roll = await DiceRolls.RollToHit(under, needed, Lang.Fill(Lang.T("Bombardment to hit: %s with %s, one die per model of %s under the Template"),
				shooter.label, w.weapon_name, target.label));
		int hits = roll["hits"].AsInt32();
		GArray results = roll["results"].AsGodotArray();
		state.log_line(Lang.Fill(Lang.T("   dice: %s  ->  [b]%d hit(s)[/b]"), DiceRolls.FmtDice(results), hits));
		StatsRoll(state, shooter, under, hits);

		shooter.bombarded_this_turn = true;
		shooter.shot_this_turn = true;
		shooter.fired_weapons[widx] = true;
		if (Has(w, "One Shot"))
			shooter.used_once[widx] = true;

		int destroyed = 0, bailed = 0;
		if (hits > 0)
		{
			target.register_hits(hits);
			if (target.can_be_pinned() && !target.pinned)
			{
				target.pinned = true;               // Infantry and Unarmoured Tank Units hit by a Bombardment are Pinned Down
				state.log_line(Lang.Fill(Lang.T("   [color=#8a5a00]%s is hit by a Bombardment: automatically Pinned Down.[/color]"), state.tag(target)));
			}
			var alloc = new GArray();
			for (int i = 0; i < under; i++)
				if (results[i].AsGodotDictionary()["hit"].AsBool())
					alloc.Add(new GDict { { "team", alive[i] }, { "count", 1 } });
			var rctx = new GDict { { "facing", "top" }, { "range_cm", 0 }, { "bulletproof", B(ctx, "bulletproof") }, { "reroll_saves", false } };
			if (target.uses_armour())
				state.log_line(Lang.T("   Armoured Tank Teams use their Top armour against a Bombardment."));
			GDict res = await ResolveAllocation(state, w, shooter, target, alloc, rctx);
			destroyed = res["destroyed"].AsInt32();
			bailed = res["bailed"].AsInt32();
		}
		state.touch();
		return new GDict { { "ok", true }, { "hits", hits }, { "destroyed", destroyed }, { "bailed", bailed }, { "results", results }, { "needed", needed } };
	}

	/// <summary>A Smoke Bombardment (once per game per weapon): logs the smoke screen; rolls nothing.</summary>
	public static GDict smoke_bombard(BattleState state, UnitInstance shooter, int widx, int weapons_firing)
	{
		if (widx < 0 || widx >= shooter.data.weapons.Count)
			return Err(state, "Pick a weapon first.");
		WeaponData w = shooter.data.weapons[widx];
		if (shooter.used_once.ContainsKey(widx))
			return Err(state, Lang.Fill(Lang.T("%s can only fire a Smoke Bombardment once per game."), w.weapon_name));
		shooter.used_once[widx] = true;
		shooter.fired_weapons[widx] = true;
		shooter.bombarded_this_turn = true;
		shooter.shot_this_turn = true;
		state.log_line("");
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] fires a Smoke Bombardment with %s: smoke screen %dcm wide (10cm per weapon x %d). It blocks Line of Sight unless the range is 15cm or less."),
				state.tag(shooter), Esc(w.weapon_name), weapons_firing * 10, weapons_firing));
		state.touch();
		return new GDict { { "ok", true } };
	}

	// ------------------------------------------------------------------ assault

	/// <summary>Assaulting teams roll to hit and the hits are resolved against the defenders in contact. w / facing:
	/// the weapon an attack on a tank uses ("side" with its Anti-tank, or "top" with AT 2 / FP 1+).</summary>
	public static async Task<GDict> AssaultAttack(BattleState state, UnitInstance attacker, int att_teams, UnitInstance defender,
			GArray contact, int needed, WeaponData w, string facing)
	{
		if (needed <= 0)
			return Err(state, Lang.Fill(Lang.T("%s has no Assault rating and cannot fight in an Assault."), attacker.label));
		GArray aliveContact = Models(Each(contact).Where(t => t.is_alive()));
		state.log_line("");
		if (aliveContact.Count == 0)
		{
			state.log_line(Lang.Fill(Lang.T("[b]%s[/b] finds no defenders left in contact."), state.tag(attacker)));
			return new GDict { { "ok", true }, { "hits", 0 } };
		}
		int dice = Clamp(att_teams, 1, Math.Max(attacker.active_teams().Count, 1));
		string uses = facing == "side"
				? Lang.Fill(Lang.T("Side armour with %s (AT %d, FP %s)"), Esc(w.weapon_name), w.anti_tank, Need(w.firepower))
				: "Top armour (Anti-tank 2, Firepower 1+)";
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] assaults %s: %d team(s) roll to hit on [b]%s[/b]; hits on tanks use %s"),
				state.tag(attacker), state.tag(defender), dice, Need(needed), uses));
		GDict roll = await DiceRolls.RollToHit(dice, needed, Lang.Fill(Lang.T("Assault to hit: %s against %s"), attacker.label, defender.label));
		int hits = roll["hits"].AsInt32();
		state.log_line(Lang.Fill(Lang.T("   dice: %s  ->  [b]%d hit(s)[/b]"), DiceRolls.FmtDice(roll["results"].AsGodotArray()), hits));
		StatsRoll(state, attacker, dice, hits);
		int destroyed = 0, bailed = 0;
		if (hits > 0)
		{
			var rctx = new GDict { { "facing", facing }, { "range_cm", 0 }, { "no_save", true }, { "bulletproof", false } };
			GDict res = await ResolveAllocation(state, w, attacker, defender, CombatPlan.allocate(hits, aliveContact, 0), rctx);
			destroyed = res["destroyed"].AsInt32();
			bailed = res["bailed"].AsInt32();
		}
		state.touch();
		return new GDict { { "ok", true }, { "hits", hits }, { "destroyed", destroyed }, { "bailed", bailed }, { "results", roll["results"] } };
	}

	// ------------------------------------------------------------------ for GDScript (Combat waits for the job)

	public static RollJob resolve_hit(BattleState state, WeaponData w, UnitInstance shooter, UnitInstance target, TeamState team, GDict rctx) =>
			RollJob.Start(async () => await ResolveHit(state, w, shooter, target, team, rctx));

	public static RollJob hit_passengers(BattleState state, WeaponData w, UnitInstance shooter, TeamState carrier, int hits, GDict rctx) =>
			RollJob.Start(async () => { await HitPassengers(state, w, shooter, carrier, hits, rctx); return default; });

	public static RollJob fire_weapon(BattleState state, UnitInstance shooter, int widx, int teams_firing, UnitInstance target,
			int target_team_idx, GDict ctx) =>
			RollJob.Start(async () => await FireWeapon(state, shooter, widx, teams_firing, target, target_team_idx, ctx));

	public static RollJob fire_models(BattleState state, UnitInstance shooter, GArray models, int widx, UnitInstance target,
			GArray target_models, GDict ctx) =>
			RollJob.Start(async () => await FireModels(state, shooter, models, widx, target, target_models, ctx));

	public static RollJob volley_dice(BattleState state, GArray parts, GArray plans) =>
			RollJob.Start(async () => await VolleyDice(state, parts, plans));

	public static RollJob fire_volley(BattleState state, GDict split, GDict ctx_for) =>
			RollJob.Start(async () => await FireVolley(state, split, ctx_for));

	public static RollJob defensive_fire(BattleState state, UnitInstance defender, int widx, int teams, UnitInstance attacker) =>
			RollJob.Start(async () => await DefensiveFire(state, defender, widx, teams, attacker));

	public static RollJob range_in(BattleState state, UnitInstance spotter, int needed, string label) =>
			RollJob.Start(async () => await RangeIn(state, spotter, needed, label));

	public static RollJob bombard_group(BattleState state, UnitInstance shooter, int widx, int weapons_firing, UnitInstance target,
			int teams_under, GDict ctx) =>
			RollJob.Start(async () => await BombardGroup(state, shooter, widx, weapons_firing, target, teams_under, ctx));

	public static RollJob bombard_models(BattleState state, UnitInstance shooter, GArray models, int widx, UnitInstance target,
			GArray under, GDict ctx) =>
			RollJob.Start(async () => await BombardModels(state, shooter, models, widx, target, under, ctx));

	public static RollJob bombard_under(BattleState state, UnitInstance shooter, int widx, int weapons_firing, UnitInstance target,
			GArray under_models, GDict ctx) =>
			RollJob.Start(async () => await BombardUnder(state, shooter, widx, weapons_firing, target, under_models, ctx));

	public static RollJob assault_attack(BattleState state, UnitInstance attacker, int att_teams, UnitInstance defender, GArray contact,
			int needed, WeaponData w, string facing) =>
			RollJob.Start(async () => await AssaultAttack(state, attacker, att_teams, defender, contact, needed, w, facing));
}
