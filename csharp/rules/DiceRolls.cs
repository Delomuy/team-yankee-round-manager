using System.Threading.Tasks;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The dice. With Settings > "Type in every dice result myself" every roll waits for the player (the DiceInput
/// window); otherwise the program rolls (Godot's global random numbers, the same ones the GDScript version used).
/// The async methods are for C# (CombatRolls); GDScript calls the *_job functions through TYRules, which waits for
/// the RollJob. Also the dice text helpers (needed_text, fmt_dice, esc).
/// </summary>
[GlobalClass]
public partial class DiceRolls : RefCounted
{
	public const int Auto = -1;                      // UnitDefs.AUTO: passes automatically

	private static bool Typed() => GdApi.Setting("manual_dice");

	public static async Task<int> D6(string what, int needed)
	{
		if (Typed())
			return (await Ask(1, what, needed))[0].AsInt32();
		return GD.RandRange(1, 6);
	}

	/// <summary>`count` dice at once (one question to the player for all of them).</summary>
	public static async Task<GArray> Dice(int count, string what, int needed)
	{
		if (count <= 0)
			return new GArray();
		if (Typed())
			return await Ask(count, what, needed);
		var result = new GArray();
		for (int i = 0; i < count; i++)
			result.Add(GD.RandRange(1, 6));
		return result;
	}

	/// <summary>Asks the player for `count` dice in the DiceInput window (one question at a time).</summary>
	private static async Task<GArray> Ask(int count, string what, int needed)
	{
		var input = (DiceInput)GdApi.Autoload("DiceInput");
		while (input.IsBusy())
			await input.ToSignal(input, DiceInput.SignalName.Answered);
		input.Ask(count, what, needed);
		Variant[] answer = await input.ToSignal(input, DiceInput.SignalName.Answered);
		return answer[0].AsGodotArray();
	}

	/// <summary>Rolls `count` dice needing `needed`+ (7+ / 8+: a 6, then 5+ / 6+). {"results": [{"roll", "second",
	/// "hit"}], "hits"}.</summary>
	public static async Task<GDict> RollToHit(int count, int needed, string what)
	{
		var results = new GArray();
		foreach (Variant r in await Dice(count, what, needed))
			results.Add(new GDict { { "roll", r.AsInt32() }, { "second", 0 }, { "hit", false } });
		int hits = await ScoreDice(results, needed, what);
		return new GDict { { "results", results }, { "hits", hits } };
	}

	/// <summary>Scores rolled dice ({"roll"} entries, changed in place) against `needed`+, rolling the second dice of
	/// 7+ / 8+ for every 6 (one batch). Returns the hits.</summary>
	public static async Task<int> ScoreDice(GArray results, int needed, string what)
	{
		var sixes = new System.Collections.Generic.List<int>();
		if (needed > 6 && needed <= 8)
			for (int i = 0; i < results.Count; i++)
				if (results[i].AsGodotDictionary()["roll"].AsInt32() == 6)
					sixes.Add(i);
		GArray seconds = await Dice(sixes.Count, Lang.Fill(Lang.T("%s: second roll for each 6"), what), needed - 2);
		for (int k = 0; k < sixes.Count; k++)
			results[sixes[k]].AsGodotDictionary()["second"] = seconds[k].AsInt32();
		int hits = 0;
		foreach (Variant v in results)
		{
			GDict res = v.AsGodotDictionary();
			bool hit = Hits(res["roll"].AsInt32(), needed, res.TryGetValue("second", out Variant s) ? s.AsInt32() : 0);
			res["hit"] = hit;
			if (hit)
				hits++;
		}
		return hits;
	}

	/// <summary>Whether a die showing `r` hits on `needed`+ (TYRules.hit_from_roll).</summary>
	private static bool Hits(int r, int needed, int second)
	{
		if (needed <= 6)
			return r >= needed;
		if (needed > 8 || r < 6)
			return false;
		return second >= needed - 2;
	}

	/// <summary>One test needing `needed`+; Auto passes, needed &lt;= 0 cannot pass.</summary>
	public static async Task<GDict> RollTest(int needed, string what)
	{
		if (needed == Auto)
			return new GDict { { "auto", true }, { "roll", 0 }, { "needed", needed }, { "ok", true } };
		int r = await D6(what, needed);
		return new GDict { { "auto", false }, { "roll", r }, { "needed", needed }, { "ok", needed > 0 && r >= needed } };
	}

	public static Task<GDict> CrossTest(UnitInstance u) =>
			RollTest(ShootingRules.cross_number(u), Lang.Fill(Lang.T("Cross Check for %s"), u.label));

	// ------------------------------------------------------------------ for GDScript (TYRules waits for the job)

	public static RollJob d6_job(string what, int needed) => RollJob.Start(async () => await D6(what, needed));

	public static RollJob dice_job(int count, string what, int needed) =>
			RollJob.Start(async () => await Dice(count, what, needed));

	public static RollJob roll_to_hit_job(int count, int needed, string what) =>
			RollJob.Start(async () => await RollToHit(count, needed, what));

	public static RollJob score_dice_job(GArray results, int needed, string what) =>
			RollJob.Start(async () => await ScoreDice(results, needed, what));

	public static RollJob roll_test_job(int needed, string what) =>
			RollJob.Start(async () => await RollTest(needed, what));

	public static RollJob cross_test_job(UnitInstance u) => RollJob.Start(async () => await CrossTest(u));

	// ------------------------------------------------------------------ text

	public static string NeededText(int n) => n == Auto ? "Auto" : n <= 0 ? "-" : $"{n}+";

	public static string Esc(string s) => s.Replace("[", "[lb]");

	/// <summary>The dice as coloured numbers: green hits, red misses, "6→5" for a second roll.</summary>
	public static string FmtDice(GArray results)
	{
		var parts = new System.Collections.Generic.List<string>();
		foreach (Variant v in results)
		{
			GDict r = v.AsGodotDictionary();
			string s = r["roll"].AsInt32().ToString();
			if (r["second"].AsInt32() > 0)
				s += "→" + r["second"].AsInt32();
			parts.Add(r["hit"].AsBool() ? $"[color=#1f7a2a][b]{s}[/b][/color]" : $"[color=#b02222]{s}[/color]");
		}
		return string.Join(" ", parts);
	}
}
