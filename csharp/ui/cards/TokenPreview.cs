using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// One 3D-printable token (TokenDesigns) as it will be printed, used by TokenPrintDialog: drawn from the same
/// triangles as the files (TokenMesh.flat of the design built with the window's settings) at a fixed `px_per_mm`,
/// so tokens keep their real sizes against each other, in the filament colours chosen in the window. The exact
/// drawing shows at once; a WorkerThreadPool task then replaces it with TokenRaster's simulation of the nozzle
/// (parts too thin to print removed or widened). A click emits `clicked` (the window opens TokenViewDialog).
/// </summary>
[GlobalClass]
public partial class TokenPreview : Control
{
	[Signal] public delegate void clickedEventHandler();

	private static readonly Color BASE_COLOUR = TokenEmblem.BACKGROUND_COLOUR;   // red background, white text (the window can change both)
	private static readonly Color MARK_COLOUR = TokenEmblem.TEXT_COLOUR;
	private static readonly Color EDGE_COLOUR = new(0.45f, 0.42f, 0.38f);
	private const double RASTER_MM = 0.08;             // mm per pixel of the simulated picture on the card

	public double px_per_mm = 4.0;
	public GDict design = new();        // what is shown (TokenDesigns.design result)
	public GDict colours = new();       // filament -> Color
	private readonly List<(Vector2[] Tris, Color Colour)> _layers = new();   // exact drawing until the simulation is ready
	private Vector2[] _outline = System.Array.Empty<Vector2>();
	private Texture2D _tex;
	private Vector2 _tex_origin = Vector2.Zero;
	private Vector2 _tex_size = Vector2.Zero;
	private int _generation = 0;
	private readonly List<long> _tasks = new();   // WorkerThreadPool tasks, waited for once done (Godot wants every task waited)

	/// <summary>(GDScript _init had side = 150.)</summary>
	public TokenPreview()
	{
		CustomMinimumSize = new Vector2(150.0f, 150.0f);
		MouseFilter = MouseFilterEnum.Stop;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		TooltipText = Lang.t("Click to see it large");
	}

	/// <summary>Default filament colours: 1 = background, 2 = text, 3 / 4 from the design's emblem.
	/// (GDScript default was d {}.)</summary>
	public static GDict default_colours(GDict d)
	{
		var res = new GDict { { 1, BASE_COLOUR }, { 2, MARK_COLOUR }, { 3, new Color(0.1f, 0.1f, 0.1f) }, { 4, new Color(0.95f, 0.75f, 0.1f) } };
		res.Merge(d.TryGetValue("filament_colours", out Variant fc) ? fc.AsGodotDictionary() : new GDict(), true);
		return res;
	}

	/// <summary>Shows the token `id` built at `scale` with `extra` (the Leader's emblem), like TokenDesigns.design.
	/// (GDScript defaults were extra {}, scale 1.0, fil_colours {}.)</summary>
	public void show_token(string id, GDict extra, double scale, GDict fil_colours)
	{
		GDict d = TokenDesigns.design(id, scale, extra);
		show_design(d, fil_colours.Count > 0 ? fil_colours : default_colours(d));
	}

	private Color ColourOf(int filament, Color fallback) =>
			colours.TryGetValue(filament, out Variant c) ? c.AsColor() : fallback;

	/// <summary>Shows a design in the given filament colours: the exact drawing now, the printed look when the thread is done.</summary>
	public void show_design(GDict d, GDict fil_colours)
	{
		design = d;
		colours = fil_colours;
		GDict flat = TokenMesh.flat(d);
		_layers.Clear();
		_layers.Add((flat["base"].AsVector2Array(), ColourOf(1, BASE_COLOUR)));
		GDict layers = flat["layers"].AsGodotDictionary();
		foreach (Variant f in layers.Keys)
			_layers.Add((layers[f].AsVector2Array(), ColourOf(f.AsInt32(), MARK_COLOUR)));
		_outline = d["outline"].AsVector2Array();
		_tex = null;
		_generation += 1;
		int gen = _generation;
		Vector2[] outline = _outline;
		GDict cols = colours.Duplicate();
		_tasks.Add(WorkerThreadPool.AddTask(Callable.From(() =>
		{
			GDict res = TokenRaster.render(flat, outline, RASTER_MM, cols);
			CallDeferred(MethodName._raster_done, gen, res);
		})));
		QueueRedraw();
	}

	public void _raster_done(int gen, GDict res)
	{
		_reap(false);
		if (gen != _generation)
			return;
		_tex = ImageTexture.CreateFromImage(res["printed"].As<Image>());
		_tex_origin = res["origin"].AsVector2();
		_tex_size = res["size_mm"].AsVector2();
		QueueRedraw();
	}

	/// <summary>The token's width x height in mm.</summary>
	public Vector2 size_mm()
	{
		if (_outline.Length == 0)
			return Vector2.Zero;
		var lo = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
		var hi = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
		foreach (Vector2 p in _outline)
		{
			lo = new Vector2(Mathf.Min(lo.X, p.X), Mathf.Min(lo.Y, p.Y));
			hi = new Vector2(Mathf.Max(hi.X, p.X), Mathf.Max(hi.Y, p.Y));
		}
		return hi - lo;
	}

	/// <summary>True once the simulated picture is shown (smoke test).</summary>
	public bool is_ready() => _tex != null;

	public override void _ExitTree() => _reap(true);

	/// <summary>Waits for the finished tasks (all of them with `all`).</summary>
	private void _reap(bool all)
	{
		foreach (long t in _tasks.ToArray())
		{
			if (all || WorkerThreadPool.IsTaskCompleted(t))
			{
				WorkerThreadPool.WaitForTaskCompletion(t);
				_tasks.Remove(t);
			}
		}
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
		{
			EmitSignal(SignalName.clicked);
			AcceptEvent();
		}
	}

	public override void _Draw()
	{
		if (_outline.Length == 0)
			return;
		Vector2 mid = Size * 0.5f;
		float k = (float)px_per_mm;
		if (_tex != null)
			DrawTextureRect(_tex, new Rect2(mid + _tex_origin * k, _tex_size * k), false);
		else
		{
			Rid ci = GetCanvasItem();
			foreach (var (tris, colour) in _layers)
			{
				if (tris.Length == 0)
					continue;
				var pts = new Vector2[tris.Length];
				var idx = new int[tris.Length];
				var cols = new Color[tris.Length];
				for (int i = 0; i < tris.Length; i++)
				{
					pts[i] = mid + tris[i] * k;
					idx[i] = i;
					cols[i] = colour;
				}
				RenderingServer.CanvasItemAddTriangleArray(ci, idx, pts, cols);
			}
		}
		var ring = new Vector2[_outline.Length + 1];
		for (int i = 0; i < _outline.Length; i++)
			ring[i] = mid + _outline[i] * k;
		ring[_outline.Length] = ring[0];
		DrawPolyline(ring, EDGE_COLOUR, 1.2f, true);
	}
}
