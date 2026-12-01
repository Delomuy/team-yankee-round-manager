class_name RuleCode
extends RefCounted
## Where in the program's code is a special rule applied? Scans every script under res://scripts for text in quotes
## that is a rule name ("HEAT", "Advanced Stabiliser", "Passengers N" ...; matched like RulesDB.candidates, so card
## spellings and PDF spellings meet; all-lower-case texts are skipped, they are dictionary keys or searches) and
## remembers file, line, function and the line of code. Used by RuleLibrary.
##
## Exported builds may hold the scripts only as compiled tokens, so a scan run from the editor also writes its result
## to data/rules/rule_code_refs.json (only when it changed) and a build that cannot read its scripts reads that file.

const SCRIPT_DIR := "res://scripts"
const CACHE_FILE := "res://data/rules/rule_code_refs.json"
## Files whose places are listed as tests (they check the rule, they do not apply it in a battle).
const TEST_PATHS: Array[String] = ["res://scripts/tests/", "res://scripts/rules/rule_tests.gd", "res://scripts/data/test_units.gd"]
const MAX_CODE := 110      # longest line of code shown

static var _loaded: bool = false
static var _refs: Dictionary = {}       # rule name (as RulesDB.names spells it) -> Array of Dictionary


## Every place the code names the rule: [{path, line, func, code, test}], in file order. Empty = only described.
static func refs(rule_name: String) -> Array:
	_ensure_loaded()
	return _refs.get(rule_name, [])


## How many places of the code (tests left out) name the rule.
static func use_count(rule_name: String) -> int:
	var n: int = 0
	for r: Dictionary in refs(rule_name):
		if not bool(r["test"]):
			n += 1
	return n


## "scripts/rules/combat.gd:144" (what a click on a place copies).
static func ref_text(r: Dictionary) -> String:
	return "%s:%d" % [String(r["path"]).trim_prefix("res://"), int(r["line"])]


## Scans again (forget_loaded, not reload: see CLAUDE.md, Script.reload would reset the statics anyway).
static func forget_loaded() -> void:
	_loaded = false


static func _ensure_loaded() -> void:
	if _loaded:
		return
	_loaded = true
	var files: Array[String] = []
	_collect(SCRIPT_DIR, files)
	if files.is_empty():
		_refs = _read_cache()
		return
	_refs = scan(files)
	if OS.has_feature("editor"):
		_write_cache(_refs)


static func _collect(dir: String, out: Array[String]) -> void:
	var d: DirAccess = DirAccess.open(dir)
	if d == null:
		return
	for sub: String in d.get_directories():
		_collect(dir.path_join(sub), out)
	for f: String in d.get_files():
		if f.ends_with(".gd"):
			out.append(dir.path_join(f))


## Scans the given script files (public for the smoke test).
static func scan(files: Array[String]) -> Dictionary:
	var by_key: Dictionary = {}          # RulesDB key -> rule name
	for n: String in RulesDB.names():
		by_key[RulesDB.make_key(n)] = n
	var re_str: RegEx = RegEx.create_from_string("\"((?:[^\"\\\\\\n]|\\\\.)*)\"")
	var re_func: RegEx = RegEx.create_from_string("^\\s*(?:static\\s+)?func\\s+([A-Za-z0-9_]+)")
	var re_class: RegEx = RegEx.create_from_string("^class_name\\s+([A-Za-z0-9_]+)")
	var out: Dictionary = {}
	files.sort()
	for path: String in files:
		var text: String = FileAccess.get_file_as_string(path)
		if text == "":
			continue
		var cls: String = path.get_file().get_basename()
		var fn: String = ""
		var is_test: bool = TEST_PATHS.any(func(p: String) -> bool: return path.begins_with(p))
		var lines: PackedStringArray = text.split("\n")
		for i in lines.size():
			var line: String = lines[i].trim_suffix("\r")      # files saved with Windows line ends
			var m: RegExMatch = re_class.search(line)
			if m != null:
				cls = m.get_string(1)
			m = re_func.search(line)
			if m != null:
				fn = m.get_string(1)
			elif line.strip_edges() != "" and not line.begins_with("\t") and not line.begins_with(" ") and not line.begins_with("#"):
				fn = ""                          # back at the top of the file (a const / var)
			if line.strip_edges().begins_with("#"):
				continue
			var seen: Dictionary = {}
			for sm: RegExMatch in re_str.search_all(line):
				var lit: String = sm.get_string(1).strip_edges()
				if lit.length() < 2 or lit.length() > 40 or lit == lit.to_lower():
					continue                     # rule names are capitalised; "smoke" / "heat" are keys and searches
				for c: String in RulesDB.candidates(lit):
					if not by_key.has(c):
						continue
					var rule: String = by_key[c]
					if seen.has(rule):
						break
					seen[rule] = true
					var code: String = line.strip_edges()
					if code.length() > MAX_CODE:
						code = code.substr(0, MAX_CODE - 3) + "..."
					if not out.has(rule):
						out[rule] = []
					(out[rule] as Array).append({"path": path, "line": i + 1,
							"func": "%s.%s()" % [cls, fn] if fn != "" else cls, "code": code, "test": is_test})
					break
	return out


static func _read_cache() -> Dictionary:
	if not FileAccess.file_exists(CACHE_FILE):
		return {}
	var parsed: Variant = JSON.parse_string(FileAccess.get_file_as_string(CACHE_FILE))
	if typeof(parsed) != TYPE_DICTIONARY or typeof((parsed as Dictionary).get("refs")) != TYPE_DICTIONARY:
		return {}
	var out: Dictionary = (parsed as Dictionary)["refs"]
	for k in out:
		for r: Dictionary in out[k]:
			r["line"] = int(r["line"])
	return out


static func _write_cache(refs_by_rule: Dictionary) -> void:
	var data: Dictionary = {"_help": "Made by RuleCode (scripts/rules/rule_code.gd) when the program runs from the editor: "
			+ "where the code names each special rule. Read only by exported builds; do not edit.", "refs": refs_by_rule}
	var text: String = JSON.stringify(data, "\t", true)
	if FileAccess.file_exists(CACHE_FILE) and FileAccess.get_file_as_string(CACHE_FILE) == text:
		return
	var f: FileAccess = FileAccess.open(CACHE_FILE, FileAccess.WRITE)
	if f != null:
		f.store_string(text)
