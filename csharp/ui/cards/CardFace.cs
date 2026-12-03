using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// One side of a printed unit card, drawn in code at 10 pixels per millimetre (SIZE = a 110 x 80 mm card), in the
/// style of the card window (UnitSheet, double-click a card): the program's font, a nation-coloured heading with
/// "TEAM YANKEE", the name and "id - nation" between two emblems, parchment boxes with nation-coloured frames, red
/// Courage / Skill pills, tables drawn as parchment cells on the nation colour, option rows with a points badge.
/// Sizes are the card window's pixel sizes times K. The flag of the nation shows around the page.
///   front: the unit type line, the picture in a framed box (its size and place per card: PrintAssets.picture_layout,
///          set in CardReviewDialog), the Courage / Skill box, Is Hit On and the save or the armour, the movement
///          table and the weapons table
///   back:  the sizes with their points and the upgrades (left, like the card window) and SPECIAL RULES with the rule
///          texts (RulesDB.card_text)
/// Texts shrink to fit their boxes. CardPrint renders faces in a SubViewport and puts them in a PDF.
///
/// Use: new CardFace().setup(unit, back). SIZE / BLEED for GDScript: CardDefs.FACE_SIZE / FACE_BLEED.
///
/// Ported from GDScript keeping its numbers exactly: GDScript does scalar maths in double and keeps Vector2 / Rect2 in
/// float, so every sum here starts from a double (the X / Y / W / H helpers) and is turned to float only where
/// GDScript made a Vector2 or Rect2 of it.
/// </summary>
[GlobalClass]
public partial class CardFace : Control
{
	public static readonly Vector2 SIZE = new(1100, 800);
	private const double MARGIN = 20.0;                // how much of the flag shows around the parchment page
	/// <summary>The flag also reaches this far past the card's edges (2.5 mm).</summary>
	public const double BLEED = 25.0;
	private const double PAD = 10.0;                   // space inside the page
	private const double K = 1.7;                      // card window pixels -> card pixels
	private static readonly Color RED = new(0.745f, 0.122f, 0.141f);
	private static readonly Color INK = new(0.07f, 0.07f, 0.07f);
	private static readonly Color WHITE = new(1, 1, 1);
	private static readonly Color LINK = Color.FromHtml("#1b5fa8");
	private static readonly Color CELL = new(0.97f, 0.955f, 0.92f);
	private static readonly Color ZEBRA = new(0.87f, 0.86f, 0.82f);
	private static readonly Color PAGE_TINT = new(0.97f, 0.96f, 0.93f);
	private static readonly Color CLEAR = new(0, 0, 0, 0);
	private static readonly Color PAPER_FALLBACK = new(0.93f, 0.9f, 0.82f);
	/// <summary>Default width of the picture box, as a share of the front's inner width.</summary>
	private const double PICTURE_WIDTH = 0.45;
	private const int AIR = 2, GROUND = 1, ARMORED = 0;    // UnitDefs.Category
	private const int AUTO = -1;

	private const HorizontalAlignment LEFT = HorizontalAlignment.Left;
	private const HorizontalAlignment CENTER = HorizontalAlignment.Center;

	public UnitData unit;
	public bool back = false;
	public Color color = new(0.3f, 0.3f, 0.3f);
	public Texture2D flag;
	public Texture2D emblem;
	/// <summary>Right-hand emblem of HQ cards (PrintAssets.hq_emblem), null for other cards.</summary>
	public Texture2D hq_emblem;
	public Texture2D picture;
	/// <summary>The front picture's size (1 = as big as fits its box) and shift in card pixels; from PrintAssets.picture_layout.</summary>
	public double picture_scale = 1.0;
	public Vector2 picture_offset = Vector2.Zero;

	private static readonly Dictionary<string, Font> _fonts = new();

	// ---- GDScript arithmetic: a float component read into a double
	private static double X(Rect2 r) => r.Position.X;
	private static double Y(Rect2 r) => r.Position.Y;
	private static double W(Rect2 r) => r.Size.X;
	private static double H(Rect2 r) => r.Size.Y;
	private static double EX(Rect2 r) => r.End.X;
	private static double EY(Rect2 r) => r.End.Y;
	private static Rect2 R(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);
	private static Rect2 RV(Vector2 p, Vector2 s) => new(p, s);
	private static Vector2 V(double x, double y) => new((float)x, (float)y);
	private static double SW(Font f, string text, int s) => f.GetStringSize(text, LEFT, -1, s).X;

	public CardFace setup(UnitData u, bool show_back)
	{
		unit = u;
		back = show_back;
		color = CardTile.nation_color_for(u.nation);
		flag = PrintAssets.flag_texture(u.nation);
		emblem = PrintAssets.emblem_texture(u.nation, PrintAssets.emblem_for(u));
		hq_emblem = u.is_hq() ? PrintAssets.hq_emblem() : null;
		picture = CardImages.get_texture(u.id.ToString());
		GDict lay = PrintAssets.picture_layout(u.id.ToString());
		picture_scale = lay["scale"].AsDouble();
		picture_offset = V(lay["x"].AsDouble(), lay["y"].AsDouble());
		Size = SIZE;
		CustomMinimumSize = SIZE;
		return this;
	}

