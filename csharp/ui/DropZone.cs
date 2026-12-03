using Godot;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// A panel that accepts dragged cards. Cards carry a payload dictionary {"kind": "catalog" | "army", ...}
/// (CardTile.drag_payload); the zone only accepts the kind it was made for and emits `dropped`. While a matching card
/// is being dragged the zone is tinted so you can see where to drop it.
/// </summary>
[GlobalClass]
public partial class DropZone : PanelContainer
{
	[Signal] public delegate void droppedEventHandler(GDict payload);

	/// <summary>"catalog" = a card taken from the card selector, "army" = a card taken from an army list.</summary>
	public string accepts = "";
	private bool _lit;

	private bool Matches(Variant data) =>
			data.VariantType == Variant.Type.Dictionary
			&& (data.AsGodotDictionary().TryGetValue("kind", out Variant k) ? k.AsString() : "") == accepts;

	public override bool _CanDropData(Vector2 atPosition, Variant data) => Matches(data);

	public override void _DropData(Vector2 atPosition, Variant data) => EmitSignal(SignalName.dropped, data.AsGodotDictionary());

	public override void _Notification(int what)
	{
		if (what == NotificationDragBegin)
		{
			if (Matches(GetViewport().GuiGetDragData()))
			{
				_lit = true;
				Modulate = new Color(1.0f, 0.9f, 0.55f);
			}
		}
		else if (what == NotificationDragEnd && _lit)
		{
			_lit = false;
			Modulate = new Color(1, 1, 1);
		}
	}
}
