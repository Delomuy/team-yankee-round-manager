class_name FormationsSection
extends VBoxContainer
## The Formations tab of the Library (LibrarySection). Four pages:
##   1. Nations:    one card per nation (its colour, how many formations, its divisions)
##   2. A nation:   one card per formation (division, name, HQ card, compulsory / optional slots, what is missing)
##                  and "+ New formation"
##   3. Preview:    the formation laid out like the army formation screen (FormationScreen.open_preview): click cards
##                  to try out choices and see the points; "Edit formation" opens the editor
##   4. Editor:     the formation editor (FormationEditor), only reached from "Edit formation" / "+ New formation"

signal formations_changed

const NATION_CARD := Vector2(300, 190)
const FORMATION_CARD := Vector2(300, 170)

var _nations_page: VBoxContainer
var _nation_flow: HFlowContainer
var _nation_page: VBoxContainer
var _nation_title: Label
var _formation_flow: HFlowContainer
var _preview: FormationScreen
var _editor: FormationEditor
var _nation: String = ""                 # the nation shown on page 2
var _editor_from_preview: bool = false   # where the editor's Back button leads


## A new one (scenes/formations_section.tscn).
static func make() -> FormationsSection:
	return (load("res://scenes/formations_section.tscn") as PackedScene).instantiate()


func _notification(what: int) -> void:
	if what != NOTIFICATION_SCENE_INSTANTIATED:
		return
	_nations_page = %NationsPage
	_nation_flow = %Nations
	_nation_page = %NationPage
	_nation_title = %NationTitle
	_formation_flow = %Formations
	_editor = %Editor
	(%BackToNations as Button).pressed.connect(show_nations)
	(%NewFormation as Button).pressed.connect(func() -> void: open_editor(_nation, "", true))
	_preview = FormationScreen.make()               # scenes/formation_screen.tscn
	_preview.back_requested.connect(func() -> void: show_nation(_nation))
	_preview.edit_requested.connect(func(fid: String) -> void: open_editor(_nation, fid, false, true))
	add_child(_preview)
	_editor.formations_changed.connect(func() -> void: formations_changed.emit())
	_editor.back_requested.connect(_on_editor_back)
	show_nations()


func _show(page: Control) -> void:
	for p: Control in [_nations_page, _nation_page, _preview, _editor]:
		p.visible = p == page


## Redraws the page shown (formations or nations may have changed elsewhere).
func refresh_page() -> void:
	match page():
		"nations":
			show_nations()
		"nation":
			show_nation(_nation)
		"preview":
			var f: FormationData = _preview._army.main_formation() if _preview._army != null else null
			if f == null or FormationDB.get_formation(f.id) == null:
				show_nation(_nation)


## Which page is shown: "nations", "nation", "preview" or "editor".
func page() -> String:
	if _nation_page.visible:
		return "nation"
	if _preview.visible:
		return "preview"
	if _editor.visible:
		return "editor"
	return "nations"


# ------------------------------------------------------------------ page 1

func show_nations() -> void:
	UIUtil.clear_children(_nation_flow)
	for n: String in UnitDatabase.get_nations():
		_nation_flow.add_child(_nation_card(n))
	_show(_nations_page)


func _nation_card(n: String) -> Control:
	var forms: Array = FormationDB.for_nation(n)
	var filled: int = 0
	for f: FormationData in forms:
		if not f.slots.is_empty():
			filled += 1
	var v: VBoxContainer = UIUtil.vbox(4)
	v.custom_minimum_size = NATION_CARD - Vector2(20, 20)
	v.add_child(UIUtil.title_bar(RulesDB.nation_label(n).to_upper(), "", CardTile.nation_color_for(n), 20, n))
	v.add_child(UIUtil.bold_label(Lang.t("%d formation(s)") % forms.size(), 16, UIDefs.INK, HORIZONTAL_ALIGNMENT_LEFT))
	v.add_child(UIUtil.label(Lang.t("%d with slots, %d still blank") % [filled, forms.size() - filled], UIDefs.MUTED))
	var divs: PackedStringArray = FormationDB.divisions(n)
	var dl: Label = UIUtil.label(Lang.t("Divisions: ") + (", ".join(divs) if not divs.is_empty() else "none yet"), UIDefs.BROWN)
	dl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	dl.custom_minimum_size = Vector2(NATION_CARD.x - 30.0, 0)
	v.add_child(dl)
	var cards: int = 0
	for u: UnitData in UnitDatabase.units.values():
		if u.nation == n:
			cards += 1
	v.add_child(UIUtil.label(Lang.t("%d cards%s") % [cards, "  (added nation)" if NationDB.is_added(n) else ""], UIDefs.MUTED))
	return UIActions.clickable_card(v, CardTile.nation_color_for(n), show_nation.bind(n),
			Lang.t("Open the formations of %s") % RulesDB.nation_label(n))


