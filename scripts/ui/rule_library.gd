class_name RuleLibrary
extends MarginContainer
## The Rules section: every rule the program knows, as nested menus (a Tree) on the left and the chosen rule filling
## the rest. Two parts: Core rules (CoreRulesDB: data/rules/core_rules.json, from the rulebook pages and the Quick
## Reference, chapter > topic > sub-topic) and Special rules (RulesDB: the Special Rules PDF plus your own
## descriptions in data/rules/extra_rules.json; by General / category, by nation, and A-Z). The search bar narrows
## the menus to what matches (names, optionally the texts), keeping the folders around each match. A rule printed in
## several national versions shows all of them. Opening the section (show_intro) shows what it is for.

const LIST_WIDTH := 380

var _search: LineEdit
var _chk_texts: CheckBox
var _chk_code: CheckBox
var _status: Label                      # "Copied ..." after a click on a place in the code
var _count: Label
var _tree: Tree
var _text: RichTextLabel
var _model: Array = []                  # menu nodes: {title, kind ("group" / "folder" / "core" / "special"), key, children}
var _shown: Array[String] = []          # special rule names in the menu right now (unique, menu order)
var _shown_topics: Array[String] = []   # core rule ids in the menu right now
var _haystack: Dictionary = {}          # "special|name" / "core|id" -> text searched (made on first use)
var _links: Array = []                  # TreeItems the text on the right links to (meta "item|<index>")
var _current: Dictionary = {}           # the node shown on the right ({} = intro)


func _init() -> void:
	add_theme_constant_override("margin_left", 16)
	add_theme_constant_override("margin_right", 16)
	add_theme_constant_override("margin_top", 12)
	add_theme_constant_override("margin_bottom", 12)
	var row: HBoxContainer = UIUtil.hbox(12)
	add_child(row)

	# ---- left: search + menus
	var left: VBoxContainer = UIUtil.vbox(6)
	left.custom_minimum_size = Vector2(LIST_WIDTH, 0)
	left.add_child(UIUtil.heading("Rule library"))
	_search = LineEdit.new()
	_search.placeholder_text = "Search rules..."
	_search.clear_button_enabled = true
	_search.text_changed.connect(func(_t: String) -> void: _refresh_list())
	left.add_child(_search)
	var ticks: HFlowContainer = HFlowContainer.new()
	_chk_texts = UIUtil.check("Search the rule texts too", true)
	UIUtil.ink_text(_chk_texts)
	_chk_texts.toggled.connect(func(_on: bool) -> void: _refresh_list())
	ticks.add_child(_chk_texts)
	_chk_code = UIUtil.check("Only rules the program applies", false)
	UIUtil.ink_text(_chk_code)
	_chk_code.tooltip_text = "Show only the rules the program plays itself (core rules marked 'Played by the program', " \
			+ "special rules its code names)."
	_chk_code.toggled.connect(func(_on: bool) -> void: _refresh_list())
	ticks.add_child(_chk_code)
	left.add_child(ticks)
	_count = UIUtil.label("")
	left.add_child(_count)
	_tree = Tree.new()
	_tree.hide_root = true
	_tree.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED     # titles are translated before they are set
	_tree.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_tree.item_selected.connect(_on_selected)
	_tree.item_activated.connect(func() -> void:
		var it: TreeItem = _tree.get_selected()
		if it != null and it.get_first_child() != null:
			it.collapsed = not it.collapsed)
	left.add_child(_tree)
	var buttons: HBoxContainer = UIUtil.hbox(6)
	buttons.add_child(UIUtil.button("Expand all", func() -> void: _set_all_collapsed(false)))
	buttons.add_child(UIUtil.button("Collapse all", func() -> void: _set_all_collapsed(true)))
	buttons.add_child(UIUtil.button("What is this page?", show_intro))
	left.add_child(buttons)
	row.add_child(left)

	# ---- right: the explanation
	_text = RichTextLabel.new()
	_text.bbcode_enabled = true
	_text.selection_enabled = true
	_text.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED     # texts are translated before they are set
	_text.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_text.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_text.add_theme_color_override("default_color", UIUtil.INK)
	_text.meta_underlined = true
	_text.meta_clicked.connect(_on_meta)
	var right: VBoxContainer = UIUtil.vbox(4)
	right.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	right.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var frame: Control = UIUtil.paper_frame(_text, AppTheme.EDGE, 8, 16, 12, 2)
	frame.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	frame.size_flags_vertical = Control.SIZE_EXPAND_FILL
	right.add_child(frame)
	_status = UIUtil.label("")
	right.add_child(_status)
	row.add_child(right)

	_model = build_model()
	_refresh_list()
	show_intro()


