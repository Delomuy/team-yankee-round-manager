class_name CardPrintDialog
extends ConfirmationDialog
## "Print cards..." (Import, export and print, ExportDialog): prints cards to an A4 PDF (CardPrint), each
## card 11 x 8 cm, 4 a page. The cards come from one of the players' armies or from a whole nation; every card has a
## tick box, so cards can be left out before the PDF is made. Options: double-sided (fronts and backs line up, and
## over which edge the printer turns the sheet) or single-sided (front and back side by side), one card per unit or per
## card (armies only), and PNG pictures of the pages. "Review cards one by one..." (CardReviewDialog) shows each ticked
## card as it will be printed and sets the size and place of its picture.

const FLIP_SHORT := 0
const FLIP_LONG := 1

var _sources: Array = []                 # [{"army": Army} or {"nation": String}] in the drop-down's order
var _source_opt: OptionButton
var _list: VBoxContainer
var _checks: Array = []                  # one CheckBox per card of _cards
var _cards: Array = []                   # CardPrint card dictionaries of the source
var _duplex: CheckBox
var _flip_opt: OptionButton
var _flip_row: HBoxContainer
var _every: CheckBox
var _review_btn: Button
var _align_row: HBoxContainer
var _align_label: Label
var _png: CheckBox
var _summary: Label
var _status: Label
var _open_btn: Button
var _saved_path: String = ""
var _busy: bool = false
var _close_after: bool = false


## Opens the window on an army (`army`) or a nation (`nation`); the drop-down can switch to any other.
static func open(host: Node, army: Army = null, nation: String = "") -> CardPrintDialog:
	var d: CardPrintDialog = CardPrintDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build(army, nation)
	d.popup_centered()
	UIUtil.settle_popup(d)
	return d


