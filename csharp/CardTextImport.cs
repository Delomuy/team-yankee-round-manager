using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

using TYHelper;

/// <summary>
/// Reads unit cards from text copied from FowList's list view - the same logic as parse_text_units in
/// tools/convert_units.py, so cards of any nation can be made inside the program. The result is unit-file
/// dictionaries. GDScript calls the static parse / classify_upgrade.
///
/// The text looks like this (one block per card):
///     2S1 Carnation SP Howitzer Battery TS108        name and card id
///     Tank Unit, Amphibious, Infra-Red (IR)          card type, then special rules
///     TACT.  TERR. DASH  CROSS C. DASH  ROAD DASH  CROSS
///     10"/25cm  16"/40cm  24"/60cm  28"/70cm  3+
///     6x 2S1 Carnation (10 points)                   sizes; "(14/dynamic: 13 points)"; "(TS126)" = a transport card
///     Add ... for +1 point.                          upgrades; other lines become notes
///     weapon.  Range  h. ROF  m. ROF  AT  FP  Note
///     122mm 2A31 howitzer  88"/220cm  ARTILLERY  ARTILLERY  4  3+  Smoke Bombardment
///     COURAGE 4+ / Morale 3+ / ... / IS HIT ON 3+ / FRONT 2 ...
/// Unlike the Python script, references "(XX123)" may use any 1-3 capital letters, and the army-list fields are
/// filled in at once.
/// </summary>
[GlobalClass]
public partial class CardTextImport : RefCounted
{
	private const int Auto = -1;
	private const string Range = @"\d+\s*""?\s*/\s*\d+\s*(?i:cm)";
	private const string Points = @"\((?<static>\d+)(?:\s*/\s*dynamic:\s*(?<dyn>\d+))?\s*points?\)";

	private static readonly Regex Title = new(@"^(?<name>\S.*?)\s+(?<id>[A-Z]{1,3}\d{2,4}[a-z]?)$");
	private static readonly Regex Weapon = new(@"^(?<name>.+?)\s+(?<range>" + Range + @"(?:\s*-\s*" + Range + @")?)\s+"
			+ @"(?<h>\S+)\s+(?<m>\S+)\s+(?<at>\S+)\s+(?<fp>\S+)(?:\s+(?<note>.*))?$");
	private static readonly Regex Option = new(@"(?i)^(?<count>\d+)\s*x\s+(?<name>.*?)\s*(?:" + Points + @")?\s*$");
	private static readonly Regex CardReference = new(@"\s*[(\[](?<id>[A-Z]{1,3}\d{2,4}[a-z]?)[)\]]");
	private static readonly Regex Cost = new(@"(?i)for\s*\+\s*(?<cost>\d+)\s*points?(?<each>\s+each)?|(?<free>at no cost)");
	private static readonly Regex Stat = new(@"(?i)^(courage|morale|rally|remount|skill|assault|counterattack|is hit on|front|side|top"
			+ @"|(?:infantry|tank|aircraft|vehicle)(?: save)?|(?:[a-z]+ )?save)\s+(\S+)$");
	private static readonly Regex Tokens = new(Range + @"|\S+");
	private static readonly Regex Centimetres = new(@"/\s*(\d+)\s*(?i:cm)");
	private static readonly Regex StatNumber = new(@"^(\d+)\+?$");
	private static readonly Regex Passengers = new(@"(?i)^passengers\s+(\d+)$");
	private static readonly Regex Per = new(@"(?i)\b(?:per|for every)\s+(?<n>\d+|two|three|four|five|six|eight|ten)\b");
	private static readonly Regex PerModel = new(@"(?i)\bper\s+(?:tank|team|model|aircraft|vehicle|gun)\b|\bfor every\b");
	private static readonly Regex ReplaceTeams = new(@"(?i)replace (?:the|all) (?<what>.+?) teams? with");
	private static readonly Regex PerTeam = new(@"(?i)\bper team\b");
	private static readonly Regex WeaponWord = new(@"(?i)^weapon\b");
	private static readonly Regex AaName = new(@"(?i)\b(AA|SAM|Anti-Aircraft|Flak|Air Defen[cs]e)\b");