	/// <summary>Fonts by kind: "regular", "bold", "italic", "bold_italic" - the program's font as in the card window.</summary>
	public static Font font(string kind)
	{
		if (_fonts.TryGetValue(kind, out Font cached))
			return cached;
		var f = new FontVariation();
		f.BaseFont = ThemeDB.FallbackFont;
		if (kind.StartsWith("bold"))
			f.VariationEmbolden = 0.9f;
		if (kind.EndsWith("italic"))
			f.VariationTransform = new Transform2D(new Vector2(1, 0), new Vector2(0.2f, 1), Vector2.Zero);
		_fonts[kind] = f;
		return f;
	}

	/// <summary>A card window size in pixels, in card pixels.</summary>
	public static int px(double window_px) => GdMath.Round(window_px * K);

	public override void _Draw()
	{
		if (unit == null)
			return;
		Rect2 page = R(MARGIN, MARGIN, SIZE.X - 2 * MARGIN, SIZE.Y - 2 * MARGIN);
		_background(page);
		Rect2 head = R(X(page) + PAD, Y(page) + PAD, W(page) - 2 * PAD, 112);
		_heading(head);
		Rect2 body = R(X(head), EY(head) + 10, W(head), EY(page) - PAD - EY(head) - 10);
		if (back)
			_back_side(body);
		else
			_front_side(body);
	}

	// ------------------------------------------------------------------ frame

	private void _background(Rect2 page)
	{
		Rect2 all = R(-BLEED, -BLEED, SIZE.X + 2 * BLEED, SIZE.Y + 2 * BLEED);
		if (flag != null)
			_cover(flag, all, Colors.White);
		else
			DrawRect(all, color.Darkened(0.35f));
		Texture2D paper = Paper.texture();
		if (paper != null)
			_cover(paper, page, PAGE_TINT);
		else
			DrawRect(page, PAPER_FALLBACK);
		DrawRect(page, new Color(0, 0, 0, 0.45f), false, 2.0f);
	}

	/// <summary>The card window's heading: "TEAM YANKEE" (12), the name (26 bold), "id  -  nation" (12), emblems on both sides.</summary>
	private void _heading(Rect2 r)
	{
		_box(r, color, CLEAR, 0, px(10));
		Rect2 text_rect = r.GrowIndividual(-16, -6, -16, -6);
		Texture2D right = hq_emblem ?? emblem;
		if (emblem != null || right != null)
		{
			double side = H(r) - 16;
			if (emblem != null)
				_contain(emblem, R(X(r) + 12, Y(r) + 8, side, side));
			_contain(right, R(EX(r) - 12 - side, Y(r) + 8, side, side));
			text_rect = r.GrowIndividual((float)-(side + 24), -6, (float)-(side + 24), -6);
		}
		int small = px(12);
		Font bold = font("bold");
		_text("TEAM YANKEE", font("regular"), small, RV(text_rect.Position, V(W(text_rect), small + 4)), CENTER, new Color(1, 1, 1, 0.85f));
		string id_line = $"{unit.id}  -  {RulesDB.nation_label(unit.nation)}";
		_text(id_line, font("regular"), small, R(X(text_rect), EY(text_rect) - small - 4, W(text_rect), small + 4),
				CENTER, new Color(1, 1, 1, 0.7f));
		Rect2 name_rect = R(X(text_rect), Y(text_rect) + small + 4, W(text_rect), H(text_rect) - 2 * (small + 4));
		string name = unit.display_name.ToUpperInvariant();
		int s = fit_size(name, bold, px(26), 18, W(name_rect));
		if (bold.GetStringSize(name, LEFT, -1, s).X <= name_rect.Size.X)
		{
			_text(name, bold, s, name_rect, CENTER, WHITE);
			return;
		}
		string[] lines = two_lines(name, bold, W(name_rect));
		s = Math.Min(fit_size(lines[0], bold, px(20), 12, W(name_rect)), fit_size(lines[1], bold, px(20), 12, W(name_rect)));
		s = Math.Min(s, (int)(H(name_rect) / 2.1));
		double h = H(name_rect) / 2.0;
		_text(lines[0], bold, s, RV(name_rect.Position, V(W(name_rect), h)), CENTER, WHITE);
		_text(lines[1], bold, s, RV(name_rect.Position + V(0, h), V(W(name_rect), h)), CENTER, WHITE);
	}

	// ------------------------------------------------------------------ front

	private static GArray Run(string text, Font f, Color c) => new GArray { text, f, c };

