class_name ArmyFiles
extends RefCounted
## Saved armies: one JSON file per army in the saved_army folder, named NAME_NATION_army.json
## (e.g. "Red Guard_Soviet_army.json"). Run from the Godot editor the folder is res://saved_army (inside the
## project); in an exported program it is user://saved_army. The format is Army.to_dict (with or without a
## formation). Used by the Saved armies page of the Armies section (SavedArmiesPage).

const DIR := "res://saved_army"
const USER_DIR := "user://saved_army"
const SUFFIX := "_army.json"
## Characters a file name cannot hold (Windows); they become "-".
const BAD_CHARS := ["\\", "/", ":", "*", "?", "\"", "<", ">", "|", "_"]

## When set, armies are saved here instead (the smoke test uses it).
static var dir_override: String = ""


static func folder() -> String:
	if dir_override != "":
		return dir_override
	return DIR if OS.has_feature("editor") else USER_DIR


## The folder as a path the system understands (to open it in the file explorer).
static func folder_global() -> String:
	return ProjectSettings.globalize_path(folder())


## A name or nation made safe for a file name. "_" separates the parts, so it is replaced too.
static func _safe(text: String) -> String:
	var out: String = text.strip_edges()
	for c in BAD_CHARS:
		out = out.replace(c, "-")
	return out if out != "" else "Army"


## "NAME_NATION_army.json" for an army.
static func file_name(army: Army) -> String:
	return file_name_for(army.army_name, army.nation)


static func file_name_for(army_name: String, nation: String) -> String:
	return "%s_%s%s" % [_safe(army_name), _safe(nation), SUFFIX]


static func path_for(army: Army) -> String:
	return folder().path_join(file_name(army))


## True when saving `army` would replace a file of another army (same name and nation).
static func would_replace_other(army: Army) -> bool:
	var path: String = path_for(army)
	return FileAccess.file_exists(path) and path != army.saved_path


## Saves the army to the saved_army folder. When the army was saved before under another name, that old file is
## removed (it is the same army, renamed). Returns "" or the error text.
static func save(army: Army) -> String:
	var dir: String = folder()
	if not DirAccess.dir_exists_absolute(dir):
		var e: Error = DirAccess.make_dir_recursive_absolute(dir)
		if e != OK:
			return Lang.t("Could not make the folder %s (error %d)") % [dir, e]
	var path: String = path_for(army)
	var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		return Lang.t("Could not write %s (error %d)") % [path, FileAccess.get_open_error()]
	f.store_string(army.to_json() + "\n")
	f.close()
	if army.saved_path != "" and army.saved_path != path and FileAccess.file_exists(army.saved_path) \
			and army.saved_path.get_base_dir() == dir:
		DirAccess.remove_absolute(army.saved_path)
	army.mark_saved(path)
	return ""


## Reads a saved army file. Returns {"army": Army or null, "warnings": PackedStringArray, "error": String}.
## With Settings > Use formations on, an army without a formation is refused.
static func load_file(path: String) -> Dictionary:
	if not FileAccess.file_exists(path):
		return {"army": null, "warnings": PackedStringArray(), "error": Lang.t("File not found: %s") % path}
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if typeof(parsed) != TYPE_DICTIONARY:
		return {"army": null, "warnings": PackedStringArray(), "error": Lang.t("%s is not valid JSON.") % path.get_file()}
	var res: Dictionary = Army.from_dict(parsed)
	var a: Army = res["army"]
	if a == null:
		return res
	if AppSettings.use_formations() and not a.has_formation():
		return {"army": null, "warnings": res["warnings"],
				"error": Lang.t("%s has no formation, and Settings > Use formations is on.") % a.army_name}
	if path.get_base_dir() == folder() and (res["warnings"] as PackedStringArray).is_empty():
		a.mark_saved(path)                   # loaded unchanged from the folder: it counts as saved
	return res


## A short description of every saved army, newest first:
## [{"path", "file", "name", "nation", "points", "formation", "units", "modified", "error", "description"}]
static func list() -> Array:
	var out: Array = []
	var dir: String = folder()
	if not DirAccess.dir_exists_absolute(dir):
		return out
	for file in DirAccess.get_files_at(dir):
		if not file.ends_with(SUFFIX):
			continue
		var path: String = dir.path_join(file)
		var info: Dictionary = {"path": path, "file": file, "name": file.trim_suffix(SUFFIX), "nation": "", "points": 0,
				"formation": "", "units": 0, "modified": FileAccess.get_modified_time(path), "error": "", "description": ""}
		var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
		if typeof(parsed) != TYPE_DICTIONARY or str(parsed.get("format", "")) != "TY helper army":
			info["error"] = "not a saved army file"
		else:
			info["name"] = str(parsed.get("army_name", info["name"]))
			info["nation"] = str(parsed.get("nation", ""))
			info["description"] = str(parsed.get("description", ""))
			info["points"] = int(parsed.get("total_points", 0))
			info["units"] = (parsed.get("entries", []) as Array).size()
			var forms: Array = parsed.get("formations", [])
			if bool(parsed.get("use_formations", false)) and not forms.is_empty():
				info["formation"] = str((forms[0] as Dictionary).get("name", (forms[0] as Dictionary).get("formation_id", "")))
		out.append(info)
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a["modified"]) > int(b["modified"]))
	return out


