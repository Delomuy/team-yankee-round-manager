using System;
using System.Collections.Generic;
using Godot;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// One unit drawn like a real card: nation-coloured title strip, picture, type line and key stats.
/// Members keep the GDScript names: GDScript screens (army editor, formations) and the smoke test use them.
/// </summary>
[GlobalClass]
public partial class CardTile : PanelContainer
{
	[Signal] public delegate void clickedEventHandler(UnitData unit);
	[Signal] public delegate void activatedEventHandler(UnitData unit);      // double click
	[Signal] public delegate void right_clickedEventHandler(UnitData unit);

	private const int AUTO = -1;                                            // UnitDefs.AUTO

	public UnitData unit;
	private Color _nationColor = new(0.4f, 0.4f, 0.4f);
	private bool _selected;
	private TextureRect _img;
	private PanelContainer _holder;
	private TextureRect _paperBg;
	private StyleBoxFlat _holderFlat;          // the coloured placeholder background (used while there is no picture)
	private Label _placeholder;
	private Label _footer;
	private string _footerOverride = "";
	private PanelContainer _countBadge;
	private Label _countLbl;
	private PanelContainer _removeBadge;
	private Label _removeLbl;
	/// <summary>Set to {"kind": ..., ...} to make the card draggable (see DropZone). Empty = not draggable.</summary>
	public GDict drag_payload = new();

	private static readonly Dictionary<string, string> NationColours = new()
	{
		["American"] = "#396826",      // the green of the web card page
		["Soviet"] = "#9a2f2f",
		["British"] = "#6a4a8a",
		["WestGerman"] = "#7a7a40",
		["EastGerman"] = "#3f7a4a",
		["Belgian"] = "#a0802a",
		["Israeli"] = "#2f7a9a",
		["Swedish"] = "#3a6fb0",
		["ANZAC"] = "#8a6a3a",
		["Canadian"] = "#a33a3a",
		["Cuban"] = "#3a5a9a",
		["Czechoslovak"] = "#4a6a8a",
		["Danish"] = "#b04a4a",
		["Finnish"] = "#5a7a9a",
		["Iraqi"] = "#7a6a4a",
		["Iranian"] = "#3a7a5a",
		["Dutch"] = "#c0702a",
		["Norwegian"] = "#8a3a4a",
		["Polish"] = "#9a4a5a",
		["Syrian"] = "#6a5a4a",
	};

	public static Color nation_color_for(string nation)
	{
		if (NationColours.TryGetValue(nation, out string html))
			return Color.FromHtml(html);
		GDict added = NationDB.color(nation);     // a nation added in the program
		if (added["ok"].AsBool())
			return added["color"].AsColor();
		return Color.FromHsv((float)(StringHash(nation) % 360 / 360.0), 0.45f, 0.55f);
	}

	/// <summary>GDScript String.hash() (djb2 over the characters; never negative).</summary>
	private static long StringHash(string s)
	{
		uint h = 5381;
		for (int i = 0; i < s.Length; i++)
		{
			int c = char.ConvertToUtf32(s, i);
			if (char.IsSurrogatePair(s, i))
				i++;
			h = (h << 5) + h + (uint)c;
		}
		return h;
	}

	public static string _cm(int v) => v == AUTO ? "unl." : Math.Max(v, 0).ToString();

	public static string _plus(int v)
	{
		if (v == AUTO)
			return "Auto";
		return v <= 0 ? "-" : v + "+";
	}

