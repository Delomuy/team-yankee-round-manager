using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Shooting Step, model against model. No modes: a click on one of your models chooses it as a shooter, a click on
/// an enemy model (in the "Choose targets" window) aims a shot at it.
///   1. click the models that shoot: models of the same kind, from any of your units (a unit's name = all its models)
///   2. "Choose targets...": pick the enemy army (when there are several enemy players), then click the models shot
///      at; every click aims one shot, the + / - buttons on a chosen model (window or target row) aim more or fewer.
///      The shots can never be more than the combined ROF of the shooters. (User request 2026-11-21: enemy models
///      are not shown in the panel, so the step fits the screen without scrolling.)
///   3. pick the weapon, set the distance and situation of each target model, read the explanation, press FIRE
/// A model that cannot be chosen is refused with the reason in red. The volley is split into parts (one shooting unit
/// against target models of one unit in the same situation) by CombatPlan.split_volley; each part is rolled with its
/// own to-hit number. The dice tumble in the dice tray; every roll is also written to the event log.
/// The fields the smoke test reads keep their GDScript names (_shooters, _targets, _situ, _weapon, _situ_box ...).
/// </summary>
[GlobalClass]
public partial class ShootingPanel : StepPanel
{
	private static readonly string[] FACINGS = { "front", "side", "top" };

	public GArray _shooters = new();             // chosen TeamState (same kind, any of the player's units), in click order
	private UnitInstance _shooterUnit;           // unit of the first shooter: its card lists the weapons offered
	public GArray _targets = new();              // chosen enemy TeamState (any units), in click order
	public GDict _shots = new();                 // target TeamState -> shots aimed at it
	public GDict _situ = new();                  // target TeamState -> {"in_range", "long", "facing", "concealed", "gone_to_ground", "bulletproof"}
	private bool _lastLong;                      // "More than 40cm" of a new target (the last one ticked)
	public int _weapon = -1;                     // weapon index on _shooterUnit's card (other units: matched by name)
	private string _problem = "";                // why the last click was refused (shown in red until the next good click)
	private string _planError = "";              // why the volley cannot be fired as it is

	private Label _hint;
	private Label _error;
	private VBoxContainer _ownBox;
	private Button _targetsBtn;
	private VBoxContainer _weaponBox;
	private RichTextLabel _rulesLabel;
	public VBoxContainer _situ_box;
	private CheckBox _chkCommand;
	private CheckBox _chkSmoke;
	private CheckBox _chkNight;
	private CheckBox _chkFireSmoke;
	private RichTextLabel _preview;
	private DiceTray _dice;
	private Label _result;
	private Button _fireBtn;

	private static readonly PackedScene LAYOUT = GD.Load<PackedScene>("res://scenes/step_shooting.tscn");
	private static readonly PackedScene TARGET_ROW = GD.Load<PackedScene>("res://scenes/shooting_target_row.tscn");

	/// <summary>Laid out to fit the screen without scrolling the page: your models on the left (they scroll on their own
	/// when there are many), the chosen targets, the explanation and FIRE on the right. Enemy models are not shown here:
	/// they are picked in the "Choose targets..." window (army first when there are several enemy players, then models).</summary>
	public override void build()
	{
		SizeFlagsVertical = SizeFlags.ExpandFill;
		AddChild(step_top("Shooting Step", Lang.T("Click your models that shoot (all of one kind, from any of your units), then choose the enemy models they "
				+ "shoot at with 'Choose targets...'. Click a unit's name to take all of its models. Every click on an enemy model aims one "
				+ "shot; + and - aim more or fewer. Tick the range and situation of each target, pick the weapon and press FIRE. "
				+ "Bombardments (Artillery / Salvo) are handled in the next step."),
				new[] { MakeButton("Start again", _on_reset), MakeButton("Clear targets", OnClearTargets) }));
		var n = unpack(LAYOUT);                 // scenes/step_shooting.tscn
		_hint = (Label)n["Hint"];
		_error = (Label)n["Error"];
		_ownBox = grid_box((PaperPanel)n["OwnFrame"], "YOUR MODELS  (click the ones that shoot)", AppTheme.BROWN);
		_weaponBox = (VBoxContainer)n["WeaponBox"];
		_rulesLabel = (RichTextLabel)n["Rules"];
		ConnectRules(_rulesLabel);
		_targetsBtn = (Button)n["ChooseTargets"];
		_targetsBtn.Pressed += open_targets;
		_situ_box = (VBoxContainer)n["SituBox"];
		_chkCommand = (CheckBox)n["OutOfCommand"];
		_chkSmoke = (CheckBox)n["Smoke"];
		_chkNight = (CheckBox)n["Night"];
		_chkFireSmoke = (CheckBox)n["FireSmoke"];
		foreach (CheckBox c in new[] { _chkCommand, _chkSmoke, _chkNight, _chkFireSmoke })
			c.Toggled += _ => UpdatePreview();
		_preview = (RichTextLabel)n["Preview"];
		_fireBtn = (Button)n["Fire"];
		_fireBtn.Pressed += () => fire();
		_result = (Label)n["Result"];
		_dice = (DiceTray)n["Dice"];
		_refresh();
	}

	// ------------------------------------------------------------------ the target window

	/// <summary>"Choose targets...": the window with the enemy models (StepPanel.open_picker): the army first when there
	/// are several enemy players (the one already shot at is shown first), then a click on a model aims one shot at it.</summary>
	public void open_targets()
	{
		if (_shooters.Count == 0)
		{
			AfterClick("First click your models that shoot (gold frame), then choose the enemy models they shoot at.");
			return;
		}
		if (enemy_players().Count == 0)
		{
			AfterClick("No enemy model is left to shoot at.");
			return;
		}
		int first = _targets.Count > 0 ? state.unit_of(_targets[0].As<TeamState>()).owner_id : _pick_player;
		open_picker(Lang.T("Choose targets"), Lang.T("Click the models shot at (a unit's name = all its models)"), first,
				(box, units) => FillGrid(box, units, false), _refresh);
		_refresh();
	}

