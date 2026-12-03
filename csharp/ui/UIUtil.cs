using System;
using Godot;
using GArray = Godot.Collections.Array;

/// <summary>
/// Small helpers for building Control trees in code. GDScript reads the colours (INK, GOOD, BAD, WARN, MUTED,
/// CATEGORY_COLORS) from UIDefs (scripts/ui/ui_defs.gd: it cannot read C# constants), and the helpers that take a
/// callback (button, confirm, file_dialog, clickable_card) are in UIActions (scripts/ui/ui_actions.gd: C# receives
/// GDScript lambdas as null). GDScript sees no C# default arguments: every function takes all of them.
/// </summary>
[GlobalClass]
public partial class UIUtil : RefCounted
{
	public static readonly Color INK = new(0.07f, 0.07f, 0.07f);
	public static readonly Color GOOD = new(0.10f, 0.48f, 0.15f);
	public static readonly Color BAD = new(0.74f, 0.10f, 0.10f);
	public static readonly Color WARN = new(0.70f, 0.42f, 0.0f);
	public static readonly Color MUTED = new(0.33f, 0.33f, 0.33f);   // grey secondary text on the parchment

	/// <summary>Fill colours of the three card categories (ARMORED, GROUND, AIR) used on tiles and in army summaries.</summary>
	public static readonly Color[] CATEGORY_COLORS =
			{ new(0.37f, 0.29f, 0.20f), new(0.30f, 0.35f, 0.22f), new(0.22f, 0.33f, 0.43f) };

	public const int FORMATION_ITEM_ICON_W = 76;

	private static readonly Color Clear = new(0f, 0f, 0f, 0f);

	/// <summary>(GDScript default colour was INK.)</summary>
	public static Label label(string text, Color color)
	{
		var l = new Label { Text = text };
		l.AddThemeColorOverride("font_color", color);
		return l;
	}

	public static Label heading(string text)
	{
		var l = new Label { Text = text };
		l.AddThemeFontSizeOverride("font_size", 20);
		l.AddThemeColorOverride("font_color", new Color(0.30f, 0.22f, 0.12f));
		return l;
	}

	/// <summary>Grey, word-wrapped helper text.</summary>
	public static Label note(string text)
	{
		var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
		l.AddThemeColorOverride("font_color", MUTED);
		l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		return l;
	}

	/// <summary>A small message window with an OK button (frees itself), added to `host`'s window.</summary>
	public static AcceptDialog message(Node host, string title, string text)
	{
		var dlg = new AcceptDialog { Title = title, DialogText = text, DialogAutowrap = true, MinSize = new Vector2I(460, 0) };
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(dlg);
		dlg.PopupCentered();
		return dlg;
	}

	/// <summary>(GDScript default separation was 6.)</summary>
	public static HBoxContainer hbox(int separation)
	{
		var b = new HBoxContainer();
		b.AddThemeConstantOverride("separation", separation);
		return b;
	}

	/// <summary>(GDScript default separation was 6.)</summary>
	public static VBoxContainer vbox(int separation)
	{
		var b = new VBoxContainer();
		b.AddThemeConstantOverride("separation", separation);
		return b;
	}

	/// <summary>(GDScript defaults were horizontal true, vertical false.)</summary>
	public static Control expand(Control c, bool horizontal, bool vertical)
	{
		if (horizontal)
			c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		if (vertical)
			c.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
		return c;
	}

	/// <summary>(GDScript default step was 1.0.)</summary>
	public static SpinBox spin(double min_v, double max_v, double val, double step)
	{
		var s = new SpinBox { MinValue = min_v, MaxValue = max_v, Step = step };
		s.Value = val;
		return s;
	}

	/// <summary>A narrow number box for tables of numbers: room for `chars` digits (a plain SpinBox is never narrower
	/// than about four characters plus its arrows, whatever its minimum size says). (GDScript default chars was 3.)</summary>
	public static SpinBox small_spin(double min_v, double max_v, double val, int chars)
	{
		SpinBox s = spin(min_v, max_v, val, 1.0);
		s.GetLineEdit().AddThemeConstantOverride("minimum_character_width", chars);
		s.CustomMinimumSize = Vector2.Zero;
		return s;
	}

