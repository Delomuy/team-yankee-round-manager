using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The parts of Combat that roll no dice: planning a shot or a volley (what it needs, or why it cannot be made), which
/// weapons a model may still fire, how a volley is split over the shooting and target units, who may bombard and what
/// Ranging In needs, and how hits are spread over the teams. Combat (scripts/rules/combat.gd) keeps the rolling and
/// resolving (GDScript coroutines, so typed-in dice can be awaited) and forwards these calls here.
/// </summary>
[GlobalClass]
public partial class CombatPlan : RefCounted
{
	private const int Halted = 0, Tactical = 1;        // UnitDefs.MoveMode
	private const int Ok = 0;                          // UnitDefs.Status
	private const int Auto = -1;                       // UnitDefs.AUTO
	private const int StabLimit = 25;                  // TYRules.STAB_LIMIT_CM
	private const int RadarBonus = 30;                 // TYRules.RADAR_BONUS_CM

	private static string Esc(string s) => s.Replace("[", "[lb]");

	private static bool B(GDict d, string key) => d.TryGetValue(key, out Variant v) && v.AsBool();

	private static GDict Error(string message) => new() { { "ok", false }, { "error", message } };

	private static bool Has(WeaponData w, string rule) => ShootingRules.weapon_has(w, rule);

	private static IEnumerable<TeamState> Models(GArray list)
	{
		foreach (Variant v in list)
			yield return v.As<TeamState>();
	}

	/// <summary>"4+", "Auto" or "-".</summary>
	private static string NeededText(int n) => n == Auto ? "Auto" : n <= 0 ? "-" : $"{n}+";

	/// <summary>Hits are spread evenly over the teams, starting with `start` (the target team). Returns
	/// [{"team": TeamState, "count": int}] ordered by team.</summary>
	public static GArray allocate(int n_hits, GArray teams, int start)
	{
		var result = new GArray();
		if (teams.Count == 0)
			return result;
		var counts = new SortedDictionary<int, int>();
		for (int i = 0; i < n_hits; i++)
		{
			int idx = (start + i) % teams.Count;
			counts[idx] = counts.TryGetValue(idx, out int c) ? c + 1 : 1;
		}
		foreach (var (idx, count) in counts)
			result.Add(new GDict { { "team", teams[idx] }, { "count", count } });
		return result;
	}

	// ------------------------------------------------------------------ one shot