	// ------------------------------------------------------------------ choosing

	private void ClearChoice()
	{
		_shooters.Clear();
		_shooterUnit = null;
		_targets.Clear();
		_shots.Clear();
		_situ.Clear();
		_weapon = -1;
		_problem = "";
	}

	public void _on_reset()
	{
		ClearChoice();
		_refresh();
	}

	private void OnClearTargets()
	{
		_targets.Clear();
		_shots.Clear();
		_situ.Clear();
		_problem = "";
		_refresh();
	}

	/// <summary>Why model `m` of unit `u` cannot shoot in this step ("" = it can). Checked when it is clicked, so a wrong
	/// choice is refused at once instead of only when FIRE is pressed.</summary>
	public string shooter_problem(UnitInstance u, TeamState m)
	{
		if (!m.is_active())
			return Lang.Fill(Lang.T("%s is %s and cannot shoot."), m.code, m.status_text().ToLowerInvariant());
		if (m.mounted())
			return Lang.Fill(Lang.T("%s is being carried by %s and cannot shoot."), m.code, m.carrier.code);
		if (m.bogged())
			return Lang.Fill(Lang.T("%s is Bogged Down and cannot Shoot until its next turn."), m.code);
		if (m.move_mode >= TERRAIN_DASH)
			return Lang.Fill(Lang.T("%s Dashed this turn and cannot Shoot."), m.code);
		if (u.order == "follow_me" || u.order == "cross_here")
			return Lang.T("Teams that used Follow Me! / Cross Here cannot Shoot this turn.");
		if (u.is_strike_aircraft() && !u.air_arrived)
			return Lang.Fill(Lang.T("%s has not arrived yet (roll for Strike Aircraft in the Starting Step)."), u.label);
		if (u.pinned && u.can_be_pinned() && m.move_mode != HALTED)
			return Lang.Fill(Lang.T("%s is Pinned Down and moved: Pinned Down Infantry and Unarmoured teams that Move cannot Shoot at all."), m.code);
		bool anyWeapon = false;
		bool anyFree = false;
		foreach (Variant wv in m.weapons)
		{
			int wi = wv.AsInt32();
			if (wi >= u.data.weapons.Count || ShootingRules.is_bombardment(u.data.weapons[wi]))
				continue;
			anyWeapon = true;
			if (!m.fired.ContainsKey(wi) && CombatPlan.fire_limit(u, m, wi) == "")
				anyFree = true;
		}
		if (!anyWeapon)
			return Lang.Fill(Lang.T("%s has no direct-fire weapon (Artillery and Salvo weapons fire in the Artillery step)."), m.code);
		if (!anyFree)
			return Lang.Fill(Lang.T("%s already fired this turn."), m.code);
		return "";
	}

	/// <summary>A model of the team playing was clicked: it joins the shooters (or leaves them). Returns "" or why not.</summary>
	public string pick_shooter(UnitInstance u, TeamState m)
	{
		if (_shooters.Contains(m))
		{
			_shooters.Remove(m);
			_shooterUnit = _shooters.Count > 0 ? state.unit_of(_shooters[0].As<TeamState>()) : null;
			return "";
		}
		string problem = shooter_problem(u, m);
		if (problem != "")
			return problem;
		if (_shooters.Count > 0)
		{
			TeamState first = _shooters[0].As<TeamState>();
			if (m.kind != first.kind)
				return Lang.Fill(Lang.T("Only models of the same kind shoot together (the chosen ones are %s). Fire, then shoot again with the others."), first.kind);
			if (_weapon >= 0 && CombatPlan.weapon_index(u, m, WeaponName()) < 0)
				return Lang.Fill(Lang.T("%s cannot fire %s."), m.code, WeaponName());
		}
		if (_shooters.Count == 0)
			_shooterUnit = u;
		_shooters.Add(m);
		return "";
	}

	/// <summary>The name of unit `u` was clicked: every model of it that can shoot joins (all of one kind: the kind
	/// already chosen, else the first that can shoot). If they are all chosen already, they leave. Returns "" or why not.</summary>
	public string pick_unit_shooters(UnitInstance u)
	{
		string kind = _shooters.Count > 0 ? _shooters[0].As<TeamState>().kind : "";
		string firstProblem = "";
		var pool = new List<TeamState>();
		foreach (TeamState m in u.teams)
		{
			if (kind != "" && m.kind != kind)
				continue;
			string p = shooter_problem(u, m);
			if (p != "")
			{
				if (firstProblem == "")
					firstProblem = p;
				continue;
			}
			if (kind == "")
				kind = m.kind;
			if (m.kind == kind)
				pool.Add(m);
		}
		if (pool.Count == 0)
		{
			if (firstProblem == "" && _shooters.Count > 0)
				return Lang.Fill(Lang.T("%s has no %s to add (only models of the same kind shoot together)."), u.label, kind);
			return Lang.Fill(Lang.T("No model of %s can shoot now: %s"), u.label, firstProblem);
		}
		bool allIn = true;
		foreach (TeamState m in pool)
			if (!_shooters.Contains(m))
				allIn = false;
		foreach (TeamState m in pool)
		{
			if (allIn || !_shooters.Contains(m))
			{
				string p = pick_shooter(u, m);
				if (p != "")
					return p;
			}
		}
		return "";
	}