	private static readonly Dictionary<string, string> StatKeys = new()
	{
		{ "courage", "courage" }, { "morale", "morale" }, { "rally", "rally" }, { "remount", "remount" },
		{ "skill", "skill" }, { "assault", "assault" }, { "counterattack", "counterattack" },
		{ "is hit on", "is_hit_on" }, { "front", "armour_front" }, { "side", "armour_side" }, { "top", "armour_top" },
	};
	private static readonly string[] SaveWords = { "infantry", "tank", "aircraft", "vehicle" };
	private static readonly Dictionary<string, int> NumberWords = new()
	{
		{ "two", 2 }, { "three", 3 }, { "four", 4 }, { "five", 5 }, { "six", 6 }, { "eight", 8 }, { "ten", 10 },
	};
	/// <summary>Upgrades the text alone cannot work out (as UPGRADE_FIXES in tools/convert_units.py).</summary>
	private static readonly (string Card, string Start, int Count)[] UpgradeFixes =
	{
		("TB105", "Replace the Milan", 2), ("TB204", "Replace the Milan", 2),
	};

	private sealed record SizeLine(int Count, string Name, string Ref, int Points, int Dynamic);

	private List<string> _warnings = new();
	private string _nation = "";

	private void Warn(string text) => _warnings.Add(text);

	private void Warn(string format, params object[] values) => _warnings.Add(Format(format, values));

	/// <summary>Fills the %s / %d of a translated text, in order.</summary>
	private static string Format(string format, params object[] values)
	{
		int next = 0;
		return Regex.Replace(format, "%[sd]", _ => Convert.ToString(values[next++], CultureInfo.InvariantCulture));
	}

	/// <summary>For GDScript: every card in `text` for `nation` (a new reader each call).</summary>
	public static GDict parse(string text, string nation) => new CardTextImport().Parse(text, nation);

	/// <summary>For GDScript: how an upgrade is paid (pass "" as `uid` when there is no card).</summary>
	public static GDict classify_upgrade(string s, string uid) => Classify(s, uid);

	/// <summary>Every card in `text` for `nation`: {"units": [unit dictionaries], "warnings": PackedStringArray}.</summary>
	public GDict Parse(string text, string nation)
	{
		_warnings = new List<string>();
		_nation = nation;
		string[] lines = text.Replace("\r", "").Replace("”", "\"").Replace("“", "\"").Replace("″", "\"")
				.Replace(" ", " ").Split('\n');
		List<int> starts = FindUnitStarts(lines);
		if (starts.Count == 0)
			Warn(Lang.T("No cards recognised. Each card starts with a line 'Name ID' (e.g. 'T-80 Tank Company TS138') followed by its type line and the TACT. line."));
		var units = new List<GDict>();
		for (int n = 0; n < starts.Count; n++)
		{
			int start = starts[n];
			int end = n + 1 < starts.Count ? starts[n + 1] : lines.Length;
			Match m = Title.Match(lines[start].Trim());
			units.AddRange(ParseBlock(m.Groups["name"].Value.Trim(), m.Groups["id"].Value,
					lines.Skip(start + 1).Take(end - start - 1)));
		}
		var result = new GArray();
		foreach (GDict u in units)
		{
			u["max_copies"] = IsArtillery(u) || IsAntiAircraft(u) ? 2 : 1;
			u["exclusive_with"] = new GArray();
			u["formation_only"] = false;
			u["hq"] = UnitData.guess_hq(Get(u, "unit_type"), Get(u, "name"));
			result.Add(u);
		}
		return new GDict { { "units", result }, { "warnings", _warnings.ToArray() } };
	}

	private static string Get(GDict d, string key) => d.ContainsKey(key) ? d[key].AsString() : "";

	private static List<int> FindUnitStarts(string[] lines)
	{
		var starts = new List<int>();
		for (int i = 0; i < lines.Length; i++)
		{
			if (!Title.IsMatch(lines[i].Trim()))
				continue;
			List<string> following = lines.Skip(i + 1).Take(4).Select(l => l.Trim()).Where(l => l != "").ToList();
			if ((following.Count >= 2 && following[1].ToLowerInvariant().StartsWith("tact", StringComparison.Ordinal))
					|| (following.Count > 0 && following[0].ToLowerInvariant().Contains("unit")))
				starts.Add(i);
		}
		return starts;
	}