# ------------------------------------------------------------------ the menus

## The menus as plain nodes: Core rules (chapters / topics) and Special rules (general by category, by nation, A-Z,
## your own). "group" nodes are fixed headings that never match a search themselves.
static func build_model() -> Array:
	var core: Dictionary = _node(Lang.t("Core rules"), "group", "")
	for c: Dictionary in CoreRulesDB.chapters():
		(core["children"] as Array).append(_core_node(c))

	var special: Dictionary = _node(Lang.t("Special rules"), "group", "")
	var general: Dictionary = _node(Lang.t("General rules"), "group", "")
	var national: Dictionary = _node(Lang.t("National rules"), "group", "")
	var own: Dictionary = _node(Lang.t("Your own rules"), "group", "")
	var a_z: Dictionary = _node(Lang.t("All special rules A-Z"), "group", "")
	var by_cat: Dictionary = {}             # category -> folder
	var by_nation: Dictionary = {}          # nation label -> folder
	for n: String in RulesDB.sorted_names():
		(a_z["children"] as Array).append(_node(n, "special", n))
		var placed: Dictionary = {}         # folder title -> true (a rule once per folder)
		for e: Dictionary in RulesDB.versions(n):
			var folder: Dictionary
			if bool(e["extra"]):
				folder = own
			elif String(e["nation"]) == "":
				var cat: String = String(e["category"]) if String(e["category"]) != "" else "Other"
				if not by_cat.has(cat):
					by_cat[cat] = _node(Lang.t(cat), "folder", "")
				folder = by_cat[cat]
			else:
				var lab: String = RulesDB.nation_label(String(e["nation"]))
				if not by_nation.has(lab):
					by_nation[lab] = _node(lab, "folder", "")
				folder = by_nation[lab]
			var fkey: String = String(folder["title"]) + "|" + String(folder["kind"])
			if placed.has(fkey):
				continue
			placed[fkey] = true
			(folder["children"] as Array).append(_node(n, "special", n))
	var cats: Array = by_cat.keys()
	cats.sort()
	for c: String in cats:
		(general["children"] as Array).append(by_cat[c])
	var nations: Array = by_nation.keys()
	nations.sort()
	for lab: String in nations:
		(national["children"] as Array).append(by_nation[lab])
	for g: Dictionary in [general, national, own, a_z]:
		if not (g["children"] as Array).is_empty():
			(special["children"] as Array).append(g)
	return [core, special]


static func _node(title: String, kind: String, key: String) -> Dictionary:
	return {"title": title, "kind": kind, "key": key, "children": []}


static func _core_node(c: Dictionary) -> Dictionary:
	var n: Dictionary = _node(String(c["name"]), "core", String(c["id"]))
	for s: Dictionary in c["children"]:
		(n["children"] as Array).append(_core_node(s))
	return n


## Filters a node: null when nothing in it is shown. A node that matches the search shows everything inside it
## (searching "Artillery" lists the whole chapter); otherwise only the branches leading to matches.
func _filter(n: Dictionary, q: String, qkey: String, inside_match: bool) -> Variant:
	var kind: String = n["kind"]
	var self_match: bool = inside_match or q == "" or (kind != "group" and _matches(n, q, qkey))
	var kids: Array = []
	for c: Dictionary in n["children"]:
		var f: Variant = _filter(c, q, qkey, self_match and kind != "group")
		if f != null:
			kids.append(f)
	var applies: bool = true
	if _chk_code.button_pressed:
		if kind == "special":
			applies = RuleCode.use_count(String(n["key"])) > 0
		elif kind == "core":
			applies = bool(CoreRulesDB.get_topic(String(n["key"])).get("applied", false))
		else:
			applies = false                 # folders show only around applied rules
	if kids.is_empty() and not (self_match and applies and kind != "group" and kind != "folder"):
		return null
	return {"node": n, "kids": kids}