	/// <summary>Works out (without rolling or logging) what a shot would need. Used for the live preview and by
	/// fire_weapon. ctx keys: range_cm, concealed, gone_to_ground, out_of_command, smoke, night, bulletproof,
	/// target_stationary, defensive, bombard. Returns {"ok": false, "error"} or {"ok": true, "w", "rof", "teams",
	/// "dice", "needed", "parts", "warnings", "notes"}.</summary>
	public static GDict plan_shot(UnitInstance shooter, int widx, int teams_firing, UnitInstance target, GDict ctx)
	{
		if (widx < 0 || widx >= shooter.data.weapons.Count)
			return Error(Lang.T("Pick a weapon first."));
		if (target == null)
			return Error(Lang.T("Pick a target."));
		WeaponData w = shooter.data.weapons[widx];
		bool defensive = B(ctx, "defensive");
		int active = shooter.active_teams().Count;
		if (shooter.is_destroyed() || active == 0)
			return Error(Lang.Fill(Lang.T("%s has no active teams left (all bailed out or destroyed)."), shooter.label));
		if (target.is_destroyed())
			return Error(Lang.Fill(Lang.T("%s is already destroyed."), target.label));
		if (ShootingRules.is_bombardment(w) && !B(ctx, "bombard"))
			return Error(Lang.Fill(Lang.T("%s is a bombardment weapon - use the Artillery step."), w.weapon_name));
		bool fastTactical = shooter.move_mode == Tactical && shooter.move_distance > StabLimit;
		if (!defensive)
		{
			if (shooter.fired_weapons.ContainsKey(widx) && !B(ctx, "per_model"))
				return Error(Lang.Fill(Lang.T("%s already fired this turn."), w.weapon_name));
			if (shooter.is_dash())
				return Error(Lang.Fill(Lang.T("%s Dashed this turn and cannot Shoot."), shooter.label));
			if (shooter.pinned && shooter.moved() && shooter.can_be_pinned())
				return Error(Lang.Fill(Lang.T("%s is Pinned Down and moved: Pinned Down Infantry and Unarmoured teams that Move cannot Shoot at all."), shooter.label));
			if (shooter.order == "follow_me" || shooter.order == "cross_here")
				return Error(Lang.T("Teams that used Follow Me! / Cross Here cannot Shoot this turn."));
			if (shooter.is_strike_aircraft() && !shooter.air_arrived)
				return Error(Lang.Fill(Lang.T("%s has not arrived yet (roll for Strike Aircraft in the Starting Step)."), shooter.label));
			if (fastTactical && !(Has(w, "Stabiliser") || Has(w, "Advanced Stabiliser")))
				return Error(Lang.Fill(Lang.T("Moved more than %dcm: only stabilised weapons can Shoot."), StabLimit));
		}
		if (Has(w, "One Shot") && shooter.used_once.ContainsKey(widx))
			return Error(Lang.Fill(Lang.T("%s is One Shot and has already been used."), w.weapon_name));

		int rng = ctx.TryGetValue("range_cm", out Variant r) ? r.AsInt32() : 0;
		int maxRange = ShootingRules.max_range(w, target);
		if (rng > maxRange)
			return Error(Lang.Fill(Lang.T("Out of range: target at %dcm, %s reaches %dcm."), rng, w.weapon_name, maxRange));
		if (rng < w.range_cm_min)
			return Error(Lang.Fill(Lang.T("Inside minimum range: %s needs at least %dcm."), w.weapon_name, w.range_cm_min));

		bool stationary = ctx.TryGetValue("target_stationary", out Variant ts) ? ts.AsBool() : target.move_mode == Halted;
		GDict elig = ShootingRules.target_eligibility(shooter, w, target, stationary, B(ctx, "bulletproof"));
		if (!elig["ok"].AsBool())
			return Error(elig["reason"].AsString());

		int rof = ShootingRules.effective_rof(shooter, w, defensive);
		if (rof <= 0)
		{
			string stateWord = shooter.fires_as_moving() || shooter.is_air() ? "moving" : "halted";
			return Error(Lang.Fill(Lang.T("%s has no ROF while %s ('-' on the card)."), w.weapon_name, stateWord));
		}
		bool rofOne = elig["rof_one"].AsBool();
		bool rofOnePenalty = false;
		if (rofOne)
		{
			if (rof == 1)
				rofOnePenalty = true;
			else
				rof = 1;
		}
		int teams = Math.Clamp(teams_firing, 1, active);
		GDict th = ShootingRules.to_hit_needed(shooter, w, target, ctx, rofOnePenalty);

		var warnings = new GArray();
		if (!defensive && (shooter.is_armored() || shooter.is_air()))
		{
			bool firedMg = false, firedOther = false;
			foreach (Variant k in shooter.fired_weapons.Keys)
			{
				if (ShootingRules.is_mg(shooter.data.weapons[k.AsInt32()]))
					firedMg = true;
				else
					firedOther = true;
			}
			if (ShootingRules.is_mg(w) && firedOther)
				warnings.Add(Lang.T("Tanks and Aircraft fire all their MGs OR one other weapon - this one already fired a non-MG weapon."));
			else if (!ShootingRules.is_mg(w) && (firedMg || firedOther))
				warnings.Add(Lang.T("Tanks and Aircraft fire all their MGs OR one other weapon - another weapon has already fired."));
		}
		// ---- which special rules shaped this shot (shown in the explanation and in the log)
		var notes = new GArray();
		if (!defensive && fastTactical)
			notes.Add(Lang.Fill(Lang.T("%s: may shoot after moving more than %dcm"),
					Has(w, "Advanced Stabiliser") ? "Advanced Stabiliser" : "Stabiliser", StabLimit));
		if (shooter.pinned && Has(w, "Pinned ROF 1"))
			notes.Add(Lang.T("Pinned ROF 1: ROF 1 while Pinned Down"));
		if (shooter.pinned && !defensive && shooter.can_be_pinned())
			notes.Add(Lang.T("Pinned Down: shoots with its Moving ROF"));
		if (target.is_air() && Has(w, "Radar"))
			notes.Add(Lang.Fill(Lang.T("Radar: +%dcm range against Aircraft"), RadarBonus));
		if (target.is_air())
		{
			if (rofOne)
				notes.Add(Lang.T("not a Dedicated AA weapon: ROF 1 against Aircraft"));
			else if (Has(w, "Dedicated AA") || Has(w, "Guided AA"))
				notes.Add(Lang.Fill(Lang.T("%s: full ROF against Aircraft"), Has(w, "Dedicated AA") ? "Dedicated AA" : "Guided AA"));
		}
		if (Has(w, "One Shot"))
			notes.Add(Lang.T("One Shot: this weapon fires once per game"));
		if (Has(w, "HEAT"))
			notes.Add(Lang.T("HEAT: no +1 armour for long range, special armour counts"));
		if (Has(w, "Tandem Warhead"))
			notes.Add(Lang.T("Tandem Warhead: ignores ERA"));
		if (Has(w, "Brutal"))
			notes.Add(Lang.T("Brutal: Infantry and Unarmoured re-roll successful saves"));
		if (shooter.order == "blitz" && !shooter.order_failed && !shooter.moved())
			notes.Add(Lang.T("Blitz Move passed and no further move: Halted ROF"));
		if (shooter.order == "dig_in")
			notes.Add(Lang.T("Dig In: shoots with its Moving ROF"));
		return new GDict
		{
			{ "ok", true }, { "w", w }, { "rof", rof }, { "teams", teams }, { "dice", rof * teams }, { "needed", th["needed"] },
			{ "parts", th["parts"] }, { "warnings", warnings }, { "notes", notes },
		};
	}