	private void _front_side(Rect2 r)
	{
		var runs = new GArray { Run("• " + unit.unit_type.ToUpperInvariant(), font("bold"), INK) };
		foreach (string rule in unit.special_rules)
		{
			runs.Add(Run(" •", font("bold"), INK));
			runs.Add(Run(" " + rule.ToUpperInvariant(), font("bold"), LINK));
		}
		runs.Add(Run(" •", font("bold"), INK));
		Rect2 type_rect = RV(r.Position, V(W(r), px(12) * 1.3));
		int ts = px(12);
		while (ts > 10 && _runs_width(runs, ts) > W(type_rect))
			ts -= 1;
		_draw_lines(wrap_runs(runs, W(type_rect) * 2.0, ts), RV(type_rect.Position, V(W(type_rect), 0)), ts, CENTER);

		double top_y = EY(type_rect) + 8;
		double top_h = Math.Clamp(250.0 - Math.Max(unit.weapons.Count - 4, 0) * 30.0, 196.0, 250.0);
		double pic_w = W(r) * PICTURE_WIDTH;
		_picture_box(R(X(r), top_y, pic_w, top_h));
		Rect2 stats = R(X(r) + pic_w + 12, top_y, W(r) - pic_w - 12, top_h);
		double used = _pills(stats);
		Rect2 boxes = R(X(stats), used + 8, W(stats), EY(stats) - used - 8);
		if (unit is ArmoredUnitData)
			_armour_box(boxes);
		else
			_hit_save_boxes(boxes);

		Rect2 move_rect = R(X(r), top_y + top_h + 10, W(r), px(11) + px(14) + 30);
		_movement(move_rect);
		Rect2 weapons_rect = R(X(r), EY(move_rect) + 10, W(r), EY(r) - EY(move_rect) - 10);
		_weapons(weapons_rect);
	}

	/// <summary>The card window's picture holder: a framed parchment box; the picture fits it at scale 1, then is scaled
	/// and moved by the card's picture size and place, and cut to the box.</summary>
	private void _picture_box(Rect2 r)
	{
		_frame(r, px(8));
		Rect2 inner = r.Grow(-6);
		if (picture == null)
		{
			_text("No picture yet", font("regular"), px(12), inner, CENTER, new Color(0.45f, 0.45f, 0.45f));
			return;
		}
		Vector2 ts = picture.GetSize();
		double k = Math.Min(W(inner) / ts.X, H(inner) / ts.Y) * picture_scale;
		Vector2 s = ts * (float)k;
		Rect2 dest = RV(inner.Position + (inner.Size - s) / 2.0f + picture_offset, s);
		Rect2 shown = dest.Intersection(inner);
		if (shown.Size.X <= 0 || shown.Size.Y <= 0)
			return;
		DrawTextureRectRegion(picture, shown, RV((shown.Position - dest.Position) / (float)k, shown.Size / (float)k));
	}

	/// <summary>The card window's pills: red COURAGE / SKILL with MORALE / RALLY / REMOUNT and ASSAULT / COUNTERATTACK
	/// under them, in a framed parchment box. Returns its bottom.</summary>
	private double _pills(Rect2 r)
	{
		Font bold = font("bold");
		var left_lines = new List<(string, int)> { ("MORALE", unit.morale) };
		if (unit.rally > 0)
			left_lines.Add(("RALLY", unit.rally));
		if (unit.remount > 0)
			left_lines.Add(("REMOUNT", unit.remount));
		var right_lines = new List<(string, int)>();
		if (unit.category != AIR)
			right_lines = new List<(string, int)> { ("ASSAULT", unit.assault), ("COUNTERATTACK", unit.counterattack) };
		int rows = Math.Max(left_lines.Count, right_lines.Count);
		double line_h = px(11) * 1.3;
		double pill_h = px(14) + 10;
		Rect2 outer = RV(r.Position, V(W(r), 6 + pill_h + 4 + rows * line_h + 6));
		_frame(outer, px(8));
		double half = (W(outer) - 12 - 4) / 2.0;
		for (int col = 0; col < 2; col++)
		{
			double x = X(outer) + 6 + col * (half + 4);
			var lines = col == 0 ? left_lines : right_lines;
			string head = $"{(col == 0 ? "COURAGE" : "SKILL")} {CardView._stat(col == 0 ? unit.courage : unit.skill)}";
			Rect2 pill = R(x, Y(outer) + 6, half, pill_h);
			_box(pill, RED, CLEAR, 0, px(6));
			_text(head, bold, fit_size(head, bold, px(14), 10, half - 10), pill, CENTER, WHITE);
			for (int i = 0; i < lines.Count; i++)
			{
				var (nm, v) = lines[i];
				string t = $"{nm} {CardView._stat(v)}";
				_text(t, bold, fit_size(t, bold, px(11), 9, half - 4), R(x, EY(pill) + 4 + i * line_h, half, line_h), CENTER, INK);
			}
		}
		return EY(outer);
	}

