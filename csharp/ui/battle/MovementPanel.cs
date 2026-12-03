using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Movement Step, model by model: only the kind of move is chosen (Stationary, Tactical, Terrain / Cross-Country /
/// Road Dash; user request 2026-11-21, no distances), per model or for all models of a unit; Cross tests, where
/// infantry is (on foot, in a building, in or on a vehicle). Movement Orders are given per unit.
/// </summary>
[GlobalClass]
public partial class MovementPanel : StepPanel
{
	public static readonly string[][] ORDERS =
	{
		new[] { "", "- no order -" },
		new[] { "blitz", "Blitz Move (Skill)" },
		new[] { "follow_me", "Follow Me! (Courage)" },
		new[] { "cross_here", "Cross Here" },
		new[] { "dig_in", "Dig In (Skill, instead of Moving)" },
	};
	private static readonly PackedScene UNIT_BLOCK = GD.Load<PackedScene>("res://scenes/movement_unit.tscn");
	private static readonly PackedScene MOVE_BUTTONS = GD.Load<PackedScene>("res://scenes/move_buttons.tscn");

	/// <summary>A choice of the move buttons only (not a UnitDefs.MoveMode): a Tactical move longer than STAB_LIMIT_CM,
	/// for units that can move that far at Tactical and have a Stabiliser / Advanced Stabiliser weapon (user request
	/// 2026-11-22). The model gets MoveMode.TACTICAL and its full Tactical distance, so only stabilised weapons shoot.
	/// GDScript reads it as BattleDefs.FAST_TACTICAL.</summary>
	public const int FAST_TACTICAL = 100;

	/// <summary>Colour of each kind of move: the move buttons and the distances row.</summary>
	private static readonly Color[] MODE_COLOURS = { new(0.35f, 0.30f, 0.25f), new(0.13f, 0.50f, 0.17f), new(0.80f, 0.60f, 0.05f),
			new(0.85f, 0.40f, 0.05f), new(0.70f, 0.13f, 0.13f) };
	private static readonly Color FAST_COLOUR = new(0.05f, 0.40f, 0.45f);   // Tactical over 25cm (teal)

	private static bool HasTest(string order) => order is "blitz" or "follow_me" or "dig_in";

	public override void build()
	{
		AddChild(step_top("Movement Step", Lang.T("Every model moves on its own: press how it moved (Stationary, Tactical or one of the Dashes); "
				+ "'All models' sets the whole unit. The unit's distances are listed by its name in the same colours. Roll a Cross test when a model crosses Difficult Terrain: on a fail it stops there. "
				+ "Models that Dash cannot Shoot or Assault; models that moved shoot with Moving ROF. 'Where' puts infantry in a building, or in / "
				+ "on a vehicle: a model that gets out of a vehicle cannot get into one again this game."), Array.Empty<Button>()));
		foreach (UnitInstance u in Units(state.friendly_living()))
			AddUnit(u);
	}

	private void AddUnit(UnitInstance u)
	{
		var block = UNIT_BLOCK.Instantiate<PaperPanel>();          // scenes/movement_unit.tscn
		block.FrameColor = state.player_color(u.owner_id);
		// ---- the unit: name, movement order, "all models" shortcut
		var nameBtn = block.GetNode<Button>("%Name");
		nameBtn.Text = unit_text(u);
		nameBtn.Pressed += () => show_card(u);
		block.GetNode<Button>("%Card").Pressed += () => CardPopup(u.data, this);
		var orderOpt = block.GetNode<OptionButton>("%Order");       // its items are ORDERS, in that order
		int orderIdx = 0;
		for (int i = 0; i < ORDERS.Length; i++)
			if (ORDERS[i][0] == u.order)
				orderIdx = i;
		orderOpt.Select(orderIdx);
		var orderResult = block.GetNode<Label>("%OrderResult");
		var testBtn = block.GetNode<Button>("%Test");
		testBtn.Pressed += () => OnOrderTest(u, orderResult);
		testBtn.Disabled = !HasTest(u.order);
		orderOpt.ItemSelected += idx => OnOrder((int)idx, u, testBtn, orderResult);
		FillDistances(block, u);

		// ---- its models
		var movers = new GArray();
		foreach (TeamState m in u.teams)
			if (m.is_alive() && m.is_active() && !m.mounted() && !m.bogged())
				movers.Add(m);
		if (movers.Count > 1)
		{
			var allRow = block.GetNode<HBoxContainer>("%AllRow");
			allRow.Visible = true;
			allRow.AddChild(ModeButtons(u, movers, CommonMode(movers), true));
		}
		var grid = block.GetNode<GridContainer>("%Grid");             // its header row is in the scene
		foreach (TeamState m in u.teams)
			if (m.is_alive())
				AddModelRow(grid, u, m);
		AddChild(block);
	}

	/// <summary>Name shown for a kind of move: "Stationary" for Halted (user wording), else the rule name.</summary>
	public static string mode_name(int mode)
	{
		if (mode == FAST_TACTICAL)
			return Lang.Fill(Lang.T("Tactical over %dcm"), STAB_LIMIT_CM);
		return mode == HALTED ? Lang.T("Stationary") : Lang.t(MOVE_NAMES[mode]);
	}

	/// <summary>Do `models` of unit `u` get the "Tactical over 25cm" button? Only when the unit moves more than 25cm at
	/// Tactical (not Aircraft: they have no Tactical limit and are not held by it) and every one of those models carries
	/// a Stabiliser / Advanced Stabiliser weapon itself (its own weapons, not just any weapon on the card). No models
	/// (an empty array) = every living model of the unit.</summary>
	public static bool has_fast_tactical(UnitInstance u, GArray models)
	{
		if (u.is_air())
			return false;
		int lim = u.movement_limit(TACTICAL);
		if (lim >= 0 && lim <= STAB_LIMIT_CM)
			return false;
		GArray list = models;
		if (list.Count == 0)
			list = (GArray)u.alive_teams();
		if (list.Count == 0)
			return false;
		foreach (TeamState m in Models(list))
			if (!model_stabilised(u, m))
				return false;
		return true;
	}

	/// <summary>Does model `m` have a Stabiliser / Advanced Stabiliser weapon among the weapons it fires?</summary>
	public static bool model_stabilised(UnitInstance u, TeamState m)
	{
		foreach (Variant wi in m.weapons)
		{
			if (wi.AsInt32() >= u.data.weapons.Count)
				continue;
			WeaponData w = u.data.weapons[wi.AsInt32()];
			if (ShootingRules.weapon_has(w, "Stabiliser") || ShootingRules.weapon_has(w, "Advanced Stabiliser"))
				return true;
		}
		return false;
	}

	/// <summary>The button that matches how model `m` moved (FAST_TACTICAL for a Tactical move over the limit).</summary>
	public static int choice_of(TeamState m)
	{
		if (m.move_mode == TACTICAL && m.move_distance > STAB_LIMIT_CM)
			return FAST_TACTICAL;
		return m.move_mode;
	}

	/// <summary>The choice every model in `models` has, or -1 when they differ.</summary>
	private static int CommonMode(GArray models)
	{
		int mode = -2;
		foreach (TeamState m in Models(models))
		{
			if (mode == -2)
				mode = choice_of(m);
			else if (mode != choice_of(m))
				return -1;
		}
		return mode;
	}

	/// <summary>One toggle button per kind of move (Stationary, Tactical, Tactical over 25cm when the unit has it, the
	/// three Dashes), coloured as MODE_COLOURS; kinds the card cannot do are greyed out. Pressing one sets it for every
	/// model in `models`.</summary>
	private HBoxContainer ModeButtons(UnitInstance u, GArray models, int current, bool wholeUnit)
	{
		var box = MOVE_BUTTONS.Instantiate<HBoxContainer>();          // scenes/move_buttons.tscn: one styled button per kind
		var group = new ButtonGroup { AllowUnpress = false };
		bool fast = has_fast_tactical(u, models);
		var buttons = new (int Mode, string Path)[] { (HALTED, "%Halted"), (TACTICAL, "%Tactical"), (FAST_TACTICAL, "%Fast"),
				(TERRAIN_DASH, "%TerrainDash"), (CROSS_DASH, "%CrossDash"), (ROAD_DASH, "%RoadDash") };
		foreach (var (mode, path) in buttons)
		{
			var b = box.GetNode<Button>(path);
			if (mode == FAST_TACTICAL && !fast)
			{
				box.RemoveChild(b);                                   // only for units that can do it
				b.Free();
				continue;
			}
			b.ButtonGroup = group;
			b.Text = mode_name(mode);
			if (fast && mode == TACTICAL)
				b.Text = Lang.Fill(Lang.T("Tactical up to %dcm"), STAB_LIMIT_CM);
			b.SetPressedNoSignal(mode == current);
			int lim = u.movement_limit(mode == FAST_TACTICAL ? TACTICAL : mode);
			b.Disabled = mode != HALTED && lim == 0;
			if (b.Disabled)
				b.TooltipText = "This card cannot move this way.";
			else if (mode == FAST_TACTICAL)
				b.TooltipText = Lang.Fill(Lang.T("Tactical move of more than %dcm (up to %s): only weapons with Stabiliser or Advanced Stabiliser can shoot (Stabiliser: +1 to hit), and the team cannot Assault."),
						STAB_LIMIT_CM, lim < 0 ? Lang.T("no limit") : lim + " cm");
			else if (mode != HALTED)
				b.TooltipText = mode_name(mode) + " " + (lim < 0 ? Lang.T("no limit") : lim + " cm");
			b.Pressed += () => OnModePressed(mode, u, models, wholeUnit);
		}
		return box;
	}

	private void OnModePressed(int mode, UnitInstance u, GArray models, bool wholeUnit)
	{
		foreach (TeamState m in Models(models))
			set_mode(u, m, mode);
		state.touch();
		if (wholeUnit || (models.Count == 1 && u.teams.Count > 1))
			CallDeferred(MethodName.rebuild);                          // the model rows / the All models row follow
	}

	/// <summary>Sets how model `m` moved. Only the kind of move is chosen: Stationary = 0 cm, Tactical = its Tactical
	/// distance but at most STAB_LIMIT_CM (so it still shoots without a Stabiliser), FAST_TACTICAL = Tactical at its
	/// full distance (more than the limit), a Dash = that Dash's distance.</summary>
	public void set_mode(UnitInstance u, TeamState m, int mode)
	{
		if (choice_of(m) == mode)
			return;
		if (mode == FAST_TACTICAL)
		{
			m.move_mode = TACTICAL;
			m.move_distance = Math.Max(u.slider_limit(TACTICAL), STAB_LIMIT_CM + 1);
			u.sync_movement();
			LogMode(u, m);
			return;
		}
		m.move_mode = mode;
		if (mode == HALTED)
			m.move_distance = 0;
		else if (mode == TACTICAL)
			m.move_distance = Math.Min(u.slider_limit(mode), STAB_LIMIT_CM);
		else
			m.move_distance = u.slider_limit(mode);
		u.sync_movement();
		LogMode(u, m);
	}

	private void AddModelRow(GridContainer grid, UnitInstance u, TeamState m)
	{
		bool canMove = m.is_active() && !m.mounted() && !m.bogged();
		Label nameLbl = UIUtil.bold_label(m.team_name, 13, UIUtil.INK, HorizontalAlignment.Left);
		nameLbl.CustomMinimumSize = new Vector2(230, 0);
		nameLbl.ClipText = true;
		grid.AddChild(nameLbl);

		if (m.mounted())
		{
			grid.AddChild(UIUtil.label(Lang.Fill(Lang.T("carried: moves with %s"), m.carrier.code), new Color(0.10f, 0.37f, 0.66f)));
			grid.AddChild(UIUtil.label("", UIUtil.INK));
		}
		else
		{
			if (canMove)
			{
				grid.AddChild(ModeButtons(u, new GArray { m }, choice_of(m), false));
			}
			else
			{
				Label mode = UIUtil.label("", UIUtil.INK);
				ShowMode(m, mode);
				mode.Text += "  " + (m.bogged() ? Lang.T("(Bogged Down)") : Lang.T("(cannot move)"));
				grid.AddChild(mode);
			}

			HBoxContainer crossBox = UIUtil.hbox(6);
			var crossBtn = new Button();
			crossBtn.Text = Lang.Fill(Lang.T("Cross (%s)"), Needed(ShootingRules.cross_number(u)));
			crossBtn.TooltipText = "Cross Check when the model enters or starts in Difficult Going. A fail = Bogged Down until its next turn.";
			crossBtn.Disabled = !canMove;
			Label crossResult = UIUtil.label("", UIUtil.INK);
			if (m.cross_failed)
			{
				crossResult.Text = "BOGGED DOWN";
				UIUtil.set_color(crossResult, UIUtil.BAD);
			}
			crossBtn.Pressed += () => OnCross(u, m, crossResult);
			crossBox.AddChild(crossBtn);
			crossBox.AddChild(crossResult);
			grid.AddChild(crossBox);
		}

		if (!m.is_vehicle && u.is_ground())
			grid.AddChild(place_option(u, m));
		else
			grid.AddChild(UIUtil.label("", UIUtil.INK));
	}

	private static void ShowMode(TeamState m, Label lbl)
	{
		lbl.Text = mode_name(choice_of(m));
		UIUtil.set_color(lbl, choice_of(m) == FAST_TACTICAL ? FAST_COLOUR : MODE_COLOURS[m.move_mode]);
	}

	/// <summary>"Tactical 35 cm, Terrain Dash 40 cm, ..." (kinds the card cannot do left out).</summary>
	public string _distances_text(UnitInstance u)
	{
		var parts = new List<string>();
		for (int mode = TACTICAL; mode <= ROAD_DASH; mode++)
		{
			int lim = u.movement_limit(mode);
			if (lim != 0)
				parts.Add(Lang.t(MOVE_NAMES[mode]) + " " + (lim < 0 ? Lang.T("no limit") : lim + " cm"));
		}
		return string.Join(", ", parts);
	}

	/// <summary>One coloured entry per kind of move (the Distances row of scenes/movement_unit.tscn; kinds the card
	/// cannot do are hidden).</summary>
	private static void FillDistances(Control block, UnitInstance u)
	{
		string[] labels = { "", "%Tactical", "%TerrainDash", "%CrossDash", "%RoadDash" };
		for (int mode = TACTICAL; mode <= ROAD_DASH; mode++)
		{
			var lbl = block.GetNode<Label>(labels[mode]);
			int lim = u.movement_limit(mode);
			lbl.Visible = lim != 0;
			lbl.Text = Lang.t(MOVE_NAMES[mode]) + " " + (lim < 0 ? Lang.T("no limit") : lim + " cm");
		}
	}

	private void LogMode(UnitInstance u, TeamState m)
	{
		int idx = m.move_mode;
		string note = idx >= TERRAIN_DASH ? Lang.T(" (Dash: cannot Shoot or Assault)") : "";
		if (choice_of(m) == FAST_TACTICAL)
			note = Lang.T(" (only Stabiliser / Advanced Stabiliser weapons can shoot; cannot Assault)");
		state.log_line(Lang.Fill(Lang.T("%s %s moves: %s%s"), state.tag(u), Esc(m.code), mode_name(choice_of(m)), note));
	}

	private async void OnCross(UnitInstance u, TeamState m, Label result)
	{
		GDict r = await DiceRolls.RollTest(ShootingRules.cross_number(u), Lang.Fill(Lang.T("Cross Check for %s (%s)"), m.code, u.label));
		if (!IsInstanceValid(this))
			return;                                  // the step was closed while the dice were typed in
		string who = $"{state.tag(u)} {Esc(m.code)}";
		if (u.order == "cross_here" && u.data.cross_skill > 0)
			who += Lang.T(" (Cross Here order: Cross number reduced by 1)");
		if (r["auto"].AsBool())
		{
			result.Text = "Auto: no roll";
			UIUtil.set_color(result, UIUtil.GOOD);
			state.log_line(Lang.Fill(Lang.T("%s Cross test: Auto (no roll needed)"), who));
			return;
		}
		int roll = r["roll"].AsInt32();
		string needed = Needed(r["needed"].AsInt32());
		if (r["ok"].AsBool())
		{
			result.Text = Lang.Fill(Lang.T("%d vs %s: crossed"), roll, needed);
			UIUtil.set_color(result, UIUtil.GOOD);
			state.log_line(Lang.Fill(Lang.T("%s Cross test: rolled %d vs %s -> [color=#1f7a2a][b]crosses[/b][/color]"), who, roll, needed));
		}
		else
		{
			m.cross_failed = true;
			u.sync_movement();
			result.Text = Lang.Fill(Lang.T("%d vs %s: BOGGED DOWN"), roll, needed);
			UIUtil.set_color(result, UIUtil.BAD);
			state.log_line(Lang.Fill(Lang.T("%s Cross Check: rolled %d vs %s -> [color=#b02222][b]BOGGED DOWN[/b][/color]: it stops and cannot Move, Shoot or Assault until the start of its next turn, when it frees itself."),
					who, roll, needed));
			CallDeferred(MethodName.rebuild);
		}
		state.touch();
	}

	private void OnOrder(int idx, UnitInstance u, Button testBtn, Label orderResult)
	{
		u.order = ORDERS[idx][0];
		u.order_failed = false;
		orderResult.Text = "";
		testBtn.Disabled = !HasTest(u.order);
		if (u.order == "cross_here")
			state.log_line(Lang.Fill(Lang.T("%s issues Cross Here: teams within 15cm of the Leader reduce their Cross rating by 1 (they cannot Shoot this turn)."), state.tag(u)));
		else if (u.order != "")
			state.log_line(Lang.Fill(Lang.T("%s issues a Movement Order: %s"), state.tag(u), Lang.t(ORDERS[idx][1])));
		state.touch();
	}

	private async void OnOrderTest(UnitInstance u, Label result)
	{
		int needed = u.order == "follow_me" ? u.data.courage : u.data.skill;
		string stat = u.order == "follow_me" ? "Courage" : "Skill";
		GDict r = await DiceRolls.RollTest(needed, Lang.Fill(Lang.T("%s test for the Movement Order of %s"), stat, u.label));
		if (!IsInstanceValid(this))
			return;
		bool ok = r["ok"].AsBool();
		u.order_failed = !ok;
		string effect = "";
		switch (u.order)
		{
			case "blitz":
				effect = ok ? "teams may Move up to 10cm at Tactical (if they stay put they Shoot at Halted ROF)"
						: "teams cannot Dash and suffer +1 to hit when Shooting";
				break;
			case "follow_me":
				effect = ok ? "Leader moves 10cm, then teams may follow 10cm; they cannot Shoot this turn"
						: "no extra move; teams that are In Command still cannot Shoot";
				break;
			case "dig_in":
				effect = ok ? "Foxholes dug: Bulletproof Cover until the teams Move" : "failed to dig in";
				effect += Lang.T("; either way the teams Shoot with Moving ROF and cannot fire a Bombardment");
				if (ok && u.is_ground())
					u.foxholes = true;
				break;
		}
		int roll = r["roll"].AsInt32();
		result.Text = Lang.Fill(Lang.T("%d vs %s: %s"), roll, Needed(needed), ok ? "OK" : "FAILED");
		UIUtil.set_color(result, ok ? UIUtil.GOOD : UIUtil.BAD);
		state.log_line(Lang.Fill(Lang.T("%s %s test (%s): rolled %d vs %s -> %s - %s"),
				state.tag(u), stat, u.order, roll, Needed(needed),
				ok ? "[color=#1f7a2a]passed[/color]" : "[color=#b02222]failed[/color]", effect));
		state.touch();
	}
}
