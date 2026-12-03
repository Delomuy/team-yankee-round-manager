using System;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Runtime state of one unit on the table. Static stats stay in `data`; everything that changes during the battle
/// (models, movement, pinned, what has fired ...) lives here. Movement modes: UnitDefs.MoveMode.
/// </summary>
[GlobalClass]
public partial class UnitInstance : RefCounted
{
	private const int Halted = 0, Tactical = 1, TerrainDash = 2, CrossDash = 3, RoadDash = 4;   // UnitDefs.MoveMode
	private const int BailedOut = 1, Destroyed = 2;                                              // UnitDefs.Status
	private const int ArmoredCategory = 0, GroundCategory = 1, AirCategory = 2;                  // UnitDefs.Category

	private static readonly Regex ReplaceText = new(@"(?i)^\s*replace\s+(any or all|all|any|up to \w+|the|one|two|three|\d+x?)?"
			+ @"\s*(.+?)\s+(?:tanks\s+)?with\s+(?:an?\s+)?(.+?)\s*(?:\[[^\]]*\]|\([A-Z]{1,3}\d+\w*\))?\s*(?:for|at)\b");

	public UnitData data { get; set; }
	public UnitOption option { get; set; }
	public int owner_id { get; set; }
	public string label { get; set; } = "";
	// a field, not a property: a property would reserve the name set_code, which is a method here
	public string code = "";                              // "IA": type letter + unit letter
	public UnitInstance transport_of { get; set; }         // set on a transport unit: the unit it came with
	public int upgrade_points { get; set; }
	public string[] upgrade_lines { get; set; } = Array.Empty<string>();
	/// <summary>Key of the formation the unit belongs to ("" = support unit) and its slot ("hq" for the HQ).</summary>
	public string formation { get; set; } = "";
	public string formation_slot { get; set; } = "";
	public Godot.Collections.Array<TeamState> teams { get; set; } = new();

	// per-turn state: reset when the owner's turn begins, so the enemy still sees how the unit moved in its own turn
	public int move_mode { get; set; } = Halted;
	public int move_distance { get; set; }
	public bool cross_failed { get; set; }
	public string order { get; set; } = "";                // "", "blitz", "follow_me", "cross_here", "dig_in"
	public bool order_failed { get; set; }
	public bool shot_this_turn { get; set; }
	public bool assaulted_this_turn { get; set; }
	public bool bombarded_this_turn { get; set; }
	public bool air_arrived { get; set; }                  // Strike Aircraft: arrived this turn
	public bool spotted_this_turn { get; set; }
	public bool foxholes { get; set; }                     // Dig In succeeded
	public GDict fired_weapons { get; set; } = new();      // weapon index -> true

	// persists between turns
	public bool pinned { get; set; }
	public int hits_taken { get; set; }
	public GDict used_once { get; set; } = new();          // weapon index -> true ("One Shot", "Smoke Bombardment")

	// GDScript does not see overloaded static C# methods: each has its own name.
	public static UnitInstance create(UnitData p_data, UnitOption p_option, int p_owner) =>
			create_sized(p_data, p_option, p_owner, 0);

	/// <summary>`p_models` &gt; 0 sets the number of models for a card without sizes (a transport with another unit).</summary>
	public static UnitInstance create_sized(UnitData p_data, UnitOption p_option, int p_owner, int p_models)
	{
		var unit = new UnitInstance { data = p_data, option = p_option, owner_id = p_owner, label = p_data.display_name };
		unit.BuildTeams(p_models);
		return unit;
	}

	private static string Text(GDict d, string key, string fallback = "") =>
			d.ContainsKey(key) ? d[key].AsString() : fallback;

