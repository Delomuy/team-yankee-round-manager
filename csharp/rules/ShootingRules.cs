using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The rule helpers of Team Yankee that roll no dice (to hit, armour, who can shoot what, Bombardment numbers).
/// Rulebook pages 28-56 plus the Complete Special Rules; a special rule that changes a number is named in the
/// explanation. GDScript calls these through TYRules (scripts/rules/ty_rules.gd), which keeps the dice rolling.
/// </summary>
[GlobalClass]
public partial class ShootingRules : RefCounted
{
	private const int LongRange = 40;            // "range over 16"/40cm"
	private const int StabLimit = 25;            // "moves more than 10"/25cm"
	private const int RadarBonus = 30;           // Radar: +12"/30cm range when shooting at Aircraft
	private const int Tactical = 1;              // UnitDefs.MoveMode
	private static readonly string[] BazookaFrontNations =
			{ "WestGerman", "Belgian", "Norwegian", "Danish", "Canadian", "Dutch", "ANZAC" };
	// Artillery "Number of Weapons Firing" to-hit modifier (p.53): (most weapons, modifier), first match wins. The
	// scan lost most of the table; rebuilt from the "5 or 6 = -1" example on p.54.
	private static readonly (int Most, int Modifier)[] WeaponsFiring = { (2, 1), (4, 0), (6, -1), (9999, -2) };
	private static readonly Regex AaName = new(@"\bAA\b");
	private static readonly Regex MgName = new(@"(?i)(\bMG\b|\bLMG\b|machine|minigun|coax)");

	// ------------------------------------------------------------------ rule lookups

	public static string norm(string s) => s.Trim().ToLowerInvariant();

	public static bool weapon_has(WeaponData w, string rule)
	{
		string r = norm(rule);
		return w.rules.Any(x => norm(x) == r);
	}

	public static bool unit_has(UnitData u, string rule)
	{
		string r = norm(rule);
		return u.special_rules.Any(x => norm(x) == r);
	}

	public static bool is_aa_weapon(WeaponData w) =>
			weapon_has(w, "AA") || weapon_has(w, "AA MG") || weapon_has(w, "Dedicated AA") || weapon_has(w, "Guided AA")
			|| AaName.IsMatch(w.weapon_name);

	public static bool is_mg(WeaponData w) => MgName.IsMatch(w.weapon_name);

	public static bool is_aa_mg(WeaponData w) => is_aa_weapon(w) && is_mg(w);

	public static bool is_bombardment(WeaponData w) => w.salvo || w.artillery;

	/// <summary>Infantry (not Heavy Weapons) and AA MGs re-roll successful Firepower tests against Aircraft.</summary>
	public static bool fp_reroll_applies(WeaponData w, UnitInstance shooter, UnitInstance target)
	{
		if (!target.is_air())
			return false;
		return is_aa_mg(w) || (shooter.is_ground() && !weapon_has(w, "Heavy Weapon") && !weapon_has(w, "Guided")
				&& !weapon_has(w, "Guided AA"));
	}

	private static HashSet<string> Words(string s)
	{
		var stop = new[] { "team", "with", "the", "and", "gun", "missile", "anti", "tank", "rifle", "assault", "mg", "weapon" };
		var result = new HashSet<string>();
		var current = new StringBuilder();
		foreach (char c in s.ToLowerInvariant() + " ")
		{
			if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
				current.Append(c);
			else
			{
				string word = current.ToString();
				if (word.Length >= 2 && !stop.Contains(word))
					result.Add(word);
				current.Clear();
			}
		}
		return result;
	}

	/// <summary>Best guess at how many models of the unit carry this weapon.</summary>
	public static int default_teams_for_weapon(UnitInstance u, WeaponData w)
	{
		int active = u.active_teams().Count;
		int index = u.data.weapons.IndexOf(w);
		if (index >= 0)                                    // the models that carry this weapon (ModelWeapons)
			return u.teams_with_weapon(index).Count;
		if (u.option == null || u.option.composition.Count == 0)
			return active;
		HashSet<string> wanted = Words(w.weapon_name);
		int best = 0, bestCount = 0;
		foreach (Variant v in u.option.composition)
		{
			GDict item = v.AsGodotDictionary();
			if (item.ContainsKey("unit_id") && item["unit_id"].AsString() != "")
				continue;
			int score = Words(item.ContainsKey("name") ? item["name"].AsString() : "").Count(wanted.Contains);
			if (score > best)
			{
				best = score;
				bestCount = item.ContainsKey("count") ? item["count"].AsInt32() : 1;
			}
		}
		return best > 0 ? Math.Min(bestCount, active) : active;
	}

