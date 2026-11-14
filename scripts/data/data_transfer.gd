class_name DataTransfer
extends RefCounted
## Exports and imports the unit data and the card pictures as two separate .zip files (Cards section, nations page).
##
## Unit data zip: every file of the nation folders (data/<prefix>/<prefix>_units.json / .txt, _custom_units.json,
## _formation_data.json) plus data/nations.json and data/model_weapons.json, stored under the same paths as in the
## project ("data/ussr/ussr_units.json"). In an exported program the user:// copies (custom cards, formations, nations,
## model weapons, imported unit files) replace the res:// files of the same name, so the zip holds what the program uses.
## Card pictures zip: "card_images/<card id>.<png/jpg/jpeg/webp>".
##
## Importing writes the files of the zip over the files of the same name (other files stay). Run from the Godot editor
## they go into res://data and res://card_images; in an exported program into the user:// folders the program reads
## (user://units, user://custom_units, user://formations, user://model_weapons.json, user://card_images).
## Only files with the expected names are taken; anything else is listed as skipped. Unit data is then reloaded with
## UnitDatabase.reload_all().

const DATA_ROOT := "data/"
const IMAGES_ROOT := "card_images/"
const SHARED_FILES := ["nations.json", "model_weapons.json"]
const DATA_EXTENSIONS := ["json", "txt"]
## Exported program: imported main unit files (<prefix>_units.json / .txt) go here (UnitDatabase.load_all reads it).
const USER_UNITS_DIR := "user://units"


# ------------------------------------------------------------------ unit data

## The unit data files the program uses: path inside the zip -> file to read it from.
static func data_files() -> Dictionary:
	var out: Dictionary = {}
	var root: String = UnitDatabase.DATA_DIR
	if DirAccess.dir_exists_absolute(root):
		for sub in DirAccess.get_directories_at(root):
			if sub.begins_with(".") or not _is_name(sub):
				continue
			for file in DirAccess.get_files_at(root.path_join(sub)):
				if _data_name_ok(sub, file):
					out[DATA_ROOT + sub + "/" + file] = root.path_join(sub).path_join(file)
		for file: String in SHARED_FILES:
			if FileAccess.file_exists(root.path_join(file)):
				out[DATA_ROOT + file] = root.path_join(file)
	if not OS.has_feature("editor"):                    # exported: the user:// copies win
		for dir: String in [USER_UNITS_DIR, UnitDatabase.CUSTOM_USER_DIR, FormationDB.USER_DIR]:
			if not DirAccess.dir_exists_absolute(dir):
				continue
			for file in DirAccess.get_files_at(dir):
				if file == NationDB.FILE_NAME:
					out[DATA_ROOT + file] = dir.path_join(file)
					continue
				var prefix: String = prefix_of_file(file)
				if prefix != "":
					out[DATA_ROOT + prefix + "/" + file] = dir.path_join(file)
		if FileAccess.file_exists(ModelWeapons.USER_FILE):
			out[DATA_ROOT + "model_weapons.json"] = ModelWeapons.USER_FILE
	return out


## Writes the unit data zip. Returns {"count", "error"} ("" = fine).
static func export_data(zip_path: String) -> Dictionary:
	var files: Dictionary = data_files()
	var entries: Dictionary = {}
	for inner: String in files:
		entries[inner] = FileAccess.get_file_as_bytes(str(files[inner]))
	return write_zip(zip_path, entries)


## Reads a unit data zip without writing anything. Returns {"files": {relative path ("ussr/ussr_units.json") ->
## bytes}, "skipped": Array of "entry: why", "error"}.
static func read_data_zip(zip_path: String) -> Dictionary:
	var res: Dictionary = {"files": {}, "skipped": [], "error": ""}
	var zip: ZIPReader = ZIPReader.new()
	var err: Error = zip.open(zip_path)
	if err != OK:
		res["error"] = Lang.t("Could not open %s (error %d)") % [zip_path, err]
		return res
	for entry: String in zip.get_files():
		if entry.ends_with("/"):
			continue
		var rel: String = entry.trim_prefix(DATA_ROOT)
		var why: String = data_path_problem(rel)
		var bytes: PackedByteArray = PackedByteArray()
		if why == "":
			bytes = zip.read_file(entry)
			if rel.get_extension() == "json" and JSON.parse_string(bytes.get_string_from_utf8()) == null:
				why = Lang.t("not valid JSON")
		if why != "":
			(res["skipped"] as Array).append("%s: %s" % [entry, why])
		else:
			res["files"][rel] = bytes
	zip.close()
	if (res["files"] as Dictionary).is_empty() and res["error"] == "":
		res["error"] = Lang.t("The zip holds no unit data files (data/<nation>/<nation>_units.json ...).")
	return res


