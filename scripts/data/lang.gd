class_name Lang
extends RefCounted
## The language of the program. One file per language in res://lang (and user://lang, for languages added to an
## exported program): <code>.json =
##   {"code": "es", "name": "Español", "strings": {"Cards": "Cartas", "Settings": "Ajustes", ...}}
## The keys are the English texts of the program, exactly as written in the code. apply() turns the file into a Godot
## Translation, so every Label, Button, tick box, drop-down entry, tooltip and window title whose text is a key is
## shown translated, also after switching language while the program runs. Texts made with "%" in the code are
## translated where the code calls tr(); a text with no entry stays English. lang/en.json lists every key (it is the
## template for a new language; refresh it with python tools/lang_strings.py).

const DIR := "res://lang"
const USER_DIR := "user://lang"
const DEFAULT := "en"

static var _current: Translation = null
static var _code: String = DEFAULT


## Every language file: [{"code", "name"}], English first, then by name.
static func available() -> Array:
	var by_code: Dictionary = {}
	for dir: String in [DIR, USER_DIR]:
		if not DirAccess.dir_exists_absolute(dir):
			continue
		for file in DirAccess.get_files_at(dir):
			if not file.ends_with(".json"):
				continue
			var d: Dictionary = _read(dir.path_join(file))
			var code: String = str(d.get("code", file.get_basename()))
			if code != "":
				by_code[code] = {"code": code, "name": str(d.get("name", code))}
	if not by_code.has(DEFAULT):
		by_code[DEFAULT] = {"code": DEFAULT, "name": "English"}
	var out: Array = by_code.values()
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		if a["code"] == DEFAULT or b["code"] == DEFAULT:
			return a["code"] == DEFAULT
		return String(a["name"]).naturalnocasecmp_to(b["name"]) < 0)
	return out


## The text in the current language (the English text when there is no translation). Use it for texts that get
## numbers with "%": Lang.t("from %d pts") % pts. Works in static functions too (where tr() cannot be called).
static func t(text: String) -> String:
	return String(TranslationServer.translate(text))


## The language in use ("en", "es" ...).
static func current() -> String:
	return _code


## Switches the program to a language (its code). English, or a code without a file, shows the English texts.
## Returns how many texts the language file translates.
static func apply(code: String) -> int:
	if _current != null:
		TranslationServer.remove_translation(_current)
		_current = null
	_code = code if code != "" else DEFAULT
	var count: int = 0
	if _code != DEFAULT:
		var strings: Dictionary = strings_of(_code)
		var t: Translation = Translation.new()
		t.locale = _code
		for key in strings:
			var text: String = str(strings[key])
			if text != "" and text != str(key):
				t.add_message(StringName(str(key)), StringName(text))
				count += 1
		TranslationServer.add_translation(t)
		_current = t
	TranslationServer.set_locale(_code)
	return count


## The "strings" of a language file (user://lang wins over res://lang).
static func strings_of(code: String) -> Dictionary:
	for dir: String in [USER_DIR, DIR]:
		var path: String = dir.path_join(code + ".json")
		if FileAccess.file_exists(path):
			var s = _read(path).get("strings", {})
			return s if typeof(s) == TYPE_DICTIONARY else {}
	return {}


static func _read(path: String) -> Dictionary:
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if typeof(parsed) != TYPE_DICTIONARY:
		push_warning("Language file %s is not valid JSON" % path)
		return {}
	return parsed
