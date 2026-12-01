class_name CoreRulesDB
## The core rules of the game (Rules section): data/rules/core_rules.json = the rulebook pages the program has
## (relevant docs/Rules.txt) and the Quick Reference, written out in plain words. Chapters hold topics, topics may
## hold sub-topics. Every node gets an id made from its path ("shooting/saves/armour-save"). No UI.

const FILE := "res://data/rules/core_rules.json"

static var _loaded: bool = false
static var _chapters: Array = []          # nodes: {id, name, text, page, source, applied, path, children}
static var _by_id: Dictionary = {}        # id -> node
static var _source: String = ""


## Reads the file again on next use (named so it never clashes with Script.reload(), see CLAUDE.md).
static func forget_loaded() -> void:
	_loaded = false


static func _ensure_loaded() -> void:
	if _loaded:
		return
	_loaded = true
	_chapters = []
	_by_id = {}
	if not FileAccess.file_exists(FILE):
		push_warning("Core rules file not found: %s" % FILE)
		return
	var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(FILE))
	if not data is Dictionary:
		push_warning("Core rules file is not valid JSON: %s" % FILE)
		return
	_source = String((data as Dictionary).get("source", ""))
	for c: Variant in (data as Dictionary).get("chapters", []):
		if c is Dictionary:
			_chapters.append(_make(c, "", []))


static func _make(d: Dictionary, parent_id: String, parent_path: Array) -> Dictionary:
	var title: String = String(d.get("name", "?"))
	var id: String = slug(title) if parent_id == "" else parent_id + "/" + slug(title)
	while _by_id.has(id):
		id += "-2"
	var path: Array = parent_path.duplicate()
	path.append(title)
	var node: Dictionary = {
		"id": id, "name": title, "text": String(d.get("text", "")), "page": int(d.get("page", 0)),
		"source": String(d.get("source", "rulebook")), "applied": bool(d.get("applied", false)),
		"path": path, "children": [], "table": d.get("table", {}) if d.get("table", {}) is Dictionary else {},
	}
	_by_id[id] = node
	for c: Variant in d.get("children", []):
		if c is Dictionary:
			(node["children"] as Array).append(_make(c, id, path))
	return node


## "Roll to hit" -> "roll-to-hit".
static func slug(s: String) -> String:
	var out: String = ""
	for ch: String in s.to_lower():
		out += ch if (ch >= "a" and ch <= "z") or (ch >= "0" and ch <= "9") else "-"
	while out.contains("--"):
		out = out.replace("--", "-")
	return out.trim_prefix("-").trim_suffix("-")


## The chapters (each a node with "children").
static func chapters() -> Array:
	_ensure_loaded()
	return _chapters


## One node by id; {} when unknown.
static func get_topic(id: String) -> Dictionary:
	_ensure_loaded()
	return _by_id.get(id, {})


## Every node (chapters too), in book order.
static func all_topics() -> Array:
	_ensure_loaded()
	var out: Array = []
	for c: Dictionary in _chapters:
		_collect(c, out)
	return out


static func _collect(n: Dictionary, out: Array) -> void:
	out.append(n)
	for c: Dictionary in n["children"]:
		_collect(c, out)


static func count() -> int:
	_ensure_loaded()
	return _by_id.size()


## What the rules came from (the file's "source").
static func source() -> String:
	_ensure_loaded()
	return _source


## Name and text in lower case, for searching inside the rules.
static func search_text(id: String) -> String:
	var n: Dictionary = get_topic(id)
	if n.is_empty():
		return ""
	var s: String = String(n["name"]) + " " + String(n["text"])
	var table: Dictionary = n["table"]
	for row: Variant in table.get("rows", []):
		for cell: Variant in row:
			s += " " + str(cell)
	return s.to_lower()


## "Rulebook, page 34" / "Quick Reference (page 57)".
static func source_line(n: Dictionary) -> String:
	var quick: bool = String(n.get("source", "")) == "quick reference"
	if int(n.get("page", 0)) <= 0:
		return Lang.t("Quick Reference") if quick else Lang.t("Rulebook")
	return (Lang.t("Quick Reference (page %d)") if quick else Lang.t("Rulebook, page %d")) % int(n["page"])


static func _esc(s: String) -> String:
	return s.replace("[", "[lb]")


## A topic as BBCode: path, title, source, whether the program plays it, the text. Sub-topics are added by the caller.
static func topic_bbcode(id: String) -> String:
	var n: Dictionary = get_topic(id)
	if n.is_empty():
		return Lang.t("Unknown rule.")
	var path: Array = n["path"]
	var t: String = ""
	if path.size() > 1:
		t += "[color=#6b6b6b]%s[/color]\n" % _esc(" > ".join(PackedStringArray(path.slice(0, path.size() - 1))))
	t += "[font_size=26][b]%s[/b][/font_size]\n" % _esc(String(n["name"]))
	if String(n["text"]) != "" or int(n["page"]) > 0:
		t += "[color=#6b6b6b]%s[/color]" % _esc(source_line(n))
	if String(n["text"]) != "":
		t += "   " + (("[color=#2e7d32]%s[/color]" % Lang.t("Played by the program")) if bool(n["applied"]) \
				else ("[color=#8a5a00]%s[/color]" % Lang.t("Not played by the program: the players apply it")))
	t += "\n\n"
	if String(n["text"]) != "":
		t += _esc(String(n["text"])) + "\n"
	if not (n["table"] as Dictionary).is_empty():
		t += "\n" + table_bbcode(n["table"])
	return t


## A topic's "table" ({columns, rows}) as a BBCode table: brown heading row, parchment rows in two shades.
## The first column (the name) is bold. Optional "widths" = relative column widths, else the last column gets the most.
static func table_bbcode(table: Dictionary) -> String:
	var cols: Array = table.get("columns", [])
	if cols.is_empty():
		return ""
	var widths: Array = table.get("widths", [])
	var t: String = "[table=%d]" % cols.size()
	for i in cols.size():
		var ratio: int = int(widths[i]) if i < widths.size() else (3 if i == cols.size() - 1 else (2 if i <= 1 else 1))
		t += "[cell expand=%d bg=#6b2f1a padding=6,4,6,4][color=#ffffff][b]%s[/b][/color][/cell]" \
				% [ratio, _esc(Lang.t(str(cols[i])))]
	var r: int = 0
	for row: Variant in table.get("rows", []):
		var bg: String = "#efe6d2" if r % 2 == 0 else "#e2d5b8"
		for i in cols.size():
			var cell: String = _esc(str((row as Array)[i])) if i < (row as Array).size() else ""
			t += "[cell bg=%s padding=6,3,6,3]%s[/cell]" % [bg, "[b]%s[/b]" % cell if i == 0 else cell]
		r += 1
	return t + "[/table]\n"
