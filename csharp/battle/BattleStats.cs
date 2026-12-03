using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Statistics of one battle (user request 2026-11-22): what every unit rolled, hit, destroyed and bailed out, which
/// units were lost and when, and at the end the result, the awards (Best unit ...) and every side's losses.
///
/// Recording: main._start_battle gives the BattleState a BattleStats (state.stats; null = not recorded, like the Test
/// range) and calls begin(). Combat calls record_roll() after every to-hit roll and wraps every hit resolution
/// (_resolve_allocation) in snapshot() / credit(): every model whose state changed (passengers too) is credited to the
/// shooting unit. Losses themselves are read from the models at the end, so admin kills count as losses but give no
/// one credit.
///
/// finish() turns everything into a plain Dictionary (the "record"), which is saved as one JSON file per battle in
/// folder() and read back by list(). report_bbcode(record) is the end-of-battle page (also shown for past battles),
/// global_bbcode(records) the statistics of every saved battle.
/// </summary>
[GlobalClass]
public partial class BattleStats : RefCounted
{
	public const string FORMAT = "TY helper battle";
	public const int VERSION = 1;
	/// <summary>A bailed-out enemy model counts a quarter of its points towards Best unit.</summary>
	public const double BAIL_WEIGHT = 0.25;
	/// <summary>Sharpest shooting needs at least this many to-hit dice.</summary>
	public const int MIN_DICE_ACCURACY = 6;
	public const string WIN_COLOR = "#1a6b2a";
	public const string LOSS_COLOR = "#a82a1a";
	private const int Ok = 0, BailedOut = 1, Destroyed = 2;   // UnitDefs.Status

	/// <summary>Folder of the saved battles ("" = the normal one; the smoke test points it elsewhere with
	/// set_dir_override: GDScript cannot set a C# static field).</summary>
	private static string _dirOverride = "";

	public static void set_dir_override(string path) => _dirOverride = path;

	/// <summary>"20261122_153012": also the file name.</summary>
	public string id { get; set; } = "";
	/// <summary>"2026-11-22 15:30".</summary>
	public string started { get; set; } = "";
	private double _startedUnix;
	private readonly Dictionary<UnitInstance, GDict> _units = new();   // see Rec
	private readonly GArray _events = new();                           // [{"round", "text"}]: units destroyed, in order

	private static string Esc(string s) => s.Replace("[", "[lb]");

	private static Variant Get(GDict d, string key, Variant fallback) => d.TryGetValue(key, out Variant v) ? v : fallback;

	private static int I(GDict d, string key) => d[key].AsInt32();

	private static double F(GDict d, string key) => d[key].AsDouble();

	private static string S(GDict d, string key) => d[key].AsString();

	private static IEnumerable<UnitInstance> Each(GArray list)
	{
		foreach (Variant v in list)
			yield return v.As<UnitInstance>();
	}

	private static IEnumerable<UnitInstance> AllUnits(BattleState state) =>
			state.units.SelectMany(list => Each(list.AsGodotArray()));

	private static IEnumerable<GDict> Dicts(Variant list) =>
			list.VariantType == Variant.Type.Array ? list.AsGodotArray().Select(v => v.AsGodotDictionary()) : Enumerable.Empty<GDict>();

	private static string Date(GDict now, bool seconds) => seconds
			? $"{now["year"].AsInt32():D4}{now["month"].AsInt32():D2}{now["day"].AsInt32():D2}_{now["hour"].AsInt32():D2}{now["minute"].AsInt32():D2}{now["second"].AsInt32():D2}"
			: $"{now["year"].AsInt32():D4}-{now["month"].AsInt32():D2}-{now["day"].AsInt32():D2} {now["hour"].AsInt32():D2}:{now["minute"].AsInt32():D2}";

	// ------------------------------------------------------------------ recording

	/// <summary>Starts recording `state` (after state.setup: units have their codes and labels).</summary>
	public void begin(BattleState state)
	{
		GDict now = Time.GetDatetimeDictFromSystem();
		id = Date(now, true);
		started = Date(now, false);
		_startedUnix = Time.GetUnixTimeFromSystem();
		_units.Clear();
		_events.Clear();
		foreach (UnitInstance u in AllUnits(state))
			Rec(u);
	}

	/// <summary>The record of unit `u` (made on first use): what it rolled, hit, destroyed ...</summary>
	public GDict unit_record(UnitInstance u) => Rec(u);