## "" when `rel` (a path inside data/) is a unit data file the program reads, else why not.
static func data_path_problem(rel: String) -> String:
	var parts: PackedStringArray = rel.split("/")
	if parts.size() == 1:
		return "" if SHARED_FILES.has(rel) else Lang.t("not a unit data file")
	if parts.size() != 2:
		return Lang.t("not a unit data file")
	if not _is_name(parts[0]) or not _data_name_ok(parts[0], parts[1]):
		return Lang.t("not a unit data file")
	return ""


## Where an imported data file is written. `rel` = path inside data/; `dest_root` = a folder to mirror data/ into
## instead (the smoke test).
static func data_destination(rel: String, dest_root: String = "") -> String:
	if dest_root != "":
		return dest_root.path_join(rel)
	if OS.has_feature("editor"):
		return UnitDatabase.DATA_DIR.path_join(rel)
	var file: String = rel.get_file()
	if file == NationDB.FILE_NAME or file.ends_with(UnitDatabase.CUSTOM_SUFFIX):
		return UnitDatabase.CUSTOM_USER_DIR.path_join(file)
	if file == "model_weapons.json":
		return ModelWeapons.USER_FILE
	if file.ends_with(FormationDB.SUFFIX):
		return FormationDB.USER_DIR.path_join(file)
	return USER_UNITS_DIR.path_join(file)


## Writes the files read by read_data_zip. Returns {"count", "error"}. Call UnitDatabase.reload_all() afterwards.
static func import_data(files: Dictionary, dest_root: String = "") -> Dictionary:
	var entries: Dictionary = {}
	for rel: String in files:
		entries[data_destination(rel, dest_root)] = files[rel]
	return write_files(entries)


## The nation prefix of a file in a nation folder ("ussr_custom_units.json" -> "ussr"), "" for any other file.
static func prefix_of_file(file: String) -> String:
	for suffix: String in [UnitDatabase.CUSTOM_SUFFIX, FormationDB.SUFFIX, UnitDatabase.MAIN_SUFFIX, "_units.txt"]:
		if file.ends_with(suffix):
			var p: String = file.trim_suffix(suffix)
			return p if _is_name(p) else ""
	return ""


static func _data_name_ok(prefix: String, file: String) -> bool:
	return file.begins_with(prefix + "_") and DATA_EXTENSIONS.has(file.get_extension()) and _is_name(file.get_basename())


static func _is_name(s: String) -> bool:
	if s == "" or s.begins_with("."):
		return false
	for c in s:
		if not (c.is_valid_identifier() or c.is_valid_int() or c == "-" or c == "_"):
			return false
	return true


# ------------------------------------------------------------------ card pictures

## The card pictures: card id -> file to read ("" = only the imported texture exists, as in an exported program).
## user://card_images wins over res://card_images, like CardImages.find_path.
static func image_files() -> Dictionary:
	var out: Dictionary = {}
	for dir: String in [CardImages.RES_DIR, CardImages.USER_DIR]:
		if not DirAccess.dir_exists_absolute(dir):
			continue
		for file in DirAccess.get_files_at(dir):
			var name: String = file.trim_suffix(".import").trim_suffix(".remap")
			if not CardImages.EXTENSIONS.has(name.get_extension().to_lower()):
				continue
			var id: String = name.get_basename()
			var raw: String = dir.path_join(name)
			out[id] = raw if FileAccess.file_exists(raw) else ""
	return out