	/// <summary>A plan as one explanation text (BBCode).</summary>
	public static string plan_text(GDict plan)
	{
		if (!plan["ok"].AsBool())
			return $"[color=#b35a00]{Esc(plan["error"].AsString())}[/color]";
		string s = Lang.Fill(Lang.T("[b]%d team(s) x ROF %d = %d dice[/b], hit on [b]%s[/b]  [color=#6b6b6b](%s)[/color]"),
				plan["teams"].AsInt32(), plan["rof"].AsInt32(), plan["dice"].AsInt32(), NeededText(plan["needed"].AsInt32()),
				string.Join(", ", plan["parts"].AsGodotArray().Select(p => p.AsString())));
		foreach (Variant message in plan["warnings"].AsGodotArray())
			s += $"\n[color=#b35a00](!) {Esc(message.AsString())}[/color]";
		GArray notes = plan.TryGetValue("notes", out Variant n) ? n.AsGodotArray() : new GArray();
		if (notes.Count > 0)
			s += Lang.Fill(Lang.T("\n   [color=#1b5fa8]Special rules: %s[/color]"), Esc(string.Join("; ", notes.Select(x => x.AsString()))));
		return s;
	}

	// ------------------------------------------------------------------ chosen models

	/// <summary>"Which weapons can fire" (rules p.38): a Tank or Aircraft Team fires all of its MGs OR one other
	/// weapon; an Infantry Team fires only one of its weapons. Returns why model `m` cannot fire weapon `widx` as well
	/// ("" = it can).</summary>
	public static string fire_limit(UnitInstance shooter, TeamState m, int widx)
	{
		if (m.fired.Count == 0 || m.fired.ContainsKey(widx))
			return "";
		WeaponData w = shooter.data.weapons[widx];
		if (shooter.is_ground())
			return Lang.Fill(Lang.T("%s already fired a weapon this turn: an Infantry Team may only fire one of its weapons."), m.code);
		foreach (Variant k in m.fired.Keys)
		{
			int i = k.AsInt32();
			if (i >= shooter.data.weapons.Count)
				continue;
			if (!ShootingRules.is_mg(shooter.data.weapons[i]) || !ShootingRules.is_mg(w))
				return Lang.Fill(Lang.T("%s already fired this turn: a Tank or Aircraft fires all of its MGs OR one other weapon."), m.code);
		}
		return "";
	}

	/// <summary>The most shots these models can fire with weapon `widx` right now: models x ROF (the ROF of how THEY
	/// moved).</summary>
	public static int max_shots(UnitInstance shooter, GArray models, int widx)
	{
		if (models.Count == 0 || widx < 0 || widx >= shooter.data.weapons.Count)
			return 0;
		int keepMode = shooter.move_mode;
		shooter.move_mode = Models(models).Aggregate(Halted, (mode, m) => Math.Max(mode, m.move_mode));
		int rof = ShootingRules.effective_rof(shooter, shooter.data.weapons[widx], false);
		shooter.move_mode = keepMode;
		return Math.Max(rof, 0) * models.Count;
	}