	private GDict Rec(UnitInstance u)
	{
		if (!_units.TryGetValue(u, out GDict r))
		{
			r = new GDict
			{
				{ "player", u.owner_id }, { "code", u.code }, { "label", u.label }, { "card_id", u.data.id.ToString() },
				{ "card", u.data.display_name }, { "nation", u.data.nation }, { "points", unit_points(u) }, { "models", u.teams.Count },
				{ "dice", 0 }, { "hits", 0 }, { "kills", 0 }, { "bails", 0 }, { "units_destroyed", 0 }, { "points_destroyed", 0.0 },
				{ "points_bailed", 0.0 }, { "hits_taken", 0 }, { "weapons", new GDict() }, { "destroyed_round", -1 }, { "destroyed_by", "" },
			};
			_units[u] = r;
		}
		return r;
	}

	private static bool DynamicPoints() => ArmyManager.Instance.use_dynamic_points;

	/// <summary>Points of a unit in the battle (size + upgrades).</summary>
	public static int unit_points(UnitInstance u) => (u.option?.cost(DynamicPoints()) ?? 0) + u.upgrade_points;

	/// <summary>What one model of `u` is worth: its share of the unit's points (1 when the unit has no points, like
	/// test units).</summary>
	public static double model_value(UnitInstance u)
	{
		int pts = unit_points(u);
		if (pts <= 0 || u.teams.Count == 0)
			return 1.0;
		return (double)pts / u.teams.Count;
	}

	/// <summary>`shooter` rolled `dice` to-hit dice and scored `hits` (shooting, Defensive Fire, Bombardment,
	/// Assault).</summary>
	public void record_roll(UnitInstance shooter, int dice, int hits)
	{
		if (shooter == null)
			return;
		GDict r = Rec(shooter);
		r["dice"] = I(r, "dice") + dice;
		r["hits"] = I(r, "hits") + hits;
	}

	/// <summary>The state of every model and unit before a hit resolution (see credit).</summary>
	public static GDict snapshot(BattleState state)
	{
		var models = new GDict();
		var gone = new GDict();
		foreach (UnitInstance u in AllUnits(state))
		{
			gone[u] = u.is_destroyed();
			foreach (TeamState m in u.teams)
				models[m] = m.status;
		}
		return new GDict { { "models", models }, { "units", gone } };
	}

	/// <summary>After a hit resolution by `shooter` with `weapon_name` on `target` (`hits` hits): every model destroyed
	/// or bailed out since `before` (passengers and riders too) and every unit wiped out is credited to the
	/// shooter.</summary>
	public void credit(BattleState state, UnitInstance shooter, string weapon_name, UnitInstance target, int hits, GDict before)
	{
		if (target != null)
		{
			GDict tr = Rec(target);
			tr["hits_taken"] = I(tr, "hits_taken") + hits;
		}
		if (shooter == null)
			return;
		GDict s = Rec(shooter);
		GDict models = Get(before, "models", new GDict()).AsGodotDictionary();
		GDict gone = Get(before, "units", new GDict()).AsGodotDictionary();
		foreach (UnitInstance u in AllUnits(state))
		{
			if (u.owner_id == shooter.owner_id)
				continue;
			foreach (TeamState m in u.teams)
			{
				int was = models.TryGetValue(m, out Variant w0) ? w0.AsInt32() : m.status;
				if (was == m.status)
					continue;
				if (m.status == Destroyed)
				{
					s["kills"] = I(s, "kills") + 1;
					s["points_destroyed"] = F(s, "points_destroyed") + model_value(u);
					GDict w = s["weapons"].AsGodotDictionary();
					w[weapon_name] = (w.TryGetValue(weapon_name, out Variant k) ? k.AsInt32() : 0) + 1;
				}
				else if (m.status == BailedOut && was == Ok)
				{
					s["bails"] = I(s, "bails") + 1;
					s["points_bailed"] = F(s, "points_bailed") + model_value(u);
				}
			}
			if (u.is_destroyed() && !(gone.TryGetValue(u, out Variant g) && g.AsBool()))
			{
				s["units_destroyed"] = I(s, "units_destroyed") + 1;
				GDict r = Rec(u);
				r["destroyed_round"] = state.round_number;
				r["destroyed_by"] = shooter.label;
				_events.Add(new GDict
				{
					{ "round", state.round_number }, { "player", u.owner_id }, { "by_player", shooter.owner_id },
					{ "text", Lang.Fill(Lang.T("%s destroyed by %s"), u.label, shooter.label) },
				});
			}
		}
	}

	// ------------------------------------------------------------------ the end

