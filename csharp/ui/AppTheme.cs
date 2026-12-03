using Godot;

/// <summary>
/// The look of the whole app, copied from the card sheet: parchment pages, dark ink text, brown buttons with a red
/// pressed state and brown tabs. Built once by Main and set as its theme. GDScript reads the colours from UIDefs
/// (scripts/ui/ui_defs.gd: it cannot read C# constants); keep both in step.
/// </summary>
[GlobalClass]
public partial class AppTheme : RefCounted
{
	public static readonly Color INK = new(0.07f, 0.07f, 0.07f);
	public static readonly Color BROWN = new(0.30f, 0.235f, 0.153f);
	public static readonly Color BROWN_LIGHT = new(0.46f, 0.37f, 0.25f);
	public static readonly Color BROWN_HOVER = new(0.40f, 0.31f, 0.20f);
	public static readonly Color RED = new(0.745f, 0.122f, 0.141f);
	public static readonly Color EDGE = new(0.39f, 0.32f, 0.24f);
	public static readonly Color FIELD = new(1f, 1f, 1f, 0.55f);
	public static readonly Color CLEAR = new(0f, 0f, 0f, 0f);

	private static readonly string[] FontKeys =
			{ "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" };

	/// <summary>A flat box. (GDScript defaults were border CLEAR, border_w 0, radius 6, margin_h 10, margin_v 5.)</summary>
	public static StyleBoxFlat box(Color bg, Color border, int border_w, int radius, int margin_h, int margin_v)
	{
		var s = new StyleBoxFlat { BgColor = bg, BorderColor = border };
		s.SetBorderWidthAll(border_w);
		s.SetCornerRadiusAll(radius);
		s.ContentMarginLeft = margin_h;
		s.ContentMarginRight = margin_h;
		s.ContentMarginTop = margin_v;
		s.ContentMarginBottom = margin_v;
		return s;
	}

