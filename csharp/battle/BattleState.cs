using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The whole battle: 2 to 4 players grouped into teams (1v1, 2v2, 3v1, 2v1, 1v1v1, 2v1v1, a free-for-all ...),
/// every player's units, which team's turn it is, which step we are in, and the event log.
///
/// A turn belongs to a TEAM: all the players of the team play their Starting, Movement, Shooting, Artillery and
/// Assault steps together, then the next team plays. Every other team is the enemy. A round ends when every team
/// has had its turn.
///
/// Alternating activations (activation_mode, Settings > "Alternating unit activations"; user request 2026-11-21):
/// the players take turns choosing ONE unit (card), which plays its whole Starting, Movement, Shooting, Artillery
/// and Assault steps; then the next player (activation_order, teams interleaved) chooses one of theirs. Transports
/// that came with a unit act with it (activation_group). HQ units act after every other unit of their player. A
/// player whose units have all acted is passed over; a round ends (round_number + 1) when every unit has acted.
///
/// The phase numbers, team names and player colours are also in scripts/battle/battle_defs.gd (BattleDefs), because
/// GDScript cannot read C# constants.
/// </summary>
[GlobalClass]
public partial class BattleState : RefCounted
{
	[Signal] public delegate void log_addedEventHandler(string bbcode);
	/// <summary>Something about a unit changed (refresh status displays).</summary>
	[Signal] public delegate void state_changedEventHandler();
	/// <summary>The step or the active team changed (rebuild the step panel).</summary>
	[Signal] public delegate void phase_changedEventHandler();

	// BattleDefs.Phase
	private const int Starting = 0, Movement = 1, Shooting = 2, Artillery = 3, Assault = 4;
	private const int BailedOut = 1;                                  // UnitDefs.Status
	private const int Halted = 0;                                     // UnitDefs.MoveMode
	private const int RidersOnTop = 3;                                // UnitDefs.RIDERS_ON_TOP

	public static readonly string[] PHASE_NAMES = { "Starting Step", "Movement Step", "Shooting Step", "Artillery Step", "Assault Step" };
	public static readonly string[] PLAYER_COLORS = { "#1f4f9a", "#a82a1a", "#1d7a3a", "#7a3d94" };
	public static readonly string[] TEAM_NAMES = { "Team A", "Team B", "Team C", "Team D" };

	/// <summary>0 = the set-up round (who rides in / on which vehicle), then 1, 2, 3 ...</summary>
	public int round_number { get; set; }
	public int phase { get; set; } = Starting;
	public GArray player_names { get; set; } = new() { "Player 1", "Player 2" };
	/// <summary>[player] -> "#rrggbb": the colour of the player's card in the Armies tab (its nation).</summary>
	public GArray player_colors { get; set; } = new();
	/// <summary>[player] -> team id (index into TEAM_NAMES).</summary>
	public GArray player_team { get; set; } = new() { 0, 1 };
	/// <summary>The team ids that play, in turn order.</summary>
	public GArray turn_order { get; set; } = new() { 0, 1 };
	/// <summary>Index into turn_order of the team whose turn it is.</summary>
	public int turn_index { get; set; }
	/// <summary>[player] -> Array of UnitInstance.</summary>
	public GArray units { get; set; } = new() { new GArray(), new GArray() };
	public GArray log_history { get; set; } = new();

	// alternating activations (see the top of the file); unused when activation_mode is false
	/// <summary>Set before setup() / setup_units().</summary>
	public bool activation_mode { get; set; }
	/// <summary>Players in the order they choose units (teams interleaved).</summary>
	public GArray activation_order { get; set; } = new();
	/// <summary>The player choosing / activating now.</summary>
	public int active_player { get; set; } = -1;
	/// <summary>The unit acting now; null = active_player must choose one.</summary>
	public UnitInstance active_unit { get; set; }
	/// <summary>UnitInstance -> true: has acted this round (transports with their unit).</summary>
	public GDict activated { get; set; } = new();

	/// <summary>Battle statistics: null = not recorded (Test range, tests). main._start_battle sets it after setup().</summary>
	public BattleStats stats { get; set; }
	/// <summary>The battle has ended once (BattleScreen.finish_battle); playing on is allowed.</summary>
	public bool over { get; set; }

	private static string Esc(string s) => s.Replace("[", "[lb]");

	private static System.Collections.Generic.IEnumerable<UnitInstance> Each(GArray list)
	{
		foreach (Variant v in list)
			yield return v.As<UnitInstance>();
	}

