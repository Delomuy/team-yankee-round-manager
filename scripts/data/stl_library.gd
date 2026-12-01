class_name StlLibrary
extends RefCounted
## The user's own STL files for 3D printing (folder "STL for Team Yankee", organised by nation), described by its
## stl_library.json (made by tools/build_stl_library.py): kits = model sets with their parts in groups (Hull, Turret,
## Gun, Extras), vehicles = Team Yankee model names (the cards' size compositions) -> the kits that can make them, with
## the parts picked by default. PrintExport prefers these files to the card's own 3D model (user request
## 2026-11-28); StlChoiceDialog lets the user choose the kit and parts, remembered per vehicle in CHOICES_FILE.
## Files: binary or text STL, millimetres at 1:100 after the kit's "scale", "up" = the axis that is up in the file.

const LIBRARY_FILE := "stl_library.json"
const FOLDER_NAME := "STL for Team Yankee"
const CHOICES_FILE := "user://stl_choices.json"
const SETTINGS_FILE := "user://stl_library.cfg"
const WELD := 0.0005                             # mm: vertices closer than this are one (as PrintExport)

static var _lib: Dictionary = {}
static var _loaded_from: String = ""
static var _choices: Dictionary = {}
static var _choices_loaded: bool = false


## The STL folder: the one chosen in the export window, else "STL for Team Yankee" beside the project (editor) or
## beside / above the program. "" = not found.
static func folder() -> String:
	var cfg: ConfigFile = ConfigFile.new()
	if cfg.load(SETTINGS_FILE) == OK:
		var own: String = str(cfg.get_value("stl", "folder", ""))
		if own != "" and FileAccess.file_exists(own.path_join(LIBRARY_FILE)):
			return own
	for d: String in candidates():
		if FileAccess.file_exists(d.path_join(LIBRARY_FILE)):
			return d
	return ""


static func candidates() -> PackedStringArray:
	var out: PackedStringArray = []
	var project: String = ProjectSettings.globalize_path("res://").rstrip("/")
	var exe: String = OS.get_executable_path().get_base_dir()
	for base: String in [project.get_base_dir(), project, exe, exe.get_base_dir()]:
		out.append(base.path_join(FOLDER_NAME))
	return out


static func set_folder(path: String) -> void:
	var cfg: ConfigFile = ConfigFile.new()
	cfg.load(SETTINGS_FILE)
	cfg.set_value("stl", "folder", path)
	cfg.save(SETTINGS_FILE)
	forget()


static func forget() -> void:
	_lib = {}
	_loaded_from = ""


## The library ({} = no folder / unreadable file).
static func library() -> Dictionary:
	var dir: String = folder()
	if dir == "":
		return {}
	if dir != _loaded_from:
		var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(dir.path_join(LIBRARY_FILE)))
		_lib = data if data is Dictionary and (data as Dictionary).has("kits") else {}
		_loaded_from = dir
	return _lib


static func kit(id: String) -> Dictionary:
	return (library().get("kits", {}) as Dictionary).get(id, {})


## The model options of a Team Yankee vehicle: [{kit, label, pick: {group: [files]}}] ([] = no STL files).
static func options(vehicle: String) -> Array:
	return (library().get("vehicles", {}) as Dictionary).get(vehicle, [])


## The vehicles of a card that have STL files: the distinct model names of its sizes, in card order.
static func vehicles_of(unit: UnitData) -> PackedStringArray:
	var out: PackedStringArray = []
	if unit == null:
		return out
	for o: UnitOption in unit.options:
		for c: Dictionary in o.composition:
			var n: String = str(c.get("name", ""))
			if n != "" and not out.has(n) and not options(n).is_empty():
				out.append(n)
	return out


## The option's title for the drop-down: kit title (+ its note).
static func option_title(opt: Dictionary) -> String:
	var t: String = str(kit(str(opt.get("kit", ""))).get("title", opt.get("kit", "")))
	var label: String = str(opt.get("label", ""))
	return t + (" - " + label if label != "" else "")


