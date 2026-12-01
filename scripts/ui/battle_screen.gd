class_name BattleScreen
extends VBoxContainer
## The round manager for 2 to 4 players in teams.
##   - top: round, whose turn it is and the step, with the "Next step" button
##   - turn strip: every team in turn order, the one playing now highlighted
##   - below, three tabs (like the Import, export and print window):
##     Armies: one block per team with its players (in the colour of their army card), their points (and points lost)
##     and every unit as a grid of model tiles: icon, code ("IA3" = third model of infantry unit A) and name.
##     Click a unit's name to see which weapons each model fires, to change that ("Weapons per model...") and to
##     set the icon of its models ("Set icon...")
##     Current step (shown first): the panel of the current step.
##     Event log: every roll and special rule applied, with "Clear log".
## Round 0 comes first: the set-up of who rides in or on which vehicle (DeployPanel).
## A turn belongs to a team: all its players act in each step, and every other team is the enemy.
## Admin mode (the "Admin" button in the top bar, press again to leave it): under every unit tick boxes Moved / Shot /
## Pinned and Kill all / Revive all; clicking a model tile opens a menu to kill, bail out or revive that model and to
## set whether it moved or shot. Every change is written to the event log as [ADMIN].
## End of the battle (only when the battle is recorded, state.stats; not in the Test range): "End battle" asks who won
## (on points, a side, or a draw); when only one side has units left the battle ends by itself. Then the
## BattleEndScreen replaces the bars and tabs (statistics saved by BattleStats); "Back to the battle" returns.

signal back_requested

const ACTIVE := Color(0.62, 0.42, 0.05)        # gold-brown: the team playing now
const ADMIN_COLOR := Color(0.70, 0.12, 0.10)   # red frame / text of admin mode

enum AdminItem { KILL, BAIL, REVIVE, MOVED, SHOT }
const TAB_ARMIES := 0
const TAB_STEP := 1
const TAB_LOG := 2

var state: BattleState
var back_text: String = "Edit armies"            # the Test range changes this to "Test settings"
var admin_mode: bool = false

var _header: RichTextLabel
var _admin_btn: Button
var _next_btn: Button
var _strip: HBoxContainer
var _step_holder: VBoxContainer
var _teams_box: VBoxContainer
var _log: RichTextLabel
var _tabs: TabContainer
var _top: HBoxContainer
var _end_btn: Button = null
var _end_page: BattleEndScreen = null
var _end_queued: bool = false


func start(s: BattleState) -> void:
	state = s
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_theme_constant_override("separation", 6)

	# ---- top bar
	var top: HBoxContainer = UIUtil.hbox(10)
	_header = RichTextLabel.new()
	_header.bbcode_enabled = true
	_header.fit_content = true
	_header.scroll_active = false
	_header.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_header.add_theme_color_override("default_color", UIUtil.INK)
	top.add_child(_header)
	top.add_child(UIUtil.button(back_text, func() -> void: back_requested.emit()))
	_admin_btn = UIUtil.button("Admin", toggle_admin)
	_admin_btn.tooltip_text = "Admin mode: change by hand whether units moved or shot, kill and revive models. Press again to leave it"
	top.add_child(_admin_btn)
	if state.stats != null:
		_end_btn = UIUtil.button("End battle", ask_end)
		_end_btn.tooltip_text = "End the battle: say who won, then see the statistics (they are saved with the other battles)"
		top.add_child(_end_btn)
	_next_btn = UIUtil.button("Next step", _on_next)
	_next_btn.custom_minimum_size = Vector2(260, 38)
	top.add_child(_next_btn)
	add_child(top)
	_top = top

	# ---- turn strip
	_strip = UIUtil.hbox(6)
	add_child(_strip)

	# ---- body: three tabs like the Import, export and print window
	_tabs = TabContainer.new()
	_tabs.size_flags_vertical = Control.SIZE_EXPAND_FILL

	var armies_scroll: ScrollContainer = ScrollContainer.new()
	armies_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_teams_box = UIUtil.vbox(10)
	_teams_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	armies_scroll.add_child(_teams_box)
	_add_tab(armies_scroll, Lang.t("Armies"))

	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_step_holder = UIUtil.vbox(6)
	_step_holder.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_step_holder.size_flags_vertical = Control.SIZE_EXPAND_FILL     # a step panel that expands fills the tab exactly
	scroll.add_child(_step_holder)
	_add_tab(scroll, Lang.t("Current step"))

	var log_box: VBoxContainer = UIUtil.vbox(4)
	var log_top: HBoxContainer = UIUtil.hbox(8)
	var log_title: Label = UIUtil.label("Every roll and every special rule applied is written here.")
	log_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	log_top.add_child(log_title)
	log_top.add_child(UIUtil.button("Clear log", func() -> void: _log.clear()))
	log_box.add_child(log_top)
	_log = UIUtil.rich(120)
	_log.scroll_following = true
	_log.size_flags_vertical = Control.SIZE_EXPAND_FILL
	log_box.add_child(_log)
	_add_tab(log_box, Lang.t("Event log"))

	_tabs.current_tab = TAB_STEP
	add_child(_tabs)

	_end_page = BattleEndScreen.new()                  # replaces the bars and tabs when the battle ends
	_end_page.visible = false
	_end_page.back_to_battle.connect(show_battle_page)
	_end_page.armies_requested.connect(func() -> void: back_requested.emit())
	add_child(_end_page)

	for line in state.log_history:
		_log.append_text(str(line) + "\n")
	state.log_added.connect(_on_log)
	state.state_changed.connect(_update_teams)
	state.state_changed.connect(_update_next_button)     # a unit lost or bailed out can change which steps are skipped
	state.state_changed.connect(_check_over)
	state.phase_changed.connect(_on_phase_changed)
	_on_phase_changed()
	_update_teams()


