using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The language of the program. One file per language in res://lang (and user://lang, for languages added to an
/// exported program): &lt;code&gt;.json =
///   {"code": "es", "name": "Español", "strings": {"Cards": "Cartas", "Settings": "Ajustes", ...}}
/// The keys are the English texts of the program, exactly as written in the code. apply() turns the file into a Godot
/// Translation, so every Label, Button, tick box, drop-down entry, tooltip and window title whose text is a key is
/// shown translated, also after switching language while the program runs. Texts made with "%" in the code are
/// translated where the code calls tr(); a text with no entry stays English. lang/en.json lists every key (it is the
/// template for a new language; refresh it with python tools/lang_strings.py).
///
/// GDScript calls `Lang.t(...)`, `Lang.apply(...)` ...; C# calls `Lang.T("...")` (write the English text as a literal
/// there: tools/lang_strings.py collects it) and `Lang.Fill(format, values)` for GDScript-style placeholders.
/// </summary>
[GlobalClass]
public partial class Lang : RefCounted
{
	private const string Dir = "res://lang";
	private const string UserDir = "user://lang";
	private const string Default = "en";

	private static Translation _current;
	private static string _code = Default;

	private static readonly Regex Placeholder = new(@"%%|%(?<plus>\+)?(?:\.(?<digits>\d))?(?<kind>[sdf])");

	/// <summary>Every language file: [{"code", "name"}], English first, then by name.</summary>
	public static GArray available()
	{
		var byCode = new GDict();
		foreach (string dir in new[] { Dir, UserDir })
		{
			if (!DirAccess.DirExistsAbsolute(dir))
				continue;
			foreach (string file in DirAccess.GetFilesAt(dir))
			{
				if (!file.EndsWith(".json"))
					continue;
				GDict d = Read(dir.PathJoin(file));
				string code = d.TryGetValue("code", out Variant c) ? c.AsString() : file.GetBaseName();
				if (code != "")
					byCode[code] = new GDict { { "code", code }, { "name", d.TryGetValue("name", out Variant n) ? n.AsString() : code } };
			}
		}
		if (!byCode.ContainsKey(Default))
			byCode[Default] = new GDict { { "code", Default }, { "name", "English" } };
		var list = new System.Collections.Generic.List<GDict>();
		foreach (Variant v in byCode.Values)
			list.Add(v.AsGodotDictionary());
		GdSort.SortCustom(list, (a, b) =>
		{
			if (a["code"].AsString() == Default || b["code"].AsString() == Default)
				return a["code"].AsString() == Default;
			return GdMath.NaturalNoCaseCompare(a["name"].AsString(), b["name"].AsString()) < 0;
		});
		var outList = new GArray();
		foreach (GDict d in list)
			outList.Add(d);
		return outList;
	}

	/// <summary>The text in the current language (the English text when there is no translation). GDScript:
	/// Lang.t("from %d pts") % pts.</summary>
	public static string t(string text) => TranslationServer.Translate(text).ToString();

	/// <summary>The text in the current language, from C#. Write the English text as a literal here: tools/lang_strings.py
	/// collects it.</summary>
	public static string T(string text) => TranslationServer.Translate(text).ToString();

	/// <summary>Fills GDScript-style placeholders (%s, %d, %+d, %.1f, %%) in order, as `format % values` does.</summary>
	public static string Fill(string format, params object[] values)
	{
		int next = 0;
		return Placeholder.Replace(format, m =>
		{
			if (m.Value == "%%")
				return "%";
			object value = values[next++];
			string text = m.Groups["kind"].Value switch
			{
				"d" => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
				"f" => GdMath.Fixed(Convert.ToDouble(value, CultureInfo.InvariantCulture),
						m.Groups["digits"].Success ? int.Parse(m.Groups["digits"].Value, CultureInfo.InvariantCulture) : 6),
				_ => Convert.ToString(value, CultureInfo.InvariantCulture),
			};
			return m.Groups["plus"].Success && !text.StartsWith('-') ? "+" + text : text;
		});
	}

	/// <summary>The language in use ("en", "es" ...).</summary>
	public static string current() => _code;

	/// <summary>Switches the program to a language (its code). English, or a code without a file, shows the English
	/// texts. Returns how many texts the language file translates.</summary>
	public static int apply(string code)
	{
		if (_current != null)
		{
			TranslationServer.RemoveTranslation(_current);
			_current = null;
		}
		_code = code != "" ? code : Default;
		int count = 0;
		if (_code != Default)
		{
			GDict strings = strings_of(_code);
			var tr = new Translation { Locale = _code };
			foreach (var (key, value) in strings)
			{
				string text = value.AsString();
				string k = key.AsString();
				if (text != "" && text != k)
				{
					tr.AddMessage(new StringName(k), new StringName(text));
					count++;
				}
			}
			TranslationServer.AddTranslation(tr);
			_current = tr;
		}
		TranslationServer.SetLocale(_code);
		return count;
	}

	/// <summary>The "strings" of a language file (user://lang wins over res://lang).</summary>
	public static GDict strings_of(string code)
	{
		foreach (string dir in new[] { UserDir, Dir })
		{
			string path = dir.PathJoin(code + ".json");
			if (FileAccess.FileExists(path))
			{
				GDict d = Read(path);
				if (d.TryGetValue("strings", out Variant s))
					return s.VariantType == Variant.Type.Dictionary ? s.AsGodotDictionary() : new GDict();
				return new GDict();
			}
		}
		return new GDict();
	}

	private static GDict Read(string path)
	{
		Variant parsed = Json.ParseString(FileAccess.GetFileAsString(path));
		if (parsed.VariantType != Variant.Type.Dictionary)
		{
			GD.PushWarning($"Language file {path} is not valid JSON");
			return new GDict();
		}
		return parsed.AsGodotDictionary();
	}
}
