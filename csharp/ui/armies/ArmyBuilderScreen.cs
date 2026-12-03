using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The Armies tab. Five pages:
///   1. each player's name, main army (nation), points limit and whether the army uses a formation (with the formation
///      picked in a drop-down beside the tick box); the + and - buttons under the list add and remove players
///   2. the overview: one block per player (units, points, models, unit-type split); click a block to edit that army.
///      Under the block of an army with a formation: its formation section (name, points, what is missing, Edit)
///   3. the army editor (card selector on the left, the army as small cards on the right)
///   4. the formation screen (FormationScreen): HQ and compulsory units at the top, additional units below
///   5. the saved armies (SavedArmiesPage): save, load, import and delete armies in saved_army/ (ArmyFiles)
/// With Settings &gt; Use formations on, every army has a formation ("Uses a formation" is always ticked).
/// "Start battle" hands two armies to the round manager (it asks which two when there are more than two players).
/// Layout: scenes/armies.tscn (make()), rows player_setup_row.tscn, overview columns army_column.tscn.
/// </summary>
[GlobalClass]
public partial class ArmyBuilderScreen : VBoxContainer
{
	[Signal] public delegate void battle_requestedEventHandler();

	public VBoxContainer _setup_page;
	public VBoxContainer _overview_page;
	public ArmyEditor _editor;
	public FormationScreen _formation;
	public SavedArmiesPage _saved;
	public HFlowContainer _blocks;
	public CheckBox _dyn;
	public Label _status;
	public Button _start_btn;                       // hidden while Settings > Hide the Battle and Test range sections is ticked
	public int _open_index = -1;                    // player whose army editor / formation screen was opened last
	public GArray _setup_rows = new();              // per player: {"name": LineEdit, "nation": OptionButton, "limit": SpinBox, "use", "formation", "fids"}
	public Label _setup_problem;                    // repeated army names (Create armies > refuses them)

	private static PackedScene SETUP_ROW => GD.Load<PackedScene>("res://scenes/player_setup_row.tscn");
	private static PackedScene COLUMN => GD.Load<PackedScene>("res://scenes/army_column.tscn");
	private const int HEADERS_IN_GRID = 5;          // the column captions, always the first cells of the player grid
	private const int BATTLE_MAX_PLAYERS = 4;       // = BattleDefs.MAX_PLAYERS (GDScript, which C# cannot read): players in one battle

	public AcceptDialog _teams_dialog;
	public GArray _team_picks = new();

	private static ArmyManager AM => ArmyManager.Instance;

	/// <summary>A new Armies section (scenes/armies.tscn).</summary>
	public static ArmyBuilderScreen make() => GD.Load<PackedScene>("res://scenes/armies.tscn").Instantiate<ArmyBuilderScreen>();

	public override void _Ready()
	{
		_setup_page = GetNode<VBoxContainer>("%SetupPage");
		_overview_page = GetNode<VBoxContainer>("%OverviewPage");
		_editor = GetNode<ArmyEditor>("%Editor");
		_saved = GetNode<SavedArmiesPage>("%Saved");
		_blocks = GetNode<HFlowContainer>("%Blocks");
		_dyn = GetNode<CheckBox>("%DynamicPoints");
		_status = GetNode<Label>("%OverviewStatus");
		_start_btn = GetNode<Button>("%StartBattle");
		_setup_problem = GetNode<Label>("%SetupProblem");
		GetNode<Button>("%Minus").Pressed += _on_remove_player;
		GetNode<Button>("%Plus").Pressed += _on_add_player;
		GetNode<Button>("%Create").Pressed += _on_setup_done;
		GetNode<Button>("%SetupSaved").Pressed += show_saved;
		GetNode<Button>("%Players").Pressed += _show_setup;
		GetNode<Button>("%OverviewSaved").Pressed += show_saved;
		_start_btn.Pressed += _on_start;
		_start_btn.Visible = !AppSettings.hide_battle();
		_dyn.SetPressedNoSignal(AM.use_dynamic_points);
		_dyn.Toggled += _on_dynamic_toggled;
		_editor.back_requested += _show_overview;
		_formation = FormationScreen.make();             // scenes/formation_screen.tscn
		_formation.back_requested += _show_overview;
		AddChild(_formation);
		_saved.back_requested += _show_overview;
		_saved.roster_changed += _on_roster_changed;
		_saved.army_saved += () =>
		{
			if (_overview_page.Visible)
				_show_overview();
		};
		_teams_dialog = GetNode<AcceptDialog>("%TeamsDialog");
		_teams_dialog.AddCancelButton("Cancel");
		_teams_dialog.Confirmed += _on_teams_chosen;
		GetNode<Label>("%TeamsNote").Text = Lang.T("Give every player a team. Players with the same team fight together and play their turn together; ")
				+ Lang.Fill(Lang.T("every other team is their enemy. 2 to %d players can fight, in at least two teams. Team A plays first, then B, C, D."), BATTLE_MAX_PLAYERS);
		AM.Connect(ArmyManager.SignalName.roster_changed, Callable.From(_on_roster_changed));
		if (AM.roster.Count == 0)
		{
			AM.set_player_count(2);                      // two armies: American and Soviet (ArmyManager.DEFAULT_NATIONS)
			_build_setup_page();
			_show_page(_setup_page);
		}
		else
			_show_overview();
	}

