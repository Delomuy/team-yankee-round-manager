using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The units of the Test range as plain dictionaries ("configurations"), so that the Test range form, its scenarios
/// and the special rule tests (RuleTests) all build their units the same way.
///
/// A configuration: {"name", "kind" (Kind), the numbers of NUMBERS, "rules" (comma separated), "weapons": [[name,
/// range, minimum range, ROF halted, ROF moving, Anti-tank, Firepower, 0 direct / 1 artillery / 2 salvo, weapon
/// rules], ...] (at most WEAPON_ROWS), and optionally "situation": {"move" (UnitDefs.MoveMode), "dist", "bailed",
/// "bogged", "pinned", "foxholes", "building", "shot"}}.
/// GDScript cannot read C# constants: the tables are given by presets(), scenarios(), numbers(), kind_names(),
/// step_names(), weapon_rows() and situation_defaults() (the shared tables themselves: do not change them).
/// </summary>
[GlobalClass]
public partial class TestUnits : RefCounted
{
	// Kind (0..4): INFANTRY, TANK, UNARMOURED, HELICOPTER, STRIKE
	private const int Infantry = 0, Tank = 1, Unarmoured = 2, Helicopter = 3, Strike = 4;
	private const int WEAPON_ROWS = 3;
	private const int Auto = -1, Halted = 0, BailedOut = 1;

	private static readonly GArray NUMBERS = new()
	{
		new GArray { "models", "Models", 1, 12 },
		new GArray { "is_hit_on", "Is Hit On", 2, 6 },
		new GArray { "save", "Save", 0, 6 },
		new GArray { "armour_front", "Front", 0, 25 },
		new GArray { "armour_side", "Side", 0, 25 },
		new GArray { "armour_top", "Top", 0, 5 },
		new GArray { "skill", "Skill", 2, 6 },
		new GArray { "courage", "Courage", 2, 6 },
		new GArray { "rally", "Rally/Remount", 2, 6 },
		new GArray { "assault", "Assault", 0, 6 },
		new GArray { "counterattack", "Counterattack", 0, 6 },
		new GArray { "cross_skill", "Cross", 0, 6 },
		new GArray { "tactical", "Tactical", 0, 100 },
		new GArray { "terrain_dash", "Terrain", 0, 200 },
		new GArray { "cross_dash", "Cross-country", 0, 200 },
		new GArray { "road_dash", "Road", 0, 200 },
	};


	private static readonly GDict SITUATION = new()
	{
		{ "move", 0 },
		{ "dist", 0 },
		{ "bailed", 0 },
		{ "bogged", 0 },
		{ "pinned", false },
		{ "foxholes", false },
		{ "building", false },
		{ "shot", false },
	};


