class_name ArmyBuilderScreen
extends VBoxContainer
## The Armies tab. Four pages:
##   1. each player's name, main army (nation), points limit and whether the army uses a formation (with the formation
##      picked in a drop-down beside the tick box); the + and - buttons under the list add and remove players
##   2. the overview: one block per player (units, points, models, unit-type split); click a block to edit that army.
##      Under the block of an army with a formation: its formation section (name, points, what is missing, Edit)
##   3. the army editor (card selector on the left, the army as small cards on the right)
##   4. the formation screen (FormationScreen): HQ and compulsory units at the top, additional units below
##   5. the saved armies (SavedArmiesPage): save, load, import and delete armies in saved_army/ (ArmyFiles)
## With Settings > Use formations on, every army has a formation ("Uses a formation" is always ticked).
## "Start battle" hands two armies to the round manager (it asks which two when there are more than two players).

signal battle_requested

var _setup_page: VBoxContainer
var _overview_page: VBoxContainer
var _editor: ArmyEditor
var _formation: FormationScreen
var _saved: SavedArmiesPage
var _blocks: HFlowContainer
var _dyn: CheckBox
var _status: Label
var _start_btn: Button                          # hidden while Settings > Hide the Battle and Test range sections is ticked
var _open_index: int = -1          # player whose army editor / formation screen was opened last
var _setup_rows: Array = []       # per player: {"name": LineEdit, "nation": OptionButton, "limit": SpinBox}
var _setup_problem: Label          # repeated army names (Create armies > refuses them)


const SETUP_ROW := preload("res://scenes/player_setup_row.tscn")
const COLUMN := preload("res://scenes/army_column.tscn")
const HEADERS_IN_GRID := 5                        # the column captions, always the first cells of the player grid

var _teams_dialog: AcceptDialog
var _team_picks: Array = []


## A new Armies section (scenes/armies.tscn).
static func make() -> ArmyBuilderScreen:
	return (load("res://scenes/armies.tscn") as PackedScene).instantiate()


func _ready() -> void:
	_setup_page = %SetupPage
	_overview_page = %OverviewPage
	_editor = %Editor
	_saved = %Saved
	_blocks = %Blocks
	_dyn = %DynamicPoints
	_status = %OverviewStatus
	_start_btn = %StartBattle
	_setup_problem = %SetupProblem
	(%Minus as Button).pressed.connect(_on_remove_player)
	(%Plus as Button).pressed.connect(_on_add_player)
	(%Create as Button).pressed.connect(_on_setup_done)
	(%SetupSaved as Button).pressed.connect(show_saved)
	(%Players as Button).pressed.connect(_show_setup)
	(%OverviewSaved as Button).pressed.connect(show_saved)
	_start_btn.pressed.connect(_on_start)
	_start_btn.visible = not AppSettings.hide_battle()
	_dyn.set_pressed_no_signal(ArmyManager.use_dynamic_points)
	_dyn.toggled.connect(_on_dynamic_toggled)
	_editor.back_requested.connect(_show_overview)
	_formation = FormationScreen.make()             # scenes/formation_screen.tscn
	_formation.back_requested.connect(_show_overview)
	add_child(_formation)
	_saved.back_requested.connect(_show_overview)
	_saved.roster_changed.connect(_on_roster_changed)
	_saved.army_saved.connect(func() -> void:
		if _overview_page.visible:
			_show_overview())
	_teams_dialog = %TeamsDialog
	_teams_dialog.add_cancel_button("Cancel")
	_teams_dialog.confirmed.connect(_on_teams_chosen)
	(%TeamsNote as Label).text = Lang.t("Give every player a team. Players with the same team fight together and play their turn together; ") \
			+ Lang.t("every other team is their enemy. 2 to %d players can fight, in at least two teams. Team A plays first, then B, C, D.") % BattleDefs.MAX_PLAYERS
	ArmyManager.roster_changed.connect(_on_roster_changed)
	if ArmyManager.roster.is_empty():
		ArmyManager.set_player_count(2)               # two armies: American and Soviet (ArmyManager.DEFAULT_NATIONS)
		_build_setup_page()
		_show_page(_setup_page)
	else:
		_show_overview()


## Called by main when formations were made, changed or deleted in the Formations section: redraws the page that
## shows formations (the drop-downs of page 1, the formation sections of page 2; the formation screen goes back to
## the overview).
func formations_changed() -> void:
	if _setup_page.visible:
		_save_setup()
		_build_setup_page()
	elif _overview_page.visible or _formation.visible:
		_show_overview()


func _show_page(page: Control) -> void:
	for p: Control in [_setup_page, _overview_page, _editor, _formation, _saved]:
		p.visible = p == page