# ------------------------------------------------------------------------------------------------ choices
## The user's last choice for a vehicle: {option: int, pick: {group: [files]}, export: bool} ({} = none yet).
static func choice(vehicle: String) -> Dictionary:
	if not _choices_loaded:
		_choices_loaded = true
		var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(CHOICES_FILE)) \
				if FileAccess.file_exists(CHOICES_FILE) else null
		_choices = data if data is Dictionary else {}
	return _choices.get(vehicle, {})


static func set_choice(vehicle: String, c: Dictionary) -> void:
	choice(vehicle)
	_choices[vehicle] = c
	var f: FileAccess = FileAccess.open(CHOICES_FILE, FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(_choices, " ", true))


# ------------------------------------------------------------------------------------------------ meshes
## One STL file of a kit as {"v": PackedVector3Array (mm, 3MF axes: Z up), "t": PackedInt32Array}, welded;
## {"error": text} when it cannot be read. Thread-safe (no nodes): PrintExport reads on a worker thread.
static func read_part(dir: String, kit_id: String, rel: String) -> Dictionary:
	var info: Dictionary = ((kit(kit_id).get("files", {}) as Dictionary).get(rel, {}))
	var up: String = str(info.get("up", "z"))
	var scale: float = float(info.get("scale", 1.0))
	return read_stl(dir.path_join(rel), up, scale)


static func read_stl(path: String, up: String = "z", scale: float = 1.0) -> Dictionary:
	var bytes: PackedByteArray = FileAccess.get_file_as_bytes(path)
	if bytes.size() < 84:
		return {"error": Lang.t("Could not read %s") % path}
	var raw: PackedVector3Array = PackedVector3Array()          # 3 corners per triangle
	var n: int = bytes.decode_u32(80)
	if bytes.size() == 84 + 50 * n:                             # binary
		raw.resize(n * 3)
		for i in n:
			var at: int = 84 + 50 * i + 12
			for k in 3:
				var o: int = at + 12 * k
				raw[3 * i + k] = Vector3(bytes.decode_float(o), bytes.decode_float(o + 4), bytes.decode_float(o + 8))
	else:                                                       # text: "vertex x y z" lines
		for line: String in bytes.get_string_from_ascii().split("\n", false):
			var s: String = line.strip_edges()
			if s.begins_with("vertex"):
				var p: PackedStringArray = s.split(" ", false)
				if p.size() >= 4:
					raw.append(Vector3(p[1].to_float(), p[2].to_float(), p[3].to_float()))
		raw.resize(raw.size() - raw.size() % 3)
	if raw.is_empty():
		return {"error": Lang.t("No triangles in %s") % path}
	var verts: PackedVector3Array = PackedVector3Array()
	var tris: PackedInt32Array = PackedInt32Array()
	tris.resize(raw.size())
	var weld: Dictionary = {}
	var y_up: bool = up == "y"
	for i in raw.size():
		var v: Vector3 = raw[i] * scale
		if y_up:
			v = Vector3(v.x, -v.z, v.y)                         # Y up -> Z up: a rotation, the winding stays
		var key: Vector3i = Vector3i(roundi(v.x / WELD), roundi(v.y / WELD), roundi(v.z / WELD))
		var at: Variant = weld.get(key)
		if at == null:
			at = verts.size()
			weld[key] = at
			verts.append(v)
		tris[i] = int(at)
	# drop triangles the weld collapsed
	var out: PackedInt32Array = PackedInt32Array()
	out.resize(tris.size())
	var m: int = 0
	for t in range(0, tris.size(), 3):
		var a: int = tris[t]
		var b: int = tris[t + 1]
		var c: int = tris[t + 2]
		if a == b or b == c or a == c:
			continue
		out[m] = a
		out[m + 1] = b
		out[m + 2] = c
		m += 3
	out.resize(m)
	return {"v": verts, "t": out}