	/// <summary>plan_shot for chosen models (no rolling). Same result keys as plan_shot.</summary>
	public static GDict plan_models(UnitInstance shooter, GArray models, int widx, UnitInstance target, GArray target_models, GDict ctx)
	{
		if (models.Count == 0)
			return Error(Lang.T("Pick the models that shoot."));
		if (target == null || target_models.Count == 0)
			return Error(Lang.T("Pick the models that are shot at."));
		bool defensive = B(ctx, "defensive");
		foreach (TeamState m in Models(models))
		{
			if (!m.is_active() || m.mounted())
				return Error(Lang.Fill(Lang.T("%s cannot shoot (bailed out, destroyed or being carried)."), m.code));
			if (!m.weapons.Contains(widx))
				return Error(Lang.Fill(Lang.T("%s does not have that weapon."), m.code));
			if (m.bogged())
				return Error(Lang.Fill(Lang.T("%s is Bogged Down and cannot Shoot until its next turn."), m.code));
			// ctx.volley: a later part of a volley planned as a whole by plan_volley (the models are already marked as fired)
			if (m.fired.ContainsKey(widx) && !defensive && !B(ctx, "volley"))
				return Error(Lang.Fill(Lang.T("%s already fired that weapon this turn."), m.code));
			if (!defensive)
			{
				string limit = fire_limit(shooter, m, widx);
				if (limit != "")
					return Error(limit);
			}
		}
		foreach (TeamState m in Models(target_models))
		{
			if (!m.is_alive())
				return Error(Lang.Fill(Lang.T("%s is already destroyed."), m.code));
			if (m.mounted())
				return Error(Lang.Fill(Lang.T("%s is being carried by %s: shoot at the vehicle."), m.code, m.carrier.code));
		}
		GDict c2 = ctx.Duplicate();
		c2["per_model"] = true;
		// the shot uses the movement of the models that fire, not of the whole unit
		int keepMode = shooter.move_mode, keepDist = shooter.move_distance;
		shooter.move_mode = Models(models).Aggregate(Halted, (mode, m) => Math.Max(mode, m.move_mode));
		shooter.move_distance = Models(models).Aggregate(0, (dist, m) => Math.Max(dist, m.move_distance));
		GDict plan = plan_shot(shooter, widx, models.Count, target, c2);
		shooter.move_mode = keepMode;
		shooter.move_distance = keepDist;
		if (plan["ok"].AsBool())
		{
			int total = ctx.TryGetValue("shots", out Variant shots) ? shots.AsGodotArray().Sum(n => n.AsInt32()) : 0;
			if (total > plan["dice"].AsInt32())
				return Error(Lang.Fill(Lang.T("%d shots are assigned but these models only have %d (%d model(s) x ROF %d)."),
						total, plan["dice"].AsInt32(), plan["teams"].AsInt32(), plan["rof"].AsInt32()));
		}
		return plan;
	}

	// ------------------------------------------------------------------ volleys over several units

	/// <summary>The index of the weapon called `weapon_name` among the weapons model `m` of unit `u` can fire (-1 =
	/// none). Weapons are matched by name so that models of the same kind from different cards fire together.</summary>
	public static int weapon_index(UnitInstance u, TeamState m, string weapon_name)
	{
		foreach (Variant wi in m.weapons)
		{
			int i = wi.AsInt32();
			if (i < u.data.weapons.Count && u.data.weapons[i].weapon_name == weapon_name)
				return i;
		}
		return -1;
	}

	/// <summary>The shooting models grouped by unit, in the order they were picked: [{"unit": UnitInstance, "models":
	/// Array, "widx": int, "capacity": int (models x ROF)}].</summary>
	public static GArray volley_groups(BattleState state, GArray shooters, string weapon_name)
	{
		var groups = new GArray();
		var byUnit = new Dictionary<UnitInstance, GDict>();
		foreach (TeamState m in Models(shooters))
		{
			UnitInstance u = state.unit_of(m);
			if (u == null)
				continue;
			if (!byUnit.TryGetValue(u, out GDict g))
			{
				g = new GDict { { "unit", u }, { "models", new GArray() }, { "widx", weapon_index(u, m, weapon_name) }, { "capacity", 0 } };
				byUnit[u] = g;
				groups.Add(g);
			}
			g["models"].AsGodotArray().Add(m);
		}
		foreach (Variant v in groups)
		{
			GDict g = v.AsGodotDictionary();
			int widx = g["widx"].AsInt32();
			g["capacity"] = widx >= 0 ? max_shots(g["unit"].As<UnitInstance>(), g["models"].AsGodotArray(), widx) : 0;
		}
		return groups;
	}