	private static readonly GDict PRESETS = new()
	{
		{ "Infantry platoon", new GDict { { "name", "Rifle platoon" }, { "kind", 0 }, { "models", 5 }, { "is_hit_on", 4 }, { "save", 3 }, { "skill", 4 }, { "courage", 4 }, { "rally", 4 }, { "assault", 4 }, { "counterattack", 4 }, { "cross_skill", 0 }, { "tactical", 20 }, { "terrain_dash", 20 }, { "cross_dash", 30 }, { "road_dash", 30 }, { "rules", "" }, { "weapons", new GArray { new GArray { "Rifle team", 20, 0, 2, 1, 1, 6, 0, "Pinned ROF 1" }, new GArray { "Dragon missile", 80, 20, 1, 0, 18, 3, 0, "Guided, HEAT" }, new GArray { "LAW anti-tank", 10, 0, 1, 1, 12, 5, 0, "HEAT, Slow Firing" } } } } },
		{ "Anti-tank missile team", new GDict { { "name", "Missile section" }, { "kind", 0 }, { "models", 3 }, { "is_hit_on", 3 }, { "save", 3 }, { "skill", 4 }, { "courage", 4 }, { "rally", 4 }, { "assault", 6 }, { "counterattack", 4 }, { "cross_skill", 0 }, { "tactical", 20 }, { "terrain_dash", 20 }, { "cross_dash", 30 }, { "road_dash", 30 }, { "rules", "" }, { "weapons", new GArray { new GArray { "TOW missile", 100, 20, 1, 0, 21, 2, 0, "Guided, HEAT, Heavy Weapon" } } } } },
		{ "Anti-aircraft missile team", new GDict { { "name", "SAM section" }, { "kind", 0 }, { "models", 3 }, { "is_hit_on", 3 }, { "save", 3 }, { "skill", 4 }, { "courage", 4 }, { "rally", 4 }, { "assault", 6 }, { "counterattack", 4 }, { "cross_skill", 0 }, { "tactical", 20 }, { "terrain_dash", 20 }, { "cross_dash", 30 }, { "road_dash", 30 }, { "rules", "" }, { "weapons", new GArray { new GArray { "Stinger SAM", 80, 20, 1, 1, 7, 4, 0, "Guided AA" } } } } },
		{ "Main battle tank", new GDict { { "name", "Tank platoon" }, { "kind", 1 }, { "models", 3 }, { "is_hit_on", 4 }, { "save", 0 }, { "armour_front", 18 }, { "armour_side", 8 }, { "armour_top", 2 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 4 }, { "counterattack", 4 }, { "cross_skill", 2 }, { "tactical", 35 }, { "terrain_dash", 40 }, { "cross_dash", 60 }, { "road_dash", 70 }, { "rules", "Thermal Imaging, Chobham Armour" }, { "weapons", new GArray { new GArray { "120mm gun", 100, 0, 2, 2, 22, 2, 0, "Advanced Stabiliser, Laser Rangefinder, Smoke" }, new GArray { "7.62mm MG", 40, 0, 3, 3, 2, 6, 0, "" }, new GArray { ".50 cal AA MG", 50, 0, 3, 2, 4, 5, 0, "" } } } } },
		{ "Infantry fighting vehicle (transport)", new GDict { { "name", "IFV platoon" }, { "kind", 1 }, { "models", 3 }, { "is_hit_on", 4 }, { "save", 0 }, { "armour_front", 5 }, { "armour_side", 3 }, { "armour_top", 1 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 3 }, { "tactical", 25 }, { "terrain_dash", 35 }, { "cross_dash", 50 }, { "road_dash", 60 }, { "rules", "Passengers 2, Thermal Imaging" }, { "weapons", new GArray { new GArray { "25mm gun", 60, 0, 3, 2, 8, 5, 0, "Stabiliser, Anti-helicopter" }, new GArray { "Missile", 120, 20, 1, 0, 21, 3, 0, "Guided, HEAT, Tandem Warhead" }, new GArray { "7.62mm MG", 40, 0, 3, 3, 2, 6, 0, "" } } } } },
		{ "Artillery battery", new GDict { { "name", "SP howitzer battery" }, { "kind", 1 }, { "models", 3 }, { "is_hit_on", 4 }, { "save", 0 }, { "armour_front", 2 }, { "armour_side", 1 }, { "armour_top", 1 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 3 }, { "tactical", 25 }, { "terrain_dash", 35 }, { "cross_dash", 45 }, { "road_dash", 55 }, { "rules", "" }, { "weapons", new GArray { new GArray { "155mm howitzer (bombardment)", 240, 0, 1, 1, 4, 2, 1, "Smoke Bombardment" }, new GArray { "155mm howitzer (direct)", 60, 0, 1, 1, 14, 1, 0, "Brutal, Slow Firing" }, new GArray { ".50 cal AA MG", 50, 0, 3, 2, 4, 5, 0, "" } } } } },
		{ "Rocket launcher battery", new GDict { { "name", "Rocket launcher battery" }, { "kind", 1 }, { "models", 3 }, { "is_hit_on", 4 }, { "save", 0 }, { "armour_front", 1 }, { "armour_side", 1 }, { "armour_top", 0 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 3 }, { "tactical", 25 }, { "terrain_dash", 35 }, { "cross_dash", 45 }, { "road_dash", 55 }, { "rules", "MLRS" }, { "weapons", new GArray { new GArray { "Rocket launcher (salvo)", 200, 0, 1, 1, 4, 5, 2, "" } } } } },
		{ "Anti-aircraft gun", new GDict { { "name", "AA platoon" }, { "kind", 1 }, { "models", 2 }, { "is_hit_on", 4 }, { "save", 0 }, { "armour_front", 1 }, { "armour_side", 1 }, { "armour_top", 0 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 3 }, { "tactical", 25 }, { "terrain_dash", 35 }, { "cross_dash", 50 }, { "road_dash", 60 }, { "rules", "" }, { "weapons", new GArray { new GArray { "Quad 23mm AA gun", 60, 0, 4, 3, 7, 5, 0, "Dedicated AA, Radar" } } } } },
		{ "Truck (unarmoured)", new GDict { { "name", "Truck section" }, { "kind", 2 }, { "models", 2 }, { "is_hit_on", 3 }, { "save", 4 }, { "skill", 5 }, { "courage", 5 }, { "rally", 5 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 4 }, { "tactical", 20 }, { "terrain_dash", 20 }, { "cross_dash", 40 }, { "road_dash", 80 }, { "rules", "Passengers 2" }, { "weapons", new GArray { new GArray { ".50 cal AA MG", 50, 0, 3, 2, 4, 5, 0, "" } } } } },
		{ "Attack helicopter", new GDict { { "name", "Attack helicopter flight" }, { "kind", 3 }, { "models", 2 }, { "is_hit_on", 4 }, { "save", 4 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 0 }, { "tactical", 0 }, { "terrain_dash", 0 }, { "cross_dash", 0 }, { "road_dash", 0 }, { "rules", "Hunter-Killer" }, { "weapons", new GArray { new GArray { "Guided missile", 120, 20, 1, 1, 21, 3, 0, "Guided, HEAT" }, new GArray { "20mm gun", 20, 0, 3, 3, 5, 5, 0, "Anti-helicopter" } } } } },
		{ "Strike aircraft", new GDict { { "name", "Strike aircraft flight" }, { "kind", 4 }, { "models", 2 }, { "is_hit_on", 4 }, { "save", 5 }, { "skill", 4 }, { "courage", 4 }, { "rally", 3 }, { "assault", 0 }, { "counterattack", 0 }, { "cross_skill", 0 }, { "tactical", 0 }, { "terrain_dash", 0 }, { "cross_dash", 0 }, { "road_dash", 0 }, { "rules", "" }, { "weapons", new GArray { new GArray { "30mm gun", 20, 0, 0, 3, 11, 5, 0, "" }, new GArray { "Bombs", 20, 0, 1, 1, 5, 2, 2, "" } } } } },
	};