# ------------------------------------------------------------------ end of the battle

## Only one side has units left (and the battle has not ended before): it ends by itself, after the current roll.
func _check_over() -> void:
	if state.stats == null or state.over or state.in_setup() or _end_queued:
		return
	if BattleStats.teams_alive(state).size() <= 1:
		_end_queued = true
		_auto_finish.call_deferred()


func _auto_finish() -> void:
	_end_queued = false
	if state.over:
		return
	var alive: Array = BattleStats.teams_alive(state)
	if alive.size() > 1:
		return
	finish_battle(int(alive[0]) if alive.size() == 1 else -1, "last")


## "End battle": who won? On points (the side that lost the smallest share of its points), one of the sides, or a draw.
func ask_end() -> void:
	var dlg: ConfirmationDialog = ConfirmationDialog.new()
	dlg.title = "End battle"
	dlg.ok_button_text = "End battle"
	var v: VBoxContainer = UIUtil.vbox(8)
	v.add_child(UIUtil.wrap_label(UIUtil.label(Lang.t("Round %d. Who won the battle? The statistics are saved and shown next; you can still go back to the battle afterwards.") % state.round_number), 520))
	var opt: OptionButton = OptionButton.new()
	var choices: Array = []                           # [winner team, how]
	var pw: int = BattleStats.points_winner(state)
	opt.add_item(Lang.t("Decide on points lost: %s") % (Lang.t("%s wins") % state.team_label(pw) if pw >= 0 else Lang.t("draw")))
	choices.append([pw, "points"])
	for t in state.turn_order:
		opt.add_item(Lang.t("%s wins") % state.team_label(int(t)))
		choices.append([int(t), "chosen"])
	opt.add_item(Lang.t("Draw"))
	choices.append([-1, "draw"])
	opt.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	v.add_child(UIUtil.narrow(opt, 520))
	var lines: PackedStringArray = []
	for t in state.turn_order:
		lines.append(Lang.t("%s: lost %d of %d points") % [state.team_label(int(t)), state.team_points_lost(int(t)), state.team_points_total(int(t))])
	v.add_child(UIUtil.label("\n".join(lines), UIUtil.MUTED))
	dlg.add_child(v)
	dlg.confirmed.connect(func() -> void:
		var c: Array = choices[maxi(opt.selected, 0)]
		finish_battle(int(c[0]), str(c[1])))
	dlg.confirmed.connect(dlg.queue_free)
	dlg.canceled.connect(dlg.queue_free)
	add_child(dlg)
	dlg.popup_centered()


