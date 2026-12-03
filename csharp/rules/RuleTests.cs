using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// One ready-made test per special rule the program applies (Test range > Special rules): two test units (TestUnits
/// configurations) set up so that the rule makes a difference, built once WITH the rule and once WITHOUT. compare()
/// fires the same shot (or bombardment, or Range In) many times both ways with random dice and reports the averages, so
/// the effect of the rule can be seen in numbers; the same set-up can also be opened in the round manager to play it
/// by hand. Rules that are only described (special_rules.json) but not applied can still be put on a test unit by hand
/// (all_rules() lists every rule).
///
/// GDScript reads the tests with tests() and trials() (C# constants are not visible to it). compare() rolls dice, so it
/// gives a RollJob: GDScript waits for it with `await TYRules.job_result(RuleTests.compare(test, trials))`.
/// </summary>
[GlobalClass]
public partial class RuleTests : RefCounted
{
	private const int TRIALS = 300;

	/// <summary>"on": where the rule goes - "a_weapon" (A's first weapon, the one that fires), "a_unit" or "b_unit".
	/// "a" / "b": TestUnits preset, changed by "a_set" / "b_set" (keys of a configuration). "step": TestUnits step_names()
	/// index. "sim": "shoot" (A's first weapon at every model of B), "bombard" (A's first weapon, every model of B under
	/// the Template), "range_in" (A spots for itself) or "" (no automatic comparison: play it). "ctx": shooting
	/// situation (Combat ctx keys). "volleys": shots in a row, one per turn. "text": what to look at.</summary>
	private static readonly GArray TESTS = new()
	{
		new GDict { { "rule", "HEAT" }, { "on", "a_weapon" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Recoilless rifle", 80, 0, 1, 1, 18, 3, 0, "" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_front", 15 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 50 }, { "facing", "front" } } }, { "text", "At 50cm the tank normally adds +1 to its armour for the long range. HEAT takes that away (and lets special armour count)." } },
		new GDict { { "rule", "Brutal" }, { "on", "a_weapon" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Mortar", 40, 0, 2, 2, 2, 3, 0, "" } } } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 } } }, { "text", "Infantry and Unarmoured teams must re-roll successful saves against a Brutal weapon." } },
		new GDict { { "rule", "Guided" }, { "on", "a_weapon" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 100, 20, 1, 1, 20, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 60 }, { "facing", "front" } } }, { "text", "Guided weapons have no +1 to hit for shooting over 40cm (and cannot hit infantry unless it is stationary in Bulletproof Cover)." } },
		new GDict { { "rule", "Guided AA" }, { "on", "a_weapon" }, { "a", "Anti-aircraft missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "SAM launcher", 80, 20, 1, 1, 7, 4, 0, "" } } } } }, { "b", "Attack helicopter" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 50 } } }, { "text", "Without the rule the launcher is an ordinary infantry weapon: ROF 1 at +1 against aircraft, long range +1, successful Firepower re-rolled. Guided AA removes all of that." } },
		new GDict { { "rule", "Dedicated AA" }, { "on", "a_weapon" }, { "a", "Anti-aircraft gun" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Quad 23mm AA gun", 60, 0, 4, 3, 7, 5, 0, "" } } } } }, { "b", "Attack helicopter" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 } } }, { "text", "Anti-aircraft weapons that are not Dedicated AA fire only ROF 1 at aircraft." } },
		new GDict { { "rule", "Anti-helicopter" }, { "on", "a_weapon" }, { "a", "Attack helicopter" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "20mm gun", 20, 0, 3, 3, 5, 5, 0, "" } } } } }, { "b", "Attack helicopter" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 15 } } }, { "text", "Air to air: an aircraft can only shoot at a helicopter with an Anti-helicopter weapon." } },
		new GDict { { "rule", "Radar" }, { "on", "a_weapon" }, { "a", "Anti-aircraft gun" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Quad 23mm AA gun", 40, 0, 4, 3, 7, 5, 0, "Dedicated AA" } } } } }, { "b", "Strike aircraft" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 60 } } }, { "text", "Radar adds 30cm of range against aircraft and removes the long range penalty: at 60cm the 40cm gun only reaches with Radar." } },
		new GDict { { "rule", "Laser Rangefinder" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "120mm gun", 100, 0, 2, 2, 22, 2, 0, "" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 60 }, { "facing", "front" } } }, { "text", "No +1 to hit for shooting over 40cm." } },
		new GDict { { "rule", "NLOS" }, { "on", "a_weapon" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "NLOS missile", 120, 20, 1, 1, 21, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 80 }, { "facing", "front" } } }, { "text", "No +1 to hit for shooting over 40cm." } },
		new GDict { { "rule", "Accurate" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "105mm gun", 100, 0, 2, 1, 17, 2, 0, "" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_front", 14 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 60 }, { "facing", "front" } } }, { "text", "No +1 to hit for shooting over 40cm when the shooter did not move." } },
		new GDict { { "rule", "Stabiliser" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "105mm gun", 80, 0, 2, 1, 17, 2, 0, "" } } }, { "situation", new GDict { { "move", 1 }, { "dist", 30 } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_front", 14 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 }, { "facing", "front" } } }, { "text", "The shooter moved 30cm. Only stabilised weapons can shoot after moving more than 25cm; Stabiliser does it at +1 to hit." } },
		new GDict { { "rule", "Advanced Stabiliser" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "120mm gun", 100, 0, 2, 2, 22, 2, 0, "" } } }, { "situation", new GDict { { "move", 1 }, { "dist", 30 } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 }, { "facing", "front" } } }, { "text", "The shooter moved 30cm. Advanced Stabiliser lets it shoot without the +1 that Stabiliser gives." } },
		new GDict { { "rule", "Slow Firing" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Heavy gun", 80, 0, 1, 1, 18, 2, 0, "" } } }, { "situation", new GDict { { "move", 1 }, { "dist", 10 } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_front", 14 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 }, { "facing", "front" } } }, { "text", "The shooter moved 10cm: a Slow Firing weapon gets +1 to hit after moving." } },
		new GDict { { "rule", "Overworked" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Heavy gun", 80, 0, 1, 1, 18, 2, 0, "" } } }, { "situation", new GDict { { "move", 1 }, { "dist", 10 } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_front", 14 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 }, { "facing", "front" } } }, { "text", "The shooter moved 10cm: an Overworked weapon gets +1 to hit after moving." } },
		new GDict { { "rule", "Pinned ROF 1" }, { "on", "a_weapon" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Machine-gun team", 40, 0, 3, 2, 2, 6, 0, "" } } }, { "situation", new GDict { { "pinned", true } } } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 } } }, { "text", "The shooters are Pinned Down, so they use their Moving ROF (2). Pinned ROF 1 cuts it to 1." } },
		new GDict { { "rule", "Heavy Weapon" }, { "on", "a_weapon" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Heavy machine-gun", 40, 0, 3, 2, 4, 5, 0, "" } } } } }, { "b", "Attack helicopter" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 } } }, { "text", "Infantry weapons can shoot at helicopters at ROF 1; Heavy Weapons cannot." } },
		new GDict { { "rule", "Overhead Fire" }, { "on", "a_weapon" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Light mortar", 40, 0, 2, 2, 1, 6, 0, "" } } } } }, { "b", "Attack helicopter" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 } } }, { "text", "Overhead Fire weapons cannot shoot at aircraft." } },
		new GDict { { "rule", "One Shot" }, { "on", "a_weapon" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Rocket launcher", 20, 0, 1, 1, 14, 4, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 8 } } }, { "step", 3 }, { "sim", "shoot" }, { "volleys", 2 }, { "ctx", new GDict { { "range_cm", 15 }, { "facing", "side" } } }, { "text", "The weapon fires in two turns in a row: a One Shot weapon fires only the first time." } },
		new GDict { { "rule", "Tandem Warhead" }, { "on", "a_weapon" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 20, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "ERA" }, { "armour_side", 9 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "The tank has ERA (side armour 16 against HEAT). A Tandem Warhead ignores ERA." } },
		new GDict { { "rule", "Thermal Imaging" }, { "on", "a_unit" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "120mm gun", 100, 0, 2, 2, 22, 2, 0, "" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 }, { "facing", "front" }, { "smoke", true }, { "night", true } } }, { "text", "Shooting at night through Smoke: Thermal Imaging ignores both +1 penalties." } },
		new GDict { { "rule", "Scout" }, { "on", "b_unit" }, { "a", "Infantry platoon" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "Machine-gun team", 40, 0, 3, 2, 2, 6, 0, "" } } } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" }, { "situation", new GDict { { "move", 1 }, { "dist", 10 } } } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 20 }, { "concealed", true } } }, { "text", "The target is Concealed and moved 10cm. A Scout stays Gone to Ground after moving: +2 to hit instead of +1." } },
		new GDict { { "rule", "Hunter-Killer" }, { "on", "b_unit" }, { "a", "Anti-aircraft gun" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Quad 23mm AA gun", 60, 0, 4, 3, 7, 5, 0, "Dedicated AA" } } } } }, { "b", "Attack helicopter" }, { "b_set", new GDict { { "rules", "" }, { "situation", new GDict { { "move", 1 }, { "dist", 20 } } } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "concealed", true } } }, { "text", "The helicopter is Concealed and moved. A Hunter-Killer stays Gone to Ground after moving: +2 to hit instead of +1." } },
		new GDict { { "rule", "Observer" }, { "on", "a_unit" }, { "a", "Artillery battery" }, { "a_set", new GDict { { "rules", "" } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 4 }, { "sim", "range_in" }, { "text", "The battery spots for itself: Range In on its Skill (4+). An Observer ranges in on one less (3+)." } },
		new GDict { { "rule", "MLRS" }, { "on", "a_unit" }, { "a", "Rocket launcher battery" }, { "a_set", new GDict { { "rules", "" } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 4 }, { "sim", "bombard" }, { "text", "Each MLRS launcher counts as two weapons firing: 3 launchers = 6 weapons, which changes the to-hit number of the bombardment." } },
		new GDict { { "rule", "Chobham Armour" }, { "on", "b_unit" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 8 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "Side shot with a HEAT missile: Chobham gives side armour 16 against HEAT." } },
		new GDict { { "rule", "ERA" }, { "on", "b_unit" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 8 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "Side shot with a HEAT missile: ERA gives side armour 16 against HEAT (not against a Tandem Warhead)." } },
		new GDict { { "rule", "BDD Armour" }, { "on", "b_unit" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 8 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "Side shot with a HEAT missile: BDD gives side armour 13 against HEAT." } },
		new GDict { { "rule", "Bazooka Skirts" }, { "on", "b_unit" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 12, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 7 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "Side shot with a HEAT weapon: Bazooka Skirts give side armour 10 against HEAT." } },
		new GDict { { "rule", "Applique Armour" }, { "on", "b_unit" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 8 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "Side shot with a HEAT missile: Appliqué armour gives armour 13 against HEAT (front and side)." } },
		new GDict { { "rule", "Slat Armour" }, { "on", "b_unit" }, { "a", "Anti-tank missile team" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "Missile", 60, 0, 1, 1, 15, 3, 0, "HEAT" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" }, { "armour_side", 8 } } }, { "step", 3 }, { "sim", "shoot" }, { "ctx", new GDict { { "range_cm", 30 }, { "facing", "side" } } }, { "text", "Side shot with a HEAT missile: Slat armour gives armour 13 against HEAT (front and side)." } },
		new GDict { { "rule", "Smoke" }, { "on", "a_weapon" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" }, { "weapons", new GArray { new GArray { "120mm gun", 100, 0, 2, 2, 22, 2, 0, "" } } } } }, { "b", "Main battle tank" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "" }, { "text", "Play it: in the Shooting Step a weapon with Smoke can fire Smoke instead of shooting to hurt (the hits become Smoke on the target)." } },
		new GDict { { "rule", "Smoke Bombardment" }, { "on", "a_weapon" }, { "a", "Artillery battery" }, { "a_set", new GDict { { "weapons", new GArray { new GArray { "155mm howitzer (bombardment)", 240, 0, 1, 1, 4, 2, 1, "" } } } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 4 }, { "sim", "" }, { "text", "Play it: in the Artillery Step the battery can fire a Smoke Bombardment once per game instead of a normal one." } },
		new GDict { { "rule", "Jump Jet" }, { "on", "a_unit" }, { "a", "Strike aircraft" }, { "a_set", new GDict { { "rules", "" } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 1 }, { "sim", "" }, { "text", "Play it: in the Starting Step strike aircraft arrive on a 4+; with Jump Jet on a 3+." } },
		new GDict { { "rule", "Passengers 2" }, { "on", "a_unit" }, { "a", "Infantry fighting vehicle (transport)" }, { "a_set", new GDict { { "rules", "" } } }, { "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 0 }, { "sim", "" }, { "text", "Passengers N is how many infantry teams ride inside. The Test range has one unit per side, so try it in a battle from the Armies tab: an army with an infantry unit and its transports." } },
	};


	/// <summary>Every ready-made test (the shared list itself: do not change it).</summary>
	public static GArray tests() => TESTS;

	/// <summary>How many times compare() fires each way by default.</summary>
	public static int trials() => TRIALS;

	private static Variant Get(GDict d, string key, Variant fallback) => d.TryGetValue(key, out Variant v) ? v : fallback;

	public static GDict find_test(string rule_name)
	{
		foreach (Variant t in TESTS)
			if (ShootingRules.norm(t.AsGodotDictionary()["rule"].AsString()) == ShootingRules.norm(rule_name))
				return t.AsGodotDictionary();
		return new GDict();
	}

	/// <summary>Every rule a test can be about: the rules with a ready-made test first, then every other rule that has
	/// a description (RulesDB), sorted. [{"name", "tested": bool}].</summary>
	public static GArray all_rules()
	{
		var outList = new GArray();
		var seen = new HashSet<string>();
		foreach (Variant tv in TESTS)
		{
			string rule = tv.AsGodotDictionary()["rule"].AsString();
			outList.Add(new GDict { { "name", rule }, { "tested", true } });
			seen.Add(RulesDB.make_key(rule));
		}
		var others = new List<string>();
		foreach (string n in RulesDB.names())
		{
			string k = RulesDB.make_key(n);
			if (seen.Contains(k) || seen.Contains(RulesDB.make_key(n.TrimSuffix("s"))))
				continue;
			seen.Add(k);
			others.Add(n);
		}
		GdSort.SortCustom(others, (a, b) => GdMath.NaturalNoCaseCompare(a, b) < 0);
		foreach (string n in others)
			outList.Add(new GDict { { "name", n }, { "tested", false } });
		return outList;
	}

	/// <summary>A test for a rule that has no ready-made one: the rule is put on unit A (a main battle tank) against
	/// infantry.</summary>
	public static GDict free_test(string rule_name) => new()
	{
		{ "rule", rule_name }, { "on", "a_unit" }, { "a", "Main battle tank" }, { "a_set", new GDict { { "rules", "" } } },
		{ "b", "Infantry platoon" }, { "b_set", new GDict { { "rules", "" } } }, { "step", 3 }, { "sim", "" },
		{ "text", "The program does not apply this rule by itself yet: it is put on unit A so you can see it on the card and in the explanations, and play its effect by hand." },
	};

	private static string Without(string text, string rule_name) =>
			string.Join(", ", TestUnits.split(text).Where(r => ShootingRules.norm(r) != ShootingRules.norm(rule_name)));

	private static string With(string text, string rule_name)
	{
		string rest = Without(text, rule_name);
		return rest == "" ? rule_name : rest + ", " + rule_name;
	}

	/// <summary>The two configurations [A, B] of a test, with or without its rule.</summary>
	public static GArray configs(GDict test, bool with_rule)
	{
		GDict a = TestUnits.preset(test["a"].AsString());
		a.Merge(Get(test, "a_set", new GDict()).AsGodotDictionary().Duplicate(true), true);
		GDict b = TestUnits.preset(test["b"].AsString());
		b.Merge(Get(test, "b_set", new GDict()).AsGodotDictionary().Duplicate(true), true);
		string ruleName = test["rule"].AsString();
		string on = Get(test, "on", "a_unit").AsString();
		string mark = with_rule ? Lang.Fill(Lang.T("with %s"), ruleName) : Lang.Fill(Lang.T("without %s"), ruleName);
		if (on == "b_unit")
		{
			string rules = Get(b, "rules", "").AsString();
			b["rules"] = with_rule ? With(rules, ruleName) : Without(rules, ruleName);
			b["name"] = $"{b["name"].AsString()} ({mark})";
		}
		else
		{
			if (on == "a_unit")
			{
				string rules = Get(a, "rules", "").AsString();
				a["rules"] = with_rule ? With(rules, ruleName) : Without(rules, ruleName);
			}
			GArray ws = Get(a, "weapons", new GArray()).AsGodotArray();
			for (int i = 0; i < ws.Count; i++)
			{
				GArray row = ws[i].AsGodotArray();
				if (on == "a_weapon" && i == 0 && with_rule)
					row[8] = With(row[8].AsString(), ruleName);
				else
					row[8] = Without(row[8].AsString(), ruleName);
			}
			a["name"] = $"{a["name"].AsString()} ({mark})";
		}
		return new GArray { a, b };
	}

	/// <summary>A fresh battle with the two units of a test: [state, unit A, unit B].</summary>
	public static GArray build(GDict test, bool with_rule)
	{
		GArray cfgs = configs(test, with_rule);
		var units = new List<UnitInstance>();
		for (int side = 0; side < 2; side++)
		{
			UnitData data = TestUnits.unit_from_config(cfgs[side].AsGodotDictionary(), side);
			ModelWeapons.clear_override(data);
			units.Add(UnitInstance.create(data, data.options[0], side));
		}
		var st = new BattleState();
		st.setup_units(new GArray { "A", "B" }, new GArray { 0, 1 },
				new GArray { new GArray { units[0] }, new GArray { units[1] } }, new GArray { "#1f4f9a", "#a82a1a" });
		for (int side = 0; side < 2; side++)
			TestUnits.apply_situation(units[side], cfgs[side].AsGodotDictionary());
		return new GArray { st, units[0], units[1] };
	}

	/// <summary>Fires the test `trials` times with the rule and `trials` times without it (random dice, even when the
	/// dice are normally typed in). The job's result: {"ok", "with": summary, "without": summary}; a summary =
	/// {"trials", "fired" (shots that could be made), "error" (why not, first one), "plan" (the explanation of the first
	/// shot), "hits", "destroyed", "bailed" (averages per trial), "ranged" (Range In: share per attempt 1-3, [0] =
	/// failed)}.</summary>
	public static RollJob compare(GDict test, int trials) => RollJob.Start(async () => (Variant)await Compare(test, trials));

	private static async Task<GDict> Compare(GDict test, int trials)
	{
		bool manual = AppSettings.manual_dice();
		AppSettings.set_manual_dice(false, false);
		var outDict = new GDict { { "ok", Get(test, "sim", "").AsString() != "" }, { "with", new GDict() }, { "without", new GDict() } };
		if (outDict["ok"].AsBool())
		{
			outDict["with"] = await Run(test, true, trials);
			outDict["without"] = await Run(test, false, trials);
		}
		AppSettings.set_manual_dice(manual, false);
		return outDict;
	}

	private static async Task<GDict> Run(GDict test, bool with_rule, int trials)
	{
		string sim = Get(test, "sim", "").AsString();
		int volleys = Get(test, "volleys", 1).AsInt32();
		double hits = 0.0, destroyed = 0.0, bailed = 0.0;
		var ranged = new double[4];
		int fired = 0;
		string error = "", plan = "";
		for (int t = 0; t < trials; t++)
		{
			GArray built = build(test, with_rule);
			var st = built[0].As<BattleState>();
			var a = built[1].As<UnitInstance>();
			var b = built[2].As<UnitInstance>();
			if (sim == "range_in")
			{
				GDict need = CombatPlan.range_in_needed(a, a);
				if (need["needed"].AsInt32() <= 0)
				{
					error = Get(need, "error", "").AsString();
					continue;
				}
				if (t == 0)
					plan = Lang.Fill(Lang.T("Range In on %s (%s)"), DiceRolls.NeededText(need["needed"].AsInt32()),
							string.Join(", ", need["parts"].AsGodotArray().Select(p => p.AsString())));
				int attempt = await CombatRolls.RangeIn(st, a, need["needed"].AsInt32(), "test");
				ranged[attempt] += 1.0;
				fired++;
				continue;
			}
			for (int v = 0; v < volleys; v++)
			{
				if (v > 0)
				{
					a.begin_turn();
					foreach (TeamState m in a.teams)
						m.fired.Clear();
					a.fired_weapons.Clear();
				}
				var shooters = new GArray();
				foreach (TeamState m in a.teams)
					if (m.is_active() && !m.mounted())
					{
						if (!m.weapons.Contains(0))
							m.weapons.Add(0);
						shooters.Add(m);
					}
				var targets = new GArray();
				foreach (TeamState m in b.teams)
					if (m.is_alive() && !m.mounted())
						targets.Add(m);
				if (targets.Count == 0)
					break;
				GDict res;
				if (sim == "bombard")
					res = await CombatRolls.BombardModels(st, a, shooters, 0, b, targets, new GDict { { "attempt", 1 } });
				else
				{
					var ctx = new GDict
					{
						{ "range_cm", 20 }, { "facing", "front" }, { "gone_to_ground", b.is_gone_to_ground() },
						{ "target_stationary", !b.moved() },
					};
					ctx.Merge(Get(test, "ctx", new GDict()).AsGodotDictionary(), true);
					if (t == 0 && v == 0)
						plan = CombatPlan.plan_text(CombatPlan.plan_models(a, shooters, 0, b, targets, ctx));
					res = await CombatRolls.FireModels(st, a, shooters, 0, b, targets, ctx);
				}
				if (!res["ok"].AsBool())
				{
					if (error == "")
						error = (volleys > 1 ? Lang.Fill(Lang.T("turn %d: "), v + 1) : "") + res["error"].AsString();
					continue;
				}
				if (t == 0 && v == 0 && sim == "bombard")
					plan = Lang.Fill(Lang.T("hit on %s"), DiceRolls.NeededText(Get(res, "needed", 0).AsInt32()));
				fired++;
				hits += res["hits"].AsDouble();
				destroyed += res["destroyed"].AsDouble();
				bailed += res["bailed"].AsDouble();
			}
		}
		double div = System.Math.Max(trials, 1);
		var rangedOut = new GArray();
		foreach (double r in ranged)
			rangedOut.Add(r / div);
		return new GDict
		{
			{ "trials", trials }, { "fired", fired }, { "error", error }, { "plan", plan }, { "hits", hits / div },
			{ "destroyed", destroyed / div }, { "bailed", bailed / div }, { "ranged", rangedOut }, { "volleys", volleys },
		};
	}

	private static string Esc(string s) => s.Replace("[", "[lb]");

	/// <summary>The comparison as BBCode for a RichTextLabel.</summary>
	public static string result_bbcode(GDict test, GDict res)
	{
		if (!res["ok"].AsBool())
			return Lang.T("[i]No automatic comparison for this rule: open the test and play it.[/i]");
		string ruleName = test["rule"].AsString();
		string outText = Lang.Fill(Lang.T("[b]%d tries each way, random dice.[/b]"), res["with"].AsGodotDictionary()["trials"].AsInt32()) + "\n";
		foreach (string key in new[] { "with", "without" })
		{
			GDict s = res[key].AsGodotDictionary();
			outText += $"\n[b]{(key == "with" ? Lang.Fill(Lang.T("WITH %s"), ruleName) : Lang.Fill(Lang.T("WITHOUT %s"), ruleName))}[/b]\n";
			if (s["plan"].AsString() != "")
				outText += "   " + s["plan"].AsString() + "\n";
			if (Get(test, "sim", "").AsString() == "range_in")
			{
				GArray r = s["ranged"].AsGodotArray();
				outText += Lang.Fill(Lang.T("   Ranged In: first attempt %d%%, second %d%%, third %d%%, failed %d%%"),
						GdMath.Round(r[1].AsDouble() * 100.0), GdMath.Round(r[2].AsDouble() * 100.0),
						GdMath.Round(r[3].AsDouble() * 100.0), GdMath.Round(r[0].AsDouble() * 100.0)) + "\n";
				continue;
			}
			if (s["fired"].AsInt32() == 0)
			{
				outText += $"   [color=#b35a00]{Esc(Lang.Fill(Lang.T("Cannot fire: %s"), s["error"].AsString()))}[/color]\n";
				continue;
			}
			if (s["error"].AsString() != "")
				outText += $"   [color=#b35a00]{Esc(Lang.Fill(Lang.T("Sometimes cannot fire: %s"), s["error"].AsString()))}[/color]\n";
			outText += Lang.Fill(Lang.T("   on average per try: [b]%.2f[/b] hits, [b]%.2f[/b] models destroyed, [b]%.2f[/b] Bailed Out"),
					s["hits"].AsDouble(), s["destroyed"].AsDouble(), s["bailed"].AsDouble()) + "\n";
		}
		return outText;
	}
}
