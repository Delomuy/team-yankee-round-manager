using System.Collections.Generic;
using Godot;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// One model as a small, nearly square tile: its icon (ModelIcons, or a drawn symbol), its code ("IA3") and its name
/// ("M16 rifle team"), plus its state. Used in the model grids of the Battle tab. It can be clicked (shooting) and,
/// when `drag_payload` is set, dragged (round 0: into or onto a carrier).
/// </summary>
[GlobalClass]
public partial class ModelTile : PanelContainer
{
	[Signal] public delegate void clickedEventHandler(TeamState model);
	[Signal] public delegate void shots_changedEventHandler(TeamState model, int delta);   // the + / - buttons of a chosen target

	public static readonly Vector2 SIZE = new(104, 100);
	public enum Mark { NONE, SHOOTER, TARGET }
	private static readonly Color[] MARK_COLORS = { new(0, 0, 0, 0), new(0.86f, 0.62f, 0.04f), new(0.78f, 0.12f, 0.10f) };

	public TeamState model;
	public UnitInstance unit;
	public GDict drag_payload = new();
	private Color _color = new(0.3f, 0.3f, 0.3f);
	private string _letter = "I";
	private Mark _mark = Mark.NONE;
	// the release that ends a double-click is not a click (static: the panel rebuilds its tiles after every click, so
	// the release reaches a new tile)
	private static bool _skipRelease;
	private HBoxContainer _shotsRow;
	private Label _shotsLbl;

	/// <summary>`color` = the player's colour (the unit's type letter picks the icon).</summary>
	public ModelTile setup(UnitInstance u, TeamState m, Color color)
	{
		unit = u;
		model = m;
		_color = color;
		string letters = u.code.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
		_letter = letters != "" ? letters.Substring(0, 1) : "I";
		CustomMinimumSize = SIZE;
		MouseFilter = MouseFilterEnum.Pass;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		VBoxContainer v = UIUtil.vbox(1);
		v.MouseFilter = MouseFilterEnum.Ignore;
		v.Alignment = BoxContainer.AlignmentMode.Begin;

		// + / - and the number of shots at this model: only shown once it is chosen as a target (set_shots)
		_shotsRow = UIUtil.hbox(3);
		_shotsRow.Alignment = BoxContainer.AlignmentMode.Center;
		_shotsRow.Visible = false;
		Button minus = SmallButton("-", -1);
		_shotsLbl = UIUtil.bold_label("x1", 13, UIUtil.BAD, HorizontalAlignment.Center);
		_shotsLbl.CustomMinimumSize = new Vector2(30, 0);
		_shotsLbl.MouseFilter = MouseFilterEnum.Ignore;
		Button plus = SmallButton("+", 1);
		_shotsRow.AddChild(minus);
		_shotsRow.AddChild(_shotsLbl);
		_shotsRow.AddChild(plus);
		v.AddChild(_shotsRow);

		var iconHolder = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		Texture2D tex = ModelIcons.get_icon(u.data.id.ToString(), _letter);
		if (tex != null)
		{
			var pic = new TextureRect
			{
				Texture = tex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = new Vector2(44, 34),
				MouseFilter = MouseFilterEnum.Ignore,
			};
			iconHolder.AddChild(pic);
		}
		else
		{
			ModelSymbol sym = ModelSymbol.make(_letter, color.Darkened(0.2f));
			sym.CustomMinimumSize = new Vector2(44, 34);
			iconHolder.AddChild(sym);
		}
		v.AddChild(iconHolder);

		Label codeLbl = UIUtil.bold_label(m.code, 14, UIUtil.INK, HorizontalAlignment.Center);
		codeLbl.MouseFilter = MouseFilterEnum.Ignore;
		v.AddChild(codeLbl);
		Label nameLbl = UIUtil.label(m.shown_kind(), UIUtil.INK);
		nameLbl.AddThemeFontSizeOverride("font_size", 10);
		nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
		nameLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		nameLbl.MaxLinesVisible = 2;
		nameLbl.ClipText = true;
		nameLbl.CustomMinimumSize = new Vector2(SIZE.X - 12, 0);
		nameLbl.MouseFilter = MouseFilterEnum.Ignore;
		v.AddChild(nameLbl);
		string stateText = "";
		Color stateColor = UIUtil.INK;
		if (!m.is_alive())
		{
			stateText = "DESTROYED";
			stateColor = UIUtil.BAD;
		}
		else if (m.status == StepPanel.BAILED_OUT)
		{
			stateText = "BAILED OUT";
			stateColor = UIUtil.WARN;
		}
		else if (m.mounted())
		{
			stateText = (m.on_top ? "on " : "in ") + m.carrier.code;
			stateColor = new Color(0.10f, 0.37f, 0.66f);
		}
		else if (m.in_building)
		{
			stateText = "in building";
			stateColor = new Color(0.10f, 0.37f, 0.66f);
		}
		if (stateText != "")
		{
			Label st = UIUtil.bold_label(stateText, 9, stateColor, HorizontalAlignment.Center);
			st.MouseFilter = MouseFilterEnum.Ignore;
			v.AddChild(st);
		}
		AddChild(v);

		var names = new List<string>();
		foreach (Variant wi in m.weapons)
			if (wi.AsInt32() < u.data.weapons.Count)
				names.Add(u.data.weapons[wi.AsInt32()].weapon_name);
		var lines = new List<string> { $"{m.code}  {m.shown_kind()}", u.label };
		lines.Add(Lang.Fill(Lang.T("To hit this model: %s  (Is Hit On)"), DiceRolls.NeededText(u.data.is_hit_on)));
		if (u.uses_armour())
			lines.Add(Lang.Fill(Lang.T("Armour: front %d / side %d / top %d"), u.armour("front", m), u.armour("side", m), u.armour("top", m)));
		else
			lines.Add(Lang.Fill(Lang.T("Save: %s"), DiceRolls.NeededText(u.save_value())));
		if (m.status != StepPanel.OK)
			lines.Add(m.status_text().ToUpperInvariant());
		if (m.place_text() != "")
			lines.Add(Lang.Fill(Lang.T("It is %s"), m.place_text()));
		lines.Add(Lang.Fill(Lang.T("Fires: %s"), names.Count > 0 ? string.Join(", ", names) : "nothing"));
		TooltipText = string.Join("\n", lines);
		if (!m.is_alive())
			Modulate = new Color(1, 1, 1, 0.45f);
		Restyle();
		return this;
	}

