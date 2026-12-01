class_name LibrarySection
extends VBoxContainer
## The Library section of the main menu: every nation's cards and formations (user request 2026-11-23, replacing the
## separate Cards and Formations sections). Two tabs, like the battle screen's (a visible TabContainer), each its own
## submenu that remembers its page while the other tab is shown:
##   Cards       CardsSection: nation cards -> the card browser of a nation (or all)
##   Formations  FormationsSection: nation cards -> formation cards -> preview -> editor
## New nations and every import / export are in the Import, export and print window (ExportDialog).

## A formation was made, changed or deleted (main tells the Armies section the next time it opens).
signal formations_changed

const TAB_CARDS := 0
const TAB_FORMATIONS := 1

var cards: CardsSection
var formations: FormationsSection
var _tabs: TabContainer


func _init() -> void:
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	_tabs = TabContainer.new()
	_tabs.size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_child(_tabs)

	cards = CardsSection.new()
	_add_tab(cards, Lang.t("Cards"))

	formations = FormationsSection.new()
	formations.formations_changed.connect(func() -> void: formations_changed.emit())
	_add_tab(formations, Lang.t("Formations"))

	_tabs.current_tab = TAB_CARDS
	_tabs.tab_changed.connect(func(_i: int) -> void: refresh_page())


func _add_tab(page: Control, tab_title: String) -> void:
	page.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	page.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_tabs.add_child(page)
	_tabs.set_tab_title(_tabs.get_tab_count() - 1, tab_title)


## Shows one of the tabs (TAB_CARDS, TAB_FORMATIONS).
func show_tab(i: int) -> void:
	_tabs.current_tab = i


## The tab shown (TAB_CARDS, TAB_FORMATIONS).
func current_tab() -> int:
	return _tabs.current_tab


## Redraws the tab shown (cards, formations or nations may have been made, imported or deleted elsewhere).
func refresh_page() -> void:
	if _tabs.current_tab == TAB_CARDS:
		cards.refresh_page()
	else:
		formations.refresh_page()


## Both tabs (after an import or a new nation).
func refresh_all() -> void:
	cards.refresh_page()
	formations.refresh_page()