	/// <summary>The card window's stat box: a framed parchment box with a nation-coloured title and the value.</summary>
	private void _stat_box(Rect2 r, string title, string value)
	{
		Font bold = font("bold");
		_frame(r, px(8));
		Rect2 head = RV(r.Position + new Vector2(5, 5), V(W(r) - 10, px(11) + 8));
		_box(head, color, CLEAR, 0, px(7));
		_text(title, bold, fit_size(title, bold, px(11), 9, W(head) - 8), head, CENTER, WHITE);
		Rect2 rest = R(X(r), EY(head), W(r), EY(r) - EY(head));
		_text(value, bold, Math.Min(px(22), (int)(H(rest) * 0.8)), rest, CENTER, INK);
	}

	private void _hit_save_boxes(Rect2 r)
	{
		int save = unit.save;
		if (save <= 0)
		{
			_stat_box(R(X(r) + W(r) * 0.25, Y(r), W(r) * 0.5, H(r)), "IS HIT ON", CardView._stat(unit.is_hit_on));
			return;
		}
		double half = (W(r) - 8) / 2.0;
		_stat_box(RV(r.Position, V(half, H(r))), "IS HIT ON", CardView._stat(unit.is_hit_on));
		_stat_box(R(X(r) + half + 8, Y(r), half, H(r)), save_title(unit), CardView._stat(save));
	}

	/// <summary>"AIRCRAFT SAVE", "GUN SAVE", "INFANTRY SAVE", "UNARMOURED SAVE" or "SAVE".</summary>
	public static string save_title(UnitData u)
	{
		if (u.category == AIR)
			return "AIRCRAFT SAVE";
		string t = u.unit_type.ToLowerInvariant();
		if (t.Contains("gun"))
			return "GUN SAVE";
		if (u.category == GROUND)
			return "INFANTRY SAVE";
		if (u.category == ARMORED)
			return "UNARMOURED SAVE";
		return "SAVE";
	}

	/// <summary>The card window's armour box: nation colour, "IS HIT ON n+" in a parchment pill, then FRONT / SIDE / TOP
	/// over parchment cells with the values.</summary>
	private void _armour_box(Rect2 r)
	{
		Font bold = font("bold");
		_box(r, color, CLEAR, 0, px(10));
		string hit = $"IS HIT ON {CardView._stat(unit.is_hit_on)}";
		double pill_w = Math.Min(W(r) * 0.7, SW(bold, hit, px(13)) + 34);
		Rect2 pill = R(X(r) + (W(r) - pill_w) / 2.0, Y(r) + 6, pill_w, px(13) + 10);
		_box(pill, CELL, CLEAR, 0, px(10));
		_text(hit, bold, fit_size(hit, bold, px(13), 9, pill_w - 10), pill, CENTER, INK);
		Rect2 grid = R(X(r) + 6, EY(pill) + 4, W(r) - 12, EY(r) - EY(pill) - 10);
		double head_h = px(11) + 10;
		GArray cols = ArmoredUnitData.armour_columns(unit);
		int lines = Math.Max(cols[0].AsStringArray().Length, 1);
		string notes = ArmoredUnitData.armour_rules_note(unit);
		double note_h = notes != "" ? (px(9) * 1.2) * notes.Split("\n").Length + 2 : 0.0;
		double col_w = (W(grid) - 4) / 3.0;
		string[] heads = { "FRONT", "SIDE", "TOP" };
		double cell_h = H(grid) - head_h - note_h;
		double line_h = cell_h / lines;
		int fs = Math.Min(lines < 2 ? px(16) : px(14), (int)(line_h * 0.92));
		for (int i = 0; i < 3; i++)
		{
			double x = X(grid) + i * (col_w + 2);
			_text(heads[i], bold, px(11), R(x, Y(grid), col_w, head_h), CENTER, WHITE);
			Rect2 cell = R(x, Y(grid) + head_h, col_w, cell_h);
			DrawRect(cell, CELL);
			string[] col = cols[i].AsStringArray();
			for (int j = 0; j < col.Length; j++)
			{
				string t = col[j];
				_text(t, bold, fit_size(t, bold, fs, 9, col_w - 4), R(x, Y(cell) + j * line_h, col_w, line_h), CENTER, INK);
			}
		}
		if (notes != "")
		{
			Rect2 nr = R(X(grid), EY(grid) - note_h + 2, W(grid), note_h - 2);
			string[] nl = notes.Split("\n");
			for (int j = 0; j < nl.Length; j++)
				_text(nl[j], bold, fit_size(nl[j], bold, px(9), 7, W(grid)), R(X(nr), Y(nr) + j * px(9) * 1.2,
						W(nr), px(9) * 1.2), CENTER, WHITE);
		}
	}