	/// <summary>An enemy model was clicked: one shot is aimed at it (a second click drops it). Returns "" or why not.</summary>
	public string pick_target(UnitInstance u, TeamState m)
	{
		if (_targets.Contains(m))
		{
			_targets.Remove(m);
			_shots.Remove(m);
			_situ.Remove(m);
			return "";
		}
		if (_shooters.Count == 0)
			return "First click your models that shoot (gold frame), then the enemy models they shoot at.";
		if (!m.is_alive())
			return Lang.Fill(Lang.T("%s is already destroyed."), m.code);
		if (m.mounted())
			return Lang.Fill(Lang.T("%s is being carried by %s: shoot at the vehicle."), m.code, m.carrier.code);
		if (_weapon < 0)
			return "The chosen models have no direct-fire weapon in common, so they cannot shoot together.";
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		// most lenient cover (Guided weapons need a halted target in cover): the tick box below may still refuse it
		GDict elig = ShootingRules.target_eligibility(_shooterUnit, w, u, m.move_mode == HALTED, true);
		if (!elig["ok"].AsBool())
			return Lang.Fill(Lang.T("%s cannot be shot at with %s: %s"), m.code, w.weapon_name, elig["reason"].ToString());
		int limit = max_shots();
		if (limit <= 0)
			return "The chosen weapon cannot fire now (it has no ROF for how these models moved).";
		if (shots_total() >= limit)
			return Lang.Fill(Lang.T("All %d shots are already aimed (%d model(s) x ROF). Use - on a target to free one."), limit, _shooters.Count);
		_situ[m] = DefaultSitu(u, m);
		_targets.Add(m);
		_shots[m] = 1;
		return "";
	}

	/// <summary>The name of enemy unit `u` was clicked: one shot at each of its models (as long as shots are left); if
	/// they are all chosen already, they are dropped. Returns "" or why not (models added before the problem stay).</summary>
	public string pick_unit_targets(UnitInstance u)
	{
		var pool = new List<TeamState>();
		foreach (TeamState m in u.teams)
			if (m.is_alive() && !m.mounted())
				pool.Add(m);
		if (pool.Count == 0)
			return Lang.Fill(Lang.T("%s has no model that can be shot at."), u.label);
		bool allIn = true;
		foreach (TeamState m in pool)
			if (!_targets.Contains(m))
				allIn = false;
		foreach (TeamState m in pool)
		{
			if (allIn || !_targets.Contains(m))
			{
				string p = pick_target(u, m);
				if (p != "")
					return p;
			}
		}
		return "";
	}

	/// <summary>The situation a new target starts with: that of another chosen model of its unit, else sensible defaults.</summary>
	private GDict DefaultSitu(UnitInstance u, TeamState m)
	{
		foreach (TeamState o in Models(_targets))
			if (o != m && u.teams.Contains(o) && _situ.ContainsKey(o))
				return _situ[o].AsGodotDictionary().Duplicate();
		return new GDict
		{
			{ "in_range", true },                       // Within weapon range (user request 2026-11-21: no distances)
			{ "long", _lastLong },                      // More than 40cm
			{ "facing", 0 },
			{ "concealed", u.is_ground() && m.move_mode == HALTED },
			{ "gone_to_ground", u.is_gone_to_ground() },
			{ "bulletproof", false },                   // buildings and Foxholes count as Bulletproof Cover by themselves
		};
	}

	private GDict Situ(TeamState m) => _situ.ContainsKey(m) ? _situ[m].AsGodotDictionary() : DefaultSitu(state.unit_of(m), m);

	/// <summary>Every chosen target (and the ones chosen next) within range, more than 40cm away when `cm` is.</summary>
	public void set_all_ranges(int cm)
	{
		_lastLong = cm > LONG_RANGE_CM;
		foreach (Variant m in _situ.Keys)
		{
			GDict s = _situ[m].AsGodotDictionary();
			s["in_range"] = true;
			s["long"] = _lastLong;
		}
	}

	/// <summary>The distance the rules get for target model `m`, made from its two tick boxes: within range and not more
	/// than 40cm = 20cm (at least the weapon's minimum range), more than 40cm = 41cm (at least the minimum range), not
	/// within range = one more than the weapon reaches (refused by range_problem first).</summary>
	public int range_cm(TeamState m)
	{
		GDict s = Situ(m);
		int wMin = 0;
		if (_shooterUnit != null && _weapon >= 0)
			wMin = _shooterUnit.data.weapons[_weapon].range_cm_min;
		if (!s["in_range"].AsBool())
			return Math.Max(max_range(m), wMin) + 1;
		if (s["long"].AsBool())
			return Math.Max(LONG_RANGE_CM + 1, wMin);
		return Math.Max(Math.Min(20, LONG_RANGE_CM), wMin);
	}

	/// <summary>Why target model `m` cannot be shot at for its range ticks ("" = it can).</summary>
	public string range_problem(TeamState m)
	{
		if (!_situ.ContainsKey(m) || _shooterUnit == null || _weapon < 0)
			return "";
		GDict s = _situ[m].AsGodotDictionary();
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		if (!s["in_range"].AsBool())
			return Lang.Fill(Lang.T("%s is not within range of %s (tick In range when it is)."), m.code, w.weapon_name);
		if (s["long"].AsBool() && max_range(m) <= LONG_RANGE_CM)
			return Lang.Fill(Lang.T("%s reaches only %dcm, so %s cannot be more than 40cm away."), w.weapon_name, max_range(m), m.code);
		if (!s["long"].AsBool() && w.range_cm_min > LONG_RANGE_CM)
			return Lang.Fill(Lang.T("%s needs targets at least %dcm away: tick More than 40cm."), w.weapon_name, w.range_cm_min);
		return "";
	}

	/// <summary>"within range, more than 40cm" for the explanation.</summary>
	public string range_text(TeamState m)
	{
		GDict s = Situ(m);
		if (!s["in_range"].AsBool())
			return Lang.T("out of range");
		return s["long"].AsBool() ? Lang.T("more than 40cm") : Lang.T("40cm or less");
	}

	/// <summary>The units the chosen targets belong to, in the order they were first clicked.</summary>
	public GArray target_units()
	{
		var outList = new GArray();
		foreach (TeamState m in Models(_targets))
		{
			UnitInstance u = state.unit_of(m);
			if (u != null && !outList.Contains(u))
				outList.Add(u);
		}
		return outList;
	}

	private string WeaponName()
	{
		if (_shooterUnit == null || _weapon < 0 || _weapon >= _shooterUnit.data.weapons.Count)
			return "";
		return _shooterUnit.data.weapons[_weapon].weapon_name;
	}

