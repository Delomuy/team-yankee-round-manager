using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Assault Step, model against model.
///   1. press "Assaulting models"  -> click the models that charge (models of one unit)
///   2. press "Defending models"   -> click the enemy models they contact / that are within 20cm (models of one unit)
///   3. Charge into Contact
///   4. Defensive Fire: tick the defenders' weapons; every chosen defender that has the weapon fires it
///   5. Roll the assault: one die per assaulting model that is still OK; hits go on the defending models
///   6. Is it over? Otherwise the defenders test to Counterattack and the roles swap (back to 5).
/// The fields the smoke test reads keep their GDScript names (_att, _over, _def_weapons).
/// </summary>
[GlobalClass]
public partial class AssaultPanel : StepPanel
{
	private enum Mode { IDLE, ATTACKERS, DEFENDERS, FIGHTING }

	private Mode _mode = Mode.IDLE;
	public UnitInstance _att;
	private UnitInstance _def;
	private GArray _attModels = new();           // the models that assault (after a Counterattack: the former defenders)
	private GArray _defModels = new();           // the models in contact
	public bool _over;
	private bool _swapped;                       // true while the enemy's models are the ones assaulting (a Counterattack)
	private bool _countered;                     // a Counterattack has happened: no more Defensive Fire in this assault
	private int _hitsOnAtt;
	public GDict _def_weapons = new();           // weapon index -> CheckBox (Defensive Fire)
	private readonly List<int> _atkWeaponIdx = new();   // entry 0 of the attack option is "Top armour"; the rest are weapons

	private Label _hint;
	private Button _attBtn;
	private Button _defBtn;
	private VBoxContainer _ownBox;
	private VBoxContainer _enemyBox;
	private CheckBox _chkSneak;
	private VBoxContainer _defWeaponBox;
	private OptionButton _atkWeaponOpt;
	private SpinBox _hitSpin;
	private DiceTray _dice;
	private RichTextLabel _status;

	private static readonly PackedScene LAYOUT = GD.Load<PackedScene>("res://scenes/step_assault.tscn");

	public override void build()
	{
		AddChild(step_top("Assault Step", Lang.T("Only Infantry and Armoured Tanks may Assault (not after Dashing, not Unarmoured Tanks). Choose the assaulting "
				+ "models and the defending models, then work through the numbered buttons. After a successful Counterattack the roles "
				+ "swap and you repeat steps 5-6."), Array.Empty<Button>()));

		var n = unpack(LAYOUT);                 // scenes/step_assault.tscn
		_attBtn = (Button)n["Attackers"];
		_attBtn.Pressed += _on_attackers_pressed;
		_defBtn = (Button)n["Defenders"];
		_defBtn.Pressed += _on_defenders_pressed;
		((Button)n["Reset"]).Pressed += _on_reset;
		_hint = (Label)n["Hint"];
		_ownBox = grid_box((PaperPanel)n["OwnFrame"], "YOUR MODELS", AppTheme.BROWN);
		_enemyBox = grid_box((PaperPanel)n["EnemyFrame"], "ENEMY MODELS", AppTheme.RED);
		_chkSneak = (CheckBox)n["Sneak"];
		((Button)n["ChargeButton"]).Pressed += () => charge();
		((Button)n["ChargeCross"]).Pressed += OnChargeCross;
		((Button)n["Scoot"]).Pressed += OnScoot;
		_defWeaponBox = (VBoxContainer)n["DefWeapons"];
		((Button)n["DefensiveFire"]).Pressed += OnDefensive;
		_hitSpin = (SpinBox)n["HitOn"];
		_atkWeaponOpt = (OptionButton)n["AttackWeapon"];
		((Button)n["RollHits"]).Pressed += () => roll_hits();
		((Button)n["Check"]).Pressed += () => check_over();
		_dice = (DiceTray)n["Dice"];
		_status = (RichTextLabel)n["Status"];
		_refresh();
	}

	// ------------------------------------------------------------------ choosing the models