## Ends the battle: `winner` = team id or -1 (draw), `how` = "last" / "chosen" / "points" / "draw". The statistics are
## saved (the same battle ended again replaces its file) and the end page is shown. -> the record.
func finish_battle(winner: int, how: String) -> Dictionary:
	if state.stats == null:
		return {}
	state.over = true
	var record: Dictionary = state.stats.finish(state, winner, how)
	var path: String = BattleStats.save_record(record)
	state.log_line("")
	state.log_line("[b]%s[/b]" % TYRules.esc(Lang.t("The battle is over: %s.") % BattleStats.result_text(record)))
	_end_page.show_record(record, path)
	_set_end_visible(true)
	if _end_btn != null:
		_end_btn.text = Lang.t("End battle again")
		_end_btn.tooltip_text = Lang.t("The battle has ended once; ending it again updates its saved statistics")
	return record


## Back from the end page to the bars and tabs of the battle.
func show_battle_page() -> void:
	_set_end_visible(false)


func is_end_shown() -> bool:
	return _end_page != null and _end_page.visible


func _set_end_visible(on: bool) -> void:
	_end_page.visible = on
	_top.visible = not on
	_strip.visible = not on
	_tabs.visible = not on


func _on_log(line: String) -> void:
	_log.append_text(line + "\n")


## A page of the tab bar (Armies / Current step / Event log).
func _add_tab(page: Control, tab_title: String) -> void:
	page.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	page.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_tabs.add_child(page)
	_tabs.set_tab_title(_tabs.get_tab_count() - 1, tab_title)


## Shows one of the tabs (TAB_ARMIES, TAB_STEP, TAB_LOG).
func show_tab(i: int) -> void:
	_tabs.current_tab = i


## Next step, past the steps the team playing has no unit for (BattleState.skip_reason; logged).
func _on_next() -> void:
	state.advance()


func _on_phase_changed() -> void:
	_update_header()
	_update_strip()
	_show_phase()


func _update_header() -> void:
	var text: String = Lang.t("[font_size=22][b]Round 0[/b]  -  [color=#8a5a00]Set-up: transports[/color][/font_size]")
	if not state.in_setup() and state.activation_mode:
		if state.active_unit == null:
			text = Lang.t("[font_size=22][b]Round %d[/b]  -  %s  -  [color=#8a5a00]choose a unit[/color][/font_size]") % [
					state.round_number, state.player_tag(state.active_player)]
		else:
			text = Lang.t("[font_size=22][b]Round %d[/b]  -  %s  -  [color=#8a5a00]%s[/color][/font_size]") % [
					state.round_number, state.tag(state.active_unit), state.phase_name()]
	elif not state.in_setup():
		text = Lang.t("[font_size=22][b]Round %d[/b]  -  %s  -  [color=#8a5a00]%s[/color][/font_size]") % [
				state.round_number, state.team_tag(state.active_team()), state.phase_name()]
	if admin_mode:
		text = text.trim_suffix("[/font_size]") + Lang.t("  [color=#b31f1a][b]ADMIN MODE[/b][/color]") + "[/font_size]"
	_header.text = text
	_update_next_button()


## The button names where it leads; steps it jumps over are named too ("Artillery Step skipped").
func _update_next_button() -> void:
	_next_btn.disabled = false
	if state.in_setup():
		_next_btn.text = Lang.t("Start round 1 (%s plays first)") % state.active_name()
		return
	if state.activation_mode and state.active_unit == null:
		_next_btn.text = Lang.t("%s: choose a unit") % state.active_name()
		_next_btn.tooltip_text = "Choose the unit that acts now on the right."
		_next_btn.disabled = true
		return
	var stop: int = state.next_stop()
	var skipped: PackedStringArray = []
	var last: int = stop if stop >= 0 else BattleState.Phase.ASSAULT + 1
	for p in range(state.phase + 1, last):
		skipped.append(Lang.t(BattleState.PHASE_NAMES[p]))
	if stop < 0 and state.activation_mode:
		var nxt: int = state.next_activation_player()
		if nxt < 0:
			_next_btn.text = Lang.t("End activation (round %d ends)") % state.round_number
		else:
			_next_btn.text = Lang.t("End activation (%s chooses next)") % str(state.player_names[nxt])
	elif stop < 0:
		_next_btn.text = Lang.t("End turn (%s plays next)") % state.team_label(state.next_team())
	else:
		_next_btn.text = Lang.t("Next step: %s") % Lang.t(BattleState.PHASE_NAMES[stop])
	if not skipped.is_empty():
		_next_btn.text += "   " + Lang.t("(skips %s: nothing to do)") % ", ".join(skipped)
		_next_btn.tooltip_text = "Steps none of your units can act in are skipped (the event log says why)."
	else:
		_next_btn.tooltip_text = ""


