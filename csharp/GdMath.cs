using System;
using System.Globalization;

namespace TYHelper;

/// <summary>GDScript's rounding where it differs from .NET's, so ported code gives the same results.</summary>
internal static class GdMath
{
	/// <summary>GDScript round(): a half goes away from zero.</summary>
	public static int Round(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

	/// <summary>GDScript "%.Nf" % v.</summary>
	public static string Fixed(double v, int decimals) =>
			Math.Round(v, decimals, MidpointRounding.AwayFromZero).ToString("F" + decimals, CultureInfo.InvariantCulture);

	/// <summary>GDScript String.naturalnocasecmp_to (Godot's C# has none): -1, 0 or 1; "Unit 2" before "Unit 10",
	/// any case. Follows Godot's core/string/ustring.cpp (leading dots, digit runs compared by length then digits).</summary>
	public static int NaturalNoCaseCompare(string a, string b)
	{
		int i = 0, j = 0;
		while ((i < a.Length && a[i] == '.') || (j < b.Length && b[j] == '.'))
		{
			if (i >= a.Length || a[i++] != '.')
				return 1;
			if (j >= b.Length || b[j++] != '.')
				return -1;
			if (j >= b.Length)
				return 1;
			if (i >= a.Length)
				return -1;
		}
		while (i < a.Length)
		{
			if (j >= b.Length)
				return 1;
			if (char.IsAsciiDigit(a[i]))
			{
				if (!char.IsAsciiDigit(b[j]))
					return -1;
				int aStart = i, bStart = j;
				while (i < a.Length && char.IsAsciiDigit(a[i]))
					i++;
				while (j < b.Length && char.IsAsciiDigit(b[j]))
					j++;
				while (aStart < i && a[aStart] == '0')
					aStart++;
				while (bStart < j && b[bStart] == '0')
					bStart++;
				int aSize = i - aStart, bSize = j - bStart;
				if (aSize != bSize)
					return aSize < bSize ? -1 : 1;
				for (; aStart < i && bStart < j; aStart++, bStart++)
					if (a[aStart] != b[bStart])
						return a[aStart] < b[bStart] ? -1 : 1;
			}
			else if (char.IsAsciiDigit(b[j]))
				return 1;
			else
			{
				char x = char.ToUpperInvariant(a[i]), y = char.ToUpperInvariant(b[j]);
				if (x != y)
					return x < y ? -1 : 1;
				i++;
				j++;
			}
		}
		return j < b.Length ? -1 : 0;
	}
}
