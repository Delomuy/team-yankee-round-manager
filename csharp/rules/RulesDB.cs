using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// What does a special rule do? Reads data/rules/special_rules.json (made from the Special Rules PDF by
/// tools/extract_special_rules.py) and data/rules/extra_rules.json (descriptions you write yourself) and answers
/// look-ups by the rule name printed on a card.
///
/// A card says "Assault +1", "Passengers 2", "ERA" or "Infra-Red (IR)" while the PDF says "Assault #",
/// "Passengers #", "ERA Armour" and "Infra-Red", so names are compared in a normalised form (see candidates()).
/// The nation of the unit decides which national version of a rule is shown first.
/// GDScript sees no default arguments: pass every argument ("" = no nation; light_bg true, upper false as before).
/// </summary>
[GlobalClass]
public partial class RulesDB : RefCounted
{
	private static readonly string[] RuleFiles =
	{
		"res://data/rules/extra_rules.json",
		"res://data/rules/special_rules.json",
	};
	private const string ExtraFile = "extra_rules.json";

	/// <summary>Card name (normalised) -> name used in the PDF (normalised).</summary>
	private static readonly (string From, string To)[] Aliases =
	{
		("era", "era armour"),
		("advanced stabiliser", "advanced stabilisers"),
		("slat", "slat armour"),
	};
	private static readonly (string From, string To)[] Accents =
	{
		("é", "e"), ("è", "e"), ("ê", "e"), ("á", "a"), ("à", "a"), ("â", "a"), ("ü", "u"), ("ö", "o"), ("ä", "a"),
	};
	private static readonly Dictionary<string, string> NationLabels = new()
	{
		{ "EastGerman", "East German" }, { "WestGerman", "West German" },
	};

	private static bool _loaded;
	private static readonly GDict ByKey = new();      // String -> Array of Dictionary
	private static int _count;
	private static RegEx _reParen;
	private static RegEx _reNum;

	/// <summary>Loads the files again on next use (e.g. after you edited extra_rules.json).</summary>
	public static void forget_loaded() => _loaded = false;

	public static int count()
	{
		EnsureLoaded();
		return _count;
	}

	/// <summary>The name of every rule that has a description (one per rule, as the file spells it).</summary>
	public static Godot.Collections.Array<string> names()
	{
		EnsureLoaded();
		var outList = new Godot.Collections.Array<string>();
		foreach (Variant entries in ByKey.Values)
		{
			GArray list = entries.AsGodotArray();
			if (list.Count > 0)
				outList.Add(list[0].AsGodotDictionary()["name"].AsString());
		}
		return outList;
	}

	private static void EnsureLoaded()
	{
		if (_loaded)
			return;
		_loaded = true;
		ByKey.Clear();
		_count = 0;
		_reParen = RegEx.CreateFromString(@"\([^)]*\)");
		_reNum = RegEx.CreateFromString(@"\s[+\-]?\d+\+?$");
		foreach (string path in RuleFiles)
			LoadFile(path);
	}

	private static Variant Get(GDict d, string key, Variant fallback) => d.TryGetValue(key, out Variant v) ? v : fallback;

	private static void LoadFile(string path)
	{
		bool isExtra = path.EndsWith(ExtraFile);
		if (!FileAccess.FileExists(path))
		{
			if (!isExtra)
				GD.PushWarning($"Special rules file not found: {path} (create it with tools/extract_special_rules.py)");
			return;
		}
		Variant parsed = Json.ParseString(FileAccess.GetFileAsString(path));
		if (parsed.VariantType != Variant.Type.Dictionary || !parsed.AsGodotDictionary().ContainsKey("rules"))
		{
			GD.PushWarning($"Skipped {path}: no \"rules\" list");
			return;
		}
		GArray list = parsed.AsGodotDictionary()["rules"].AsGodotArray();
		foreach (Variant item in list)
		{
			if (item.VariantType != Variant.Type.Dictionary)
				continue;
			GDict d = item.AsGodotDictionary();
			string ruleName = Get(d, "name", "").AsString().StripEdges();
			string text = Get(d, "text", "").AsString().StripEdges();
			if (ruleName == "" || text == "")
				continue;
			string nation = Get(d, "nation", "").AsString();
			int page = (int)Get(d, "page", 0).AsDouble();
			var entry = new GDict
			{
				{ "name", ruleName },
				{ "nation", nation },
				{ "scope", Get(d, "scope", nation != "" ? "nation" : "general").AsString() },
				{ "category", Get(d, "category", "").AsString() },
				{ "page", page },
				{ "pages", Get(d, "pages", new GArray { page }) },
				{ "book", Get(d, "book", "").AsString() },
				{ "flavor", Get(d, "flavor", "").AsString() },
				{ "text", text },
				{ "short", Get(d, "short", "").AsString().StripEdges() },
				{ "extra", isExtra },
			};
			string k = make_key(ruleName);
			if (!ByKey.ContainsKey(k))
				ByKey[k] = new GArray();
			ByKey[k].AsGodotArray().Add(entry);
			_count++;
		}
	}

