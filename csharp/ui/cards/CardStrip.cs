using Godot;
using TYHelper;

/// <summary>
/// A card folded to one line: name and id on a greyed strip in the nation's colour. Used in the formation screens for
/// cards that cannot be taken now (the OR alternatives of a chosen card, cards of an exclusive slot that is blocked),
/// so the chosen cards stand out and the columns stay short. Click = the same as clicking the full card;
/// double-click = read the full card. Layout: scenes/card_strip.tscn (create with make()).
/// </summary>
[GlobalClass]
public partial class CardStrip : PanelContainer
{
	[Signal] public delegate void clickedEventHandler(UnitData unit);
	[Signal] public delegate void activatedEventHandler(UnitData unit);

	public UnitData unit;

	/// <summary>A new one (scenes/card_strip.tscn); then call setup().</summary>
	public static CardStrip make() => GD.Load<PackedScene>("res://scenes/card_strip.tscn").Instantiate<CardStrip>();

	public CardStrip setup(UnitData u, double width, string reason)
	{
		unit = u;
		Color col = CardTile.nation_color_for(u.nation);
		AddThemeStyleboxOverride("panel", AppTheme.box(new Color(0.90f, 0.89f, 0.86f), col.Lerp(new Color(0.6f, 0.6f, 0.6f), 0.5f), 2, 6, 8, 3));
		CustomMinimumSize = new Vector2((float)width, 0);
		var nameLbl = GetNode<Label>("%Name");
		nameLbl.Text = u.display_name;
		nameLbl.CustomMinimumSize = new Vector2((float)(width - 20.0), 0);
		GetNode<Label>("%Id").Text = $"{u.id}  -  {(reason != "" ? "not available" : "not chosen")}";
		TooltipText = (reason != "" ? Lang.Fill(Lang.T("NOT AVAILABLE: %s\n\n"), reason) : "")
				+ $"{u.display_name} ({u.id})\nDouble-click to read the card.";
		return this;
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton mb || !mb.Pressed || mb.ButtonIndex != MouseButton.Left)
			return;
		if (mb.DoubleClick)
			EmitSignal(SignalName.activated, unit);
		else
			EmitSignal(SignalName.clicked, unit);
	}
}