	/// <summary>Who won when the battle is decided on points: the side that lost the smallest share of its points
	/// (-1 = a draw).</summary>
	public static int points_winner(BattleState state)
	{
		int best = -1;
		double bestShare = 2.0;
		bool tie = false;
		foreach (Variant tv in state.turn_order)
		{
			int t = tv.AsInt32();
			int total = state.team_points_total(t);
			double share = total > 0 ? (double)state.team_points_lost(t) / total : ModelShare(state, t);
			if (Math.Abs(share - bestShare) < 0.0001)
				tie = true;
			else if (share < bestShare)
			{
				bestShare = share;
				best = t;
				tie = false;
			}
		}
		return tie ? -1 : best;
	}

	/// <summary>Share of the team's models destroyed (for armies without points).</summary>
	private static double ModelShare(BattleState state, int team)
	{
		int all = 0, lost = 0;
		foreach (Variant p in state.team_players(team))
			foreach (UnitInstance u in Each(state.units[p.AsInt32()].AsGodotArray()))
			{
				all += u.teams.Count;
				lost += u.count_status(Destroyed);
			}
		return all > 0 ? (double)lost / all : 0.0;
	}

	/// <summary>The teams that still have a unit left.</summary>
	public static GArray teams_alive(BattleState state)
	{
		var result = new GArray();
		foreach (Variant t in state.turn_order)
			if (state.team_players(t.AsInt32()).Any(p => state.living(p.AsInt32()).Count > 0))
				result.Add(t.AsInt32());
		return result;
	}

	/// <summary>The whole battle as a Dictionary for the file. `winner` = team id or -1 (draw); `how` = "last" (the only
	/// side left), "chosen" (the players said who won), "points" (smallest share of points lost) or "draw".</summary>
	public GDict finish(BattleState state, int winner, string how)
	{
		GDict now = Time.GetDatetimeDictFromSystem();
		var players = new GArray();
		for (int p = 0; p < state.player_count(); p++)
		{
			var pr = new GDict
			{
				{ "name", state.player_names[p].AsString() }, { "team", state.team_of(p) }, { "color", state.color_hex(p) },
				{ "nation", NationOf(state, p) }, { "points", state.points_total(p) }, { "points_lost", state.points_lost(p) },
				{ "models", 0 }, { "models_lost", 0 }, { "units", 0 }, { "units_lost", 0 }, { "dice", 0 }, { "hits", 0 }, { "kills", 0 }, { "bails", 0 },
				{ "units_destroyed", 0 }, { "points_destroyed", 0.0 },
			};
			foreach (UnitInstance u in Each(state.units[p].AsGodotArray()))
			{
				GDict r = Rec(u);
				pr["models"] = I(pr, "models") + u.teams.Count;
				pr["models_lost"] = I(pr, "models_lost") + u.count_status(Destroyed);
				pr["units"] = I(pr, "units") + 1;
				if (u.is_destroyed())
					pr["units_lost"] = I(pr, "units_lost") + 1;
				foreach (string k in new[] { "dice", "hits", "kills", "bails", "units_destroyed" })
					pr[k] = I(pr, k) + I(r, k);
				pr["points_destroyed"] = F(pr, "points_destroyed") + F(r, "points_destroyed");
			}
			players.Add(pr);
		}
		var unitsOut = new GArray();
		foreach (UnitInstance u in AllUnits(state))
		{
			GDict r = Rec(u).Duplicate(true);
			r["models_lost"] = u.count_status(Destroyed);
			r["destroyed"] = u.is_destroyed();
			unitsOut.Add(r);
		}
		var teams = new GArray();
		foreach (Variant t in state.turn_order)
			teams.Add(new GDict { { "team", t.AsInt32() }, { "label", state.team_label(t.AsInt32()) }, { "players", state.team_players(t.AsInt32()) } });
		string text = winner >= 0 ? Lang.Fill(Lang.T("%s wins"), state.team_label(winner)) : Lang.T("Draw");
		return new GDict
		{
			{ "format", FORMAT }, { "version", VERSION }, { "id", id }, { "started", started }, { "ended", Date(now, false) },
			{ "minutes", (int)((Time.GetUnixTimeFromSystem() - _startedUnix) / 60.0) },
			{ "rounds", state.round_number }, { "activations", state.activation_mode },
			{ "result", new GDict { { "winner", winner }, { "how", how }, { "text", text } } },
			{ "teams", teams }, { "players", players }, { "units", unitsOut }, { "events", _events.Duplicate(true) },
		};
	}

	private static string NationOf(BattleState state, int p) =>
			Each(state.units[p].AsGodotArray()).FirstOrDefault(u => u.data != null && u.data.nation != "")?.data.nation ?? "";

	// ------------------------------------------------------------------ awards

	/// <summary>Best-unit score of a unit record: points of enemy models destroyed + a quarter of the points of those
	/// bailed out.</summary>
	public static double score(GDict r) =>
			Get(r, "points_destroyed", 0.0).AsDouble() + BAIL_WEIGHT * Get(r, "points_bailed", 0.0).AsDouble();