	/// <summary>The card window's movement table: nation-coloured headings over parchment cells.</summary>
	private void _movement(Rect2 r)
	{
		Font bold = font("bold");
		string[] heads = { "TACTICAL", "TERRAIN DASH", "CROSS COUNTRY DASH", "ROAD DASH", "CROSS" };
		string[] values = { CardView._move(unit.tactical), CardView._move(unit.terrain_dash), CardView._move(unit.cross_dash),
				CardView._move(unit.road_dash), CardView._stat(unit.cross_skill).ToUpperInvariant() };
		double[] widths = { 0.19, 0.19, 0.25, 0.19, 0.18 };
		Rect2 grid = _table_frame(r);
		double head_h = px(11) + 10;
		bool unlimited = unit.tactical == AUTO && unit.terrain_dash == AUTO && unit.cross_dash == AUTO && unit.road_dash == AUTO;
		double x = X(grid);
		double span_x = X(grid);
		for (int i = 0; i < 5; i++)
		{
			double w = (W(grid) - 8) * widths[i];
			_text(heads[i], bold, fit_size(heads[i], bold, px(11), 9, w - 6), R(x, Y(grid), w, head_h), CENTER, WHITE);
			if (!(i < 4 && unlimited))
			{
				Rect2 cell = R(x, Y(grid) + head_h, w, EY(grid) - Y(grid) - head_h);
				if (i == 4 && unlimited)
				{
					Rect2 span = R(span_x, Y(cell), x - 2 - span_x, H(cell));
					DrawRect(span, CELL);
					_text("UNLIMITED", bold, px(14), span, CENTER, INK);
				}
				DrawRect(cell, CELL);
				string v = values[i];
				_text(v, bold, fit_size(v, bold, px(14), 10, w - 8), cell, CENTER, INK);
			}
			x += w + 2;
		}
	}

	/// <summary>The card window's weapons table: headings (ROF HALTED / ROF MOVING on two lines), rows on parchment,
	/// every other row darker, notes in italic link blue.</summary>
	private void _weapons(Rect2 r)
	{
		Font bold = font("bold");
		Font italic = font("bold_italic");
		Rect2 grid = _table_frame(r);
		double[] widths = { 0.25, 0.13, 0.08, 0.08, 0.085, 0.085, 0.29 };
		string[] heads = { "WEAPON", "RANGE", "ROF\nHALTED", "ROF\nMOVING", "ANTI-\nTANK", "FIRE-\nPOWER", "NOTES" };
		double head_h = px(11) * 2.3 + 6;
		var xs = new List<double>();
		double x = X(grid);
		for (int i = 0; i < widths.Length; i++)
		{
			xs.Add(x);
			double w = (W(grid) - 12) * widths[i];
			_paragraph(heads[i], bold, px(11), R(x + 2, Y(grid), w - 4, head_h), CENTER, WHITE);
			x += w + 2;
		}
		xs.Add(x);
		var rows = unit.weapons;
		double body_top = Y(grid) + head_h;
		if (rows.Count == 0)
		{
			DrawRect(R(X(grid), body_top, W(grid), EY(grid) - body_top), CELL);
			_text("No weapons", italic, px(13), R(X(grid), body_top, W(grid), EY(grid) - body_top), CENTER, INK);
			return;
		}
		double avail = EY(grid) - body_top;
		double row_h = Math.Min(px(13) * 2.7, (avail - (rows.Count - 1) * 2) / rows.Count);
		double y = body_top;
		for (int wi = 0; wi < rows.Count; wi++)
		{
			WeaponData wpn = rows[wi];
			Color bg = wi % 2 == 1 ? ZEBRA : CELL;
			string[] cells = { wpn.weapon_name, UnitSheet._range_text(wpn), CardView._rof(wpn, false), CardView._rof(wpn, true),
					wpn.anti_tank > 0 ? wpn.anti_tank.ToString() : "-", CardView._stat(wpn.firepower), string.Join(", ", wpn.rules) };
			for (int ci = 0; ci < cells.Length; ci++)
			{
				double cx = xs[ci];
				double cw = xs[ci + 1] - cx - 2;
				string text = cells[ci];
				if ((wpn.salvo || wpn.artillery) && ci == 3)
					continue;
				if ((wpn.salvo || wpn.artillery) && ci == 2)
				{
					cw = xs[4] - cx - 2;
					text = text.ToUpperInvariant();
				}
				Rect2 cell = R(cx, y, cw, row_h);
				DrawRect(cell, bg);
				Font f = ci == 6 ? italic : bold;
				HorizontalAlignment align = ci == 0 || ci == 6 ? LEFT : CENTER;
				_paragraph(text, f, ci == 6 ? px(12) : px(13), cell.GrowIndividual(-5, -2, -5, -2), align, ci == 6 ? LINK : INK);
			}
			y += row_h + 2;
		}
		if (y - 2 < EY(grid))
			DrawRect(R(X(grid), y, W(grid), EY(grid) - y), CELL);
	}

	/// <summary>A table's frame: the nation colour behind inside a rounded border. Returns the area for the cells.</summary>
	private Rect2 _table_frame(Rect2 r)
	{
		_box(r, color, color, 2, px(8));
		return r.Grow(-4);
	}

	// ------------------------------------------------------------------ back

	private void _back_side(Rect2 r)
	{
		Rect2 left = RV(r.Position, V(W(r) * 0.44, H(r)));
		Rect2 right = R(EX(left) + 12, Y(r), EX(r) - EX(left) - 12, H(r));
		_options_box(left);
		_rules_box(right);
	}