## Writes the card pictures zip. Returns {"count", "error"}.
static func export_images(zip_path: String) -> Dictionary:
	var files: Dictionary = image_files()
	var entries: Dictionary = {}
	for id: String in files:
		var src: String = str(files[id])
		if src != "":
			entries[IMAGES_ROOT + src.get_file()] = FileAccess.get_file_as_bytes(src)
		else:
			var tex: Texture2D = CardImages.get_texture(id)
			var img: Image = tex.get_image() if tex != null else null
			if img == null:
				continue
			if img.is_compressed():
				img.decompress()
			entries[IMAGES_ROOT + id + ".png"] = img.save_png_to_buffer()
	return write_zip(zip_path, entries)


## Reads a card pictures zip without writing anything. Returns {"files": {file name ("TU102.png") -> bytes},
## "skipped": Array of "entry: why", "error"}.
static func read_images_zip(zip_path: String) -> Dictionary:
	var res: Dictionary = {"files": {}, "skipped": [], "error": ""}
	var zip: ZIPReader = ZIPReader.new()
	var err: Error = zip.open(zip_path)
	if err != OK:
		res["error"] = Lang.t("Could not open %s (error %d)") % [zip_path, err]
		return res
	for entry: String in zip.get_files():
		if entry.ends_with("/"):
			continue
		var file: String = entry.get_file()
		var ext: String = file.get_extension().to_lower()
		var why: String = ""
		var bytes: PackedByteArray = PackedByteArray()
		if not CardImages.EXTENSIONS.has(ext) or not _is_name(file.get_basename()):
			why = Lang.t("not a card picture")
		else:
			bytes = zip.read_file(entry)
			if not _image_ok(bytes, ext):
				why = Lang.t("not a readable picture")
		if why != "":
			(res["skipped"] as Array).append("%s: %s" % [entry, why])
		else:
			res["files"][file.get_basename() + "." + ext] = bytes
	zip.close()
	if (res["files"] as Dictionary).is_empty() and res["error"] == "":
		res["error"] = Lang.t("The zip holds no card pictures (<card id>.png ...).")
	return res


## Writes the pictures read by read_images_zip (a card's older picture with another extension is removed).
## `dest_dir` = write there instead (the smoke test). Returns {"count", "error"}.
static func import_images(files: Dictionary, dest_dir: String = "") -> Dictionary:
	var entries: Dictionary = {}
	for file: String in files:
		var id: String = file.get_basename()
		if dest_dir == "":
			CardImages.clear_image(id)
		entries[(dest_dir if dest_dir != "" else CardImages.save_dir()).path_join(file)] = files[file]
	var res: Dictionary = write_files(entries)
	CardImages.forget_all()
	return res


static func _image_ok(bytes: PackedByteArray, ext: String) -> bool:
	var img: Image = Image.new()
	var err: Error = ERR_FILE_UNRECOGNIZED
	match ext:
		"png":
			err = img.load_png_from_buffer(bytes)
		"jpg", "jpeg":
			err = img.load_jpg_from_buffer(bytes)
		"webp":
			err = img.load_webp_from_buffer(bytes)
	return err == OK and not img.is_empty()


# ------------------------------------------------------------------ files

## Writes {path inside the zip -> bytes} into a new zip (sorted). Returns {"count", "error"}.
static func write_zip(zip_path: String, entries: Dictionary) -> Dictionary:
	if entries.is_empty():
		return {"count": 0, "error": Lang.t("There is nothing to export.")}
	var zip: ZIPPacker = ZIPPacker.new()
	var err: Error = zip.open(zip_path)
	if err != OK:
		return {"count": 0, "error": Lang.t("Could not write %s (error %d)") % [zip_path, err]}
	var names: Array = entries.keys()
	names.sort()
	for inner: String in names:
		zip.start_file(inner)
		zip.write_file(entries[inner])
		zip.close_file()
	zip.close()
	return {"count": names.size(), "error": ""}


## Writes {file path -> bytes}, making the folders. Returns {"count", "error"} (stops at the first failure).
static func write_files(entries: Dictionary) -> Dictionary:
	var count: int = 0
	for path: String in entries:
		DirAccess.make_dir_recursive_absolute(path.get_base_dir())
		var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
		if f == null:
			return {"count": count, "error": Lang.t("Could not write %s (error %d)") % [path, FileAccess.get_open_error()]}
		f.store_buffer(entries[path])
		f.close()
		count += 1
	return {"count": count, "error": ""}
