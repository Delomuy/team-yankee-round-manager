using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The round manager for 2 to 4 players in teams.
///   - top: round, whose turn it is and the step, with the "Next step" button
///   - turn strip: every team in turn order, the one playing now highlighted
///   - below, three tabs (like the Import, export and print window):
///     Armies: one block per team with its players (in the colour of their army card), their points (and points lost)
///     and every unit as a grid of model tiles: icon, code ("IA3" = third model of infantry unit A) and name.
///     Click a unit's name to see which weapons each model fires, to change that ("Weapons per model...") and to
///     set the icon of its models ("Set icon...")
///     Current step (shown first): the panel of the current step.
///     Event log: every roll and special rule applied, with "Clear log".
/// Round 0 comes first: the set-up of who rides in or on which vehicle (DeployPanel).
/// A turn belongs to a team: all its players act in each step, and every other team is the enemy.
/// Admin mode (the "Admin" button in the top bar, press again to leave it): under every unit tick boxes Moved / Shot /
/// Pinned and Kill all / Revive all; clicking a model tile opens a menu to kill, bail out or revive that model and to
/// set whether it moved or shot. Every change is written to the event log as [ADMIN].
/// End of the battle (only when the battle is recorded, state.stats; not in the Test range): "End battle" asks who won
/// (on points, a side, or a draw); when only one side has units left the battle ends by itself. Then the
/// BattleEndScreen replaces the bars and tabs (statistics saved by BattleStats); "Back to the battle" returns.
/// Layout: scenes/battle_screen.tscn (create with make()); the team blocks, turn strip and step panels are built here.
/// The tab numbers are also in scripts/battle/battle_defs.gd (BattleDefs.TAB_*): GDScript cannot read C# constants.
/// </summary>
[GlobalClass]
public partial class BattleScreen : VBoxContainer
{
	[Signal] public delegate void back_requestedEventHandler();

	private static readonly Color ACTIVE = new(0.62f, 0.42f, 0.05f);        // gold-brown: the team playing now
	private static readonly Color ADMIN_COLOR = new(0.70f, 0.12f, 0.10f);   // red frame / text of admin mode

	private enum AdminItem { KILL, BAIL, REVIVE, MOVED, SHOT }
	public const int TAB_ARMIES = 0;
	public const int TAB_STEP = 1;
	public const int TAB_LOG = 2;

	// UnitDefs.Status / MoveMode
	private const int OK = 0, BAILED_OUT = 1, DESTROYED = 2;
	private const int HALTED = 0, TACTICAL = 1;
	private const int ASSAULT = 4;                                // BattleDefs.Phase.ASSAULT
	private static readonly string[] FontKeys = { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" };

	public BattleState state;
	public string back_text = "Edit armies";       // the Test range changes this to "Test settings"
	public bool admin_mode;

	public RichTextLabel _header;
	public Button _admin_btn;
	public Button _next_btn;
	public HBoxContainer _strip;
	public VBoxContainer _step_holder;
	public VBoxContainer _teams_box;
	public RichTextLabel _log;
	public TabContainer _tabs;
	public HBoxContainer _top;
	public Button _end_btn;
	public BattleEndScreen _end_page;
	private bool _endQueued;

	private static readonly PackedScene UNIT_ROW = GD.Load<PackedScene>("res://scenes/battle_unit_row.tscn");
	private static readonly PackedScene TEAM_BLOCK = GD.Load<PackedScene>("res://scenes/battle_team_block.tscn");
	private static readonly PackedScene PILL = GD.Load<PackedScene>("res://scenes/turn_pill.tscn");
	private static readonly PackedScene PICKER = GD.Load<PackedScene>("res://scenes/activation_picker.tscn");

	/// <summary>A new one (scenes/battle_screen.tscn); then set back_text if needed and call start().</summary>
	public static BattleScreen make() => GD.Load<PackedScene>("res://scenes/battle_screen.tscn").Instantiate<BattleScreen>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_top = GetNode<HBoxContainer>("%Top");
		_header = GetNode<RichTextLabel>("%Header");
		_admin_btn = GetNode<Button>("%Admin");
		_end_btn = GetNode<Button>("%EndBattle");
		_next_btn = GetNode<Button>("%Next");
		_strip = GetNode<HBoxContainer>("%Strip");
		_tabs = GetNode<TabContainer>("%Tabs");
		_teams_box = GetNode<VBoxContainer>("%TeamsBox");
		_step_holder = GetNode<VBoxContainer>("%StepHolder");
		_log = GetNode<RichTextLabel>("%Log");
		_end_page = GetNode<BattleEndScreen>("%EndPage");          // replaces the bars and tabs when the battle ends
		_tabs.SetTabTitle(TAB_ARMIES, Lang.T("Armies"));
		_tabs.SetTabTitle(TAB_STEP, Lang.T("Current step"));
		_tabs.SetTabTitle(TAB_LOG, Lang.T("Event log"));
		GetNode<Button>("%Back").Pressed += () => EmitSignal(SignalName.back_requested);
		_admin_btn.Pressed += toggle_admin;
		_end_btn.Pressed += ask_end;
		_next_btn.Pressed += _on_next;
		GetNode<Button>("%ClearLog").Pressed += () => _log.Clear();
		_end_page.back_to_battle += show_battle_page;
		_end_page.armies_requested += () => EmitSignal(SignalName.back_requested);
	}