	/// <summary>Called by main when formations were made, changed or deleted in the Formations section: redraws the page
	/// that shows formations (the drop-downs of page 1, the formation sections of page 2; the formation screen goes back
	/// to the overview).</summary>
	public void formations_changed()
	{
		if (_setup_page.Visible)
		{
			_save_setup();
			_build_setup_page();
		}
		else if (_overview_page.Visible || _formation.Visible)
			_show_overview();
	}

	private void _show_page(Control page)
	{
		foreach (Control p in new Control[] { _setup_page, _overview_page, _editor, _formation, _saved })
			p.Visible = p == page;
	}

	/// <summary>Page 5: the saved armies (save, load, delete).</summary>
	public void show_saved()
	{
		if (_setup_page.Visible)
			_save_setup();
		_saved.refresh();
		_show_page(_saved);
	}

	/// <summary>Saved armies were imported (Import, export and print): redraws the Saved armies page if it is shown.</summary>
	public void refresh_saved()
	{
		if (_saved != null && _saved.Visible)
			_saved.refresh();
	}

	/// <summary>Armies were loaded, or closed by Settings &gt; Use formations: redraw the page that is shown (without
	/// copying the set-up rows back, they belong to the old roster).</summary>
	private void _on_roster_changed()
	{
		if (_setup_page.Visible)
			_build_setup_page();
		else if (_saved.Visible)
			_saved.refresh();
		else
			_show_overview();
	}

	// ------------------------------------------------------------------ page 1: players and main armies

	private void _build_setup_page()
	{
		var grid = GetNode<GridContainer>("%PlayerGrid");
		while (grid.GetChildCount() > HEADERS_IN_GRID)
		{
			Node old = grid.GetChild(HEADERS_IN_GRID);
			grid.RemoveChild(old);
			old.QueueFree();
		}
		_setup_rows.Clear();
		_setup_problem.Text = "";
		var nations = UnitDatabase.Instance.get_nations();
		for (int i = 0; i < AM.roster.Count; i++)
		{
			Army army = AM.roster[i];
			Node cells = SETUP_ROW.Instantiate();          // its five children become the cells of one grid row
			cells.GetNode<Label>("Player").Text = Lang.Fill(Lang.T("Player %d"), i + 1);
			var name_edit = cells.GetNode<LineEdit>("Name");
			name_edit.Text = army.army_name;
			var nation_opt = cells.GetNode<OptionButton>("Nation");
			foreach (string n in nations)
				UIUtil.add_nation_item(nation_opt, n, "");
			int at = nations.IndexOf(army.nation);
			nation_opt.Select(at >= 0 ? at : i % Mathf.Max(nations.Count, 1));
			var limit = cells.GetNode<SpinBox>("Limit");
			limit.Value = army.points_limit;
			var use = cells.GetNode<CheckBox>("Formation/Use");
			use.ButtonPressed = army.use_formations;
			var form_opt = cells.GetNode<OptionButton>("Formation/Formations");
			var row = new GDict { { "name", name_edit }, { "nation", nation_opt }, { "limit", limit }, { "use", use }, { "formation", form_opt }, { "fids", new GArray() } };
			_setup_rows.Add(row);
			foreach (Node cell in cells.GetChildren())
			{
				cells.RemoveChild(cell);
				cell.Owner = null;
				grid.AddChild(cell);
			}
			cells.Free();
			_fill_formations(row, army);
			use.Toggled += on => _on_use_formation_toggled(on, row);
			nation_opt.ItemSelected += idx => _on_setup_nation_changed((int)idx, row);
		}
		GetNode<Button>("%Minus").Disabled = AM.roster.Count <= 2;
		GetNode<Button>("%Plus").Disabled = AM.roster.Count >= AM.MAX_PLAYERS;
		GetNode<Label>("%PlayerCount").Text = Lang.Fill(Lang.T("%d players"), AM.roster.Count);
		GetNode<Control>("%FormationsOn").Visible = AppSettings.use_formations();
	}