	private System.Collections.Generic.IEnumerable<UnitInstance> AllUnits()
	{
		foreach (Variant list in units)
			foreach (UnitInstance u in Each(list.AsGodotArray()))
				yield return u;
	}

	private GArray PlayerUnits(int player) => units[player].AsGodotArray();

	/// <summary>`names[i]` is the name of the player whose army is ArmyManager.armies[i]; `teams[i]` is that player's
	/// team id (0-3). Leave `teams` empty for "everyone against everyone" (with two players: the normal 1v1).</summary>
	public void setup(GArray names) => setup(names, new GArray());

	public void setup(GArray names, GArray teams)
	{
		var lists = new GArray();
		var colors = new GArray();
		ArmyManager manager = ArmyManager.Instance;
		GDict armies = manager.armies;
		for (int p = 0; p < names.Count; p++)
		{
			Army army = armies.TryGetValue(p, out Variant a) ? a.As<Army>() : null;
			colors.Add(army != null && army.nation != ""
					? "#" + CardTile.nation_color_for(army.nation).ToHtml(false) : "");
			lists.Add(manager.spawn_units(p));
		}
		setup_units(names, teams, lists, colors);
	}

	/// <summary>Starts a battle with ready-made units: `lists[p]` = the UnitInstances of player p (the Test range uses
	/// this with its two configurable test units). `colors[p]` = "#rrggbb" or "" for a default colour.</summary>
	public void setup_units(GArray names, GArray teams, GArray lists) => setup_units(names, teams, lists, new GArray());

	public void setup_units(GArray names, GArray teams, GArray lists, GArray colors)
	{
		player_names = names.Duplicate();
		player_team = new GArray();
		for (int i = 0; i < names.Count; i++)
			player_team.Add(i < teams.Count ? teams[i].AsInt32() : i);
		var order = new System.Collections.Generic.List<int>();
		foreach (Variant t in player_team)
			if (!order.Contains(t.AsInt32()))
				order.Add(t.AsInt32());
		order.Sort();
		turn_order = new GArray(order.Select(t => (Variant)t));
		units = new GArray();
		player_colors = new GArray();
		for (int p = 0; p < names.Count; p++)
		{
			string given = p < colors.Count ? colors[p].AsString() : "";
			player_colors.Add(given != "" ? given : PLAYER_COLORS[p % PLAYER_COLORS.Length]);
		}
		for (int p = 0; p < names.Count; p++)
		{
			GArray list = lists[p].AsGodotArray();
			AssignCodes(list, p, names.Count > 2);
			if (names.Count > 2)                          // with several armies on the table, say whose unit it is
				foreach (UnitInstance u in Each(list))
					u.label = $"{names[p].AsString()}: {u.label}";
			foreach (UnitInstance u in Each(list))
				u.begin_turn();
			units.Add(list);
		}
		round_number = 0;
		turn_index = 0;
		phase = Starting;
		activation_order = new GArray();
		int most = 0;
		foreach (Variant t in turn_order)
			most = System.Math.Max(most, team_players(t.AsInt32()).Count);
		for (int i = 0; i < most; i++)                   // first player of every team, then the second ...
			foreach (Variant t in turn_order)
			{
				GArray members = team_players(t.AsInt32());
				if (i < members.Count)
					activation_order.Add(members[i]);
			}
		active_player = activation_order.Count > 0 ? activation_order[0].AsInt32() : -1;
		active_unit = null;
		activated.Clear();
		log_history.Clear();
		var sides = turn_order.Select(t => team_tag(t.AsInt32()));
		log_line(Lang.Fill(Lang.T("[b]Battle:[/b] %s."), string.Join(Lang.T("  vs  "), sides)));
		if (activation_mode)
			log_line(Lang.T("Alternating activations: the players take turns choosing one unit, which plays all its steps. HQ units act last."));
		log_line(Lang.T("[b]Round 0[/b] - set-up: drag the infantry into or onto the vehicles that carry them, then start round 1."));
	}

	// ------------------------------------------------------------------ model codes

	/// <summary>"A", "B" ... "Z", "AA", "AB" ...</summary>
	public static string unit_letters(int n)
	{
		string s = "";
		n += 1;
		while (n > 0)
		{
			n -= 1;
			s = (char)(65 + n % 26) + s;
			n /= 26;
		}
		return s;
	}

