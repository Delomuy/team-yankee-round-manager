using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "Review cards one by one..." in the print window (CardPrintDialog): shows every card that is going to be printed,
/// one at a time, as it will be printed (a CardFace scaled down), with Previous / Next. For each card the front
/// picture's size and its left / right and up / down place can be changed with sliders (saved per card at once in
/// PrintAssets.picture_layout, so later prints use them too), the back can be looked at, and the card can be left
/// out of the print ("Print this card" = its tick box in the print window).
/// Layout: scenes/card_review_dialog.tscn (make()); the CardFace is added to %Holder by code.
/// </summary>
[GlobalClass]
public partial class CardReviewDialog : AcceptDialog
{
	/// <summary>Preview scale: the 1100 x 800 card face at 60 % (the scene's %Holder is that big).</summary>
	private const double PREVIEW_SCALE = 0.6;

	public GArray _cards = new();                   // CardPrint card dictionaries
	public GArray _checks = new();                  // the print window's tick box of each card (same order)
	public int _index = 0;
	public CardFace _face;
	public Control _holder;
	public Label _title;
	public Button _prev;
	public Button _next;
	public CheckBox _print_tick;
	public CheckBox _show_back;
	public HSlider _size;
	public HSlider _x;
	public HSlider _y;
	public Label _size_val;
	public Label _x_val;
	public Label _y_val;
	public Label _no_picture;
	public bool _loading = false;                   // filling the sliders from a card: do not save
	public Timer _save_timer;

	/// <summary>Opens the review on `cards` with their tick boxes `checks` (CheckBox each). Closing calls `on_close`
	/// (an invalid Callable = nothing; GDScript default).</summary>
	public static CardReviewDialog open(Node host, GArray cards, GArray checks, Callable on_close)
	{
		CardReviewDialog d = make();
		d._cards = cards;
		d._checks = checks;
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d.Title = Lang.T("Review the cards");
		d.OkButtonText = Lang.T("Done");
		if (on_close.Target != null || on_close.Delegate != null)
			d.Connect(Node.SignalName.TreeExited, on_close);
		d.PopupCentered();
		d._show_card(0);
		UIUtil.settle_popup(d);
		return d;
	}

	/// <summary>The window (scenes/card_review_dialog.tscn), without cards.</summary>
	public static CardReviewDialog make() => GD.Load<PackedScene>("res://scenes/card_review_dialog.tscn").Instantiate<CardReviewDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_save_timer = GetNode<Timer>("%SaveTimer");
		_holder = GetNode<Control>("%Holder");
		_holder.CustomMinimumSize = CardFace.SIZE * (float)PREVIEW_SCALE;   // as computed here: 480.00003 high lays out 1 px taller
		_title = GetNode<Label>("%Title");
		_prev = GetNode<Button>("%Prev");
		_next = GetNode<Button>("%Next");
		_print_tick = GetNode<CheckBox>("%PrintTick");
		_show_back = GetNode<CheckBox>("%ShowBack");
		_no_picture = GetNode<Label>("%NoPicture");
		_size = GetNode<HSlider>("%Size");
		_x = GetNode<HSlider>("%X");
		_y = GetNode<HSlider>("%Y");
		_size_val = GetNode<Label>("%SizeValue");
		_x_val = GetNode<Label>("%XValue");
		_y_val = GetNode<Label>("%YValue");
		Confirmed += _close;
		Canceled += _close;
		_save_timer.Timeout += _save_layout;
		_prev.Pressed += () => _show_card(_index - 1);
		_next.Pressed += () => _show_card(_index + 1);
		_print_tick.Toggled += on =>
		{
			if (_index < _checks.Count)
				_checks[_index].As<CheckBox>().ButtonPressed = on;
			_update_title();
		};
		_show_back.Toggled += on => _show_card(_index);
		foreach (HSlider sl in new[] { _size, _x, _y })
			sl.ValueChanged += v => _apply_sliders(false);
		GetNode<Button>("%Reset").Pressed += () =>
		{
			_loading = true;
			_size.Value = 1.0;
			_x.Value = 0.0;
			_y.Value = 0.0;
			_loading = false;
			_apply_sliders(true);
		};
	}

	public void _show_card(int i)
	{
		if (_cards.Count == 0)
		{
			_title.Text = Lang.T("No cards to review.");
			return;
		}
		_save_now();
		_index = Mathf.Clamp(i, 0, _cards.Count - 1);
		var u = _cards[_index].AsGodotDictionary()["unit"].As<UnitData>();
		if (_face != null)
			_face.QueueFree();
		_face = new CardFace().setup(u, _show_back.ButtonPressed);
		_face.Scale = new Vector2((float)PREVIEW_SCALE, (float)PREVIEW_SCALE);
		_face.MouseFilter = Control.MouseFilterEnum.Ignore;
		_holder.AddChild(_face);
		_loading = true;
		GDict lay = PrintAssets.picture_layout(u.id.ToString());
		_size.Value = lay["scale"].AsDouble();
		_x.Value = lay["x"].AsDouble();
		_y.Value = lay["y"].AsDouble();
		_loading = false;
		_show_values();
		_print_tick.SetPressedNoSignal(_index >= _checks.Count || _checks[_index].As<CheckBox>().ButtonPressed);
		bool has_pic = _face.picture != null;
		_no_picture.Visible = !has_pic;
		foreach (HSlider s in new[] { _size, _x, _y })
			s.Editable = has_pic && !_show_back.ButtonPressed;
		_prev.Disabled = _index == 0;
		_next.Disabled = _index >= _cards.Count - 1;
		_update_title();
	}

	private void _update_title()
	{
		if (_cards.Count == 0)
			return;
		var u = _cards[_index].AsGodotDictionary()["unit"].As<UnitData>();
		string left_out = _print_tick.ButtonPressed ? "" : Lang.T("  (not printed)");
		_title.Text = Lang.Fill(Lang.T("Card %d of %d: %s  %s"), _index + 1, _cards.Count, u.id.ToString(), u.display_name) + left_out;
	}

	/// <summary>The sliders moved: redraw the card and save a moment later (`now` = save at once).</summary>
	private void _apply_sliders(bool now)
	{
		_show_values();
		if (_loading || _face == null)
			return;
		_face.picture_scale = _size.Value;
		_face.picture_offset = new Vector2((float)_x.Value, (float)_y.Value);
		_face.QueueRedraw();
		if (now)
		{
			_save_timer.Stop();
			_save_layout();
		}
		else
			_save_timer.Start();
	}

	private void _show_values()
	{
		_size_val.Text = Lang.Fill("%d %%", GdMath.Round(_size.Value * 100.0));
		_x_val.Text = Lang.Fill("%+d mm", GdMath.Round(_x.Value / 10.0));
		_y_val.Text = Lang.Fill("%+d mm", GdMath.Round(_y.Value / 10.0));
	}

	private void _save_now()
	{
		if (_save_timer != null && !_save_timer.IsStopped())
		{
			_save_timer.Stop();
			_save_layout();
		}
	}

	private void _save_layout()
	{
		if (_face == null || _face.unit == null)
			return;
		PrintAssets.set_picture_layout(_face.unit.id.ToString(), _face.picture_scale, _face.picture_offset.X, _face.picture_offset.Y);
	}

	public void _close()
	{
		_save_now();
		QueueFree();
	}
}