	/// <summary>The most shots the chosen models have with the chosen weapon (models x ROF, every shooting unit added up).</summary>
	public int max_shots()
	{
		if (_shooters.Count == 0 || _weapon < 0)
			return 0;
		int total = 0;
		foreach (Variant g in CombatPlan.volley_groups(state, _shooters, WeaponName()))
			total += g.AsGodotDictionary()["capacity"].AsInt32();
		return total;
	}

	/// <summary>How far the chosen weapon reaches against target model `m` (0 = no weapon chosen).</summary>
	public int max_range(TeamState m)
	{
		if (_shooterUnit == null || _weapon < 0)
			return 0;
		return ShootingRules.max_range(_shooterUnit.data.weapons[_weapon], state.unit_of(m));
	}

	public int shots_total()
	{
		int total = 0;
		foreach (Variant m in _shots.Keys)
			total += _shots[m].AsInt32();
		return total;
	}

	private int ShotsAt(TeamState m, int fallback) => _shots.TryGetValue(m, out Variant v) ? v.AsInt32() : fallback;

	/// <summary>+ / - on a chosen target. Returns "" or why it was refused.</summary>
	public string change_shots(TeamState m, int delta)
	{
		if (!_targets.Contains(m))
			return "";
		if (delta > 0)
		{
			int limit = max_shots();
			if (shots_total() >= limit)
				return Lang.Fill(Lang.T("No shots left: %d model(s) x ROF = %d shots, all aimed."), _shooters.Count, limit);
			_shots[m] = _shots[m].AsInt32() + 1;
		}
		else
		{
			_shots[m] = _shots[m].AsInt32() - 1;
			if (_shots[m].AsInt32() <= 0)
			{
				_shots.Remove(m);
				_targets.Remove(m);
				_situ.Remove(m);
			}
		}
		return "";
	}

	/// <summary>Fewer shots available (another weapon, a shooter dropped ...): take the extra ones away, last target
	/// first. Without shooters or a weapon the targets are kept, so choosing the shooters again does not lose them.</summary>
	private void TrimShots()
	{
		if (_shooters.Count == 0 || _weapon < 0)
			return;
		int limit = max_shots();
		int i = _targets.Count - 1;
		while (shots_total() > limit && i >= 0)
		{
			TeamState m = _targets[i].As<TeamState>();
			int over = shots_total() - limit;
			int take = Math.Min(over, _shots[m].AsInt32());
			_shots[m] = _shots[m].AsInt32() - take;
			if (_shots[m].AsInt32() <= 0)
			{
				_shots.Remove(m);
				_situ.Remove(m);
				_targets.RemoveAt(i);
			}
			i -= 1;
		}
	}

	private void AfterClick(string problem)
	{
		_problem = problem;
		_refresh();
	}

	private void OnShotsChanged(TeamState m, int delta) => AfterClick(change_shots(m, delta));

	// ------------------------------------------------------------------ distance and situation of each target

	/// <summary>One row per chosen target model: distance, armour hit, Concealed, Gone to Ground, Bulletproof Cover.</summary>
	private void FillSitu()
	{
		UIUtil.clear_children(_situ_box);
		if (_targets.Count == 0)
		{
			_situ_box.AddChild(UIUtil.note("Press 'Choose targets...' and click enemy models: each one gets a row here for its range and situation."));
			return;
		}
		foreach (TeamState m in Models(_targets))
		{
			if (_situ_box.GetChildCount() > 0)
				_situ_box.AddChild(new HSeparator());
			_situ_box.AddChild(SituRow(m));
		}
	}

	private Control SituRow(TeamState m)
	{
		UnitInstance u = state.unit_of(m);
		GDict s = _situ[m].AsGodotDictionary();
		var row = TARGET_ROW.Instantiate<HFlowContainer>();      // scenes/shooting_target_row.tscn
		var nameLbl = row.GetNode<Label>("%Name");
		nameLbl.Text = $"{m.code}  {m.kind}";
		nameLbl.TooltipText = u.label;
		row.GetNode<Button>("%Minus").Pressed += () => OnShotsChanged(m, -1);   // - x2 + : shots at this model
		row.GetNode<Label>("%Count").Text = "x" + ShotsAt(m, 1);
		row.GetNode<Button>("%Plus").Pressed += () => OnShotsChanged(m, 1);

		var inRange = row.GetNode<CheckBox>("%InRange");
		inRange.ButtonPressed = s["in_range"].AsBool();
		var far = row.GetNode<CheckBox>("%Long");
		far.ButtonPressed = s["long"].AsBool();
		var reach = row.GetNode<Label>("%Reach");
		ShowReach(reach, m);
		inRange.Toggled += on =>
		{
			_situ[m].AsGodotDictionary()["in_range"] = on;
			ShowReach(reach, m);
			UpdatePreview();
		};
		far.Toggled += on =>
		{
			_situ[m].AsGodotDictionary()["long"] = on;
			_lastLong = on;
			ShowReach(reach, m);
			UpdatePreview();
		};

		row.GetNode<Control>("%Facing").Visible = u.uses_armour();
		if (u.uses_armour())
		{
			var opt = row.GetNode<OptionButton>("%FacingOption");
			opt.Select(s["facing"].AsInt32());
			opt.ItemSelected += i => SetSitu(m, "facing", (int)i);
		}
		var conc = row.GetNode<CheckBox>("%Concealed");
		conc.ButtonPressed = s["concealed"].AsBool();
		conc.Toggled += on => SetSitu(m, "concealed", on);
		var gone = row.GetNode<CheckBox>("%GoneToGround");
		gone.ButtonPressed = s["gone_to_ground"].AsBool();
		gone.Toggled += on => SetSitu(m, "gone_to_ground", on);
		var cover = row.GetNode<CheckBox>("%Cover");
		cover.Visible = u.is_ground();
		if (u.is_ground())
		{
			cover.ButtonPressed = s["bulletproof"].AsBool();
			if (m.in_building || u.foxholes)
			{
				cover.SetPressedNoSignal(true);
				cover.Disabled = true;
				cover.TooltipText = "In a building or Foxholes: Bulletproof Cover by itself.";
			}
			else
			{
				cover.TooltipText = "Infantry in Bulletproof Cover: a failed save still needs the weapon's Firepower to destroy it.";
				cover.Toggled += on => SetSitu(m, "bulletproof", on);
			}
		}
		var same = row.GetNode<Button>("%CopyToAll");
		same.Visible = _targets.Count > 1;
		same.Pressed += () => CopySitu(m);
		return row;
	}

