using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>Tanks, IFVs, APCs, self-propelled guns, armoured recon.</summary>
[GlobalClass]
public partial class ArmoredUnitData : UnitData
{
	public int armour_front { get; set; }
	public int armour_side { get; set; }
	public int armour_top { get; set; }
	/// <summary>
	/// Second armour types on one card (M1 / IPM1 Abrams): [{"name", "front", "side", "top", "rules"}]. `name` = the
	/// model it is for; `rules` = special armour rules it has on top of the card's. Others use armour_front / side / top.
	/// </summary>
	public GArray armour_variants { get; set; } = new();

	public ArmoredUnitData() => category = 0;

	/// <summary>The armour entry for a kind of model ({} = the card's own). Names match without case or extra spaces.</summary>
	public GDict armour_variant(string kind)
	{
		string k = norm_name(kind);
		if (k != "")
			foreach (Variant v in armour_variants)
				if (v.VariantType == Variant.Type.Dictionary && norm_name(Text(v.AsGodotDictionary(), "name")) == k)
					return v.AsGodotDictionary();
		return new GDict();
	}

	/// <summary>The rating of one facing ("front", "side", "top") for a kind of model.</summary>
	public int armour_of(string kind, string facing)
	{
		GDict v = armour_variant(kind);
		if (v.Count > 0 && v.ContainsKey(facing))
			return v[facing].AsInt32();
		return facing switch { "front" => armour_front, "side" => armour_side, "top" => armour_top, _ => 0 };
	}

	private static string Text(GDict d, string key) => d.ContainsKey(key) ? d[key].AsString() : "";

	private static int Number(GDict d, string key) => d.ContainsKey(key) ? d[key].AsInt32() : 0;

	/// <summary>The model names of every size row that is not a transport with its own card.</summary>
	private IEnumerable<string> RowNames() => options
			.SelectMany(o => o.composition.Select(v => v.AsGodotDictionary()))
			.Where(item => Text(item, "unit_id") == "" && Text(item, "name") != "")
			.Select(item => Text(item, "name"));

	/// <summary>Name of the models that use the card's own armour.</summary>
	public string main_armour_name() => RowNames().FirstOrDefault(n => armour_variant(n).Count == 0) ?? display_name;

	/// <summary>False when every model of every size is an armour variant: the card's own ratings are never used.</summary>
	public bool uses_main_armour()
	{
		if (armour_variants.Count == 0)
			return true;
		List<string> rows = RowNames().ToList();
		return rows.Count == 0 || rows.Any(n => armour_variant(n).Count == 0);
	}

	/// <summary>The armour types of a card: [{"name", "front", "side", "top", "rules", "short"}], the card's own first.</summary>
	public static GArray armour_rows(UnitData u)
	{
		var result = new GArray();
		if (u is not ArmoredUnitData a)
			return result;
		var rows = new List<GDict>();
		if (a.uses_main_armour())
			rows.Add(Row(a.main_armour_name(), a.armour_front, a.armour_side, a.armour_top, new GArray()));
		foreach (Variant v in a.armour_variants)
		{
			GDict d = v.AsGodotDictionary();
			GArray rules = !d.ContainsKey("rules") ? new GArray()
					: d["rules"].VariantType == Variant.Type.Array ? d["rules"].AsGodotArray().Duplicate()
					: new GArray(d["rules"].AsStringArray().Select(r => (Variant)r));
			rows.Add(Row(Text(d, "name"), Number(d, "front"), Number(d, "side"), Number(d, "top"), rules));
		}
		GArray shorts = short_names(new GArray(rows.Select(r => r["name"])));
		for (int i = 0; i < rows.Count; i++)
		{
			rows[i]["short"] = shorts[i];
			result.Add(rows[i]);
		}
		return result;
	}

	private static GDict Row(string name, int front, int side, int top, GArray rules) =>
			new() { { "name", name }, { "front", front }, { "side", side }, { "top", top }, { "rules", rules } };

	/// <summary>
	/// The three cells of the armour table: [front, side, top], each a line per armour type; with two or more types
	/// the front lines start with the short name ("M1 18", "IPM1 19").
	/// </summary>
	public static GArray armour_columns(UnitData u)
	{
		List<GDict> rows = armour_rows(u).Select(v => v.AsGodotDictionary()).ToList();
		string[] front = rows.Select(r => rows.Count > 1 ? $"{r["short"].AsString()} {r["front"].AsInt32()}" : $"{r["front"].AsInt32()}").ToArray();
		string[] side = rows.Select(r => $"{r["side"].AsInt32()}").ToArray();
		string[] top = rows.Select(r => $"{r["top"].AsInt32()}").ToArray();
		return new GArray { front, side, top };
	}

	/// <summary>"IPM1: ERA" lines for armour types with extra armour rules ("" when none).</summary>
	public static string armour_rules_note(UnitData u)
	{
		List<GDict> rows = armour_rows(u).Select(v => v.AsGodotDictionary()).ToList();
		return string.Join("\n", rows.Where(r => r["rules"].AsGodotArray().Count > 0).Select(r =>
				$"{r[rows.Count > 1 ? "short" : "name"].AsString()}: {string.Join(", ", r["rules"].AsGodotArray().Select(x => x.AsString()))}"));
	}

	/// <summary>
	/// Names shortened like the force builder's armour table: words every name shares are dropped, except each name's
	/// first word and numbers ("M1 Abrams", "IPM1 Abrams" -> "M1", "IPM1").
	/// </summary>
	public static GArray short_names(GArray names)
	{
		List<string[]> words = names.Select(n => n.AsString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
		var common = new HashSet<string>(words.Count > 0 ? words[0] : Array.Empty<string>());
		foreach (string[] w in words.Skip(1))
			common.IntersectWith(w);
		return new GArray(words.Select(w => (Variant)string.Join(" ", w.Where((word, j) =>
				j == 0 || !common.Contains(word) || int.TryParse(word, out _) || names.Count < 2))));
	}

	/// <summary>Lower case, single spaces.</summary>
	public static string norm_name(string s) =>
			string.Join(" ", s.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
