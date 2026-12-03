using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Rows of dice that tumble for a moment and then show what was rolled: green = good for whoever rolls, red = bad.
/// play(results) shows one row (the "results" list of TYRules.roll_to_hit). play_groups(groups) shows several titled
/// rows one after the other: the to-hit dice, then the saves / armour saves, then the Firepower tests
/// (see Combat.roll_groups). Each die is {"roll", "hit", optional "second", optional "who" (tooltip)}.
/// </summary>
[GlobalClass]
public partial class DiceTray : VBoxContainer
{
	private const double RollTime = 0.7;                // seconds one row tumbles
	private const double RowDelay = 0.55;               // each row starts this much after the one before
	private static readonly Vector2 Die = new(34, 34);

	private sealed class DieView
	{
		public GDict Data;
		public Label Label;
		public PanelContainer Panel;
		public double Start;
		public bool Done;
	}

	private readonly List<DieView> _dice = new();
	private double _t;
	private int _lastTick = -1;

	public DiceTray()
	{
		AddThemeConstantOverride("separation", 4);
		SetProcess(false);
	}

	public void play(GArray results) =>
			play_groups(results.Count > 0 ? new GArray { new GDict { { "title", "" }, { "dice", results } } } : new GArray());

	public void play_groups(GArray groups)
	{
		_dice.Clear();
		UIUtil.clear_children(this);
		int rowIndex = 0;
		foreach (Variant gv in groups)
		{
			GDict g = gv.AsGodotDictionary();
			GArray dice = g.TryGetValue("dice", out Variant dv) ? dv.AsGodotArray() : new GArray();
			if (dice.Count == 0)
				continue;
			var row = new HFlowContainer();
			row.AddThemeConstantOverride("h_separation", 5);
			row.AddThemeConstantOverride("v_separation", 5);
			string title = g.TryGetValue("title", out Variant tv) ? tv.AsString() : "";
			if (title != "")
			{
				Label titleLabel = UIUtil.bold_label(title, 12, UIUtil.INK, HorizontalAlignment.Left);
				titleLabel.CustomMinimumSize = new Vector2(0, Die.Y);
				titleLabel.VerticalAlignment = VerticalAlignment.Center;
				row.AddChild(titleLabel);
			}
			foreach (Variant d in dice)
			{
				GDict dd = d.AsGodotDictionary();
				var p = new PanelContainer { CustomMinimumSize = Die, PivotOffset = Die * 0.5f };
				p.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(0.99f, 0.98f, 0.95f), new Color(0.25f, 0.2f, 0.15f), 2, 6, 2, 2));
				p.TooltipText = dd.TryGetValue("who", out Variant who) ? who.AsString() : "";
				Label l = UIUtil.bold_label("?", 17, UIUtil.INK, HorizontalAlignment.Center);
				l.VerticalAlignment = VerticalAlignment.Center;
				p.AddChild(l);
				row.AddChild(p);
				_dice.Add(new DieView { Data = dd, Label = l, Panel = p, Start = RowDelay * rowIndex, Done = false });
			}
			AddChild(row);
			rowIndex++;
		}
		_t = 0.0;
		_lastTick = -1;
		SetProcess(_dice.Count > 0);
	}

	public int die_count() => _dice.Count;

	/// <summary>Shows every final face at once (also what happens when the tumbling is over).</summary>
	public void finish()
	{
		SetProcess(false);
		foreach (DieView d in _dice)
			Settle(d);
	}

	private static void Settle(DieView d)
	{
		if (d.Done)
			return;
		d.Done = true;
		GDict r = d.Data;
		string text = r["roll"].AsInt32().ToString();
		int second = r.TryGetValue("second", out Variant s) ? s.AsInt32() : 0;
		if (second > 0)
			text += ">" + second;                              // a 7+ or 8+: a 6 followed by a second roll
		d.Label.Text = text;
		d.Label.AddThemeColorOverride("font_color", Colors.White);
		d.Panel.Rotation = 0.0f;
		d.Panel.AddThemeStyleboxOverride("panel", AppTheme.box(r["hit"].AsBool() ? UIUtil.GOOD : UIUtil.BAD, new Color(0.1f, 0.1f, 0.1f), 2, 6, 2, 2));
	}

	public override void _Process(double delta)
	{
		_t += delta;
		int tick = (int)(_t * 18.0);
		bool tumble = tick != _lastTick;
		_lastTick = tick;
		bool allDone = true;
		foreach (DieView d in _dice)
		{
			if (d.Done)
				continue;
			double since = _t - d.Start;
			if (since >= RollTime)
			{
				Settle(d);
				continue;
			}
			allDone = false;
			if (since >= 0.0 && tumble)                        // rows that have not started yet keep showing "?"
			{
				d.Label.Text = GD.RandRange(1, 6).ToString();
				d.Panel.Rotation = (float)GD.RandRange(-0.35, 0.35);
			}
		}
		if (allDone)
			SetProcess(false);
	}
}