	/// <summary>"max 80cm" next to a distance, red when the target is out of range or inside the minimum range.</summary>
	private void ShowReach(Label l, TeamState m)
	{
		int top = max_range(m);
		if (top <= 0)
		{
			l.Text = "";
			return;
		}
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		l.Text = w.range_cm_min <= 0 ? Lang.Fill(Lang.T("(max %dcm)"), top) : Lang.Fill(Lang.T("(%d-%dcm)"), w.range_cm_min, top);
		bool bad = range_problem(m) != "";
		if (bad)
			l.Text += "  " + Lang.T("CANNOT BE SHOT");
		UIUtil.set_color(l, bad ? UIUtil.BAD : UIUtil.MUTED);
	}

	private void SetSitu(TeamState m, string key, Variant value)
	{
		if (_situ.ContainsKey(m))
			_situ[m].AsGodotDictionary()[key] = value;
		UpdatePreview();
	}

	private void CopySitu(TeamState from)
	{
		GDict s = _situ[from].AsGodotDictionary();
		foreach (TeamState m in Models(_targets))
		{
			if (m == from)
				continue;
			int keepFacing = _situ[m].AsGodotDictionary()["facing"].AsInt32();
			GDict copy = s.Duplicate();
			_situ[m] = copy;
			if (!state.unit_of(m).uses_armour())
				copy["facing"] = keepFacing;
		}
		_problem = "";
		_refresh();
	}

	// ------------------------------------------------------------------ drawing

	public void _refresh()
	{
		FillWeapons();
		TrimShots();
		FillSitu();
		FillGrid(_ownBox, state.friendly_living(), true);
		refresh_picker(Lang.Fill(Lang.T("%d of %d shots aimed. Click a chosen model again to drop it, + / - for more or fewer shots."), shots_total(), max_shots()), _problem);
		_targetsBtn.Disabled = _shooters.Count == 0;
		if (_shooters.Count == 0)
			_hint.Text = "Click your models that shoot (gold frame): all of one kind, from any of your units. A unit's name takes all of its models.";
		else if (_targets.Count == 0)
			_hint.Text = Lang.Fill(Lang.T("%d model(s) chosen to shoot. Now press 'Choose targets...' and click the enemy models they shoot at."), _shooters.Count);
		else
			_hint.Text = Lang.Fill(Lang.T("%d of %d shots aimed: + and - on a target for more or fewer. Set each target's range and situation, then FIRE."), shots_total(), max_shots());
		UpdatePreview();
	}

	/// <summary>Every unit as a heading (click = all its models) with its models as a grid of tiles under it.</summary>
	private void FillGrid(VBoxContainer box, GArray units, bool own)
	{
		UIUtil.clear_children(box);
		foreach (UnitInstance u in Units(units))
		{
			var parts = unit_models(u, own ? uu => AfterClick(pick_unit_shooters(uu)) : uu => AfterClick(pick_unit_targets(uu)));
			foreach (TeamState m in u.teams)
			{
				ModelTile tile = new ModelTile().setup(u, m, state.player_color(u.owner_id));
				if (own)
				{
					tile.set_mark(_shooters.Contains(m) ? ModelTile.Mark.SHOOTER : ModelTile.Mark.NONE);
					tile.clicked += model => AfterClick(pick_shooter(u, model));
				}
				else
				{
					tile.set_mark(_targets.Contains(m) ? ModelTile.Mark.TARGET : ModelTile.Mark.NONE);
					tile.set_shots(ShotsAt(m, 0));
					tile.shots_changed += OnShotsChanged;
					tile.clicked += model => AfterClick(pick_target(u, model));
				}
				parts.Models.AddChild(tile);
			}
			box.AddChild(parts.Block);
		}
		if (units.Count == 0)
			box.AddChild(UIUtil.note("Nobody left."));
	}

	/// <summary>The weapons the chosen models have (radio buttons): the first model's direct-fire weapons that every
	/// chosen model can fire (matched by name across units).</summary>
	private void FillWeapons()
	{
		UIUtil.clear_children(_weaponBox);
		if (_shooters.Count == 0)
		{
			_weapon = -1;
			_weaponBox.AddChild(UIUtil.note("Choose the models that shoot: their weapons appear here."));
			_rulesLabel.Text = "";
			FitSmoke();
			return;
		}
		TeamState first = _shooters[0].As<TeamState>();
		var options = new List<int>();
		foreach (Variant wv in first.weapons)
		{
			int wi = wv.AsInt32();
			if (wi >= _shooterUnit.data.weapons.Count)
				continue;
			WeaponData w0 = _shooterUnit.data.weapons[wi];
			if (ShootingRules.is_bombardment(w0))
				continue;
			bool everyone = true;
			foreach (TeamState m in Models(_shooters))
				if (CombatPlan.weapon_index(state.unit_of(m), m, w0.weapon_name) < 0)
					everyone = false;
			if (everyone)
				options.Add(wi);
		}
		if (!options.Contains(_weapon))
			_weapon = options.Count > 0 ? options[0] : -1;
		if (options.Count == 0)
			_weaponBox.AddChild(UIUtil.note("These models have no direct-fire weapon in common (set it with 'Weapons per model...' on the unit)."));
		var group = new ButtonGroup();
		foreach (int wi in options)
		{
			WeaponData w = _shooterUnit.data.weapons[wi];
			string rng = Lang.Fill(Lang.T("%dcm"), w.range_cm);
			if (w.range_cm_min > 0)
				rng = Lang.Fill(Lang.T("%d-%dcm"), w.range_cm_min, w.range_cm);
			int fired = 0;
			foreach (TeamState m in Models(_shooters))
				if (m.fired.ContainsKey(CombatPlan.weapon_index(state.unit_of(m), m, w.weapon_name)))
					fired += 1;
			CheckBox cb = ink_check(new CheckBox());
			cb.ButtonGroup = group;
			cb.Text = Lang.Fill(Lang.T("%s   range %s, ROF %s halted / %s moving, Anti-tank %d, Firepower %s%s"), w.weapon_name, rng,
					w.rof_static > 0 ? w.rof_static.ToString() : "-", w.rof_moving > 0 ? w.rof_moving.ToString() : "-",
					w.anti_tank, Needed(w.firepower), fired > 0 ? "   (ALREADY FIRED)" : "");
			cb.SetPressedNoSignal(wi == _weapon);
			int chosen = wi;
			cb.Pressed += () => _on_weapon_chosen(chosen);
			_weaponBox.AddChild(cb);
		}
		_rulesLabel.Text = RulesDB.summary_bbcode(_shooterUnit.data, _weapon >= 0 ? _shooterUnit.data.weapons[_weapon] : null);
		FitSmoke();
	}

