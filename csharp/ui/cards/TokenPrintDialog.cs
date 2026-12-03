using System;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "3D print tokens" (Import, export and print, ExportDialog): the game tokens (TokenDesigns) shown as they will be
/// printed, a tick box and a number of copies for each, size / thickness / colour depth / which face lies on the plate,
/// the filament colours, and *Save files...*, which asks for a folder and writes the Bambu Studio 3MF, two STL files
/// per token and a how-to text there (TokenMesh.export_files). The pictures are built like the files (size, emblem,
/// filaments) and drawn at one mm scale in the chosen colours, as printed (TokenPreview / TokenRaster); a click opens
/// one large (TokenViewDialog).
/// Layout: scenes/token_print_dialog.tscn (make()); one scenes/token_card.tscn per token and one
/// scenes/token_filament_row.tscn per colour of the Leader's emblem are added by code. CARD_SIDE for GDScript:
/// CardDefs.TOKEN_CARD_SIDE.
/// </summary>
[GlobalClass]
public partial class TokenPrintDialog : AcceptDialog
{
	public const double CARD_SIDE = 150.0;
	private const double PX_PER_MM = 4.3;            // card pictures at 100 %: the widest token (Gone to Ground, 33.6 mm) fills a card

	public GDict _checks = new();       // token id -> CheckBox
	public GDict _counts = new();       // token id -> SpinBox
	public SpinBox _scale;
	public SpinBox _thickness;
	public SpinBox _depth;
	public CheckBox _face_down;
	public Label _summary;
	public Label _status;
	// Leader token: emblem of a nation, reduced to colours, each colour on a filament (1..4)
	public GDict _previews = new();     // token id -> TokenPreview
	public OptionButton _emblem_opt;
	public GArray _emblem_nations = new();    // item index - 1 -> nation
	public Image _emblem_img;
	public GArray _emblem_filaments = new();
	public VBoxContainer _emblem_rows;
	public GDict _size_labels = new();  // token id -> Label (mm)
	public GDict _pickers = new();       // filament 1..4 -> ColorPickerButton
	public OptionButton _background_opt;  // Red / Blue / Own colour (= whatever picker 1 holds)
	private static readonly Color[] BACKGROUNDS = { TokenEmblem.BACKGROUND_COLOUR, TokenEmblem.BLUE_BACKGROUND };
	public Timer _refresh_timer;

	private static PackedScene TOKEN_CARD => GD.Load<PackedScene>("res://scenes/token_card.tscn");
	private static PackedScene FILAMENT_ROW => GD.Load<PackedScene>("res://scenes/token_filament_row.tscn");

	public static TokenPrintDialog open(Node host)
	{
		TokenPrintDialog d = make();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d._build();
		d.PopupCentered();
		UIUtil.settle_popup(d);
		return d;
	}

