using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Base class for the panels of the round manager (one per step of the turn). The panels are made by code (rebuild()
/// clears a panel and builds it again), but their layouts and repeated pieces are scenes (scenes/step_*.tscn and the
/// rows / frames below): unpack() moves a layout scene's controls into the panel.
/// Members keep the GDScript names: the smoke test (GDScript) calls them.
/// </summary>
[GlobalClass]
public partial class StepPanel : VBoxContainer
{
	protected static readonly PackedScene STEP_TOP = GD.Load<PackedScene>("res://scenes/step_top.tscn");
	protected static readonly PackedScene UNIT_MODELS = GD.Load<PackedScene>("res://scenes/unit_models.tscn");
	protected static readonly PackedScene TARGET_WINDOW = GD.Load<PackedScene>("res://scenes/target_window.tscn");

	// UnitDefs / TYRules / ModelTile constants (the same numbers as the GDScript ones)
	public const int OK = 0, BAILED_OUT = 1, DESTROYED = 2;                                       // UnitDefs.Status
	public const int HALTED = 0, TACTICAL = 1, TERRAIN_DASH = 2, CROSS_DASH = 3, ROAD_DASH = 4;   // UnitDefs.MoveMode
	public const int RIDERS_ON_TOP = 3;                                                          // UnitDefs.RIDERS_ON_TOP
	public const int LONG_RANGE_CM = 40;                                                         // TYRules.LONG_RANGE_CM
	public const int STAB_LIMIT_CM = 25;                                                         // TYRules.STAB_LIMIT_CM
	public static readonly string[] MOVE_NAMES = { "Halted", "Tactical", "Terrain Dash", "Cross-Country Dash", "Road Dash" };
	public static readonly string[] TEAM_NAMES = { "Team A", "Team B", "Team C", "Team D" };

	public BattleState state;

	public void setup(BattleState s)
	{
		state = s;
		build();
	}

	/// <summary>Subclasses create their controls here.</summary>
	public virtual void build()
	{
	}

	public void show_card(UnitInstance u) => CardPopup(u.data, this);

	public static void CardPopup(UnitData data, Node host) => CardView.popup(data, host);

	protected static void ConnectRules(RichTextLabel label) => RulePopup.connect_label(label);

	public string unit_text(UnitInstance u) =>
			Lang.Fill("%s  [%d/%d]", u.label, u.active_teams().Count, u.total_teams());

	public string player_title(string step) => Lang.Fill("%s - %s", Lang.t(step), state.active_name());

	protected static string Esc(string s) => s.Replace("[", "[lb]");

	protected static string Needed(int n) => DiceRolls.NeededText(n);

	protected static IEnumerable<UnitInstance> Units(GArray list)
	{
		foreach (Variant v in list)
			yield return v.As<UnitInstance>();
	}

	protected static IEnumerable<TeamState> Models(GArray list)
	{
		foreach (Variant v in list)
			yield return v.As<TeamState>();
	}

	protected static Button MakeButton(string text, Action handler)
	{
		var b = new Button { Text = text };
		b.Pressed += handler;
		return b;
	}

	// ------------------------------------------------------------------ where a model is (used by the Movement step)

	/// <summary>Vehicle models of the same player that are still alive.</summary>
	public GArray carriers_of(int owner_id)
	{
		var outList = new GArray();
		foreach (UnitInstance u in Units(state.living(owner_id)))
			foreach (TeamState t in u.teams)
				if (t.is_vehicle && t.is_alive())
					outList.Add(t);
		return outList;
	}

	/// <summary>The drop-down of one infantry model: On foot / In a building / Inside X / On top of X.
	/// A model that got out of a vehicle during the game cannot get into a vehicle again (buildings are still allowed).</summary>
	public OptionButton place_option(UnitInstance u, TeamState t)
	{
		var opt = new OptionButton { CustomMinimumSize = new Vector2(230, 0) };
		var choices = new List<(string Kind, TeamState Carrier, bool OnTop)> { ("foot", null, false), ("building", null, false) };
		opt.AddItem("On foot");
		opt.AddItem("In a building");
		int current = t.in_building && !t.mounted() ? 1 : 0;
		foreach (TeamState c in Models(carriers_of(u.owner_id)))
		{
			foreach (bool onTop in new[] { false, true })
			{
				bool here = t.mounted() && t.carrier == c && t.on_top == onTop;
				int free = state.free_places(c, onTop);
				if (!here && (free <= 0 || (onTop && !c.rides_on_top_ok)))
					continue;
				if (here)
					current = choices.Count;
				choices.Add(("carrier", c, onTop));
				opt.AddItem(Lang.Fill(Lang.T("%s %s  (%d free)"), onTop ? "On top of" : "Inside", c.team_name, free));
			}
		}
		opt.Select(current);
		opt.TooltipText = "Where this model is. A Team cannot Mount and Dismount in the same turn, and dismounts before its Transport moves.";
		opt.ItemSelected += index => PlaceChosen((int)index, t, choices);
		return opt;
	}

	private void PlaceChosen(int index, TeamState t, List<(string Kind, TeamState Carrier, bool OnTop)> choices)
	{
		var choice = choices[index];
		switch (choice.Kind)
		{
			case "foot":
				state.set_in_building(t, false);
				state.mount(t, null);
				break;
			case "building":
				state.set_in_building(t, true);
				break;
			default:
				state.mount(t, choice.Carrier, choice.OnTop);
				break;
		}
		CallDeferred(MethodName.rebuild);
	}

	public void rebuild()
	{
		UIUtil.clear_children(this);
		build();
	}

	/// <summary>Instantiates a layout scene and moves its controls into this panel (after what is already there).
	/// Returns its unique-named nodes ("%Name" in the scene) by name. Sub-scenes keep their own unique names (find them
	/// through the sub-scene's node).</summary>
	public Dictionary<string, Node> unpack(PackedScene scene)
	{
		Node root = scene.Instantiate();
		var named = new Dictionary<string, Node>();
		var stack = new List<Node>(root.GetChildren());
		while (stack.Count > 0)
		{
			Node n = stack[^1];
			stack.RemoveAt(stack.Count - 1);
			if (n.Owner == root && n.IsUniqueNameInOwner())
				named[n.Name] = n;
			if (n.Owner == root)
				stack.AddRange(n.GetChildren());
		}
		foreach (Node c in root.GetChildren())
		{
			root.RemoveChild(c);
			AddChild(c);
		}
		root.Free();
		return named;
	}

	// ------------------------------------------------------------------ model grids (Artillery and Assault steps)

	/// <summary>A titled parchment box for a grid of model tiles (an instance of scenes/grid_frame.tscn, in a layout scene
	/// or made here): sets its title and colour and returns the box the content goes in. The box grows with its tiles
	/// (the step panel scrolls as a whole: a scroll area of its own here gave the step two or three scrollbars); its
	/// smallest height shows where the models go while it is empty.</summary>
	public VBoxContainer grid_box(PaperPanel frame, string title, Color color)
	{
		frame.FrameColor = color;
		var body = frame.GetNode<VBoxContainer>("%Body");
		body.AddChild(UIUtil.title_bar(title, "", color, 14, ""));
		body.MoveChild(body.GetChild(body.GetChildCount() - 1), 0);
		return frame.GetNode<VBoxContainer>("%Box");
	}

	/// <summary>A small "Card" button that opens the unit's card (put beside a unit's name).</summary>
	public static Button card_button(UnitInstance u, Node host)
	{
		Button b = MakeButton("Card", () => CardPopup(u.data, host));
		b.AddThemeFontSizeOverride("font_size", 11);
		b.CustomMinimumSize = new Vector2(0, 22);
		b.FocusMode = FocusModeEnum.None;
		b.TooltipText = "Show the unit's card";
		return b;
	}

	/// <summary>A unit's heading (its name, a "Card" button) above the grid its model tiles go in
	/// (scenes/unit_models.tscn). With `on_unit` the name is a flat button: a click calls on_unit(u) (used to choose
	/// every model of the unit at once). Returns (the block, the HFlowContainer for the tiles).</summary>
	public (VBoxContainer Block, HFlowContainer Models) unit_models(UnitInstance u, Action<UnitInstance> on_unit)
	{
		var block = UNIT_MODELS.Instantiate<VBoxContainer>();
		string info = u.label;
		if (u.moved())
			info += "   (" + Lang.t(MOVE_NAMES[u.move_mode]) + ")";
		if (u.pinned)
			info += Lang.T("   PINNED");
		var nameLabel = block.GetNode<Label>("%NameLabel");
		var nameButton = block.GetNode<Button>("%NameButton");
		nameLabel.Visible = on_unit == null;
		nameButton.Visible = on_unit != null;
		if (on_unit != null)
		{
			nameButton.Text = info + "   " + Lang.T("(click: all models)");
			nameButton.Pressed += () => on_unit(u);
		}
		else
		{
			nameLabel.Text = info;
		}
		block.GetNode<Button>("%Card").Pressed += () => CardPopup(u.data, this);
		return (block, block.GetNode<HFlowContainer>("%Models"));
	}

	/// <summary>Fills `box` with every unit as a heading and its models as tiles. `chosen` = the models that get the
	/// frame `mark` (ModelTile.Mark); `on_click` is called with (model, unit); `on_unit` (optional) with (unit) when its
	/// name is clicked.</summary>
	public void fill_models(VBoxContainer box, GArray units, GArray chosen, ModelTile.Mark mark,
			Action<TeamState, UnitInstance> on_click, Action<UnitInstance> on_unit = null)
	{
		UIUtil.clear_children(box);
		foreach (UnitInstance u in Units(units))
		{
			var parts = unit_models(u, on_unit);
			foreach (TeamState m in u.teams)
			{
				ModelTile tile = new ModelTile().setup(u, m, state.player_color(u.owner_id));
				tile.set_mark(chosen.Contains(m) ? mark : ModelTile.Mark.NONE);
				tile.clicked += model => on_click(model, u);
				parts.Models.AddChild(tile);
			}
			box.AddChild(parts.Block);
		}
		if (units.Count == 0)
			box.AddChild(UIUtil.note("Nobody here."));
	}

	// ------------------------------------------------------------------ the target window (Shooting and Artillery steps)

	public AcceptDialog _pick_dlg;                  // the target window while it is open
	public int _pick_player = -1;                   // the enemy army shown in it
	public VBoxContainer _pick_box;
	public Label _pick_hint;
	public Label _pick_error;
	private Action<VBoxContainer, GArray> _pickFill;   // fill(box, units): puts the units' model tiles in the window
	private Action _pickClose;                          // called when the window is closed

	/// <summary>The enemy players that still have units, in turn order.</summary>
	public GArray enemy_players()
	{
		var outList = new GArray();
		foreach (UnitInstance u in Units(state.enemy_living()))
			if (!outList.Contains(u.owner_id))
				outList.Add(u.owner_id);
		return outList;
	}

	/// <summary>Opens a window with the enemy models (user request 2026-11-21: they are not shown in the step itself).
	/// With several enemy players their armies are buttons on top; `first_player` is shown first (-1 = the first army).
	/// `fill(box, units)` draws the chosen army's units, `on_close()` runs when the window closes. Call refresh_picker
	/// after every click. `title` and `intro` are shown as given: pass Lang.T("...").</summary>
	public void open_picker(string title, string intro, int first_player, Action<VBoxContainer, GArray> fill, Action on_close)
	{
		GArray players = enemy_players();
		if (players.Count == 0)
			return;
		_pick_player = players.Contains(first_player) ? first_player : players[0].AsInt32();
		_pickFill = fill;
		_pickClose = on_close;
		if (IsInstanceValid(_pick_dlg))
			_pick_dlg.QueueFree();
		_pick_dlg = TARGET_WINDOW.Instantiate<AcceptDialog>();          // scenes/target_window.tscn
		_pick_dlg.Title = title;
		bool several = players.Count > 1;
		_pick_dlg.GetNode<Control>("%ArmyTitle").Visible = several;
		var row = _pick_dlg.GetNode<HBoxContainer>("%ArmyRow");
		row.Visible = several;
		if (several)
		{
			var group = new ButtonGroup();
			foreach (Variant pv in players)
			{
				int p = pv.AsInt32();
				Button b = MakeButton(state.player_names[p].AsString(), () => _on_pick_player(p));
				b.ToggleMode = true;
				b.ButtonGroup = group;
				b.SetPressedNoSignal(p == _pick_player);
				row.AddChild(b);
			}
			intro = Lang.Fill(Lang.T("2. %s"), intro);
		}
		_pick_dlg.GetNode<Label>("%Intro").Text = intro;
		_pick_hint = _pick_dlg.GetNode<Label>("%Hint");
		_pick_error = _pick_dlg.GetNode<Label>("%Error");
		_pick_box = _pick_dlg.GetNode<VBoxContainer>("%Box");
		AddChild(_pick_dlg);
		_pick_dlg.Confirmed += close_picker;
		_pick_dlg.Canceled += close_picker;
		FillPicker();
		_pick_dlg.PopupCentered();
	}

	public bool picker_open() => IsInstanceValid(_pick_dlg);

	public void close_picker()
	{
		if (IsInstanceValid(_pick_dlg))
			_pick_dlg.QueueFree();
		_pick_dlg = null;
		_pickClose?.Invoke();
	}

	public void _on_pick_player(int p)
	{
		_pick_player = p;
		FillPicker();
	}

	private void FillPicker()
	{
		if (!picker_open())
			return;
		var units = new GArray();
		foreach (UnitInstance u in Units(state.enemy_living()))
			if (u.owner_id == _pick_player)
				units.Add(u);
		_pickFill(_pick_box, units);
	}

	/// <summary>Redraws the open window with `hint` (black) and `problem` (red, "" = none).</summary>
	public void refresh_picker(string hint, string problem)
	{
		if (!picker_open())
			return;
		FillPicker();
		_pick_hint.Text = hint;
		_pick_error.Text = problem;
		_pick_error.Visible = problem != "";
	}

	/// <summary>A step heading with a "How it works" button that shows `help` (already translated: pass
	/// Lang.T("...")), and `buttons` on the right. The help used to be a paragraph under the heading; as a button the step
	/// fits on one screen.</summary>
	public HBoxContainer step_top(string title, string help, IEnumerable<Button> buttons)
	{
		var top = STEP_TOP.Instantiate<HBoxContainer>();     // scenes/step_top.tscn
		var head = top.GetNode<Label>("%Head");
		head.Text = player_title(title);
		head.TooltipText = help;
		var how = top.GetNode<Button>("%HowItWorks");
		how.TooltipText = help;
		how.Pressed += () => UIUtil.message(this, Lang.t(title), help);
		foreach (Button b in buttons)
			top.AddChild(b);
		return top;
	}

	/// <summary>Dark text for a check box / radio button on the parchment.</summary>
	public CheckBox ink_check(CheckBox cb)
	{
		foreach (string key in new[] { "font_color", "font_pressed_color", "font_hover_color", "font_hover_pressed_color", "font_focus_color" })
			cb.AddThemeColorOverride(key, UIUtil.INK);
		return cb;
	}

	// ------------------------------------------------------------------ small helpers for the subclasses

	protected static int Int(GDict d, string key, int fallback) => d.TryGetValue(key, out Variant v) ? v.AsInt32() : fallback;

	protected static bool Bool(GDict d, string key) => d.TryGetValue(key, out Variant v) && v.AsBool();

	protected static string Str(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.ToString() : "";
}