	public void _on_attackers_pressed()
	{
		if (_mode == Mode.FIGHTING)
		{
			_hint.Text = "An assault is in progress: press 'Finish / start again' first.";
			return;
		}
		_mode = Mode.ATTACKERS;
		_refresh();
	}

	public void _on_defenders_pressed()
	{
		if (_mode == Mode.FIGHTING)
		{
			_hint.Text = "An assault is in progress: press 'Finish / start again' first.";
			return;
		}
		if (_attModels.Count == 0)
		{
			_hint.Text = "First press 'Assaulting models' and click the models that charge.";
			return;
		}
		_mode = Mode.DEFENDERS;
		_refresh();
	}

	public void _on_reset()
	{
		_mode = Mode.IDLE;
		_att = null;
		_def = null;
		_attModels = new GArray();
		_defModels = new GArray();
		_over = false;
		_swapped = false;
		_countered = false;
		_hitsOnAtt = 0;
		_refresh();
	}

	private static string CanAssault(UnitInstance u, TeamState m)
	{
		if (u.is_air())
			return "Aircraft cannot Assault.";
		if (u.is_unarmoured())
			return "An Unarmoured Tank cannot Charge into Contact.";
		if (!m.is_active())
			return Lang.Fill(Lang.T("%s is %s and cannot assault."), m.code, m.status_text().ToLowerInvariant());
		if (m.mounted())
			return Lang.Fill(Lang.T("%s is being carried by %s and cannot assault (Passengers cannot Shoot or Assault)."), m.code, m.carrier.code);
		if (m.bogged())
			return Lang.Fill(Lang.T("%s is Bogged Down and cannot Assault until its next turn."), m.code);
		if (u.order == "cross_here")
			return Lang.Fill(Lang.T("%s used a Cross Here order: its teams cannot Shoot or Assault this turn."), u.label);
		if (m.move_mode >= TERRAIN_DASH)
			return Lang.Fill(Lang.T("%s Dashed this turn and cannot Assault."), m.code);
		if (u.is_armored() && m.move_distance > STAB_LIMIT_CM)
		{
			foreach (WeaponData w in u.data.weapons)
				if (ShootingRules.weapon_has(w, "Stabiliser") || ShootingRules.weapon_has(w, "Advanced Stabiliser"))
					return Lang.Fill(Lang.T("%s moved more than %dcm with Stabilisers and cannot Assault."), m.code, STAB_LIMIT_CM);
		}
		return "";
	}

	/// <summary>A model of the team playing was clicked. Returns "" or why it cannot be chosen.</summary>
	public string pick_attacker(UnitInstance u, TeamState m)
	{
		if (_mode != Mode.ATTACKERS)
			return _mode == Mode.FIGHTING ? "An assault is in progress." : "Press 'Assaulting models' first.";
		if (_attModels.Contains(m))
		{
			_attModels.Remove(m);
			if (_attModels.Count == 0)
				_att = null;
			return "";
		}
		string why = CanAssault(u, m);
		if (why != "")
			return why;
		if (_attModels.Count > 0 && u != _att)
			return Lang.Fill(Lang.T("The models of one unit assault together (%s). Finish this assault, then start another."), _att.code);
		_att = u;
		_attModels.Add(m);
		if (_attModels.Count == 1)
			_hitSpin.Value = Math.Max(u.data.assault, 2);
		return "";
	}

	/// <summary>An enemy model was clicked. Returns "" or why it cannot be chosen.</summary>
	public string pick_defender(UnitInstance u, TeamState m)
	{
		if (_mode != Mode.DEFENDERS)
			return _mode == Mode.FIGHTING ? "An assault is in progress." : "Press 'Defending models' first.";
		if (_defModels.Contains(m))
		{
			_defModels.Remove(m);
			if (_defModels.Count == 0)
				_def = null;
			return "";
		}
		if (u.is_air())
			return "Flying Aircraft play no part in Assaults.";
		if (!m.is_alive())
			return Lang.Fill(Lang.T("%s is already destroyed."), m.code);
		if (m.mounted())
			return Lang.Fill(Lang.T("%s is being carried by %s: assault the vehicle."), m.code, m.carrier.code);
		if (_defModels.Count > 0 && u != _def)
			return Lang.Fill(Lang.T("One assault is fought against the models of one unit (%s)."), _def.code);
		_def = u;
		_defModels.Add(m);
		return "";
	}