	public void start(BattleState s)
	{
		state = s;
		GetNode<Button>("%Back").Text = back_text;
		if (state.stats == null)                            // not recorded (Test range): no "End battle"
		{
			_end_btn.QueueFree();
			_end_btn = null;
		}
		foreach (Variant line in state.log_history)
			_log.AppendText(line.ToString() + "\n");
		// Godot connections, not C# events (+=): Godot drops them when this screen is freed, while the state may live on
		state.Connect(BattleState.SignalName.log_added, Callable.From<string>(OnLog));
		state.Connect(BattleState.SignalName.state_changed, Callable.From(UpdateTeams));
		state.Connect(BattleState.SignalName.state_changed, Callable.From(UpdateNextButton));   // a unit lost or bailed out can change which steps are skipped
		state.Connect(BattleState.SignalName.state_changed, Callable.From(CheckOver));
		state.Connect(BattleState.SignalName.phase_changed, Callable.From(OnPhaseChanged));
		OnPhaseChanged();
		UpdateTeams();
	}

	// ------------------------------------------------------------------ end of the battle

	/// <summary>Only one side has units left (and the battle has not ended before): it ends by itself, after the current roll.</summary>
	private void CheckOver()
	{
		if (state.stats == null || state.over || state.in_setup() || _endQueued)
			return;
		if (BattleStats.teams_alive(state).Count <= 1)
		{
			_endQueued = true;
			CallDeferred(MethodName.AutoFinish);
		}
	}

	private void AutoFinish()
	{
		_endQueued = false;
		if (state.over)
			return;
		GArray alive = BattleStats.teams_alive(state);
		if (alive.Count > 1)
			return;
		finish_battle(alive.Count == 1 ? alive[0].AsInt32() : -1, "last");
	}

	/// <summary>"End battle": who won? On points (the side that lost the smallest share of its points), one of the
	/// sides, or a draw.</summary>
	public void ask_end()
	{
		var dlg = new ConfirmationDialog();
		dlg.Title = "End battle";
		dlg.OkButtonText = "End battle";
		VBoxContainer v = UIUtil.vbox(8);
		v.AddChild(UIUtil.wrap_label(UIUtil.label(Lang.Fill(Lang.T("Round %d. Who won the battle? The statistics are saved and shown next; you can still go back to the battle afterwards."), state.round_number), UIUtil.INK), 520));
		var opt = new OptionButton();
		var choices = new List<(int Winner, string How)>();
		int pw = BattleStats.points_winner(state);
		opt.AddItem(Lang.Fill(Lang.T("Decide on points lost: %s"), pw >= 0 ? Lang.Fill(Lang.T("%s wins"), state.team_label(pw)) : Lang.T("draw")));
		choices.Add((pw, "points"));
		foreach (Variant t in state.turn_order)
		{
			opt.AddItem(Lang.Fill(Lang.T("%s wins"), state.team_label(t.AsInt32())));
			choices.Add((t.AsInt32(), "chosen"));
		}
		opt.AddItem(Lang.T("Draw"));
		choices.Add((-1, "draw"));
		opt.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
		v.AddChild(UIUtil.narrow(opt, 520));
		var lines = new List<string>();
		foreach (Variant t in state.turn_order)
			lines.Add(Lang.Fill(Lang.T("%s: lost %d of %d points"), state.team_label(t.AsInt32()), state.team_points_lost(t.AsInt32()), state.team_points_total(t.AsInt32())));
		v.AddChild(UIUtil.label(string.Join("\n", lines), UIUtil.MUTED));
		dlg.AddChild(v);
		dlg.Confirmed += () =>
		{
			var c = choices[Math.Max(opt.Selected, 0)];
			finish_battle(c.Winner, c.How);
		};
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		AddChild(dlg);
		dlg.PopupCentered();
	}