	public static OptionButton option(GArray items)
	{
		var o = new OptionButton();
		foreach (Variant i in items)
			o.AddItem(i.AsString());
		return o;
	}

	/// <summary>A drop-down that keeps `width` instead of growing to its longest entry (long entries are cut on the
	/// button; the open list still shows them in full). Use it for formation and card lists.</summary>
	public static OptionButton narrow(OptionButton o, double width)
	{
		o.FitToLongestItem = false;
		o.ClipText = true;
		o.CustomMinimumSize = new Vector2((float)width, 0f);
		return o;
	}

	/// <summary>(GDScript default pressed was false.)</summary>
	public static CheckBox check(string text, bool pressed)
	{
		var c = new CheckBox { Text = text };
		c.ButtonPressed = pressed;
		return c;
	}

	/// <summary>(GDScript default min_height was 120.0.)</summary>
	public static RichTextLabel rich(double min_height)
	{
		var r = new RichTextLabel { BbcodeEnabled = true, CustomMinimumSize = new Vector2(0f, (float)min_height) };
		r.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		r.FitContent = false;
		return r;
	}

	/// <summary>Dark text for a flat (background-less) button, which sits on the light parchment.</summary>
	public static void ink_text(Button b)
	{
		foreach (string key in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
			b.AddThemeColorOverride(key, INK);
	}

	/// <summary>Popups: after the window is shown and laid out, makes its scroll area just as tall as what it holds (at
	/// most `max_height`), then fits and re-centres the window. Without this a short card sat in a tall empty window.</summary>
	public static async void fit_popup(Window dlg, ScrollContainer scroll, Control content, double max_height)
	{
		if (!IsInstanceValid(dlg) || !dlg.IsInsideTree())
			return;
		SceneTree tree = dlg.GetTree();            // kept: the window may be closed (freed) while we wait
		await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(dlg) || !IsInstanceValid(content) || !IsInstanceValid(scroll))
			return;
		scroll.CustomMinimumSize = new Vector2(scroll.CustomMinimumSize.X,
				(float)Math.Min(content.GetCombinedMinimumSize().Y + 4.0, max_height));
		dlg.ResetSize();
		dlg.MoveToCenter();
	}

	/// <summary>Popups without a scroll area: once laid out, shrinks the window to its content, keeps it inside the
	/// screen and centres it. Wrapped labels in the window must have a fixed width (`wrap_label`): with none, a label
	/// measured before its first layout counts one word per line, and the window came out taller than the screen with
	/// its contents out of sight (the print window, "broken the third time", 2026-11-14).</summary>
	public static async void settle_popup(Window dlg)
	{
		if (!IsInstanceValid(dlg) || !dlg.IsInsideTree())
			return;
		SceneTree tree = dlg.GetTree();
		await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(dlg) || !dlg.IsInsideTree())
			return;
		dlg.ResetSize();
		Vector2 room = dlg.GetParent() != null ? dlg.GetParent().GetViewport().GetVisibleRect().Size : new Vector2(1600, 900);
		if (dlg.Size.Y > room.Y - 40)
			dlg.Size = new Vector2I(dlg.Size.X, (int)(room.Y - 40));
		if (dlg.Size.X > room.X - 20)
			dlg.Size = new Vector2I((int)(room.X - 20), dlg.Size.Y);
		dlg.MoveToCenter();
	}

	/// <summary>A word-wrapping label `width` pixels wide (its height is right at once, see settle_popup).</summary>
	public static Label wrap_label(Label l, double width)
	{
		l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		l.CustomMinimumSize = new Vector2((float)width, l.CustomMinimumSize.Y);
		return l;
	}

	public static void clear_children(Node node)
	{
		foreach (Node c in node.GetChildren())
		{
			node.RemoveChild(c);
			c.QueueFree();
		}
	}

	public static void set_color(Label l, Color color) => l.AddThemeColorOverride("font_color", color);

	private static FontVariation _boldFont;

	public static Font bold_font()
	{
		if (_boldFont == null)
			_boldFont = new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = 0.9f };
		return _boldFont;
	}

	/// <summary>(GDScript defaults were INK and HORIZONTAL_ALIGNMENT_CENTER.)</summary>
	public static Label bold_label(string text, int font_size, Color color, HorizontalAlignment align)
	{
		Label l = label(text, color);
		l.AddThemeFontSizeOverride("font_size", font_size);
		l.AddThemeFontOverride("font", bold_font());
		l.HorizontalAlignment = align;
		return l;
	}

	/// <summary>Outline only (no fill): the coloured frame drawn on top of a rounded box.</summary>
	public static StyleBoxFlat border_style(Color color, int width, int radius)
	{
		var s = new StyleBoxFlat { DrawCenter = false, BorderColor = color };
		s.SetBorderWidthAll(width);
		s.SetCornerRadiusAll(radius);
		return s;
	}

	private const string RoundShaderCode = @"