	private void OnOwnClicked(TeamState m, UnitInstance u)
	{
		string problem = pick_attacker(u, m);
		_refresh();
		if (problem != "")
			_hint.Text = problem;
	}

	private void OnEnemyClicked(TeamState m, UnitInstance u)
	{
		string problem = pick_defender(u, m);
		_refresh();
		if (problem != "")
			_hint.Text = problem;
	}

	// ------------------------------------------------------------------ drawing

	/// <summary>Models of the team playing that are in this fight (they are the defenders after a Counterattack).</summary>
	private GArray OwnModels() => _swapped ? _defModels : _attModels;

	private GArray EnemyModels() => _swapped ? _attModels : _defModels;

	public void _refresh()
	{
		fill_models(_ownBox, state.friendly_living(), OwnModels(), _swapped ? ModelTile.Mark.TARGET : ModelTile.Mark.SHOOTER, OnOwnClicked);
		fill_models(_enemyBox, state.enemy_living(), EnemyModels(), _swapped ? ModelTile.Mark.SHOOTER : ModelTile.Mark.TARGET, OnEnemyClicked);
		_attBtn.Text = OwnModels().Count == 0 ? "1. Assaulting models" : Lang.Fill(Lang.T("1. Assaulting  (%d chosen)"), OwnModels().Count);
		_defBtn.Text = EnemyModels().Count == 0 ? "2. Defending models" : Lang.Fill(Lang.T("2. Defending  (%d chosen)"), EnemyModels().Count);
		FillDefensiveWeapons();
		FillAttackOptions();
		switch (_mode)
		{
			case Mode.IDLE:
				_hint.Text = "Press 'Assaulting models' to start.";
				break;
			case Mode.ATTACKERS:
				_hint.Text = "Click the models that charge (gold frame). Then press 'Defending models'.";
				break;
			case Mode.DEFENDERS:
				_hint.Text = "Click the enemy models that are contacted or within 20cm (red frame). Then 'Charge into Contact'.";
				break;
			case Mode.FIGHTING:
				_hint.Text = _over ? "The assault is over: press 'Finish / start again'." : "Assault in progress: Defensive Fire (4), roll (5), check (6).";
				break;
		}
		UpdateStatus();
	}

	/// <summary>Defensive Fire weapons: one check box per direct-fire weapon the chosen defenders have.</summary>
	private void FillDefensiveWeapons()
	{
		var ticked = new HashSet<int>();
		foreach (Variant wi in _def_weapons.Keys)
		{
			GodotObject cb = _def_weapons[wi].AsGodotObject();
			if (IsInstanceValid(cb) && ((CheckBox)cb).ButtonPressed)
				ticked.Add(wi.AsInt32());
		}
		UIUtil.clear_children(_defWeaponBox);
		_def_weapons = new GDict();
		if (_def == null || _defModels.Count == 0 || _countered)
		{
			_defWeaponBox.AddChild(UIUtil.note(_countered ? "A Counterattack has no Defensive Fire." : "Choose the defending models: their weapons appear here."));
			return;
		}
		for (int i = 0; i < _def.data.weapons.Count; i++)
		{
			WeaponData w = _def.data.weapons[i];
			if (ShootingRules.is_bombardment(w))
				continue;
			int n = defenders_with(i).Count;
			if (n == 0)
				continue;
			CheckBox cb = ink_check(new CheckBox());
			cb.Text = Lang.Fill(Lang.T("%s   %d model(s) x ROF %d, Anti-tank %d, Firepower %s"), w.weapon_name, n, ShootingRules.effective_rof(_def, w, true),
					w.anti_tank, Needed(w.firepower));
			cb.ButtonPressed = ticked.Contains(i);
			_defWeaponBox.AddChild(cb);
			_def_weapons[i] = cb;
		}
	}