	/// <summary>Splits a volley into parts with one shooting unit and one target unit each, the shape fire_models
	/// takes. shooters: models of one kind from any of the player's units; targets: models of any enemy units,
	/// shots[i] aimed at targets[i]. The shots are handed to the shooting units in the order they were picked, each up
	/// to its models x ROF. `keys` (one per target, may be empty): targets of one unit with different keys go into
	/// different parts (each target model has its own range and situation; the key says which models share one).
	/// Returns {"ok", "error", "groups" (volley_groups), "parts": [{"group", "shooter", "models", "widx", "target",
	/// "targets", "shots"}]}.</summary>
	public static GDict split_volley(BattleState state, GArray shooters, string weapon_name, GArray targets, GArray shots, GArray keys)
	{
		GArray groups = volley_groups(state, shooters, weapon_name);
		var parts = new GArray();
		var result = new GDict { { "ok", true }, { "error", "" }, { "groups", groups }, { "parts", parts } };
		void Fail(string message)
		{
			result["ok"] = false;
			result["error"] = message;
		}
		if (groups.Count == 0)
		{
			Fail("Pick the models that shoot.");
			return result;
		}
		foreach (Variant v in groups)
			if (v.AsGodotDictionary()["widx"].AsInt32() < 0)
			{
				Fail(Lang.Fill(Lang.T("%s cannot fire %s."), v.AsGodotDictionary()["unit"].As<UnitInstance>().label, weapon_name));
				return result;
			}
		var lookup = new Dictionary<string, GDict>();
		int gi = 0;
		int left = groups[0].AsGodotDictionary()["capacity"].AsInt32();
		for (int i = 0; i < targets.Count; i++)
		{
			TeamState tm = targets[i].As<TeamState>();
			UnitInstance tu = state.unit_of(tm);
			int n = i < shots.Count ? shots[i].AsInt32() : 1;
			while (n > 0)
			{
				while (gi < groups.Count && left <= 0)
				{
					gi++;
					left = gi < groups.Count ? groups[gi].AsGodotDictionary()["capacity"].AsInt32() : 0;
				}
				if (gi >= groups.Count)
				{
					Fail("More shots are aimed than the chosen models have (models x ROF).");
					return result;
				}
				int take = Math.Min(n, left);
				string key = $"{gi}_{tu.GetInstanceId()}_{(i < keys.Count ? keys[i].AsString() : "")}";
				if (!lookup.TryGetValue(key, out GDict part))
				{
					GDict g = groups[gi].AsGodotDictionary();
					part = new GDict
					{
						{ "group", gi }, { "shooter", g["unit"] }, { "models", g["models"] }, { "widx", g["widx"] },
						{ "target", tu }, { "targets", new GArray() }, { "shots", new GArray() },
					};
					lookup[key] = part;
					parts.Add(part);
				}
				GArray partTargets = part["targets"].AsGodotArray();
				GArray partShots = part["shots"].AsGodotArray();
				int at = partTargets.IndexOf(tm);
				if (at < 0)
				{
					partTargets.Add(tm);
					partShots.Add(take);
				}
				else
					partShots[at] = partShots[at].AsInt32() + take;
				n -= take;
				left -= take;
			}
		}
		return result;
	}

	/// <summary>The shooting ctx of one part of a volley: ctx_for keyed by the part's first target model, else by its
	/// target unit.</summary>
	public static GDict part_ctx(GDict ctx_for, GDict part)
	{
		GArray tms = part["targets"].AsGodotArray();
		if (tms.Count > 0 && ctx_for.TryGetValue(tms[0], out Variant byModel))
			return byModel.AsGodotDictionary().Duplicate();
		return ctx_for.TryGetValue(part["target"], out Variant byUnit) ? byUnit.AsGodotDictionary().Duplicate() : new GDict();
	}

