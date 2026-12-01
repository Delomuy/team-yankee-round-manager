class_name CardsSection
extends VBoxContainer
## The Cards tab of the Library (LibrarySection). Two pages:
##   1. Nations:   an "All nations" card and one card per nation (its colour, how many cards of each kind, the cards
##                 made or changed in the program, deleted cards) - like the Formations tab
##   2. The cards: the card browser (CardBrowser, card_editing on) opened on the nation clicked ("All nations" = no
##                 nation filter); "< Back to all nations" returns to page 1
## New nations and every import / export are in the Import, export and print window (ExportDialog).

const NATION_CARD := Vector2(300, 170)

var browser: CardBrowser
var _nations_page: VBoxContainer
var _nation_flow: HFlowContainer


func _init() -> void:
	size_flags_vertical = Control.SIZE_EXPAND_FILL

	# ---- page 1: nations
	_nations_page = UIUtil.vbox(8)
	_nations_page.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var top: HBoxContainer = UIUtil.hbox(10)
	var h: Label = UIUtil.heading("Cards of every nation")
	h.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	top.add_child(h)
	var b: Button = UIUtil.button("Flags and emblems...", func() -> void: FlagsEmblemsDialog.open(self))
	b.tooltip_text = "The nation flags and emblems used on printed cards (Import, export and print > Print cards...)"
	top.add_child(b)
	_nations_page.add_child(top)
	_nations_page.add_child(UIUtil.note("Click a nation to see its cards, or 'All nations' to see every card. "
			+ "New nations and imports are in Import, export and print (top right)."))
	_nation_flow = HFlowContainer.new()
	_nation_flow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_nation_flow.add_theme_constant_override("h_separation", 14)
	_nation_flow.add_theme_constant_override("v_separation", 14)
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.add_child(_nation_flow)
	_nations_page.add_child(scroll)
	add_child(_nations_page)

	# ---- page 2: the card browser
	browser = CardBrowser.new()
	browser.name = "CardList"
	browser.card_editing = true                        # New card, Edit / Copy / Delete
	browser.size_flags_vertical = Control.SIZE_EXPAND_FILL
	browser.set_back_text("< Back to all nations")
	browser.back_requested.connect(show_nations)
	add_child(browser)
	show_nations()


func _show(page: Control) -> void:
	for p: Control in [_nations_page, browser]:
		p.visible = p == page


## Which page is shown: "nations" or "cards".
func page() -> String:
	return "cards" if browser.visible else "nations"


## Redraws the page shown (cards or nations may have been made, imported or deleted elsewhere).
func refresh_page() -> void:
	if page() == "nations":
		show_nations()
	else:
		browser.refresh_nations()


# ------------------------------------------------------------------ page 1

func show_nations() -> void:
	UIUtil.clear_children(_nation_flow)
	var counts: Dictionary = {}               # nation -> [all, armoured, ground, air, transports, yours]
	var total: int = 0
	for u: UnitData in UnitDatabase.units.values():
		if not counts.has(u.nation):
			counts[u.nation] = [0, 0, 0, 0, 0, 0]
		var c: Array = counts[u.nation]
		if u.is_attachment:
			c[4] += 1
		else:
			c[0] += 1
			c[1 + u.category] += 1
			total += 1
		if UnitDatabase.is_custom(String(u.id)):
			c[5] += 1
	var nations: Array = UnitDatabase.get_nations()
	_nation_flow.add_child(_all_card(nations.size(), total))
	for n: String in nations:
		_nation_flow.add_child(_nation_card(n, counts.get(n, [0, 0, 0, 0, 0, 0])))
	_show(_nations_page)


func _all_card(nations: int, cards: int) -> Control:
	var v: VBoxContainer = UIUtil.vbox(4)
	v.custom_minimum_size = NATION_CARD - Vector2(20, 20)
	v.add_child(UIUtil.title_bar(Lang.t("All nations"), "", AppTheme.BROWN, 20))
	v.add_child(UIUtil.bold_label(Lang.t("%d cards") % cards, 16, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	v.add_child(UIUtil.label(Lang.t("%d nations") % nations, UIUtil.MUTED))
	return UIUtil.clickable_card(v, AppTheme.BROWN, show_cards.bind(""), "Every card of every nation")


func _nation_card(n: String, c: Array) -> Control:
	var v: VBoxContainer = UIUtil.vbox(4)
	v.custom_minimum_size = NATION_CARD - Vector2(20, 20)
	var color: Color = CardTile.nation_color_for(n)
	v.add_child(UIUtil.title_bar(RulesDB.nation_label(n), "", color, 20, n))
	v.add_child(UIUtil.bold_label(Lang.t("%d cards") % int(c[0]), 16, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	v.add_child(UIUtil.label(Lang.t("%d armoured, %d ground, %d air") % [int(c[1]), int(c[2]), int(c[3])], UIUtil.MUTED))
	if int(c[4]) > 0:
		v.add_child(UIUtil.label(Lang.t("%d transports") % int(c[4]), UIUtil.MUTED))
	var extra: PackedStringArray = []
	if int(c[5]) > 0:
		extra.append(Lang.t("%d made or changed by you") % int(c[5]))
	var gone: int = UnitDatabase.deleted_cards(n).size()
	if gone > 0:
		extra.append(Lang.t("%d deleted") % gone)
	if NationDB.is_added(n):
		extra.append(Lang.t("added nation"))
	if not extra.is_empty():
		var l: Label = UIUtil.label(", ".join(extra), AppTheme.BROWN)
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		l.custom_minimum_size = Vector2(NATION_CARD.x - 30.0, 0)
		v.add_child(l)
	return UIUtil.clickable_card(v, color, show_cards.bind(n), Lang.t("Open the cards of %s") % RulesDB.nation_label(n))


# ------------------------------------------------------------------ page 2

## Opens the card browser on `nation` ("" = all nations).
func show_cards(nation: String) -> void:
	browser.set_nation(nation)                         # first: the cards of this nation are built first
	_show(browser)