	/// <summary>[{"kind", "title", "label", "card", "player", "player_name", "value"}]: Best unit, Deadliest, Unit
	/// hunter, Sharpest shooting, Toughest, Weapon of the battle. Awards nobody earned are left out.</summary>
	public static GArray awards(GDict record)
	{
		GDict[] units = Dicts(Get(record, "units", new GArray())).ToArray();
		var result = new GArray();
		GDict best = Top(units, r => score(r) * 1000.0 + F(r, "kills"));
		if (best != null && score(best) > 0.0)
			result.Add(Award(record, "best", Lang.T("Best unit"), best, Lang.Fill(Lang.T("%d destroyed, %d bailed out, %s points of enemy models"),
					I(best, "kills"), I(best, "bails"), Num(F(best, "points_destroyed")))));
		GDict deadly = Top(units, r => F(r, "kills"));
		if (deadly != null && I(deadly, "kills") > 0)
			result.Add(Award(record, "deadly", Lang.T("Deadliest unit"), deadly, Lang.Fill(Lang.T("%d enemy models destroyed"), I(deadly, "kills"))));
		GDict hunter = Top(units, r => F(r, "units_destroyed"));
		if (hunter != null && I(hunter, "units_destroyed") > 0)
			result.Add(Award(record, "hunter", Lang.T("Unit hunter"), hunter, Lang.Fill(Lang.T("finished off %d enemy units"), I(hunter, "units_destroyed"))));
		GDict sharp = Top(units, r => I(r, "dice") >= MIN_DICE_ACCURACY ? F(r, "hits") / F(r, "dice") : -1.0);
		if (sharp != null && I(sharp, "dice") >= MIN_DICE_ACCURACY && I(sharp, "hits") > 0)
			result.Add(Award(record, "sharp", Lang.T("Sharpest shooting"), sharp, Lang.Fill(Lang.T("%d hits from %d dice (%d%%)"),
					I(sharp, "hits"), I(sharp, "dice"), GdMath.Round(100.0 * F(sharp, "hits") / F(sharp, "dice")))));
		GDict tough = Top(units, r => !Get(r, "destroyed", false).AsBool() ? F(r, "hits_taken") : -1.0);
		if (tough != null && I(tough, "hits_taken") > 0 && !Get(tough, "destroyed", false).AsBool())
			result.Add(Award(record, "tough", Lang.T("Toughest unit"), tough, Lang.Fill(Lang.T("took %d hits and is still fighting"), I(tough, "hits_taken"))));
		string weapon = "";
		int weaponKills = 0;
		GDict weaponUnit = new();
		foreach (GDict r in units)
		{
			GDict w = Get(r, "weapons", new GDict()).AsGodotDictionary();
			foreach (Variant name in w.Keys)
				if (w[name].AsInt32() > weaponKills)
				{
					weaponKills = w[name].AsInt32();
					weapon = name.AsString();
					weaponUnit = r;
				}
		}
		if (weaponKills > 0)
			result.Add(Award(record, "weapon", Lang.T("Weapon of the battle"), weaponUnit, Lang.Fill(Lang.T("%s: %d models destroyed"), weapon, weaponKills)));
		return result;
	}

	/// <summary>The record with the highest key (the first of equal ones); null for no records.</summary>
	private static GDict Top(GDict[] units, Func<GDict, double> key)
	{
		GDict best = null;
		double bestValue = double.NegativeInfinity;
		foreach (GDict r in units)
		{
			double v = key(r);
			if (v > bestValue)
			{
				bestValue = v;
				best = r;
			}
		}
		return best;
	}

	private static GDict Award(GDict record, string kind, string title, GDict r, string value)
	{
		GArray players = Get(record, "players", new GArray()).AsGodotArray();
		int p = Get(r, "player", 0).AsInt32();
		return new GDict
		{
			{ "kind", kind }, { "title", title }, { "label", Get(r, "label", "").AsString() }, { "card", Get(r, "card", "").AsString() },
			{ "player", p }, { "player_name", p < players.Count ? players[p].AsGodotDictionary()["name"].AsString() : "" }, { "value", value },
		};
	}

	private static string Num(double v) =>
			Math.Abs(v - Math.Round(v, MidpointRounding.AwayFromZero)) < 0.05 ? GdMath.Round(v).ToString() : GdMath.Fixed(v, 1);

	private static string Pct(int hits, int dice) => dice > 0 ? $"{GdMath.Round(100.0 * hits / dice)}%" : "-";

	// ------------------------------------------------------------------ reports (BBCode)