	/// <summary>The chosen defending models that are OK and have weapon `widx`.</summary>
	public GArray defenders_with(int widx)
	{
		var outList = new GArray();
		foreach (TeamState m in Models(_defModels))
			if (m.is_active() && !m.mounted() && m.weapons.Contains(widx))
				outList.Add(m);
		return outList;
	}

	private static GArray Active(GArray models)
	{
		var outList = new GArray();
		foreach (TeamState m in Models(models))
			if (m.is_active() && !m.mounted())
				outList.Add(m);
		return outList;
	}

	private static GArray Alive(GArray models)
	{
		var outList = new GArray();
		foreach (TeamState m in Models(models))
			if (m.is_alive())
				outList.Add(m);
		return outList;
	}

	/// <summary>"Hit Side with Anti-tank rating, or Top with Anti-tank 2 and Firepower 1+." Only weapons the assaulting
	/// models have.</summary>
	private void FillAttackOptions()
	{
		int keep = _atkWeaponOpt.Selected;
		_atkWeaponOpt.Clear();
		_atkWeaponIdx.Clear();
		_atkWeaponOpt.AddItem("Top armour: Anti-tank 2, Firepower 1+");
		if (_att != null)
		{
			for (int i = 0; i < _att.data.weapons.Count; i++)
			{
				WeaponData w = _att.data.weapons[i];
				if (ShootingRules.is_bombardment(w) || ShootingRules.weapon_has(w, "Guided") || ShootingRules.weapon_has(w, "Guided AA") || w.anti_tank <= 0)
					continue;
				bool has = false;
				foreach (TeamState m in Models(_attModels))
					if (m.weapons.Contains(i))
						has = true;
				if (!has)
					continue;
				_atkWeaponIdx.Add(i);
				_atkWeaponOpt.AddItem(Lang.Fill(Lang.T("Side armour: %s (AT %d, FP %s)"), w.weapon_name, w.anti_tank, Needed(w.firepower)));
			}
		}
		_atkWeaponOpt.Select(keep >= 0 && keep < _atkWeaponOpt.ItemCount ? keep : 0);
	}

	private static string Codes(GArray models)
	{
		var outList = new List<string>();
		foreach (TeamState m in Models(models))
			outList.Add(m.code);
		return string.Join(", ", outList);
	}

	private void UpdateStatus()
	{
		if (_att == null)
		{
			_status.Text = "[color=#444444]No assault yet. One die is rolled for every assaulting model that is still OK; each hit goes on a defending model in contact (infantry and unarmoured vehicles get no save; tanks are hit on Side or Top armour).[/color]";
			return;
		}
		string t = Lang.Fill(Lang.T("[b]%s[/b]: %s (%d OK)"), Esc(_att.label), Codes(_attModels), Active(_attModels).Count);
		if (_def != null)
			t += Lang.Fill(Lang.T("\n%s [b]%s[/b]: %s (%d still OK)"), _swapped ? "COUNTERATTACKS" : "assaults", Esc(_def.label),
					Codes(_defModels), CombatPlan.contact_remaining(_defModels));
		if (_mode == Mode.FIGHTING)
			t += Lang.Fill(Lang.T("\n[b]Dice:[/b] %d (one per assaulting model that is OK), each hits on %s. Defensive Fire has scored %d hit(s); %d make the assault Fall Back."),
					Active(_attModels).Count, Needed((int)_hitSpin.Value), _hitsOnAtt, _att.total_teams() >= 12 ? 8 : 5);
		if (_over)
			t += Lang.T("\n[color=#8a5a00][b]This assault is over.[/b][/color]");
		_status.Text = t;
	}