func _matches(n: Dictionary, q: String, qkey: String) -> bool:
	var hay: String = String(n["title"]).to_lower()
	if n["kind"] == "special":
		hay += " " + RulesDB.make_key(String(n["key"]))
	if _chk_texts.button_pressed and (n["kind"] == "special" or n["kind"] == "core"):
		var hk: String = String(n["kind"]) + "|" + String(n["key"])
		if not _haystack.has(hk):
			_haystack[hk] = RulesDB.search_text(String(n["key"])) if n["kind"] == "special" \
					else CoreRulesDB.search_text(String(n["key"]))
		hay += " " + String(_haystack[hk])
	return hay.contains(q) or (qkey != "" and hay.contains(qkey))


func _refresh_list() -> void:
	var q: String = _search.text.strip_edges().to_lower()
	var qkey: String = RulesDB.make_key(q) if q != "" else ""
	var keep: Dictionary = _current
	_tree.clear()
	var root: TreeItem = _tree.create_item()
	_shown = []
	_shown_topics = []
	var seen: Dictionary = {}
	var reselect: TreeItem = null
	for top: Dictionary in _model:
		var f: Variant = _filter(top, q, qkey, false)
		if f != null:
			var it: TreeItem = _add_item(root, f, q != "" or _chk_code.button_pressed, seen, 0)
			if reselect == null and not keep.is_empty():
				reselect = _find_item(it, keep)
	if reselect != null:
		_tree.set_selected(reselect, 0)
		_tree.scroll_to_item(reselect)
	var n_special: int = RulesDB.names().size()
	_count.text = Lang.t("%d of %d core rules, %d of %d special rules") \
			% [_shown_topics.size(), CoreRulesDB.count(), _shown.size(), n_special]


func _add_item(parent: TreeItem, f: Dictionary, open: bool, seen: Dictionary, depth: int) -> TreeItem:
	var n: Dictionary = f["node"]
	var it: TreeItem = _tree.create_item(parent)
	it.set_text(0, String(n["title"]))
	it.set_metadata(0, n)
	var kind: String = n["kind"]
	it.set_custom_font_size(0, 17 if depth == 0 else 15)
	if kind == "group":
		it.set_custom_color(0, Color(0.45, 0.1, 0.05))
	if kind == "special":
		var key: String = n["key"]
		if not seen.has(key):
			seen[key] = true
			_shown.append(key)
		var uses: int = RuleCode.use_count(key)
		it.set_tooltip_text(0, RulesDB.nations_text(key) + ("\n" + Lang.t("Applied by the program (%d places in the code)") % uses
				if uses > 0 else ""))
	elif kind == "core":
		_shown_topics.append(String(n["key"]))
		var topic: Dictionary = CoreRulesDB.get_topic(String(n["key"]))
		it.set_tooltip_text(0, CoreRulesDB.source_line(topic) + ("\n" + Lang.t("Played by the program")
				if bool(topic.get("applied", false)) else ""))
	for k: Dictionary in f["kids"]:
		_add_item(it, k, open, seen, depth + 1)
	it.collapsed = not open and depth > 0
	return it


func _find_item(it: TreeItem, n: Dictionary) -> TreeItem:
	var m: Dictionary = it.get_metadata(0)
	if m["kind"] == n["kind"] and m["key"] == n["key"] and m["title"] == n["title"]:
		return it
	var c: TreeItem = it.get_first_child()
	while c != null:
		var r: TreeItem = _find_item(c, n)
		if r != null:
			return r
		c = c.get_next()
	return null


func _set_all_collapsed(on: bool) -> void:
	var root: TreeItem = _tree.get_root()
	if root == null:
		return
	var c: TreeItem = root.get_first_child()
	while c != null:
		c.set_collapsed_recursive(on)
		if on:
			c.collapsed = false             # keep Core rules / Special rules open
		c = c.get_next()


# ------------------------------------------------------------------ the text on the right