	/// <summary>Ends the battle: `winner` = team id or -1 (draw), `how` = "last" / "chosen" / "points" / "draw". The
	/// statistics are saved (the same battle ended again replaces its file) and the end page is shown. -> the record.</summary>
	public GDict finish_battle(int winner, string how)
	{
		if (state.stats == null)
			return new GDict();
		state.over = true;
		GDict record = state.stats.finish(state, winner, how);
		string path = BattleStats.save_record(record);
		state.log_line("");
		state.log_line($"[b]{Esc(Lang.Fill(Lang.T("The battle is over: %s."), BattleStats.result_text(record)))}[/b]");
		_end_page.show_record(record, path);
		SetEndVisible(true);
		if (_end_btn != null)
		{
			_end_btn.Text = Lang.T("End battle again");
			_end_btn.TooltipText = Lang.T("The battle has ended once; ending it again updates its saved statistics");
		}
		return record;
	}

	/// <summary>Back from the end page to the bars and tabs of the battle.</summary>
	public void show_battle_page() => SetEndVisible(false);

	public bool is_end_shown() => _end_page != null && _end_page.Visible;

	private void SetEndVisible(bool on)
	{
		_end_page.Visible = on;
		_top.Visible = !on;
		_strip.Visible = !on;
		_tabs.Visible = !on;
	}

	private void OnLog(string line) => _log.AppendText(line + "\n");

	/// <summary>Shows one of the tabs (TAB_ARMIES, TAB_STEP, TAB_LOG).</summary>
	public void show_tab(int i) => _tabs.CurrentTab = i;

	/// <summary>Next step, past the steps the team playing has no unit for (BattleState.skip_reason; logged).</summary>
	public void _on_next() => state.advance();

	private void OnPhaseChanged()
	{
		UpdateHeader();
		UpdateStrip();
		ShowPhase();
	}

	private static string Esc(string s) => s.Replace("[", "[lb]");

	private void UpdateHeader()
	{
		string text = Lang.T("[font_size=22][b]Round 0[/b]  -  [color=#8a5a00]Set-up: transports[/color][/font_size]");
		if (!state.in_setup() && state.activation_mode)
		{
			if (state.active_unit == null)
				text = Lang.Fill(Lang.T("[font_size=22][b]Round %d[/b]  -  %s  -  [color=#8a5a00]choose a unit[/color][/font_size]"),
						state.round_number, state.player_tag(state.active_player));
			else
				text = Lang.Fill(Lang.T("[font_size=22][b]Round %d[/b]  -  %s  -  [color=#8a5a00]%s[/color][/font_size]"),
						state.round_number, state.tag(state.active_unit), state.phase_name());
		}
		else if (!state.in_setup())
		{
			text = Lang.Fill(Lang.T("[font_size=22][b]Round %d[/b]  -  %s  -  [color=#8a5a00]%s[/color][/font_size]"),
					state.round_number, state.team_tag(state.active_team()), state.phase_name());
		}
		if (admin_mode)
			text = text.TrimSuffix("[/font_size]") + Lang.T("  [color=#b31f1a][b]ADMIN MODE[/b][/color]") + "[/font_size]";
		_header.Text = text;
		UpdateNextButton();
	}

	/// <summary>The button names where it leads; steps it jumps over are named too ("Artillery Step skipped").</summary>
	private void UpdateNextButton()
	{
		_next_btn.Disabled = false;
		if (state.in_setup())
		{
			_next_btn.Text = Lang.Fill(Lang.T("Start round 1 (%s plays first)"), state.active_name());
			return;
		}
		if (state.activation_mode && state.active_unit == null)
		{
			_next_btn.Text = Lang.Fill(Lang.T("%s: choose a unit"), state.active_name());
			_next_btn.TooltipText = "Choose the unit that acts now on the right.";
			_next_btn.Disabled = true;
			return;
		}
		int stop = state.next_stop();
		var skipped = new List<string>();
		int last = stop >= 0 ? stop : ASSAULT + 1;
		for (int p = state.phase + 1; p < last; p++)
			skipped.Add(Lang.t(BattleState.PHASE_NAMES[p]));
		if (stop < 0 && state.activation_mode)
		{
			int nxt = state.next_activation_player();
			if (nxt < 0)
				_next_btn.Text = Lang.Fill(Lang.T("End activation (round %d ends)"), state.round_number);
			else
				_next_btn.Text = Lang.Fill(Lang.T("End activation (%s chooses next)"), state.player_names[nxt].ToString());
		}
		else if (stop < 0)
		{
			_next_btn.Text = Lang.Fill(Lang.T("End turn (%s plays next)"), state.team_label(state.next_team()));
		}
		else
		{
			_next_btn.Text = Lang.Fill(Lang.T("Next step: %s"), Lang.t(BattleState.PHASE_NAMES[stop]));
		}
		if (skipped.Count > 0)
		{
			_next_btn.Text += "   " + Lang.Fill(Lang.T("(skips %s: nothing to do)"), string.Join(", ", skipped));
			_next_btn.TooltipText = "Steps none of your units can act in are skipped (the event log says why).";
		}
		else
		{
			_next_btn.TooltipText = "";
		}
	}