	private static readonly GArray SCENARIOS = new()
	{
		new GDict { { "name", "Tanks against tanks" }, { "text", "Direct fire of tank guns at armoured tanks: front and side armour, Anti-tank against armour, Firepower, Bailed Out." }, { "a", "Main battle tank" }, { "b", "Main battle tank" }, { "step", 3 }, { "a_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)", "Anti-aircraft gun" } }, { "b_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)", "Truck (unarmoured)" } } },
		new GDict { { "name", "Infantry against infantry" }, { "text", "Rifles and machine-guns at infantry: Infantry Saves, Bulletproof Cover (Foxholes, buildings), Pinned Down after 5 hits." }, { "a", "Infantry platoon" }, { "b", "Infantry platoon" }, { "step", 3 }, { "a_choices", new GArray { "Infantry platoon", "Anti-tank missile team" } }, { "b_choices", new GArray { "Infantry platoon", "Anti-tank missile team" } }, { "b_sit", new GDict { { "foxholes", true } } } },
		new GDict { { "name", "Tanks against infantry" }, { "text", "Tank guns and MGs at infantry teams: what Firepower does against infantry in cover." }, { "a", "Main battle tank" }, { "b", "Infantry platoon" }, { "step", 3 }, { "a_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)" } }, { "b_choices", new GArray { "Infantry platoon", "Anti-tank missile team" } } },
		new GDict { { "name", "Infantry against tanks" }, { "text", "Infantry anti-tank weapons (HEAT, Guided missiles) at armoured tanks: special armour and side shots." }, { "a", "Anti-tank missile team" }, { "b", "Main battle tank" }, { "step", 3 }, { "a_choices", new GArray { "Anti-tank missile team", "Infantry platoon" } }, { "b_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)", "Truck (unarmoured)" } } },
		new GDict { { "name", "Ground to air: against helicopters" }, { "text", "Anti-aircraft guns and missiles at helicopters: Dedicated AA, Guided AA, ROF 1 for other weapons, Firepower re-rolls." }, { "a", "Anti-aircraft gun" }, { "b", "Attack helicopter" }, { "step", 3 }, { "a_choices", new GArray { "Anti-aircraft gun", "Anti-aircraft missile team", "Infantry platoon", "Main battle tank" } }, { "b_choices", new GArray { "Attack helicopter" } } },
		new GDict { { "name", "Ground to air: against strike aircraft" }, { "text", "Only anti-aircraft weapons can shoot at strike aircraft; Radar adds range." }, { "a", "Anti-aircraft gun" }, { "b", "Strike aircraft" }, { "step", 3 }, { "a_choices", new GArray { "Anti-aircraft gun", "Anti-aircraft missile team", "Main battle tank" } }, { "b_choices", new GArray { "Strike aircraft" } } },
		new GDict { { "name", "Air to ground: helicopters" }, { "text", "Attack helicopters with guided missiles at tanks, or guns at infantry." }, { "a", "Attack helicopter" }, { "b", "Main battle tank" }, { "step", 3 }, { "a_choices", new GArray { "Attack helicopter" } }, { "b_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)", "Infantry platoon", "Truck (unarmoured)" } } },
		new GDict { { "name", "Air to ground: strike aircraft" }, { "text", "Strike aircraft arrive in the Starting Step, then shoot or drop bombs (Artillery Step)." }, { "a", "Strike aircraft" }, { "b", "Infantry platoon" }, { "step", 1 }, { "a_choices", new GArray { "Strike aircraft" } }, { "b_choices", new GArray { "Infantry platoon", "Main battle tank", "Truck (unarmoured)" } } },
		new GDict { { "name", "Air to air: helicopters" }, { "text", "Helicopters shoot at helicopters: only Anti-helicopter weapons can." }, { "a", "Attack helicopter" }, { "b", "Attack helicopter" }, { "step", 3 }, { "a_choices", new GArray { "Attack helicopter" } }, { "b_choices", new GArray { "Attack helicopter" } } },
		new GDict { { "name", "Artillery against infantry" }, { "text", "Range In with a spotter, bombard infantry under the Template: automatic Pin Down, Bulletproof Cover." }, { "a", "Artillery battery" }, { "b", "Infantry platoon" }, { "step", 4 }, { "a_choices", new GArray { "Artillery battery", "Rocket launcher battery" } }, { "b_choices", new GArray { "Infantry platoon", "Anti-tank missile team" } } },
		new GDict { { "name", "Artillery against tanks" }, { "text", "Bombardments hit armoured tanks on their Top armour." }, { "a", "Artillery battery" }, { "b", "Main battle tank" }, { "step", 4 }, { "a_choices", new GArray { "Artillery battery", "Rocket launcher battery" } }, { "b_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)", "Truck (unarmoured)" } } },
		new GDict { { "name", "Assault: infantry against infantry" }, { "text", "Charge, Defensive Fire, assault rolls and Counterattack between infantry." }, { "a", "Infantry platoon" }, { "b", "Infantry platoon" }, { "step", 5 }, { "a_choices", new GArray { "Infantry platoon" } }, { "b_choices", new GArray { "Infantry platoon", "Anti-tank missile team" } } },
		new GDict { { "name", "Assault: tanks against infantry" }, { "text", "Tanks assault infantry: Defensive Fire at the tanks' side armour, infantry hitting top armour." }, { "a", "Main battle tank" }, { "b", "Infantry platoon" }, { "step", 5 }, { "a_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)" } }, { "b_choices", new GArray { "Infantry platoon", "Anti-tank missile team" } } },
		new GDict { { "name", "Movement and Cross Checks" }, { "text", "Tactical moves, Dashes, Cross Checks (Bogged Down) and movement orders." }, { "a", "Main battle tank" }, { "b", "Infantry platoon" }, { "step", 2 }, { "a_choices", new GArray { "Main battle tank", "Infantry fighting vehicle (transport)", "Infantry platoon", "Truck (unarmoured)" } }, { "b_choices", new GArray { "Infantry platoon", "Main battle tank" } } },
	};


	private static readonly string[] KIND_NAMES = { "Infantry / gun teams", "Armoured tank", "Unarmoured vehicle", "Helicopter", "Strike aircraft" };

	private static readonly string[] STEP_NAMES = { "Round 0 (transport set-up)", "Starting Step", "Movement Step", "Shooting Step", "Artillery Step", "Assault Step" };

	/// <summary>[field, label, min, max]. Labels are short (three pairs per row in the form).</summary>
	public static GArray numbers() => NUMBERS;

	public static GDict situation_defaults() => SITUATION;

	public static GDict presets() => PRESETS;

	/// <summary>Ready-made match-ups of the Test range. "a" / "b" = the preset each side starts with, "a_choices" /
	/// "b_choices" = the presets offered for that side on the scenario page, "step" = index into step_names(),
	/// "a_sit" / "b_sit" = the situation each side starts in.</summary>
	public static GArray scenarios() => SCENARIOS;

	public static GArray kind_names() => new(KIND_NAMES.Select(s => (Variant)s).ToArray());

	public static GArray step_names() => new(STEP_NAMES.Select(s => (Variant)s).ToArray());

	public static int weapon_rows() => WEAPON_ROWS;

	private static Variant Get(GDict d, string key, Variant fallback) => d.TryGetValue(key, out Variant v) ? v : fallback;

	/// <summary>A copy of a preset (an empty unit for an unknown name).</summary>
	public static GDict preset(string preset_name)
	{
		if (PRESETS.TryGetValue(preset_name, out Variant p))
			return p.AsGodotDictionary().Duplicate(true);
		return new GDict { { "name", "Test unit" }, { "kind", Infantry }, { "weapons", new GArray() } };
	}

	public static GDict scenario(string scenario_name)
	{
		foreach (Variant s in SCENARIOS)
			if (s.AsGodotDictionary()["name"].AsString() == scenario_name)
				return s.AsGodotDictionary();
		return new GDict();
	}

	/// <summary>A configuration's situation with every key filled in.</summary>
	public static GDict situation(GDict cfg)
	{
		GDict outDict = SITUATION.Duplicate();
		outDict.Merge(Get(cfg, "situation", new GDict()).AsGodotDictionary(), true);
		return outDict;
	}

	public static string[] split(string text) =>
			text.Split(",").Where(p => p.StripEdges() != "").Select(p => p.StripEdges()).ToArray();

	/// <summary>A real card as a test configuration.</summary>
	public static GDict config_from_card(UnitData u)
	{
		int kind = Infantry;
		if (u.category == 0)
			kind = u.unit_type.ToLowerInvariant().Contains("unarmoured") ? Unarmoured : Tank;
		else if (u.category == 2)
			kind = u is AirUnitData air && air.aircraft_type == "helicopter" ? Helicopter : Strike;
		var a = u as ArmoredUnitData;
		var cfg = new GDict
		{
			{ "name", u.display_name }, { "kind", kind }, { "models", u.options.Count > 0 ? u.options[0].models : 1 },
			{ "is_hit_on", u.is_hit_on }, { "save", u.save }, { "skill", u.skill }, { "courage", u.courage },
			{ "rally", u.remount > 0 ? u.remount : u.rally }, { "assault", u.assault }, { "counterattack", u.counterattack },
			{ "cross_skill", System.Math.Max(u.cross_skill, 0) }, { "tactical", System.Math.Max(u.tactical, 0) },
			{ "terrain_dash", System.Math.Max(u.terrain_dash, 0) }, { "cross_dash", System.Math.Max(u.cross_dash, 0) },
			{ "road_dash", System.Math.Max(u.road_dash, 0) }, { "rules", string.Join(", ", u.special_rules) },
			{ "armour_front", a != null ? a.armour_front : 0 },
			{ "armour_side", a != null ? a.armour_side : 0 },
			{ "armour_top", a != null ? a.armour_top : 0 },
		};
		var ws = new GArray();
		foreach (WeaponData w in u.weapons)
			if (ws.Count < WEAPON_ROWS)
				ws.Add(new GArray
				{
					w.weapon_name, w.range_cm, w.range_cm_min, w.rof_static, w.rof_moving, w.anti_tank,
					System.Math.Max(w.firepower, 1), w.artillery ? 1 : (w.salvo ? 2 : 0), string.Join(", ", w.rules),
				});
		cfg["weapons"] = ws;
		return cfg;
	}

	/// <summary>Builds the UnitData a configuration describes. `side` 0 = A, 1 = B (only used for the card id).</summary>
	public static UnitData unit_from_config(GDict cfg, int side)
	{
		int kind = Get(cfg, "kind", Infantry).AsInt32();
		UnitData u;
		switch (kind)
		{
			case Tank:
			case Unarmoured:
				var a = new ArmoredUnitData
				{
					armour_front = Get(cfg, "armour_front", 0).AsInt32(),
					armour_side = Get(cfg, "armour_side", 0).AsInt32(),
					armour_top = Get(cfg, "armour_top", 0).AsInt32(),
					unit_type = kind == Unarmoured ? "Unarmoured Tank Unit" : "Tank Unit",
				};
				u = a;
				break;
			case Helicopter:
			case Strike:
				u = new AirUnitData
				{
					aircraft_type = kind == Helicopter ? "helicopter" : "jet",
					unit_type = kind == Helicopter ? "Helicopter Unit" : "Strike Aircraft Unit",
				};
				break;
			default:
				u = new GroundUnitData { unit_type = "Infantry Unit" };
				break;
		}
		u.id = new StringName(side == 0 ? "TEST_A" : "TEST_B");
		string shown = Get(cfg, "name", "").AsString().StripEdges();
		u.display_name = shown != "" ? shown : "Test unit";
		u.nation = "Test";
		foreach (Variant rowV in NUMBERS)
		{
			GArray row = rowV.AsGodotArray();
			string key = row[0].AsString();
			if (key == "models" || key == "rally" || key.StartsWith("armour"))
				continue;
			int value = Get(cfg, key, row[2]).AsInt32();
			switch (key)
			{
				case "is_hit_on": u.is_hit_on = value; break;
				case "save": u.save = value; break;
				case "skill": u.skill = value; break;
				case "courage": u.courage = value; break;
				case "assault": u.assault = value; break;
				case "counterattack": u.counterattack = value; break;
				case "cross_skill": u.cross_skill = value; break;
				case "tactical": u.tactical = value; break;
				case "terrain_dash": u.terrain_dash = value; break;
				case "cross_dash": u.cross_dash = value; break;
				case "road_dash": u.road_dash = value; break;
				default: u.Set(key, value); break;
			}
		}
		u.rally = Get(cfg, "rally", 2).AsInt32();
		u.remount = u.rally;
		u.morale = u.courage;
		if (kind == Helicopter || kind == Strike)      // aircraft move anywhere
		{
			u.tactical = Auto;
			u.terrain_dash = Auto;
			u.cross_dash = Auto;
			u.road_dash = Auto;
		}
		if (u.cross_skill <= 0)
			u.cross_skill = Auto;
		u.special_rules = split(Get(cfg, "rules", "").AsString());
		var weapons = new Godot.Collections.Array<WeaponData>();
		foreach (Variant item in Get(cfg, "weapons", new GArray()).AsGodotArray())
		{
			GArray src = item.AsGodotArray();
			string wname = src[0].AsString().StripEdges();
			if (wname == "")
				continue;
			weapons.Add(new WeaponData
			{
				weapon_name = wname,
				range_cm = src[1].AsInt32(),
				range_cm_min = src[2].AsInt32(),
				rof_static = src[3].AsInt32(),
				rof_moving = src[4].AsInt32(),
				anti_tank = src[5].AsInt32(),
				firepower = src[6].AsInt32(),
				artillery = src[7].AsInt32() == 1,
				salvo = src[7].AsInt32() == 2,
				rules = split(src[8].AsString()),
			});
		}
		u.weapons = weapons;
		var o = new UnitOption { models = Get(cfg, "models", 1).AsInt32() };
		o.label = $"{o.models}x {u.display_name}";
		o.composition = new GArray { new GDict { { "count", o.models }, { "name", u.display_name } } };
		u.options = new Godot.Collections.Array<UnitOption> { o };
		return u;
	}

	/// <summary>Puts a unit in the situation of its configuration (how it moved, Pinned Down, Foxholes, building,
	/// Bailed Out and Bogged Down models, already shot).</summary>
	public static void apply_situation(UnitInstance u, GDict cfg)
	{
		GDict s = situation(cfg);
		int mode = s["move"].AsInt32();
		int dist = s["dist"].AsInt32();
		int bailed = s["bailed"].AsInt32(), bogged = s["bogged"].AsInt32();
		for (int i = 0; i < u.teams.Count; i++)
		{
			TeamState m = u.teams[i];
			m.move_mode = mode;
			m.move_distance = mode == Halted ? 0 : System.Math.Min(dist, u.slider_limit(mode));
			if (i < bailed && u.uses_armour())
				m.status = BailedOut;
			else if (i < bailed + bogged)
				m.cross_failed = true;
			if (s["building"].AsBool() && !m.is_vehicle)
				m.in_building = true;
		}
		u.sync_movement();
		u.pinned = s["pinned"].AsBool() && u.can_be_pinned();
		u.foxholes = s["foxholes"].AsBool() && u.is_ground();
		u.shot_this_turn = s["shot"].AsBool();
	}
}
