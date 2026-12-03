using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "Weapons per model": one row per kind of model on the card, one check box per weapon of the card. Tick the
/// weapons that kind of model can fire. Saved in model_weapons.json (see ModelWeapons) and used in every battle.
/// Layout: scenes/model_weapons_dialog.tscn (create with make()); the grid's weapon columns and model rows are added here.
/// </summary>
[GlobalClass]
public partial class ModelWeaponsDialog : AcceptDialog
{
	[Signal] public delegate void savedEventHandler();

	public UnitData unit;
	public GDict _checks = new();          // kind -> Array of CheckBox (one per weapon)
	public Label _note;

	/// <summary>A new one (scenes/model_weapons_dialog.tscn); then call setup().</summary>
	public static ModelWeaponsDialog make() =>
			GD.Load<PackedScene>("res://scenes/model_weapons_dialog.tscn").Instantiate<ModelWeaponsDialog>();

	public ModelWeaponsDialog setup(UnitData u)
	{
		unit = u;
		Title = Lang.Fill(Lang.T("Weapons per model - %s"), u.display_name);
		OkButtonText = "Save";
		AddCancelButton("Cancel");
		AddButton("Back to the automatic guess", false, "auto");
		CustomAction += _on_custom_action;
		GetNode<Label>("%Heading").Text = u.display_name;
		_note = GetNode<Label>("%Note");
		_note.Text = Lang.T("Tick the weapons each kind of model can fire. In battle a weapon is fired only by the models that have it. ")
				+ Lang.Fill(Lang.T("Saved in %s."), ModelWeapons.save_path());
		var grid = GetNode<GridContainer>("%Grid");                     // its "MODEL" heading is in the scene
		grid.Columns = 1 + u.weapons.Count;
		foreach (WeaponData w in u.weapons)
		{
			Label head = UIUtil.bold_label(w.weapon_name, 11, AppTheme.BROWN, HorizontalAlignment.Center);
			head.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			head.CustomMinimumSize = new Vector2(92, 0);
			grid.AddChild(head);
		}
		foreach (string kind in ModelWeapons.kinds(u))
		{
			Label name_lbl = UIUtil.bold_label(kind, 13, AppTheme.INK, HorizontalAlignment.Left);
			name_lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			name_lbl.CustomMinimumSize = new Vector2(220, 0);
			grid.AddChild(name_lbl);
			var row = new GArray();
			for (int i = 0; i < u.weapons.Count; i++)
			{
				var cb = new CheckBox();
				cb.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
				grid.AddChild(cb);
				row.Add(cb);
			}
			_checks[kind] = row;
		}
		GetNode<Control>("%NoWeapons").Visible = u.weapons.Count == 0;
		var scroll = GetNode<ScrollContainer>("%Scroll");
		scroll.CustomMinimumSize = new Vector2((float)System.Math.Min(260.0 + 104.0 * u.weapons.Count, 1100.0),
				(float)System.Math.Min(90.0 + 40.0 * _checks.Count, 420.0));
		Confirmed += _on_confirmed;
		_fill();
		AboutToPopup += () => Callable.From(() => UIUtil.fit_popup(this, scroll, grid, 420.0)).CallDeferred();
		return this;
	}

	public void _fill()
	{
		foreach (Variant kind in _checks.Keys)
		{
			GArray have = ModelWeapons.weapons_for(unit, kind.AsString());
			GArray row = _checks[kind].AsGodotArray();
			for (int i = 0; i < row.Count; i++)
				row[i].As<CheckBox>().ButtonPressed = have.Contains(i);
		}
	}

	/// <summary>The ticked weapon indexes of one kind of model.</summary>
	public GArray chosen(string kind)
	{
		var outA = new GArray();
		GArray row = _checks.TryGetValue(kind, out Variant r) ? r.AsGodotArray() : new GArray();
		for (int i = 0; i < row.Count; i++)
			if (row[i].As<CheckBox>().ButtonPressed)
				outA.Add(i);
		return outA;
	}

	private void _on_custom_action(StringName action)
	{
		if (action == "auto")
		{
			ModelWeapons.clear_override(unit);
			ModelWeapons.save();
			_fill();
			EmitSignal(SignalName.saved);
		}
	}

	private void _on_confirmed()
	{
		foreach (Variant kind in _checks.Keys)
			ModelWeapons.set_override(unit, kind.AsString(), chosen(kind.AsString()));
		Error err = ModelWeapons.save();
		if (err != Error.Ok)
			GD.PushWarning(Lang.Fill("Could not save %s (error %d)", ModelWeapons.save_path(), (int)err));
		EmitSignal(SignalName.saved);
	}
}