shader_type canvas_item;
uniform float radius = 8.0;
uniform vec2 box = vec2(100.0, 100.0);
void fragment() {
	vec2 p = UV * box - box * 0.5;
	vec2 q = abs(p) - (box * 0.5 - vec2(radius));
	float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
	COLOR.a *= 1.0 - smoothstep(-1.0, 0.0, d);
}
";
	private static Shader _roundShader;

	/// <summary>Gives a TextureRect rounded corners (a small shader; nothing is clipped, so it works with any layout).</summary>
	public static void round_texture(TextureRect rect, double radius)
	{
		_roundShader ??= new Shader { Code = RoundShaderCode };
		var mat = new ShaderMaterial { Shader = _roundShader };
		mat.SetShaderParameter("radius", radius);
		rect.Material = mat;
		rect.Resized += () => fit_round_texture(rect);
		fit_round_texture(rect);
	}

	/// <summary>Tells the rounding shader how big the picture is drawn (call again after changing the texture).</summary>
	public static void fit_round_texture(TextureRect rect)
	{
		if (rect.Material is not ShaderMaterial mat)
			return;
		Vector2 drawn = rect.Size;
		if (rect.StretchMode == TextureRect.StretchModeEnum.KeepAspectCentered && rect.Texture != null)
		{
			Vector2 t = rect.Texture.GetSize();
			if (t.X > 0f && t.Y > 0f)
				drawn = t * (float)Math.Min((double)rect.Size.X / t.X, (double)rect.Size.Y / t.Y);
		}
		mat.SetShaderParameter("box", new Vector2(Math.Max(drawn.X, 1f), Math.Max(drawn.Y, 1f)));
	}

	/// <summary>Turns `panel` into a rounded parchment (or `solid` colour) box. The margins keep the square content
	/// inside the rounded corners, so nothing needs clipping. Returns the holder inside it: add the content to that.
	/// `frame` / `border` draw a coloured outline on top. (GDScript defaults were tint WHITE, solid / frame
	/// Color(0, 0, 0, 0), border 0.)</summary>
	public static MarginContainer round_holder(PanelContainer panel, int radius, int margin_h, int margin_v, Color tint,
			Color solid, Color frame, int border)
	{
		Color fill = solid.A > 0f ? solid : Paper.FALLBACK * tint;
		panel.AddThemeStyleboxOverride("panel", AppTheme.box(fill, AppTheme.CLEAR, 0, radius, 0, 0));
		if (solid.A <= 0f && Paper.texture() != null)
		{
			var bg = new TextureRect
			{
				Texture = Paper.texture(),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				Modulate = tint,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			};
			round_texture(bg, radius);
			panel.AddChild(bg);
		}
		var holder = new MarginContainer();
		holder.AddThemeConstantOverride("margin_left", margin_h + border);
		holder.AddThemeConstantOverride("margin_right", margin_h + border);
		holder.AddThemeConstantOverride("margin_top", margin_v + border);
		holder.AddThemeConstantOverride("margin_bottom", margin_v + border);
		panel.AddChild(holder);
		if (border > 0)
		{
			var outline = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
			outline.AddThemeStyleboxOverride("panel", border_style(frame, border, radius));
			panel.AddChild(outline);
			panel.SetMeta("border", outline);
		}
		return holder;
	}

	/// <summary>Rounded parchment box with a coloured frame around `child` (the look of the boxes on the card sheet).
	/// (GDScript defaults were radius 8, margin_h 6, margin_v 4, border 2, tint WHITE, solid Color(0, 0, 0, 0).)</summary>
	public static PanelContainer paper_frame(Control child, Color frame, int radius, int margin_h, int margin_v, int border,
			Color tint, Color solid)
	{
		var box = new PanelContainer();
		MarginContainer holder = round_holder(box, radius, margin_h, margin_v, tint, solid, frame, border);
		holder.AddChild(child);
		return box;
	}

	/// <summary>Coloured title bar (nation colour) with a small caption above the title. `nation` != "": its emblem
	/// (Flags and emblems, PrintAssets) on both sides of the title, like the printed cards. (GDScript defaults were
	/// title_size 22, nation "".)</summary>
	public static PanelContainer title_bar(string title, string caption, Color color, int title_size, string nation)
	{
		VBoxContainer v = vbox(0);
		if (caption != "")
		{
			Label cap = label(Lang.t(caption), new Color(1f, 1f, 1f, 0.8f));
			v.AddChild(cap);
			cap.HorizontalAlignment = HorizontalAlignment.Center;
			cap.AddThemeFontSizeOverride("font_size", 12);
		}
		v.AddChild(bold_label(Lang.t(title).ToUpperInvariant(), title_size, Colors.White, HorizontalAlignment.Center));   // translated before the capitals
		var p = new PanelContainer();
		p.AddThemeStyleboxOverride("panel", AppTheme.box(color, AppTheme.CLEAR, 0, 10, 8, 6));
		int side = (int)(title_size * 1.6) + (caption != "" ? 14 : 0);
		Texture2D icon = nation != "" ? PrintAssets.emblem_icon(nation, side * 2) : null;
		if (icon == null)
		{
			p.AddChild(v);
			return p;
		}
		HBoxContainer h = hbox(8);
		h.AddChild(emblem_rect(icon, side));
		v.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		h.AddChild(v);
		h.AddChild(emblem_rect(icon, side));
		p.AddChild(h);
		return p;
	}

	/// <summary>A square picture `side` pixels big (an emblem), shown whole and centred.</summary>
	public static TextureRect emblem_rect(Texture2D tex, double side)
	{
		return new TextureRect
		{
			Texture = tex,
			CustomMinimumSize = new Vector2((float)side, (float)side),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
	}

	/// <summary>Adds a nation to a drop-down: its shown name with its emblem as the icon (when it has one).
	/// `text` "" = the nation's shown name (GDScript default).</summary>
	public static void add_nation_item(OptionButton opt, string nation, string text)
	{
		string shown = text != "" ? text : RulesDB.nation_label(nation);
		Texture2D icon = PrintAssets.emblem_icon(nation, 20);
		if (icon != null)
			opt.AddIconItem(icon, shown);
		else
			opt.AddItem(shown);
	}

	/// <summary>A formation drop-down entry: its full name with the pictures of its HQ and compulsory units in front
	/// (nothing in front when none of them has a picture).</summary>
	public static void add_formation_item(OptionButton opt, FormationData f)
	{
		// white: drop-downs are dark brown; two pictures wide so the names line up
		Texture2D icon = ModelIcons.formation_strip(f, 18, true, FORMATION_ITEM_ICON_W);
		if (icon != null)
			opt.AddIconItem(icon, f.full_name());
		else
			opt.AddItem(f.full_name());
	}

	/// <summary>The pictures of a formation's HQ and compulsory units as a control `height` px high, or null without
	/// pictures.</summary>
	public static TextureRect formation_icons(FormationData f, int height)
	{
		Texture2D tex = ModelIcons.formation_strip(f, height, false, 0);
		if (tex == null)
			return null;
		var pic = new TextureRect
		{
			Texture = tex,
			StretchMode = TextureRect.StretchModeEnum.KeepCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		pic.TooltipText = "HQ and compulsory units";
		return pic;
	}
}