	private void _options_box(Rect2 r)
	{
		_frame(r, px(10));
		Rect2 inner = r.Grow(-8);
		foreach (double scale in new[] { 1.0, 0.92, 0.85, 0.78, 0.7, 0.62, 0.55, 0.5 })
		{
			if (_options_content(inner, scale, true) <= EY(inner))
			{
				_options_content(inner, scale, false);
				return;
			}
		}
		_options_content(inner, 0.45, false);
	}

	/// <summary>The card window's options panel: the name, one framed row per size, then OPTIONS and "- upgrade  (price)"
	/// lines. Draws, or only measures (`measure`). Returns the bottom.</summary>
	private double _options_content(Rect2 r, double scale, bool measure)
	{
		Font bold = font("bold");
		Font regular = font("regular");
		double y = Y(r);
		int name_size = (int)(px(16) * scale);
		GArray name_lines = wrap_runs(new GArray { Run(unit.display_name.ToUpperInvariant(), bold, INK) }, W(r), name_size);
		if (!measure)
			_draw_lines(name_lines, R(X(r), y, W(r), 0), name_size, CENTER);
		y += name_lines.Count * name_size * 1.2 + 6 * scale;
		int text_size = (int)(px(13) * scale);
		int badge_text = (int)(px(12) * scale);
		double badge_w = 0.0;
		bool dyn = ArmyManager.Instance.use_dynamic_points;
		foreach (UnitOption o in unit.options)
		{
			string pts = Lang.Fill(Lang.T("%d POINTS"), o.cost(dyn));
			badge_w = Math.Max(badge_w, SW(bold, pts, badge_text) + 20);
		}
		foreach (UnitOption o in unit.options)
		{
			var lines = new List<string>();
			if (o.composition.Count == 0)
				lines.AddRange(o.label.Split(" + "));
			else
				foreach (Variant cv in o.composition)
				{
					GDict c = cv.AsGodotDictionary();
					int count = c.TryGetValue("count", out Variant n) ? (int)n.AsDouble() : 1;
					string nm = c.TryGetValue("name", out Variant nv) ? nv.AsString() : "";
					lines.Add($"{count}x {nm}");
				}
			double text_w = W(r) - badge_w - 22;
			GArray wrapped = wrap_runs(new GArray { Run(string.Join("\n", lines), bold, INK) }, text_w, text_size);
			double h = Math.Max(wrapped.Count * text_size * 1.2, badge_text * 1.6) + 10;
			if (!measure)
			{
				Rect2 row = R(X(r), y, W(r), h);
				_frame(row, px(7));
				_draw_lines(wrapped, R(X(row) + 8, Y(row) + 5, text_w, 0), text_size, LEFT);
				Rect2 badge = R(EX(row) - badge_w - 6, EY(row) - badge_text * 1.6 - 5, badge_w, badge_text * 1.6);
				_box(badge, color, CLEAR, 0, px(6));
				string pts = Lang.Fill(Lang.T("%d POINTS"), o.cost(dyn));
				_text(pts, bold, badge_text, badge, CENTER, WHITE);
			}
			y += h + 5 * scale;
		}
		if (unit.upgrades.Count > 0)
		{
			int head = (int)(px(14) * scale);
			int small = (int)(px(12) * scale);
			y += 3 * scale;
			if (!measure)
				_text("OPTIONS", bold, head, R(X(r), y, W(r), head * 1.2), LEFT, INK);
			y += head * 1.3;
			for (int i = 0; i < unit.upgrades.Count; i++)
			{
				GDict up = unit.upgrades[i].AsGodotDictionary();
				string text = $"- {(up.TryGetValue("text", out Variant tv) ? tv.AsString() : "")}  ({unit.upgrade_price_text(i)})";
				GArray wl = wrap_runs(new GArray { Run(text, regular, INK) }, W(r), small);
				if (!measure)
					_draw_lines(wl, R(X(r), y, W(r), 0), small, LEFT);
				y += wl.Count * small * 1.2 + 3 * scale;
			}
		}
		return y;
	}

	/// <summary>SPECIAL RULES: a framed parchment box with a nation-coloured title strip; each rule's name in bold italic
	/// (link blue), then its text.</summary>
	private void _rules_box(Rect2 r)
	{
		Font bold = font("bold");
		_frame(r, px(10));
		Rect2 head = RV(r.Position + new Vector2(5, 5), V(W(r) - 10, px(14) + 10));
		_box(head, color, CLEAR, 0, px(7));
		_text("SPECIAL RULES", bold, px(14), head, CENTER, WHITE);
		GArray names = card_rules(unit);
		Rect2 inner = R(X(r) + 10, EY(head) + 8, W(r) - 20, EY(r) - EY(head) - 16);
		if (names.Count == 0)
		{
			_text("No special rules.", font("italic"), px(13), inner, CENTER, INK);
			return;
		}
		foreach (bool shortText in new[] { false, true })
		{
			List<GArray> paragraphs = _rule_paragraphs(names, shortText);
			for (int s = px(13); s > 10; s--)
			{
				if (_paragraphs_height(paragraphs, W(inner), s) <= H(inner))
				{
					_draw_paragraphs(paragraphs, inner, s, false);
					return;
				}
			}
		}
		_draw_paragraphs(_rule_paragraphs(names, true), inner, 11, true);
	}