	/// <summary>One TeamState per model. Models are separate even when they are the same kind.</summary>
	private void BuildTeams(int models)
	{
		teams.Clear();
		foreach (Variant v in option?.composition ?? new GArray())
		{
			GDict item = v.AsGodotDictionary();
			if (Text(item, "unit_id") != "")
				continue;                                     // a transport with its own card is a unit of its own
			int count = item.ContainsKey("count") ? item["count"].AsInt32() : 1;
			string name = Text(item, "name", data.display_name);
			for (int i = 0; i < count; i++)
				teams.Add(TeamState.create(name));
		}
		if (teams.Count == 0)
		{
			int count = option != null ? Math.Max(option.models, 1) : Math.Max(models, 1);
			for (int i = 0; i < count; i++)
				teams.Add(TeamState.create(data.display_name));
		}
		foreach (TeamState t in teams)
		{
			UnitData card = ModelWeapons.ref_card(t.kind) ?? data;
			t.rides_on_top_ok = card.category == ArmoredCategory && card is ArmoredUnitData
					&& !card.unit_type.ToLowerInvariant().Contains("unarmoured");
			t.is_vehicle = ModelWeapons.is_vehicle(data, t.kind);
			t.is_aircraft = ModelWeapons.is_aircraft(data, t.kind);
			t.capacity = ModelWeapons.capacity(data, t.kind);
			set_variant(t, "");
		}
		apply_model_weapons();
		set_code(code);
	}

	/// <summary>Makes `t` the version `variant` of its kind ("" = its kind) and gives it that version's armour.</summary>
	public void set_variant(TeamState t, string variant)
	{
		t.variant = ArmoredUnitData.norm_name(variant) == ArmoredUnitData.norm_name(t.kind) ? "" : variant;
		t.armour = data is ArmoredUnitData armoured ? armoured.armour_variant(t.shown_kind()) : new GDict();
		if (t.code != "")
			t.team_name = $"{t.code} {t.shown_kind()}".Trim();
	}

	/// <summary>
	/// Applies the bought "Replace ... with ..." upgrades: [{"text", "qty"}] (qty 0 = every model the text names).
	/// The models keep their weapons; their name and armour change. Returns how many models changed.
	/// </summary>
	public int apply_replacements(GArray bought)
	{
		int changed = 0;
		foreach (Variant v in bought)
		{
			GDict b = v.AsGodotDictionary();
			GDict rep = replacement(Text(b, "text"));
			if (rep.Count == 0)
				continue;
			int left = b.ContainsKey("qty") ? b["qty"].AsInt32() : 0;
			if (left <= 0 || rep["all"].AsBool())
				left = teams.Count;
			string from = ArmoredUnitData.norm_name(rep["from"].AsString());
			foreach (TeamState t in teams)
			{
				if (left <= 0)
					break;
				if (t.variant != "")
					continue;
				string k = ArmoredUnitData.norm_name(t.kind);
				// a transport with its own card is named after the card ("M2 Bradley Transport")
				if (k == from || k + "s" == from || k == from + "s"
						|| (transport_of != null && k.StartsWith(from + " ", StringComparison.Ordinal)))
				{
					set_variant(t, rep["to"].AsString());
					left--;
					changed++;
				}
			}
		}
		return changed;
	}

	/// <summary>
	/// Reads "Replace any or all M1 Abrams with IPM1 Abrams for +1 point per tank.": {"from", "to", "all"}, or {} when
	/// it does not swap one model for another.
	/// </summary>
	public static GDict replacement(string text)
	{
		Match m = ReplaceText.Match(text);
		if (!m.Success)
			return new GDict();
		string from = m.Groups[2].Value.Trim();
		if (from.ToLowerInvariant().EndsWith(" tanks", StringComparison.Ordinal))
			from = from[..^6];
		return new GDict
		{
			{ "from", from }, { "to", m.Groups[3].Value.Trim() },
			{ "all", m.Groups[1].Value.ToLowerInvariant() is "all" or "the" },
		};
	}

	/// <summary>Gives the unit its code ("IA") and numbers its models ("IA1", "IA2" ...).</summary>
	public void set_code(string p_code)
	{
		code = p_code;
		for (int i = 0; i < teams.Count; i++)
		{
			teams[i].code = $"{code}{i + 1}";
			teams[i].team_name = $"{teams[i].code} {teams[i].shown_kind()}".Trim();
		}
	}

	/// <summary>(Re)reads which weapons each model can fire.</summary>
	public void apply_model_weapons()
	{
		foreach (TeamState t in teams)
			t.weapons = ModelWeapons.weapons_for(data, t.kind);
	}