	// ------------------------------------------------------------------ armour

	/// <summary>
	/// Special armour only counts against HEAT; the Armour rating is the better of the basic and special rating.
	/// </summary>
	public static int special_armour_vs_heat(UnitInstance u, string facing, WeaponData w, TeamState model)
	{
		int best = 0;
		bool tandem = weapon_has(w, "Tandem Warhead"), side = facing == "side", front = facing == "front";
		foreach (Variant rule in u.armour_rules(model))
		{
			string n = norm(rule.AsString());
			int rating = 0;
			if (n.StartsWith("bazooka", StringComparison.Ordinal))
				rating = side || (front && BazookaFrontNations.Contains(u.data.nation)) ? 10 : 0;
			else if (n.StartsWith("bdd", StringComparison.Ordinal))
				rating = side ? 13 : 0;
			else if (n.StartsWith("chobham", StringComparison.Ordinal))
				rating = side ? 16 : 0;
			else if (n == "era" || n.StartsWith("era ", StringComparison.Ordinal))
				rating = side && !tandem ? 16 : 0;
			else if (n.StartsWith("appliqu", StringComparison.Ordinal) || n.StartsWith("slat", StringComparison.Ordinal))
				rating = side || front ? 13 : 0;
			best = Math.Max(best, rating);
		}
		return best;
	}

	/// <summary>Which special armour rule gives the rating armour_value() returns ("" = the card's plain rating).</summary>
	public static string armour_rule(UnitInstance target, string facing, WeaponData w, TeamState model)
	{
		if (!weapon_has(w, "HEAT") || special_armour_vs_heat(target, facing, w, model) <= target.armour(facing, model))
			return "";
		string[] keys = { "bazooka", "bdd", "chobham", "era", "appliqu", "slat" };
		foreach (Variant rule in target.armour_rules(model))
			if (keys.Any(k => norm(rule.AsString()).StartsWith(k, StringComparison.Ordinal)))
				return rule.AsString();
		return Lang.T("special armour");
	}

	public static int armour_value(UnitInstance target, string facing, WeaponData w, TeamState model)
	{
		int rating = target.armour(facing, model);
		return weapon_has(w, "HEAT") ? Math.Max(rating, special_armour_vs_heat(target, facing, w, model)) : rating;
	}

	/// <summary>"" when every model has the same armour against `w`, else which models have which.</summary>
	public static string armour_mix_text(UnitInstance target, GArray models, string facing, WeaponData w)
	{
		var by = new SortedDictionary<int, List<string>>();
		foreach (Variant v in models)
		{
			var m = v.As<TeamState>();
			int rating = armour_value(target, facing, w, m);
			if (!by.ContainsKey(rating))
				by[rating] = new List<string>();
			by[rating].Add($"{m.code} {m.shown_kind()}");
		}
		if (by.Count < 2)
			return "";
		return Lang.Fill(Lang.T("Armour differs by version: %s."),
				string.Join(", ", by.Select(e => $"{e.Key} ({string.Join(", ", e.Value)})")));
	}

	// ------------------------------------------------------------------ who can shoot what

	private static GDict Eligible(bool ok, string reason, bool rofOne) =>
			new() { { "ok", ok }, { "reason", reason }, { "rof_one", rofOne } };