	public void _on_weapon_chosen(int wi)
	{
		_weapon = wi;
		_problem = "";
		_refresh();
	}

	/// <summary>"Fire Smoke instead" only for a weapon with the Smoke rule.</summary>
	private void FitSmoke()
	{
		bool canSmoke = _weapon >= 0 && _shooterUnit != null && ShootingRules.weapon_has(_shooterUnit.data.weapons[_weapon], "Smoke");
		_chkFireSmoke.Visible = canSmoke;
		if (!canSmoke)
			_chkFireSmoke.SetPressedNoSignal(false);
	}

	/// <summary>The shooting ctx against target model `m`: its own distance, facing and cover; the volley ticks are shared.</summary>
	private GDict CtxModel(TeamState m)
	{
		GDict s = Situ(m);
		return new GDict
		{
			{ "range_cm", range_cm(m) },
			{ "facing", FACINGS[s["facing"].AsInt32()] },
			{ "concealed", s["concealed"].AsBool() },
			{ "gone_to_ground", s["gone_to_ground"].AsBool() },
			{ "out_of_command", _chkCommand.ButtonPressed },
			{ "smoke", _chkSmoke.ButtonPressed },
			{ "night", _chkNight.ButtonPressed },
			{ "bulletproof", s["bulletproof"].AsBool() },
			{ "target_stationary", m.move_mode == HALTED },
			{ "fire_smoke", _chkFireSmoke.Visible && _chkFireSmoke.ButtonPressed },
		};
	}

	/// <summary>target TeamState -> ctx, for CombatPlan.plan_volley / CombatRolls.FireVolley.</summary>
	public GDict _ctx_for()
	{
		var outDict = new GDict();
		foreach (TeamState m in Models(_targets))
			outDict[m] = CtxModel(m);
		return outDict;
	}

	/// <summary>Shots aimed at each chosen target, in the order of _targets.</summary>
	private GArray ShotList()
	{
		var outList = new GArray();
		foreach (TeamState m in Models(_targets))
			outList.Add(ShotsAt(m, 1));
		return outList;
	}

	/// <summary>Target models of one unit share a part of the volley only when their situation is the same.</summary>
	private GDict Split()
	{
		var keys = new GArray();
		foreach (TeamState m in Models(_targets))
			keys.Add(Json.Stringify(CtxModel(m)));
		return CombatPlan.split_volley(state, _shooters, WeaponName(), _targets, ShotList(), keys);
	}

	/// <summary>Plans the whole volley without rolling: {"ok", "error", "plans"} plus "split".</summary>
	public GDict plan()
	{
		GDict split = Split();
		foreach (TeamState m in Models(_targets))
		{
			string rp = range_problem(m);
			if (rp != "")
				return new GDict { { "ok", false }, { "error", rp }, { "plans", new GArray() }, { "split", split } };
		}
		GDict p = CombatPlan.plan_volley(split, _ctx_for());
		p["split"] = split;
		return p;
	}

	// ------------------------------------------------------------------ explanation

	private void ShowError()
	{
		string msg = _problem;
		if (msg == "" && _planError != "")
			msg = Lang.Fill(Lang.T("Cannot fire: %s"), _planError);
		_error.Text = msg;
		_error.Visible = msg != "";
	}

	private void UpdatePreview()
	{
		if (_preview == null)
			return;
		_planError = "";
		if (_shooters.Count == 0 || _targets.Count == 0 || _weapon < 0)
		{
			_preview.Text = "[color=#444444]The explanation of the shot appears here once the shooters, the targets and the weapon are chosen.[/color]";
			_fireBtn.Disabled = true;
			ShowError();
			return;
		}
		GDict p = plan();
		_fireBtn.Disabled = !p["ok"].AsBool();
		if (!p["ok"].AsBool())
			_planError = p["error"].ToString();
		_preview.Text = explain(p);
		ShowError();
	}

	private static string PartCodes(GDict part)
	{
		var codes = new List<string>();
		foreach (TeamState m in Models(part["targets"].AsGodotArray()))
			codes.Add(m.code);
		return string.Join(", ", codes);
	}