## Copies a saved army file from anywhere into the saved_army folder (named after the army inside it).
## Returns {"path": the new path or "", "error": String}.
static func import_file(source: String) -> Dictionary:
	var res: Dictionary = load_file(source)
	var a: Army = res["army"]
	if a == null:
		return {"path": "", "error": str(res["error"])}
	if not DirAccess.dir_exists_absolute(folder()):
		DirAccess.make_dir_recursive_absolute(folder())
	var path: String = path_for(a)
	var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		return {"path": "", "error": Lang.t("Could not write %s") % path}
	f.store_string(FileAccess.get_file_as_string(source))
	f.close()
	return {"path": path, "error": ""}


static func delete(path: String) -> void:
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)


## Writes the description of a saved army into its file (only that field changes; the file keeps its other text) and
## into the players' armies loaded from that file, so saving them again keeps it. Returns "" or the error text.
static func set_description(path: String, text: String) -> String:
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if typeof(parsed) != TYPE_DICTIONARY:
		return Lang.t("%s is not valid JSON.") % path.get_file()
	var d: Dictionary = parsed
	if str(d.get("description", "")) == text:
		return ""
	var out: Dictionary = {}                     # keep the field order, description after the nation
	for k in d:
		if k == "description":
			continue
		out[k] = d[k]
		if k == "nation":
			out["description"] = text
	if not out.has("description"):
		out["description"] = text
	var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		return Lang.t("Could not write %s (error %d)") % [path, FileAccess.get_open_error()]
	f.store_string(JSON.stringify(_whole_numbers(out), "  ", false) + "\n")
	f.close()
	for a: Army in ArmyManager.roster:
		if a.saved_path == path:
			a.description = text
	return ""


## JSON reads every number as a float; turns whole ones back into ints so a rewritten file keeps "3", not "3.0".
static func _whole_numbers(v: Variant) -> Variant:
	match typeof(v):
		TYPE_FLOAT:
			return int(v) if float(v) == floorf(float(v)) else v
		TYPE_DICTIONARY:
			var d: Dictionary = {}
			for k in v:
				d[k] = _whole_numbers(v[k])
			return d
		TYPE_ARRAY:
			var a: Array = []
			for x in v:
				a.append(_whole_numbers(x))
			return a
	return v


# ------------------------------------------------------------------ all saved armies as one .zip file

## Writes every saved army file into a zip ("saved_army/<file>"). Returns {"count", "error"}.
static func export_zip(zip_path: String) -> Dictionary:
	var entries: Dictionary = {}
	var dir: String = folder()
	if DirAccess.dir_exists_absolute(dir):
		for file in DirAccess.get_files_at(dir):
			if file.ends_with(SUFFIX):
				entries["saved_army/" + file] = FileAccess.get_file_as_bytes(dir.path_join(file))
	return DataTransfer.write_zip(zip_path, entries)


## Reads a zip of saved armies without writing anything. Every "*_army.json" entry (in any folder of the zip) that is
## a saved army file is taken, named after the army inside it. Returns {"files": {file name -> bytes}, "replace":
## [file names that exist already], "skipped": Array of "entry: why", "error"}.
static func read_zip(zip_path: String) -> Dictionary:
	var res: Dictionary = {"files": {}, "replace": [], "skipped": [], "error": ""}
	var zip: ZIPReader = ZIPReader.new()
	var err: Error = zip.open(zip_path)
	if err != OK:
		res["error"] = Lang.t("Could not open %s (error %d)") % [zip_path, err]
		return res
	for entry: String in zip.get_files():
		if entry.ends_with("/"):
			continue
		if not entry.ends_with(SUFFIX):
			(res["skipped"] as Array).append("%s: %s" % [entry, Lang.t("not a saved army file")])
			continue
		var bytes: PackedByteArray = zip.read_file(entry)
		var parsed = JSON.parse_string(bytes.get_string_from_utf8())
		if typeof(parsed) != TYPE_DICTIONARY or str(parsed.get("format", "")) != "TY helper army":
			(res["skipped"] as Array).append("%s: %s" % [entry, Lang.t("not a saved army file")])
			continue
		var file: String = file_name_for(str(parsed.get("army_name", "Army")), str(parsed.get("nation", "")))
		res["files"][file] = bytes
	zip.close()
	for file: String in res["files"]:
		if FileAccess.file_exists(folder().path_join(file)):
			(res["replace"] as Array).append(file)
	if (res["files"] as Dictionary).is_empty() and res["error"] == "":
		res["error"] = Lang.t("The zip holds no saved armies (NAME_NATION_army.json).")
	return res


## Writes the files read by read_zip into the saved_army folder (same-named files are replaced). Returns
## {"count", "error"}.
static func import_zip_files(files: Dictionary) -> Dictionary:
	var entries: Dictionary = {}
	for file: String in files:
		entries[folder().path_join(file)] = files[file]
	return DataTransfer.write_files(entries)