## Page 5: the saved armies (save, load, delete).
func show_saved() -> void:
	if _setup_page.visible:
		_save_setup()
	_saved.refresh()
	_show_page(_saved)


## Saved armies were imported (Import, export and print): redraws the Saved armies page if it is shown.
func refresh_saved() -> void:
	if _saved != null and _saved.visible:
		_saved.refresh()


## Armies were loaded, or closed by Settings > Use formations: redraw the page that is shown (without copying the
## set-up rows back, they belong to the old roster).
func _on_roster_changed() -> void:
	if _setup_page.visible:
		_build_setup_page()
	elif _saved.visible:
		_saved.refresh()
	else:
		_show_overview()


# ------------------------------------------------------------------ page 1: players and main armies

func _build_setup_page() -> void:
	var grid: GridContainer = %PlayerGrid
	while grid.get_child_count() > HEADERS_IN_GRID:
		var old: Node = grid.get_child(HEADERS_IN_GRID)
		grid.remove_child(old)
		old.queue_free()
	_setup_rows.clear()
	_setup_problem.text = ""
	var nations: Array = UnitDatabase.get_nations()
	for i in ArmyManager.roster.size():
		var army: Army = ArmyManager.roster[i]
		var cells: Node = SETUP_ROW.instantiate()          # its five children become the cells of one grid row
		var player: Label = cells.get_node("Player")
		player.text = Lang.t("Player %d") % (i + 1)
		var name_edit: LineEdit = cells.get_node("Name")
		name_edit.text = army.army_name
		var nation_opt: OptionButton = cells.get_node("Nation")
		for n in nations:
			UIUtil.add_nation_item(nation_opt, String(n), "")
		var at: int = nations.find(army.nation)
		nation_opt.select(at if at >= 0 else i % maxi(nations.size(), 1))
		var limit: SpinBox = cells.get_node("Limit")
		limit.value = army.points_limit
		var use: CheckBox = cells.get_node("Formation/Use")
		use.button_pressed = army.use_formations
		var form_opt: OptionButton = cells.get_node("Formation/Formations")
		var row: Dictionary = {"name": name_edit, "nation": nation_opt, "limit": limit, "use": use, "formation": form_opt, "fids": []}
		_setup_rows.append(row)
		for cell: Node in cells.get_children():
			cells.remove_child(cell)
			cell.owner = null
			grid.add_child(cell)
		cells.free()
		_fill_formations(row, army)
		use.toggled.connect(_on_use_formation_toggled.bind(row))
		nation_opt.item_selected.connect(_on_setup_nation_changed.bind(row))
	(%Minus as Button).disabled = ArmyManager.roster.size() <= 2
	(%Plus as Button).disabled = ArmyManager.roster.size() >= ArmyManager.MAX_PLAYERS
	(%PlayerCount as Label).text = Lang.t("%d players") % ArmyManager.roster.size()
	(%FormationsOn as Control).visible = AppSettings.use_formations()


## Fills a row's formation drop-down with the formations of the nation picked in that row. The drop-down is shown
## only while "Uses a formation" is ticked; a nation without formations disables the tick box.
func _fill_formations(row: Dictionary, army: Army = null) -> void:
	var nations: Array = UnitDatabase.get_nations()
	var nation_opt: OptionButton = row["nation"]
	var nation: String = String(nations[nation_opt.selected]) if nation_opt.selected >= 0 and nation_opt.selected < nations.size() else ""
	var opt: OptionButton = row["formation"]
	var use: CheckBox = row["use"]
	var keep: String = ""
	if opt.selected >= 0 and opt.selected < (row["fids"] as Array).size():
		keep = str(row["fids"][opt.selected])
	elif army != null and army.main_formation() != null:
		keep = army.main_formation().id
	opt.clear()
	var fids: Array = []
	for f: FormationData in FormationDB.for_nation(nation):
		UIUtil.add_formation_item(opt, f)
		fids.append(f.id)
	row["fids"] = fids
	var at: int = fids.find(keep)
	if not fids.is_empty():
		opt.select(at if at >= 0 else 0)
	use.disabled = fids.is_empty()
	use.tooltip_text = Lang.t("No formations for %s yet (Unit library > Formations).") % RulesDB.nation_label(nation) if fids.is_empty() else ""
	if fids.is_empty():
		use.set_pressed_no_signal(false)
	if AppSettings.use_formations():                 # every army must have a formation: always ticked
		use.set_pressed_no_signal(not fids.is_empty())
		use.disabled = true
		use.tooltip_text = "Settings > Use formations is on: every army has a formation." if not fids.is_empty() \
				else Lang.t("%s has no formations, and Settings > Use formations is on: pick another nation.") % RulesDB.nation_label(nation)
	opt.visible = use.button_pressed and not fids.is_empty()


func _on_use_formation_toggled(_on: bool, row: Dictionary) -> void:
	_fill_formations(row)