## The teams in turn order; the one playing now is highlighted.
func _update_strip() -> void:
	UIUtil.clear_children(_strip)
	if state.activation_mode:
		_activation_strip()
		return
	_strip.add_child(UIUtil.label("Turn order:"))
	for i in state.turn_order.size():
		var team: int = int(state.turn_order[i])
		var on: bool = team == state.active_team() and not state.in_setup()
		var pill: PanelContainer = PanelContainer.new()
		pill.add_theme_stylebox_override("panel", AppTheme.box(_team_color(team), ACTIVE if on else AppTheme.CLEAR, 3 if on else 0, 10, 12, 4))
		var text: String = state.team_label(team)
		pill.add_child(UIUtil.bold_label(("> %s <" % text) if on else text, 13, Color.WHITE))
		_strip.add_child(pill)
		if i < state.turn_order.size() - 1:
			_strip.add_child(UIUtil.label(">"))


## Alternating activations: the players in the order they choose, with how many of their units have acted.
func _activation_strip() -> void:
	_strip.add_child(UIUtil.label("Choosing order:"))
	for i in state.activation_order.size():
		var p: int = int(state.activation_order[i])
		var on: bool = p == state.active_player and not state.in_setup()
		var done: int = state.done_units(p).size()
		var total: int = done + state.waiting_units(p).size()
		var text: String = Lang.t("%s: %d/%d acted") % [str(state.player_names[p]), done, total]
		if not state.in_setup() and state.waiting_units(p).is_empty():
			text = Lang.t("%s: all acted") % str(state.player_names[p])
		var pill: PanelContainer = PanelContainer.new()
		pill.add_theme_stylebox_override("panel", AppTheme.box(state.player_color(p), ACTIVE if on else AppTheme.CLEAR, 3 if on else 0, 10, 12, 4))
		pill.add_child(UIUtil.bold_label(("> %s <" % text) if on else text, 13, Color.WHITE))
		_strip.add_child(pill)
		if i < state.activation_order.size() - 1:
			_strip.add_child(UIUtil.label(">"))