	/// <summary>The teams in turn order; the one playing now is highlighted.</summary>
	private void UpdateStrip()
	{
		UIUtil.clear_children(_strip);
		if (state.activation_mode)
		{
			ActivationStrip();
			return;
		}
		_strip.AddChild(UIUtil.label("Turn order:", UIUtil.INK));
		for (int i = 0; i < state.turn_order.Count; i++)
		{
			int team = state.turn_order[i].AsInt32();
			bool on = team == state.active_team() && !state.in_setup();
			_strip.AddChild(Pill(state.team_label(team), TeamColor(team), on));
			if (i < state.turn_order.Count - 1)
				_strip.AddChild(UIUtil.label(">", UIUtil.INK));
		}
	}

	/// <summary>One pill of the turn strip (scenes/turn_pill.tscn): a team or player in its colour, framed when it plays now.</summary>
	private static PanelContainer Pill(string text, Color color, bool on)
	{
		var pill = PILL.Instantiate<PanelContainer>();
		pill.AddThemeStyleboxOverride("panel", AppTheme.box(color, on ? ACTIVE : AppTheme.CLEAR, on ? 3 : 0, 10, 12, 4));
		pill.GetNode<Label>("%Text").Text = on ? $"> {text} <" : text;
		return pill;
	}

	/// <summary>Alternating activations: the players in the order they choose, with how many of their units have acted.</summary>
	private void ActivationStrip()
	{
		_strip.AddChild(UIUtil.label("Choosing order:", UIUtil.INK));
		for (int i = 0; i < state.activation_order.Count; i++)
		{
			int p = state.activation_order[i].AsInt32();
			bool on = p == state.active_player && !state.in_setup();
			int done = state.done_units(p).Count;
			int total = done + state.waiting_units(p).Count;
			string text = Lang.Fill(Lang.T("%s: %d/%d acted"), state.player_names[p].ToString(), done, total);
			if (!state.in_setup() && state.waiting_units(p).Count == 0)
				text = Lang.Fill(Lang.T("%s: all acted"), state.player_names[p].ToString());
			_strip.AddChild(Pill(text, state.player_color(p), on));
			if (i < state.activation_order.Count - 1)
				_strip.AddChild(UIUtil.label(">", UIUtil.INK));
		}
	}

	/// <summary>Alternating activations, no unit chosen yet: one button per unit of the player choosing (greyed with the
	/// reason when it cannot act yet: HQ units act last), and the units that have already acted.</summary>
	private void ShowPicker()
	{
		int p = state.active_player;
		var picker = PICKER.Instantiate<PanelContainer>();             // scenes/activation_picker.tscn
		picker.GetNode<Label>("%Title").Text = Lang.Fill(Lang.T("%s: choose the unit that acts now"), state.player_names[p].ToString());
		var unitsBox = picker.GetNode<VBoxContainer>("%Units");
		GArray waiting = state.waiting_units(p);
		if (waiting.Count == 0)
			unitsBox.AddChild(UIUtil.label("No unit left to act.", UIUtil.INK));
		foreach (Variant uv in waiting)
		{
			UnitInstance u = uv.As<UnitInstance>();
			string why = state.activation_problem(u);
			var b = new Button { Text = $"{u.label}  -  {u.status_text()}" };
			b.Pressed += () =>
			{
				if (state.activate(u))
					state.skip_empty_steps();
			};
			b.Alignment = HorizontalAlignment.Left;
			b.Disabled = why != "";
			b.TooltipText = why;
			unitsBox.AddChild(b);
			if (why != "")
				unitsBox.AddChild(UIUtil.label("      " + why, UIUtil.MUTED));
		}
		GArray done = state.done_units(p);
		if (done.Count > 0)
		{
			var names = new List<string>();
			foreach (Variant uv in done)
				names.Add(uv.As<UnitInstance>().label);
			var l = picker.GetNode<Label>("%Done");
			l.Text = Lang.Fill(Lang.T("Already acted this round: %s"), string.Join(", ", names));
			l.Visible = true;
		}
		_step_holder.AddChild(picker);
	}