func _on_setup_nation_changed(_idx: int, row: Dictionary) -> void:
	_fill_formations(row)


## Copies what is typed in the rows into the armies (also the formation: a new choice replaces the old formation
## and its units; unticking removes the formation).
func _save_setup() -> void:
	var nations: Array = UnitDatabase.get_nations()
	for i in mini(ArmyManager.roster.size(), _setup_rows.size()):
		var army: Army = ArmyManager.roster[i]
		var row: Dictionary = _setup_rows[i]
		var nm: String = (row["name"] as LineEdit).text.strip_edges()
		army.army_name = nm if nm != "" else Lang.t("Player %d") % (i + 1)
		army.nation = String(nations[(row["nation"] as OptionButton).selected])
		army.points_limit = int((row["limit"] as SpinBox).value)
		var fids: Array = row["fids"]
		var opt: OptionButton = row["formation"]
		if (row["use"] as CheckBox).button_pressed and opt.selected >= 0 and opt.selected < fids.size():
			army.use_formations = true
			army.set_main_formation(str(fids[opt.selected]))
		else:
			army.set_main_formation("")
			army.use_formations = false


func _on_add_player() -> void:
	_save_setup()
	ArmyManager.set_player_count(ArmyManager.roster.size() + 1)
	_build_setup_page()


func _on_remove_player() -> void:
	_save_setup()
	ArmyManager.set_player_count(ArmyManager.roster.size() - 1)
	_build_setup_page()


func _on_setup_done() -> void:
	_save_setup()
	var problem: String = repeated_names_problem()
	if problem != "":
		_setup_problem.text = problem
		return
	_show_overview()


## "" or which players' armies share a name (ArmyFiles.name_key: any case, any nation). Two armies of the players
## may not have one name.
static func repeated_names_problem() -> String:
	var seen: Dictionary = {}
	var out: PackedStringArray = []
	for i in ArmyManager.roster.size():
		var a: Army = ArmyManager.roster[i]
		var key: String = ArmyFiles.name_key(a.army_name)
		if seen.has(key):
			out.append(Lang.t("players %d and %d are both called %s") % [int(seen[key]) + 1, i + 1, a.army_name])
		else:
			seen[key] = i
	return "" if out.is_empty() else Lang.t("Give every army its own name: %s.") % "; ".join(out)


# ------------------------------------------------------------------ page 2: overview

## Shows or hides Start battle after Settings > Hide the Battle and Test range sections changed.
func refresh_sections() -> void:
	if _start_btn != null:
		_start_btn.visible = not AppSettings.hide_battle()


func _show_setup() -> void:
	_build_setup_page()
	_show_page(_setup_page)


func _show_overview() -> void:
	UIUtil.clear_children(_blocks)
	for i in ArmyManager.roster.size():
		var col: Control = COLUMN.instantiate()
		var army: Army = ArmyManager.roster[i]
		_blocks.add_child(col)
		var block: PlayerBlock = col.get_node("Block")
		block.setup(i, army)
		block.opened.connect(_open_editor)
		_formation_section(col, i, army)
		_save_row(col, i, army)
	_dyn.set_pressed_no_signal(ArmyManager.use_dynamic_points)
	_show_page(_overview_page)


## The formation section under an army's block: formation name, points, what is still missing, and the button that
## opens the formation screen.
func _formation_section(col: Control, index: int, army: Army) -> void:
	var box: Control = col.get_node("Formation")
	box.visible = army.use_formations
	if not army.use_formations:
		return
	var rows: Node = box.get_node("Rows")
	var f: FormationData = army.main_formation()
	var key: String = army.main_formation_key()
	(rows.get_node("NoFormation") as Control).visible = f == null
	(rows.get_node("Division") as Control).visible = f != null and f.division != ""
	(rows.get_node("NameRow") as Control).visible = f != null
	(rows.get_node("State") as Control).visible = f != null
	if f != null:
		(rows.get_node("Division") as Label).text = f.division
		(rows.get_node("NameRow/FormationName") as Label).text = Lang.t("%s   %d pts") % [f.name, army.formation_points(key)]
		var pics: TextureRect = UIUtil.formation_icons(f, 24)
		if pics != null:
			rows.get_node("NameRow/Pictures").add_child(pics)
		var problems: PackedStringArray = army.formation_problems(key)
		var state: Label = rows.get_node("State")
		state.text = "Ready to field." if problems.is_empty() else "Missing: " + "; ".join(problems)
		state.add_theme_color_override("font_color", UIDefs.GOOD if problems.is_empty() else UIDefs.BAD)
	var b: Button = rows.get_node("EditFormation")
	b.pressed.connect(_open_formation.bind(index))
	b.disabled = FormationDB.for_nation(army.nation).is_empty()
	box.set("FrameColor", UnitSheet.color_for(army.nation) if army.nation != "" else UIDefs.BROWN)


