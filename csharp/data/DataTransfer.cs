using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Exports and imports the unit data and the card pictures as two separate .zip files (Import, export and print).
///
/// Unit data zip: every file of the nation folders (data/&lt;prefix&gt;/&lt;prefix&gt;_units.json / .txt, _custom_units.json,
/// _formation_data.json) plus data/nations.json and data/model_weapons.json, stored under the same paths as in the
/// project ("data/ussr/ussr_units.json"). In an exported program the user:// copies (custom cards, formations, nations,
/// model weapons, imported unit files) replace the res:// files of the same name, so the zip holds what the program uses.
/// Card pictures zip: "card_images/&lt;card id&gt;.&lt;png/jpg/jpeg/webp&gt;".
///
/// Importing writes the files of the zip over the files of the same name (other files stay). Run from the Godot editor
/// they go into res://data and res://card_images; in an exported program into the user:// folders the program reads
/// (user://units, user://custom_units, user://formations, user://model_weapons.json, user://card_images).
/// Only files with the expected names are taken; anything else is listed as skipped. Unit data is then reloaded with
/// UnitDatabase.reload_all(). GDScript sees no C# default arguments: import_data / import_images / data_destination
/// always take their folder ("" = the normal place).
/// </summary>
[GlobalClass]
public partial class DataTransfer : RefCounted
{
	private const string DataRoot = "data/";
	private const string ImagesRoot = "card_images/";
	private static readonly string[] SharedFiles = { "nations.json", "model_weapons.json" };
	private static readonly string[] DataExtensions = { "json", "txt" };
	/// <summary>Exported program: imported main unit files (&lt;prefix&gt;_units.json / .txt) go here (UnitDatabase.load_all reads it).</summary>
	public const string UserUnitsDir = "user://units";
	private const string DataDir = "res://data";
	private const string CustomUserDir = "user://custom_units";
	private const string FormationsUserDir = "user://formations";
	private const string NationsFile = "nations.json";
	private const string MainSuffix = "_units.json";
	private const string CustomSuffix = "_custom_units.json";
	private const string FormationSuffix = "_formation_data.json";


	private static GArray PictureExtensions() => new(System.Linq.Enumerable.Select(global::CardImages.EXTENSIONS, e => (Variant)e));

	// ------------------------------------------------------------------ unit data

	/// <summary>The unit data files the program uses: path inside the zip -> file to read it from.</summary>
	public static GDict data_files()
	{
		var result = new GDict();
		if (DirAccess.DirExistsAbsolute(DataDir))
		{
			foreach (string sub in DirAccess.GetDirectoriesAt(DataDir))
			{
				if (sub.StartsWith('.') || !IsName(sub))
					continue;
				foreach (string file in DirAccess.GetFilesAt(DataDir.PathJoin(sub)))
					if (DataNameOk(sub, file))
						result[DataRoot + sub + "/" + file] = DataDir.PathJoin(sub).PathJoin(file);
			}
			foreach (string file in SharedFiles)
				if (FileAccess.FileExists(DataDir.PathJoin(file)))
					result[DataRoot + file] = DataDir.PathJoin(file);
		}
		if (!OS.HasFeature("editor"))                    // exported: the user:// copies win
		{
			foreach (string dir in new[] { UserUnitsDir, CustomUserDir, FormationsUserDir })
			{
				if (!DirAccess.DirExistsAbsolute(dir))
					continue;
				foreach (string file in DirAccess.GetFilesAt(dir))
				{
					if (file == NationsFile)
					{
						result[DataRoot + file] = dir.PathJoin(file);
						continue;
					}
					string prefix = prefix_of_file(file);
					if (prefix != "")
						result[DataRoot + prefix + "/" + file] = dir.PathJoin(file);
				}
			}
			if (FileAccess.FileExists(ModelWeapons.user_file()))
				result[DataRoot + "model_weapons.json"] = ModelWeapons.user_file();
		}
		return result;
	}

	/// <summary>Writes the unit data zip. Returns {"count", "error"} ("" = fine).</summary>
	public static GDict export_data(string zip_path)
	{
		GDict files = data_files();
		var entries = new GDict();
		foreach (var (inner, src) in files)
			entries[inner] = FileAccess.GetFileAsBytes(src.AsString());
		return write_zip(zip_path, entries);
	}

	private static GDict NewRead() => new() { ["files"] = new GDict(), ["skipped"] = new GArray(), ["error"] = "" };

