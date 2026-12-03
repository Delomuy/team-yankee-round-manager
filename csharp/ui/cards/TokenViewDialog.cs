using Godot;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// One token large, as it will be printed (TokenPrintDialog: click a token's picture). TokenRaster draws the design
/// built with the window's settings on a fine grid and simulates the 0.4 mm nozzle; *Mark what the nozzle changes*
/// shows in light blue the parts that print in another colour than drawn (too thin to print, or widened).
/// Layout: scenes/token_view_dialog.tscn (make(); the picture is SIDE pixels square).
/// </summary>
[GlobalClass]
public partial class TokenViewDialog : AcceptDialog
{
	private const double RASTER_MM = 0.05;            // 8 pixels across a 0.4 mm line; finer took seconds in GDScript
	public const double SIDE = 620.0;

	public TextureRect _pic;
	public CheckBox _mark;
	public Label _info;
	public GDict _result = new();
	private long _task = -1;

	public static TokenViewDialog open(Node host, string title_text, GDict design, GDict colours)
	{
		TokenViewDialog d = make();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d._build(title_text, design, colours);
		d.PopupCentered();
		UIUtil.settle_popup(d);
		return d;
	}

	/// <summary>The window (scenes/token_view_dialog.tscn); _build() starts drawing a token.</summary>
	public static TokenViewDialog make() => GD.Load<PackedScene>("res://scenes/token_view_dialog.tscn").Instantiate<TokenViewDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_pic = GetNode<TextureRect>("%Picture");
		_mark = GetNode<CheckBox>("%Mark");
		_info = GetNode<Label>("%Info");
		Confirmed += QueueFree;
		Canceled += QueueFree;
		_mark.Toggled += on => _show();
	}

	public void _build(string title_text, GDict design, GDict colours)
	{
		Title = title_text;
		OkButtonText = Lang.t("Close");
		GDict flat = TokenMesh.flat(design);
		Vector2[] outline = design["outline"].AsVector2Array();
		GDict cols = colours.Duplicate();
		_task = WorkerThreadPool.AddTask(Callable.From(() =>
		{
			GDict res = TokenRaster.render(flat, outline, RASTER_MM, cols);
			CallDeferred(MethodName._done, res);
		}));
	}

	public void _done(GDict res)
	{
		_result = res;
		Vector2 mm = res["size_mm"].AsVector2();
		double changed_mm2 = res["changed"].AsDouble() * RASTER_MM * RASTER_MM;
		_info.Text = Lang.Fill(Lang.t("About %.0f x %.0f mm. As printed with a 0.4 mm nozzle (Bambu Studio's default walls): parts narrower than 0.1 mm are left out and parts narrower than 0.34 mm print 0.34 mm wide. Changed: %.2f mm2."),
				mm.X, mm.Y, changed_mm2);
		_show();
	}

	private void _show()
	{
		if (_result.Count == 0)
			return;
		_pic.Texture = ImageTexture.CreateFromImage((_mark.ButtonPressed ? _result["marked"] : _result["printed"]).As<Image>());
	}

	public override void _ExitTree()
	{
		if (_task >= 0)
		{
			WorkerThreadPool.WaitForTaskCompletion(_task);
			_task = -1;
		}
	}
}