func _build(army: Army, nation: String) -> void:
	title = Lang.t("Print cards")
	ok_button_text = Lang.t("Save PDF...")
	dialog_hide_on_ok = false
	confirmed.connect(_choose_file)
	canceled.connect(func() -> void:
		if _busy:
			_close_after = true                  # the drawing viewport lives in this window: free it when done
		else:
			queue_free())
	var v: VBoxContainer = UIUtil.vbox(8)
	v.custom_minimum_size = Vector2(760, 0)
	var intro: Label = UIUtil.label("Cards on A4 pages, 11 x 8 cm, 4 a page, each with its front (stats and weapons) and its back "
			+ "(sizes, points and special rules). Untick the cards you do not want.")
	UIUtil.wrap_label(intro, 760)
	v.add_child(intro)

	var src_row: HBoxContainer = UIUtil.hbox(8)
	src_row.add_child(UIUtil.label("Cards of"))
	_source_opt = OptionButton.new()
	var pick: int = 0
	for a: Army in ArmyManager.roster:
		if a == army:
			pick = _sources.size()
		_sources.append({"army": a})
		_source_opt.add_item(Lang.t("Army: %s (%s)") % [a.army_name, RulesDB.nation_label(a.nation)])
	for n: String in UnitDatabase.get_nations():
		if army == null and (n == nation or (nation == "" and not _sources.is_empty() and _sources[pick].has("army"))):
			pick = _sources.size()                 # opened for a nation (or for none: the first nation)
		_sources.append({"nation": n})
		_source_opt.add_item(Lang.t("Nation: every card of %s") % RulesDB.nation_label(n))
	_source_opt.select(pick)
	_source_opt.item_selected.connect(func(_i: int) -> void: _fill_cards())
	src_row.add_child(UIUtil.narrow(_source_opt, 420))
	v.add_child(src_row)

	var tick_row: HBoxContainer = UIUtil.hbox(6)
	tick_row.add_child(UIUtil.button("Tick all", _tick_all.bind(true)))
	tick_row.add_child(UIUtil.button("Untick all", _tick_all.bind(false)))
	v.add_child(tick_row)
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.custom_minimum_size = Vector2(0, 260)
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_list = UIUtil.vbox(2)
	_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(_list)
	v.add_child(UIUtil.paper_frame(scroll, AppTheme.EDGE, 6, 6, 4, 1))

	_duplex = UIUtil.check("Double-sided printing: every back is printed behind its front", true)
	_duplex.tooltip_text = "On: a page of 4 fronts, then a page of their 4 backs. Off: front and back side by side (2 cards a page)."
	_duplex.toggled.connect(func(_on: bool) -> void: _update())
	v.add_child(_duplex)
	_flip_row = UIUtil.hbox(8)
	_flip_row.add_child(UIUtil.label("The printer turns the sheet over its"))
	_flip_opt = OptionButton.new()
	_flip_opt.add_item("Short edge (usual for landscape pages)", FLIP_SHORT)
	_flip_opt.add_item("Long edge", FLIP_LONG)
	_flip_opt.tooltip_text = "Choose the same in the printer's double-sided setting. If the backs come out swapped, use the other one."
	_flip_row.add_child(_flip_opt)
	v.add_child(_flip_row)
	_align_row = UIUtil.hbox(8)
	var check: Button = UIUtil.button("Check front / back alignment...", func() -> void:
		var list: Array = cards()
		if list.is_empty():
			return
		var d: CardAlignDialog = CardAlignDialog.open(self, list, _flip_opt.get_selected_id() == FLIP_LONG)
		d.tree_exited.connect(func() -> void:
			if is_instance_valid(self) and is_inside_tree():
				_update()))
	check.tooltip_text = "See the fronts and backs of the first page laid over each other, and move the backs if your printer prints them a little off"
	_align_row.add_child(check)
	_align_label = UIUtil.label("")
	_align_row.add_child(_align_label)
	v.add_child(_align_row)
	_every = UIUtil.check("One card for every unit (a card taken twice is printed twice)", false)
	_every.toggled.connect(func(_on: bool) -> void: _fill_cards())
	v.add_child(_every)
	_png = UIUtil.check("Also save every page as an A4 PNG picture (print it at actual size)", false)
	_png.tooltip_text = "Next to the PDF: '<name> page 1.png', '<name> page 2.png' ... at 254 dpi. Useful if the PDF does not print well."
	v.add_child(_png)
	_summary = UIUtil.bold_label("", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT)
	v.add_child(_summary)
	var tip: Label = UIUtil.note("Print at actual size (100%, not 'fit to page').")
	v.add_child(tip)
	var row: HBoxContainer = UIUtil.hbox(8)
	_review_btn = UIUtil.button("Review cards one by one...", _review)
	_review_btn.tooltip_text = "See every ticked card as it will be printed, change the size and place of its picture, or leave it out"
	row.add_child(_review_btn)
	row.add_child(UIUtil.button("Flags and emblems...", func() -> void: FlagsEmblemsDialog.open(self, _nation())))
	_open_btn = UIUtil.button("Open the PDF", func() -> void: OS.shell_open(ProjectSettings.globalize_path(_saved_path)))
	_open_btn.visible = false
	row.add_child(_open_btn)
	v.add_child(row)
	_status = UIUtil.label("")
	UIUtil.wrap_label(_status, 760)
	v.add_child(_status)
	add_child(v)
	_fill_cards()


func _source() -> Dictionary:
	var i: int = _source_opt.selected
	return _sources[i] if i >= 0 and i < _sources.size() else {}


func _army() -> Army:
	return _source().get("army") as Army


## The nation of the source (an army's main nation).
func _nation() -> String:
	var a: Army = _army()
	return a.nation if a != null else str(_source().get("nation", ""))