	/// <summary>Fills a row's formation drop-down with the formations of the nation picked in that row. The drop-down is
	/// shown only while "Uses a formation" is ticked; a nation without formations disables the tick box.</summary>
	private void _fill_formations(GDict row, Army army = null)
	{
		var nations = UnitDatabase.Instance.get_nations();
		var nation_opt = row["nation"].As<OptionButton>();
		string nation = nation_opt.Selected >= 0 && nation_opt.Selected < nations.Count ? nations[nation_opt.Selected] : "";
		var opt = row["formation"].As<OptionButton>();
		var use = row["use"].As<CheckBox>();
		string keep = "";
		GArray old_fids = row["fids"].AsGodotArray();
		if (opt.Selected >= 0 && opt.Selected < old_fids.Count)
			keep = old_fids[opt.Selected].ToString();
		else if (army != null && army.main_formation() != null)
			keep = army.main_formation().id;
		opt.Clear();
		var fids = new GArray();
		foreach (Variant v in FormationDB.for_nation(nation))
		{
			var f = v.As<FormationData>();
			UIUtil.add_formation_item(opt, f);
			fids.Add(f.id);
		}
		row["fids"] = fids;
		int at = fids.IndexOf(keep);
		if (fids.Count > 0)
			opt.Select(at >= 0 ? at : 0);
		use.Disabled = fids.Count == 0;
		use.TooltipText = fids.Count == 0 ? Lang.Fill(Lang.T("No formations for %s yet (Unit library > Formations)."), RulesDB.nation_label(nation)) : "";
		if (fids.Count == 0)
			use.SetPressedNoSignal(false);
		if (AppSettings.use_formations())                // every army must have a formation: always ticked
		{
			use.SetPressedNoSignal(fids.Count > 0);
			use.Disabled = true;
			use.TooltipText = fids.Count > 0 ? "Settings > Use formations is on: every army has a formation."
					: Lang.Fill(Lang.T("%s has no formations, and Settings > Use formations is on: pick another nation."), RulesDB.nation_label(nation));
		}
		opt.Visible = use.ButtonPressed && fids.Count > 0;
	}

	public void _on_use_formation_toggled(bool _on, GDict row) => _fill_formations(row);

	public void _on_setup_nation_changed(int _idx, GDict row) => _fill_formations(row);

	/// <summary>Copies what is typed in the rows into the armies (also the formation: a new choice replaces the old
	/// formation and its units; unticking removes the formation).</summary>
	private void _save_setup()
	{
		var nations = UnitDatabase.Instance.get_nations();
		for (int i = 0; i < Mathf.Min(AM.roster.Count, _setup_rows.Count); i++)
		{
			Army army = AM.roster[i];
			GDict row = _setup_rows[i].AsGodotDictionary();
			string nm = GdPath.Strip(row["name"].As<LineEdit>().Text);
			army.army_name = nm != "" ? nm : Lang.Fill(Lang.T("Player %d"), i + 1);
			army.nation = nations[row["nation"].As<OptionButton>().Selected];
			army.points_limit = (int)row["limit"].As<SpinBox>().Value;
			GArray fids = row["fids"].AsGodotArray();
			var opt = row["formation"].As<OptionButton>();
			if (row["use"].As<CheckBox>().ButtonPressed && opt.Selected >= 0 && opt.Selected < fids.Count)
			{
				army.use_formations = true;
				army.set_main_formation(fids[opt.Selected].ToString());
			}
			else
			{
				army.set_main_formation("");
				army.use_formations = false;
			}
		}
	}

	public void _on_add_player()
	{
		_save_setup();
		AM.set_player_count(AM.roster.Count + 1);
		_build_setup_page();
	}

	public void _on_remove_player()
	{
		_save_setup();
		AM.set_player_count(AM.roster.Count - 1);
		_build_setup_page();
	}