	// ------------------------------------------------------------------ steps

	private void Warn(string msg)
	{
		_hint.Text = msg;
		state.log_line($"[color=#b35a00](!) {Esc(msg)}[/color]");
	}

	public bool charge()
	{
		if (_mode == Mode.FIGHTING)
		{
			Warn("This assault has already charged.");
			return false;
		}
		if (_attModels.Count == 0 || _defModels.Count == 0)
		{
			Warn("Choose the assaulting models and the defending models first.");
			return false;
		}
		_mode = Mode.FIGHTING;
		_over = false;
		_swapped = false;
		_countered = false;
		_hitsOnAtt = 0;
		_att.assaulted_this_turn = true;
		state.log_line("");
		state.log_line(Lang.Fill(Lang.T("[b]%s[/b] (%s) charges into contact with %s (%s)."), state.tag(_att), Codes(_attModels), state.tag(_def), Codes(_defModels)));
		state.touch();
		_refresh();
		return true;
	}

	private async void OnChargeCross()
	{
		if (_att == null)
		{
			Warn("Choose the assaulting models first.");
			return;
		}
		GDict r = await DiceRolls.RollTest(ShootingRules.cross_number(_att), Lang.Fill(Lang.T("Cross Check for %s charging through Difficult Terrain"), _att.label));
		if (!IsInstanceValid(this))
			return;                                  // the step was closed while the dice were typed in
		if (r["auto"].AsBool())
			state.log_line(Lang.Fill(Lang.T("%s crosses Difficult Terrain to charge: Auto."), state.tag(_att)));
		else if (r["ok"].AsBool())
			state.log_line(Lang.Fill(Lang.T("%s crosses Difficult Terrain to charge: rolled %d vs %s -> [color=#1f7a2a]crosses[/color]"),
					state.tag(_att), r["roll"].AsInt32(), Needed(r["needed"].AsInt32())));
		else
			state.log_line(Lang.Fill(Lang.T("%s crosses Difficult Terrain to charge: rolled %d vs %s -> [color=#b02222]FAILS: falls back 5cm and the charge is stopped[/color]"),
					state.tag(_att), r["roll"].AsInt32(), Needed(r["needed"].AsInt32())));
	}

	private void OnScoot()
	{
		if (_att == null || _mode == Mode.FIGHTING)
		{
			Warn("Choose a model of the unit first (press 'Assaulting models' and click it). A unit that assaults cannot Shoot and Scoot.");
			return;
		}
		shoot_and_scoot(_att);
	}

	/// <summary>Shoot and Scoot (rules p.35): in the Assault Step instead of assaulting, the Unit Leader takes a Skill
	/// test; on a pass the teams that did not Move in the Movement Step may Move up to 10cm. The job's result = passed.
	/// The dice may be typed in by the user: GDScript waits with TYRules.job_result(job).</summary>
	public RollJob shoot_and_scoot(UnitInstance u) => RollJob.Start(async () => await ShootAndScoot(u));

	private async Task<bool> ShootAndScoot(UnitInstance u)
	{
		if (u.order != "")
		{
			Warn(Lang.Fill(Lang.T("%s already issued a Movement Order this turn (one per turn)."), u.label));
			return false;
		}
		if (u.assaulted_this_turn)
		{
			Warn(Lang.Fill(Lang.T("%s assaulted: Shoot and Scoot is used instead of assaulting."), u.label));
			return false;
		}
		u.order = "shoot_and_scoot";
		GDict r = await DiceRolls.RollTest(u.data.skill, Lang.Fill(Lang.T("Skill test for the Shoot and Scoot order of %s"), u.label));
		if (!IsInstanceValid(this))
			return r["ok"].AsBool();
		u.order_failed = !r["ok"].AsBool();
		state.log_line(Lang.Fill(Lang.T("%s Shoot and Scoot order (Skill): rolled %d vs %s -> %s"), state.tag(u), r["roll"].AsInt32(), Needed(u.data.skill),
				r["ok"].AsBool() ? "[color=#1f7a2a]passed[/color]: teams that did not Move in the Movement Step may now Move up to 10cm"
						: "[color=#b02222]failed[/color]: the unit stays where it is"));
		_on_reset();
		state.touch();
		return r["ok"].AsBool();
	}