	/// <summary>Reads a unit data zip without writing anything. Returns {"files": {relative path
	/// ("ussr/ussr_units.json") -> bytes}, "skipped": Array of "entry: why", "error"}.</summary>
	public static GDict read_data_zip(string zip_path)
	{
		GDict res = NewRead();
		var zip = new ZipReader();
		Error err = zip.Open(zip_path);
		if (err != Error.Ok)
		{
			res["error"] = Lang.Fill(Lang.T("Could not open %s (error %d)"), zip_path, (int)err);
			return res;
		}
		GDict files = res["files"].AsGodotDictionary();
		GArray skipped = res["skipped"].AsGodotArray();
		foreach (string entry in zip.GetFiles())
		{
			if (entry.EndsWith('/'))
				continue;
			string rel = entry.TrimPrefix(DataRoot);
			string why = data_path_problem(rel);
			byte[] bytes = System.Array.Empty<byte>();
			if (why == "")
			{
				bytes = zip.ReadFile(entry);
				if (rel.GetExtension() == "json" && Json.ParseString(bytes.GetStringFromUtf8()).VariantType == Variant.Type.Nil)
					why = Lang.T("not valid JSON");
			}
			if (why != "")
				skipped.Add($"{entry}: {why}");
			else
				files[rel] = bytes;
		}
		zip.Close();
		if (files.Count == 0 && res["error"].AsString() == "")
			res["error"] = Lang.T("The zip holds no unit data files (data/<nation>/<nation>_units.json ...).");
		return res;
	}

	/// <summary>"" when `rel` (a path inside data/) is a unit data file the program reads, else why not.</summary>
	public static string data_path_problem(string rel)
	{
		string[] parts = rel.Split("/");
		if (parts.Length == 1)
			return System.Array.IndexOf(SharedFiles, rel) >= 0 ? "" : Lang.T("not a unit data file");
		if (parts.Length != 2)
			return Lang.T("not a unit data file");
		if (!IsName(parts[0]) || !DataNameOk(parts[0], parts[1]))
			return Lang.T("not a unit data file");
		return "";
	}

	/// <summary>Where an imported data file is written. `rel` = path inside data/; `dest_root` = a folder to mirror
	/// data/ into instead (the smoke test), "" = the program's own place.</summary>
	public static string data_destination(string rel, string dest_root)
	{
		if (dest_root != "")
			return dest_root.PathJoin(rel);
		if (OS.HasFeature("editor"))
			return DataDir.PathJoin(rel);
		string file = rel.GetFile();
		if (file == NationsFile || file.EndsWith(CustomSuffix))
			return CustomUserDir.PathJoin(file);
		if (file == "model_weapons.json")
			return ModelWeapons.user_file();
		if (file.EndsWith(FormationSuffix))
			return FormationsUserDir.PathJoin(file);
		return UserUnitsDir.PathJoin(file);
	}

	/// <summary>Writes the files read by read_data_zip (`dest_root` as in data_destination). Returns {"count", "error"}.
	/// Call UnitDatabase.reload_all() afterwards.</summary>
	public static GDict import_data(GDict files, string dest_root)
	{
		var entries = new GDict();
		foreach (var (rel, bytes) in files)
			entries[data_destination(rel.AsString(), dest_root)] = bytes;
		return write_files(entries);
	}

	/// <summary>The nation prefix of a file in a nation folder ("ussr_custom_units.json" -> "ussr"), "" for any other file.</summary>
	public static string prefix_of_file(string file)
	{
		foreach (string suffix in new[] { CustomSuffix, FormationSuffix, MainSuffix, "_units.txt" })
			if (file.EndsWith(suffix))
			{
				string p = file.TrimSuffix(suffix);
				return IsName(p) ? p : "";
			}
		return "";
	}

	private static bool DataNameOk(string prefix, string file) =>
			file.StartsWith(prefix + "_") && System.Array.IndexOf(DataExtensions, file.GetExtension()) >= 0 && IsName(file.GetBaseName());

	/// <summary>Letters a-z / A-Z, digits, "-" and "_" only (GDScript: every character is_valid_identifier /
	/// is_valid_int or - / _), not empty, not starting with a dot.</summary>
	private static bool IsName(string s)
	{
		if (s == "" || s.StartsWith('.'))
			return false;
		foreach (char c in s)
			if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
				return false;
		return true;
	}

	// ------------------------------------------------------------------ card pictures

	/// <summary>The card pictures: card id -> file to read ("" = only the imported texture exists, as in an exported
	/// program). user://card_images wins over res://card_images, like CardImages.find_path.</summary>
	public static GDict image_files()
	{
		var result = new GDict();
		GArray extensions = PictureExtensions();
		foreach (string dir in new[] { global::CardImages.RES_DIR, global::CardImages.USER_DIR })
		{
			if (!DirAccess.DirExistsAbsolute(dir))
				continue;
			foreach (string file in DirAccess.GetFilesAt(dir))
			{
				string name = file.TrimSuffix(".import").TrimSuffix(".remap");
				if (!extensions.Contains(name.GetExtension().ToLower()))
					continue;
				string id = name.GetBaseName();
				string raw = dir.PathJoin(name);
				result[id] = FileAccess.FileExists(raw) ? raw : "";
			}
		}
		return result;
	}

