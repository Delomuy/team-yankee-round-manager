extends Node
## Autoload as "UnitDatabase". Loads every nation's unit file into typed UnitData resources.
##
## Each nation has its own folder inside data/, named by its prefix (data/ussr/, data/us/ ...):
##   <prefix>_units.txt            the FowList text copy
##   <prefix>_units.json           the cards made from it:  python tools/convert_units.py --all
##   <prefix>_custom_units.json    cards made, copied or changed in the program
##   <prefix>_formation_data.json  the formations (FormationDB)
## Cards made, copied or changed in the program (Cards > New card / Edit / Copy, see UnitEditor) are kept apart in
## the custom file (user://custom_units/<prefix>_custom_units.json in an exported program). They are read after the
## main files and replace a main card with the same id, so converting the cards again never loses them, and a changed
## main card can be restored (remove_custom).

## A card was made, changed, restored or deleted in the program (the card grids update that card).
signal cards_changed(id: String)
## Every card was read again (reload_all, after importing unit data): card grids rebuild all their cards.
signal reloaded

const DATA_DIR := "res://data"
const CUSTOM_USER_DIR := "user://custom_units"
const MAIN_SUFFIX := "_units.json"
const CUSTOM_SUFFIX := "_custom_units.json"

var units: Dictionary = {}   # StringName -> UnitData
## Nation -> prefix of its folder and files ("Soviet" -> "ussr": data/ussr/ussr_units.json). FormationDB uses it to
## name a nation's formation file.
var nation_prefix: Dictionary = {}
## Ids of the cards saved in the custom files (new, copied or changed cards) -> true.
var custom_ids: Dictionary = {}
## Cards of the main files deleted in the program (Delete card): id -> nation. They are listed in the nation's custom
## file ("deleted": [...]) and left out when loading, so fetching or converting the cards again does not bring them
## back; restore_deleted() does.
var deleted_ids: Dictionary = {}
## When set, the custom files are written into this one folder instead (the smoke test uses it).
var custom_dir_override: String = ""
var _base: Dictionary = {}           # id -> the card's dictionary from the main files (for "Restore original")
var _custom_nations: Dictionary = {} # nations that have a custom file -> true (rewritten even when emptied)


func _ready() -> void:
	load_all()


## Loads the unit file of every nation folder in res://data, then the custom cards. Returns the file count.
## In an exported program unit files imported from a zip (DataTransfer) are in user://units and replace the res://
## file of the same name.
func load_all() -> int:
	var count: int = 0
	var by_name: Dictionary = {}     # file name -> path
	for f in files_in_nation_dirs(DATA_DIR, MAIN_SUFFIX):
		if not f.ends_with(CUSTOM_SUFFIX):
			by_name[f.get_file()] = f
	if not OS.has_feature("editor") and DirAccess.dir_exists_absolute(DataTransfer.USER_UNITS_DIR):
		for file in DirAccess.get_files_at(DataTransfer.USER_UNITS_DIR):
			if file.ends_with(MAIN_SUFFIX) and not file.ends_with(CUSTOM_SUFFIX):
				by_name[file] = DataTransfer.USER_UNITS_DIR.path_join(file)
	var names: Array = by_name.keys()
	names.sort()
	for file: String in names:
		if load_from_file(str(by_name[file])):
			count += 1
	if count == 0:
		push_error("No unit .json files found in data/<nation>/. Run: python tools/convert_units.py --all")
	load_custom()
	return count


## Forgets every card and reads all files again, with the nations, formations and model weapons (after importing unit
## data, DataTransfer). Emits `reloaded`. Returns the unit file count.
func reload_all() -> int:
	units.clear()
	nation_prefix.clear()
	custom_ids.clear()
	deleted_ids.clear()
	_base.clear()
	_custom_nations.clear()
	var count: int = load_all()
	NationDB.reload()
	FormationDB.reload()
	ModelWeapons.reload()
	reloaded.emit()
	return count


## Files whose name ends with `suffix` in the folders directly inside `root` (one folder per nation), sorted.
static func files_in_nation_dirs(root: String, suffix: String) -> Array[String]:
	var out: Array[String] = []
	if not DirAccess.dir_exists_absolute(root):
		return out
	for sub in DirAccess.get_directories_at(root):
		if sub.begins_with("."):
			continue
		var dir: String = root.path_join(sub)
		for file in DirAccess.get_files_at(dir):
			if file.ends_with(suffix):
				out.append(dir.path_join(file))
	out.sort()
	return out


