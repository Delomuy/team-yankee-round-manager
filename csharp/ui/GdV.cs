using Godot;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// GDScript's `str(d.get(key, fallback))` / `d.get(key, fallback)` on Godot dictionaries, for the screens ported from
/// GDScript (their data stays in Godot dictionaries that the smoke test reads).
/// </summary>
internal static class GdV
{
	public static string Str(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.ToString() : "";

	public static string Str(GDict d, string key, string fallback) => d.TryGetValue(key, out Variant v) ? v.ToString() : fallback;

	public static Variant Get(GDict d, string key, Variant fallback) => d.TryGetValue(key, out Variant v) ? v : fallback;
}