	/// <summary>The rules printed on the back: the card's rules and its weapons' rules, each once, sorted. An aircraft also
	/// gets the rule of its unit type ("Strike Aircraft Unit" -> Strike Aircraft) when there is one.</summary>
	public static GArray card_rules(UnitData u)
	{
		var seen = new List<string>();
		void see(string s)
		{
			if (!seen.Contains(s))
				seen.Add(s);
		}
		string type_rule = GdPath.Strip(u.unit_type.EndsWith(" Unit") ? u.unit_type[..^5] : u.unit_type);
		if (u.category == AIR && type_rule != "" && RulesDB.has(type_rule, u.nation))
			see(type_rule);
		foreach (string r in u.special_rules)
			see(r);
		foreach (WeaponData w in u.weapons)
			foreach (string r in w.rules)
				see(r);
		GdSort.SortCustom(seen, (a, b) => GdMath.NaturalNoCaseCompare(a, b) < 0);
		var outA = new GArray();
		foreach (string s in seen)
			outA.Add(s);
		return outA;
	}

	/// <summary>[[runs]] per rule: the name in bold italic, then the text (the first sentence when `short`).</summary>
	private List<GArray> _rule_paragraphs(GArray names, bool shortText)
	{
		var outL = new List<GArray>();
		foreach (Variant nv in names)
		{
			string n = nv.AsString();
			string text = RulesDB.card_text(n, unit.nation).Replace("\n", " ");
			if (shortText)
				text = first_sentence(text);
			var runs = new GArray { Run(n + ":", font("bold_italic"), LINK) };
			if (text != "")
				runs.Add(Run(" " + text, font("regular"), INK));
			outL.Add(runs);
		}
		return outL;
	}

	/// <summary>Width of runs on one line at size `s`.</summary>
	public static double _runs_width(GArray runs, int s)
	{
		double w = 0.0;
		foreach (Variant rv in runs)
		{
			GArray run = rv.AsGodotArray();
			w += SW(run[1].As<Font>(), run[0].AsString(), s);
		}
		return w;
	}

	/// <summary>A parchment box with a nation-coloured frame (the card window's UIUtil.paper_frame).</summary>
	private void _frame(Rect2 r, int radius) => _box(r, CELL, color, 2, radius);

	public static string first_sentence(string text)
	{
		int at = text.IndexOf(". ", StringComparison.Ordinal);
		return at > 0 ? text.Substring(0, at + 1) : text;
	}

	private double _paragraphs_height(List<GArray> paragraphs, double width, int s)
	{
		double h = 0.0;
		foreach (GArray p in paragraphs)
			h += wrap_runs(p, width, s).Count * s * 1.2 + s * 0.35;
		return h;
	}

	private void _draw_paragraphs(List<GArray> paragraphs, Rect2 r, int s, bool clip)
	{
		double y = Y(r);
		foreach (GArray p in paragraphs)
		{
			GArray lines = wrap_runs(p, W(r), s);
			if (clip)
			{
				int room = (int)((EY(r) - y) / (s * 1.2));
				if (room <= 0)
					return;
				lines = lines.Slice(0, room);
			}
			_draw_lines(lines, R(X(r), y, W(r), 0), s, LEFT);
			y += lines.Count * s * 1.2 + s * 0.35;
		}
	}

	// ------------------------------------------------------------------ text

	/// <summary>The biggest size from `max_size` down to `min_size` at which `text` fits `width` on one line.</summary>
	public static int fit_size(string text, Font f, int max_size, int min_size, double width)
	{
		for (int s = max_size; s > min_size - 1; s--)
			if (SW(f, text, s) <= width)
				return s;
		return min_size;
	}

	/// <summary>Splits a title in two lines of about the same width.</summary>
	public static string[] two_lines(string text, Font f, double _width)
	{
		string[] words = text.Split(" ", StringSplitOptions.RemoveEmptyEntries);
		if (words.Length < 2)
			return new[] { text, "" };
		int best = 1;
		double best_diff = double.PositiveInfinity;
		for (int i = 1; i < words.Length; i++)
		{
			double a = SW(f, string.Join(" ", words[..i]), 20);
			double b = SW(f, string.Join(" ", words[i..]), 20);
			if (Math.Abs(a - b) < best_diff)
			{
				best_diff = Math.Abs(a - b);
				best = i;
			}
		}
		return new[] { string.Join(" ", words[..best]), string.Join(" ", words[best..]) };
	}