	// ------------------------------------------------------------------ names

	/// <summary>"Appliqué Armour" -> "applique armour", "Infra-Red (IR)" -> "infra-red".</summary>
	public static string make_key(string rule_name)
	{
		EnsureLoaded();
		string s = _reParen.Sub(rule_name, "", true).ToLowerInvariant();
		foreach (var (from, to) in Accents)
			s = s.Replace(from, to);
		return string.Join(" ", s.Split(" ", false)).StripEdges();
	}

	/// <summary>Every spelling worth trying for a card name, best first.</summary>
	public static Godot.Collections.Array<string> candidates(string rule_name)
	{
		string k = make_key(rule_name);
		var outList = new Godot.Collections.Array<string> { k };
		string generic = _reNum.Sub(k, " #");        // "assault +1", "assault 5+", "passengers 2" -> "... #"
		if (generic != k)
			outList.Add(generic);
		foreach (var (from, to) in Aliases)
			if (from == k)
				outList.Add(make_key(to));
		if (k.EndsWith("s"))
			outList.Add(k.TrimSuffix("s"));
		else
			outList.Add(k + "s");
		return outList;
	}

	// ------------------------------------------------------------------ look-ups

	private static GArray Hits(string rule_name)
	{
		foreach (string k in candidates(rule_name))
			if (ByKey.TryGetValue(k, out Variant v))
				return v.AsGodotArray();
		return new GArray();
	}

	/// <summary>All descriptions of a rule, the unit's own nation first, then the general rule. When neither exists,
	/// the versions other nations have are returned (the card may use a rule the PDF only prints for an ally).</summary>
	public static GArray find(string rule_name, string nation)
	{
		EnsureLoaded();
		GArray hits = Hits(rule_name);
		if (hits.Count == 0)
			return new GArray();
		var buckets = new List<GArray> { new(), new(), new(), new(), new() };   // own nation (yours, PDF), general (yours, PDF), other nations
		var others = new GArray();
		foreach (Variant item in hits)
		{
			GDict e = item.AsGodotDictionary();
			string n = e["nation"].AsString();
			int mine = e["extra"].AsBool() ? 0 : 1;
			if (n != "" && n == nation)
				buckets[mine].Add(e);
			else if (n == "")
				buckets[2 + mine].Add(e);
			else
				others.Add(e);
		}
		var outList = new GArray();
		foreach (GArray b in buckets)
			foreach (Variant e in b)
				outList.Add(e);
		if (outList.Count == 0)
			outList = others;
		return outList;
	}

	/// <summary>The text printed for a rule on the back of a card (CardFace): the rule's "short" text when its file
	/// has one (data/rules/extra_rules.json may give one), else its whole text; "" for an unknown rule.</summary>
	public static string card_text(string rule_name, string nation)
	{
		GArray entries = find(rule_name, nation);
		foreach (Variant e in entries)
			if (e.AsGodotDictionary()["short"].AsString() != "")
				return e.AsGodotDictionary()["short"].AsString();
		return entries.Count > 0 ? entries[0].AsGodotDictionary()["text"].AsString() : "";
	}

	private static int Rank(GDict e) => e["extra"].AsBool() ? 0 : (e["nation"].AsString() == "" ? 1 : 2);