	/// <summary>{"ok", "reason", "rof_one"}; rof_one: Anti-aircraft fire by non-Dedicated weapons is at ROF 1.</summary>
	public static GDict target_eligibility(UnitInstance shooter, WeaponData w, UnitInstance target,
			bool target_stationary, bool bulletproof)
	{
		if (target.is_air())
		{
			if (weapon_has(w, "Overhead Fire"))
				return Eligible(false, "Overhead Fire weapons cannot shoot at Aircraft.", false);
			if (shooter.is_air())
				return weapon_has(w, "Anti-helicopter") && target.is_helicopter()
						? Eligible(true, "", false)
						: Eligible(false, "Aircraft weapons cannot engage this Aircraft.", false);
			if (is_aa_weapon(w))
				return Eligible(true, "", !(weapon_has(w, "Dedicated AA") || weapon_has(w, "Guided AA")));
			if (target.is_helicopter() && (weapon_has(w, "Anti-helicopter") || weapon_has(w, "Guided")
					|| (shooter.is_ground() && !weapon_has(w, "Heavy Weapon"))))
				return Eligible(true, "", true);
			return Eligible(false, "Only Anti-aircraft weapons can shoot at Strike Aircraft (Anti-helicopter, Guided and non-Heavy Infantry weapons can also hit Helicopters).", false);
		}
		if (weapon_has(w, "Guided AA"))
			return Eligible(false, "Guided AA weapons cannot target Tank or Infantry Teams.", false);
		if (weapon_has(w, "Guided") && target.is_ground() && !(target_stationary && bulletproof))
			return Eligible(false, "Guided weapons cannot hit Infantry unless they are stationary and in Bulletproof Cover.", false);
		return Eligible(true, "", false);
	}

	public static int max_range(WeaponData w, UnitInstance target) =>
			w.range_cm + (target.is_air() && weapon_has(w, "Radar") ? RadarBonus : 0);

	/// <summary>ROF the shooter uses right now. 0 = cannot fire in this state.</summary>
	public static int effective_rof(UnitInstance shooter, WeaponData w, bool defensive)
	{
		if (shooter.is_air())
			return w.rof_moving > 0 ? w.rof_moving : w.rof_static;        // aircraft are always moving
		// Defensive Fire: Halted ROF (Moving ROF if Pinned Down)
		bool asMoving = defensive ? shooter.pinned : shooter.fires_as_moving();
		int rof = asMoving ? w.rof_moving : w.rof_static;
		return shooter.pinned && weapon_has(w, "Pinned ROF 1") && rof > 1 ? 1 : rof;
	}

	// ------------------------------------------------------------------ to hit

	private static bool Flag(GDict ctx, string key) => ctx.ContainsKey(key) && ctx[key].AsBool();

	private static int Number(GDict ctx, string key, int fallback) => ctx.ContainsKey(key) ? ctx[key].AsInt32() : fallback;

	private static GDict Needed(int needed, GArray parts) => new() { { "needed", needed }, { "parts", parts } };

	public static int weapons_firing_modifier(int weapons)
	{
		foreach (var (most, modifier) in WeaponsFiring)
			if (weapons <= most)
				return modifier;
		return 0;
	}

	/// <summary>Cross Number for Difficult Going; a Cross Here order reduces it by 1 (p.35).</summary>
	public static int cross_number(UnitInstance u)
	{
		int need = u.data.cross_skill;
		return need > 0 && u.order == "cross_here" ? Math.Max(need - 1, 2) : need;
	}

	/// <summary>Score to hit one unit under a Bombardment Template (p.53): {"needed", "parts"}.</summary>
	public static GDict bombard_needed(UnitInstance shooter, WeaponData w, UnitInstance target, int weapons, GDict ctx)
	{
		int needed = target.data.is_hit_on;
		var parts = new GArray { Lang.Fill(Lang.T("Is Hit On %d+"), needed) };
		int mod = weapons_firing_modifier(weapons);
		if (mod != 0)
		{
			needed += mod;
			parts.Add(Lang.Fill(Lang.T("%+d for %d weapon(s) firing"), mod, weapons));
		}
		else
			parts.Add(Lang.Fill(Lang.T("no modifier for %d weapons firing"), weapons));
		void Add(int by, string why)
		{
			needed += by;
			parts.Add(why);
		}
		int attempt = Number(ctx, "attempt", 1);
		if (attempt == 2)
			Add(1, Lang.T("+1 Ranged In on the second attempt"));
		else if (attempt >= 3)
			Add(2, Lang.T("+2 Ranged In on the third attempt"));
		if (ctx.ContainsKey("gone_to_ground") ? ctx["gone_to_ground"].AsBool() : target.is_gone_to_ground())
		{
			string why = target.moved() && unit_has(target.data, "Scout")
					? Lang.T(" (special rule Scout: still Gone to Ground after moving)") : "";
			Add(1, Lang.T("+1 Gone to Ground") + why);
		}
		if (Flag(ctx, "no_los"))
			Add(1, Lang.T("+1 not in Line of Sight of the Spotting Team"));
		if (Flag(ctx, "smoke"))
		{
			if (unit_has(shooter.data, "Thermal Imaging") || weapon_has(w, "Thermal Imaging"))
				parts.Add(Lang.T("no Smoke penalty (special rule Thermal Imaging)"));
			else
				Add(1, Lang.T("+1 through Smoke"));
		}
		if (Flag(ctx, "night"))
			Add(1, "+1 Night");
		if (needed <= 1)
		{
			needed = 2;
			parts.Add(Lang.T("a 1 always misses: 2+"));
		}
		return Needed(needed, parts);
	}

