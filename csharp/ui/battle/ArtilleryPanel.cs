using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Artillery Step, model against model (same way of working and layout as the Shooting step, no modes).
///   1. click the models that fire (same kind, same unit, with a bombardment weapon; a unit's name = all of them)
///   2. pick the weapon, set the distance to the Aiming Point and Range In (up to three attempts on the spotter's Skill)
///   3. 'Choose models under the Template...' (a window: army, then models; they may be from several units); set each
///      target unit's situation
///   4. read the explanation and press FIRE: one die per model under the Template
/// A model that cannot be chosen is refused with the reason in red.
/// Also handles aircraft Salvo bombardments and Smoke Bombardments (no targets needed).
/// The fields the smoke test reads keep their GDScript names (_aim_spin, _fire_btn, _chk_skip ...).
/// </summary>
[GlobalClass]
public partial class ArtilleryPanel : StepPanel
{
	public GArray _shooters = new();             // chosen TeamState of _shooterUnit (same kind)
	private UnitInstance _shooterUnit;
	public GArray _targets = new();              // chosen enemy TeamState under the Template (any units)
	public GDict _situ = new();                  // target UnitInstance -> {"gone_to_ground", "bulletproof"}
	public int _weapon = -1;
	private GArray _spotters = new();
	private readonly Dictionary<string, int> _attempts = new();   // "unit_weapon" -> 1..3 (Ranged In) or -1 (failed)
	private string _problem = "";                // why the last click was refused (shown in red until the next good click)

	private Label _hint;
	private Label _error;
	public SpinBox _aim_spin;                    // distance from the battery to the Aiming Point
	private Label _aimReach;
	public VBoxContainer _situ_box;
	private VBoxContainer _ownBox;
	private Button _targetsBtn;
	private VBoxContainer _weaponBox;
	private RichTextLabel _rulesLabel;
	private OptionButton _spotterOpt;
	private CheckBox _chkNight;
	private CheckBox _chkSmoke;
	private CheckBox _chkRepeat;
	public CheckBox _chk_skip;
	private CheckBox _chkNospot;
	private Label _rangeStatus;
	private RichTextLabel _preview;
	private DiceTray _dice;
	private Label _result;
	public Button _fire_btn;

	private static readonly PackedScene LAYOUT = GD.Load<PackedScene>("res://scenes/step_artillery.tscn");
	private static readonly PackedScene TARGET_ROW = GD.Load<PackedScene>("res://scenes/artillery_target_row.tscn");

	/// <summary>Laid out like the Shooting step so it fits the screen: your models and the weapon on the left; spotting,
	/// the models under the Template (chosen in a window), the explanation and FIRE on the right.</summary>
	public override void build()
	{
		SizeFlagsVertical = SizeFlags.ExpandFill;
		AddChild(step_top("Artillery Step", Lang.T("Click your models that fire (same kind, same unit; a unit's name takes all of them). Pick the weapon, set the "
				+ "distance to the Aiming Point and Range In. Then choose every enemy model under the Template. Teams that Moved (except "
				+ "Aircraft) or are Pinned Down (except Armoured Tanks) cannot bombard. Danger Close: no Artillery Template within 10cm of "
				+ "friendly teams (15cm for Salvo). Tanks use Top armour; Infantry and Unarmoured units that are hit are Pinned Down."),
				new[] { MakeButton("Start again", _on_reset), MakeButton("Clear targets", OnClearTargets) }));
		var n = unpack(LAYOUT);                 // scenes/step_artillery.tscn
		_hint = (Label)n["Hint"];
		_error = (Label)n["Error"];
		_ownBox = grid_box((PaperPanel)n["OwnFrame"], "YOUR MODELS  (click the ones that bombard)", AppTheme.BROWN);
		_weaponBox = (VBoxContainer)n["WeaponBox"];
		_rulesLabel = (RichTextLabel)n["Rules"];
		ConnectRules(_rulesLabel);
		_spotterOpt = (OptionButton)n["Spotter"];
		_aim_spin = (SpinBox)n["Aim"];
		_aim_spin.GetLineEdit().AddThemeConstantOverride("minimum_character_width", 3);
		_aim_spin.ValueChanged += _ => UpdatePreview();
		_aimReach = (Label)n["AimReach"];
		_chkRepeat = (CheckBox)n["Repeat"];
		_chk_skip = (CheckBox)n["NoRanging"];
		_chkNospot = (CheckBox)n["NotSeen"];
		_chkSmoke = (CheckBox)n["Smoke"];
		_chkNight = (CheckBox)n["Night"];
		foreach (CheckBox c in new[] { _chkRepeat, _chk_skip, _chkNospot, _chkSmoke, _chkNight })
			c.Toggled += _ => UpdatePreview();
		((Button)n["RangeIn"]).Pressed += () => range_in();
		_rangeStatus = (Label)n["RangeStatus"];
		_targetsBtn = (Button)n["ChooseTargets"];
		_targetsBtn.Pressed += open_targets;
		_situ_box = (VBoxContainer)n["SituBox"];
		_preview = (RichTextLabel)n["Preview"];
		_fire_btn = (Button)n["Fire"];
		_fire_btn.Pressed += () => fire();
		_result = (Label)n["Result"];
		_dice = (DiceTray)n["Dice"];
		_spotters = state.friendly_living();
		foreach (UnitInstance u in Units(_spotters))
			_spotterOpt.AddItem(Lang.Fill(Lang.T("%s (Skill %s)"), u.label, Needed(u.data.skill)));
		_refresh();
	}

