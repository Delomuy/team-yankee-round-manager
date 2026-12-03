using System.Collections.Generic;
using System.Linq;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Where in the program's code is a special rule applied? Scans every script under res://scripts and every C# file
/// under res://csharp (where most rules are applied since the C# port) for text in quotes that is a rule name ("HEAT",
/// "Advanced Stabiliser", "Passengers N" ...; matched like RulesDB.candidates, so card spellings and PDF spellings
/// meet; all-lower-case texts are skipped, they are dictionary keys or searches) and remembers file, line, function and
/// the line of code. Used by RuleLibrary.
///
/// Exported builds may hold the scripts only as compiled tokens, so a scan run from the editor also writes its result
/// to data/rules/rule_code_refs.json (only when it changed) and a build that cannot read its scripts reads that file.
/// </summary>
[GlobalClass]
public partial class RuleCode : RefCounted
{
	private const string ScriptDir = "res://scripts";
	private const string CsharpDir = "res://csharp";
	private const string CacheFile = "res://data/rules/rule_code_refs.json";
	/// <summary>Files whose places are listed as tests (they check the rule, they do not apply it in a battle).</summary>
	private static readonly string[] TestPaths =
			{ "res://scripts/tests/", "res://csharp/rules/RuleTests.cs", "res://csharp/data/TestUnits.cs" };
	private const int MaxCode = 110;      // longest line of code shown

	private static bool _loaded;
	private static GDict _refs = new();     // rule name (as RulesDB.names spells it) -> Array of Dictionary

	/// <summary>Every place the code names the rule: [{path, line, func, code, test}], in file order. Empty = only
	/// described.</summary>
	public static GArray refs(string rule_name)
	{
		EnsureLoaded();
		return _refs.TryGetValue(rule_name, out Variant v) ? v.AsGodotArray() : new GArray();
	}

	/// <summary>How many places of the code (tests left out) name the rule.</summary>
	public static int use_count(string rule_name) => refs(rule_name).Count(r => !r.AsGodotDictionary()["test"].AsBool());

	/// <summary>"csharp/rules/CombatRolls.cs:144" (what a click on a place copies).</summary>
	public static string ref_text(GDict r) =>
			$"{r["path"].AsString().TrimPrefix("res://")}:{(long)r["line"].AsDouble()}";

	/// <summary>Scans again (forget_loaded, not reload: see CLAUDE.md).</summary>
	public static void forget_loaded() => _loaded = false;

	private static void EnsureLoaded()
	{
		if (_loaded)
			return;
		_loaded = true;
		var files = new Godot.Collections.Array<string>();
		Collect(ScriptDir, files);
		Collect(CsharpDir, files);
		if (files.Count == 0)
		{
			_refs = ReadCache();
			return;
		}
		_refs = scan(files);
		if (OS.HasFeature("editor"))
			WriteCache(_refs);
	}

	private static void Collect(string dir, Godot.Collections.Array<string> outList)
	{
		using DirAccess d = DirAccess.Open(dir);
		if (d == null)
			return;
		foreach (string sub in d.GetDirectories())
			Collect(dir.PathJoin(sub), outList);
		foreach (string f in d.GetFiles())
			if (f.EndsWith(".gd") || f.EndsWith(".cs"))
				outList.Add(dir.PathJoin(f));
	}

	/// <summary>Number of characters as GDScript counts them (code points).</summary>
	private static int Len(string s) => s.Any(char.IsSurrogate) ? s.EnumerateRunes().Count() : s.Length;

	private static string Cut(string s, int n)
	{
		if (!s.Any(char.IsSurrogate))
			return s.Substring(0, n);
		return string.Concat(s.EnumerateRunes().Take(n).Select(r => r.ToString()));
	}