	/// <summary>Word-wraps runs of text ([[text, font, colour], ...]) to `width` at size `s`. "\n" starts a new line.
	/// Returns lines; each line is an Array of [x, word, font, colour].</summary>
	public static GArray wrap_runs(GArray runs, double width, int s)
	{
		var lines = new GArray();
		var line = new GArray();
		double x = 0.0;
		foreach (Variant rv in runs)
		{
			GArray run = rv.AsGodotArray();
			var f = run[1].As<Font>();
			double space = SW(f, " ", s);
			string[] hard = run[0].AsString().Split("\n");
			for (int hi = 0; hi < hard.Length; hi++)
			{
				if (hi > 0)
				{
					lines.Add(line);
					line = new GArray();
					x = 0.0;
				}
				string piece = hard[hi];
				bool lead = piece.StartsWith(" ");
				string[] words = piece.Split(" ", StringSplitOptions.RemoveEmptyEntries);
				for (int wi = 0; wi < words.Length; wi++)
				{
					string word = words[wi];
					double ww = SW(f, word, s);
					double gap = x > 0.0 && (wi > 0 || lead) ? space : 0.0;
					if (x > 0.0 && x + gap + ww > width)
					{
						lines.Add(line);
						line = new GArray();
						x = 0.0;
						gap = 0.0;
					}
					line.Add(new GArray { x + gap, word, f, run[2] });
					x += gap + ww;
				}
			}
		}
		if (line.Count > 0 || lines.Count == 0)
			lines.Add(line);
		return lines;
	}

	private void _draw_lines(GArray lines, Rect2 r, int s, HorizontalAlignment align)
	{
		double y = Y(r);
		foreach (Variant lv in lines)
		{
			GArray line = lv.AsGodotArray();
			double shift = 0.0;
			if (align != LEFT && line.Count > 0)
			{
				GArray last = line[line.Count - 1].AsGodotArray();
				double w = last[0].AsDouble() + SW(last[2].As<Font>(), last[1].AsString(), s);
				shift = (W(r) - w) / (align == CENTER ? 2.0 : 1.0);
			}
			foreach (Variant iv in line)
			{
				GArray item = iv.AsGodotArray();
				var f = item[2].As<Font>();
				DrawString(f, V(X(r) + shift + item[0].AsDouble(), y + f.GetAscent(s)), item[1].AsString(),
						LEFT, -1, s, item[3].AsColor());
			}
			y += s * 1.2;
		}
	}

	/// <summary>A plain text wrapped inside `r` (shrunk until it fits), centred vertically.</summary>
	private void _paragraph(string text, Font f, int max_size, Rect2 r, HorizontalAlignment align, Color c)
	{
		int s = max_size;
		GArray lines = wrap_runs(new GArray { Run(text, f, c) }, W(r), s);
		while (s > 9 && (lines.Count * s * 1.2 > H(r) || _too_wide(lines, s, W(r))))
		{
			s -= 1;
			lines = wrap_runs(new GArray { Run(text, f, c) }, W(r), s);
		}
		double h = lines.Count * s * 1.2;
		_draw_lines(lines, R(X(r), Y(r) + (H(r) - h) / 2.0, W(r), 0), s, align);
	}

	/// <summary>A single word wider than the cell.</summary>
	public static bool _too_wide(GArray lines, int s, double width)
	{
		foreach (Variant lv in lines)
			foreach (Variant iv in lv.AsGodotArray())
			{
				GArray item = iv.AsGodotArray();
				if (item[0].AsDouble() + SW(item[2].As<Font>(), item[1].AsString(), s) > width + 0.5)
					return true;
			}
		return false;
	}

	/// <summary>One line of text in `r`, centred vertically.</summary>
	private void _text(string text, Font f, int s, Rect2 r, HorizontalAlignment align, Color c)
	{
		double y = Y(r) + (H(r) + (double)f.GetAscent(s) - f.GetDescent(s)) / 2.0;
		DrawString(f, V(X(r), y), text, align, r.Size.X, s, c);
	}

	// ------------------------------------------------------------------ shapes and pictures

	private void _box(Rect2 r, Color fill, Color border, int border_w, int radius)
	{
		var sb = new StyleBoxFlat();
		sb.BgColor = fill;
		sb.BorderColor = border;
		sb.SetBorderWidthAll(border_w);
		sb.SetCornerRadiusAll(radius);
		sb.AntiAliasing = true;
		DrawStyleBox(sb, r);
	}

	/// <summary>The picture fills `r`, cut to its shape.</summary>
	private void _cover(Texture2D tex, Rect2 r, Color tint)
	{
		Vector2 ts = tex.GetSize();
		double k = Math.Max(W(r) / ts.X, H(r) / ts.Y);
		Vector2 src_size = r.Size / (float)k;
		DrawTextureRectRegion(tex, r, RV((ts - src_size) / 2.0f, src_size), tint);
	}

	/// <summary>The picture as big as fits inside `r`, centred.</summary>
	private void _contain(Texture2D tex, Rect2 r)
	{
		Vector2 ts = tex.GetSize();
		double k = Math.Min(W(r) / ts.X, H(r) / ts.Y);
		Vector2 s = ts * (float)k;
		DrawTextureRect(tex, RV(r.Position + (r.Size - s) / 2.0f, s), false);
	}
}
