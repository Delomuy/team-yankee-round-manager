using System;

namespace TYHelper;

/// <summary>GDScript's String.get_extension / get_basename / strip_edges, which Godot's C# versions do not match for names without
/// a dot or starting with one.</summary>
internal static class GdPath
{
	private static int LastSep(string s) => Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));

	/// <summary>GDScript strip_edges(): drops characters up to code 32 at both ends.</summary>
	public static string Strip(string s)
	{
		int a = 0, b = s.Length;
		while (a < b && s[a] <= 32)
			a++;
		while (b > a && s[b - 1] <= 32)
			b--;
		return s[a..b];
	}

	/// <summary>GDScript get_extension(): "" when there is no dot after the last folder separator.</summary>
	public static string Ext(string s)
	{
		int pos = s.LastIndexOf('.');
		if (pos < 0 || pos < LastSep(s))
			return "";
		return s[(pos + 1)..];
	}

	/// <summary>GDScript get_basename(): everything before the last dot (the whole text without one).</summary>
	public static string Base(string s)
	{
		int pos = s.LastIndexOf('.');
		if (pos < 0 || pos < LastSep(s))
			return s;
		return s[..pos];
	}
}