	public void _on_setup_done()
	{
		_save_setup();
		string problem = repeated_names_problem();
		if (problem != "")
		{
			_setup_problem.Text = problem;
			return;
		}
		_show_overview();
	}

	/// <summary>"" or which players' armies share a name (ArmyFiles.name_key: any case, any nation). Two armies of the
	/// players may not have one name.</summary>
	public static string repeated_names_problem()
	{
		var seen = new Dictionary<string, int>();
		var output = new List<string>();
		for (int i = 0; i < AM.roster.Count; i++)
		{
			Army a = AM.roster[i];
			string key = ArmyFiles.name_key(a.army_name);
			if (seen.TryGetValue(key, out int first))
				output.Add(Lang.Fill(Lang.T("players %d and %d are both called %s"), first + 1, i + 1, a.army_name));
			else
				seen[key] = i;
		}
		return output.Count == 0 ? "" : Lang.Fill(Lang.T("Give every army its own name: %s."), string.Join("; ", output));
	}

	// ------------------------------------------------------------------ page 2: overview

	/// <summary>Shows or hides Start battle after Settings &gt; Hide the Battle and Test range sections changed.</summary>
	public void refresh_sections()
	{
		if (_start_btn != null)
			_start_btn.Visible = !AppSettings.hide_battle();
	}

	private void _show_setup()
	{
		_build_setup_page();
		_show_page(_setup_page);
	}

	public void _show_overview()
	{
		UIUtil.clear_children(_blocks);
		for (int i = 0; i < AM.roster.Count; i++)
		{
			var col = COLUMN.Instantiate<Control>();
			Army army = AM.roster[i];
			_blocks.AddChild(col);
			var block = col.GetNode<PlayerBlock>("Block");
			block.setup(i, army);
			block.opened += _open_editor;
			_formation_section(col, i, army);
			_save_row(col, i, army);
		}
		_dyn.SetPressedNoSignal(AM.use_dynamic_points);
		_show_page(_overview_page);
	}

	/// <summary>The formation section under an army's block: formation name, points, what is still missing, and the
	/// button that opens the formation screen.</summary>
	private void _formation_section(Control col, int index, Army army)
	{
		var box = col.GetNode<Control>("Formation");
		box.Visible = army.use_formations;
		if (!army.use_formations)
			return;
		Node rows = box.GetNode("Rows");
		FormationData f = army.main_formation();
		string key = army.main_formation_key();
		rows.GetNode<Control>("NoFormation").Visible = f == null;
		rows.GetNode<Control>("Division").Visible = f != null && f.division != "";
		rows.GetNode<Control>("NameRow").Visible = f != null;
		rows.GetNode<Control>("State").Visible = f != null;
		if (f != null)
		{
			rows.GetNode<Label>("Division").Text = f.division;
			rows.GetNode<Label>("NameRow/FormationName").Text = Lang.Fill(Lang.T("%s   %d pts"), f.name, army.formation_points(key));
			TextureRect pics = UIUtil.formation_icons(f, 24);
			if (pics != null)
				rows.GetNode("NameRow/Pictures").AddChild(pics);
			string[] problems = army.formation_problems(key);
			var state = rows.GetNode<Label>("State");
			state.Text = problems.Length == 0 ? "Ready to field." : "Missing: " + string.Join("; ", problems);
			state.AddThemeColorOverride("font_color", problems.Length == 0 ? UIUtil.GOOD : UIUtil.BAD);
		}
		var b = rows.GetNode<Button>("EditFormation");
		b.Pressed += () => _open_formation(index);
		b.Disabled = FormationDB.for_nation(army.nation).Count == 0;
		box.Set("FrameColor", army.nation != "" ? UnitSheet.color_for(army.nation) : AppTheme.BROWN);
	}

	/// <summary>Under each army: whether it is saved, and Save army (to saved_army/NAME_NATION_army.json).</summary>
	private void _save_row(Control col, int index, Army army)
	{
		var b = col.GetNode<Button>("SaveRow/Save");
		b.Pressed += () => _saved.save_player(index);
		b.TooltipText = Lang.Fill(Lang.T("Save to %s"), ArmyFiles.file_name(army));
		var ex = col.GetNode<Button>("SaveRow/Export");
		ex.Pressed += () => ExportDialog.open(this, army);
		ex.Disabled = army.entries.Count == 0;
		var l = col.GetNode<Label>("SaveRow/SavedState");
		l.Text = SavedArmiesPage.saved_text(army);
		l.AddThemeColorOverride("font_color", army.is_saved() ? UIUtil.GOOD : UIUtil.MUTED);
	}

