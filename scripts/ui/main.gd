extends Control
## Root of the program "TY helper". Opens on the start menu (MainMenu); its buttons open the sections Unit library (every
## nation's cards and formations: browse, make and change them), Rule library (core rules and special rules), Armies (army
## building with points), Battle (the round manager), Test range (two test units) and Settings. The sections live in a TabContainer with its tab bar hidden; the bar on top leads back to the menu
## and to the other sections.

const SECTIONS := ["Menu", "Unit library", "Rule library", "Armies", "Battle", "Test range", "Settings"]

var _tabs: TabContainer
var _nav: HBoxContainer
var _nav_frame: Control
var _nav_buttons: Dictionary = {}               # section name -> Button
const MENU_SCENE := preload("res://scenes/main_menu.tscn")
const SETTINGS_SCENE := preload("res://scenes/settings.tscn")
const RULES_SCENE := preload("res://scenes/rule_library.tscn")

var _menu: CenterContainer                     # csharp/MainMenu.cs
var _builder: ArmyBuilderScreen
var _battle: Control = null
var _formations_dirty: bool = false             # formations were edited since the Armies section was last shown
var _library: LibrarySection                    # tabs Cards / Formations, each with its own nation cards
var _rules: RuleLibrary


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	add_to_group(CardDefs.DATA_GROUP)          # redraws the pages after imports / a new nation
	Lang.apply(AppSettings.language())             # Settings > Program settings > Language (lang/<code>.json)
	AppSettings.apply_display_mode()               # Settings > Program settings > Window (fullscreen, windowed ...)
	theme = AppTheme.build()                       # parchment look for the whole interface
	get_window().theme = theme                     # also popups added straight to the window (confirmations ...)
	get_window().title = AppSettings.program_name()
	AppSettings.apply_window_icon()                # the start menu's title picture, else res://icon.svg
	var backdrop: Panel = Panel.new()
	backdrop.add_theme_stylebox_override("panel", Paper.style(Color(0.97, 0.96, 0.93), 0, 0))
	backdrop.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	backdrop.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(backdrop)

	var root: VBoxContainer = UIUtil.vbox(0)
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	add_child(root)

	# ---- navigation bar (hidden on the menu)
	_nav = UIUtil.hbox(6)
	for s: String in SECTIONS:
		var b: Button = UIActions.button("< Menu" if s == "Menu" else s, open_section.bind(s))
		b.custom_minimum_size = Vector2(110, 34)
		b.toggle_mode = true
		_nav_buttons[s] = b
		_nav.add_child(b)
	var gap: Control = Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_nav.add_child(gap)
	var export_btn: Button = UIActions.button("Import, export and print...", func() -> void: ExportDialog.open(self, _current_army()))
	export_btn.custom_minimum_size = Vector2(110, 34)
	export_btn.tooltip_text = "Print cards and 3D tokens, model lists, .zip backups, imports and new nations"
	_nav.add_child(export_btn)
	_nav_frame = UIUtil.paper_frame(_nav, UIDefs.EDGE, 6, 8, 4, 1, Color.WHITE, Color(0, 0, 0, 0))
	root.add_child(_nav_frame)

	_tabs = TabContainer.new()
	_tabs.tabs_visible = false
	_tabs.size_flags_vertical = Control.SIZE_EXPAND_FILL
	root.add_child(_tabs)

	_menu = MENU_SCENE.instantiate()
	_menu.OpenRequested.connect(open_section)
	_tabs.add_child(_menu)

	# Unit library: tab Cards (nations -> card browser), tab Formations (nations -> formations -> preview -> editor)
	_library = LibrarySection.make()
	_library.name = "Unit library"
	_library.formations_changed.connect(func() -> void: _formations_dirty = true)
	_tabs.add_child(_library)

	_rules = RULES_SCENE.instantiate()                      # Rule library: core rules + special rules, nested menus and a search bar
	_rules.name = "Rule library"
	_tabs.add_child(_rules)

	_builder = ArmyBuilderScreen.make()
	_builder.name = "Armies"
	_builder.battle_requested.connect(_start_battle)
	_tabs.add_child(_builder)

	_set_battle_tab(_placeholder())

	var lab: TestLab = TestLab.make()                # two configurable test units to try every rule situation
	lab.name = "Test range"
	_tabs.add_child(lab)

	var settings: SettingsScreen = SETTINGS_SCENE.instantiate()
	settings.TitleChanged.connect(_menu.RefreshTitle)
	settings.SectionsChanged.connect(apply_hidden_sections)
	_tabs.add_child(settings)

	apply_hidden_sections()
	open_section("Menu")


## Settings > Hide the Battle and Test range sections: their buttons leave the start menu and the navigation bar and
## Armies loses Start battle. A battle already running keeps its page (reached again when the setting is unticked).
func apply_hidden_sections() -> void:
	_menu.RefreshSections()
	_builder.refresh_sections()
	for s: String in _nav_buttons:
		(_nav_buttons[s] as Button).visible = not _menu.IsHidden(s)


## Shows a section ("Menu", "Unit library", "Rule library", "Armies", "Battle", "Test range", "Settings").
func open_section(section: String) -> void:
	var idx: int = SECTIONS.find(section)
	if idx < 0 or _menu.IsHidden(section):
		return
	if section == "Armies" and _formations_dirty:
		_formations_dirty = false
		_builder.formations_changed()
	if section == "Unit library":
		_library.refresh_page()                     # counts may have changed (cards made, imported or deleted)
	if section == "Rule library":
		_rules.show_intro()                         # every visit starts with what the section is for
	_tabs.current_tab = idx
	_nav_frame.visible = section != "Menu"
	for s in _nav_buttons:
		(_nav_buttons[s] as Button).set_pressed_no_signal(s == section)


## Import, export and print imported data or added a nation (ExportDialog calls the group "data_listeners"): every
## page that shows cards, nations, formations or saved armies is drawn again.
func on_data_changed() -> void:
	_formations_dirty = true
	_library.refresh_all()
	_builder.refresh_saved()


## The army being edited in the Armies section (null elsewhere): the export window starts on it.
func _current_army() -> Army:
	if _tabs.current_tab == SECTIONS.find("Armies"):
		return _builder.current_army()
	return null


func _placeholder() -> Control:
	var l: Label = Label.new()
	l.text = "No battle yet. Build the armies in Armies and press 'Start battle'."
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	return l


func _set_battle_tab(node: Control) -> void:
	if _battle != null:
		_tabs.remove_child(_battle)
		_battle.queue_free()
	_battle = node
	_battle.name = "Battle"
	_tabs.add_child(_battle)
	_tabs.move_child(_battle, SECTIONS.find("Battle"))   # keep the order of SECTIONS


func _start_battle() -> void:
	var state: BattleState = BattleState.new()
	state.activation_mode = AppSettings.alternate_activations()
	var names: Array = []
	for i in ArmyManager.armies.size():
		names.append((ArmyManager.armies[i] as Army).army_name)
	state.setup(names, ArmyManager.battle_teams)
	state.stats = BattleStats.new()                 # battle statistics, saved when the battle ends (Settings > Battle statistics)
	state.stats.begin(state)
	var screen: BattleScreen = BattleScreen.make()
	_set_battle_tab(screen)
	screen.start(state)
	screen.back_requested.connect(open_section.bind("Armies"))
	open_section("Battle")