# ------------------------------------------------------------------ page 2

func show_nation(n: String) -> void:
	_nation = n
	_nation_title.text = Lang.t("%s  -  formations") % RulesDB.nation_label(n)
	UIUtil.clear_children(_formation_flow)
	var list: Array = FormationDB.for_nation(n)
	list.sort_custom(func(a: FormationData, b: FormationData) -> bool: return a.full_name().naturalnocasecmp_to(b.full_name()) < 0)
	for f: FormationData in list:
		_formation_flow.add_child(_formation_card(f))
	if list.is_empty():
		_formation_flow.add_child(UIUtil.note(Lang.t("%s has no formations yet. Press + New formation.") % RulesDB.nation_label(n)))
	_show(_nation_page)


func _formation_card(f: FormationData) -> Control:
	var v: VBoxContainer = UIUtil.vbox(3)
	v.custom_minimum_size = FORMATION_CARD - Vector2(20, 20)
	var top: HBoxContainer = UIUtil.hbox(6)
	var div: Label = UIUtil.label(f.division if f.division != "" else "(no division)", UIDefs.BROWN)
	div.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	div.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	top.add_child(div)
	var pics: TextureRect = UIUtil.formation_icons(f, 28)
	if pics != null:
		top.add_child(pics)
	v.add_child(top)
	var nm: Label = UIUtil.bold_label(f.name, 16, UIDefs.INK, HORIZONTAL_ALIGNMENT_LEFT)
	nm.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	nm.custom_minimum_size = Vector2(FORMATION_CARD.x - 30.0, 0)
	v.add_child(nm)
	var hq: UnitData = f.hq_unit()
	v.add_child(UIUtil.label(Lang.t("HQ: %s") % (hq.display_name if hq != null else f.hq), Color(0.25, 0.25, 0.25)))
	var comp: int = 0
	for s in f.slots:
		if bool(s["compulsory"]):
			comp += 1
	v.add_child(UIUtil.label(Lang.t("%d compulsory, %d optional slots") % [comp, f.slots.size() - comp], UIDefs.MUTED))
	var p: PackedStringArray = f.problems()
	var state: Label = UIUtil.label("Ready" if p.is_empty() else Lang.t("To check: ") + p[0] + ("" if p.size() == 1 else " (+%d)" % (p.size() - 1)),
			UIDefs.GOOD if p.is_empty() else UIDefs.WARN)
	state.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	state.custom_minimum_size = Vector2(FORMATION_CARD.x - 30.0, 0)
	v.add_child(state)
	return UIActions.clickable_card(v, CardTile.nation_color_for(f.nation), show_preview.bind(f.id), Lang.t("Open %s") % f.full_name())


# ------------------------------------------------------------------ pages 3 and 4

func show_preview(formation_id: String) -> void:
	var f: FormationData = FormationDB.get_formation(formation_id)
	if f == null:
		show_nation(_nation)
		return
	_nation = f.nation
	_preview.open_preview(formation_id)
	_show(_preview)


## Opens the editor on `nation` / `formation_id`; `new` makes a new formation. `from_preview`: Back returns to the
## preview of that formation, otherwise to the nation page.
func open_editor(n: String, formation_id: String, new: bool, from_preview: bool = false) -> void:
	_nation = n
	_editor_from_preview = from_preview
	_editor.set_back_text("< Back to the formation" if from_preview else Lang.t("< Back to %s") % RulesDB.nation_label(n))
	_show(_editor)
	if new:
		_editor.start_new(n)
	else:
		_editor.open_for(n, formation_id)


func _on_editor_back() -> void:
	var f: FormationData = _editor.current()
	if _editor_from_preview and f != null:
		show_preview(f.id)
	else:
		show_nation(f.nation if f != null else _nation)