	private void ShowPhase()
	{
		UIUtil.clear_children(_step_holder);
		StepPanel panel = null;
		if (state.in_setup())
		{
			panel = new DeployPanel();
			panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			_step_holder.AddChild(panel);
			panel.setup(state);
			return;
		}
		if (state.activation_mode && state.active_unit == null)
		{
			ShowPicker();
			return;
		}
		switch (state.phase)
		{
			case 0:
				panel = new StartingPanel();
				break;
			case 1:
				panel = new MovementPanel();
				break;
			case 2:
				panel = new ShootingPanel();
				break;
			case 3:
				panel = new ArtilleryPanel();
				break;
			case ASSAULT:
				panel = new AssaultPanel();
				break;
		}
		if (panel == null)
			return;
		panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_step_holder.AddChild(panel);
		panel.setup(state);
	}

	/// <summary>A team of one player has that player's colour; a bigger team is brown.</summary>
	private Color TeamColor(int team)
	{
		GArray players = state.team_players(team);
		if (players.Count == 1)
			return state.player_color(players[0].AsInt32());
		return AppTheme.BROWN;
	}

	/// <summary>One block per team: title bar (points, points lost), then every player with each unit as a grid of model tiles.</summary>
	private void UpdateTeams()
	{
		UIUtil.clear_children(_teams_box);
		foreach (Variant t in state.turn_order)
		{
			int team = t.AsInt32();
			bool on = team == state.active_team() && !state.in_setup();
			GArray players = state.team_players(team);
			var block = TEAM_BLOCK.Instantiate<PaperPanel>();          // scenes/battle_team_block.tscn
			block.FrameColor = on ? ACTIVE : AppTheme.EDGE;
			block.Border = on ? 4 : 2;
			var v = block.GetNode<VBoxContainer>("%Units");
			string title = players.Count > 1 ? BattleState.TEAM_NAMES[team] : state.player_names[players[0].AsInt32()].ToString();
			string caption = Lang.Fill(Lang.T("%s%d pts  -  %d lost"), on ? Lang.T("PLAYING NOW  -  ") : "", state.team_points_total(team), state.team_points_lost(team));
			v.AddChild(UIUtil.title_bar(title, caption, TeamColor(team), 17, players.Count == 1 ? PlayerNation(players[0].AsInt32()) : ""));
			foreach (Variant p in players)
				AddPlayer(v, p.AsInt32(), players.Count > 1);
			_teams_box.AddChild(block);
		}
	}

	/// <summary>A player's nation (the one of their first card; "" when they have no units), for the emblem in their title bar.</summary>
	private string PlayerNation(int player)
	{
		if (player < 0 || player >= state.units.Count)
			return "";
		foreach (Variant uv in state.units[player].AsGodotArray())
		{
			UnitInstance u = uv.As<UnitInstance>();
			if (u.data != null && u.data.nation != "")
				return u.data.nation;
		}
		return "";
	}

	private void AddPlayer(VBoxContainer v, int player, bool showName)
	{
		Color color = state.player_color(player);
		if (showName)
			v.AddChild(UIUtil.title_bar(state.player_names[player].ToString(),
					Lang.Fill(Lang.T("%d pts  -  %d lost"), state.points_total(player), state.points_lost(player)), color, 14, PlayerNation(player)));
		string prefix = state.player_names[player].ToString() + ": ";
		GArray list = state.units[player].AsGodotArray();
		for (int i = 0; i < list.Count; i++)
		{
			UnitInstance u = list[i].As<UnitInstance>();
			string extra = "";
			if (u.moved() && !u.is_destroyed())
				extra = "  -  " + Lang.t(StepPanel.MOVE_NAMES[u.move_mode]);
			string mark = "";
			if (state.activation_mode && !state.in_setup() && !u.is_destroyed())
			{
				if (state.active_unit != null && state.activation_group(state.active_unit).Contains(u))
					mark = "> ";
				else if (state.activated.ContainsKey(u))
					extra += Lang.T("  -  acted");
			}
			var row = UNIT_ROW.Instantiate<VBoxContainer>();            // scenes/battle_unit_row.tscn
			row.GetNode<Button>("%Card").Pressed += () => StepPanel.CardPopup(u.data, this);
			var btn = row.GetNode<Button>("%Name");                    // the unit's name: click for its models, weapons and icon
			btn.Text = $"{mark}{u.label.TrimPrefix(prefix)}  -  {u.status_text()}{extra}";
			foreach (string key in FontKeys)
				btn.AddThemeColorOverride(key, u.is_destroyed() ? new Color(0.45f, 0.45f, 0.45f) : UIUtil.INK);
			btn.Pressed += () => _open_unit(u);
			if (admin_mode)
				AdminRow(row, u);
			var flow = row.GetNode<HFlowContainer>("%Models");
			foreach (TeamState m in u.teams)
			{
				ModelTile tile = new ModelTile().setup(u, m, color);
				if (admin_mode)
				{
					tile.TooltipText = Lang.Fill(Lang.T("ADMIN: click to kill, bail out or revive %s, or to set whether it moved or shot"), m.code);
					tile.clicked += model => AdminModelMenu(model, tile);
				}
				flow.AddChild(tile);
			}
			v.AddChild(row);
		}
	}