	/// <summary>What the numbers mean, step by step. `p` is the result of plan().</summary>
	public string explain(GDict p)
	{
		if (!p["ok"].AsBool())
			return Lang.Fill(Lang.T("[color=#a04000][b]Cannot fire:[/b] %s[/color]"), Esc(p["error"].ToString()));
		GArray plans = p["plans"].AsGodotArray();
		GDict splitD = p["split"].AsGodotDictionary();
		GArray parts = splitD["parts"].AsGodotArray();
		GArray groups = splitD["groups"].AsGodotArray();
		GDict first = plans[0].AsGodotDictionary();
		WeaponData w = first["w"].As<WeaponData>();
		int top = max_shots();
		GDict ctxFor = _ctx_for();

		// 1. dice
		var perUnit = new List<string>();
		foreach (Variant gv in groups)
		{
			GDict g = gv.AsGodotDictionary();
			perUnit.Add(Lang.Fill(Lang.T("%s: %d model(s), %d shot(s)"), g["unit"].As<UnitInstance>().code, g["models"].AsGodotArray().Count, g["capacity"].AsInt32()));
		}
		string text = Lang.Fill(Lang.T("[b]1. How many dice:[/b] models x ROF = at most [b]%d shots[/b] (%s); you aimed [b]%d[/b], so %d dice are rolled   [color=#555555](ROF = shots per model. Halted ROF if the model did not move, Moving ROF if it moved, is Pinned Down, tried to Dig In or is an aircraft.)[/color]\n"),
				top, string.Join(", ", perUnit), shots_total(), shots_total());

		// 2. to hit, one line per part
		text += Lang.T("[b]2. To hit:[/b]\n");
		for (int i = 0; i < plans.Count; i++)
		{
			GDict pl = plans[i].AsGodotDictionary();
			GDict part = parts[i].AsGodotDictionary();
			int aimed = 0;
			foreach (Variant nv in part["shots"].AsGodotArray())
				aimed += nv.AsInt32();
			var plParts = new List<string>();
			foreach (Variant s in pl["parts"].AsGodotArray())
				plParts.Add(s.ToString());
			text += Lang.Fill(Lang.T("      %s -> %s (%s, %s): %d dice need [b]%s[/b]   [color=#555555](%s)[/color]\n"),
					Esc(part["shooter"].As<UnitInstance>().code), Esc(part["target"].As<UnitInstance>().label), PartCodes(part),
					range_text(part["targets"].AsGodotArray()[0].As<TeamState>()), aimed, Needed(pl["needed"].AsInt32()), Esc(string.Join(", ", plParts)));
			if (pl["needed"].AsInt32() > 6)
				text += Lang.Fill(Lang.T("      [color=#555555]More than 6: roll a 6, then roll again and get %d+.[/color]\n"), pl["needed"].AsInt32() - 2);
		}

		// 3. effect of a hit, per group of targets in the same situation
		bool fireSmoke = CtxModel(_targets[0].As<TeamState>())["fire_smoke"].AsBool();
		if (fireSmoke)
		{
			text += Lang.T("[b]3. Every hit[/b] places a Smoke ball on the target instead of doing damage (special rule Smoke). Shots into, through or out of Smoke get +1 to hit.\n");
		}
		else
		{
			var seen = new HashSet<string>();
			foreach (Variant pv in parts)
			{
				GDict part = pv.AsGodotDictionary();
				string line = ExplainHit(part["target"].As<UnitInstance>(), w, CombatPlan.part_ctx(ctxFor, part), part["targets"].AsGodotArray(), parts.Count > 1);
				if (seen.Add(line))
					text += line;
			}
		}

		// 4. who takes the hits
		var codes = new List<string>();
		foreach (TeamState m in Models(_targets))
			codes.Add($"{m.code} x{ShotsAt(m, 1)}");
		text += Lang.Fill(Lang.T("[b]4. Who takes the hits:[/b] each model takes the hits of the shots aimed at it: %s. "), string.Join(", ", codes));
		int spare = top - shots_total();
		if (spare > 0)
			text += Lang.Fill(Lang.T("[color=#a04000]%d shot(s) not aimed yet: press + on a target or click another model.[/color] "), spare);
		text += Lang.T("5 hits on a unit in one turn Pin Down infantry and guns.");
		text += Lang.T("\n[b]5. Which weapons can fire:[/b] an Infantry model fires one of its weapons per turn; a Tank or Aircraft fires all its MGs or one other weapon.");
		if (!CtxModel(_targets[0].As<TeamState>())["fire_smoke"].AsBool())
			text += Lang.T("\n[b]6. Chances (estimate before rolling):[/b]\n") + Odds.bbcode(chances(p)).TrimSuffix("\n");

		var notes = new List<string>();
		var warnings = new List<string>();
		foreach (Variant plv in plans)
		{
			GDict pl = plv.AsGodotDictionary();
			if (pl.TryGetValue("notes", out Variant nl))
				foreach (Variant n in nl.AsGodotArray())
					if (!notes.Contains(n.ToString()))
						notes.Add(n.ToString());
			foreach (Variant wm in pl["warnings"].AsGodotArray())
				if (!warnings.Contains(wm.ToString()))
					warnings.Add(wm.ToString());
		}
		if (notes.Count > 0)
			text += Lang.Fill(Lang.T("\n[color=#1b5fa8][b]Special rules applied:[/b] %s[/color]"), Esc(string.Join("; ", notes)));
		int riders = 0;
		foreach (TeamState tm in Models(_targets))
			riders += state.passengers(tm, true).Count;
		if (riders > 0)
			text += Lang.Fill(Lang.T("\n[color=#1b5fa8]%d infantry model(s) ride on top of the targets: they are hit every time their tank is hit (Infantry Save, no cover).[/color]"), riders);
		foreach (string wmsg in warnings)
			text += $"\n[color=#a04000](!) {Esc(wmsg)}[/color]";
		return text;
	}