	private void OnDefensive()
	{
		var picked = new GArray();
		foreach (Variant wi in _def_weapons.Keys)
			if (((CheckBox)_def_weapons[wi].AsGodotObject()).ButtonPressed)
				picked.Add(wi.AsInt32());
		defensive_fire(picked);
	}

	/// <summary>Defensive Fire with the given weapon indexes of the defending unit. The job's result = the hits scored.
	/// The dice may be typed in by the user: GDScript waits with TYRules.job_result(job).</summary>
	public RollJob defensive_fire(GArray weapon_indexes) => RollJob.Start(async () => await DefensiveFire(weapon_indexes));

	private async Task<int> DefensiveFire(GArray weaponIndexes)
	{
		if (_mode != Mode.FIGHTING || _over)
		{
			Warn("Charge into Contact first (step 3), or this assault is already over.");
			return 0;
		}
		if (_countered)
		{
			Warn("A Counterattack has no Defensive Fire.");
			return 0;
		}
		if (_chkSneak.ButtonPressed && _def.uses_armour())
		{
			state.log_line(Lang.Fill(Lang.T("%s cannot fire Defensive Fire: the Infantry sneaked up on it."), state.tag(_def)));
			return 0;
		}
		if (weaponIndexes.Count == 0)
		{
			Warn("Tick at least one defending weapon (or skip Defensive Fire).");
			return 0;
		}
		CombatRolls.begin_rolls();
		int hitsNow = 0;
		var dice = new GArray();
		foreach (Variant wv in weaponIndexes)
		{
			int wi = wv.AsInt32();
			GArray shooters = defenders_with(wi);
			GArray targets = Alive(_attModels);
			if (shooters.Count == 0 || targets.Count == 0)
				continue;
			var ctx = new GDict { { "defensive", true }, { "range_cm", 10 }, { "facing", "side" }, { "concealed", false },
					{ "gone_to_ground", false }, { "target_stationary", false } };
			GDict res = await CombatRolls.FireModels(state, _def, shooters, wi, _att, targets, ctx);
			if (!IsInstanceValid(this))
				return hitsNow;                      // the step was closed while the dice were typed in
			if (res["ok"].AsBool())
			{
				hitsNow += res["hits"].AsInt32();
				dice.AddRange(res["results"].AsGodotArray());
			}
		}
		_dice.play_groups(CombatRolls.roll_groups(dice, "Defensive Fire to hit  (green = hit)"));
		_hitsOnAtt += hitsNow;
		int threshold = _att.total_teams() >= 12 ? 8 : 5;
		if (_hitsOnAtt >= threshold)
		{
			bool falls = true;
			if (_att.uses_armour() && _att.armour("top", null) <= 2)
			{
				// Tanks with Top armour 1 or 2 only Fall Back if two or more are Bailed Out or Destroyed.
				falls = _att.count_status(BAILED_OUT) + _att.count_status(DESTROYED) >= 2;
			}
			if (falls)
			{
				if (_att.can_be_pinned())
					_att.pinned = true;
				_over = true;
				state.log_line(Lang.Fill(Lang.T("[b]%s took %d hits from Defensive Fire: it Falls Back 5cm%s and the assault ends.[/b]"),
						state.tag(_att), _hitsOnAtt, _att.pinned ? " and is Pinned Down" : ""));
			}
		}
		state.touch();
		_refresh();
		return hitsNow;
	}

	/// <summary>The assaulting models roll to hit. The job's result = that of CombatRolls.AssaultAttack. The dice may be
	/// typed in by the user: GDScript waits with TYRules.job_result(job).</summary>
	public RollJob roll_hits() => RollJob.Start(async () => await RollHits());