## Alternating activations, no unit chosen yet: one button per unit of the player choosing (greyed with the reason
## when it cannot act yet: HQ units act last), and the units that have already acted.
func _show_picker() -> void:
	var p: int = state.active_player
	var v: VBoxContainer = UIUtil.vbox(6)
	v.add_child(UIUtil.bold_label(Lang.t("%s: choose the unit that acts now") % str(state.player_names[p]), 16, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	v.add_child(UIUtil.note("The unit you choose plays all its steps (Starting, Movement, Shooting, Artillery, Assault), "
			+ "together with its transports; then the next player chooses one of theirs. HQ units act after every other unit."))
	var waiting: Array = state.waiting_units(p)
	if waiting.is_empty():
		v.add_child(UIUtil.label("No unit left to act."))
	for u: UnitInstance in waiting:
		var why: String = state.activation_problem(u)
		var b: Button = UIUtil.button("%s  -  %s" % [u.label, u.status_text()], func() -> void:
			if state.activate(u):
				state.skip_empty_steps())
		b.alignment = HORIZONTAL_ALIGNMENT_LEFT
		b.disabled = why != ""
		b.tooltip_text = why
		v.add_child(b)
		if why != "":
			v.add_child(UIUtil.label("      " + why, UIUtil.MUTED))
	var done: Array = state.done_units(p)
	if not done.is_empty():
		var names: PackedStringArray = []
		for u: UnitInstance in done:
			names.append(u.label)
		var l: Label = UIUtil.label(Lang.t("Already acted this round: %s") % ", ".join(names), UIUtil.MUTED)
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(l)
	_step_holder.add_child(UIUtil.paper_frame(v, AppTheme.EDGE, 8, 12, 10, 2))


func _show_phase() -> void:
	UIUtil.clear_children(_step_holder)
	var panel: StepPanel = null
	if state.in_setup():
		panel = DeployPanel.new()
		panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		_step_holder.add_child(panel)
		panel.setup(state)
		return
	if state.activation_mode and state.active_unit == null:
		_show_picker()
		return
	match state.phase:
		BattleState.Phase.STARTING:
			panel = StartingPanel.new()
		BattleState.Phase.MOVEMENT:
			panel = MovementPanel.new()
		BattleState.Phase.SHOOTING:
			panel = ShootingPanel.new()
		BattleState.Phase.ARTILLERY:
			panel = ArtilleryPanel.new()
		BattleState.Phase.ASSAULT:
			panel = AssaultPanel.new()
	if panel == null:
		return
	panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_step_holder.add_child(panel)
	panel.setup(state)


## A team of one player has that player's colour; a bigger team is brown.
func _team_color(team: int) -> Color:
	var players: Array = state.team_players(team)
	if players.size() == 1:
		return state.player_color(int(players[0]))
	return AppTheme.BROWN


## One block per team: title bar (points, points lost), then every player with each unit as a grid of model tiles.
func _update_teams() -> void:
	UIUtil.clear_children(_teams_box)
	for t in state.turn_order:
		var team: int = int(t)
		var on: bool = team == state.active_team() and not state.in_setup()
		var players: Array = state.team_players(team)
		var v: VBoxContainer = UIUtil.vbox(4)
		var title: String = BattleState.TEAM_NAMES[team] if players.size() > 1 else str(state.player_names[players[0]])
		var caption: String = Lang.t("%s%d pts  -  %d lost") % [Lang.t("PLAYING NOW  -  ") if on else "", state.team_points_total(team), state.team_points_lost(team)]
		v.add_child(UIUtil.title_bar(title, caption, _team_color(team), 17, _player_nation(int(players[0])) if players.size() == 1 else ""))
		for p in players:
			_add_player(v, int(p), players.size() > 1)
		_teams_box.add_child(UIUtil.paper_frame(v, ACTIVE if on else AppTheme.EDGE, 10, 6, 6, 4 if on else 2))


## A player's nation (the one of their first card; "" when they have no units), for the emblem in their title bar.
func _player_nation(player: int) -> String:
	if player < 0 or player >= state.units.size():
		return ""
	for u: UnitInstance in state.units[player]:
		if u.data != null and u.data.nation != "":
			return u.data.nation
	return ""


func _add_player(v: VBoxContainer, player: int, show_name: bool) -> void:
	var color: Color = state.player_color(player)
	if show_name:
		v.add_child(UIUtil.title_bar(str(state.player_names[player]),
				Lang.t("%d pts  -  %d lost") % [state.points_total(player), state.points_lost(player)], color, 14, _player_nation(player)))
	var prefix: String = str(state.player_names[player]) + ": "
	var list: Array = state.units[player]
	for i in list.size():
		var u: UnitInstance = list[i]
		var extra: String = ""
		if u.moved() and not u.is_destroyed():
			extra = "  -  " + Lang.t(UnitInstance.MOVE_NAMES[u.move_mode])
		var mark: String = ""
		if state.activation_mode and not state.in_setup() and not u.is_destroyed():
			if state.active_unit != null and state.activation_group(state.active_unit).has(u):
				mark = "> "
			elif state.activated.has(u):
				extra += Lang.t("  -  acted")
		var btn: Button = Button.new()                    # the unit's name: click for its models, weapons and icon
		btn.flat = true
		btn.alignment = HORIZONTAL_ALIGNMENT_LEFT
		btn.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
		btn.clip_text = true
		btn.text = "%s%s  -  %s%s" % [mark, u.label.trim_prefix(prefix), u.status_text(), extra]
		btn.tooltip_text = "Click: the models of this unit, their weapons and their icon"
		btn.add_theme_font_override("font", UIUtil.bold_font())
		btn.add_theme_font_size_override("font_size", 12)
		for key in ["font_color", "font_hover_color", "font_pressed_color", "font_focus_color"]:
			btn.add_theme_color_override(key, Color(0.45, 0.45, 0.45) if u.is_destroyed() else UIUtil.INK)
		btn.pressed.connect(_open_unit.bind(u))
		btn.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		var name_row: HBoxContainer = UIUtil.hbox(6)
		name_row.add_child(StepPanel.card_button(u, self))      # left of the name: the name button fills the row
		name_row.add_child(btn)
		v.add_child(name_row)
		if admin_mode:
			v.add_child(_admin_row(u))
		var flow: HFlowContainer = HFlowContainer.new()
		flow.add_theme_constant_override("h_separation", 5)
		flow.add_theme_constant_override("v_separation", 5)
		for m in u.teams:
			var tile: ModelTile = ModelTile.new().setup(u, m, color)
			if admin_mode:
				tile.tooltip_text = Lang.t("ADMIN: click to kill, bail out or revive %s, or to set whether it moved or shot") % m.code
				tile.clicked.connect(_admin_model_menu.bind(tile))
			flow.add_child(tile)
		v.add_child(flow)


# ------------------------------------------------------------------ admin mode

## The "Admin" button: the first press turns admin mode on, the next one off.
func toggle_admin() -> void:
	admin_mode = not admin_mode
	_admin_btn.text = "Admin: ON" if admin_mode else "Admin"
	_admin_btn.add_theme_color_override("font_color", ADMIN_COLOR if admin_mode else UIUtil.INK)
	for key in ["font_color", "font_hover_color", "font_pressed_color", "font_focus_color"]:
		if admin_mode:
			_admin_btn.add_theme_color_override(key, Color(1.0, 0.82, 0.78))
		else:
			_admin_btn.remove_theme_color_override(key)
	state.log_line("[color=#b31f1a][b]ADMIN[/b][/color] " + (Lang.t("Admin mode on: changes are made by hand") if admin_mode else Lang.t("Admin mode off")))
	_update_header()
	_update_teams()
	if admin_mode:
		show_tab(TAB_ARMIES)                       # admin changes are made on the Armies tab


## Under a unit's name in admin mode: Moved / Shot / Pinned tick boxes, Kill all / Revive all.
func _admin_row(u: UnitInstance) -> Control:
	var row: HFlowContainer = HFlowContainer.new()
	row.add_theme_constant_override("h_separation", 6)
	row.add_child(_admin_check("Moved", u.moved(), func(on: bool) -> void: _admin_set_moved(u, u.teams, on)))
	row.add_child(_admin_check("Shot", u.shot_this_turn, func(on: bool) -> void: _admin_set_shot(u, u.teams, on)))
	if u.can_be_pinned():
		row.add_child(_admin_check("Pinned", u.pinned, func(on: bool) -> void:
			u.pinned = on
			_admin_log(Lang.t("%s is now %s") % [state.tag(u), Lang.t("Pinned Down") if on else Lang.t("not Pinned Down")])))
	row.add_child(_admin_button("Kill all", func() -> void: _admin_set_status(u, u.teams, TeamState.Status.DESTROYED)))
	row.add_child(_admin_button("Revive all", func() -> void: _admin_set_status(u, u.teams, TeamState.Status.OK)))
	return UIUtil.paper_frame(row, ADMIN_COLOR, 6, 4, 2, 1)


func _admin_check(text: String, on: bool, action: Callable) -> CheckBox:
	var c: CheckBox = CheckBox.new()
	c.text = text
	c.button_pressed = on
	c.focus_mode = Control.FOCUS_NONE
	c.add_theme_font_size_override("font_size", 12)
	c.add_theme_color_override("font_color", UIUtil.INK)
	c.toggled.connect(func(pressed: bool) -> void: action.call(pressed); _admin_changed())
	return c


func _admin_button(text: String, action: Callable) -> Button:
	var b: Button = Button.new()
	b.text = text
	b.focus_mode = Control.FOCUS_NONE
	b.add_theme_font_size_override("font_size", 12)
	b.pressed.connect(func() -> void: action.call(); _admin_changed())
	return b


## A model tile was clicked in admin mode: Kill / Bail out / Revive and the Moved / Shot ticks of that model.
func _admin_model_menu(m: TeamState, tile: ModelTile) -> void:
	var u: UnitInstance = state.unit_of(m)
	if u == null:
		return
	var menu: PopupMenu = PopupMenu.new()
	menu.add_item(Lang.t("Kill %s (Destroyed)") % m.code, AdminItem.KILL)
	menu.add_item(Lang.t("Bail out %s") % m.code, AdminItem.BAIL)
	menu.add_item(Lang.t("Revive %s (OK)") % m.code, AdminItem.REVIVE)
	menu.set_item_disabled(menu.get_item_index(AdminItem.KILL), not m.is_alive())
	menu.set_item_disabled(menu.get_item_index(AdminItem.BAIL), m.status != TeamState.Status.OK)
	menu.set_item_disabled(menu.get_item_index(AdminItem.REVIVE), m.status == TeamState.Status.OK)
	menu.add_separator()
	menu.add_check_item("Moved this turn", AdminItem.MOVED)
	menu.set_item_checked(menu.get_item_index(AdminItem.MOVED), m.move_mode != UnitInstance.MoveMode.HALTED)
	menu.add_check_item("Shot this turn", AdminItem.SHOT)
	menu.set_item_checked(menu.get_item_index(AdminItem.SHOT), not m.fired.is_empty())
	menu.id_pressed.connect(func(id: int) -> void:
		var one: Array[TeamState] = [m]
		match id:
			AdminItem.KILL:
				_admin_set_status(u, one, TeamState.Status.DESTROYED)
			AdminItem.BAIL:
				_admin_set_status(u, one, TeamState.Status.BAILED_OUT)
			AdminItem.REVIVE:
				_admin_set_status(u, one, TeamState.Status.OK)
			AdminItem.MOVED:
				_admin_set_moved(u, one, m.move_mode == UnitInstance.MoveMode.HALTED)
			AdminItem.SHOT:
				_admin_set_shot(u, one, m.fired.is_empty())
		_admin_changed())
	menu.popup_hide.connect(menu.queue_free)
	add_child(menu)
	menu.position = Vector2i(tile.get_screen_position() + Vector2(0, tile.size.y))
	menu.popup()


## Sets the state of `models` of `u`. A destroyed carrier lets its passengers out (on foot, alive); a revived model
## whose carrier is gone stands on foot.
func _admin_set_status(u: UnitInstance, models: Array[TeamState], status: int) -> void:
	var changed: PackedStringArray = []
	for m in models:
		if m.status == status:
			continue
		m.status = status
		changed.append(m.code)
		if status == TeamState.Status.DESTROYED:
			for list in state.units:
				for pu: UnitInstance in list:
					for t in pu.teams:
						if t.carrier == m:
							t.dismount()
		elif m.carrier != null and not m.carrier.is_alive():
			m.dismount()
	if changed.is_empty():
		return
	var word: String = "Destroyed"
	if status == TeamState.Status.OK:
		word = "OK"
	elif status == TeamState.Status.BAILED_OUT:
		word = "Bailed out"
	_admin_log(Lang.t("%s: %s set to %s") % [state.tag(u), ", ".join(changed), Lang.t(word)])


## Moved on = every living model of `models` that was Halted makes a Tactical move; off = they are Halted again.
func _admin_set_moved(u: UnitInstance, models: Array[TeamState], on: bool) -> void:
	for m in models:
		if not m.is_alive():
			continue
		if on and m.move_mode == UnitInstance.MoveMode.HALTED:
			m.move_mode = UnitInstance.MoveMode.TACTICAL
			m.move_distance = clampi(u.slider_limit(UnitInstance.MoveMode.TACTICAL), 0, TYRules.STAB_LIMIT_CM)
		elif not on:
			m.move_mode = UnitInstance.MoveMode.HALTED
			m.move_distance = 0
	u.sync_movement()
	_admin_log(Lang.t("%s: %s %s") % [state.tag(u), _codes(models), Lang.t("moved (Tactical)") if on else Lang.t("did not move")])


## Shot on = the models have fired every weapon they carry; off = they have fired nothing. The unit's own record
## (fired weapons, "has shot") follows its models.
func _admin_set_shot(u: UnitInstance, models: Array[TeamState], on: bool) -> void:
	for m in models:
		m.fired.clear()
		if on and m.is_alive():
			for wi in m.weapons:
				m.fired[int(wi)] = true
	u.fired_weapons.clear()
	for t in u.teams:
		for wi in t.fired:
			u.fired_weapons[wi] = true
	u.shot_this_turn = not u.fired_weapons.is_empty() or (on and models.size() == u.teams.size())
	_admin_log(Lang.t("%s: %s %s") % [state.tag(u), _codes(models), Lang.t("shot this turn") if on else Lang.t("did not shoot")])


func _codes(models: Array[TeamState]) -> String:
	if models.size() > 1:
		return Lang.t("every model")
	return models[0].code if not models.is_empty() else ""


func _admin_log(text: String) -> void:
	state.log_line("[color=#b31f1a][b]ADMIN[/b][/color] " + text)


## After an admin change: redraw the left column and the step panel (so it no longer offers a killed model).
func _admin_changed() -> void:
	_show_phase()
	state.touch()


## A unit's name was clicked: its models, what each one can fire, "Weapons per model..." and the icon buttons.
func _open_unit(u: UnitInstance) -> void:
	var dlg: AcceptDialog = AcceptDialog.new()
	dlg.title = u.label
	dlg.ok_button_text = "Close"
	dlg.add_button("Weapons per model...", false, "weapons")
	dlg.add_button("Set icon...", false, "icon")
	dlg.add_button("Remove icon", false, "no_icon")
	dlg.add_button("Show card", false, "card")
	var r: RichTextLabel = UIUtil.rich(260)
	r.custom_minimum_size = Vector2(660, 320)
	r.add_theme_color_override("default_color", UIUtil.INK)
	r.text = models_bbcode(u)
	dlg.add_child(UIUtil.paper_frame(r, AppTheme.EDGE, 6, 10, 8, 2))
	add_child(dlg)
	dlg.custom_action.connect(_on_unit_action.bind(u, r))
	dlg.confirmed.connect(dlg.queue_free)
	dlg.canceled.connect(dlg.queue_free)
	dlg.popup_centered()


func _on_unit_action(action: StringName, u: UnitInstance, r: RichTextLabel) -> void:
	if action == &"card":
		CardView.popup(u.data, self)
	elif action == &"weapons":
		var dlg: ModelWeaponsDialog = ModelWeaponsDialog.new().setup(u.data)
		add_child(dlg)
		dlg.saved.connect(_on_weapons_saved.bind(u, r))
		dlg.confirmed.connect(dlg.queue_free)
		dlg.canceled.connect(dlg.queue_free)
		dlg.popup_centered()
	elif action == &"icon":
		var fd: FileDialog = FileDialog.new()
		fd.file_mode = FileDialog.FILE_MODE_OPEN_FILE
		fd.access = FileDialog.ACCESS_FILESYSTEM
		fd.title = Lang.t("Choose the icon for the models of %s") % u.data.display_name
		fd.filters = PackedStringArray(["*.png, *.jpg, *.jpeg, *.webp ; Images"])
		fd.use_native_dialog = true
		fd.file_selected.connect(_on_icon_chosen.bind(u))
		add_child(fd)
		fd.popup_centered_ratio(0.7)
	elif action == &"no_icon":
		ModelIcons.clear_icon(String(u.data.id))
		_refresh_icons()


func _on_icon_chosen(path: String, u: UnitInstance) -> void:
	var err: Error = ModelIcons.set_icon(String(u.data.id), path)
	if err != OK:
		state.log_line("[color=#b35a00](!) That file could not be read as a picture.[/color]")
	_refresh_icons()


## New icons: redraw the model tiles on the left and in the step panel.
func _refresh_icons() -> void:
	_update_teams()
	_show_phase()


func _on_weapons_saved(u: UnitInstance, r: RichTextLabel) -> void:
	state.refresh_model_weapons()
	if is_instance_valid(r):
		r.text = models_bbcode(u)


## Every model of a unit with its code, state and the weapons it can fire.
static func models_bbcode(u: UnitInstance) -> String:
	var t: String = "[font_size=20][b]%s[/b][/font_size]\n%s\n\n" % [TYRules.esc(u.label), u.status_text()]
	for m in u.teams:
		var names: PackedStringArray = []
		for wi in m.weapons:
			if int(wi) < u.data.weapons.size():
				names.append(u.data.weapons[int(wi)].weapon_name)
		var extra: String = ""
		if m.mounted():
			extra = "  [color=#1b5fa8]%s[/color]" % m.place_text()
		if m.is_vehicle and m.capacity > 0:
			extra += Lang.t("  [color=#6b6b6b]carries %d[/color]") % m.capacity
		t += "[b]%s[/b]  %s  -  %s%s\n" % [m.code, TYRules.esc(m.kind), m.status_text(), extra]
		t += Lang.t("      [color=#555555]fires: %s[/color]\n") % (TYRules.esc(", ".join(names)) if not names.is_empty() else "nothing")
	return t