	/// <summary>I infantry, T tanks, A artillery, C carriers / transports, H helicopters, P planes.</summary>
	public static string type_letter(UnitInstance u)
	{
		if (u.is_air())
			return u.is_helicopter() ? "H" : "P";
		if (u.transport_of != null || u.data.is_attachment)
			return "C";
		if (u.data.weapons.Count > 0 && ShootingRules.is_bombardment(u.data.weapons[0]))
			return "A";                                    // its main weapon is a bombardment
		if (u.is_armored() && u.data.unit_type.ToLowerInvariant().Contains("artillery"))
			return "A";
		return u.is_armored() ? "T" : "I";
	}

	/// <summary>Every unit gets a code: type letter + unit letter ("IA" = infantry unit A, "TB" = tank unit B), and
	/// every model the code of its unit + its number ("IA3"). With more than two players the player number comes first
	/// ("2IA3").</summary>
	private static void AssignCodes(GArray list, int player, bool withPlayer)
	{
		var seen = new System.Collections.Generic.Dictionary<string, int>();
		foreach (UnitInstance u in Each(list))
		{
			string letter = type_letter(u);
			seen.TryGetValue(letter, out int n);
			string c = letter + unit_letters(n);
			seen[letter] = n + 1;
			if (withPlayer)
				c = $"{player + 1}{c}";
			u.set_code(c);
			u.label = $"{c} {u.label}";
		}
	}

	/// <summary>Re-reads which weapons every model can fire (after "Weapons per model..." was changed during a
	/// battle).</summary>
	public void refresh_model_weapons()
	{
		foreach (UnitInstance u in AllUnits())
			u.apply_model_weapons();
		EmitSignalstate_changed();
	}

	/// <summary>The model with this code (codes are unique), or null.</summary>
	public TeamState find_model(string code)
	{
		foreach (UnitInstance u in AllUnits())
			foreach (TeamState t in u.teams)
				if (t.code == code)
					return t;
		return null;
	}

	// ------------------------------------------------------------------ transports

	/// <summary>Infantry models riding in / on vehicle model `carrier`.</summary>
	public GArray passengers(TeamState carrier, bool on_top)
	{
		var result = new GArray();
		foreach (UnitInstance u in AllUnits())
			foreach (TeamState t in u.teams)
				if (t.carrier == carrier && t.on_top == on_top && t.mounted())
					result.Add(t);
		return result;
	}

	/// <summary>Free places inside (`on_top` false: "Passengers N" of the card) or on top (up to 3, Armoured Tank Teams
	/// only).</summary>
	public int free_places(TeamState carrier, bool on_top)
	{
		if (!carrier.is_vehicle || !carrier.is_alive())
			return 0;
		int room = carrier.capacity;
		if (on_top)
			room = carrier.rides_on_top_ok && !carrier.is_aircraft ? RidersOnTop : 0;
		return System.Math.Max(room - passengers(carrier, on_top).Count, 0);
	}

	/// <summary>Why model `t` cannot get into / onto `carrier` right now ("" = it can). carrier null = why it cannot
	/// get out. Rules p.36: an Infantry Team dismounts before its Transport moves, and cannot Mount and Dismount in the
	/// same turn.</summary>
	public string mount_problem(TeamState t, TeamState carrier) => mount_problem(t, carrier, false);

	public string mount_problem(TeamState t, TeamState carrier, bool on_top)
	{
		if (carrier == null)
		{
			if (!t.mounted() || in_setup())
				return "";
			if (t.mounted_this_turn)
				return Lang.Fill(Lang.T("%s mounted this turn: a Team cannot Mount and Dismount in the same turn."), t.code);
			if (t.carrier.move_mode != Halted)
				return Lang.Fill(Lang.T("%s cannot Dismount: its Transport %s has already moved (Dismount before the Transport moves)."), t.code, t.carrier.code);
			return "";
		}
		if (t.is_vehicle || t == carrier)
			return Lang.Fill(Lang.T("%s cannot be carried."), t.code);
		if (t.carrier == carrier && t.on_top == on_top && t.mounted())
			return "";
		if (!in_setup() && t.dismounted_this_turn)
			return Lang.Fill(Lang.T("%s dismounted this turn: a Team cannot Mount and Dismount in the same turn."), t.code);
		if (t.mounted() && !in_setup())
		{
			string problem = mount_problem(t, null);
			if (problem != "")
				return problem;
		}
		if (on_top && !carrier.rides_on_top_ok)
			return Lang.Fill(Lang.T("Infantry can only ride on top of an Armoured Tank Team (%s is not one)."), carrier.code);
		if (free_places(carrier, on_top) <= 0)
			return Lang.Fill(on_top ? Lang.T("No room on top of %s.") : Lang.T("No room inside %s."), carrier.code);
		return "";
	}