## Under each army: whether it is saved, and Save army (to saved_army/NAME_NATION_army.json).
func _save_row(col: Control, index: int, army: Army) -> void:
	var b: Button = col.get_node("SaveRow/Save")
	b.pressed.connect(_saved.save_player.bind(index))
	b.tooltip_text = Lang.t("Save to %s") % ArmyFiles.file_name(army)
	var ex: Button = col.get_node("SaveRow/Export")
	ex.pressed.connect(func() -> void: ExportDialog.open(self, army))
	ex.disabled = army.entries.is_empty()
	var l: Label = col.get_node("SaveRow/SavedState")
	l.text = SavedArmiesPage.saved_text(army)
	l.add_theme_color_override("font_color", UIDefs.GOOD if army.is_saved() else UIDefs.MUTED)


func _open_editor(index: int) -> void:
	_open_index = index
	_editor.open_player(index)
	_show_page(_editor)


func _open_formation(index: int) -> void:
	_open_index = index
	_formation.open_player(index)
	_show_page(_formation)


## The army open in the army editor or formation screen (null on the other pages): Import, export and print starts on it.
func current_army() -> Army:
	if (_editor.visible or _formation.visible) and _open_index >= 0 and _open_index < ArmyManager.roster.size():
		return ArmyManager.roster[_open_index]
	return null


func _on_dynamic_toggled(on: bool) -> void:
	ArmyManager.use_dynamic_points = on
	_show_overview()


# ------------------------------------------------------------------ battle

func _on_start() -> void:
	if ArmyManager.roster.size() == 2:
		_launch([0, 1], [0, 1])
	else:
		_ask_teams()


## More than two players: who plays (2 to 4 of them) and in which team. Players with the same team fight together,
## so 2v2, 3v1, 2v1, 1v1v1, 2v1v1 or everyone against everyone are all possible.
func _ask_teams() -> void:
	var grid: GridContainer = %TeamsGrid
	UIUtil.clear_children(grid)
	_team_picks = []
	for i in ArmyManager.roster.size():
		var a: Army = ArmyManager.roster[i]
		grid.add_child(UIUtil.bold_label(Lang.t("%s  (%s, %d pts)") % [a.army_name, RulesDB.nation_label(a.nation), a.total_points()], 14, UIDefs.INK, HORIZONTAL_ALIGNMENT_LEFT))
		var opt: OptionButton = OptionButton.new()
		opt.add_item("Not playing")
		for t in BattleDefs.TEAM_NAMES:
			opt.add_item(String(t))
		opt.select(1 + i % 2 if i < BattleDefs.MAX_PLAYERS else 0)        # A, B, A, B; the rest sit out
		opt.custom_minimum_size = Vector2(150, 0)
		grid.add_child(opt)
		_team_picks.append(opt)
	_teams_dialog.reset_size()
	_teams_dialog.popup_centered()


func _on_teams_chosen() -> void:
	var players: Array = []
	var teams: Array = []
	for i in _team_picks.size():
		var sel: int = (_team_picks[i] as OptionButton).selected
		if sel > 0:
			players.append(i)
			teams.append(sel - 1)
	_launch(players, teams)


## `players` = roster indexes that fight, `teams` = the team id (0-3) of each of them.
func _launch(players: Array, teams: Array) -> void:
	var problem: String = battle_problem(players, teams)
	if problem != "":
		_status.text = problem
		return
	_status.text = ""
	ArmyManager.clear()
	for i in players.size():
		ArmyManager.register_army(i, ArmyManager.roster[int(players[i])])
	ArmyManager.battle_teams = teams.duplicate()
	battle_requested.emit()


## "" when the battle can start, otherwise what is wrong.
static func battle_problem(players: Array, teams: Array) -> String:
	if players.size() < 2:
		return "At least two players must fight."
	if players.size() > BattleDefs.MAX_PLAYERS:
		return Lang.t("A battle has at most %d players (set the others to 'Not playing').") % BattleDefs.MAX_PLAYERS
	var distinct: Dictionary = {}
	for t in teams:
		distinct[int(t)] = true
	if distinct.size() < 2:
		return "Everybody is in the same team: put the players in at least two teams."
	for i in players:
		var army: Army = ArmyManager.roster[int(i)]
		if army.entries.is_empty():
			return Lang.t("%s has no units yet.") % army.army_name
		var wrong: PackedStringArray = army.list_problems()
		if not wrong.is_empty():
			return Lang.t("%s's army list is not legal yet: %s. Fix it in the army editor (or untick Settings > Limit unit quantities).") % [
					army.army_name, ";  ".join(wrong)]
	return ""