	// ------------------------------------------------------------------ admin mode

	/// <summary>The "Admin" button: the first press turns admin mode on, the next one off.</summary>
	public void toggle_admin()
	{
		admin_mode = !admin_mode;
		_admin_btn.Text = admin_mode ? "Admin: ON" : "Admin";
		_admin_btn.AddThemeColorOverride("font_color", admin_mode ? ADMIN_COLOR : UIUtil.INK);
		foreach (string key in FontKeys)
		{
			if (admin_mode)
				_admin_btn.AddThemeColorOverride(key, new Color(1.0f, 0.82f, 0.78f));
			else
				_admin_btn.RemoveThemeColorOverride(key);
		}
		state.log_line("[color=#b31f1a][b]ADMIN[/b][/color] " + (admin_mode ? Lang.T("Admin mode on: changes are made by hand") : Lang.T("Admin mode off")));
		UpdateHeader();
		UpdateTeams();
		if (admin_mode)
			show_tab(TAB_ARMIES);                       // admin changes are made on the Armies tab
	}

	/// <summary>Under a unit's name in admin mode (the Admin box of scenes/battle_unit_row.tscn): Moved / Shot / Pinned
	/// tick boxes, Kill all / Revive all.</summary>
	private void AdminRow(Control row, UnitInstance u)
	{
		row.GetNode<Control>("%Admin").Visible = true;
		AdminCheck(row.GetNode<CheckBox>("%Moved"), u.moved(), on => _admin_set_moved(u, (GArray)u.teams, on));
		AdminCheck(row.GetNode<CheckBox>("%Shot"), u.shot_this_turn, on => _admin_set_shot(u, (GArray)u.teams, on));
		var pinned = row.GetNode<CheckBox>("%Pinned");
		pinned.Visible = u.can_be_pinned();
		if (pinned.Visible)
		{
			AdminCheck(pinned, u.pinned, on =>
			{
				u.pinned = on;
				AdminLog(Lang.Fill(Lang.T("%s is now %s"), state.tag(u), on ? Lang.T("Pinned Down") : Lang.T("not Pinned Down")));
			});
		}
		AdminButton(row.GetNode<Button>("%KillAll"), () => _admin_set_status(u, (GArray)u.teams, DESTROYED));
		AdminButton(row.GetNode<Button>("%ReviveAll"), () => _admin_set_status(u, (GArray)u.teams, OK));
	}

	private void AdminCheck(CheckBox c, bool on, Action<bool> action)
	{
		c.ButtonPressed = on;
		c.Toggled += pressed =>
		{
			action(pressed);
			_admin_changed();
		};
	}

	private void AdminButton(Button b, Action action)
	{
		b.Pressed += () =>
		{
			action();
			_admin_changed();
		};
	}

