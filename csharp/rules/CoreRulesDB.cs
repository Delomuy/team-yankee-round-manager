using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The core rules of the game (Rule library section): data/rules/core_rules.json = the rulebook pages the program has
/// (relevant docs/Rules.txt) and the Quick Reference, written out in plain words. Chapters hold topics, topics may
/// hold sub-topics. Every node gets an id made from its path ("shooting/saves/armour-save"). No UI.
/// </summary>
[GlobalClass]
public partial class CoreRulesDB : RefCounted
{
	private const string File = "res://data/rules/core_rules.json";

	private static bool _loaded;
	private static GArray _chapters = new();         // nodes: {id, name, text, page, source, applied, path, children}
	private static GDict _byId = new();              // id -> node
	private static string _source = "";

	/// <summary>Reads the file again on next use (named so it never clashes with Script.reload(), see CLAUDE.md).</summary>
	public static void forget_loaded() => _loaded = false;

	private static void EnsureLoaded()
	{
		if (_loaded)
			return;
		_loaded = true;
		_chapters = new GArray();
		_byId = new GDict();
		if (!FileAccess.FileExists(File))
		{
			GD.PushWarning($"Core rules file not found: {File}");
			return;
		}
		Variant data = Json.ParseString(FileAccess.GetFileAsString(File));
		if (data.VariantType != Variant.Type.Dictionary)
		{
			GD.PushWarning($"Core rules file is not valid JSON: {File}");
			return;
		}
		GDict d = data.AsGodotDictionary();
		_source = d.TryGetValue("source", out Variant s) ? s.AsString() : "";
		if (d.TryGetValue("chapters", out Variant chapters))
			foreach (Variant c in chapters.AsGodotArray())
				if (c.VariantType == Variant.Type.Dictionary)
					_chapters.Add(Make(c.AsGodotDictionary(), "", new GArray()));
	}

	private static Variant Get(GDict d, string key, Variant fallback) => d.TryGetValue(key, out Variant v) ? v : fallback;

	private static GDict Make(GDict d, string parentId, GArray parentPath)
	{
		string title = Get(d, "name", "?").AsString();
		string id = parentId == "" ? slug(title) : parentId + "/" + slug(title);
		while (_byId.ContainsKey(id))
			id += "-2";
		GArray path = parentPath.Duplicate();
		path.Add(title);
		Variant table = Get(d, "table", new GDict());
		var node = new GDict
		{
			{ "id", id }, { "name", title }, { "text", Get(d, "text", "").AsString() },
			{ "page", (int)Get(d, "page", 0).AsDouble() },
			{ "source", Get(d, "source", "rulebook").AsString() }, { "applied", Get(d, "applied", false).AsBool() },
			{ "path", path }, { "children", new GArray() },
			{ "table", table.VariantType == Variant.Type.Dictionary ? table : new GDict() },
		};
		_byId[id] = node;
		if (d.TryGetValue("children", out Variant children))
			foreach (Variant c in children.AsGodotArray())
				if (c.VariantType == Variant.Type.Dictionary)
					node["children"].AsGodotArray().Add(Make(c.AsGodotDictionary(), id, path));
		return node;
	}

