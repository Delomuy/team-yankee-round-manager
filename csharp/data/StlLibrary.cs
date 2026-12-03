using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The user's own STL files for 3D printing (folder "STL for Team Yankee", organised by nation), described by its
/// stl_library.json (made by tools/build_stl_library.py): kits = model sets with their parts in groups (Hull, Turret,
/// Gun, Extras), vehicles = Team Yankee model names (the cards' size compositions) -> the kits that can make them, with
/// the parts picked by default. PrintExport prefers these files to the card's own 3D model (user request
/// 2026-11-28); StlChoiceDialog lets the user choose the kit and parts, remembered per vehicle in user://stl_choices.json.
/// Files: binary or text STL, millimetres at 1:100 after the kit's "scale", "up" = the axis that is up in the file.
/// GDScript cannot read C# constants: library_file() / folder_name().
/// </summary>
[GlobalClass]
public partial class StlLibrary : RefCounted
{
	public const string LibraryFile = "stl_library.json";
	public const string FolderName = "STL for Team Yankee";
	private const string ChoicesFile = "user://stl_choices.json";
	private const string SettingsFile = "user://stl_library.cfg";

	private static GDict _lib = new();
	private static string _loadedFrom = "";
	private static GDict _choices = new();
	private static bool _choicesLoaded;

	public static string library_file() => LibraryFile;

	public static string folder_name() => FolderName;

	/// <summary>The STL folder: the one chosen in the export window, else "STL for Team Yankee" beside the project
	/// (editor) or beside / above the program. "" = not found.</summary>
	public static string folder()
	{
		var cfg = new ConfigFile();
		if (cfg.Load(SettingsFile) == Error.Ok)
		{
			string own = cfg.GetValue("stl", "folder", "").AsString();
			if (own != "" && FileAccess.FileExists(own.PathJoin(LibraryFile)))
				return own;
		}
		foreach (string d in candidates())
			if (FileAccess.FileExists(d.PathJoin(LibraryFile)))
				return d;
		return "";
	}

	public static string[] candidates()
	{
		string project = ProjectSettings.GlobalizePath("res://").TrimEnd('/');
		string exe = OS.GetExecutablePath().GetBaseDir();
		var result = new string[4];
		string[] bases = { project.GetBaseDir(), project, exe, exe.GetBaseDir() };
		for (int i = 0; i < bases.Length; i++)
			result[i] = bases[i].PathJoin(FolderName);
		return result;
	}

	public static void set_folder(string path)
	{
		var cfg = new ConfigFile();
		cfg.Load(SettingsFile);
		cfg.SetValue("stl", "folder", path);
		cfg.Save(SettingsFile);
		forget();
	}

	public static void forget()
	{
		_lib = new GDict();
		_loadedFrom = "";
	}

	/// <summary>The library ({} = no folder / unreadable file).</summary>
	public static GDict library()
	{
		string dir = folder();
		if (dir == "")
			return new GDict();
		if (dir != _loadedFrom)
		{
			Variant data = Json.ParseString(FileAccess.GetFileAsString(dir.PathJoin(LibraryFile)));
			_lib = data.VariantType == Variant.Type.Dictionary && data.AsGodotDictionary().ContainsKey("kits")
					? data.AsGodotDictionary() : new GDict();
			_loadedFrom = dir;
		}
		return _lib;
	}

	private static GDict Section(string name) =>
			library().TryGetValue(name, out Variant v) ? v.AsGodotDictionary() : new GDict();

	public static GDict kit(string id) =>
			Section("kits").TryGetValue(id, out Variant k) ? k.AsGodotDictionary() : new GDict();

	/// <summary>The model options of a Team Yankee vehicle: [{kit, label, pick: {group: [files]}}] ([] = no STL files).</summary>
	public static GArray options(string vehicle) =>
			Section("vehicles").TryGetValue(vehicle, out Variant o) ? o.AsGodotArray() : new GArray();

	/// <summary>The vehicles of a card that have STL files: the distinct model names of its sizes, in card order.</summary>
	public static string[] vehicles_of(UnitData unit)
	{
		var result = new System.Collections.Generic.List<string>();
		if (unit == null)
			return result.ToArray();
		foreach (UnitOption o in unit.options)
			foreach (Variant cv in o.composition)
			{
				GDict c = cv.AsGodotDictionary();
				string n = c.TryGetValue("name", out Variant nv) ? nv.AsString() : "";
				if (n != "" && !result.Contains(n) && options(n).Count > 0)
					result.Add(n);
			}
		return result.ToArray();
	}

	/// <summary>The option's title for the drop-down: kit title (+ its note).</summary>
	public static string option_title(GDict opt)
	{
		Variant kitId = opt.TryGetValue("kit", out Variant k) ? k : "";
		GDict info = kit(kitId.AsString());
		string t = (info.TryGetValue("title", out Variant title) ? title : kitId).AsString();
		string label = opt.TryGetValue("label", out Variant l) ? l.AsString() : "";
		return t + (label != "" ? " - " + label : "");
	}

	// ------------------------------------------------------------------------------------------------ choices

	/// <summary>The user's last choice for a vehicle: {option: int, pick: {group: [files]}, export: bool} ({} = none yet).</summary>
	public static GDict choice(string vehicle)
	{
		if (!_choicesLoaded)
		{
			_choicesLoaded = true;
			Variant data = FileAccess.FileExists(ChoicesFile) ? Json.ParseString(FileAccess.GetFileAsString(ChoicesFile)) : default;
			_choices = data.VariantType == Variant.Type.Dictionary ? data.AsGodotDictionary() : new GDict();
		}
		return _choices.TryGetValue(vehicle, out Variant c) ? c.AsGodotDictionary() : new GDict();
	}

	public static void set_choice(string vehicle, GDict c)
	{
		choice(vehicle);
		_choices[vehicle] = c;
		using FileAccess f = FileAccess.Open(ChoicesFile, FileAccess.ModeFlags.Write);
		f?.StoreString(Json.Stringify(_choices, " ", true));
	}

	// ------------------------------------------------------------------------------------------------ meshes

	/// <summary>One STL file of a kit as {"v": PackedVector3Array (mm, 3MF axes: Z up), "t": PackedInt32Array}, welded;
	/// {"error": text} when it cannot be read. Thread-safe (no nodes): PrintExport reads on a worker thread.</summary>
	public static GDict read_part(string dir, string kit_id, string rel)
	{
		GDict files = kit(kit_id).TryGetValue("files", out Variant fv) ? fv.AsGodotDictionary() : new GDict();
		GDict info = files.TryGetValue(rel, out Variant iv) ? iv.AsGodotDictionary() : new GDict();
		string up = info.TryGetValue("up", out Variant u) ? u.AsString() : "z";
		double scale = info.TryGetValue("scale", out Variant s) ? s.AsDouble() : 1.0;
		return read_stl(dir.PathJoin(rel), up, scale);
	}

	/// <summary>The reading itself is csharp/StlFile.cs (a new object per call: thread-safe).</summary>
	public static GDict read_stl(string path, string up, double scale)
	{
		GDict m = new StlFile().Read(path, up, scale);
		switch (m.TryGetValue("fail", out Variant fail) ? fail.AsString() : "")
		{
			case "read":
				return new GDict { ["error"] = Lang.Fill(Lang.T("Could not read %s"), path) };
			case "empty":
				return new GDict { ["error"] = Lang.Fill(Lang.T("No triangles in %s"), path) };
		}
		return m;
	}
}