	/// <summary>Odds.estimate of the planned volley `p` (from plan(), must be ok): one entry per target model of every part.</summary>
	public GArray chances(GDict p)
	{
		var entries = new GArray();
		GDict ctxFor = _ctx_for();
		GArray parts = p["split"].AsGodotDictionary()["parts"].AsGodotArray();
		GArray plans = p["plans"].AsGodotArray();
		for (int i = 0; i < parts.Count; i++)
		{
			GDict part = parts[i].AsGodotDictionary();
			GDict pl = plans[i].AsGodotDictionary();
			GDict c = CombatPlan.part_ctx(ctxFor, part);
			var rctx = new GDict
			{
				{ "facing", c.TryGetValue("facing", out Variant f) ? f.ToString() : "front" },
				{ "range_cm", c.TryGetValue("range_cm", out Variant r) ? r.AsInt32() : 0 },
				{ "bulletproof", c.TryGetValue("bulletproof", out Variant b) && b.AsBool() },
			};
			UnitInstance t = part["target"].As<UnitInstance>();
			GArray tms = part["targets"].AsGodotArray();
			GArray shots = part["shots"].AsGodotArray();
			for (int j = 0; j < tms.Count; j++)
			{
				TeamState m = tms[j].As<TeamState>();
				entries.Add(new GDict
				{
					{ "unit", t }, { "model", m }, { "shots", shots[j].AsInt32() }, { "p_hit", Odds.hit_chance(pl["needed"].AsInt32()) },
					{ "eff", Odds.hit_effect(pl["w"].As<WeaponData>(), part["shooter"].As<UnitInstance>(), t, m, rctx) },
				});
			}
		}
		return Odds.estimate(entries, false);
	}

	/// <summary>Step 3 of the explanation for target models `tms` of unit `t` in situation `c`: what a hit on them does.</summary>
	private string ExplainHit(UnitInstance t, WeaponData w, GDict c, GArray tms, bool named)
	{
		var codes = new List<string>();
		foreach (TeamState tm in Models(tms))
			codes.Add(tm.code);
		string head = named ? Lang.Fill(Lang.T("[b]3. Every hit on %s:[/b]"), string.Join(", ", codes)) : "[b]3. Every hit:[/b]";
		if (t.uses_armour())
		{
			string facing = c["facing"].ToString();
			TeamState first = tms.Count > 0 ? tms[0].As<TeamState>() : null;
			int armour = ShootingRules.armour_value(t, facing, w, first);
			string text = Lang.Fill(Lang.T("%s the target rolls a die and adds its %s armour %d. Compared with the weapon's Anti-tank %d:\n"), head, facing, armour, w.anti_tank);
			string mixed = ShootingRules.armour_mix_text(t, tms, facing, w);
			if (mixed != "")
				text += "      " + mixed + "\n";
			text += Lang.Fill(Lang.T("      higher = no effect   |   equal = Firepower %s bails it out   |   lower = Firepower %s destroys it, otherwise bailed out\n"),
					Needed(w.firepower), Needed(w.firepower));
			text += Lang.Fill(Lang.T("      [color=#555555]So it shrugs the hit off on a roll of %d or more (+1 armour beyond %dcm, not against HEAT).[/color]\n"),
					Math.Max(w.anti_tank - armour + 1, 1), LONG_RANGE_CM);
			return text;
		}
		string extra = "";
		bool inCover = c["bulletproof"].AsBool() || t.foxholes;
		foreach (TeamState tm in Models(tms))
			inCover = inCover || tm.in_building;
		if (t.is_air() || (inCover && t.is_ground()))
			extra = Lang.Fill(Lang.T(" %s: after a failed save the shooter must still pass Firepower %s to destroy it."),
					t.is_air() ? "Aircraft" : "Bulletproof Cover (building, Foxholes or ticked)", Needed(w.firepower));
		if (ShootingRules.weapon_has(w, "Brutal") && (t.is_ground() || t.is_unarmoured()))
			extra += Lang.T(" Special rule Brutal: successful saves are rolled again.");
		return Lang.Fill(Lang.T("%s the target model rolls its Save %s. A failed save destroys the model.%s\n"), head, Needed(t.save_value()), extra);
	}

	// ------------------------------------------------------------------ fire

	/// <summary>Rolls the volley. The job's result = that of CombatRolls.FireVolley plus "plan" (the plan of its first
	/// part). The dice may be typed in by the user: GDScript waits with TYRules.job_result(job).</summary>
	public RollJob fire() => RollJob.Start(async () => await Fire());

	private async Task<GDict> Fire()
	{
		if (_shooters.Count == 0 || _targets.Count == 0 || _weapon < 0)
		{
			_problem = "Choose the shooters, the targets and the weapon first.";
			ShowError();
			return new GDict { { "ok", false } };
		}
		foreach (TeamState m in Models(_targets))
		{
			if (range_problem(m) != "")
			{
				_problem = range_problem(m);
				ShowError();
				return new GDict { { "ok", false } };
			}
		}
		CombatRolls.begin_rolls();
		_fireBtn.Disabled = true;                                    // no second press while dice are being typed in
		GDict res = await CombatRolls.FireVolley(state, Split(), _ctx_for());
		if (!IsInstanceValid(this))
			return res;                              // the step was closed while the dice were typed in
		if (!res["ok"].AsBool())
		{
			_result.Text = res.TryGetValue("error", out Variant e) ? e.ToString() : "";
			UpdatePreview();
			return res;
		}
		res["plan"] = res["plans"].AsGodotArray()[0];
		_dice.play_groups(CombatRolls.roll_groups(res["results"].AsGodotArray(), "To hit  (green = hit)"));   // to hit, then saves / armour, then Firepower
		var needs = new List<string>();
		foreach (Variant pl in res["plans"].AsGodotArray())
		{
			string nt = Needed(pl.AsGodotDictionary()["needed"].AsInt32());
			if (!needs.Contains(nt))
				needs.Add(nt);
		}
		_result.Text = Lang.Fill(Lang.T("%d dice needing %s: %d hit(s)  ->  %d destroyed, %d bailed out   (details in the event log)"),
				res["results"].AsGodotArray().Count, string.Join(" / ", needs), res["hits"].AsInt32(), res["destroyed"].AsInt32(), res["bailed"].AsInt32());
		ClearChoice();
		_refresh();
		_hint.Text = "Done. Click your next models that shoot.";
		return res;
	}
}
