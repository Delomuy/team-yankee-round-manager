using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Chances of a shot or bombardment, worked out before any die is rolled. Same rules as Combat: to hit (7+ / 8+),
/// armour save, Firepower (re-roll against Aircraft), Infantry saves (Brutal, Bulletproof Cover), Bailed Out again =
/// Remount test. Each model's hits are worked out exactly; models are treated as independent, so it is an estimate.
/// </summary>
[GlobalClass]
public partial class Odds : RefCounted
{
	private const int LongRange = 40, BailedOutStatus = 1;
	private const string GoodColour = "#1f7a2a";       // more than 66 %
	private const string MidColour = "#a87a00";        // 33 % to 66 %
	private const string BadColour = "#b02222";        // less than 33 %

	/// <summary>Chance of passing a test that needs `need`+ on one die (0 or less = cannot pass).</summary>
	public static double pass_chance(int need) => need <= 0 ? 0.0 : Math.Clamp((7.0 - need) / 6.0, 0.0, 1.0);

	/// <summary>Chance of one to-hit die hitting on `needed`+ (7+ / 8+ = a 6, then 5+ / 6+).</summary>
	public static double hit_chance(int needed)
	{
		if (needed <= 6)
			return Math.Clamp((7.0 - Math.Max(needed, 1)) / 6.0, 0.0, 1.0);
		return needed <= 8 ? pass_chance(needed - 2) / 6.0 : 0.0;
	}

	/// <summary>
	/// What one hit of `w` does to model `m`: {"destroy", "bail", "from_bailed" (chance a Bailed Out model is
	/// Destroyed by the hit)}.
	/// </summary>
	public static GDict hit_effect(WeaponData w, UnitInstance shooter, UnitInstance target, TeamState m, GDict rctx)
	{
		double fp = pass_chance(w.firepower);
		if (ShootingRules.fp_reroll_applies(w, shooter, target))
			fp *= fp;                                    // successful Firepower tests are re-rolled
		double d = 0.0, b = 0.0;
		if (target.uses_armour())
		{
			string facing = rctx.ContainsKey("facing") ? rctx["facing"].AsString() : "front";
			bool heat = ShootingRules.weapon_has(w, "HEAT");
			int range = rctx.ContainsKey("range_cm") ? rctx["range_cm"].AsInt32() : 0;
			int armour = ShootingRules.armour_value(target, facing, w, m) + (range > LongRange && !heat ? 1 : 0);
			int equal = 0, less = 0;
			for (int r = 1; r < 7; r++)
			{
				if (r + armour == w.anti_tank)
					equal++;
				else if (r + armour < w.anti_tank)
					less++;
			}
			d = less / 6.0 * fp;
			b = equal / 6.0 * fp + less / 6.0 * (1.0 - fp);
		}
		else
		{
			int save = target.save_value();
			if (save <= 0)
				d = 1.0;
			else
			{
				double passed = pass_chance(save);
				if (ShootingRules.weapon_has(w, "Brutal") && (target.is_ground() || target.is_unarmoured()))
					passed *= passed;                    // successful saves are re-rolled
				double fail = 1.0 - passed;
				bool covered = target.is_ground() && ((rctx.ContainsKey("bulletproof") && rctx["bulletproof"].AsBool())
						|| m.in_building || target.foxholes);
				d = covered || target.is_air() ? fail * fp : fail;
			}
		}
		double remount = pass_chance(target.data.remount > 0 ? target.data.remount : target.data.courage);
		return new GDict { { "destroy", d }, { "bail", b }, { "from_bailed", d + b * (1.0 - remount) } };
	}

	private static double[] Spread(int n, double p)
	{
		double[] dist = { 1.0 };
		for (int i = 0; i < n; i++)
		{
			var next = new double[dist.Length + 1];
			for (int k = 0; k < dist.Length; k++)
			{
				next[k] += dist[k] * (1.0 - p);
				next[k + 1] += dist[k] * p;
			}
			dist = next;
		}
		return dist;
	}

	/// <summary>Chances of 0, 1, 2 ... hits from `n` dice that each hit with chance `p`.</summary>
	public static GArray hit_spread(int n, double p) => new(Spread(n, p).Select(x => (Variant)x));