## Reads the custom card files (see the class comment). In an exported program the user:// copy of a file wins.
## `dir_path` = read the files of that one folder only (the smoke test).
func load_custom(dir_path: String = "") -> void:
	var by_name: Dictionary = {}     # file name -> path
	if dir_path != "":
		if DirAccess.dir_exists_absolute(dir_path):
			for file in DirAccess.get_files_at(dir_path):
				if file.ends_with(CUSTOM_SUFFIX):
					by_name[file] = dir_path.path_join(file)
	else:
		for path in files_in_nation_dirs(DATA_DIR, CUSTOM_SUFFIX):
			by_name[path.get_file()] = path
		if not OS.has_feature("editor") and DirAccess.dir_exists_absolute(CUSTOM_USER_DIR):
			for file in DirAccess.get_files_at(CUSTOM_USER_DIR):
				if file.ends_with(CUSTOM_SUFFIX):
					by_name[file] = CUSTOM_USER_DIR.path_join(file)
	var names: Array = by_name.keys()
	names.sort()
	for file: String in names:
		load_from_file(str(by_name[file]), true)


## Reads one unit file. `custom` = a file of cards made in the program (they replace main cards silently).
## The file's "prefix" field, else its name (ussr_units.json, ussr_custom_units.json), gives the nation's prefix.
func load_from_file(path: String, custom: bool = false) -> bool:
	if not FileAccess.file_exists(path):
		push_error("Unit data not found: %s" % path)
		return false
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if typeof(parsed) != TYPE_DICTIONARY or not parsed.has("units"):
		push_warning("Skipped %s: no \"units\" list (run tools/convert_units.py on it?)" % path)
		return false
	if custom:
		_custom_nations[str(parsed.get("nation", ""))] = true
	var file_prefix: String = str(parsed.get("prefix", ""))
	if file_prefix == "":
		file_prefix = path.get_file().trim_suffix(CUSTOM_SUFFIX if path.ends_with(CUSTOM_SUFFIX) else MAIN_SUFFIX)
	for d in parsed["units"]:
		var u := _build(d)
		if u:
			if units.has(u.id) and not custom:
				push_warning("Unit id %s from %s replaces an earlier one" % [u.id, path.get_file()])
			units[u.id] = u
			if custom:
				custom_ids[String(u.id)] = true
				_custom_nations[u.nation] = true
			else:
				_base[String(u.id)] = d
			if not nation_prefix.has(u.nation) and file_prefix != "":
				nation_prefix[u.nation] = file_prefix
	if custom:
		for id in parsed.get("deleted", []):
			var sid: String = str(id)
			if not _base.has(sid):
				continue                         # not (or no longer) in the main files: nothing to hide
			deleted_ids[sid] = str(_base[sid].get("nation", parsed.get("nation", "")))
			units.erase(StringName(sid))
			custom_ids.erase(sid)
	_custom_nations.erase("")
	return true


# ------------------------------------------------------------------ cards made in the program (UnitEditor)

## True for a card saved in the custom files (new, copied or changed).
func is_custom(id: String) -> bool:
	return custom_ids.has(id)


## True when the card comes from the main files (a changed one can be restored).
func has_original(id: String) -> bool:
	return _base.has(id)


## A card id not used yet, made from `id`: "TS123" -> "TS123c", "TS123c2" ...
func free_id(id: String) -> String:
	var base: String = id.strip_edges()
	if base == "":
		base = "NEW"
	var n: int = 1
	var out: String = base + "c"
	while units.has(StringName(out)):
		n += 1
		out = "%sc%d" % [base, n]
	return out


## Builds a card from a dictionary in the unit file format (see unit_to_dict). Null when the category is unknown.
func build_unit(d: Dictionary) -> UnitData:
	return _build(d)


## Adds or replaces a card made or changed in the program and writes the custom files.
## Returns "" or the error text.
func save_custom(d: Dictionary) -> String:
	var u: UnitData = _build(d)
	if u == null:
		return Lang.t("Unknown category")
	if String(u.id) == "":
		return Lang.t("The card has no id")
	units[u.id] = u
	custom_ids[String(u.id)] = true
	_custom_nations[u.nation] = true
	var err: String = write_custom()
	cards_changed.emit(String(u.id))
	return err