	/// <summary>"Choose models under the Template...": the window with the enemy models (StepPanel.open_picker).</summary>
	public void open_targets()
	{
		if (enemy_players().Count == 0)
		{
			AfterClick("No enemy model is left.");
			return;
		}
		int first = _targets.Count > 0 ? state.unit_of(_targets[0].As<TeamState>()).owner_id : _pick_player;
		open_picker(Lang.T("Models under the Template"), Lang.T("Click every model under the Template (a unit's name = all its models)"), first,
				(box, units) => fill_models(box, units, _targets, ModelTile.Mark.TARGET,
						(m, u) => AfterClick(pick_target(u, m)), u => AfterClick(pick_unit_targets(u))),
				_refresh);
		_refresh();
	}

	// ------------------------------------------------------------------ helpers

	/// <summary>The bombardment weapons a model can fire (indexes into its unit's weapons).</summary>
	public static GArray bombard_weapons(UnitInstance u, TeamState m)
	{
		var outList = new GArray();
		foreach (Variant wv in m.weapons)
		{
			int wi = wv.AsInt32();
			if (wi < u.data.weapons.Count && ShootingRules.is_bombardment(u.data.weapons[wi]))
				outList.Add(wi);
		}
		return outList;
	}

	private string Key() => $"{(_shooterUnit != null ? _shooterUnit.GetInstanceId() : 0)}_{_weapon}";

	public int attempt() => _attempts.TryGetValue(Key(), out int a) ? a : 0;

	public bool _is_smoke() =>
		_shooterUnit != null && _weapon >= 0 && ShootingRules.weapon_has(_shooterUnit.data.weapons[_weapon], "Smoke Bombardment");

	/// <summary>The target models grouped by their unit, in the order of the enemy units.</summary>
	private List<(UnitInstance Unit, GArray Models)> Groups()
	{
		var outList = new List<(UnitInstance, GArray)>();
		foreach (UnitInstance u in Units(state.enemy_living()))
		{
			var mine = new GArray();
			foreach (TeamState m in Models(_targets))
				if (u.teams.Contains(m))
					mine.Add(m);
			if (mine.Count > 0)
				outList.Add((u, mine));
		}
		return outList;
	}

	// ------------------------------------------------------------------ choosing

	public void _on_reset()
	{
		_shooters.Clear();
		_shooterUnit = null;
		_targets.Clear();
		_situ.Clear();
		_weapon = -1;
		_problem = "";
		_refresh();
	}

	private void OnClearTargets()
	{
		_targets.Clear();
		_situ.Clear();
		_problem = "";
		_refresh();
	}

	/// <summary>Why model `m` of unit `u` cannot bombard ("" = it can).</summary>
	public string shooter_problem(UnitInstance u, TeamState m)
	{
		if (!m.is_active())
			return Lang.Fill(Lang.T("%s is %s and cannot bombard."), m.code, m.status_text().ToLowerInvariant());
		if (m.mounted())
			return Lang.Fill(Lang.T("%s is being carried by %s and cannot bombard."), m.code, m.carrier.code);
		if (bombard_weapons(u, m).Count == 0)
			return Lang.Fill(Lang.T("%s has no Artillery or Salvo weapon."), m.code);
		string problem = CombatPlan.bombard_problem(u);
		if (problem != "")
			return problem;
		if (m.fired.Count > 0)
			return Lang.Fill(Lang.T("%s already fired this turn: a Bombardment is fired instead of its other weapons."), m.code);
		return "";
	}