## Lists the cards of the chosen source, all ticked.
func _fill_cards() -> void:
	var a: Army = _army()
	_cards = CardPrint.cards_of(a, _every.button_pressed) if a != null else CardPrint.cards_of_nation(_nation())
	_every.visible = a != null
	UIUtil.clear_children(_list)
	_checks.clear()
	for c: Dictionary in _cards:
		var u: UnitData = c["unit"]
		var cb: CheckBox = UIUtil.check("%s   %s" % [String(u.id), u.display_name], true)
		cb.toggled.connect(func(_on: bool) -> void: _update())
		_checks.append(cb)
		_list.add_child(cb)
	if _cards.is_empty():
		_list.add_child(UIUtil.note("No cards."))
	_update()


func _tick_all(on: bool) -> void:
	for cb: CheckBox in _checks:
		cb.set_pressed_no_signal(on)
	_update()


## The ticked cards.
func cards() -> Array:
	var out: Array = []
	for i in _cards.size():
		if i < _checks.size() and (_checks[i] as CheckBox).button_pressed:
			out.append(_cards[i])
	return out


## "Review cards one by one...": the ticked cards in CardReviewDialog (unticking one there unticks it here).
func _review() -> void:
	var list: Array = []
	var ticks: Array = []
	for i in _cards.size():
		if i < _checks.size() and (_checks[i] as CheckBox).button_pressed:
			list.append(_cards[i])
			ticks.append(_checks[i])
	if list.is_empty():
		return
	CardReviewDialog.open(self, list, ticks, func() -> void:
		if is_instance_valid(self) and is_inside_tree():
			_update())


func _update() -> void:
	_flip_row.visible = _duplex.button_pressed
	_align_row.visible = _duplex.button_pressed
	var seen: Vector2 = AppSettings.print_back_offset()
	_align_label.text = Lang.t("Backs moved: %s, %s") % [CardAlignDialog._mm_text(seen.x, Lang.t("right"), Lang.t("left")),
			CardAlignDialog._mm_text(seen.y, Lang.t("down"), Lang.t("up"))]
	var n: int = cards().size()
	var pages: int = CardPrint.layout(n, _duplex.button_pressed).size()
	_summary.text = Lang.t("%d of %d card(s) ticked, %d page(s)") % [n, _cards.size(), pages]
	get_ok_button().disabled = n == 0 or _busy
	_review_btn.disabled = n == 0 or _busy
	_source_opt.disabled = _busy


func _choose_file() -> void:
	if _busy:
		return
	var problem: String = CardPrint.render_problem()
	if problem != "":
		_set_status(problem, true)
		return
	var a: Army = _army()
	UIUtil.file_dialog(self, Lang.t("Save the cards as PDF"), ["*.pdf ; PDF files"], true,
			ArmyFiles._safe(a.army_name if a != null else RulesDB.nation_label(_nation())) + " cards.pdf", _export)


func _export(path: String) -> void:
	if path.get_extension().to_lower() != "pdf":
		path += ".pdf"
	_busy = true
	_update()
	_open_btn.visible = false
	var list: Array = cards()
	var err: String = await CardPrint.export_pdf(self, list, _duplex.button_pressed, path, func(done: int, total: int) -> void:
		_set_status(Lang.t("Drawing the cards: %d of %d sides ...") % [done, total], false),
		_png.button_pressed, _flip_opt.get_selected_id() == FLIP_LONG,
		CardPrint.back_shift(AppSettings.print_back_offset(), _flip_opt.get_selected_id() == FLIP_LONG))
	_busy = false
	if _close_after:
		queue_free()
		return
	_update()
	if err != "":
		_set_status(err, true)
		return
	_saved_path = path
	_open_btn.visible = true
	var text: String = Lang.t("Saved %d card(s) in %s") % [list.size(), path]
	if _png.button_pressed:
		text += "\n" + Lang.t("Pages as pictures: %s ...") % CardPrint.png_page_path(path, 1).get_file()
	_set_status(text, false)


func _set_status(text: String, bad: bool) -> void:
	_status.text = text
	UIUtil.set_color(_status, UIUtil.BAD if bad else UIUtil.GOOD)