	/// <summary>Plans every part of a split volley (no rolling). ctx_for: target TeamState (or target UnitInstance) ->
	/// shooting ctx (range, facing, concealed ...) for it. Returns {"ok", "error", "plans" (one per part, same
	/// order)}.</summary>
	public static GDict plan_volley(GDict split, GDict ctx_for)
	{
		if (!split["ok"].AsBool())
			return new GDict { { "ok", false }, { "error", split["error"] }, { "plans", new GArray() } };
		var plans = new GArray();
		GArray parts = split["parts"].AsGodotArray();
		foreach (Variant pv in parts)
		{
			GDict part = pv.AsGodotDictionary();
			GDict c = part_ctx(ctx_for, part);
			c["shots"] = part["shots"];
			UnitInstance shooter = part["shooter"].As<UnitInstance>();
			UnitInstance target = part["target"].As<UnitInstance>();
			GDict plan = plan_models(shooter, part["models"].AsGodotArray(), part["widx"].AsInt32(), target, part["targets"].AsGodotArray(), c);
			if (!plan["ok"].AsBool())
			{
				string who = parts.Count > 1 ? $"{shooter.code} at {target.code}: " : "";
				return new GDict { { "ok", false }, { "error", who + plan["error"].AsString() }, { "plans", plans } };
			}
			plans.Add(plan);
		}
		if (plans.Count == 0)
			return new GDict { { "ok", false }, { "error", Lang.T("Pick the models that are shot at.") }, { "plans", new GArray() } };
		return new GDict { { "ok", true }, { "error", "" }, { "plans", plans } };
	}

	// ------------------------------------------------------------------ artillery

	/// <summary>Why this unit cannot fire a Bombardment now ("" = it can). Rules p.51: not after Moving (unless
	/// Aircraft), not while Pinned Down (unless an Armoured Tank Team), not after a Dig In order.</summary>
	public static string bombard_problem(UnitInstance shooter)
	{
		if (shooter.is_strike_aircraft() && !shooter.air_arrived)
			return Lang.Fill(Lang.T("%s has not arrived yet (Starting Step)."), shooter.label);
		if (shooter.active_teams().Count == 0)
			return Lang.Fill(Lang.T("%s has no active teams left."), shooter.label);
		if (shooter.moved() && !shooter.is_air())
			return Lang.Fill(Lang.T("%s Moved this turn: teams that Moved cannot fire a Bombardment (only Aircraft can)."), shooter.label);
		if (shooter.pinned && !shooter.uses_armour())
			return Lang.Fill(Lang.T("%s is Pinned Down and cannot fire a Bombardment."), shooter.label);
		if (shooter.order == "dig_in")
			return Lang.Fill(Lang.T("%s tried to Dig In this turn and cannot fire a Bombardment."), shooter.label);
		return "";
	}

	/// <summary>Score the Spotting Team needs to Range In (rules p.53): the worse Skill of the spotter and the artillery
	/// unit, one less for an Observer. Returns {"needed", "parts"}; needed 0 = this team cannot spot (see
	/// "error").</summary>
	public static GDict range_in_needed(UnitInstance spotter, UnitInstance battery)
	{
		GDict Cannot(string message) => new() { { "needed", 0 }, { "parts", new GArray() }, { "error", message } };
		if (spotter.data.skill <= 0)
			return Cannot(Lang.Fill(Lang.T("%s has no Skill rating, so it cannot spot."), spotter.label));
		if (spotter.spotted_this_turn)
			return Cannot(Lang.Fill(Lang.T("%s already spotted for a Bombardment this turn."), spotter.label));
		if (spotter != battery && (spotter.moved() || spotter.order == "dig_in"))
			return Cannot(Lang.Fill(Lang.T("%s Moved or tried to Dig In: it cannot spot this turn."), spotter.label));
		if (spotter != battery && (spotter.shot_this_turn || spotter.assaulted_this_turn))
			return Cannot(Lang.Fill(Lang.T("%s already shot: a Spotting Team cannot Shoot or Assault."), spotter.label));
		int needed = spotter.data.skill;
		var parts = new GArray { Lang.Fill(Lang.T("Skill %d+ of the Spotting Team"), needed) };
		if (battery.data.skill > needed)
		{
			needed = battery.data.skill;
			parts = new GArray { Lang.Fill(Lang.T("the worse Skill is used: %d+ of the artillery unit"), needed) };
		}
		if (ShootingRules.unit_has(spotter.data, "Observer"))
		{
			needed -= 1;
			parts.Add(Lang.T("-1 special rule Observer"));
		}
		return new GDict { { "needed", Math.Max(needed, 2) }, { "parts", parts } };
	}

	// ------------------------------------------------------------------ assault

	/// <summary>The Top-armour attack every Infantry team can make in an Assault: Anti-tank 2, Firepower 1+.</summary>
	public static WeaponData assault_top_weapon() => new() { weapon_name = "Assault (Top armour)", anti_tank = 2, firepower = 1 };

	/// <summary>Defenders in contact that are still OK.</summary>
	public static int contact_remaining(GArray contact) => Models(contact).Count(t => t.status == Ok);
}