	public void _open_editor(int index)
	{
		_open_index = index;
		_editor.open_player(index);
		_show_page(_editor);
	}

	public void _open_formation(int index)
	{
		_open_index = index;
		_formation.open_player(index);
		_show_page(_formation);
	}

	/// <summary>The army open in the army editor or formation screen (null on the other pages): Import, export and print
	/// starts on it.</summary>
	public Army current_army()
	{
		if ((_editor.Visible || _formation.Visible) && _open_index >= 0 && _open_index < AM.roster.Count)
			return AM.roster[_open_index];
		return null;
	}

	public void _on_dynamic_toggled(bool on)
	{
		AM.use_dynamic_points = on;
		_show_overview();
	}

	// ------------------------------------------------------------------ battle

	public void _on_start()
	{
		if (AM.roster.Count == 2)
			_launch(new GArray { 0, 1 }, new GArray { 0, 1 });
		else
			_ask_teams();
	}

	/// <summary>More than two players: who plays (2 to 4 of them) and in which team. Players with the same team fight
	/// together, so 2v2, 3v1, 2v1, 1v1v1, 2v1v1 or everyone against everyone are all possible.</summary>
	private void _ask_teams()
	{
		var grid = GetNode<GridContainer>("%TeamsGrid");
		UIUtil.clear_children(grid);
		_team_picks = new GArray();
		for (int i = 0; i < AM.roster.Count; i++)
		{
			Army a = AM.roster[i];
			grid.AddChild(UIUtil.bold_label(Lang.Fill(Lang.T("%s  (%s, %d pts)"), a.army_name, RulesDB.nation_label(a.nation), a.total_points()), 14, UIUtil.INK, HorizontalAlignment.Left));
			var opt = new OptionButton();
			opt.AddItem("Not playing");
			foreach (string t in BattleState.TEAM_NAMES)
				opt.AddItem(t);
			opt.Select(i < BATTLE_MAX_PLAYERS ? 1 + i % 2 : 0);        // A, B, A, B; the rest sit out
			opt.CustomMinimumSize = new Vector2(150, 0);
			grid.AddChild(opt);
			_team_picks.Add(opt);
		}
		_teams_dialog.ResetSize();
		_teams_dialog.PopupCentered();
	}

	public void _on_teams_chosen()
	{
		var players = new GArray();
		var teams = new GArray();
		for (int i = 0; i < _team_picks.Count; i++)
		{
			int sel = _team_picks[i].As<OptionButton>().Selected;
			if (sel > 0)
			{
				players.Add(i);
				teams.Add(sel - 1);
			}
		}
		_launch(players, teams);
	}

	/// <summary>`players` = roster indexes that fight, `teams` = the team id (0-3) of each of them.</summary>
	private void _launch(GArray players, GArray teams)
	{
		string problem = battle_problem(players, teams);
		if (problem != "")
		{
			_status.Text = problem;
			return;
		}
		_status.Text = "";
		AM.clear();
		for (int i = 0; i < players.Count; i++)
			AM.register_army(i, AM.roster[players[i].AsInt32()]);
		AM.battle_teams = teams.Duplicate();
		EmitSignal(SignalName.battle_requested);
	}

	/// <summary>"" when the battle can start, otherwise what is wrong.</summary>
	public static string battle_problem(GArray players, GArray teams)
	{
		if (players.Count < 2)
			return "At least two players must fight.";
		if (players.Count > BATTLE_MAX_PLAYERS)
			return Lang.Fill(Lang.T("A battle has at most %d players (set the others to 'Not playing')."), BATTLE_MAX_PLAYERS);
		var distinct = new HashSet<int>();
		foreach (Variant t in teams)
			distinct.Add(t.AsInt32());
		if (distinct.Count < 2)
			return "Everybody is in the same team: put the players in at least two teams.";
		foreach (Variant i in players)
		{
			Army army = AM.roster[i.AsInt32()];
			if (army.entries.Count == 0)
				return Lang.Fill(Lang.T("%s has no units yet."), army.army_name);
			string[] wrong = army.list_problems();
			if (wrong.Length > 0)
				return Lang.Fill(Lang.T("%s's army list is not legal yet: %s. Fix it in the army editor (or untick Settings > Limit unit quantities)."),
						army.army_name, string.Join(";  ", wrong));
		}
		return "";
	}
}