	private static int StatValue(string token)
	{
		string t = token.Trim().ToLowerInvariant();
		if (t is "auto" or "unlimited")
			return Auto;
		Match m = StatNumber.Match(t);
		return m.Success ? Int(m.Groups[1].Value) : 0;
	}

	private static int Int(string s) =>
			int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : 0;

	private static int MoveValue(string token)
	{
		Match m = Centimetres.Match(token);
		return m.Success ? Int(m.Groups[1].Value) : StatValue(token);
	}

	/// <summary>(number, kind): kind "", "salvo" or "artillery"; "-" (cannot fire) = 0.</summary>
	private static (int Number, string Kind) RofValue(string token)
	{
		string t = token.Trim().ToLowerInvariant();
		return t is "salvo" or "artillery" ? (1, t) : (Int(t), "");
	}

	private string MapCategory(string label, string uid)
	{
		string l = label.ToLowerInvariant();
		if (new[] { "aircraft", "helicopter", "jet" }.Any(l.Contains))
			return "air";
		if (new[] { "tank", "vehicle", "armour", "armor", "self-propelled", "recon", "transport" }.Any(l.Contains))
			return "armored";
		if (new[] { "infantry", "gun", "team", "troop" }.Any(l.Contains))
			return "ground";
		Warn(Lang.T("%s: unknown card type '%s'; made Armored - check"), uid, label);
		return "armored";
	}

	private static SizeLine ParseSizeLine(string s)
	{
		Match m = Option.Match(s);
		if (!m.Success)
			return null;
		string name = m.Groups["name"].Value.Trim();
		string reference = "";
		Match r = CardReference.Match(name);
		if (r.Success)
		{
			reference = r.Groups["id"].Value;
			name = (name[..r.Index] + name[(r.Index + r.Length)..]).Trim();
		}
		string points = m.Groups["static"].Value, dynamic = m.Groups["dyn"].Value;
		return new SizeLine(Int(m.Groups["count"].Value), name, reference,
				points != "" ? Int(points) : -1, dynamic != "" ? Int(dynamic) : -1);
	}

	/// <summary>'Arm all M109 with Bomblets for +1 point.' -> {text, cost, per_model, ...}; null without a price.</summary>
	private static GDict ParseUpgrade(string s, string uid)
	{
		Match m = Cost.Match(s);
		if (!m.Success)
			return null;
		var d = new GDict { { "text", s }, { "cost", m.Groups["free"].Value != "" ? 0 : Int(m.Groups["cost"].Value) } };
		d.Merge(Classify(s, uid));
		return d;
	}

	/// <summary>How an upgrade is paid (UnitData.upgrades): once / choice / per model (as convert_units.py).</summary>
	public GDict ClassifyUpgrade(string s, string uid) => Classify(s, uid);

	private static GDict Classify(string s, string uid)
	{
		var plain = new GDict { { "per_model", false } };
		Match m = Cost.Match(s);
		if (!m.Success || m.Groups["free"].Value != "")
			return plain;
		string low = s.ToLowerInvariant();
		bool each = m.Groups["each"].Value != "";
		bool perModel = PerModel.IsMatch(s);
		Match per = Per.Match(s);
		if (!(each || perModel || per.Success))
			return plain;
		if (low.Contains("any or all") || low.Contains("up to") || (each && !perModel && !per.Success && !$" {low} ".Contains(" all ")))
			return new GDict { { "per_model", true } };
		var result = new GDict { { "per_model", false }, { "per", "model" } };
		if (per.Success)
		{
			string n = per.Groups["n"].Value.ToLowerInvariant();
			result["group"] = NumberWords.TryGetValue(n, out int word) ? word : Int(n);
		}
		if (PerTeam.IsMatch(s))
		{
			Match r = ReplaceTeams.Match(s);
			if (r.Success)
				result["count_models"] = r.Groups["what"].Value.Trim();
		}
		foreach (var (card, start, count) in UpgradeFixes)
			if (card == uid && s.StartsWith(start, StringComparison.Ordinal))
				result["count"] = count;
		return result;
	}