	/// <summary>A model tile was clicked in admin mode: Kill / Bail out / Revive and the Moved / Shot ticks of that model.</summary>
	private void AdminModelMenu(TeamState m, ModelTile tile)
	{
		UnitInstance u = state.unit_of(m);
		if (u == null)
			return;
		var menu = new PopupMenu();
		menu.AddItem(Lang.Fill(Lang.T("Kill %s (Destroyed)"), m.code), (int)AdminItem.KILL);
		menu.AddItem(Lang.Fill(Lang.T("Bail out %s"), m.code), (int)AdminItem.BAIL);
		menu.AddItem(Lang.Fill(Lang.T("Revive %s (OK)"), m.code), (int)AdminItem.REVIVE);
		menu.SetItemDisabled(menu.GetItemIndex((int)AdminItem.KILL), !m.is_alive());
		menu.SetItemDisabled(menu.GetItemIndex((int)AdminItem.BAIL), m.status != OK);
		menu.SetItemDisabled(menu.GetItemIndex((int)AdminItem.REVIVE), m.status == OK);
		menu.AddSeparator();
		menu.AddCheckItem("Moved this turn", (int)AdminItem.MOVED);
		menu.SetItemChecked(menu.GetItemIndex((int)AdminItem.MOVED), m.move_mode != HALTED);
		menu.AddCheckItem("Shot this turn", (int)AdminItem.SHOT);
		menu.SetItemChecked(menu.GetItemIndex((int)AdminItem.SHOT), m.fired.Count > 0);
		menu.IdPressed += id =>
		{
			var one = new GArray { m };
			switch ((AdminItem)id)
			{
				case AdminItem.KILL:
					_admin_set_status(u, one, DESTROYED);
					break;
				case AdminItem.BAIL:
					_admin_set_status(u, one, BAILED_OUT);
					break;
				case AdminItem.REVIVE:
					_admin_set_status(u, one, OK);
					break;
				case AdminItem.MOVED:
					_admin_set_moved(u, one, m.move_mode == HALTED);
					break;
				case AdminItem.SHOT:
					_admin_set_shot(u, one, m.fired.Count == 0);
					break;
			}
			_admin_changed();
		};
		menu.PopupHide += menu.QueueFree;
		AddChild(menu);
		menu.Position = (Vector2I)(tile.GetScreenPosition() + new Vector2(0, tile.Size.Y));
		menu.Popup();
	}

	/// <summary>Sets the state of `models` of `u`. A destroyed carrier lets its passengers out (on foot, alive); a revived
	/// model whose carrier is gone stands on foot.</summary>
	public void _admin_set_status(UnitInstance u, GArray models, int status)
	{
		var changed = new List<string>();
		foreach (Variant mv in models)
		{
			TeamState m = mv.As<TeamState>();
			if (m.status == status)
				continue;
			m.status = status;
			changed.Add(m.code);
			if (status == DESTROYED)
			{
				foreach (Variant list in state.units)
					foreach (Variant pv in list.AsGodotArray())
						foreach (TeamState t in pv.As<UnitInstance>().teams)
							if (t.carrier == m)
								t.dismount();
			}
			else if (m.carrier != null && !m.carrier.is_alive())
			{
				m.dismount();
			}
		}
		if (changed.Count == 0)
			return;
		string word = "Destroyed";
		if (status == OK)
			word = "OK";
		else if (status == BAILED_OUT)
			word = "Bailed out";
		AdminLog(Lang.Fill(Lang.T("%s: %s set to %s"), state.tag(u), string.Join(", ", changed), Lang.t(word)));
	}

	/// <summary>Moved on = every living model of `models` that was Halted makes a Tactical move; off = they are Halted again.</summary>
	public void _admin_set_moved(UnitInstance u, GArray models, bool on)
	{
		foreach (Variant mv in models)
		{
			TeamState m = mv.As<TeamState>();
			if (!m.is_alive())
				continue;
			if (on && m.move_mode == HALTED)
			{
				m.move_mode = TACTICAL;
				m.move_distance = Math.Clamp(u.slider_limit(TACTICAL), 0, StepPanel.STAB_LIMIT_CM);
			}
			else if (!on)
			{
				m.move_mode = HALTED;
				m.move_distance = 0;
			}
		}
		u.sync_movement();
		AdminLog(Lang.Fill(Lang.T("%s: %s %s"), state.tag(u), Codes(models), on ? Lang.T("moved (Tactical)") : Lang.T("did not move")));
	}

	/// <summary>Shot on = the models have fired every weapon they carry; off = they have fired nothing. The unit's own
	/// record (fired weapons, "has shot") follows its models.</summary>
	public void _admin_set_shot(UnitInstance u, GArray models, bool on)
	{
		foreach (Variant mv in models)
		{
			TeamState m = mv.As<TeamState>();
			m.fired.Clear();
			if (on && m.is_alive())
				foreach (Variant wi in m.weapons)
					m.fired[wi.AsInt32()] = true;
		}
		u.fired_weapons.Clear();
		foreach (TeamState t in u.teams)
			foreach (Variant wi in t.fired.Keys)
				u.fired_weapons[wi] = true;
		u.shot_this_turn = u.fired_weapons.Count > 0 || (on && models.Count == u.teams.Count);
		AdminLog(Lang.Fill(Lang.T("%s: %s %s"), state.tag(u), Codes(models), on ? Lang.T("shot this turn") : Lang.T("did not shoot")));
	}

	private static string Codes(GArray models)
	{
		if (models.Count > 1)
			return Lang.T("every model");
		return models.Count > 0 ? models[0].As<TeamState>().code : "";
	}