## Adds or replaces several cards at once (the card import) and writes the custom files once.
## Returns "" or the error text.
func save_custom_many(dicts: Array) -> String:
	var ids: PackedStringArray = []
	for d: Dictionary in dicts:
		var u: UnitData = _build(d)
		if u == null or String(u.id) == "":
			continue
		units[u.id] = u
		custom_ids[String(u.id)] = true
		_custom_nations[u.nation] = true
		ids.append(String(u.id))
	var err: String = write_custom()
	for id in ids:
		cards_changed.emit(id)
	return err


## Takes a card out of the custom files: a changed main card goes back to its original, a new card is removed.
## Returns "" or the error text.
func remove_custom(id: String) -> String:
	if not custom_ids.has(id):
		return ""
	custom_ids.erase(id)
	if _base.has(id):
		var u: UnitData = _build(_base[id])
		if u != null:
			units[u.id] = u
	else:
		units.erase(StringName(id))
	var err: String = write_custom()
	cards_changed.emit(id)
	return err


## Deletes any card (Cards > open a card > Delete card). A card made in the program is removed from the custom file;
## a card of the main files (also a changed one) is hidden: its id goes to the nation's "deleted" list and
## restore_deleted() brings the original back. Returns "" or the error text.
func delete_card(id: String) -> String:
	var u: UnitData = units.get(StringName(id))
	if u == null:
		return Lang.t("There is no card %s") % id
	if not _base.has(id):
		return remove_custom(id)
	custom_ids.erase(id)
	deleted_ids[id] = u.nation
	_custom_nations[u.nation] = true
	units.erase(StringName(id))
	var err: String = write_custom()
	cards_changed.emit(id)
	return err


## Brings back a card of the main files that was deleted in the program. Returns "" or the error text.
func restore_deleted(id: String) -> String:
	if not deleted_ids.has(id) or not _base.has(id):
		return Lang.t("%s is not a deleted card") % id
	var u: UnitData = _build(_base[id])
	if u == null:
		return Lang.t("Could not read the original of %s") % id
	deleted_ids.erase(id)
	units[u.id] = u
	var err: String = write_custom()
	cards_changed.emit(id)
	return err


func is_deleted(id: String) -> bool:
	return deleted_ids.has(id)


## The deleted cards of a nation ("" = all) as [{"id", "name", "nation"}], sorted by nation and name.
func deleted_cards(nation: String = "") -> Array:
	var out: Array = []
	for id: String in deleted_ids:
		var n: String = str(deleted_ids[id])
		if nation == "" or n == nation:
			out.append({"id": id, "name": str(_base[id].get("name", id)), "nation": n})
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		return a["nation"] < b["nation"] if a["nation"] != b["nation"] else String(a["name"]).naturalnocasecmp_to(b["name"]) < 0)
	return out


## The folder of a nation's files: res://data/<prefix> from the Godot editor. In an exported program res:// cannot be
## written, so files written there go to one user:// folder instead (`user_dir`); the smoke test's override wins.
func nation_dir(prefix: String, user_dir: String = CUSTOM_USER_DIR) -> String:
	if custom_dir_override != "":
		return custom_dir_override
	return DATA_DIR.path_join(prefix) if OS.has_feature("editor") else user_dir


## Where a nation's custom card file is written (see nation_dir).
func custom_file(prefix: String) -> String:
	return nation_dir(prefix).path_join(prefix + CUSTOM_SUFFIX)


## The file of nations added in the program (NationDB): data/nations.json, user://custom_units/nations.json exported.
func nations_file() -> String:
	if custom_dir_override != "":
		return custom_dir_override.path_join("nations.json")
	return (DATA_DIR if OS.has_feature("editor") else CUSTOM_USER_DIR).path_join("nations.json")


## The prefix of a nation's folder and files ("Soviet" -> "ussr"); a nation without one gets its lower-case name.
func prefix_of(nation: String) -> String:
	return str(nation_prefix.get(nation, nation.to_lower().replace(" ", "")))