	/// <summary>A purchasable size is the run of size lines up to and including the next line with a price.</summary>
	private GArray GroupSizes(List<SizeLine> entries, string uid)
	{
		var sizes = new GArray();
		var run = new List<SizeLine>();
		foreach (SizeLine e in entries)
		{
			run.Add(e);
			if (e.Points >= 0)
			{
				sizes.Add(CloseSize(run, e.Points, e.Dynamic));
				run = new List<SizeLine>();
			}
		}
		if (run.Count > 0)
		{
			Warn(Lang.T("%s: size lines after the last price have no points; added as a 0-point size - check"), uid);
			sizes.Add(CloseSize(run, 0, -1));
		}
		return sizes;
	}

	private static GDict CloseSize(List<SizeLine> run, int points, int dynamic)
	{
		var composition = new GArray();
		var labels = new List<string>();
		int fighting = 0, all = 0, vehicles = 0;
		foreach (SizeLine e in run)
		{
			var item = new GDict { { "count", e.Count }, { "name", e.Name } };
			if (e.Ref != "")
			{
				item["unit_id"] = e.Ref;
				vehicles += e.Count;
			}
			else
				fighting += e.Count;
			all += e.Count;
			composition.Add(item);
			labels.Add($"{e.Count}x {e.Name}");
		}
		return new GDict
		{
			{ "label", string.Join(" + ", labels) }, { "models", fighting > 0 ? fighting : all },
			{ "transport_models", vehicles }, { "points", points },
			{ "points_dynamic", dynamic >= 0 ? dynamic : points }, { "composition", composition },
		};
	}