	private Godot.Collections.Array<TeamState> Teams(Func<TeamState, bool> wanted) => new(teams.Where(wanted).ToArray());

	/// <summary>Models that can fire weapon `widx` right now (OK and not carried).</summary>
	public Godot.Collections.Array<TeamState> teams_with_weapon(int widx) =>
			Teams(t => t.is_active() && !t.mounted() && t.weapons.Contains(widx));

	/// <summary>Infantry / gun models (the ones that can be carried).</summary>
	public Godot.Collections.Array<TeamState> foot_teams() => Teams(t => t.is_alive() && !t.is_vehicle);

	public int total_teams() => teams.Count;

	public int count_status(int s) => teams.Count(t => t.status == s);

	/// <summary>
	/// Models that can be hit: alive and not carried (if the whole unit is carried, every living model).
	/// </summary>
	public Godot.Collections.Array<TeamState> alive_teams()
	{
		Godot.Collections.Array<TeamState> on_foot = Teams(t => t.is_alive() && !t.mounted());
		return on_foot.Count > 0 ? on_foot : Teams(t => t.is_alive());
	}

	/// <summary>Models that can move, shoot and assault: OK and not carried.</summary>
	public Godot.Collections.Array<TeamState> active_teams() => Teams(t => t.is_active() && !t.mounted());

	public int mounted_count() => teams.Count(t => t.mounted());

	public bool is_destroyed() => count_status(Destroyed) >= teams.Count;

	// classification
	public bool is_air() => data.category == AirCategory;
	public bool is_armored() => data.category == ArmoredCategory;
	public bool is_ground() => data.category == GroundCategory;
	public bool is_unarmoured() => is_armored() && data.unit_type.ToLowerInvariant().Contains("unarmoured");
	public bool is_helicopter() => is_air() && data is AirUnitData { aircraft_type: "helicopter" };
	public bool is_strike_aircraft() => is_air() && !is_helicopter();

	/// <summary>True for fully armoured tank teams (Armour ratings instead of Saves).</summary>
	public bool uses_armour() => is_armored() && !is_unarmoured() && data is ArmoredUnitData;

	public int armour(string facing) => armour(facing, null);

	/// <summary>Armour rating of a facing; `model` = that model's own armour when its version differs.</summary>
	public int armour(string facing, TeamState model)
	{
		if (model != null && model.armour.ContainsKey(facing))
			return model.armour[facing].AsInt32();
		if (data is not ArmoredUnitData a)
			return 0;
		return facing switch { "front" => a.armour_front, "side" => a.armour_side, "top" => a.armour_top, _ => 0 };
	}

	public GArray armour_rules() => armour_rules(null);

	/// <summary>Special rules that count for a model's armour: the card's, plus its armour version's own.</summary>
	public GArray armour_rules(TeamState model)
	{
		var result = new GArray(data.special_rules.Select(r => (Variant)r));
		if (model != null && model.armour.ContainsKey("rules"))
		{
			Variant rules = model.armour["rules"];
			foreach (string r in rules.VariantType == Variant.Type.Array
					? rules.AsGodotArray().Select(x => x.AsString()).ToArray() : rules.AsStringArray())
				if (!result.Contains(r))
					result.Add(r);
		}
		return result;
	}

	public int save_value() => data.save;

	public bool can_be_pinned() => !is_air() && !uses_armour();

	// movement

	/// <summary>Distance limit in cm for a movement mode. -1 = unlimited, 0 = no movement.</summary>
	public int movement_limit(int mode) => mode switch
	{
		Tactical => data.tactical,
		TerrainDash => data.terrain_dash,
		CrossDash => data.cross_dash,
		RoadDash => data.road_dash,
		_ => 0,
	};

	public bool moved() => move_mode != Halted;

	public bool is_dash() => move_mode >= TerrainDash;

	/// <summary>Shoots with Moving ROF (moved, Pinned Down, or digging in).</summary>
	public bool fires_as_moving() => moved() || pinned || order == "dig_in";

