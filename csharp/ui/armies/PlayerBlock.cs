using Godot;
using GArray = Godot.Collections.Array;

/// <summary>
/// One player's summary on the Armies overview: name, main army, number of units, points, models and the split
/// between Armoured / Ground / Air. Click the block to open that player's army list. Layout: scenes/player_block.tscn.
/// </summary>
[GlobalClass]
public partial class PlayerBlock : PanelContainer
{
	[Signal] public delegate void openedEventHandler(int index);

	private static readonly string[] CATEGORY_NAMES = { "Armoured", "Ground", "Air" };
	private static readonly string[] NODES = { "Armoured", "Ground", "Air" };   // node names in the scene

	public int index;
	public Army _army;

	/// <summary>A new block (scenes/player_block.tscn) showing roster player `player_index`.</summary>
	public static PlayerBlock make(int player_index, Army army) =>
			GD.Load<PackedScene>("res://scenes/player_block.tscn").Instantiate<PlayerBlock>().setup(player_index, army);

	public PlayerBlock setup(int player_index, Army army)
	{
		index = player_index;
		_army = army;
		Color color = _army.nation != "" ? UnitSheet.color_for(_army.nation) : new Color(0.4f, 0.4f, 0.4f);
		GetNode<PanelContainer>("%TitleBar").AddThemeStyleboxOverride("panel", AppTheme.box(color, AppTheme.CLEAR, 0, 10, 8, 6));
		GetNode<Label>("%Caption").Text = Lang.Fill(Lang.T("PLAYER %d"), index + 1);
		GetNode<Label>("%Title").Text = Lang.T(_army.army_name).ToUpperInvariant();
		Texture2D icon = _army.nation != "" ? PrintAssets.emblem_icon(_army.nation, 104) : null;
		foreach (TextureRect side in new[] { GetNode<TextureRect>("%LeftEmblem"), GetNode<TextureRect>("%RightEmblem") })
		{
			side.Texture = icon;
			side.Visible = icon != null;
		}
		GetNode<Control>("%Body").Set("FrameColor", color);
		_fill();
		_pass_mouse(this);
		return this;
	}

	private void _fill()
	{
		int total = _army.total_points();
		_set_value("MainArmy", _army.nation != "" ? RulesDB.nation_label(_army.nation) : Lang.T("not chosen"), UIUtil.INK);
		if (_army.use_formations)
		{
			int support = _army.support_entries().Count;
			_set_value("Units", Lang.Fill(Lang.T("%d  (formation %d, support %d)"), _army.entries.Count, _army.entries.Count - support, support), UIUtil.INK);
		}
		else
			_set_value("Units", Lang.Fill(Lang.T("%d  (%d different)"), _army.entries.Count, _army.groups().Count), UIUtil.INK);
		string pts = total.ToString();
		Color pts_color = UIUtil.INK;
		if (_army.points_limit > 0)
		{
			pts += " / " + _army.points_limit;
			pts_color = total <= _army.points_limit ? UIUtil.GOOD : UIUtil.BAD;
		}
		_set_value("Points", pts, pts_color);
		int left = _army.points_limit - total;
		Control body = GetNode<Control>("%Body");
		body.GetNode<Control>("Rows/PointsLeft").Visible = _army.points_limit > 0;
		_set_value("PointsLeft", left >= 0 ? Lang.Fill(Lang.T("%d left"), left) : Lang.Fill(Lang.T("%d over the limit"), -left), pts_color);
		_set_value("Models", _army.total_models().ToString());
		// the bar split by the number of units of each type, and its legend
		GArray counts = _army.category_counts();
		GArray points = _army.category_points();
		bool any = false;
		for (int i = 0; i < 3; i++)
		{
			var seg = body.GetNode<ColorRect>("Rows/Bar/" + NODES[i]);
			seg.Visible = counts[i].AsInt32() > 0;
			seg.SizeFlagsStretchRatio = (float)Mathf.Max(counts[i].AsDouble(), 0.001);
			any = any || seg.Visible;
			Node col = body.GetNode("Rows/Legend/" + NODES[i]);
			col.GetNode<Label>("Name").Text = Lang.T(CATEGORY_NAMES[i]).ToUpperInvariant();
			col.GetNode<Label>("Count").Text = Lang.Fill(Lang.T("%d unit(s)"), counts[i].AsInt32());
			col.GetNode<Label>("Points").Text = Lang.Fill(Lang.T("%d pts"), points[i].AsInt32());
		}
		body.GetNode<Control>("Rows/Bar/Empty").Visible = !any;
	}

	private void _set_value(string row, string value) => _set_value(row, value, UIUtil.INK);

	private void _set_value(string row, string value, Color value_color)
	{
		var l = GetNode<Control>("%Body").GetNode<Label>("Rows/" + row + "/Value");
		l.Text = value;
		l.AddThemeColorOverride("font_color", value_color);
	}

	public override void _GuiInput(InputEvent ev)
	{
		if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
			EmitSignal(SignalName.opened, index);
	}

	/// <summary>Everything inside the block lets the click through to the block itself.</summary>
	private static void _pass_mouse(Node node)
	{
		foreach (Node c in node.GetChildren())
		{
			if (c is Control ctl)
				ctl.MouseFilter = MouseFilterEnum.Pass;
			_pass_mouse(c);
		}
	}
}