	/// <summary>ONE stat card: type line, movement, sizes, weapons, ratings.</summary>
	private GDict ParseCard(string name, string uid, List<string> rows)
	{
		if (rows.Count == 0)
		{
			Warn(Lang.T("%s: empty card"), uid);
			return null;
		}
		List<string> parts = rows[0].Split(',').Select(p => p.Trim()).Where(p => p != "").ToList();
		string label = parts.Count > 0 ? parts[0] : "";
		string category = MapCategory(label, uid);
		var unit = new GDict { { "id", uid }, { "name", name }, { "nation", _nation }, { "category", category }, { "unit_type", label } };
		if (category == "air")
			unit["aircraft_type"] = label.ToLowerInvariant().Contains("helicopter") ? "helicopter" : "jet";
		var rules = new GArray();
		foreach (string rule in parts.Skip(1))
			rules.Add(rule);
		unit["special_rules"] = rules;
		if (label.ToLowerInvariant().Contains("attachment"))
			unit["is_attachment"] = true;
		foreach (string rule in parts.Skip(1))
		{
			Match pm = Passengers.Match(rule);
			if (pm.Success)
				unit["passengers"] = Int(pm.Groups[1].Value);
		}

		var entries = new List<SizeLine>();
		var notes = new GArray();
		var upgrades = new GArray();
		var weapons = new GArray();
		string section = "pre";
		bool moveNext = false;
		foreach (string s in rows.Skip(1))
		{
			string low = s.ToLowerInvariant();
			if (moveNext)
			{
				moveNext = false;
				List<string> tokens = Tokens.Matches(s).Select(t => t.Value).ToList();
				if (tokens.Count >= 5)
				{
					string[] keys = { "tactical", "terrain_dash", "cross_dash", "road_dash" };
					for (int k = 0; k < 4; k++)
						unit[keys[k]] = MoveValue(tokens[k]);
					unit["cross_skill"] = StatValue(tokens[4]);
				}
				else
					Warn(Lang.T("%s: could not read the movement line '%s'"), uid, s);
				section = "options";
				continue;
			}
			if (low.StartsWith("tact", StringComparison.Ordinal))
			{
				moveNext = true;
				continue;
			}
			if (WeaponWord.IsMatch(low))
			{
				section = "weapons";
				continue;
			}
			Match sm = Stat.Match(s);
			if (sm.Success)
			{
				string key = sm.Groups[1].Value.ToLowerInvariant();
				bool isSave = key.EndsWith("save", StringComparison.Ordinal) || SaveWords.Contains(key.Split(' ')[0]);
				unit[isSave ? "save" : StatKeys.GetValueOrDefault(key, key)] = StatValue(sm.Groups[2].Value);
				section = "stats";
				continue;
			}
			if (section == "options")
			{
				SizeLine size = ParseSizeLine(s);
				if (size != null)
				{
					entries.Add(size);
					continue;
				}
				GDict upgrade = ParseUpgrade(s, uid);
				if (upgrade != null)
					upgrades.Add(upgrade);
				else
					notes.Add(s);
			}
			else if (section == "weapons")
			{
				Match wm = Weapon.Match(s);
				if (!wm.Success)
				{
					Warn(Lang.T("%s: could not read the weapon line '%s'"), uid, s);
					continue;
				}
				weapons.Add(ParseWeapon(wm));
			}
			else
				Warn(Lang.T("%s: ignored line '%s'"), uid, s);
		}

		unit["options"] = entries.Count > 0 ? GroupSizes(entries, uid) : new GArray();
		bool Attachment() => unit.ContainsKey("is_attachment") && unit["is_attachment"].AsBool();
		if (entries.Count == 0 && unit.ContainsKey("passengers"))
			unit["is_attachment"] = true;
		if (entries.Count == 0 && !Attachment())
		{
			if (label.ToLowerInvariant().Contains("formation"))
			{
				unit["options"] = new GArray
				{
					new GDict
					{
						{ "label", $"1x {name}" }, { "models", 1 }, { "transport_models", 0 }, { "points", 0 },
						{ "points_dynamic", 0 }, { "composition", new GArray() },
					},
				};
				Warn(Lang.T("%s: no size or price lines; made one free model - check"), uid);
			}
			else
				Warn(Lang.T("%s: no size lines found"), uid);
		}
		if (upgrades.Count > 0)
			unit["upgrades"] = upgrades;
		if (notes.Count > 0)
			unit["notes"] = notes;
		var refs = new GArray();
		var refNames = new Dictionary<string, string>();
		foreach (SizeLine e in entries)
			if (e.Ref != "" && !refNames.ContainsKey(e.Ref))
			{
				refs.Add(e.Ref);
				refNames[e.Ref] = e.Name;
			}
		if (refs.Count > 0 && category == "ground")
		{
			unit["transport_id"] = refs[0];
			unit["transport_name"] = refNames[refs[0].AsString()];
			unit["transport_ids"] = refs;
		}
		unit["weapons"] = weapons;
		if (weapons.Count == 0 && !Attachment())
			Warn(Lang.T("%s: no weapons found"), uid);
		foreach (string key in new[] { "tactical", "courage" })
			if (!unit.ContainsKey(key))
				Warn($"{uid}: missing {key}");
		return unit;
	}

	private static GDict ParseWeapon(Match wm)
	{
		List<int> cms = Centimetres.Matches(wm.Groups["range"].Value).Select(c => Int(c.Groups[1].Value)).ToList();
		int min = cms.Count == 2 ? cms[0] : 0;
		int max = cms.Count == 2 ? cms[1] : cms.Count > 0 ? cms[0] : 0;
		var halted = RofValue(wm.Groups["h"].Value);
		var moving = RofValue(wm.Groups["m"].Value);
		var rules = new GArray();
		foreach (string rule in wm.Groups["note"].Value.Split(','))
			if (rule.Trim() != "")
				rules.Add(rule.Trim());
		return new GDict
		{
			{ "name", wm.Groups["name"].Value.Trim() }, { "range_cm_min", min }, { "range_cm", max },
			{ "rof_static", halted.Number }, { "rof_moving", moving.Number },
			{ "salvo", halted.Kind == "salvo" || moving.Kind == "salvo" },
			{ "artillery", halted.Kind == "artillery" || moving.Kind == "artillery" },
			{ "anti_tank", StatValue(wm.Groups["at"].Value) }, { "firepower", StatValue(wm.Groups["fp"].Value) },
			{ "rules", rules },
		};
	}