	public static Theme build()
	{
		var t = new Theme();
		Color white = Colors.White;
		var empty = new StyleBoxEmpty();

		// ---- text on parchment
		t.SetColor("font_color", "Label", INK);
		t.SetColor("default_color", "RichTextLabel", INK);
		foreach (string type in new[] { "CheckBox", "CheckButton" })
		{
			foreach (string key in FontKeys)
				t.SetColor(key, type, INK);
			t.SetColor("font_disabled_color", type, new Color(0.4f, 0.4f, 0.4f));
			t.SetStylebox("normal", type, empty);
			t.SetStylebox("pressed", type, empty);
			t.SetStylebox("hover", type, empty);
			t.SetStylebox("hover_pressed", type, empty);
			t.SetStylebox("focus", type, empty);
			t.SetStylebox("disabled", type, empty);
		}
		t.SetIcon("unchecked", "CheckBox", CheckIcon(false, false));
		t.SetIcon("checked", "CheckBox", CheckIcon(false, true));
		t.SetIcon("radio_unchecked", "CheckBox", CheckIcon(true, false));
		t.SetIcon("radio_checked", "CheckBox", CheckIcon(true, true));
		t.SetIcon("unchecked_disabled", "CheckBox", CheckIcon(false, false));
		t.SetIcon("checked_disabled", "CheckBox", CheckIcon(false, true));
		t.SetIcon("radio_unchecked_disabled", "CheckBox", CheckIcon(true, false));
		t.SetIcon("radio_checked_disabled", "CheckBox", CheckIcon(true, true));

		// ---- buttons: brown, lighter on hover, red when pressed
		var dark = new Color(0.17f, 0.12f, 0.07f);
		var darkRed = new Color(0.35f, 0.05f, 0.06f);
		foreach (string type in new[] { "Button", "OptionButton", "MenuButton" })
		{
			t.SetStylebox("normal", type, box(BROWN, dark, 1, 6, 12, 6));
			t.SetStylebox("hover", type, box(BROWN_HOVER, dark, 1, 6, 12, 6));
			t.SetStylebox("pressed", type, box(RED, darkRed, 1, 6, 12, 6));
			t.SetStylebox("hover_pressed", type, box(new Color(0.82f, 0.16f, 0.18f), darkRed, 1, 6, 12, 6));
			t.SetStylebox("disabled", type, box(new Color(0.55f, 0.5f, 0.44f, 0.7f), CLEAR, 0, 6, 12, 6));
			t.SetStylebox("focus", type, box(CLEAR, new Color(0.88f, 0.66f, 0.05f), 2, 6, 12, 6));
			foreach (string key in FontKeys)
				t.SetColor(key, type, white);
			t.SetColor("font_disabled_color", type, new Color(1f, 1f, 1f, 0.55f));
		}

		// ---- tooltips: dark text on a light card
		t.SetStylebox("panel", "TooltipPanel", box(new Color(0.99f, 0.97f, 0.90f), dark, 2, 6, 10, 6));
		t.SetColor("font_color", "TooltipLabel", new Color(0.06f, 0.06f, 0.06f));
		t.SetColor("font_shadow_color", "TooltipLabel", CLEAR);
		t.SetFontSize("font_size", "TooltipLabel", 14);

		// ---- sliders
		t.SetStylebox("slider", "HSlider", box(new Color(0.72f, 0.66f, 0.56f), EDGE, 1, 4, 0, 4));
		t.SetStylebox("grabber_area", "HSlider", box(BROWN, CLEAR, 0, 4, 0, 4));
		t.SetStylebox("grabber_area_highlight", "HSlider", box(RED, CLEAR, 0, 4, 0, 4));

		// ---- text fields and lists
		foreach (string type in new[] { "LineEdit" })
		{
			t.SetStylebox("normal", type, box(FIELD, EDGE, 1, 4, 6, 4));
			t.SetStylebox("focus", type, box(new Color(1f, 1f, 1f, 0.8f), RED, 2, 4, 6, 4));
			t.SetStylebox("read_only", type, box(new Color(1f, 1f, 1f, 0.3f), EDGE, 1, 4, 6, 4));
			t.SetColor("font_color", type, INK);
			t.SetColor("font_uneditable_color", type, new Color(0.3f, 0.3f, 0.3f));
			t.SetColor("font_placeholder_color", type, new Color(0.4f, 0.4f, 0.4f, 0.8f));
			t.SetColor("caret_color", type, INK);
			t.SetColor("selection_color", type, new Color(0.88f, 0.66f, 0.05f, 0.5f));
		}
		t.SetStylebox("panel", "ItemList", box(FIELD, EDGE, 1, 4, 4, 4));
		t.SetStylebox("focus", "ItemList", box(CLEAR, RED, 1, 4, 0, 0));
		t.SetStylebox("selected", "ItemList", box(new Color(0.88f, 0.66f, 0.05f, 0.45f), CLEAR, 0, 3, 4, 2));
		t.SetStylebox("selected_focus", "ItemList", box(new Color(0.88f, 0.66f, 0.05f, 0.6f), CLEAR, 0, 3, 4, 2));
		t.SetColor("font_color", "ItemList", INK);
		t.SetColor("font_selected_color", "ItemList", INK);
		t.SetColor("font_hovered_color", "ItemList", INK);
		t.SetColor("font_hovered_selected_color", "ItemList", INK);
		t.SetColor("guide_color", "ItemList", new Color(0f, 0f, 0f, 0.08f));
		// Tree (the Rules section's menu): same look as ItemList
		t.SetStylebox("panel", "Tree", box(FIELD, EDGE, 1, 4, 4, 4));
		t.SetStylebox("focus", "Tree", box(CLEAR, RED, 1, 4, 0, 0));
		t.SetStylebox("selected", "Tree", box(new Color(0.88f, 0.66f, 0.05f, 0.45f), CLEAR, 0, 3, 4, 2));
		t.SetStylebox("selected_focus", "Tree", box(new Color(0.88f, 0.66f, 0.05f, 0.6f), CLEAR, 0, 3, 4, 2));
		t.SetStylebox("hovered", "Tree", box(new Color(0f, 0f, 0f, 0.06f), CLEAR, 0, 3, 4, 2));
		t.SetColor("font_color", "Tree", INK);
		t.SetColor("font_selected_color", "Tree", INK);
		t.SetColor("font_hovered_color", "Tree", INK);
		t.SetColor("font_hovered_selected_color", "Tree", INK);
		t.SetColor("children_hl_line_color", "Tree", new Color(0f, 0f, 0f, 0.25f));
		t.SetColor("relationship_line_color", "Tree", new Color(0f, 0f, 0f, 0.25f));
		t.SetColor("guide_color", "Tree", new Color(0f, 0f, 0f, 0.08f));

		// ---- tabs
		t.SetStylebox("panel", "TabContainer", box(CLEAR, CLEAR, 0, 0, 8, 8));
		t.SetStylebox("tab_selected", "TabContainer", box(BROWN, CLEAR, 0, 6, 16, 8));
		t.SetStylebox("tab_unselected", "TabContainer", box(BROWN_LIGHT, CLEAR, 0, 6, 16, 8));
		t.SetStylebox("tab_hovered", "TabContainer", box(BROWN_HOVER, CLEAR, 0, 6, 16, 8));
		t.SetStylebox("tab_disabled", "TabContainer", box(new Color(0.5f, 0.45f, 0.4f, 0.5f), CLEAR, 0, 6, 16, 8));
		t.SetColor("font_selected_color", "TabContainer", white);
		t.SetColor("font_unselected_color", "TabContainer", new Color(1f, 1f, 1f, 0.85f));
		t.SetColor("font_hovered_color", "TabContainer", white);
		t.SetFontSize("font_size", "TabContainer", 16);

		// ---- containers draw nothing unless a screen gives them a style
		t.SetStylebox("panel", "PanelContainer", empty);
		t.SetStylebox("panel", "Panel", empty);

		// ---- popup windows: a brown frame and title bar (instead of Godot's dark grey) around a parchment page
		StyleBoxFlat frame = box(BROWN, dark, 2, 8, 0, 0);
		frame.ExpandMarginLeft = 5;
		frame.ExpandMarginRight = 5;
		frame.ExpandMarginBottom = 5;
		frame.ExpandMarginTop = 32;                   // the title bar is drawn inside this margin
		frame.ShadowColor = new Color(0f, 0f, 0f, 0.35f);
		frame.ShadowSize = 10;
		t.SetStylebox("embedded_border", "Window", frame);
		var frameOff = (StyleBoxFlat)frame.Duplicate();
		frameOff.BgColor = BROWN_LIGHT;
		t.SetStylebox("embedded_unfocused_border", "Window", frameOff);
		t.SetConstant("title_height", "Window", 32);
		t.SetColor("title_color", "Window", white);
		t.SetFontSize("title_font_size", "Window", 17);
		t.SetColor("title_outline_modulate", "Window", CLEAR);
		t.SetStylebox("panel", "AcceptDialog", Paper.style(new Color(0.97f, 0.96f, 0.93f), 10, 8));
		t.SetConstant("buttons_separation", "AcceptDialog", 16);
		return t;
	}

	/// <summary>A box or a radio button drawn for the parchment (the default icons are pale).</summary>
	private static ImageTexture CheckIcon(bool radio, bool checkedState)
	{
		const int n = 20;
		Image img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
		double mid = n / 2.0 - 0.5;
		for (int y = 0; y < n; y++)
		{
			for (int x = 0; x < n; x++)
			{
				bool inside, edge, dot;
				if (radio)
				{
					double d = new Vector2(x, y).DistanceTo(new Vector2((float)mid, (float)mid));
					inside = d <= 8.5;
					edge = inside && d > 6.8;
					dot = d <= 4.2;
				}
				else
				{
					double m = System.Math.Max(System.Math.Abs(x - mid), System.Math.Abs(y - mid));
					inside = m <= 8.0;
					edge = inside && m > 6.4;
					dot = m <= 4.4;
				}
				Color col = CLEAR;
				if (inside)
					col = new Color(1f, 1f, 1f, 0.75f);
				if (edge)
					col = EDGE;
				else if (checkedState && dot)
					col = radio ? RED : INK;
				img.SetPixel(x, y, col);
			}
		}
		return ImageTexture.CreateFromImage(img);
	}
}