	private void AdminLog(string text) => state.log_line("[color=#b31f1a][b]ADMIN[/b][/color] " + text);

	/// <summary>After an admin change: redraw the left column and the step panel (so it no longer offers a killed model).</summary>
	public void _admin_changed()
	{
		ShowPhase();
		state.touch();
	}

	/// <summary>A unit's name was clicked: its models, what each one can fire, "Weapons per model..." and the icon buttons.</summary>
	public void _open_unit(UnitInstance u)
	{
		var dlg = new AcceptDialog();
		dlg.Title = u.label;
		dlg.OkButtonText = "Close";
		dlg.AddButton("Weapons per model...", false, "weapons");
		dlg.AddButton("Set icon...", false, "icon");
		dlg.AddButton("Remove icon", false, "no_icon");
		dlg.AddButton("Show card", false, "card");
		RichTextLabel r = UIUtil.rich(260);
		r.CustomMinimumSize = new Vector2(660, 320);
		r.AddThemeColorOverride("default_color", UIUtil.INK);
		r.Text = models_bbcode(u);
		dlg.AddChild(UIUtil.paper_frame(r, AppTheme.EDGE, 6, 10, 8, 2, Colors.White, new Color(0, 0, 0, 0)));
		AddChild(dlg);
		dlg.CustomAction += action => OnUnitAction(action, u, r);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
	}

	private void OnUnitAction(StringName action, UnitInstance u, RichTextLabel r)
	{
		if (action == "card")
		{
			StepPanel.CardPopup(u.data, this);
		}
		else if (action == "weapons")
		{
			ModelWeaponsDialog dlg = ModelWeaponsDialog.make();
			dlg.setup(u.data);
			AddChild(dlg);
			dlg.saved += () => OnWeaponsSaved(u, r);
			dlg.Confirmed += dlg.QueueFree;
			dlg.Canceled += dlg.QueueFree;
			dlg.PopupCentered();
		}
		else if (action == "icon")
		{
			var fd = new FileDialog();
			fd.FileMode = FileDialog.FileModeEnum.OpenFile;
			fd.Access = FileDialog.AccessEnum.Filesystem;
			fd.Title = Lang.Fill(Lang.T("Choose the icon for the models of %s"), u.data.display_name);
			fd.Filters = new[] { "*.png, *.jpg, *.jpeg, *.webp ; Images" };
			fd.UseNativeDialog = true;
			fd.FileSelected += path => OnIconChosen(path, u);
			AddChild(fd);
			fd.PopupCenteredRatio(0.7f);
		}
		else if (action == "no_icon")
		{
			ModelIcons.clear_icon(u.data.id.ToString());
			RefreshIcons();
		}
	}

	private void OnIconChosen(string path, UnitInstance u)
	{
		Error err = ModelIcons.set_icon(u.data.id.ToString(), path);
		if (err != Error.Ok)
			state.log_line("[color=#b35a00](!) That file could not be read as a picture.[/color]");
		RefreshIcons();
	}

	/// <summary>New icons: redraw the model tiles on the left and in the step panel.</summary>
	private void RefreshIcons()
	{
		UpdateTeams();
		ShowPhase();
	}

	private void OnWeaponsSaved(UnitInstance u, RichTextLabel r)
	{
		state.refresh_model_weapons();
		if (IsInstanceValid(r))
			r.Text = models_bbcode(u);
	}

	/// <summary>Every model of a unit with its code, state and the weapons it can fire.</summary>
	public static string models_bbcode(UnitInstance u)
	{
		string t = $"[font_size=20][b]{Esc(u.label)}[/b][/font_size]\n{u.status_text()}\n\n";
		foreach (TeamState m in u.teams)
		{
			var names = new List<string>();
			foreach (Variant wi in m.weapons)
				if (wi.AsInt32() < u.data.weapons.Count)
					names.Add(u.data.weapons[wi.AsInt32()].weapon_name);
			string extra = "";
			if (m.mounted())
				extra = $"  [color=#1b5fa8]{m.place_text()}[/color]";
			if (m.is_vehicle && m.capacity > 0)
				extra += Lang.Fill(Lang.T("  [color=#6b6b6b]carries %d[/color]"), m.capacity);
			t += $"[b]{m.code}[/b]  {Esc(m.kind)}  -  {m.status_text()}{extra}\n";
			t += Lang.Fill(Lang.T("      [color=#555555]fires: %s[/color]\n"), names.Count > 0 ? Esc(string.Join(", ", names)) : "nothing");
		}
		return t;
	}
}