	private static double[] Convolve(double[] a, double[] b)
	{
		var result = new double[a.Length + b.Length - 1];
		for (int i = 0; i < a.Length; i++)
			for (int j = 0; j < b.Length; j++)
				result[i + j] += a[i] * b[j];
		return result;
	}

	private sealed class UnitRecord
	{
		public readonly List<TeamState> Order = new();
		public readonly Dictionary<TeamState, double[]> State = new();     // in action, Bailed Out, Destroyed
		public double[] Hits = { 1.0 };
	}

		/// <summary>
	/// entries: [{"unit", "model", "shots", "p_hit", "eff": hit_effect(...)}]. bombard: any hit Pins Down. One result
	/// per target unit: {"unit", "models": [{"model", "dead", "out"}], "all_dead", "all_out", "expected", "pin" (-1 =
	/// cannot be / already Pinned Down), "whole", "armour"}.
	/// </summary>
	public static GArray estimate(GArray entries, bool bombard)
	{
		var units = new List<UnitInstance>();
		var records = new Dictionary<UnitInstance, UnitRecord>();
		foreach (Variant entry in entries)
		{
			GDict e = entry.AsGodotDictionary();
			var u = e["unit"].As<UnitInstance>();
			if (!records.TryGetValue(u, out UnitRecord rec))
			{
				records[u] = rec = new UnitRecord();
				units.Add(u);
			}
			var m = e["model"].As<TeamState>();
			if (!rec.State.ContainsKey(m))
			{
				rec.Order.Add(m);
				rec.State[m] = m.status == BailedOutStatus ? new[] { 0.0, 1.0, 0.0 } : new[] { 1.0, 0.0, 0.0 };
			}
			double[] spread = Spread(e["shots"].AsInt32(), e["p_hit"].AsDouble());
			rec.Hits = Convolve(rec.Hits, spread);
			GDict eff = e["eff"].AsGodotDictionary();
			double d = eff["destroy"].AsDouble(), b = eff["bail"].AsDouble(), fromBailed = eff["from_bailed"].AsDouble();
			var after = new double[3];
			double[] current = rec.State[m];
			for (int k = 0; k < spread.Length; k++)
			{
				for (int s = 0; s < 3; s++)
					after[s] += spread[k] * current[s];
				current = new[]                           // after one more hit
				{
					current[0] * (1.0 - d - b),
					current[0] * b + current[1] * (1.0 - fromBailed),
					current[2] + current[0] * d + current[1] * fromBailed,
				};
			}
			rec.State[m] = after;
		}
		var result = new GArray();
		foreach (UnitInstance u in units)
		{
			UnitRecord rec = records[u];
			var models = new GArray();
			double allDead = 1.0, allOut = 1.0, expected = 0.0, pin = -1.0;
			foreach (TeamState m in rec.Order)
			{
				double[] v = rec.State[m];
				double dead = v[2], knocked = v[1] + v[2];
				models.Add(new GDict { { "model", m }, { "dead", dead }, { "out", knocked } });
				allDead *= dead;
				allOut *= knocked;
				expected += dead;
			}
			if (u.can_be_pinned() && !u.pinned)
			{
				int need = bombard ? 1 : Math.Max((u.teams.Count >= 12 ? 8 : 5) - u.hits_taken, 0);
				pin = 0.0;
				for (int k = 0; k < rec.Hits.Length; k++)
					if (k >= need)
						pin += rec.Hits[k];
			}
			result.Add(new GDict
			{
				{ "unit", u }, { "models", models }, { "all_dead", allDead }, { "all_out", allOut }, { "expected", expected },
				{ "pin", pin }, { "armour", u.uses_armour() },
				{ "whole", u.teams.Count(t => t.is_alive() && !t.mounted()) == rec.Order.Count },
			});
		}
		return result;
	}