## Shows what the section is for and clears the selection (called when the section is opened).
func show_intro() -> void:
	_tree.deselect_all()
	_current = {}
	_links = []
	_text.text = intro_bbcode()
	_text.scroll_to_line(0)


## The purpose of the section, shown when it opens.
static func intro_bbcode() -> String:
	return "[font_size=26][b]%s[/b][/font_size]\n\n" % Lang.t("Rule library") \
			+ Lang.t("Look up any rule of the game: how a turn works, movement, shooting, artillery, assaults, and what "
				+ "every special rule does.") + "\n\n" \
			+ "[b]%s[/b]\n" % Lang.t("What is in it") \
			+ "  •  " + Lang.t("Core rules: the rulebook pages the program has and the Quick Reference, by chapter, "
				+ "topic and sub-topic, with the page they come from and whether the program plays the rule itself.") + "\n" \
			+ "  •  " + Lang.t("Special rules: the rules of the Special Rules PDF and the descriptions you wrote yourself "
				+ "in data/rules/extra_rules.json, by kind (general rules), by nation, and all from A to Z.") + "\n\n" \
			+ "[b]%s[/b]\n" % Lang.t("How to use it") \
			+ "  •  " + Lang.t("Open the menus on the left (click the arrows, or double-click a name) and click a rule "
				+ "to read it here. Clicking a menu lists what is inside it.") + "\n" \
			+ "  •  " + Lang.t("Or type in the search box: the menus shrink to the rules that match, with their menus "
				+ "opened. Untick 'Search the rule texts too' to search only the names.") + "\n" \
			+ "  •  " + Lang.t("Special rules printed differently for several nations show every version, with the book "
				+ "and page they come from.") + "\n" \
			+ "  •  " + Lang.t("Under each special rule, 'In the program's code' lists every place in the scripts that "
				+ "names it (file, line, function). Click one to copy it. Tick 'Only rules the program applies' to list "
				+ "only the rules the program plays.") + "\n\n" \
			+ Lang.t("[color=#6b6b6b]%d core rule topics, %d special rules.[/color]") \
				% [CoreRulesDB.count(), RulesDB.names().size()]


## The special rule names in the menus right now (smoke test).
func shown_names() -> Array[String]:
	return _shown


## The core rule ids in the menus right now (smoke test).
func shown_topics() -> Array[String]:
	return _shown_topics


## Searches like typing in the search box (smoke test).
func search(query: String, in_texts: bool = false, only_code: bool = false) -> void:
	_chk_texts.set_pressed_no_signal(in_texts)
	_chk_code.set_pressed_no_signal(only_code)
	_search.text = query
	_refresh_list()


## Shows a special rule as if it was clicked in the menus (smoke test). False if it is not in them.
func select_rule(rule_name: String) -> bool:
	return _select_where(func(m: Dictionary) -> bool: return m["kind"] == "special" and m["key"] == rule_name)


## Shows a core rule topic by id as if it was clicked (smoke test). False if it is not in the menus.
func select_topic(id: String) -> bool:
	return _select_where(func(m: Dictionary) -> bool: return m["kind"] == "core" and m["key"] == id)


## Shows a menu (folder) by its title as if it was clicked (smoke test).
func select_menu(title: String) -> bool:
	return _select_where(func(m: Dictionary) -> bool: return m["kind"] != "special" and m["title"] == title)


func _select_where(test: Callable) -> bool:
	var root: TreeItem = _tree.get_root()
	var it: TreeItem = root.get_next_in_tree() if root != null else null
	while it != null:
		if test.call(it.get_metadata(0)):
			var p: TreeItem = it.get_parent()
			while p != null:
				p.collapsed = false
				p = p.get_parent()
			_tree.set_selected(it, 0)
			_tree.scroll_to_item(it)
			_show_item(it)
			return true
		it = it.get_next_in_tree()
	return false


## The text on the right (smoke test).
func shown_text() -> String:
	return _text.get_parsed_text()


func _on_selected() -> void:
	var it: TreeItem = _tree.get_selected()
	if it != null:
		_show_item(it)