	private async Task<GDict> RollHits()
	{
		if (_mode != Mode.FIGHTING || _over)
		{
			Warn("Charge into Contact first (step 3), or this assault is already over.");
			return new GDict { { "ok", false } };
		}
		int attackers = Active(_attModels).Count;
		if (attackers == 0)
		{
			Warn("No assaulting model is still OK: check whether the assault is over (step 6).");
			return new GDict { { "ok", false } };
		}
		WeaponData w;
		string facing = "top";
		int sel = _atkWeaponOpt.Selected;
		if (sel > 0 && sel - 1 < _atkWeaponIdx.Count)
		{
			w = _att.data.weapons[_atkWeaponIdx[sel - 1]];
			facing = "side";
		}
		else
		{
			w = CombatPlan.assault_top_weapon();
		}
		CombatRolls.begin_rolls();
		GDict res = await CombatRolls.AssaultAttack(state, _att, attackers, _def, _defModels, (int)_hitSpin.Value, w, facing);
		if (!IsInstanceValid(this))
			return res;                              // the step was closed while the dice were typed in
		if (res["ok"].AsBool() && res.ContainsKey("results"))
			_dice.play_groups(CombatRolls.roll_groups(res["results"].AsGodotArray(), "Assault to hit  (green = hit)"));
		_refresh();
		return res;
	}

	/// <summary>Step 6. The job's result = "won", "broke_off", "counterattack" or "" (nothing to check). The dice may be
	/// typed in by the user: GDScript waits with TYRules.job_result(job).</summary>
	public RollJob check_over() => RollJob.Start(async () => await CheckOver());

	private async Task<string> CheckOver()
	{
		if (_mode != Mode.FIGHTING || _over)
		{
			Warn("There is no assault to check (charge first, or it is already over).");
			return "";
		}
		if (CombatPlan.contact_remaining(_defModels) == 0)
		{
			_over = true;
			state.log_line(Lang.Fill(Lang.T("[b]The assault is over:[/b] every defender in contact is Destroyed or Bailed Out. %s wins; surviving defenders Break Off. The victor may move up to 10cm."), state.tag(_att)));
			_refresh();
			return "won";
		}
		int need = _def.data.counterattack;
		if (need <= 0)
		{
			_over = true;
			state.log_line(Lang.Fill(Lang.T("%s has no Counterattack rating: it Breaks Off (retires 15cm or is Destroyed). %s may move up to 10cm."), state.tag(_def), state.tag(_att)));
			_refresh();
			return "broke_off";
		}
		GDict r = await DiceRolls.RollTest(need, Lang.Fill(Lang.T("Counterattack test for %s"), _def.label));
		if (!IsInstanceValid(this))
			return "";                               // the step was closed while the dice were typed in
		if (!r["ok"].AsBool())
		{
			_over = true;
			state.log_line(Lang.Fill(Lang.T("%s tests to Counterattack: rolled %d vs %s -> [color=#b02222]fails: Breaks Off[/color] (retires 15cm or is Destroyed). %s may move up to 10cm."),
					state.tag(_def), r["roll"].AsInt32(), Needed(need), state.tag(_att)));
			_refresh();
			return "broke_off";
		}
		state.log_line(Lang.Fill(Lang.T("%s tests to Counterattack: rolled %d vs %s -> [color=#1f7a2a][b]COUNTERATTACK![/b][/color] The defenders become the assaulters (no Defensive Fire)."),
				state.tag(_def), r["roll"].AsInt32(), Needed(need)));
		UnitInstance oldAtt = _att;
		GArray oldAttModels = _attModels;
		_att = _def;
		_attModels = _defModels;
		_def = oldAtt;
		_defModels = Alive(oldAttModels);
		_swapped = !_swapped;
		_countered = true;
		_hitSpin.Value = Math.Max(_att.data.assault, 2);
		state.touch();
		_refresh();
		return "counterattack";
	}
}