	public void setup(UnitData u, Vector2 p_size)
	{
		unit = u;
		CustomMinimumSize = p_size;
		SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
		MouseFilter = MouseFilterEnum.Pass;          // lets drops and the mouse wheel reach the container behind
		SizeFlagsVertical = SizeFlags.ShrinkBegin;
		MouseDefaultCursorShape = CursorShape.PointingHand;
		_nationColor = nation_color_for(u.nation);
		ApplyStyle();

		bool compact = p_size.X < 200.0;
		int fs = compact ? 10 : 11;
		double innerW = p_size.X - 22.0;
		VBoxContainer box = UIUtil.vbox(4);
		AddChild(box);

		// ---- title strip
		var strip = new PanelContainer();
		var sb = new StyleBoxFlat { BgColor = _nationColor };
		sb.SetCornerRadiusAll(5);
		sb.ContentMarginLeft = 6;
		sb.ContentMarginRight = 6;
		sb.ContentMarginTop = 3;
		sb.ContentMarginBottom = 3;
		strip.AddThemeStyleboxOverride("panel", sb);
		VBoxContainer tbox = UIUtil.vbox(0);
		Texture2D icon = PrintAssets.emblem_icon(u.nation, 56);       // the nation's emblem left of the name
		Texture2D hqIcon = u.is_hq() ? PrintAssets.hq_icon(56) : null;  // HQ cards: the HQ emblem right of the name
		double iconW = 0.0;
		double oneW = compact ? 32.0 : 34.0;
		if (icon != null)
			iconW += oneW;
		if (hqIcon != null)
			iconW += oneW;
		var nameLbl = new Label
		{
			Text = u.display_name,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MaxLinesVisible = 2,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
		};
		nameLbl.AddThemeFontSizeOverride("font_size", 13);
		nameLbl.AddThemeColorOverride("font_color", new Color(1, 1, 1));
		nameLbl.CustomMinimumSize = new Vector2((float)(innerW - 14.0 - iconW), 36);
		tbox.AddChild(nameLbl);
		var idLbl = new Label { Text = $"{u.id}  -  {RulesDB.nation_label(u.nation)}" };
		idLbl.AddThemeFontSizeOverride("font_size", 10);
		idLbl.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.75f));
		idLbl.ClipText = true;
		idLbl.CustomMinimumSize = new Vector2((float)(innerW - 14.0 - iconW), 14);
		tbox.AddChild(idLbl);
		if (icon != null || hqIcon != null)
		{
			HBoxContainer row = UIUtil.hbox(4);
			row.MouseFilter = MouseFilterEnum.Pass;
			if (icon != null)
				row.AddChild(UIUtil.emblem_rect(icon, oneW - 4.0));
			row.AddChild(tbox);
			if (hqIcon != null)
				row.AddChild(UIUtil.emblem_rect(hqIcon, oneW - 4.0));
			strip.AddChild(row);
		}
		else
		{
			strip.AddChild(tbox);
		}
		box.AddChild(strip);

		// ---- picture (or a coloured placeholder)
		var holder = new PanelContainer();
		var hb = new StyleBoxFlat { BgColor = UIUtil.CATEGORY_COLORS[Math.Clamp(u.category, 0, 2)] };
		hb.SetCornerRadiusAll(4);
		holder.AddThemeStyleboxOverride("panel", hb);
		_holder = holder;
		_holderFlat = hb;
		holder.CustomMinimumSize = new Vector2((float)innerW, (int)(p_size.Y * 0.37));
		holder.ClipContents = true;
		if (Paper.texture() != null)                                  // parchment behind a picture (shown only when there is one)
		{
			_paperBg = new TextureRect
			{
				Texture = Paper.texture(),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				MouseFilter = MouseFilterEnum.Ignore,
				Visible = false,
			};
			UIUtil.round_texture(_paperBg, 4.0);
			holder.AddChild(_paperBg);
		}
		_img = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			ClipContents = true,
		};
		UIUtil.round_texture(_img, 4.0);
		holder.AddChild(_img);
		_placeholder = new Label
		{
			Text = u.category_name().ToUpper(),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		_placeholder.AddThemeFontSizeOverride("font_size", 20);
		_placeholder.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.28f));
		holder.AddChild(_placeholder);
		box.AddChild(holder);

		// ---- type line
		string kind = u.unit_type;
		if (u.special_rules.Length > 0)
			kind += ", " + string.Join(", ", u.special_rules);
		box.AddChild(Small(kind, fs, new Color(0.32f, 0.27f, 0.12f), innerW));

		// ---- stats
		string move = "Move unlimited";
		if (u.tactical != AUTO)
			move = Lang.Fill(Lang.T("Move %s/%s/%s/%scm"), _cm(u.tactical), _cm(u.terrain_dash), _cm(u.cross_dash), _cm(u.road_dash));
		box.AddChild(Small(move, fs, new Color(0.12f, 0.12f, 0.12f), innerW));
		string prot;
		if (u is ArmoredUnitData && !u.unit_type.ToLower().Contains("unarmoured"))
		{
			var ratings = new List<string>();          // "18/8/2 or 19/8/2" for a card with two armour types
			foreach (Variant rv in ArmoredUnitData.armour_rows(u))
			{
				GDict row = rv.AsGodotDictionary();
				ratings.Add($"{row["front"].AsInt64()}/{row["side"].AsInt64()}/{row["top"].AsInt64()}");
			}
			prot = Lang.Fill(Lang.T("Armour %s"), string.Join(Lang.T(" or "), ratings));
		}
		else
		{
			prot = Lang.Fill(Lang.T("Save %s"), _plus(u.save));
		}
		box.AddChild(Small(Lang.Fill(Lang.T("%s   Hit on %s"), prot, _plus(u.is_hit_on)), fs, new Color(0.12f, 0.12f, 0.12f), innerW));
		box.AddChild(Small(Lang.Fill(Lang.T("Skill %s  Courage %s  Cross %s"), _plus(u.skill), _plus(u.courage), _plus(u.cross_skill)), fs,
				new Color(0.12f, 0.12f, 0.12f), innerW));

		// ---- footer
		_footer = Small("", fs, new Color(0.50f, 0.30f, 0.0f), innerW);
		box.AddChild(_footer);

		TooltipText = Tooltip();
		AddBadges();
		IgnoreMouse(this);
		refresh_points();
		refresh_image();
	}

	// ------------------------------------------------------------------ badges (army list)

	private void AddBadges()
	{
		var overlay = new Control { MouseFilter = MouseFilterEnum.Ignore };   // fills the tile; the two circles are anchored in its corners
		AddChild(overlay);
		_countBadge = Circle(new Color(0.03f, 0.03f, 0.03f), true);
		_countLbl = _countBadge.GetChild<Label>(0);
		overlay.AddChild(_countBadge);
		_removeBadge = Circle(new Color(0.80f, 0.08f, 0.08f), false);
		_removeLbl = _removeBadge.GetChild<Label>(0);
		overlay.AddChild(_removeBadge);
	}

	private static PanelContainer Circle(Color bg, bool right)
	{
		var p = new PanelContainer();
		p.AddThemeStyleboxOverride("panel", AppTheme.box(bg, Colors.White, 2, 16, 4, 0));
		p.CustomMinimumSize = new Vector2(32, 32);
		p.Visible = false;
		p.MouseFilter = MouseFilterEnum.Ignore;
		Label l = UIUtil.bold_label("", 14, Colors.White, HorizontalAlignment.Center);
		l.VerticalAlignment = VerticalAlignment.Center;
		p.AddChild(l);
		if (right)                                            // top right corner
		{
			p.AnchorLeft = 1.0f;
			p.AnchorRight = 1.0f;
			p.OffsetLeft = -38.0f;
			p.OffsetRight = -6.0f;
			p.GrowHorizontal = GrowDirection.Begin;
		}
		else                                                  // top left corner
		{
			p.OffsetLeft = 6.0f;
			p.OffsetRight = 38.0f;
		}
		p.OffsetTop = 6.0f;
		p.OffsetBottom = 38.0f;
		return p;
	}

	/// <summary>"x3" in a black circle at the top right (shown from 2 copies up): the same card bought several times.</summary>
	public void set_count(int n)
	{
		_countLbl.Text = "x" + n;
		_countBadge.Visible = n >= 2;
	}

	/// <summary>Red circle at the top left with the number of copies marked for removal (hidden at 0).</summary>
	public void set_remove_count(int k)
	{
		_removeLbl.Text = k.ToString();
		_removeBadge.Visible = k > 0;
	}

	/// <summary>Replaces the "from N pts" line (used by the army list to show the size that was bought).</summary>
	public void set_footer(string text, string extra_tooltip)
	{
		_footerOverride = text;
		_footer.Text = text;
		if (extra_tooltip != "")
			TooltipText = Tooltip() + "\n" + extra_tooltip;
	}

	public override Variant _GetDragData(Vector2 atPosition)
	{
		if (drag_payload.Count == 0)
			return default;
		var copy = new CardTile();                       // the whole card follows the mouse, slightly see-through
		copy.setup(unit, CustomMinimumSize);
		copy.MouseFilter = MouseFilterEnum.Ignore;
		copy.Modulate = new Color(1, 1, 1, 0.85f);
		copy.Position = -CustomMinimumSize * 0.5f;
		var preview = new Control();
		preview.AddChild(copy);
		SetDragPreview(preview);
		return drag_payload;
	}

	private static Label Small(string text, int fontSize, Color color, double width)
	{
		var l = new Label { Text = text };
		l.AddThemeFontSizeOverride("font_size", fontSize);
		l.AddThemeColorOverride("font_color", color);
		l.ClipText = true;
		l.CustomMinimumSize = new Vector2((float)width, 0);
		return l;
	}

	private string Tooltip()
	{
		string t = $"{unit.display_name} ({unit.id})\n{unit.unit_type}";
		foreach (WeaponData w in unit.weapons)
			t += Lang.Fill(Lang.T("\n- %s  AT %d  FP %s"), w.weapon_name, w.anti_tank, _plus(w.firepower));
		return t;
	}

	private static void IgnoreMouse(Node n)
	{
		foreach (Node c in n.GetChildren())
		{
			if (c is Control ctl)
				ctl.MouseFilter = MouseFilterEnum.Ignore;
			IgnoreMouse(c);
		}
	}

	private void ApplyStyle()
	{
		var s = new StyleBoxFlat { BgColor = new Color(0.96f, 0.94f, 0.89f) };
		int w = _selected ? 4 : 2;
		s.SetBorderWidthAll(w);
		s.BorderColor = _selected ? new Color(1.0f, 0.85f, 0.3f) : _nationColor;
		s.SetCornerRadiusAll(9);
		s.ContentMarginLeft = 8;
		s.ContentMarginRight = 8;
		s.ContentMarginTop = 6;
		s.ContentMarginBottom = 6;
		AddThemeStyleboxOverride("panel", s);
	}

	/// <summary>Gold outline: the card is chosen (card selector highlight, a filled formation slot).</summary>
	public void set_selected(bool on)
	{
		_selected = on;
		ApplyStyle();
	}

	/// <summary>Greyed out: the card cannot be taken now (exclusive with a chosen card, limit reached ...). `reason` heads
	/// the tooltip. The card still receives clicks; the screen decides what a click does.</summary>
	public void set_greyed(bool on, string reason)
	{
		Modulate = on ? new Color(0.55f, 0.55f, 0.55f, 0.65f) : Colors.White;
		TooltipText = (on && reason != "" ? Lang.Fill(Lang.T("NOT AVAILABLE: %s\n\n"), reason) : "") + Tooltip();
	}

	/// <summary>Shows the card's picture. The file is read on a worker thread the first time (the placeholder shows until
	/// then), so building hundreds of tiles does not wait for hundreds of pictures.</summary>
	public void refresh_image() => CardImages.request_thumbnail(unit.id.ToString(), new Callable(this, MethodName._show_image));

	public void _show_image(Texture2D tex)
	{
		if (!IsInstanceValid(_img))
			return;
		_img.Texture = tex;
		_placeholder.Visible = tex == null;
		UIUtil.fit_round_texture(_img);
		if (_paperBg != null)
			_paperBg.Visible = tex != null;
	}

	/// <summary>Points text follows the standard / dynamic points switch.</summary>
	public void refresh_points()
	{
		if (_footerOverride != "")
			return;
		int bestAt = 0;
		foreach (WeaponData w in unit.weapons)
			bestAt = Math.Max(bestAt, w.anti_tank);
		string pts = unit.is_attachment ? "attachment" : Lang.Fill(Lang.T("from %d pts"), unit.min_points(ArmyManager.Instance.use_dynamic_points));
		_footer.Text = bestAt <= 0 ? pts : Lang.Fill(Lang.T("%s  |  best AT %d"), pts, bestAt);
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton mb || !mb.Pressed)
			return;
		if (mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.DoubleClick)
				EmitSignal(SignalName.activated, unit);
			else
				EmitSignal(SignalName.clicked, unit);
		}
		else if (mb.ButtonIndex == MouseButton.Right)
		{
			EmitSignal(SignalName.right_clicked, unit);
		}
	}
}
