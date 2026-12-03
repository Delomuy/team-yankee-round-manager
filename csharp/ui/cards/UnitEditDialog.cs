using Godot;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// The full unit card in a window where the unit is configured: click the size on the card, tick the upgrades
/// (check boxes with their points) and set how many copies. Used by the army editor to add a card to the army
/// (add mode) and to change a card already in the army (edit mode). There are no picture buttons here.
/// Layout: scenes/unit_edit_dialog.tscn (create with make()).
/// </summary>
[GlobalClass]
public partial class UnitEditDialog : AcceptDialog
{
	[Signal] public delegate void appliedEventHandler(int option_index, GDict upgrades, int count);

	public UnitData unit;
	public UnitSheet _sheet;
	public SpinBox _qty;
	public Label _price;
	public ScrollContainer _scroll;

	/// <summary>A new one (scenes/unit_edit_dialog.tscn); then call setup().</summary>
	public static UnitEditDialog make() =>
			GD.Load<PackedScene>("res://scenes/unit_edit_dialog.tscn").Instantiate<UnitEditDialog>();

	/// <summary>(GDScript defaults were option_index 0, upgrades {}, count 1, add_mode true.)</summary>
	public UnitEditDialog setup(UnitData u, int option_index, GDict upgrades, int count, bool add_mode)
	{
		unit = u;
		Title = add_mode ? Lang.Fill(Lang.T("Add %s"), u.display_name) : Lang.Fill(Lang.T("Change %s"), u.display_name);
		OkButtonText = add_mode ? "Add to army" : "Apply changes";
		AddCancelButton("Cancel");
		Vector2I ws = DisplayServer.WindowGetSize();
		Vector2 room = new Vector2(ws.X, ws.Y);
		var scroll = GetNode<ScrollContainer>("%Scroll");
		scroll.CustomMinimumSize = new Vector2((float)System.Math.Min(1060.0, room.X - 120.0), (float)System.Math.Min(600.0, room.Y - 200.0));
		_sheet = UnitSheet.make().setup(u, ArmyManager.Instance.use_dynamic_points, true, option_index);
		_sheet.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		_sheet.set_upgrades(upgrades ?? new GDict());
		_sheet.option_chosen += _on_sheet_changed;
		_sheet.upgrades_changed += _update_price;
		scroll.AddChild(_sheet);
		_qty = GetNode<SpinBox>("%Copies");
		_qty.Value = System.Math.Max(count, 1);
		_qty.ValueChanged += _on_qty_changed;
		_price = GetNode<Label>("%Price");
		Confirmed += _on_confirmed;
		_update_price();
		_scroll = scroll;
		AboutToPopup += () => Callable.From(() => UIUtil.fit_popup(this, _scroll, _sheet, room.Y - 220.0)).CallDeferred();
		return this;
	}

	/// <summary>Caps the number of copies (Settings > Limit unit quantities, or 1 in a formation slot). With a cap of 1 the
	/// copies row only shows the price.</summary>
	public void set_max_copies(int n)
	{
		n = System.Math.Max(n, 1);
		_qty.MaxValue = n;
		if (_qty.Value > n)
			_qty.Value = n;
		_qty.Editable = n > 1;
		_qty.TooltipText = n > 1 ? "" : "Only one copy can be taken here.";
		_update_price();
	}

	public int chosen_option() => _sheet.selected_option();

	public GDict chosen_upgrades() => _sheet.chosen_upgrades();

	/// <summary>Cost of one copy: size plus the ticked upgrades.</summary>
	public int price_each()
	{
		UnitOption o = unit.get_option(chosen_option());
		int total = o != null ? o.cost(ArmyManager.Instance.use_dynamic_points) : 0;
		GDict ups = chosen_upgrades();
		foreach (Variant idx in ups.Keys)
			total += unit.upgrade_cost(idx.AsInt32(), ups[idx].AsInt32(), o);
		return total;
	}

	public void _update_price()
	{
		int each = price_each();
		int n = (int)_qty.Value;
		UnitOption o = unit.get_option(chosen_option());
		int bas = o != null ? o.cost(ArmyManager.Instance.use_dynamic_points) : 0;
		string text = Lang.Fill(Lang.T("One copy: %d pts"), each);
		if (each != bas)
			text = Lang.Fill(Lang.T("One copy: %d + %d upgrades = %d pts"), bas, each - bas, each);
		if (n > 1)
			text += Lang.Fill(Lang.T("      %d copies: %d pts"), n, each * n);
		_price.Text = text;
	}

	private void _on_sheet_changed(int index) => _update_price();

	private void _on_qty_changed(double v) => _update_price();

	private void _on_confirmed() => EmitSignal(SignalName.applied, chosen_option(), chosen_upgrades(), (int)_qty.Value);
}
