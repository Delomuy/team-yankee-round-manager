using System;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

// The card and model classes are used by name from GDScript, so they are global classes without a namespace and their
// members keep the GDScript names (snake_case) until the callers are C# too. GDScript sees string[] members as
// PackedStringArray copies: assign a new array, never append to one. Constants and enums: scripts/data/unit_defs.gd.

/// <summary>Base class for every unit type: what armoured, ground and air units have in common.</summary>
[GlobalClass]
public partial class UnitData : Resource
{
	private static readonly Regex UpToNumber = new(@"(?i)up to (\d+)");
	private static readonly Regex UpToWord = new(@"(?i)up to (one|two|three|four|five|six)\b");
	private static readonly string[] Words = { "one", "two", "three", "four", "five", "six" };

	public StringName id { get; set; } = new("");
	public string display_name { get; set; } = "";
	public string nation { get; set; } = "";
	public int category { get; set; } = 1;                      // UnitDefs.Category
	public string unit_type { get; set; } = "";                 // original label, e.g. "Tank Unit"
	/// <summary>Transports and similar units that are not bought on their own (they have no options).</summary>
	public bool is_attachment { get; set; }
	public int passengers { get; set; }
	/// <summary>HQ formations are several stat cards: the first is the unit, the rest are attachments.</summary>
	public StringName part_of { get; set; } = new("");
	public string[] attached_ids { get; set; } = Array.Empty<string>();

	// Army-list limits, edited by hand in the unit JSON.
	public int max_copies { get; set; } = 1;
	public string[] exclusive_with { get; set; } = Array.Empty<string>();
	public bool formation_only { get; set; }
	/// <summary>An HQ (commander) card: leads a formation, HQ emblem, acts last.</summary>
	public bool hq { get; set; }

	/// <summary>Ways this unit can be bought, each with its own points cost.</summary>
	public Godot.Collections.Array<UnitOption> options { get; set; } = new();
	/// <summary>
	/// Optional extras: [{"text", "cost", "per_model"}]. How the cost is paid (upgrade_kind): once (per_model false);
	/// choice (per_model true): "+1 point each" for the ones the player picks; model ("per": "model"): for every model
	/// it covers in the chosen size. Optional: "count_models" (only rows whose name has that word), "count" (a fixed
	/// number), "group" ("per two aircraft": one cost per started group).
	/// </summary>
	public GArray upgrades { get; set; } = new();
	public string[] notes { get; set; } = Array.Empty<string>();

	// Morale / skill. 0 = not applicable.
	public int courage { get; set; }
	public int morale { get; set; }
	public int rally { get; set; }                              // infantry
	public int remount { get; set; }                            // vehicles
	public int skill { get; set; }
	public int assault { get; set; }
	public int counterattack { get; set; }
	public int is_hit_on { get; set; } = 4;
	public int save { get; set; }                               // "n+" stored as n

	// Movement (cm). -1 (UnitDefs.AUTO) = unlimited / automatic.
	public int tactical { get; set; }
	public int terrain_dash { get; set; }
	public int cross_dash { get; set; }
	public int road_dash { get; set; }
	public int cross_skill { get; set; }

	public Godot.Collections.Array<WeaponData> weapons { get; set; } = new();
	public string[] special_rules { get; set; } = Array.Empty<string>();

	public bool is_hq() => hq;

	/// <summary>The guess for cards without an "hq" field: a "... Formation" type, or a name ending in "HQ".</summary>
	public static bool guess_hq(string card_type, string card_name) =>
			card_type.Trim().ToLowerInvariant().EndsWith("formation", StringComparison.Ordinal)
			|| card_name.Trim().EndsWith(" HQ", StringComparison.Ordinal) || card_name.Contains(" HQ:");

	public UnitOption get_option(int index) => index >= 0 && index < options.Count ? options[index] : null;

	// No optional parameters: GDScript does not see C# defaults, so each short form is its own method.
	public int get_points(int option_index) => get_points(option_index, false);

	public int get_points(int option_index, bool dynamic) => get_option(option_index)?.cost(dynamic) ?? 0;