	/// <summary>Every version of a rule (used by RuleLibrary): your own descriptions first, then the general rule,
	/// then the national versions by nation label. Unlike find(), versions of other nations are never left out.</summary>
	public static GArray versions(string rule_name)
	{
		EnsureLoaded();
		var hits = new List<GDict>();
		foreach (Variant v in Hits(rule_name))
			hits.Add(v.AsGodotDictionary());
		GdSort.SortCustom(hits, (a, b) =>
		{
			int ra = Rank(a), rb = Rank(b);
			if (ra != rb)
				return ra < rb;
			return string.CompareOrdinal(nation_label(a["nation"].AsString()), nation_label(b["nation"].AsString())) < 0;
		});
		var outList = new GArray();
		foreach (GDict d in hits)
			outList.Add(d);
		return outList;
	}

	/// <summary>Every rule name, sorted alphabetically (accents ignored).</summary>
	public static Godot.Collections.Array<string> sorted_names()
	{
		var list = names().ToList();
		GdSort.SortCustom(list, (a, b) => string.CompareOrdinal(make_key(a), make_key(b)) < 0);
		return new Godot.Collections.Array<string>(list);
	}

	/// <summary>The rule's name, nations and texts in lower case, for searching inside the descriptions.</summary>
	public static string search_text(string rule_name)
	{
		var parts = new List<string> { rule_name };
		foreach (Variant v in versions(rule_name))
		{
			GDict e = v.AsGodotDictionary();
			parts.Add(nation_label(e["nation"].AsString()));
			parts.Add(e["category"].AsString());
			parts.Add(e["flavor"].AsString());
			parts.Add(e["text"].AsString());
		}
		return string.Join(" ", parts).ToLowerInvariant();
	}

	/// <summary>"General" / the nations that have a version of the rule, e.g. "American, British".</summary>
	public static string nations_text(string rule_name)
	{
		var parts = new List<string>();
		foreach (Variant v in versions(rule_name))
		{
			GDict e = v.AsGodotDictionary();
			string s = e["extra"].AsBool() ? Lang.T("Your own")
					: (e["nation"].AsString() == "" ? Lang.T("General") : nation_label(e["nation"].AsString()));
			if (!parts.Contains(s))
				parts.Add(s);
		}
		return string.Join(", ", parts);
	}

	private const string Rule = "\n[color=#555555]__________________________________________[/color]\n\n";

	/// <summary>The rule library's text for a rule: every version, each with its source line.</summary>
	public static string library_bbcode(string rule_name)
	{
		GArray entries = versions(rule_name);
		if (entries.Count == 0)
			return describe_bbcode(rule_name, "");
		string t = $"[font_size=26][b]{Esc(entries[0].AsGodotDictionary()["name"].AsString())}[/b][/font_size]\n";
		if (entries.Count > 1)
			t += Lang.Fill(Lang.T("[color=#6b6b6b]%d versions: %s[/color]\n"), entries.Count, Esc(nations_text(rule_name)));
		for (int i = 0; i < entries.Count; i++)
		{
			GDict e = entries[i].AsGodotDictionary();
			t += i == 0 ? "\n" : Rule;
			if (entries.Count > 1)
			{
				string who = e["extra"].AsBool() ? Lang.T("Your own description") : (e["nation"].AsString() == ""
						? Lang.T("General rule") : nation_label(e["nation"].AsString()));
				t += $"[font_size=19][b]{Esc(who)}[/b][/font_size]\n";
			}
			t += $"[color=#6b6b6b]{Esc(source_line(e))}[/color]\n\n";
			if (e["flavor"].AsString() != "")
				t += $"[i][color=#5c5c5c]{Esc(e["flavor"].AsString())}[/color][/i]\n\n";
			t += Esc(e["text"].AsString()) + "\n";
		}
		return t;
	}

	public static bool has(string rule_name, string nation) => find(rule_name, nation).Count > 0;

	/// <summary>How a nation is shown, in the language of the program (lang/&lt;code&gt;.json translates the English
	/// labels).</summary>
	public static string nation_label(string nation)
	{
		if (NationLabels.TryGetValue(nation, out string label))
			return Lang.t(label);
		string added = NationDB.label(nation);      // a nation added in the program
		return Lang.t(added != "" ? added : nation);
	}

	// ------------------------------------------------------------------ BBCode

