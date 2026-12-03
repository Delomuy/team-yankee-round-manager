using Godot;

/// <summary>
/// The parts of the program that are still GDScript, for the C# classes: the autoloads and the static script
/// classes (their functions are called through the script resource).
/// </summary>
internal static class GdApi
{
	public static Node Autoload(string name) => ((SceneTree)Engine.GetMainLoop()).Root.GetNode(name);

	public static GDScript Script(string path) => GD.Load<GDScript>(path);



	/// <summary>The card with this id (null when the unit data has none).</summary>
	public static UnitData Unit(string id) =>
			UnitDatabase.Instance.get_unit(new StringName(id));

	public static bool Setting(string getter) => getter switch
	{
		"manual_dice" => global::AppSettings.manual_dice(),
		"limit_units" => global::AppSettings.limit_units(),
		"use_formations" => global::AppSettings.use_formations(),
		_ => throw new System.ArgumentException(getter),
	};

	public static FormationData Formation(string id) => global::FormationDB.get_formation(id);
}