	/// <summary>"Roll to hit" -> "roll-to-hit".</summary>
	public static string slug(string s)
	{
		var sb = new System.Text.StringBuilder();
		foreach (char ch in s.ToLowerInvariant())
			sb.Append((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') ? ch : '-');
		string outText = sb.ToString();
		while (outText.Contains("--"))
			outText = outText.Replace("--", "-");
		return outText.TrimPrefix("-").TrimSuffix("-");
	}

	/// <summary>The chapters (each a node with "children").</summary>
	public static GArray chapters()
	{
		EnsureLoaded();
		return _chapters;
	}

	/// <summary>One node by id; {} when unknown.</summary>
	public static GDict get_topic(string id)
	{
		EnsureLoaded();
		return _byId.TryGetValue(id, out Variant n) ? n.AsGodotDictionary() : new GDict();
	}

	/// <summary>Every node (chapters too), in book order.</summary>
	public static GArray all_topics()
	{
		EnsureLoaded();
		var outList = new GArray();
		foreach (Variant c in _chapters)
			Collect(c.AsGodotDictionary(), outList);
		return outList;
	}

	private static void Collect(GDict n, GArray outList)
	{
		outList.Add(n);
		foreach (Variant c in n["children"].AsGodotArray())
			Collect(c.AsGodotDictionary(), outList);
	}

	public static int count()
	{
		EnsureLoaded();
		return _byId.Count;
	}

	/// <summary>What the rules came from (the file's "source").</summary>
	public static string source()
	{
		EnsureLoaded();
		return _source;
	}

	/// <summary>Name and text in lower case, for searching inside the rules.</summary>
	public static string search_text(string id)
	{
		GDict n = get_topic(id);
		if (n.Count == 0)
			return "";
		string s = n["name"].AsString() + " " + n["text"].AsString();
		GDict table = n["table"].AsGodotDictionary();
		if (table.TryGetValue("rows", out Variant rows))
			foreach (Variant row in rows.AsGodotArray())
				foreach (Variant cell in row.AsGodotArray())
					s += " " + cell.AsString();
		return s.ToLowerInvariant();
	}

	/// <summary>"Rulebook, page 34" / "Quick Reference (page 57)".</summary>
	public static string source_line(GDict n)
	{
		bool quick = Get(n, "source", "").AsString() == "quick reference";
		if ((int)Get(n, "page", 0).AsDouble() <= 0)
			return quick ? Lang.T("Quick Reference") : Lang.T("Rulebook");
		return Lang.Fill(quick ? Lang.T("Quick Reference (page %d)") : Lang.T("Rulebook, page %d"), (int)n["page"].AsDouble());
	}

	private static string Esc(string s) => s.Replace("[", "[lb]");

	/// <summary>A topic as BBCode: path, title, source, whether the program plays it, the text. Sub-topics are added by
	/// the caller.</summary>
	public static string topic_bbcode(string id)
	{
		GDict n = get_topic(id);
		if (n.Count == 0)
			return Lang.T("Unknown rule.");
		GArray path = n["path"].AsGodotArray();
		string t = "";
		if (path.Count > 1)
		{
			var parts = new List<string>();
			for (int i = 0; i < path.Count - 1; i++)
				parts.Add(path[i].AsString());
			t += $"[color=#6b6b6b]{Esc(string.Join(" > ", parts))}[/color]\n";
		}
		t += $"[font_size=26][b]{Esc(n["name"].AsString())}[/b][/font_size]\n";
		string text = n["text"].AsString();
		if (text != "" || n["page"].AsInt32() > 0)
			t += $"[color=#6b6b6b]{Esc(source_line(n))}[/color]";
		if (text != "")
			t += "   " + (n["applied"].AsBool() ? $"[color=#2e7d32]{Lang.T("Played by the program")}[/color]"
					: $"[color=#8a5a00]{Lang.T("Not played by the program: the players apply it")}[/color]");
		t += "\n\n";
		if (text != "")
			t += Esc(text) + "\n";
		if (n["table"].AsGodotDictionary().Count > 0)
			t += "\n" + table_bbcode(n["table"].AsGodotDictionary());
		return t;
	}

	/// <summary>A topic's "table" ({columns, rows}) as a BBCode table: brown heading row, parchment rows in two shades.
	/// The first column (the name) is bold. Optional "widths" = relative column widths, else the last column gets the
	/// most.</summary>
	public static string table_bbcode(GDict table)
	{
		GArray cols = Get(table, "columns", new GArray()).AsGodotArray();
		if (cols.Count == 0)
			return "";
		GArray widths = Get(table, "widths", new GArray()).AsGodotArray();
		string t = $"[table={cols.Count}]";
		for (int i = 0; i < cols.Count; i++)
		{
			int ratio = i < widths.Count ? (int)widths[i].AsDouble() : (i == cols.Count - 1 ? 3 : (i <= 1 ? 2 : 1));
			t += $"[cell expand={ratio} bg=#6b2f1a padding=6,4,6,4][color=#ffffff][b]{Esc(Lang.t(cols[i].AsString()))}[/b][/color][/cell]";
		}
		int r = 0;
		foreach (Variant rowV in Get(table, "rows", new GArray()).AsGodotArray())
		{
			GArray row = rowV.AsGodotArray();
			string bg = r % 2 == 0 ? "#efe6d2" : "#e2d5b8";
			for (int i = 0; i < cols.Count; i++)
			{
				string cell = i < row.Count ? Esc(row[i].AsString()) : "";
				t += $"[cell bg={bg} padding=6,3,6,3]{(i == 0 ? $"[b]{cell}[/b]" : cell)}[/cell]";
			}
			r++;
		}
		return t + "[/table]\n";
	}
}