	/// <summary>
	/// A title with several stat cards (an HQ of tank + infantry ...): the first is the unit, the others become
	/// attachments and the price is the sum of the card prices.
	/// </summary>
	private void MergeCards(string uid, string name, List<GDict> cards)
	{
		GDict main = cards[0];
		var ids = new GArray();
		for (int i = 1; i < cards.Count; i++)
		{
			GDict c = cards[i];
			string first = $"part {i + 1}";
			GArray options = c["options"].AsGodotArray();
			if (options.Count > 0)
			{
				GArray composition = options[0].AsGodotDictionary()["composition"].AsGodotArray();
				if (composition.Count > 0)
					first = composition[0].AsGodotDictionary()["name"].AsString();
			}
			c["name"] = $"{name}: {first}";
			c["is_attachment"] = true;
			c["part_of"] = uid;
			ids.Add(c["id"]);
		}
		main["attached_ids"] = ids;
		if (cards.All(c => c["options"].AsGodotArray().Count == 1))
		{
			var labels = new List<string>();
			var composition = new GArray();
			string[] keys = { "models", "transport_models", "points", "points_dynamic" };
			var total = new int[keys.Length];
			foreach (GDict c in cards)
			{
				GDict o = c["options"].AsGodotArray()[0].AsGodotDictionary();
				labels.Add(o["label"].AsString());
				composition.AddRange(o["composition"].AsGodotArray());
				for (int k = 0; k < keys.Length; k++)
					total[k] += o[keys[k]].AsInt32();
			}
			main["options"] = new GArray
			{
				new GDict
				{
					{ "label", string.Join(" + ", labels) }, { "models", total[0] }, { "transport_models", total[1] },
					{ "points", total[2] }, { "points_dynamic", total[3] }, { "composition", composition },
				},
			};
			Warn(Lang.T("%s: made of %d stat cards; priced as the SUM of the card prices (%d pts) - check"), uid, cards.Count, total[2]);
		}
		else
			Warn(Lang.T("%s: made of %d stat cards with several sizes each; only the first card's sizes are used - check"), uid, cards.Count);
		foreach (GDict c in cards.Skip(1))
			c["options"] = new GArray();
	}

	private List<GDict> ParseBlock(string name, string uid, IEnumerable<string> lines)
	{
		List<string> rows = lines.Select(l => l.Trim()).Where(l => l != "").ToList();
		var cards = new List<GDict>();
		if (rows.Count == 0)
		{
			Warn(Lang.T("%s: empty card"), uid);
			return cards;
		}
		var cuts = Enumerable.Range(0, rows.Count - 1)
				.Where(i => rows[i + 1].ToLowerInvariant().StartsWith("tact", StringComparison.Ordinal)).ToList();
		if (!cuts.Contains(0))
			cuts.Insert(0, 0);
		for (int n = 0; n < cuts.Count; n++)
		{
			int end = n + 1 < cuts.Count ? cuts[n + 1] : rows.Count;
			GDict card = ParseCard(name, n == 0 ? uid : $"{uid}-{n + 1}", rows.GetRange(cuts[n], end - cuts[n]));
			if (card != null)
				cards.Add(card);
		}
		if (cards.Count > 1)
			MergeCards(uid, name, cards);
		return cards;
	}

	private static bool IsSupportCard(GDict u) =>
			Get(u, "category") != "air" && !Get(u, "unit_type").ToLowerInvariant().EndsWith("formation", StringComparison.Ordinal);

	private static IEnumerable<GDict> WeaponsOf(GDict u) =>
			u.ContainsKey("weapons") ? u["weapons"].AsGodotArray().Select(w => w.AsGodotDictionary()) : Enumerable.Empty<GDict>();

	private static bool IsArtillery(GDict u) =>
			IsSupportCard(u) && WeaponsOf(u).Any(w => w["artillery"].AsBool() || w["salvo"].AsBool());

	private static bool IsAntiAircraft(GDict u)
	{
		if (!IsSupportCard(u))
			return false;
		if (AaName.IsMatch(Get(u, "name")))
			return true;
		List<GDict> weapons = WeaponsOf(u).ToList();
		return weapons.Count > 0 && weapons.All(w => w["rules"].AsGodotArray()
				.Any(r => r.AsString().ToLowerInvariant() is "dedicated aa" or "guided aa"));
	}
}