	/// <summary>The window (scenes/token_print_dialog.tscn); _build() adds the token cards and draws them.</summary>
	public static TokenPrintDialog make() => GD.Load<PackedScene>("res://scenes/token_print_dialog.tscn").Instantiate<TokenPrintDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_scale = GetNode<SpinBox>("%Scale");
		_thickness = GetNode<SpinBox>("%Thickness");
		_depth = GetNode<SpinBox>("%Depth");
		_face_down = GetNode<CheckBox>("%FaceDown");
		_background_opt = GetNode<OptionButton>("%Background");
		_summary = GetNode<Label>("%Summary");
		_status = GetNode<Label>("%Status");
		_refresh_timer = GetNode<Timer>("%RefreshTimer");
	}

	public void _build()
	{
		Title = Lang.t("3D print tokens");
		OkButtonText = Lang.t("Save files...");
		Confirmed += _choose_dir;
		AddCancelButton(Lang.t("Close"));
		Canceled += QueueFree;
		AddButton(Lang.t("Tick all"), false, "all");
		AddButton(Lang.t("Untick all"), false, "none");
		CustomAction += _on_action;

		var flow = GetNode<HFlowContainer>("%Tokens");
		foreach (Variant t in TokenDesigns.TOKENS)
			flow.AddChild(_token_card(t.AsGodotDictionary()));
		_thickness.Value = TokenMesh.THICKNESS;
		_depth.Value = TokenMesh.COLOUR_DEPTH;
		_background_opt.ItemSelected += i =>
		{
			if (i < BACKGROUNDS.Length)
			{
				_pickers[1].As<ColorPickerButton>().Color = BACKGROUNDS[(int)i];
				_queue_refresh();
			}
		};
		GDict defaults = TokenPreview.default_colours(new GDict());
		for (int fil = 1; fil <= TokenEmblem.MAX_FILAMENTS; fil++)
		{
			int f = fil;
			var pick = GetNode<ColorPickerButton>("%Filament" + f);
			pick.Color = defaults[f].AsColor();
			pick.TooltipText = Lang.Fill(Lang.t("Colour of filament %d (for the pictures and the how-to text)"), f);
			pick.ColorChanged += c =>
			{
				if (f == 1)
				{
					int at = Array.IndexOf(BACKGROUNDS, pick.Color);
					_background_opt.Select(at >= 0 ? at : BACKGROUNDS.Length);
				}
				_queue_refresh();
			};
			_pickers[f] = pick;
		}
		_scale.ValueChanged += x => _queue_refresh();
		_refresh_timer.Timeout += () => refresh_previews(new GArray());
		_thickness.ValueChanged += x => _update_summary();
		_depth.ValueChanged += x => _update_summary();
		refresh_previews(new GArray());
		_update_summary();
	}

	/// <summary>One token's card (scenes/token_card.tscn): picture, size in mm, tick box, copies; the Leader's emblem controls.</summary>
	private Control _token_card(GDict t)
	{
		string id = t["id"].AsString();
		var card = TOKEN_CARD.Instantiate<Control>();
		var pic = card.GetNode<TokenPreview>("%Picture");
		pic.clicked += () => TokenViewDialog.open(this, Lang.t(t["name"].AsString()), pic.design, pic.colours);
		_previews[id] = pic;
		_size_labels[id] = card.GetNode("%SizeMm");
		var cb = card.GetNode<CheckBox>("%Tick");
		cb.Text = Lang.t(t["name"].AsString());
		cb.Toggled += on => _update_summary();
		var n = card.GetNode<SpinBox>("%Count");
		n.GetLineEdit().AddThemeConstantOverride("minimum_character_width", 2);
		n.Value = t["count"].AsInt32();
		n.ValueChanged += x => _update_summary();
		_checks[id] = cb;
		_counts[id] = n;
		if (id == "leader")
			_emblem_controls(card);
		return card;
	}

	/// <summary>Leader card: "Emblem" drop-down (none = a star, or any nation with an emblem) and a row per emblem colour.</summary>
	private void _emblem_controls(Control card)
	{
		card.GetNode<Control>("%EmblemRow").Visible = true;
		_emblem_opt = card.GetNode<OptionButton>("%Emblem");
		_emblem_nations = new GArray();
		foreach (string nation in UnitDatabase.Instance.get_nations())
		{
			if (PrintAssets.nation_emblem(nation) != null)
			{
				UIUtil.add_nation_item(_emblem_opt, nation, "");
				_emblem_nations.Add(nation);
			}
		}
		_emblem_opt.ItemSelected += i => set_emblem_nation(emblem_nation());
		_emblem_rows = card.GetNode<VBoxContainer>("%EmblemRows");
		_emblem_rows.Visible = true;
	}

	/// <summary>The nation whose emblem the Leader token shows ("" = none).</summary>
	public string emblem_nation()
	{
		int i = _emblem_opt != null ? _emblem_opt.Selected : 0;
		return i > 0 && i - 1 < _emblem_nations.Count ? _emblem_nations[i - 1].AsString() : "";
	}

	/// <summary>Puts a nation's emblem on the Leader token ("" = the star): colours found, filaments chosen, preview redrawn.</summary>
	public void set_emblem_nation(string nation)
	{
		if (_emblem_opt != null)
		{
			int idx = _emblem_nations.IndexOf(nation) + 1;
			if (_emblem_opt.Selected != idx)
				_emblem_opt.Select(idx);
		}
		_emblem_img = null;
		_emblem_filaments = new GArray();
		if (nation != "")
		{
			Texture2D tex = PrintAssets.nation_emblem(nation);
			if (tex != null)
			{
				_emblem_img = tex.GetImage();
				GDict cols = filament_colours();
				_emblem_filaments = TokenEmblem.default_filaments(TokenDesigns.leader_emblem(_emblem_img, 1.0), cols[1].AsColor(), cols[2].AsColor());
			}
		}
		_refresh_emblem();
	}

	private void _refresh_emblem()
	{
		if (_emblem_rows != null)
		{
			UIUtil.clear_children(_emblem_rows);
			if (_emblem_img != null)
			{
				GArray colours = TokenDesigns.leader_emblem(_emblem_img, 1.0)["colours"].AsGodotArray();
				for (int i = 0; i < colours.Count; i++)
				{
					int ci = i;
					var row = FILAMENT_ROW.Instantiate<Control>();      // scenes/token_filament_row.tscn
					var sw = row.GetNode<ColorRect>("%Swatch");
					sw.Color = colours[i].AsColor();
					sw.TooltipText = "#" + colours[i].AsColor().ToHtml(false);
					var opt = row.GetNode<OptionButton>("%Filament");
					for (int f = 1; f <= TokenEmblem.MAX_FILAMENTS; f++)
						opt.AddItem(Lang.Fill(Lang.t("Filament %d"), f) + (f == 1 ? Lang.t(" (background)") : f == 2 ? Lang.t(" (text)") : ""));
					opt.Select(_emblem_filaments[i].AsInt32() - 1);
					opt.TooltipText = opt.GetItemText(opt.Selected);
					opt.ItemSelected += sel =>
					{
						_emblem_filaments[ci] = sel + 1;
						_refresh_emblem();
					};
					_emblem_rows.AddChild(row);
				}
			}
		}
		if (_emblem_img != null && _pickers.Count > 0)
		{
			GDict fc = TokenEmblem.filament_colours(TokenDesigns.leader_emblem(_emblem_img, 1.0), _emblem_filaments);
			foreach (Variant fil in fc.Keys)
				if (fil.AsInt32() >= 3)
					_pickers[fil].As<ColorPickerButton>().Color = fc[fil].AsColor();
		}
		refresh_previews(new GArray { "leader" });
		_update_summary();
	}

	/// <summary>What TokenDesigns.design needs for the Leader token ({} = the star).</summary>
	public GDict leader_extra()
	{
		if (_emblem_img == null)
			return new GDict();
		return new GDict { { "emblem", _emblem_img }, { "filaments", _emblem_filaments.Duplicate() } };
	}

	/// <summary>The filament colours chosen in the window: {1..4: Color}.</summary>
	public GDict filament_colours()
	{
		GDict res = TokenPreview.default_colours(new GDict());
		foreach (Variant fil in _pickers.Keys)
			res[fil] = _pickers[fil].As<ColorPickerButton>().Color;
		return res;
	}

	private void _queue_refresh()
	{
		if (_refresh_timer != null && _refresh_timer.IsInsideTree())
			_refresh_timer.Start();
		else
			refresh_previews(new GArray());
	}

	/// <summary>Rebuilds the pictures (all, or the tokens in ids) like the files: the window's size and emblem, one mm
	/// scale for every card, the chosen colours. (GDScript default was ids [].)</summary>
	public void refresh_previews(GArray ids)
	{
		double scale = _scale != null ? _scale.Value / 100.0 : 1.0;
		double px = Math.Min(PX_PER_MM, PX_PER_MM / scale);
		GDict cols = filament_colours();
		foreach (Variant tv in TokenDesigns.TOKENS)
		{
			string id = tv.AsGodotDictionary()["id"].AsString();
			if (!_previews.ContainsKey(id) || (ids.Count > 0 && !ids.Contains(id)))
				continue;
			var pic = _previews[id].As<TokenPreview>();
			pic.px_per_mm = px;
			pic.show_design(TokenDesigns.design(id, scale, id == "leader" ? leader_extra() : new GDict()), cols);
			Vector2 mm = pic.size_mm();
			_size_labels[id].As<Label>().Text = Lang.Fill("%.0f x %.0f mm", mm.X, mm.Y);
		}
	}

	/// <summary>The ticked tokens and their copies: [{"id", "copies"}].</summary>
	public GArray picks()
	{
		var res = new GArray();
		foreach (Variant tv in TokenDesigns.TOKENS)
		{
			string id = tv.AsGodotDictionary()["id"].AsString();
			if (_checks[id].As<CheckBox>().ButtonPressed)
				res.Add(new GDict { { "id", id }, { "copies", (int)_counts[id].As<SpinBox>().Value } });
		}
		return res;
	}

	public GDict options() => new()
	{
		{ "scale", _scale.Value / 100.0 }, { "thickness", _thickness.Value }, { "depth", Math.Min(_depth.Value, _thickness.Value - 0.1) },
		{ "face_down", _face_down.ButtonPressed }, { "extra", new GDict { { "leader", leader_extra() } } },
		{ "colours", filament_colours() },
	};

	private void _update_summary()
	{
		if (_summary == null)
			return;
		int n = 0;
		bool leader = false;
		foreach (Variant pv in picks())
		{
			GDict p = pv.AsGodotDictionary();
			n += p["copies"].AsInt32();
			leader = leader || p["id"].AsString() == "leader";
		}
		int filaments = 2;
		if (leader)
			foreach (Variant f in _emblem_filaments)
				filaments = Math.Max(filaments, f.AsInt32());
		double depth = Math.Min(_depth.Value, _thickness.Value - 0.1);
		_summary.Text = Lang.Fill(Lang.t("%d tokens on the plate. Background %.1f mm, second colour %.1f mm."), n,
				_thickness.Value - depth, depth) + " " + Lang.Fill(Lang.t("Filaments: %d."), filaments);
		GetOkButton().Disabled = n == 0;
	}

	public void _on_action(StringName action)
	{
		foreach (Variant id in _checks.Keys)
			_checks[id].As<CheckBox>().ButtonPressed = action == "all";
	}

	/// <summary>Asks where to save and under which name: the user names the .3mf; the STL folder and how-to text take that name too.</summary>
	private void _choose_dir() =>
			CardActions.file_dialog(this, Lang.t("Save the token files as"), new[] { "*.3mf ; 3MF" }, true, TokenMesh.OUT_3MF,
					path => save_to(path.GetBaseDir(), GdPath.Ext(path).ToLowerInvariant() == "3mf" ? GdPath.Base(path.GetFile()) : path.GetFile()));

	/// <summary>Writes the files into `dir`, named after `file_name` (no extension), and says so in the window.
	/// -> TokenMesh.export_files result. (GDScript default was file_name TokenMesh.OUT_NAME.)</summary>
	public GDict save_to(string dir, string file_name)
	{
		_status.Text = Lang.t("Making the files...");
		GDict opts = options();
		opts["name"] = file_name;
		GDict res = TokenMesh.export_files(dir, picks(), opts);
		if (res["error"].AsString() != "")
		{
			_status.Text = res["error"].AsString();
			_status.AddThemeColorOverride("font_color", UIUtil.BAD);
		}
		else
		{
			_status.Text = Lang.Fill(Lang.t("Saved %d files in %s. Open \"%s\" in Bambu Studio."), res["files"].AsGodotArray().Count, dir,
					TokenMesh.out_names(file_name)["3mf"].AsString());
			_status.AddThemeColorOverride("font_color", UIUtil.GOOD);
		}
		return res;
	}
}