	private GDict Upgrade(int index) =>
			index >= 0 && index < upgrades.Count ? upgrades[index].AsGodotDictionary() : null;

	private static string Text(GDict d, string key) => d.ContainsKey(key) ? d[key].AsString() : "";

	private static int Number(GDict d, string key, int fallback) => d.ContainsKey(key) ? d[key].AsInt32() : fallback;

	/// <summary>"once", "choice" or "model".</summary>
	public string upgrade_kind(int index)
	{
		GDict up = Upgrade(index);
		if (up == null)
			return "once";
		if (Text(up, "per") == "model")
			return "model";
		return up.ContainsKey("per_model") && up["per_model"].AsBool() ? "choice" : "once";
	}

	/// <summary>How many times the cost of a "model" upgrade is paid for size `option` (1 for the other kinds).</summary>
	public int upgrade_units(int index, UnitOption option)
	{
		if (upgrade_kind(index) != "model")
			return 1;
		GDict up = Upgrade(index);
		int n = 1;
		if (up.ContainsKey("count"))
			n = up["count"].AsInt32();
		else if (option != null)
		{
			string word = Text(up, "count_models").Trim().ToLowerInvariant();
			n = word == ""
					? option.models
					: option.composition.Select(v => v.AsGodotDictionary())
							.Where(item => Text(item, "name").ToLowerInvariant().Contains(word))
							.Sum(item => Number(item, "count", 1));
		}
		int group = Math.Max(Number(up, "group", 1), 1);
		return (int)Math.Ceiling((double)Math.Max(n, 0) / group);
	}

	/// <summary>How many times upgrade `index` can be bought for an option with `models` models.</summary>
	public int upgrade_limit(int index, int models)
	{
		if (upgrade_kind(index) != "choice")
			return 1;
		string text = Text(Upgrade(index), "text");
		Match m = UpToNumber.Match(text);
		if (m.Success)
			return Math.Max(int.TryParse(m.Groups[1].Value, out int n) ? n : 0, 1);
		m = UpToWord.Match(text);
		return m.Success ? Array.IndexOf(Words, m.Groups[1].Value.ToLowerInvariant()) + 1 : Math.Max(models, 1);
	}

	/// <summary>Points of upgrade `index` bought `qty` times; a "model" upgrade counts the models itself.</summary>
	public int upgrade_cost(int index) => upgrade_cost(index, 1, null);

	public int upgrade_cost(int index, int qty) => upgrade_cost(index, qty, null);

	public int upgrade_cost(int index, int qty, UnitOption option)
	{
		GDict up = Upgrade(index);
		if (up == null)
			return 0;
		int cost = Number(up, "cost", 0);
		return upgrade_kind(index) == "model" ? cost * upgrade_units(index, option) : cost * Math.Max(qty, 0);
	}

	/// <summary>The price as shown on the card: "free", "+1 pt each", "+3 pts per 2 models" ...</summary>
	public string upgrade_price_text(int index)
	{
		GDict up = Upgrade(index);
		if (up == null)
			return "";
		int cost = Number(up, "cost", 0);
		if (cost == 0)
			return "free";
		string points = $"+{cost} pt{(Math.Abs(cost) == 1 ? "" : "s")}";
		switch (upgrade_kind(index))
		{
			case "choice":
				return points + " each";
			case "model":
				string word = Text(up, "count_models").Trim();
				string what = word != "" ? $"{word} model" : "model";
				int group = Math.Max(Number(up, "group", 1), 1);
				string text = group == 1 ? $"{points} per {what}" : $"{points} per {group} {what}s";
				return up.ContainsKey("count") ? $"{text} ({up["count"].AsInt32()})" : text;
			default:
				return points;
		}
	}

	public int min_points() => min_points(false);

	public int min_points(bool dynamic) =>
			Math.Max(options.Select(o => o.cost(dynamic)).DefaultIfEmpty(0).Min(), 0);

	public bool has_rule(string rule) => special_rules.Contains(rule);

	public string category_name() => category switch { 0 => "Armored", 1 => "Ground", _ => "Air" };
}