	/// <summary>
	/// Adds up estimate() results of the same targets, each times its weight (weights may add up to less than 1).
	/// </summary>
	public static GArray mix(GArray results, GArray weights)
	{
		var mixed = new GArray();
		if (results.Count == 0)
			return mixed;
		GArray first = results[0].AsGodotArray();
		for (int i = 0; i < first.Count; i++)
		{
			GDict from = first[i].AsGodotDictionary();
			GArray fromModels = from["models"].AsGodotArray();
			var dead = new double[fromModels.Count];
			var knocked = new double[fromModels.Count];
			double allDead = 0.0, allOut = 0.0, expected = 0.0, pin = from["pin"].AsDouble() < 0.0 ? -1.0 : 0.0;
			for (int n = 0; n < results.Count; n++)
			{
				GDict source = results[n].AsGodotArray()[i].AsGodotDictionary();
				double weight = weights[n].AsDouble();
				allDead += weight * source["all_dead"].AsDouble();
				allOut += weight * source["all_out"].AsDouble();
				expected += weight * source["expected"].AsDouble();
				if (pin >= 0.0)
					pin += weight * source["pin"].AsDouble();
				GArray sourceModels = source["models"].AsGodotArray();
				for (int j = 0; j < fromModels.Count; j++)
				{
					GDict m = sourceModels[j].AsGodotDictionary();
					dead[j] += weight * m["dead"].AsDouble();
					knocked[j] += weight * m["out"].AsDouble();
				}
			}
			var models = new GArray();
			for (int j = 0; j < fromModels.Count; j++)
				models.Add(new GDict { { "model", fromModels[j].AsGodotDictionary()["model"] }, { "dead", dead[j] }, { "out", knocked[j] } });
			mixed.Add(new GDict
			{
				{ "unit", from["unit"] }, { "whole", from["whole"] }, { "armour", from["armour"] }, { "models", models },
				{ "all_dead", allDead }, { "all_out", allOut }, { "expected", expected }, { "pin", pin },
			});
		}
		return mixed;
	}

	public static string pct(double p)
	{
		if (p <= 0.0)
			return "0%";
		if (p >= 1.0)
			return "100%";
		if (p < 0.01)
			return "<1%";
		return p > 0.99 ? ">99%" : $"{GdMath.Round(p * 100.0)}%";
	}

	/// <summary>pct(p) coloured by how good it is for the shooter.</summary>
	public static string pct_coloured(double p)
	{
		string colour = p > 0.66 ? GoodColour : p < 0.33 ? BadColour : MidColour;
		return $"[color={colour}][b]{pct(p)}[/b][/color]";
	}

	/// <summary>The estimate as explanation lines (BBCode), one block per target unit.</summary>
	public static string bbcode(GArray results)
	{
		var text = new System.Text.StringBuilder();
		foreach (Variant result in results)
		{
			GDict r = result.AsGodotDictionary();
			var u = r["unit"].As<UnitInstance>();
			GArray models = r["models"].AsGodotArray();
			bool armour = r["armour"].AsBool();
			string what = r["whole"].AsBool() ? Lang.T("the whole unit") : Lang.Fill(Lang.T("all %d chosen model(s)"), models.Count);
			text.Append(Lang.Fill(Lang.T("      %s: %s chance to destroy %s"), u.label.Replace("[", "[lb]"),
					pct_coloured(r["all_dead"].AsDouble()), what));
			if (armour)
				text.Append(Lang.Fill(Lang.T(", %s to destroy or Bail Out every one"), pct_coloured(r["all_out"].AsDouble())));
			text.Append(Lang.Fill(Lang.T("; about %.1f of %d destroyed"), r["expected"].AsDouble(), models.Count));
			if (r["pin"].AsDouble() >= 0.0)
				text.Append(Lang.Fill(Lang.T("; Pinned Down: %s"), pct_coloured(r["pin"].AsDouble())));
			text.Append('\n');
			var each = new List<string>();
			foreach (Variant model in models)
			{
				GDict m = model.AsGodotDictionary();
				string s = $"{m["model"].As<TeamState>().code} {pct_coloured(m["dead"].AsDouble())}";
				if (armour && m["out"].AsDouble() > m["dead"].AsDouble() + 0.005)
					s += Lang.Fill(Lang.T(" (%s out)"), pct_coloured(m["out"].AsDouble()));
				each.Add(s);
			}
			text.Append(Lang.Fill(Lang.T("            each model destroyed: %s\n"), string.Join(", ", each)));
		}
		return text.ToString();
	}
}
