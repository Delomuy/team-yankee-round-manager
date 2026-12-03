using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// A rounded parchment box with a coloured frame around its child: the look of the boxes on the card sheet
/// (UIUtil.paper_frame), as a node that can be placed in a scene. Content keeps Margin + Border from the edges.
/// </summary>
[Tool]
[GlobalClass]
public partial class PaperPanel : PanelContainer
{
	private const string ParchmentPath = "res://assets/parchment.jpg";
	private static readonly Color Fallback = new(0.95f, 0.93f, 0.88f);

	private int _radius = 8, _border = 2, _marginH = 12, _marginV = 10;
	private Color _frame = new(0.39f, 0.32f, 0.24f);
	private Color _tint = Colors.White;
	private int _outline = -1;

	[Export] public int Radius { get => _radius; set { _radius = value; Restyle(); } }
	[Export] public int Border { get => _border; set { _border = value; Restyle(); } }
	[Export] public int MarginH { get => _marginH; set { _marginH = value; Restyle(); } }
	[Export] public int MarginV { get => _marginV; set { _marginV = value; Restyle(); } }
	[Export] public Color FrameColor { get => _frame; set { _frame = value; QueueRedraw(); } }
	/// <summary>Width of the drawn frame line when it differs from Border (-1 = Border). The content does not move:
	/// a chosen row's thicker gold frame (UnitSheet) is drawn over the same margins.</summary>
	[Export] public int Outline { get => _outline; set { _outline = value; QueueRedraw(); } }
	/// <summary>Darkens the parchment (white = as it is).</summary>
	[Export] public Color Tint { get => _tint; set { _tint = value; QueueRedraw(); } }

	public override void _Notification(int what)
	{
		if (what == NotificationSceneInstantiated || what == NotificationEnterTree)
			Restyle();
		else if (what == NotificationResized)
			QueueRedraw();
	}

	/// <summary>The container's own style only keeps the margins; the box is drawn below the child.</summary>
	private void Restyle()
	{
		var margins = new StyleBoxEmpty
		{
			ContentMarginLeft = _marginH + _border, ContentMarginRight = _marginH + _border,
			ContentMarginTop = _marginV + _border, ContentMarginBottom = _marginV + _border,
		};
		AddThemeStyleboxOverride("panel", margins);
		QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 size = Size;
		if (size.X <= 0f || size.Y <= 0f)
			return;
		float r = Math.Min(_radius, Math.Min(size.X, size.Y) / 2f);
		var points = new List<Vector2>();
		void Corner(float cx, float cy, float from)
		{
			for (int i = 0; i <= 6; i++)
				points.Add(new Vector2(cx, cy) + Vector2.FromAngle(from + i * Mathf.Pi / 12f) * r);
		}
		Corner(r, r, Mathf.Pi);
		Corner(size.X - r, r, -Mathf.Pi / 2f);
		Corner(size.X - r, size.Y - r, 0f);
		Corner(r, size.Y - r, Mathf.Pi / 2f);
		Vector2[] outline = points.Distinct().ToArray();
		var parchment = ResourceLoader.Exists(ParchmentPath) ? GD.Load<Texture2D>(ParchmentPath) : null;
		if (parchment != null)
			DrawColoredPolygon(outline, _tint, outline.Select(p => p / size).ToArray(), parchment);
		else
			DrawColoredPolygon(outline, Fallback * _tint);
		int width = _outline >= 0 ? _outline : _border;
		if (width <= 0)
			return;
		var line = new StyleBoxFlat { DrawCenter = false, BorderColor = _frame };
		line.SetBorderWidthAll(width);
		line.SetCornerRadiusAll(_radius);
		DrawStyleBox(line, new Rect2(Vector2.Zero, size));
	}
}