	/// <summary>Puts infantry model `t` inside or on top of `carrier` (null = back on foot). Returns false when it is
	/// not allowed (see mount_problem).</summary>
	public bool mount(TeamState t, TeamState carrier) => mount(t, carrier, false);

	public bool mount(TeamState t, TeamState carrier, bool on_top)
	{
		string problem = mount_problem(t, carrier, on_top);
		if (problem != "")
		{
			log_line($"[color=#b35a00](!) {Esc(problem)}[/color]");
			return false;
		}
		if (carrier == null)
		{
			if (t.carrier != null)
			{
				log_line(Lang.Fill(Lang.T("%s dismounts from %s."), Esc(t.team_name), Esc(t.carrier.code)));
				if (!in_setup())
					t.dismounted_this_turn = true;
			}
			t.dismount();
			EmitSignalstate_changed();
			return true;
		}
		if (t.carrier == carrier && t.on_top == on_top && t.mounted())
			return true;
		t.carrier = carrier;
		t.on_top = on_top;
		t.in_building = false;
		if (!in_setup())
			t.mounted_this_turn = true;
		log_line($"{Esc(t.team_name)} mounts: {(on_top ? "rides on top of" : "is carried inside")} {Esc(carrier.team_name)}"
				+ $"{(on_top ? "" : Lang.Fill(Lang.T(" (special rule Passengers %d)"), carrier.capacity))}.");
		EmitSignalstate_changed();
		return true;
	}

	/// <summary>Infantry model `t` goes into a building (or comes out of it). Getting out of a vehicle to do so counts
	/// as dismounting.</summary>
	public bool set_in_building(TeamState t, bool inside)
	{
		if (t.is_vehicle)
			return false;
		if (inside && t.mounted() && !mount(t, null))
			return false;
		if (t.in_building != inside)
		{
			t.in_building = inside;
			log_line($"{Esc(t.team_name)} {(inside ? "occupies" : "leaves")} a building.");
			EmitSignalstate_changed();
		}
		return true;
	}

	// ------------------------------------------------------------------ teams

	public int player_count() => player_names.Count;

	public int active_team() =>
			activation_mode && active_player >= 0 ? team_of(active_player) : turn_order[turn_index].AsInt32();

	public int next_team() => turn_order[(turn_index + 1) % turn_order.Count].AsInt32();

	public int team_of(int player) => player_team[player].AsInt32();

	public GArray team_players(int team)
	{
		var result = new GArray();
		for (int p = 0; p < player_team.Count; p++)
			if (player_team[p].AsInt32() == team)
				result.Add(p);
		return result;
	}

	/// <summary>The players whose turn it is (alternating activations: the one choosing / activating).</summary>
	public GArray active_players() =>
			activation_mode && active_player >= 0 ? new GArray { active_player } : team_players(active_team());

	public bool is_active(int player) => team_of(player) == active_team();

	public bool are_enemies(int a, int b) => team_of(a) != team_of(b);

	/// <summary>"Team A (Anna + Ben)"; a team of one is just the player's name.</summary>
	public string team_label(int team)
	{
		string[] names = team_players(team).Select(p => player_names[p.AsInt32()].AsString()).ToArray();
		return names.Length == 1 ? names[0] : $"{TEAM_NAMES[team]} ({string.Join(" + ", names)})";
	}

	public string team_tag(int team)
	{
		string[] parts = team_players(team).Select(p => player_tag(p.AsInt32())).ToArray();
		return parts.Length == 1 ? parts[0] : $"[b]{TEAM_NAMES[team]}[/b] ({string.Join(" + ", parts)})";
	}

	/// <summary>Name of the side whose turn it is (alternating activations: the player).</summary>
	public string active_name() =>
			activation_mode && active_player >= 0 ? player_names[active_player].AsString() : team_label(active_team());

	// ------------------------------------------------------------------ units

	public GArray living(int player)
	{
		var result = new GArray();
		foreach (UnitInstance u in Each(PlayerUnits(player)))
			if (!u.is_destroyed())
				result.Add(u);
		return result;
	}

