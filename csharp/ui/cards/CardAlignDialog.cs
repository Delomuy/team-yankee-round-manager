using System;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "Check front / back alignment..." (print window, double-sided): the first page of fronts and its page of backs as
/// seen through the sheet from the front, laid over each other at 50 % opacity, with a zoomed view of a card corner.
/// Two sliders move every back left / right and up / down (mm, as seen from the front) to make up for a printer that
/// prints the back side a little off; the shift is saved (AppSettings.print_back_offset) and used by every
/// double-sided print (CardPrint.layout via back_shift).
/// Layout: scenes/card_align_dialog.tscn (make()); its sizes and slider range follow the constants below.
/// </summary>
[GlobalClass]
public partial class CardAlignDialog : AcceptDialog
{
	private const double SLIDER_MM = 5.0;                   // the sliders go from -5 to +5 mm
	private const double VIEW_SCALE = 0.26;                 // the whole page: 297 mm x 10 px x 0.26 = 772 px wide
	private static readonly Vector2 ZOOM_MM = new(40, 30);  // the zoomed corner, shown at 10 px per mm

	public GArray _cards = new();
	public bool _flip_long = false;
	public GDict _faces = new();
	public GDict _front_page = new();
	public Image _front_img;
	public ImageTexture _front_tex;
	public ImageTexture _back_tex;
	public TextureRect _page_front;
	public TextureRect _page_back;
	public TextureRect _zoom_front;
	public TextureRect _zoom_back;
	public Vector2 _zoom_at = Vector2.Zero;     // top-left of the zoomed area, mm
	public HSlider _x;
	public HSlider _y;
	public Label _x_val;
	public Label _y_val;
	public Label _status;
	public Timer _save_timer;
	public bool _ready_to_show = false;

	/// <summary>Opens the check on the first page (up to 4) of `cards`; `flip_long_edge` = the print window's choice.</summary>
	public static CardAlignDialog open(Node host, GArray cards, bool flip_long_edge)
	{
		CardAlignDialog d = make();
		d._cards = cards.Slice(0, 4);
		d._flip_long = flip_long_edge;
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d._build();
		d.PopupCentered();
		UIUtil.settle_popup(d);
		d._draw_cards();
		return d;
	}

	/// <summary>The window (scenes/card_align_dialog.tscn); _build() puts the saved shift on the sliders.</summary>
	public static CardAlignDialog make() => GD.Load<PackedScene>("res://scenes/card_align_dialog.tscn").Instantiate<CardAlignDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_save_timer = GetNode<Timer>("%SaveTimer");
		_status = GetNode<Label>("%Status");
		_page_front = GetNode<TextureRect>("%PageFront");
		_page_back = GetNode<TextureRect>("%PageBack");
		_zoom_front = GetNode<TextureRect>("%ZoomFront");
		_zoom_back = GetNode<TextureRect>("%ZoomBack");
		_x = GetNode<HSlider>("%X");
		_y = GetNode<HSlider>("%Y");
		_x_val = GetNode<Label>("%XValue");
		_y_val = GetNode<Label>("%YValue");
		Confirmed += _close;
		Canceled += _close;
		_save_timer.Timeout += _store;
		_x.ValueChanged += v => _on_slider();
		_y.ValueChanged += v => _on_slider();
		GetNode<Button>("%NoShift").Pressed += () =>
		{
			_x.Value = 0.0;
			_y.Value = 0.0;
		};
	}

	public void _build()
	{
		Title = Lang.T("Check front / back alignment");
		OkButtonText = Lang.T("Done");
		Vector2 seen = AppSettings.print_back_offset();
		_x.SetValueNoSignal(seen.X);
		_y.SetValueNoSignal(seen.Y);
		_show_values();
	}

	/// <summary>Draws the cards of the first page (takes a moment), then shows the overlay.</summary>
	public async void _draw_cards()
	{
		_status.Text = Lang.T("Drawing the cards ...");
		GDict drawn = await CardPrint.render_faces_async(this, _cards, new Callable());
		if (!IsInstanceValid(this) || !IsInsideTree())
			return;
		if (drawn["error"].AsString() != "")
		{
			_status.Text = drawn["error"].AsString();
			UIUtil.set_color(_status, UIUtil.BAD);
			return;
		}
		_faces = drawn["faces"].AsGodotDictionary();
		_front_page = CardPrint.layout(_cards.Count, true, _flip_long, Vector2.Zero)[0].AsGodotDictionary();
		_front_img = CardPrint.page_image(_front_page, _faces);
		_front_tex = ImageTexture.CreateFromImage(_front_img);
		Rect2 first = _front_page["faces"].AsGodotArray()[0].AsGodotDictionary()["rect"].AsRect2();
		_zoom_at = first.Position - new Vector2(6, 6);           // the top-left corner of the first card
		_page_front.Texture = _front_tex;
		_status.Text = "";
		_ready_to_show = true;
		_update_back();
	}

	/// <summary>Makes the back page with the current shift, turns it as seen from the front and lays it over the front.</summary>
	public void _update_back()
	{
		if (!_ready_to_show)
			return;
		Vector2 shift = CardPrint.back_shift(new Vector2((float)_x.Value, (float)_y.Value), _flip_long);
		GDict back_page = CardPrint.layout(_cards.Count, true, _flip_long, shift)[1].AsGodotDictionary();
		Image seen = CardPrint.seen_from_front(CardPrint.page_image(back_page, _faces), _flip_long);
		if (_back_tex == null)
			_back_tex = ImageTexture.CreateFromImage(seen);
		else
			_back_tex.Update(seen);
		_page_back.Texture = _back_tex;
		var region = new Rect2(_zoom_at * 10.0f, ZOOM_MM * 10.0f);
		_zoom_front.Texture = _atlas(_front_tex, region);
		_zoom_back.Texture = _atlas(_back_tex, region);
	}

	private static AtlasTexture _atlas(Texture2D tex, Rect2 region)
	{
		var a = new AtlasTexture();
		a.Atlas = tex;
		a.Region = region;
		return a;
	}

	private void _on_slider()
	{
		_show_values();
		_update_back();
		_save_timer.Start();
	}

	private void _show_values()
	{
		_x_val.Text = _mm_text(_x.Value, Lang.T("right"), Lang.T("left"));
		_y_val.Text = _mm_text(_y.Value, Lang.T("down"), Lang.T("up"));
	}

	public static string _mm_text(double v, string plus, string minus)
	{
		if (Math.Abs(v) < 0.00001)                     // GDScript is_zero_approx
			return Lang.T("no shift");
		return Lang.Fill(Lang.T("%.1f mm %s"), Math.Abs(v), v > 0.0 ? plus : minus);
	}

	/// <summary>GDScript snappedf.</summary>
	private static double Snapped(double v, double step) => Math.Floor(v / step + 0.5) * step;

	private void _store() =>
			AppSettings.set_print_back_offset(new Vector2((float)Snapped(_x.Value, 0.1), (float)Snapped(_y.Value, 0.1)), true);

	private void _close()
	{
		if (!_save_timer.IsStopped())
			_save_timer.Stop();
		_store();
		QueueFree();
	}
}