## Rewrites the custom file of every nation that has (or had) custom cards. Returns "" or the error text.
func write_custom() -> String:
	var by_nation: Dictionary = {}
	for n in _custom_nations:
		by_nation[n] = []
	var ids: Array = custom_ids.keys()
	ids.sort()
	for id in ids:
		var u: UnitData = units.get(StringName(id))
		if u == null:
			continue
		if not by_nation.has(u.nation):
			by_nation[u.nation] = []
		(by_nation[u.nation] as Array).append(unit_to_dict(u))
	var gone: Dictionary = {}                 # nation -> deleted ids
	for id: String in deleted_ids:
		var dn: String = str(deleted_ids[id])
		if not by_nation.has(dn):
			by_nation[dn] = []
		if not gone.has(dn):
			gone[dn] = []
		(gone[dn] as Array).append(id)
	for n: String in by_nation:
		var prefix: String = prefix_of(n)
		var path: String = custom_file(prefix)
		if not DirAccess.dir_exists_absolute(path.get_base_dir()):
			DirAccess.make_dir_recursive_absolute(path.get_base_dir())
		var data: Dictionary = {
			"_help": "Cards made, copied or changed in the program (Cards > New card / Edit / Copy). They replace the "
					+ "card with the same id in data/%s/%s_units.json. Remove one with 'Restore original' or 'Delete card'." % [prefix, prefix],
			"nation": n,
			"prefix": prefix,
			"units": by_nation[n],
		}
		if gone.has(n):
			var ids_gone: Array = gone[n]
			ids_gone.sort()
			data["deleted"] = ids_gone      # cards of the main files deleted in the program (Cards > Deleted cards)
		var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
		if f == null:
			return Lang.t("Could not write %s (error %d)") % [path, FileAccess.get_open_error()]
		f.store_string(JSON.stringify(data, "  ", false) + "\n")
		f.close()
	return ""


## The card as a dictionary in the unit file format (the reverse of _build).
func unit_to_dict(u: UnitData) -> Dictionary:
	var d: Dictionary = {
		"id": String(u.id),
		"name": u.display_name,
		"nation": u.nation,
		"category": ["armored", "ground", "air"][u.category],
		"unit_type": u.unit_type,
		"special_rules": Array(u.special_rules),
		"tactical": u.tactical, "terrain_dash": u.terrain_dash, "cross_dash": u.cross_dash,
		"road_dash": u.road_dash, "cross_skill": u.cross_skill,
		"courage": u.courage, "morale": u.morale, "rally": u.rally, "remount": u.remount, "skill": u.skill,
		"assault": u.assault, "counterattack": u.counterattack, "is_hit_on": u.is_hit_on, "save": u.save,
	}
	if u is ArmoredUnitData:
		var a: ArmoredUnitData = u
		d["armour_front"] = a.armour_front
		d["armour_side"] = a.armour_side
		d["armour_top"] = a.armour_top
		if not a.armour_variants.is_empty():
			d["armour_variants"] = clean_armour_variants(a.armour_variants)
	if u is GroundUnitData:
		var g: GroundUnitData = u
		if not g.transport_ids.is_empty():
			d["transport_id"] = String(g.transport_id)
			d["transport_name"] = g.transport_name
			d["transport_ids"] = Array(g.transport_ids)
	if u is AirUnitData:
		d["aircraft_type"] = (u as AirUnitData).aircraft_type
	if u.is_attachment:
		d["is_attachment"] = true
	if u.passengers > 0:
		d["passengers"] = u.passengers
	if String(u.part_of) != "":
		d["part_of"] = String(u.part_of)
	if not u.attached_ids.is_empty():
		d["attached_ids"] = Array(u.attached_ids)
	var opts: Array = []
	for o: UnitOption in u.options:
		var comp: Array = []
		for item in o.composition:
			comp.append((item as Dictionary).duplicate())
		opts.append({"label": o.label, "models": o.models, "transport_models": o.transport_models,
				"points": o.points, "points_dynamic": o.points_dynamic, "composition": comp})
	d["options"] = opts
	if not u.upgrades.is_empty():
		var ups: Array = []
		for up in u.upgrades:
			ups.append((up as Dictionary).duplicate())
		d["upgrades"] = ups
	if not u.notes.is_empty():
		d["notes"] = Array(u.notes)
	var ws: Array = []
	for w: WeaponData in u.weapons:
		ws.append({"name": w.weapon_name, "range_cm_min": w.range_cm_min, "range_cm": w.range_cm,
				"rof_static": w.rof_static, "rof_moving": w.rof_moving, "salvo": w.salvo, "artillery": w.artillery,
				"anti_tank": w.anti_tank, "firepower": w.firepower, "rules": Array(w.rules)})
	d["weapons"] = ws
	d["max_copies"] = u.max_copies
	d["exclusive_with"] = Array(u.exclusive_with)
	d["formation_only"] = u.formation_only
	d["hq"] = u.hq
	return d


