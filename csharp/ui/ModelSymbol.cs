using System;
using Godot;

/// <summary>
/// The drawn icon of a model that has no picture: a framed map symbol for its type letter (I infantry: crossed box,
/// T tanks: oval, A artillery: dot, C carriers: box on wheels, H helicopters: bow-tie, P planes: arrow head).
/// GDScript makes one with ModelSymbol.make(letter, color) (it cannot pass constructor arguments).
/// </summary>
[GlobalClass]
public partial class ModelSymbol : Control
{
	public string letter = "I";
	public Color color = new(0.2f, 0.2f, 0.2f);

	public ModelSymbol() => MouseFilter = MouseFilterEnum.Ignore;

	public static ModelSymbol make(string p_letter, Color p_color) => new() { letter = p_letter, color = p_color };

	public override void _Draw()
	{
		var box = new Rect2(new Vector2(2, 2), Size - new Vector2(4, 4));
		if (box.Size.X < 8.0 || box.Size.Y < 8.0)
			return;
		DrawRect(box, new Color(1f, 1f, 1f, 0.55f), true);
		DrawRect(box, color, false, 2.0f);
		Vector2 c = box.GetCenter();
		double w = box.Size.X;
		double h = box.Size.Y;
		Vector2 V(double x, double y) => new((float)x, (float)y);
		switch (letter)
		{
			case "I":
				DrawLine(box.Position, box.End, color, 2.0f, true);
				DrawLine(new Vector2(box.Position.X, box.End.Y), new Vector2(box.End.X, box.Position.Y), color, 2.0f, true);
				break;
			case "T":
				DrawPolyline(Oval(c, w * 0.32, h * 0.24), color, 2.0f, true);
				break;
			case "A":
				DrawCircle(c, (float)(Math.Min(w, h) * 0.16), color);
				break;
			case "C":
				DrawRect(new Rect2(c - V(w * 0.28, h * 0.22), V(w * 0.56, h * 0.30)), color, false, 2.0f);
				DrawCircle(c + V(-w * 0.17, h * 0.22), 3.0f, color);
				DrawCircle(c + V(w * 0.17, h * 0.22), 3.0f, color);
				break;
			case "H":
			{
				double a = w * 0.30;
				double b = h * 0.24;
				DrawColoredPolygon(new[] { c, c + V(-a, -b), c + V(-a, b) }, color);
				DrawColoredPolygon(new[] { c, c + V(a, -b), c + V(a, b) }, color);
				break;
			}
			case "P":
				DrawColoredPolygon(new[] { c + V(0, -h * 0.30), c + V(w * 0.30, h * 0.26), c + V(0, h * 0.10), c + V(-w * 0.30, h * 0.26) }, color);
				break;
			default:
				DrawCircle(c, 3.0f, color);
				break;
		}
	}

	private static Vector2[] Oval(Vector2 c, double rx, double ry)
	{
		var pts = new Vector2[25];
		for (int i = 0; i < 25; i++)
		{
			double a = Math.Tau * i / 24.0;
			pts[i] = c + new Vector2((float)(Math.Cos(a) * rx), (float)(Math.Sin(a) * ry));
		}
		return pts;
	}
}