	private Button SmallButton(string text, int delta)
	{
		var b = new Button { Text = text, CustomMinimumSize = new Vector2(24, 22), FocusMode = FocusModeEnum.None };
		b.AddThemeFontSizeOverride("font_size", 13);
		b.Pressed += () => EmitSignal(SignalName.shots_changed, model, delta);
		return b;
	}

	/// <summary>Shows "- xN +" on the tile (n = shots aimed at this model); 0 hides it.</summary>
	public void set_shots(int n)
	{
		_shotsRow.Visible = n > 0;
		_shotsLbl.Text = "x" + n;
	}

	/// <summary>Gold frame = chosen to shoot, red frame = chosen as target.</summary>
	public void set_mark(Mark mark)
	{
		_mark = mark;
		Restyle();
	}

	private void Restyle()
	{
		bool marked = _mark != Mark.NONE;
		var fill = new Color(0.96f, 0.94f, 0.88f);
		if (_mark == Mark.SHOOTER)
			fill = new Color(1.0f, 0.93f, 0.68f);
		else if (_mark == Mark.TARGET)
			fill = new Color(1.0f, 0.84f, 0.80f);
		AddThemeStyleboxOverride("panel", AppTheme.box(fill, marked ? MARK_COLORS[(int)_mark] : _color, marked ? 4 : 2, 8, 4, 3));
	}

	/// <summary>A click (on release) emits `clicked`. A double-click shows the unit's card (user request 2026-11-21) and
	/// emits `clicked` once more, so the first click of the pair is undone (choosing a shooter / target is a toggle); the
	/// release that ends the double-click is ignored.</summary>
	public override void _GuiInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton mb || mb.ButtonIndex != MouseButton.Left)
			return;
		if (mb.Pressed && mb.DoubleClick)
		{
			_skipRelease = true;
			AcceptEvent();
			show_card();
			EmitSignal(SignalName.clicked, model);
		}
		else if (mb.Pressed)
		{
			_skipRelease = false;                // the window may have taken that release: a new press starts afresh
		}
		else
		{
			if (_skipRelease)
			{
				_skipRelease = false;
				return;
			}
			EmitSignal(SignalName.clicked, model);
		}
	}

	/// <summary>The card of this model's unit in a window (on the tile's window: the tile itself may be rebuilt at once).</summary>
	public void show_card()
	{
		if (unit != null && IsInsideTree())
			StepPanel.CardPopup(unit.data, GetWindow());
	}

	/// <summary>The whole tile follows the mouse.</summary>
	public override Variant _GetDragData(Vector2 atPosition)
	{
		if (drag_payload.Count == 0)
			return default;
		ModelTile copy = new ModelTile().setup(unit, model, _color);
		copy.MouseFilter = MouseFilterEnum.Ignore;
		copy.Modulate = new Color(1, 1, 1, 0.85f);
		copy.Position = -SIZE * 0.5f;
		var preview = new Control();
		preview.AddChild(copy);
		SetDragPreview(preview);
		return drag_payload;
	}
}