## Card ids that use `transport_id` as their transport (in a size's models or in transport_ids).
func users_of_transport(transport_id: String) -> PackedStringArray:
	var out: PackedStringArray = []
	for u: UnitData in units.values():
		var uses: bool = u is GroundUnitData and (u as GroundUnitData).transport_ids.has(transport_id)
		for o: UnitOption in u.options:
			for item in o.composition:
				if str((item as Dictionary).get("unit_id", "")) == transport_id:
					uses = true
		if uses:
			out.append(String(u.id))
	out.sort()
	return out


## Cards that can carry others: attachments with a Passengers rule or a passenger number, sorted by nation and name.
func transport_cards() -> Array:
	var out: Array = []
	for u: UnitData in units.values():
		var carries: bool = u.passengers > 0
		for r in u.special_rules:
			if r.begins_with("Passengers"):
				carries = true
		if carries:
			out.append(u)
	out.sort_custom(func(a: UnitData, b: UnitData) -> bool:
		return a.nation < b.nation if a.nation != b.nation else a.display_name.naturalnocasecmp_to(b.display_name) < 0)
	return out


func get_unit(id: StringName) -> UnitData:
	return units.get(id)


## Attachments (transports etc.) are hidden unless include_attachments is true.
func query(nation: String = "", category: int = -1, include_attachments: bool = false) -> Array[UnitData]:
	var out: Array[UnitData] = []
	for u in units.values():
		if u.is_attachment and not include_attachments:
			continue
		if nation != "" and u.nation != nation:
			continue
		if category != -1 and u.category != category:
			continue
		out.append(u)
	out.sort_custom(func(a, b): return a.display_name < b.display_name)
	return out


## Every nation: the ones with cards and the ones added in the program (NationDB), sorted.
func get_nations() -> Array[String]:
	var out: Array[String] = []
	for n in NationDB.all():
		out.append(str(n))
	return out


# ---------------------------------------------------------------------------

func _build(d: Dictionary) -> UnitData:
	var u: UnitData
	match str(d.get("category", "")).to_lower():
		"armored": u = ArmoredUnitData.new()
		"ground": u = GroundUnitData.new()
		"air": u = AirUnitData.new()
		_:
			push_error("Unit '%s' has unknown category" % d.get("id", "?"))
			return null

	u.display_name = str(d.get("name", ""))
	_assign(u, d)
	if u is ArmoredUnitData:
		(u as ArmoredUnitData).armour_variants = clean_armour_variants(d.get("armour_variants", []))
	if not d.has("hq"):
		u.hq = UnitData.guess_hq(u.unit_type, u.display_name)

	for o in d.get("options", []):
		u.options.append(UnitOption.from_dict(o))
	for w in d.get("weapons", []):
		u.weapons.append(WeaponData.from_dict(w))
	return u


## Second armour types of a card (ArmoredUnitData.armour_variants) as written to the unit files: whole numbers,
## `rules` only when there are some, entries without a name dropped.
static func clean_armour_variants(list) -> Array:
	var out: Array = []
	if not (list is Array):
		return out
	for v in list:
		if not (v is Dictionary) or str((v as Dictionary).get("name", "")).strip_edges() == "":
			continue
		var e: Dictionary = {"name": str(v["name"]).strip_edges(), "front": int(v.get("front", 0)),
				"side": int(v.get("side", 0)), "top": int(v.get("top", 0))}
		var rules: Array = []
		for r in v.get("rules", []):
			if str(r).strip_edges() != "":
				rules.append(str(r).strip_edges())
		if not rules.is_empty():
			e["rules"] = rules
		out.append(e)
	return out


## Copies matching JSON keys onto the resource, fixing JSON's float/array types.
## Keys the resource doesn't have are ignored.
func _assign(u: UnitData, d: Dictionary) -> void:
	for key in d:
		if key in ["category", "weapons", "options"] or not (key in u):
			continue
		match typeof(u.get(key)):
			TYPE_INT: u.set(key, int(d[key]))
			TYPE_STRING_NAME: u.set(key, StringName(d[key]))
			TYPE_PACKED_STRING_ARRAY: u.set(key, PackedStringArray(d[key]))
			_: u.set(key, d[key])