	/// <summary>Score needed on each die. ctx: range_cm, concealed, gone_to_ground, out_of_command, smoke, night.</summary>
	public static GDict to_hit_needed(UnitInstance shooter, WeaponData w, UnitInstance target, GDict ctx,
			bool rof_one_penalty)
	{
		int needed = target.data.is_hit_on;
		var parts = new GArray { Lang.Fill(Lang.T("Is Hit On %d+"), needed) };
		void Add(string why, int by = 1)
		{
			needed += by;
			parts.Add(why);
		}
		bool thermal = unit_has(shooter.data, "Thermal Imaging") || weapon_has(w, "Thermal Imaging");
		if (Number(ctx, "range_cm", 0) > LongRange)
		{
			string waived = "";
			if (weapon_has(w, "Guided") || weapon_has(w, "Guided AA"))
				waived = "Guided";
			else if (weapon_has(w, "Laser Rangefinder"))
				waived = "Laser Rangefinder";
			else if (weapon_has(w, "NLOS"))
				waived = "NLOS";
			else if (weapon_has(w, "Accurate") && !shooter.moved())
				waived = "Accurate";
			else if (target.is_air() && weapon_has(w, "Radar"))
				waived = "Radar";
			if (waived == "")
				Add(Lang.Fill(Lang.T("+1 range over %dcm"), LongRange));
			else
				parts.Add(Lang.Fill(Lang.T("no range penalty (special rule %s)"), waived));
		}
		bool concealed = Flag(ctx, "concealed");
		if (concealed && Flag(ctx, "gone_to_ground"))
			Add(Lang.T("+2 Concealed and Gone to Ground"), 2);
		else if (concealed)
			Add("+1 Concealed");
		if (Flag(ctx, "out_of_command"))
			Add(Lang.T("+1 moved Out of Command"));
		if (shooter.order == "blitz" && shooter.order_failed)
			Add(Lang.T("+1 failed Blitz Move"));
		if (Flag(ctx, "smoke"))
		{
			if (thermal)
				parts.Add(Lang.T("no Smoke penalty (special rule Thermal Imaging)"));
			else
				Add(Lang.T("+1 shooting through Smoke"));
		}
		if (Flag(ctx, "night"))
		{
			if (thermal)
				parts.Add(Lang.T("no Night penalty (special rule Thermal Imaging)"));
			else
				Add("+1 Night");
		}
		if (shooter.moved() && (weapon_has(w, "Slow Firing") || weapon_has(w, "Overworked")))
			Add(Lang.Fill(Lang.T("+1 moved (special rule %s)"), weapon_has(w, "Slow Firing") ? "Slow Firing" : "Overworked"));
		if (shooter.move_mode == Tactical && shooter.move_distance > StabLimit && weapon_has(w, "Stabiliser"))
			Add(Lang.Fill(Lang.T("+1 moved more than %dcm (special rule Stabiliser)"), StabLimit));
		if (rof_one_penalty)
			Add(Lang.T("+1 a ROF 1 weapon that is not Dedicated AA shooting at Aircraft"));
		return Needed(needed, parts);
	}
}