	/// <summary>Living units of the team whose turn it is (all its players). Alternating activations: only the unit
	/// acting now and its transports (none while a unit is being chosen), so every step panel works on that unit
	/// alone.</summary>
	public GArray friendly_living()
	{
		var result = new GArray();
		if (activation_mode && !in_setup())
		{
			if (active_unit != null)
				foreach (UnitInstance g in Each(activation_group(active_unit)))
					if (!g.is_destroyed())
						result.Add(g);
			return result;
		}
		foreach (Variant p in active_players())
			result.AddRange(living(p.AsInt32()));
		return result;
	}

	/// <summary>Living units of every other team.</summary>
	public GArray enemy_living()
	{
		var result = new GArray();
		for (int p = 0; p < player_count(); p++)
			if (!is_active(p))
				result.AddRange(living(p));
		return result;
	}

	/// <summary>"#rrggbb" of a player: the colour of the player's card in the Armies tab.</summary>
	public string color_hex(int p) =>
			p >= 0 && p < player_colors.Count ? player_colors[p].AsString() : PLAYER_COLORS[((p % 4) + 4) % 4];

	public Color player_color(int p) => Color.FromHtml(color_hex(p));

	public string player_tag(int p) => $"[color={color_hex(p)}][b]{Esc(player_names[p].AsString())}[/b][/color]";

	/// <summary>Coloured unit name for log lines.</summary>
	public string tag(UnitInstance u) => $"[color={color_hex(u.owner_id)}]{Esc(u.label)}[/color]";

	/// <summary>The unit a model belongs to.</summary>
	public UnitInstance unit_of(TeamState model) => AllUnits().FirstOrDefault(u => u.teams.Contains(model));

	/// <summary>True during round 0 (the transport set-up before the first turn).</summary>
	public bool in_setup() => round_number == 0;

	public string phase_name() => Lang.T(PHASE_NAMES[phase]);

	public void log_line(string bbcode)
	{
		log_history.Add(bbcode);
		EmitSignallog_added(bbcode);
	}

	public void touch() => EmitSignalstate_changed();

	// ------------------------------------------------------------------ steps nobody can use

	/// <summary>Why step `p` has nothing to do for the team playing ("" = it has). Only what the army has is checked (a
	/// weapon of the right kind, a model that is OK and not carried), not what it did this turn: a unit that moved
	/// still sees the Artillery step and is told there why it cannot bombard. The Movement step is never
	/// skipped.</summary>
	public string skip_reason(int p)
	{
		if (in_setup() || (activation_mode && active_unit == null))
			return "";
		UnitInstance[] own = Each(friendly_living()).ToArray();
		switch (p)
		{
			case Starting:
				foreach (UnitInstance u in own)
					if (u.pinned || u.is_strike_aircraft() || u.count_status(BailedOut) > 0)
						return "";
				return Lang.T("nothing to remount, rally or roll for");
			case Shooting:
			case Artillery:
				if (enemy_living().Count == 0)
					return Lang.T("no enemy left");
				bool bombard = p == Artillery;
				foreach (UnitInstance u in own)
					foreach (TeamState m in u.teams)
					{
						if (!m.is_active() || m.mounted())
							continue;
						foreach (Variant wi in m.weapons)
						{
							int w = wi.AsInt32();
							if (w < u.data.weapons.Count && ShootingRules.is_bombardment(u.data.weapons[w]) == bombard)
								return "";
						}
					}
				return bombard ? Lang.T("no unit with an Artillery or Salvo weapon") : Lang.T("no unit with a weapon that can shoot");
			case Assault:
				if (enemy_living().Count == 0)
					return Lang.T("no enemy left");
				foreach (UnitInstance u in own)
				{
					if (u.is_air() || u.is_unarmoured())
						continue;
					foreach (TeamState m in u.teams)
						if (m.is_active() && !m.mounted())
							return "";
				}
				return Lang.T("no unit that can assault");
		}
		return "";
	}

	/// <summary>Where "next step" lands: the next step of this turn that is not skipped, or -1 = the turn ends.</summary>
	public int next_stop()
	{
		if (in_setup())
			return Starting;
		for (int p = phase + 1; p <= Assault; p++)
			if (skip_reason(p) == "")
				return p;
		return -1;
	}