	/// <summary>Writes the card pictures zip. Returns {"count", "error"}.</summary>
	public static GDict export_images(string zip_path)
	{
		GDict files = image_files();
		var entries = new GDict();
		foreach (var (idv, srcv) in files)
		{
			string id = idv.AsString(), src = srcv.AsString();
			if (src != "")
				entries[ImagesRoot + src.GetFile()] = FileAccess.GetFileAsBytes(src);
			else
			{
				var tex = global::CardImages.get_texture(id);
				Image img = tex?.GetImage();
				if (img == null)
					continue;
				if (img.IsCompressed())
					img.Decompress();
				entries[ImagesRoot + id + ".png"] = img.SavePngToBuffer();
			}
		}
		return write_zip(zip_path, entries);
	}

	/// <summary>Reads a card pictures zip without writing anything. Returns {"files": {file name ("TU102.png") ->
	/// bytes}, "skipped": Array of "entry: why", "error"}.</summary>
	public static GDict read_images_zip(string zip_path)
	{
		GDict res = NewRead();
		var zip = new ZipReader();
		Error err = zip.Open(zip_path);
		if (err != Error.Ok)
		{
			res["error"] = Lang.Fill(Lang.T("Could not open %s (error %d)"), zip_path, (int)err);
			return res;
		}
		GArray extensions = PictureExtensions();
		GDict files = res["files"].AsGodotDictionary();
		GArray skipped = res["skipped"].AsGodotArray();
		foreach (string entry in zip.GetFiles())
		{
			if (entry.EndsWith('/'))
				continue;
			string file = entry.GetFile();
			string ext = file.GetExtension().ToLower();
			string why = "";
			byte[] bytes = System.Array.Empty<byte>();
			if (!extensions.Contains(ext) || !IsName(file.GetBaseName()))
				why = Lang.T("not a card picture");
			else
			{
				bytes = zip.ReadFile(entry);
				if (!ImageOk(bytes, ext))
					why = Lang.T("not a readable picture");
			}
			if (why != "")
				skipped.Add($"{entry}: {why}");
			else
				files[file.GetBaseName() + "." + ext] = bytes;
		}
		zip.Close();
		if (files.Count == 0 && res["error"].AsString() == "")
			res["error"] = Lang.T("The zip holds no card pictures (<card id>.png ...).");
		return res;
	}

	/// <summary>Writes the pictures read by read_images_zip (a card's older picture with another extension is removed).
	/// `dest_dir` = write there instead (the smoke test), "" = the program's picture folder. Returns {"count", "error"}.</summary>
	public static GDict import_images(GDict files, string dest_dir)
	{
		var entries = new GDict();
		foreach (var (filev, bytes) in files)
		{
			string file = filev.AsString();
			string id = file.GetBaseName();
			if (dest_dir == "")
				global::CardImages.clear_image(id);
			entries[(dest_dir != "" ? dest_dir : global::CardImages.save_dir()).PathJoin(file)] = bytes;
		}
		GDict res = write_files(entries);
		global::CardImages.forget_all();
		return res;
	}

	private static bool ImageOk(byte[] bytes, string ext)
	{
		var img = new Image();
		Error err = ext switch
		{
			"png" => img.LoadPngFromBuffer(bytes),
			"jpg" or "jpeg" => img.LoadJpgFromBuffer(bytes),
			"webp" => img.LoadWebpFromBuffer(bytes),
			_ => Error.FileUnrecognized,
		};
		return err == Error.Ok && !img.IsEmpty();
	}

	// ------------------------------------------------------------------ files

	/// <summary>Writes {path inside the zip -> bytes} into a new zip (sorted). Returns {"count", "error"}.</summary>
	public static GDict write_zip(string zip_path, GDict entries)
	{
		if (entries.Count == 0)
			return new GDict { ["count"] = 0, ["error"] = Lang.T("There is nothing to export.") };
		var zip = new ZipPacker();
		Error err = zip.Open(zip_path);
		if (err != Error.Ok)
			return new GDict { ["count"] = 0, ["error"] = Lang.Fill(Lang.T("Could not write %s (error %d)"), zip_path, (int)err) };
		var names = new GArray(entries.Keys);
		names.Sort();
		foreach (Variant inner in names)
		{
			zip.StartFile(inner.AsString());
			zip.WriteFile(entries[inner].AsByteArray());
			zip.CloseFile();
		}
		zip.Close();
		return new GDict { ["count"] = names.Count, ["error"] = "" };
	}

	/// <summary>Writes {file path -> bytes}, making the folders. Returns {"count", "error"} (stops at the first failure).</summary>
	public static GDict write_files(GDict entries)
	{
		int count = 0;
		foreach (var (pathv, bytes) in entries)
		{
			string path = pathv.AsString();
			DirAccess.MakeDirRecursiveAbsolute(path.GetBaseDir());
			using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
			if (f == null)
				return new GDict { ["count"] = count, ["error"] = Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)FileAccess.GetOpenError()) };
			f.StoreBuffer(bytes.AsByteArray());
			count++;
		}
		return new GDict { ["count"] = count, ["error"] = "" };
	}
}