	/// <summary>A model of the team playing was clicked: it joins the battery (or leaves it). Returns "" or why not.</summary>
	public string pick_shooter(UnitInstance u, TeamState m)
	{
		if (_shooters.Contains(m))
		{
			_shooters.Remove(m);
			if (_shooters.Count == 0)
				_shooterUnit = null;
			return "";
		}
		string problem = shooter_problem(u, m);
		if (problem != "")
			return problem;
		if (_shooters.Count > 0)
		{
			TeamState first = _shooters[0].As<TeamState>();
			if (u != _shooterUnit || m.kind != first.kind)
				return Lang.Fill(Lang.T("Only models of the same kind from the same unit bombard together (%s are %s)."), _shooterUnit.code, first.kind);
		}
		_shooterUnit = u;
		_shooters.Add(m);
		if (_shooters.Count == 1)
		{
			_chk_skip.SetPressedNoSignal(u.is_air());
			for (int i = 0; i < _spotters.Count; i++)
				if (_spotters[i].As<UnitInstance>() == u)
					_spotterOpt.Select(i);
		}
		return "";
	}

	/// <summary>The name of unit `u` was clicked: every model of it that can bombard joins (one kind: the one already
	/// chosen, else the first that can); if they are all chosen already, they leave. Returns "" or why not.</summary>
	public string pick_unit_shooters(UnitInstance u)
	{
		if (_shooters.Count > 0 && u != _shooterUnit)
			return Lang.Fill(Lang.T("Only models of the same kind from the same unit bombard together (%s are %s)."), _shooterUnit.code, _shooters[0].As<TeamState>().kind);
		string kind = _shooters.Count > 0 ? _shooters[0].As<TeamState>().kind : "";
		string firstProblem = "";
		var pool = new List<TeamState>();
		foreach (TeamState m in u.teams)
		{
			if (kind != "" && m.kind != kind)
				continue;
			if (_shooters.Contains(m))
			{
				pool.Add(m);
				continue;
			}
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
			return Lang.Fill(Lang.T("No model of %s can bombard now: %s"), u.label, firstProblem);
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

	/// <summary>An enemy model was clicked: it is (or is no longer) under the Template.</summary>
	public string pick_target(UnitInstance u, TeamState m)
	{
		if (_targets.Contains(m))
		{
			_targets.Remove(m);
			PruneSitu();
			return "";
		}
		if (_shooters.Count == 0)
			return "First click your models that bombard (gold frame), then the enemy models under the Template.";
		if (u.is_air())
			return "A Bombardment only hits Tank, Infantry and Landed Aircraft teams, not flying Aircraft.";
		if (!m.is_alive())
			return Lang.Fill(Lang.T("%s is already destroyed."), m.code);
		if (m.mounted())
			return Lang.Fill(Lang.T("%s is being carried by %s: choose the vehicle."), m.code, m.carrier.code);
		if (_is_smoke())
			return "A Smoke Bombardment needs no targets: press FIRE to place the Smoke Screen.";
		_targets.Add(m);
		if (!_situ.ContainsKey(u))
			_situ[u] = new GDict { { "gone_to_ground", u.is_gone_to_ground() }, { "bulletproof", false } };
		return "";
	}

	/// <summary>The name of enemy unit `u` was clicked: all its models are under the Template (or, if they all are
	/// already, none).</summary>
	public string pick_unit_targets(UnitInstance u)
	{
		var pool = new List<TeamState>();
		foreach (TeamState m in u.teams)
			if (m.is_alive() && !m.mounted())
				pool.Add(m);
		if (pool.Count == 0)
			return Lang.Fill(Lang.T("%s has no model that can be hit."), u.label);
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

	/// <summary>Forgets the situation of target units that no longer have a model under the Template.</summary>
	private void PruneSitu()
	{
		var keep = new HashSet<UnitInstance>();
		foreach (var g in Groups())
			keep.Add(g.Unit);
		foreach (Variant u in new GArray(_situ.Keys))
			if (!keep.Contains(u.As<UnitInstance>()))
				_situ.Remove(u);
	}

	private void AfterClick(string problem)
	{
		_problem = problem;
		_refresh();
	}

	/// <summary>Is the Aiming Point within the weapon's range? Returns "" or why not.</summary>
	public string range_problem()
	{
		if (_shooterUnit == null || _weapon < 0)
			return "";
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		int d = (int)_aim_spin.Value;
		if (w.range_cm > 0 && d > w.range_cm)
			return Lang.Fill(Lang.T("Out of range: the Aiming Point is %dcm away, %s reaches %dcm."), d, w.weapon_name, w.range_cm);
		if (d < w.range_cm_min)
			return Lang.Fill(Lang.T("Inside minimum range: %s needs the Aiming Point at least %dcm away."), w.weapon_name, w.range_cm_min);
		return "";
	}

	/// <summary>One row per unit under the Template: its models, Gone to Ground, Bulletproof Cover.</summary>
	private void FillSitu()
	{
		UIUtil.clear_children(_situ_box);
		var groups = Groups();
		if (groups.Count == 0)
		{
			_situ_box.AddChild(UIUtil.note("Press 'Choose models under the Template...': each unit under it gets a row here for its situation."));
			return;
		}
		foreach (var (u, models) in groups)
		{
			GDict s = _situ[u].AsGodotDictionary();
			var codes = new List<string>();
			foreach (TeamState m in Models(models))
				codes.Add(m.code);
			var row = TARGET_ROW.Instantiate<HFlowContainer>();      // scenes/artillery_target_row.tscn
			var nameLbl = row.GetNode<Label>("%Name");
			nameLbl.Text = $"{u.label}  ({string.Join(", ", codes)})";
			nameLbl.TooltipText = nameLbl.Text;
			var gone = row.GetNode<CheckBox>("%GoneToGround");
			gone.ButtonPressed = s["gone_to_ground"].AsBool();
			gone.Toggled += on =>
			{
				_situ[u].AsGodotDictionary()["gone_to_ground"] = on;
				UpdatePreview();
			};
			var cover = row.GetNode<CheckBox>("%Cover");
			cover.Visible = u.is_ground();
			if (u.is_ground())
			{
				cover.ButtonPressed = s["bulletproof"].AsBool();
				if (u.foxholes)
				{
					cover.SetPressedNoSignal(true);
					cover.Disabled = true;
					cover.TooltipText = "In Foxholes: Bulletproof Cover by itself (models in buildings too).";
				}
				else
				{
					cover.TooltipText = "Infantry in Bulletproof Cover: a failed save still needs the weapon's Firepower to destroy it (models in buildings count by themselves).";
					cover.Toggled += on =>
					{
						_situ[u].AsGodotDictionary()["bulletproof"] = on;
						UpdatePreview();
					};
				}
			}
			_situ_box.AddChild(row);
		}
	}

	// ------------------------------------------------------------------ drawing

	public void _refresh()
	{
		FillWeapons();
		PruneSitu();
		FillSitu();
		fill_models(_ownBox, state.friendly_living(), _shooters, ModelTile.Mark.SHOOTER,
				(m, u) => AfterClick(pick_shooter(u, m)), u => AfterClick(pick_unit_shooters(u)));
		refresh_picker(Lang.Fill(Lang.T("%d model(s) under the Template. Click a chosen model again to drop it."), _targets.Count), _problem);
		if (_shooters.Count == 0)
			_hint.Text = "Click your models that bombard (gold frame): one kind, one unit. A unit's name takes all of its models.";
		else if (_targets.Count == 0 && !_is_smoke())
			_hint.Text = Lang.Fill(Lang.T("%d model(s) chosen. Pick the weapon, set the distance and Range In, then press 'Choose models under the Template...'."), _shooters.Count);
		else if (_is_smoke())
			_hint.Text = "Smoke Bombardment: Range In, then FIRE to place the Smoke Screen.";
		else
			_hint.Text = Lang.Fill(Lang.T("%d model(s) under the Template. Set each unit's situation, Range In and FIRE."), _targets.Count);
		UpdateStatus();
		UpdatePreview();
	}

	private void ShowError(string planError)
	{
		string msg = _problem;
		if (msg == "" && planError != "")
			msg = Lang.Fill(Lang.T("Cannot fire: %s"), planError);
		_error.Text = msg;
		_error.Visible = msg != "";
	}

	private void FillWeapons()
	{
		UIUtil.clear_children(_weaponBox);
		if (_shooters.Count == 0)
		{
			_weapon = -1;
			_weaponBox.AddChild(UIUtil.note("Choose the models that bombard: their Artillery / Salvo weapons appear here."));
			_rulesLabel.Text = "";
			return;
		}
		GArray options = bombard_weapons(_shooterUnit, _shooters[0].As<TeamState>());
		if (!options.Contains(_weapon))
		{
			_weapon = options.Count > 0 ? options[0].AsInt32() : -1;
			FitAim();
		}
		var group = new ButtonGroup();
		foreach (Variant wv in options)
		{
			int wi = wv.AsInt32();
			WeaponData w = _shooterUnit.data.weapons[wi];
			string stateText = "";
			if (_shooterUnit.used_once.ContainsKey(wi))
			{
				stateText = "   (USED)";
			}
			else
			{
				foreach (TeamState m in Models(_shooters))
					if (m.fired.ContainsKey(wi))
						stateText = "   (ALREADY FIRED)";
			}
			CheckBox cb = ink_check(new CheckBox());
			cb.ButtonGroup = group;
			cb.Text = Lang.Fill(Lang.T("%s   %s, Anti-tank %d, Firepower %s%s%s"), w.weapon_name, w.artillery ? "Artillery" : "Salvo", w.anti_tank,
					Needed(w.firepower), w.rules.Length > 0 ? "   " + string.Join(", ", w.rules) : "", stateText);
			cb.SetPressedNoSignal(wi == _weapon);
			cb.Pressed += () => _on_weapon_chosen(wi);
			_weaponBox.AddChild(cb);
		}
		_rulesLabel.Text = RulesDB.summary_bbcode(_shooterUnit.data, _weapon >= 0 ? _shooterUnit.data.weapons[_weapon] : null);
	}

	public void _on_weapon_chosen(int wi)
	{
		_weapon = wi;
		_problem = "";
		FitAim();
		_refresh();
	}

	/// <summary>Another weapon: a distance it cannot reach is moved into its range (a distance that fits is kept).</summary>
	private void FitAim()
	{
		if (_shooterUnit == null || _weapon < 0 || _aim_spin == null)
			return;
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		int top = w.range_cm > 0 ? w.range_cm : 999;
		_aim_spin.SetValueNoSignal(Math.Clamp((int)_aim_spin.Value, w.range_cm_min, Math.Max(top, w.range_cm_min)));
	}

	private void UpdateStatus()
	{
		UIUtil.set_color(_rangeStatus, UIUtil.INK);
		if (_shooterUnit == null || _weapon < 0)
		{
			_rangeStatus.Text = "Choose models and a weapon";
			return;
		}
		int a = attempt();
		if (a > 0)
		{
			_rangeStatus.Text = Lang.Fill(Lang.T("Ranged In on attempt %d (To Hit +%d)"), a, a - 1);
			UIUtil.set_color(_rangeStatus, UIUtil.GOOD);
		}
		else if (a < 0)
		{
			_rangeStatus.Text = "Failed to Range In: no bombardment this turn";
			UIUtil.set_color(_rangeStatus, UIUtil.BAD);
		}
		else
		{
			_rangeStatus.Text = "Not Ranged In yet";
		}
	}

	// ------------------------------------------------------------------ explanation

	public int weapons_firing()
	{
		int n = _shooters.Count;
		if (_shooterUnit != null && ShootingRules.unit_has(_shooterUnit.data, "MLRS"))
			n *= 2;
		return n;
	}

	private static string JoinStrings(Variant list)
	{
		var parts = new List<string>();
		foreach (Variant s in list.AsGodotArray())
			parts.Add(s.ToString());
		return string.Join(", ", parts);
	}

	private void UpdatePreview()
	{
		if (_preview == null)
			return;
		_fire_btn.Disabled = true;
		ShowReach();
		if (_shooters.Count == 0 || _weapon < 0)
		{
			_preview.Text = "[color=#444444]The explanation of the bombardment appears here once the models and the weapon are chosen.[/color]";
			ShowError("");
			return;
		}
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		int a = attempt();
		int firing = weapons_firing();
		int mod = ShootingRules.weapons_firing_modifier(firing);
		string tooFar = range_problem();
		ShowError(tooFar);
		string text = "";
		if (tooFar != "")
			text += Lang.Fill(Lang.T("[color=#a04000][b]Cannot fire:[/b] %s[/color]\n"), Esc(tooFar));
		text += Lang.Fill(Lang.T("[b]1. Weapons firing:[/b] %d, which changes the score to hit by %+d  [color=#555555](1-2 weapons +1, 3-4 none, 5-6 -1, 7 or more -2%s)[/color]\n"),
				firing, mod, firing != _shooters.Count ? "; special rule MLRS: each launcher counts as two" : "");
		if (a <= 0)
		{
			UnitInstance sp = Spotter();
			GDict ri = CombatPlan.range_in_needed(sp, _shooterUnit);
			if (ri["needed"].AsInt32() > 0)
				text += Lang.Fill(Lang.T("[b]2. Range In:[/b] [color=#a04000]not done yet.[/color] The Spotting Team gets up to three attempts needing [b]%s[/b] (%s). Ranging In on the 2nd attempt gives +1 to hit, on the 3rd +2.\n"),
						Needed(ri["needed"].AsInt32()), Esc(JoinStrings(ri["parts"])));
			else
				text += Lang.Fill(Lang.T("[b]2. Range In:[/b] [color=#a04000]%s Choose another Spotting Team.[/color]\n"), Esc(Str(ri, "error")));
		}
		else
		{
			text += Lang.Fill(Lang.T("[b]2. Ranged In[/b] on attempt %d%s.\n"), a, a == 1 ? "" : Lang.Fill(Lang.T(" (+%d to hit)"), a - 1));
		}
		if (_is_smoke())
		{
			text += Lang.Fill(Lang.T("[b]3. Smoke Bombardment[/b] (special rule): no targets and no Danger Close; a Smoke Screen %dcm long (10cm per weapon). Once per game. It blocks Line of Sight beyond 15cm and gives +1 to hit through it."), firing * 10);
			_fire_btn.Disabled = a <= 0 || tooFar != "";
			_preview.Text = text;
			return;
		}
		if (_targets.Count == 0)
		{
			text += Lang.T("[b]3. Targets:[/b] [color=#a04000]click every enemy model under the Template.[/color]");
			_preview.Text = text;
			return;
		}
		text += Lang.Fill(Lang.T("[b]3. To hit:[/b] one die for every model under the Template (%d dice):\n"), _targets.Count);
		foreach (var (t, models) in Groups())
		{
			var codes = new List<string>();
			foreach (TeamState m in Models(models))
				codes.Add(m.code);
			GDict th = ShootingRules.bombard_needed(_shooterUnit, w, t, firing, Ctx(Math.Max(a, 1), false, t));
			string line = Lang.Fill(Lang.T("      %s (%s): hit on [b]%s[/b]  [color=#555555](%s)[/color]\n"), Esc(t.label), string.Join(", ", codes),
					Needed(th["needed"].AsInt32()), Esc(JoinStrings(th["parts"])));
			if (t.uses_armour())
			{
				int armour = ShootingRules.armour_value(t, "top", w, models.Count > 0 ? models[0].As<TeamState>() : null);
				line += Lang.Fill(Lang.T("            each hit: die + Top armour %d against Anti-tank %d (more = no effect, equal = Firepower %s bails out, less = Firepower %s destroys, else bailed out)"),
						armour, w.anti_tank, Needed(w.firepower), Needed(w.firepower));
				string mixed = ShootingRules.armour_mix_text(t, models, "top", w);
				if (mixed != "")
					line += "\n            " + mixed;
			}
			else
			{
				line += Lang.Fill(Lang.T("            each hit: Save %s; in Bulletproof Cover (building, Foxholes) the shooter must also pass Firepower %s. Hit Infantry and Unarmoured units are Pinned Down."),
						Needed(t.save_value()), Needed(w.firepower));
			}
			text += line + "\n";
		}
		GDict ch = chances();
		if (ch["results"].AsGodotArray().Count > 0)
			text += Lang.Fill(Lang.T("[b]4. Chances (estimate before rolling%s):[/b]\n"), ch["note"].ToString()) + Odds.bbcode(ch["results"].AsGodotArray());
		_fire_btn.Disabled = a <= 0 || tooFar != "";
		_preview.Text = text.StripEdges();
	}

	/// <summary>Odds.estimate of the bombardment on the chosen models: {"results", "note"}. Not Ranged In yet = the
	/// chances of Ranging In on each attempt (with its to-hit penalty) are included; failed to Range In = no results.</summary>
	public GDict chances()
	{
		var none = new GDict { { "results", new GArray() }, { "note", "" } };
		if (_shooterUnit == null || _weapon < 0 || _targets.Count == 0 || _is_smoke())
			return none;
		int a = attempt();
		if (a < 0)
			return none;
		var weights = new GArray { 1.0 };
		var attempts = new List<int> { a };
		string note = "";
		if (a == 0 && !(_chkRepeat.ButtonPressed || _chk_skip.ButtonPressed))
		{
			GDict ri = CombatPlan.range_in_needed(Spotter(), _shooterUnit);
			double q = Odds.pass_chance(ri["needed"].AsInt32());
			if (q <= 0.0)
				return none;
			weights = new GArray { q, (1.0 - q) * q, (1.0 - q) * (1.0 - q) * q };
			attempts = new List<int> { 1, 2, 3 };
			note = Lang.Fill(Lang.T(", including Ranging In: %s"), Odds.pct(q + (1.0 - q) * q + (1.0 - q) * (1.0 - q) * q));
		}
		else if (a == 0)
		{
			attempts = new List<int> { 1 };
		}
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		var lists = new GArray();
		foreach (int at in attempts)
		{
			var entries = new GArray();
			foreach (var (t, models) in Groups())
			{
				GDict c = Ctx(at, false, t);
				double pHit = Odds.hit_chance(ShootingRules.bombard_needed(_shooterUnit, w, t, weapons_firing(), c)["needed"].AsInt32());
				var rctx = new GDict { { "facing", "top" }, { "range_cm", 0 }, { "bulletproof", c["bulletproof"].AsBool() } };
				foreach (TeamState m in Models(models))
					entries.Add(new GDict { { "unit", t }, { "model", m }, { "shots", 1 }, { "p_hit", pHit },
							{ "eff", Odds.hit_effect(w, _shooterUnit, t, m, rctx) } });
			}
			lists.Add(Odds.estimate(entries, true));
		}
		return new GDict { { "results", Odds.mix(lists, weights) }, { "note", note } };
	}

	/// <summary>"(16-180cm)" next to the distance, red when the Aiming Point is out of range.</summary>
	private void ShowReach()
	{
		if (_aimReach == null)
			return;
		if (_shooterUnit == null || _weapon < 0)
		{
			_aimReach.Text = "";
			return;
		}
		WeaponData w = _shooterUnit.data.weapons[_weapon];
		if (w.range_cm <= 0)
		{
			_aimReach.Text = "";
			return;
		}
		_aimReach.Text = w.range_cm_min <= 0 ? Lang.Fill(Lang.T("(max %dcm)"), w.range_cm) : Lang.Fill(Lang.T("(%d-%dcm)"), w.range_cm_min, w.range_cm);
		bool bad = range_problem() != "";
		if (bad)
			_aimReach.Text += "  " + Lang.T("OUT OF RANGE");
		UIUtil.set_color(_aimReach, bad ? UIUtil.BAD : UIUtil.MUTED);
	}

	private UnitInstance Spotter()
	{
		if (_spotterOpt.Selected >= 0 && _spotterOpt.Selected < _spotters.Count)
			return _spotters[_spotterOpt.Selected].As<UnitInstance>();
		return _shooterUnit;
	}

	/// <summary>The bombardment ctx against target unit `u` (its own Gone to Ground and cover; the other ticks are shared).</summary>
	private GDict Ctx(int a, bool laterUnit, UnitInstance u)
	{
		var c = new GDict { { "attempt", a }, { "no_los", _chkNospot.ButtonPressed }, { "smoke", _chkSmoke.ButtonPressed },
				{ "night", _chkNight.ButtonPressed }, { "bulletproof", false }, { "continue", laterUnit } };
		if (u != null && _situ.ContainsKey(u))
		{
			GDict s = _situ[u].AsGodotDictionary();
			c["gone_to_ground"] = s["gone_to_ground"].AsBool();
			c["bulletproof"] = s["bulletproof"].AsBool();
		}
		return c;
	}

	// ------------------------------------------------------------------ range in and fire

	private void Warn(string msg)
	{
		_problem = msg;
		ShowError("");
		state.log_line($"[color=#b35a00](!) {Esc(msg)}[/color]");
	}

	/// <summary>Ranges In (or takes Repeat Bombardment / no ranging). The dice may be typed in by the user: GDScript
	/// waits with TYRules.job_result(job).</summary>
	public RollJob range_in() => RollJob.Start(async () =>
	{
		await RangeIn();
		return default;
	});

	private async Task RangeIn()
	{
		if (_shooterUnit == null || _weapon < 0)
		{
			Warn("Choose the models that bombard and their weapon first.");
			return;
		}
		UnitInstance u = _shooterUnit;
		WeaponData w = u.data.weapons[_weapon];
		foreach (TeamState m in Models(_shooters))
		{
			if (m.fired.ContainsKey(_weapon))
			{
				Warn(Lang.Fill(Lang.T("%s already bombarded or fired ranging shots with that weapon this turn."), m.code));
				return;
			}
		}
		int a;
		if (_chkRepeat.ButtonPressed)
		{
			a = 1;
			state.log_line(Lang.Fill(Lang.T("%s Repeat Bombardment with %s: it is already Ranged In on its Aiming Point, so it Ranges In at once with no penalty."), state.tag(u), Esc(w.weapon_name)));
		}
		else if (_chk_skip.ButtonPressed)
		{
			a = 1;
			state.log_line(Lang.Fill(Lang.T("%s bombards with %s without Ranging In (Aircraft)."), state.tag(u), Esc(w.weapon_name)));
		}
		else
		{
			UnitInstance spotter = Spotter();
			GDict ri = CombatPlan.range_in_needed(spotter, u);
			if (ri["needed"].AsInt32() <= 0)
			{
				Warn(ri.TryGetValue("error", out Variant e) ? e.ToString() : "This team cannot spot.");
				return;
			}
			spotter.spotted_this_turn = true;
			a = await CombatRolls.RangeIn(state, spotter, ri["needed"].AsInt32(), Lang.Fill(Lang.T("%s with %s; %s"), u.label, w.weapon_name, JoinStrings(ri["parts"])));
			if (!IsInstanceValid(this))
				return;                              // the step was closed while the dice were typed in
			if (a == 0)                  // ranging shots only: these models may not Shoot this turn
			{
				foreach (TeamState m in Models(_shooters))
					m.fired[_weapon] = true;
				u.fired_weapons[_weapon] = true;
				u.bombarded_this_turn = true;
				u.shot_this_turn = true;
			}
		}
		_attempts[Key()] = a > 0 ? a : -1;
		_problem = "";
		state.touch();
		_refresh();
	}

	/// <summary>Resolves the bombardment on every chosen model, unit by unit. The job's result = the number of hits
	/// (-1 = not fired). The dice may be typed in by the user: GDScript waits with TYRules.job_result(job).</summary>
	public RollJob fire() => RollJob.Start(async () => await Fire());

	private async Task<int> Fire()
	{
		if (_shooterUnit == null || _weapon < 0)
		{
			Warn("Choose the models that bombard and their weapon first.");
			return -1;
		}
		int a = attempt();
		if (a <= 0)
		{
			Warn("Range In first (the weapon must be Ranged In before it can bombard).");
			return -1;
		}
		string tooFar = range_problem();
		if (tooFar != "")
		{
			Warn(tooFar);
			return -1;
		}
		if (_is_smoke())
		{
			CombatRolls.smoke_bombard(state, _shooterUnit, _weapon, weapons_firing());
			foreach (TeamState m in Models(_shooters))
				m.fired[_weapon] = true;
			_result.Text = "Smoke screen placed.";
			Finish();
			return 0;
		}
		if (_targets.Count == 0)
		{
			Warn("Press 'Choose targets' and click the models under the Template.");
			return -1;
		}
		CombatRolls.begin_rolls();
		var allResults = new GArray();
		int hits = 0;
		int destroyed = 0;
		int bailed = 0;
		bool first = true;
		foreach (var (t, models) in Groups())
		{
			GDict ctx = Ctx(a, !first, t);
			GDict res = await CombatRolls.BombardModels(state, _shooterUnit, _shooters, _weapon, t, models, ctx);
			if (!IsInstanceValid(this))
				return hits;                         // the step was closed while the dice were typed in
			if (!res["ok"].AsBool())
			{
				if (first)
				{
					_result.Text = res.TryGetValue("error", out Variant e) ? e.ToString() : "";
					return -1;
				}
				continue;
			}
			first = false;
			allResults.AddRange(res["results"].AsGodotArray());
			hits += res["hits"].AsInt32();
			destroyed += res["destroyed"].AsInt32();
			bailed += res["bailed"].AsInt32();
		}
		_dice.play_groups(CombatRolls.roll_groups(allResults, "To hit  (green = hit)"));
		_result.Text = Lang.Fill(Lang.T("%d dice: %d hit(s)  ->  %d destroyed, %d bailed out   (details in the event log)"), allResults.Count, hits, destroyed, bailed);
		Finish();
		return hits;
	}

	private void Finish()
	{
		_shooters.Clear();
		_shooterUnit = null;
		_targets.Clear();
		_situ.Clear();
		_weapon = -1;
		_problem = "";
		state.touch();
		_refresh();
		_hint.Text = "Done. Click the next models that bombard.";
	}
}