	private static string PlayerTag(GDict record, int p)
	{
		GArray players = Get(record, "players", new GArray()).AsGodotArray();
		if (p < 0 || p >= players.Count)
			return "?";
		GDict pr = players[p].AsGodotDictionary();
		return $"[color={pr["color"].AsString()}][b]{Esc(pr["name"].AsString())}[/b][/color]";
	}

	private static string Cell(string text, bool bold = false) => $"[cell padding=8,2,8,2]{(bold ? $"[b]{text}[/b]" : text)}[/cell]";

	private static string ColorOf(GDict record, int p)
	{
		GArray players = Get(record, "players", new GArray()).AsGodotArray();
		return p >= 0 && p < players.Count ? players[p].AsGodotDictionary()["color"].AsString() : "#111111";
	}

	/// <summary>The result line of a record: "Victory: NATO (last side standing)" / "Draw".</summary>
	public static string result_text(GDict record)
	{
		GDict res = Get(record, "result", new GDict()).AsGodotDictionary();
		string how = Get(res, "how", "").AsString();
		if (Get(res, "winner", -1).AsInt32() < 0)
		{
			if (how == "points")
				return Lang.T("Draw (every side lost the same share of its points)");
			if (how == "last")
				return Lang.T("Draw (no side is left)");
			return Lang.T("Draw");
		}
		string why = how switch
		{
			"last" => Lang.T("the only side left on the table"),
			"chosen" => Lang.T("decided by the players"),
			"points" => Lang.T("the smallest share of its points lost"),
			_ => "",
		};
		return Get(res, "text", "").AsString() + (why != "" ? $" ({why})" : "");
	}