	/// <summary>next_phase(), then past every step skip_reason() finds nothing to do in (each one logged). Used by the
	/// battle screen's button; the engine's next_phase() itself never skips (tests and the Test range step through
	/// it).</summary>
	public void advance()
	{
		next_phase();
		skip_empty_steps();
	}

	/// <summary>Moves past every step skip_reason() finds nothing to do in, from the current one on (each one logged).
	/// Stops when an alternating activation ends (the next player has to choose a unit).</summary>
	public void skip_empty_steps()
	{
		for (int guard = 0; guard < 20; guard++)
		{
			if (activation_mode && active_unit == null)
				return;
			string why = skip_reason(phase);
			if (why == "")
				return;
			log_line(Lang.Fill(Lang.T("[color=#6b6b6b]-- %s skipped: %s --[/color]"), phase_name(), why));
			next_phase();
		}
	}

	// ------------------------------------------------------------------ alternating activations

	/// <summary>The units that act together in one activation: the unit and the transports that came with it.</summary>
	public GArray activation_group(UnitInstance u)
	{
		var result = new GArray { u };
		foreach (UnitInstance t in AllUnits())
			if (t.transport_of == u)
				result.Add(t);
		return result;
	}

	/// <summary>A unit chosen on its own: not a transport whose unit is still in the battle (that one acts with its
	/// unit).</summary>
	private static bool ChosenAlone(UnitInstance u) => u.transport_of == null || u.transport_of.is_destroyed();

	/// <summary>Living units of `player` that still have to act this round.</summary>
	public GArray waiting_units(int player) => Acted(player, false);

	/// <summary>Living units of `player` that have acted this round.</summary>
	public GArray done_units(int player) => Acted(player, true);

	private GArray Acted(int player, bool acted)
	{
		var result = new GArray();
		if (player < 0 || player >= units.Count)
			return result;
		foreach (UnitInstance u in Each(living(player)))
			if (ChosenAlone(u) && activated.ContainsKey(u) == acted)
				result.Add(u);
		return result;
	}

	/// <summary>Why unit `u` cannot be chosen to act now ("" = it can).</summary>
	public string activation_problem(UnitInstance u)
	{
		if (!activation_mode || in_setup())
			return Lang.T("Units are chosen one by one only with alternating activations, from round 1.");
		if (u.owner_id != active_player)
			return Lang.Fill(Lang.T("It is %s's turn to choose a unit."), player_names[active_player].AsString());
		if (active_unit != null)
			return Lang.Fill(Lang.T("%s is acting now: finish its activation first."), active_unit.label);
		if (u.is_destroyed())
			return Lang.Fill(Lang.T("%s is destroyed."), u.label);
		if (!ChosenAlone(u))
			return Lang.Fill(Lang.T("%s acts with %s."), u.label, u.transport_of.label);
		if (activated.ContainsKey(u))
			return Lang.Fill(Lang.T("%s has already acted this round."), u.label);
		if (u.data.is_hq())
			foreach (UnitInstance o in Each(waiting_units(u.owner_id)))
				if (!o.data.is_hq())
					return Lang.Fill(Lang.T("HQ units act last: %s has not acted yet."), o.label);
		return "";
	}

	/// <summary>Unit `u` of the player choosing starts its activation at its Starting Step (false + logged when not
	/// allowed). The battle screen calls skip_empty_steps() afterwards.</summary>
	public bool activate(UnitInstance u)
	{
		string problem = activation_problem(u);
		if (problem != "")
		{
			log_line($"[color=#b35a00](!) {Esc(problem)}[/color]");
			return false;
		}
		active_unit = u;
		phase = Starting;
		foreach (UnitInstance g in Each(activation_group(u)))
		{
			activated[g] = true;
			g.begin_turn();
		}
		log_line("");
		log_line(Lang.Fill(Lang.T("[b]Round %d[/b] - %s activates %s"), round_number, player_tag(active_player), tag(u)));
		EmitSignalphase_changed();
		EmitSignalstate_changed();
		return true;
	}

	/// <summary>The first player in activation_order from index `start` on (wrapping) who still has a unit to act;
	/// -1 = none.</summary>
	private int FirstWaiting(int start)
	{
		int n = activation_order.Count;
		for (int k = 0; k < n; k++)
		{
			int p = activation_order[(start + k) % n].AsInt32();
			if (waiting_units(p).Count > 0)
				return p;
		}
		return -1;
	}

	/// <summary>Who chooses after the activation now running; -1 = every unit has acted (the round ends).</summary>
	public int next_activation_player() => FirstWaiting(activation_order.IndexOf(active_player) + 1);