	private static string Esc(string s) => s.Replace("[", "[lb]");

	/// <summary>One clickable rule name. RichTextLabel.meta_clicked receives "rule|&lt;name&gt;|&lt;nation&gt;" (see
	/// RulePopup). `light_bg`: darker link colours for a white card; `upper`: show the name in capitals.</summary>
	public static string link(string rule_name, string nation, bool light_bg, bool upper)
	{
		string metaName = rule_name.Replace("[", "").Replace("]", "").Replace("|", "/");
		bool known = has(rule_name, nation);
		string colour = light_bg ? (known ? "#1b5fa8" : "#777777") : (known ? "#8ecbff" : "#b0b0b0");
		string shown = upper ? rule_name.ToUpperInvariant() : rule_name;
		return $"[url=rule|{metaName}|{nation}][color={colour}]{Esc(shown)}[/color][/url]";
	}

	public static string links(string[] rules, string nation, bool light_bg, bool upper) =>
			string.Join(", ", rules.Select(r => link(r, nation, light_bg, upper)));

	/// <summary>"Weapon rules: ... / Unit rules: ..." with every rule clickable (used by the battle panels).</summary>
	public static string summary_bbcode(UnitData u, WeaponData w)
	{
		var lines = new List<string>();
		if (w != null && w.rules.Length > 0)
			lines.Add($"[b]{Esc(w.weapon_name)}:[/b] {links(w.rules, u.nation, true, false)}");
		if (u.special_rules.Length > 0)
			lines.Add(Lang.Fill(Lang.T("[b]Unit rules:[/b] %s"), links(u.special_rules, u.nation, true, false)));
		if (lines.Count == 0)
			return Lang.T("[color=#6b6b6b]No special rules.[/color]");
		return string.Join("\n", lines) + Lang.T("\n[color=#6b6b6b]Click a rule to read it.[/color]");
	}

	public static string source_line(GDict e)
	{
		if (e["extra"].AsBool())
			return "Your own description (data/rules/extra_rules.json)";
		string s;
		if (e["scope"].AsString() == "general")
			s = Lang.Fill(Lang.T("General %s rule"), e["category"].AsString().ToLowerInvariant());
		else
			s = $"{nation_label(e["nation"].AsString())} rule";
		if (e["book"].AsString() != "")
			s += ", " + e["book"].AsString();
		var pages = new List<string>();
		foreach (Variant pg in e["pages"].AsGodotArray())
			pages.Add(((long)pg.AsDouble()).ToString(System.Globalization.CultureInfo.InvariantCulture));
		if (e["page"].AsInt32() > 0)
			s += Lang.Fill(Lang.T(" (Special Rules PDF, page%s %s)"), pages.Count > 1 ? "s" : "", string.Join(", ", pages));
		return s;
	}

	/// <summary>The whole rule pop-up text for a card name.</summary>
	public static string describe_bbcode(string rule_name, string nation)
	{
		GArray entries = find(rule_name, nation);
		if (entries.Count == 0)
			return $"[font_size=22][b]{Esc(rule_name)}[/b][/font_size]\n\n[color=#8a5a00]This rule has no description in the Special Rules PDF.[/color]\n\n"
					+ "It is probably a rule from a unit book that is not in that PDF. To read it here, add it to "
					+ "[b]data/rules/extra_rules.json[/b] (the note at the top of that file shows how).";
		string t = "";
		for (int i = 0; i < entries.Count; i++)
		{
			GDict e = entries[i].AsGodotDictionary();
			if (i > 0)
				t += Rule;
			t += $"[font_size=22][b]{Esc(e["name"].AsString())}[/b][/font_size]\n";
			t += $"[color=#6b6b6b]{Esc(source_line(e))}[/color]\n";
			if (make_key(e["name"].AsString()) != make_key(rule_name))
				t += Lang.Fill(Lang.T("[color=#6b6b6b]Printed on the card as \"%s\"[/color]\n"), Esc(rule_name));
			t += "\n";
			if (e["flavor"].AsString() != "")
				t += $"[i][color=#5c5c5c]{Esc(e["flavor"].AsString())}[/color][/i]\n\n";
			t += Esc(e["text"].AsString()) + "\n";
		}
		return t;
	}
}