	/// <summary>The page shown at the end of a battle and for a past battle: result, every side's losses and shooting,
	/// the awards, every unit, and the units lost in order.</summary>
	public static string report_bbcode(GDict record)
	{
		var t = new StringBuilder();
		GDict res = Get(record, "result", new GDict()).AsGodotDictionary();
		int winner = Get(res, "winner", -1).AsInt32();
		string ended = Get(record, "ended", "").AsString();
		t.Append($"[font_size=26][b][color={(winner >= 0 ? WIN_COLOR : "#6b5a20")}]{Esc(result_text(record))}[/color][/b][/font_size]\n");
		t.Append("[color=#555555]" + Lang.Fill(Lang.T("Played %s - %s  -  %d round(s), about %d minute(s)%s"),
				Get(record, "started", "").AsString(), ended.Length > 11 ? ended.Substring(11) : "", Get(record, "rounds", 0).AsInt32(),
				Get(record, "minutes", 0).AsInt32(), Get(record, "activations", false).AsBool() ? Lang.T("  -  alternating activations") : "")
				+ "[/color]\n\n");

		// ---- sides
		t.Append($"[font_size=18][b]{Lang.T("Sides")}[/b][/font_size]\n");
		t.Append("[table=9]");
		foreach (string h in new[] { Lang.T("Player"), Lang.T("Side"), Lang.T("Units lost"), Lang.T("Models lost"), Lang.T("Points lost"), Lang.T("Enemy models destroyed"), Lang.T("Enemy units destroyed"), Lang.T("Dice / hits"), Lang.T("Hit rate") })
			t.Append(Cell(h, true));
		GDict[] players = Dicts(Get(record, "players", new GArray())).ToArray();
		for (int p = 0; p < players.Length; p++)
		{
			GDict pr = players[p];
			int team = I(pr, "team");
			string side = "";
			foreach (GDict tm in Dicts(Get(record, "teams", new GArray())))
				if (I(tm, "team") == team)
					side = S(tm, "label");
			string mark = "";
			if (winner >= 0)
				mark = team == winner ? $" [color={WIN_COLOR}]{Lang.T("(won)")}[/color]" : $" [color={LOSS_COLOR}]{Lang.T("(lost)")}[/color]";
			string nation = S(pr, "nation");
			t.Append(Cell(PlayerTag(record, p) + (nation != "" ? $"  [color=#555555]{Esc(nation)}[/color]" : "")));
			t.Append(Cell(Esc(side) + mark));
			t.Append(Cell($"{I(pr, "units_lost")} / {I(pr, "units")}"));
			t.Append(Cell($"{I(pr, "models_lost")} / {I(pr, "models")}"));
			t.Append(Cell($"{I(pr, "points_lost")} / {I(pr, "points")}"));
			t.Append(Cell(I(pr, "kills") + (I(pr, "bails") > 0 ? Lang.Fill(Lang.T(" (+%d bailed out)"), I(pr, "bails")) : "")));
			t.Append(Cell(I(pr, "units_destroyed").ToString()));
			t.Append(Cell($"{I(pr, "dice")} / {I(pr, "hits")}"));
			t.Append(Cell(Pct(I(pr, "hits"), I(pr, "dice"))));
		}
		t.Append("[/table]\n\n");

		// ---- awards
		t.Append($"[font_size=18][b]{Lang.T("Awards")}[/b][/font_size]\n");
		GArray aw = awards(record);
		if (aw.Count == 0)
			t.Append($"[color=#555555]{Lang.T("Nobody destroyed anything.")}[/color]\n");
		else
		{
			t.Append("[table=3]");
			foreach (GDict a in Dicts(aw))
			{
				t.Append(Cell($"[color=#8a5a00]{Esc(S(a, "title"))}[/color]", true));
				t.Append(Cell($"[color={ColorOf(record, I(a, "player"))}][b]{Esc(S(a, "label"))}[/b][/color]"));
				t.Append(Cell(Esc(S(a, "value"))));
			}
			t.Append("[/table]\n");
		}
		t.Append('\n');

		// ---- units
		t.Append($"[font_size=18][b]{Lang.T("Every unit")}[/b][/font_size]\n");
		t.Append("[table=8]");
		foreach (string h in new[] { Lang.T("Unit"), Lang.T("Models left"), Lang.T("Destroyed"), Lang.T("Bailed out"), Lang.T("Units finished"), Lang.T("Dice / hits"), Lang.T("Hits taken"), Lang.T("Best-unit score") })
			t.Append(Cell(h, true));
		List<GDict> units = Dicts(Get(record, "units", new GArray())).ToList();
		GdSort.SortCustom(units, (a, b) => I(a, "player") != I(b, "player") ? I(a, "player") < I(b, "player") : score(a) > score(b));
		foreach (GDict r in units)
		{
			bool destroyed = Get(r, "destroyed", false).AsBool();
			int left = I(r, "models") - Get(r, "models_lost", 0).AsInt32();
			string name = $"[color={ColorOf(record, I(r, "player"))}]{Esc(S(r, "label"))}[/color]";
			if (destroyed)
				name = $"[s]{name}[/s]";
			t.Append(Cell(name));
			t.Append(Cell(destroyed ? $"[color={LOSS_COLOR}]{Lang.T("destroyed")}[/color]" : $"{left} / {I(r, "models")}"));
			t.Append(Cell(I(r, "kills").ToString()));
			t.Append(Cell(I(r, "bails").ToString()));
			t.Append(Cell(I(r, "units_destroyed").ToString()));
			t.Append(Cell($"{I(r, "dice")} / {I(r, "hits")}"));
			t.Append(Cell(I(r, "hits_taken").ToString()));
			t.Append(Cell(Num(score(r))));
		}
		t.Append("[/table]\n\n");

		// ---- units lost, in order
		GDict[] events = Dicts(Get(record, "events", new GArray())).ToArray();
		t.Append($"[font_size=18][b]{Lang.T("Units destroyed, in order")}[/b][/font_size]\n");
		if (events.Length == 0)
			t.Append($"[color=#555555]{Lang.T("No unit was destroyed by shooting, bombardments or assaults.")}[/color]\n");
		foreach (GDict e in events)
			t.Append(Lang.Fill(Lang.T("Round %d: %s"), I(e, "round"),
					$"[color={ColorOf(record, Get(e, "player", 0).AsInt32())}]{Esc(S(e, "text"))}[/color]") + "\n");
		return t.ToString();
	}

	/// <summary>One line for the list of past battles: "2026-11-22 15:30  Anna vs Ben  -  Anna wins".</summary>
	public static string summary_line(GDict record)
	{
		IEnumerable<string> sides = Dicts(Get(record, "teams", new GArray())).Select(tm => S(tm, "label"));
		string result = result_text(record);
		int cut = result.IndexOf(" (", StringComparison.Ordinal);
		return $"{Get(record, "started", "").AsString()}   {string.Join(Lang.T(" vs "), sides)}   -   {(cut >= 0 ? result[..cut] : result)}";
	}

	private sealed class PlayerTotals
	{
		public int Battles, Wins, Losses, Draws, Kills, Lost, PointsLost, Dice, Hits;
		public double PointsDestroyed;
	}

	private sealed class NationTotals
	{
		public int Battles, Wins, Losses, Draws;
	}

	private sealed class CardTotals
	{
		public int Kills, Best, Battles, UnitsDestroyed;
		public string Nation = "";
	}

	/// <summary>The statistics of every saved battle: battles, rounds, results per player and nation, the cards that
	/// destroyed most and won Best unit most often, dice and hit rate.</summary>
	public static string global_bbcode(GArray records)
	{
		if (records.Count == 0)
			return $"[color=#555555]{Lang.T("No battle has been saved yet. Battles are saved when they end (the 'End battle' button, or when only one side is left).")}[/color]";
		var t = new StringBuilder();
		int rounds = 0, draws = 0, minutes = 0, dice = 0, hits = 0, kills = 0;
		var byPlayer = new Dictionary<string, PlayerTotals>();
		var playerOrder = new List<string>();
		var byNation = new Dictionary<string, NationTotals>();
		var nationOrder = new List<string>();
		var byCard = new Dictionary<string, CardTotals>();
		var cardOrder = new List<string>();
		foreach (GDict rec in Dicts(records))
		{
			rounds += Get(rec, "rounds", 0).AsInt32();
			minutes += Get(rec, "minutes", 0).AsInt32();
			int winner = Get(Get(rec, "result", new GDict()).AsGodotDictionary(), "winner", -1).AsInt32();
			if (winner < 0)
				draws++;
			foreach (GDict pr in Dicts(Get(rec, "players", new GArray())))
			{
				string key = S(pr, "name");
				if (!byPlayer.TryGetValue(key, out PlayerTotals e))
				{
					byPlayer[key] = e = new PlayerTotals();
					playerOrder.Add(key);
				}
				e.Battles++;
				string outcome = winner < 0 ? "draws" : (I(pr, "team") == winner ? "wins" : "losses");
				if (outcome == "draws") e.Draws++; else if (outcome == "wins") e.Wins++; else e.Losses++;
				e.Kills += I(pr, "kills");
				e.Lost += I(pr, "models_lost");
				e.PointsDestroyed += F(pr, "points_destroyed");
				e.PointsLost += I(pr, "points_lost");
				e.Dice += I(pr, "dice");
				e.Hits += I(pr, "hits");
				dice += I(pr, "dice");
				hits += I(pr, "hits");
				kills += I(pr, "kills");
				string nation = S(pr, "nation") != "" ? S(pr, "nation") : Lang.T("(no nation)");
				if (!byNation.TryGetValue(nation, out NationTotals n))
				{
					byNation[nation] = n = new NationTotals();
					nationOrder.Add(nation);
				}
				n.Battles++;
				if (outcome == "draws") n.Draws++; else if (outcome == "wins") n.Wins++; else n.Losses++;
			}
			GArray best = awards(rec);
			string bestLabel = best.Count > 0 && best[0].AsGodotDictionary()["kind"].AsString() == "best"
					? best[0].AsGodotDictionary()["card"].AsString() : "";
			var seen = new HashSet<string>();
			foreach (GDict r in Dicts(Get(rec, "units", new GArray())))
			{
				string c = S(r, "card");
				if (!byCard.TryGetValue(c, out CardTotals ce))
				{
					byCard[c] = ce = new CardTotals { Nation = Get(r, "nation", "").AsString() };
					cardOrder.Add(c);
				}
				ce.Kills += I(r, "kills");
				ce.UnitsDestroyed += I(r, "units_destroyed");
				if (seen.Add(c))
				{
					ce.Battles++;
					if (c == bestLabel)
						ce.Best++;
				}
			}
		}

		t.Append($"[font_size=26][b]{Lang.T("Every saved battle")}[/b][/font_size]\n");
		t.Append(Lang.Fill(Lang.T("%d battle(s), %d draw(s), %d round(s) in all (%s a battle), about %d hour(s) of play."),
				records.Count, draws, rounds, Num((double)rounds / records.Count), GdMath.Round(minutes / 60.0)) + "\n");
		t.Append(Lang.Fill(Lang.T("%d enemy models destroyed; %d to-hit dice rolled, %d hits (%s)."), kills, dice, hits, Pct(hits, dice)) + "\n\n");

		t.Append($"[font_size=18][b]{Lang.T("Players")}[/b][/font_size]\n[table=8]");
		foreach (string h in new[] { Lang.T("Player"), Lang.T("Battles"), Lang.T("Won"), Lang.T("Lost"), Lang.T("Drawn"), Lang.T("Models destroyed / lost"), Lang.T("Points destroyed / lost"), Lang.T("Hit rate") })
			t.Append(Cell(h, true));
		GdSort.SortCustom(playerOrder, (a, b) => byPlayer[a].Wins != byPlayer[b].Wins
				? byPlayer[a].Wins > byPlayer[b].Wins : byPlayer[a].Battles > byPlayer[b].Battles);
		foreach (string name in playerOrder)
		{
			PlayerTotals e = byPlayer[name];
			t.Append(Cell(Esc(name), true));
			t.Append(Cell(e.Battles.ToString()) + Cell(e.Wins.ToString()) + Cell(e.Losses.ToString()) + Cell(e.Draws.ToString()));
			t.Append(Cell($"{e.Kills} / {e.Lost}"));
			t.Append(Cell($"{Num(e.PointsDestroyed)} / {e.PointsLost}"));
			t.Append(Cell(Pct(e.Hits, e.Dice)));
		}
		t.Append("[/table]\n\n");

		t.Append($"[font_size=18][b]{Lang.T("Nations")}[/b][/font_size]\n[table=5]");
		foreach (string h in new[] { Lang.T("Nation"), Lang.T("Times played"), Lang.T("Won"), Lang.T("Lost"), Lang.T("Win rate") })
			t.Append(Cell(h, true));
		GdSort.SortCustom(nationOrder, (a, b) => byNation[a].Wins > byNation[b].Wins);
		foreach (string nation in nationOrder)
		{
			NationTotals n = byNation[nation];
			t.Append(Cell(Esc(nation), true) + Cell(n.Battles.ToString()) + Cell(n.Wins.ToString()) + Cell(n.Losses.ToString()));
			t.Append(Cell(Pct(n.Wins, n.Battles)));
		}
		t.Append("[/table]\n\n");

		t.Append($"[font_size=18][b]{Lang.T("Deadliest cards")}[/b][/font_size]\n[table=5]");
		foreach (string h in new[] { Lang.T("Card"), Lang.T("Battles"), Lang.T("Models destroyed"), Lang.T("Units finished"), Lang.T("Best unit") })
			t.Append(Cell(h, true));
		GdSort.SortCustom(cardOrder, (a, b) => byCard[a].Kills != byCard[b].Kills ? byCard[a].Kills > byCard[b].Kills : byCard[a].Best > byCard[b].Best);
		int shown = 0;
		foreach (string c in cardOrder)
		{
			CardTotals ce = byCard[c];
			if (ce.Kills <= 0 && ce.Best <= 0)
				continue;
			shown++;
			if (shown > 15)
				break;
			t.Append(Cell(Esc(c) + (ce.Nation != "" ? $"  [color=#555555]{Esc(ce.Nation)}[/color]" : "")));
			t.Append(Cell(ce.Battles.ToString()) + Cell(ce.Kills.ToString()) + Cell(ce.UnitsDestroyed.ToString()));
			t.Append(Cell(ce.Best > 0 ? Lang.Fill(Lang.T("%d time(s)"), ce.Best) : "-"));
		}
		t.Append("[/table]\n");
		if (shown == 0)
			t.Append($"[color=#555555]{Lang.T("No card has destroyed anything yet.")}[/color]\n");
		return t.ToString();
	}

	// ------------------------------------------------------------------ files

	/// <summary>Where the battles are saved: user://battle_stats (also from the editor: they are the user's, not
	/// project data).</summary>
	public static string folder() => _dirOverride != "" ? _dirOverride : "user://battle_stats";

	public static string folder_global() => ProjectSettings.GlobalizePath(folder());

	/// <summary>Writes `record` as battle_&lt;id&gt;.json (the same battle ended again replaces its file). -> the path,
	/// "" on failure.</summary>
	public static string save_record(GDict record)
	{
		DirAccess.MakeDirRecursiveAbsolute(folder());
		string path = folder().PathJoin($"battle_{Get(record, "id", "unknown").AsString()}.json");
		using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (f == null)
		{
			GD.PushWarning($"BattleStats: cannot write {path}");
			return "";
		}
		f.StoreString(Json.Stringify(record, "\t"));
		return path;
	}

	/// <summary>Every saved battle, newest first; each record gets "_path" (its file).</summary>
	public static GArray list()
	{
		var found = new List<GDict>();
		using DirAccess dir = DirAccess.Open(folder());
		if (dir == null)
			return new GArray();
		foreach (string name in dir.GetFiles())
		{
			if (!name.StartsWith("battle_", StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal))
				continue;
			string path = folder().PathJoin(name);
			Variant data = Json.ParseString(FileAccess.GetFileAsString(path));
			if (data.VariantType == Variant.Type.Dictionary && Get(data.AsGodotDictionary(), "format", "").AsString() == FORMAT)
			{
				GDict rec = data.AsGodotDictionary();
				rec["_path"] = path;
				found.Add(rec);
			}
		}
		GdSort.SortCustom(found, (a, b) => string.CompareOrdinal(Get(a, "id", "").AsString(), Get(b, "id", "").AsString()) > 0);
		return new GArray(found.Select(r => (Variant)r));
	}

	public static bool delete(string path) => DirAccess.RemoveAbsolute(path) == Error.Ok;
}