	/// <summary>Scans the given script files (public for the smoke test). Sorts `files` in place.</summary>
	public static GDict scan(Godot.Collections.Array<string> files)
	{
		var byKey = new Dictionary<string, string>();          // RulesDB key -> rule name
		foreach (string n in RulesDB.names())
			byKey[RulesDB.make_key(n)] = n;
		RegEx reStr = RegEx.CreateFromString("\"((?:[^\"\\\\\\n]|\\\\.)*)\"");
		RegEx reFunc = RegEx.CreateFromString("^\\s*(?:static\\s+)?func\\s+([A-Za-z0-9_]+)");
		RegEx reClass = RegEx.CreateFromString("^class_name\\s+([A-Za-z0-9_]+)");
		// C#: a method line ("public static async Task<GDict> FireModels(") and a class line ("public partial class X")
		RegEx reCsFunc = RegEx.CreateFromString("^\\s*(?:(?:public|private|internal|protected|static|async|override|partial)\\s+)+[A-Za-z0-9_<>\\[\\],. ]+?\\s+([A-Za-z0-9_]+)\\s*\\(");
		RegEx reCsClass = RegEx.CreateFromString("\\bclass\\s+([A-Za-z0-9_]+)");
		var outDict = new GDict();
		files.Sort();
		foreach (string path in files)
		{
			string text = FileAccess.GetFileAsString(path);
			if (text == "")
				continue;
			string cls = path.GetFile().GetBaseName();
			string fn = "";
			bool isTest = TestPaths.Any(p => path.StartsWith(p, System.StringComparison.Ordinal));
			bool cs = path.EndsWith(".cs");
			string[] lines = text.Split("\n");
			for (int i = 0; i < lines.Length; i++)
			{
				string line = lines[i].TrimSuffix("\r");      // files saved with Windows line ends
				if (cs)
				{
					if (line.StripEdges().StartsWith("//", System.StringComparison.Ordinal))
						continue;
					RegExMatch cm = reCsClass.Search(line);
					if (cm != null && !line.Contains('('))
						cls = cm.GetString(1);
					cm = reCsFunc.Search(line);
					if (cm != null)
						fn = cm.GetString(1);
				}
				else
				{
					RegExMatch m = reClass.Search(line);
					if (m != null)
						cls = m.GetString(1);
					m = reFunc.Search(line);
					if (m != null)
						fn = m.GetString(1);
					else if (line.StripEdges() != "" && !line.StartsWith('\t') && !line.StartsWith(' ') && !line.StartsWith('#'))
						fn = "";                      // back at the top of the file (a const / var)
					if (line.StripEdges().StartsWith('#'))
						continue;
				}
				var seen = new HashSet<string>();
				foreach (RegExMatch sm in reStr.SearchAll(line))
				{
					string lit = sm.GetString(1).StripEdges();
					int len = Len(lit);
					if (len < 2 || len > 40 || lit == lit.ToLowerInvariant())
						continue;                     // rule names are capitalised; "smoke" / "heat" are keys and searches
					foreach (string c in RulesDB.candidates(lit))
					{
						if (!byKey.TryGetValue(c, out string rule))
							continue;
						if (!seen.Add(rule))
							break;
						string code = line.StripEdges();
						if (Len(code) > MaxCode)
							code = Cut(code, MaxCode - 3) + "...";
						if (!outDict.ContainsKey(rule))
							outDict[rule] = new GArray();
						outDict[rule].AsGodotArray().Add(new GDict
						{
							{ "path", path }, { "line", i + 1 }, { "func", fn != "" ? $"{cls}.{fn}()" : cls },
							{ "code", code }, { "test", isTest },
						});
						break;
					}
				}
			}
		}
		return outDict;
	}

	private static GDict ReadCache()
	{
		if (!FileAccess.FileExists(CacheFile))
			return new GDict();
		Variant parsed = Json.ParseString(FileAccess.GetFileAsString(CacheFile));
		if (parsed.VariantType != Variant.Type.Dictionary)
			return new GDict();
		GDict d = parsed.AsGodotDictionary();
		if (!d.TryGetValue("refs", out Variant refsV) || refsV.VariantType != Variant.Type.Dictionary)
			return new GDict();
		GDict outDict = refsV.AsGodotDictionary();
		foreach (Variant list in outDict.Values)
			foreach (Variant r in list.AsGodotArray())
			{
				GDict rd = r.AsGodotDictionary();
				rd["line"] = (long)rd["line"].AsDouble();
			}
		return outDict;
	}

	private static void WriteCache(GDict refsByRule)
	{
		var data = new GDict
		{
			{ "_help", "Made by RuleCode (csharp/rules/RuleCode.cs) when the program runs from the editor: "
					+ "where the code names each special rule. Read only by exported builds; do not edit." },
			{ "refs", refsByRule },
		};
		string text = Json.Stringify(data, "\t", true);
		if (FileAccess.FileExists(CacheFile) && FileAccess.GetFileAsString(CacheFile) == text)
			return;
		using FileAccess f = FileAccess.Open(CacheFile, FileAccess.ModeFlags.Write);
		f?.StoreString(text);
	}
}