	private void StartRound()
	{
		activated.Clear();
		active_unit = null;
		phase = Starting;
		int first = FirstWaiting(0);
		active_player = first >= 0 ? first : (activation_order.Count > 0 ? activation_order[0].AsInt32() : -1);
		log_line("");
		log_line(Lang.Fill(Lang.T("[b]Round %d[/b] - every unit acts once; %s chooses first"), round_number, player_tag(active_player)));
		EmitSignalphase_changed();
		EmitSignalstate_changed();
	}

	private void EndActivation()
	{
		active_unit = null;
		phase = Starting;
		int nxt = next_activation_player();
		if (nxt < 0)
		{
			log_line(Lang.Fill(Lang.T("[color=#6b6b6b]-- every unit has acted: round %d is over --[/color]"), round_number));
			round_number += 1;
			StartRound();
			return;
		}
		active_player = nxt;
		log_line(Lang.Fill(Lang.T("%s chooses a unit to act."), player_tag(active_player)));
		EmitSignalphase_changed();
		EmitSignalstate_changed();
	}

	/// <summary>next_phase() with alternating activations. With no unit chosen it activates the first unit that may act
	/// (the tests use this; the battle screen makes the player choose).</summary>
	private void NextPhaseActivation()
	{
		if (in_setup())
		{
			round_number = 1;
			StartRound();
			return;
		}
		if (active_unit == null)
		{
			foreach (UnitInstance u in Each(waiting_units(active_player)))
				if (activation_problem(u) == "")
				{
					activate(u);
					return;
				}
			round_number += 1;                              // nobody has a unit left
			StartRound();
			return;
		}
		if (phase < Assault)
			StepForward();
		else
			EndActivation();
	}

	// ------------------------------------------------------------------ turn sequence

	private void StepForward()
	{
		phase += 1;
		if (phase == Shooting)                           // hits only Pin Down when they are scored in one Shooting Step
			foreach (UnitInstance u in AllUnits())
				u.hits_taken = 0;
		log_line($"[color=#6b6b6b]-- {Esc(active_name())}: {phase_name()} --[/color]");
		EmitSignalphase_changed();
		EmitSignalstate_changed();
	}

	public void next_phase()
	{
		if (activation_mode)
		{
			NextPhaseActivation();
			return;
		}
		if (in_setup())                                  // round 0 is over: the first team starts round 1
		{
			round_number = 1;
			turn_index = 0;
			phase = Starting;
			BeginTurns();
			log_line("");
			log_line(Lang.Fill(Lang.T("[b]Round 1[/b] - %s's turn"), team_tag(active_team())));
			EmitSignalphase_changed();
			EmitSignalstate_changed();
			return;
		}
		if (phase < Assault)
			StepForward();
		else
			EndTurn();
	}

	private void BeginTurns()
	{
		foreach (Variant p in active_players())
			foreach (UnitInstance u in Each(PlayerUnits(p.AsInt32())))
				u.begin_turn();
	}

	private void EndTurn()
	{
		turn_index = (turn_index + 1) % turn_order.Count;
		if (turn_index == 0)
			round_number += 1;
		phase = Starting;
		BeginTurns();
		log_line("");
		log_line(Lang.Fill(Lang.T("[b]Round %d[/b] - %s's turn"), round_number, team_tag(active_team())));
		EmitSignalphase_changed();
		EmitSignalstate_changed();
	}

	// ------------------------------------------------------------------ points

	private static int UnitPoints(UnitInstance u, bool dynamic) => (u.option?.cost(dynamic) ?? 0) + u.upgrade_points;

	private static bool DynamicPoints() => ArmyManager.Instance.use_dynamic_points;

	public int points_total(int player)
	{
		bool dynamic = DynamicPoints();
		return Each(PlayerUnits(player)).Sum(u => UnitPoints(u, dynamic));
	}

	/// <summary>Points value of the units a player has lost so far (whole units only).</summary>
	public int points_lost(int player)
	{
		bool dynamic = DynamicPoints();
		return Each(PlayerUnits(player)).Where(u => u.is_destroyed()).Sum(u => UnitPoints(u, dynamic));
	}

	public int team_points_total(int team) => team_players(team).Sum(p => points_total(p.AsInt32()));

	public int team_points_lost(int team) => team_players(team).Sum(p => points_lost(p.AsInt32()));
}