	/// <summary>Units that did not Move, Shoot or Assault are Gone to Ground (Scouts and Hunter-Killers may move).</summary>
	public bool is_gone_to_ground()
	{
		if (shot_this_turn || assaulted_this_turn)
			return false;
		return !moved() || data.has_rule("Scout") || data.has_rule("Hunter-Killer");
	}

	public void begin_turn()
	{
		move_mode = Halted;
		move_distance = 0;
		cross_failed = false;
		order = "";
		order_failed = false;
		shot_this_turn = false;
		assaulted_this_turn = false;
		bombarded_this_turn = false;
		air_arrived = false;
		spotted_this_turn = false;
		fired_weapons.Clear();
		foreach (TeamState t in teams)
		{
			t.fired.Clear();
			t.mounted_this_turn = false;
			t.dismounted_this_turn = false;
			t.move_mode = Halted;
			t.move_distance = 0;
			t.cross_failed = false;
		}
		hits_taken = 0;
	}

	/// <summary>
	/// Movement is recorded per model; the unit as a whole has moved as much as its fastest model.
	/// </summary>
	public void sync_movement()
	{
		int mode = Halted, distance = 0;
		bool failed = false;
		foreach (TeamState t in teams)
		{
			if (!t.is_alive())
				continue;
			mode = Math.Max(mode, t.move_mode);
			distance = Math.Max(distance, t.move_distance);
			failed |= t.cross_failed;
		}
		move_mode = mode;
		move_distance = distance;
		cross_failed = failed;
		if (mode != Halted)
			foxholes = false;                       // Foxholes only protect until the teams Move
	}

	public int slider_limit(int mode) => slider_limit(mode, 200);

	public int slider_limit(int mode, int unlimited)
	{
		int limit = movement_limit(mode);
		return limit < 0 ? unlimited : limit;
	}

	public int slider_max() => slider_max(200);

	public int slider_max(int unlimited) =>
			Enumerable.Range(Tactical, RoadDash).Max(mode => slider_limit(mode, unlimited)) is int top && top > 0 ? top : 0;

	public int mode_for_distance(int dist) => mode_for_distance(dist, Halted);

	/// <summary>
	/// The kind of move a distance needs: the slowest whose limit reaches it. `current` is kept when it also reaches
	/// and is the same sort of move (Tactical or a Dash).
	/// </summary>
	public int mode_for_distance(int dist, int current)
	{
		if (dist <= 0)
			return Halted;
		int needed = -1;
		for (int mode = Tactical; mode <= RoadDash; mode++)
		{
			int limit = movement_limit(mode);
			if (limit < 0 || (limit > 0 && limit >= dist))
			{
				needed = mode;
				break;
			}
		}
		if (needed < 0)                              // beyond every limit: the fastest kind the card has
			for (int mode = RoadDash; mode > Halted; mode--)
				if (movement_limit(mode) != 0)
				{
					needed = mode;
					break;
				}
		if (needed < 0)
			return Halted;
		int limit_current = movement_limit(current);
		bool fits = current > Halted && (limit_current < 0 || limit_current >= dist);
		return fits && current >= needed && current >= TerrainDash == needed >= TerrainDash ? current : needed;
	}

	/// <summary>Counts hits towards Pinned Down (5, or 8 for units of 12+). True if newly pinned.</summary>
	public bool register_hits(int n)
	{
		hits_taken += n;
		if (pinned || !can_be_pinned() || hits_taken < (teams.Count >= 12 ? 8 : 5))
			return false;
		pinned = true;
		return true;
	}

	public string status_text()
	{
		string s = Lang.Fill(Lang.T("%d/%d models"), total_teams() - count_status(Destroyed), total_teams());
		if (mounted_count() > 0)
			s += $", {mounted_count()} carried";
		if (count_status(BailedOut) > 0)
			s += Lang.Fill(Lang.T(", %d bailed out"), count_status(BailedOut));
		if (pinned)
			s += ", PINNED";
		if (foxholes)
			s += Lang.T(", in Foxholes");
		return is_destroyed() ? "DESTROYED" : s;
	}
}