func _show_item(it: TreeItem) -> void:
	var m: Dictionary = it.get_metadata(0)
	_status.text = ""
	_current = m
	_links = []
	var t: String = ""
	match String(m["kind"]):
		"special":
			t = RulesDB.library_bbcode(String(m["key"])) + code_bbcode(String(m["key"]))
		"core":
			t = CoreRulesDB.topic_bbcode(String(m["key"]))
			if it.get_first_child() != null:
				t += "\n[b]%s[/b]\n" % Lang.t("More on this") + _children_bbcode(it)
		_:
			var path: PackedStringArray = []
			var p: TreeItem = it.get_parent()
			while p != null and p != _tree.get_root():
				path.insert(0, p.get_text(0))
				p = p.get_parent()
			if not path.is_empty():
				t += "[color=#6b6b6b]%s[/color]\n" % " > ".join(path).replace("[", "[lb]")
			t += "[font_size=26][b]%s[/b][/font_size]\n\n" % it.get_text(0).replace("[", "[lb]")
			t += _children_bbcode(it)
	_text.text = t
	_text.scroll_to_line(0)


## The items inside a menu as links (meta "item|<n>", n = index into _links).
func _children_bbcode(it: TreeItem) -> String:
	var t: String = ""
	var c: TreeItem = it.get_first_child()
	while c != null:
		var m: Dictionary = c.get_metadata(0)
		var inner: int = c.get_child_count()
		_links.append(c)
		t += "  •  [url=item|%d][color=#1b5fa8]%s[/color][/url]" % [_links.size() - 1, c.get_text(0).replace("[", "[lb]")]
		if m["kind"] == "special":
			t += "  [color=#6b6b6b]%s[/color]" % RulesDB.nations_text(String(m["key"])).replace("[", "[lb]")
		elif inner > 0:
			t += "  [color=#6b6b6b]%s[/color]" % (Lang.t("(%d inside)") % inner)
		t += "\n"
		c = c.get_next()
	return t


## The "In the program's code" part under a rule: every place the code names it, as clickable file:line links.
static func code_bbcode(rule_name: String) -> String:
	var t: String = "\n[color=#555555]__________________________________________[/color]\n\n"
	t += "[font_size=19][b]%s[/b][/font_size]\n" % Lang.t("In the program's code")
	var all: Array = RuleCode.refs(rule_name)
	if all.is_empty():
		return t + Lang.t("The program does not apply this rule itself: it is only described here.") + "\n"
	t += "[color=#6b6b6b]%s[/color]\n" % Lang.t("Click a place to copy it (file:line) to the clipboard.")
	for tests: bool in [false, true]:
		var part: Array = all.filter(func(r: Dictionary) -> bool: return bool(r["test"]) == tests)
		if part.is_empty():
			continue
		if tests:
			t += "\n[b]%s[/b]\n" % Lang.t("Tests (smoke test, Test range)")
		elif RuleCode.use_count(rule_name) > 0:
			t += "\n[b]%s[/b]\n" % (Lang.t("Where the program applies it (%d places)") % part.size())
		for r: Dictionary in part:
			var where: String = RuleCode.ref_text(r)
			t += "  •  [url=code|%s][color=#1b5fa8]%s[/color][/url]  [color=#6b6b6b]%s[/color]\n" \
					% [where, where, String(r["func"])]
			t += "      [code][color=#3a3a3a]%s[/color][/code]\n" % String(r["code"]).replace("[", "[lb]")
	return t


func _on_meta(meta: Variant) -> void:
	var s: String = str(meta)
	if s.begins_with("item|"):
		var i: int = int(s.trim_prefix("item|"))
		if i >= 0 and i < _links.size() and is_instance_valid(_links[i]):
			var it: TreeItem = _links[i]
			var p: TreeItem = it.get_parent()
			while p != null:
				p.collapsed = false
				p = p.get_parent()
			_tree.set_selected(it, 0)        # emits item_selected -> _show_item
			_tree.scroll_to_item(it)
		return
	if RulePopup.handle_meta(meta, self) or not s.begins_with("code|"):
		return
	var where: String = s.trim_prefix("code|")
	DisplayServer.clipboard_set(where)
	_status.text = Lang.t("Copied %s to the clipboard.") % where
