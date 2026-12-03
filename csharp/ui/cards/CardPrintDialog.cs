using System;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "Print cards..." (Import, export and print, ExportDialog): prints cards to an A4 PDF (CardPrint), each
/// card 11 x 8 cm, 4 a page. The cards come from one of the players' armies or from a whole nation; every card has a
/// tick box, so cards can be left out before the PDF is made. Options: double-sided (fronts and backs line up, and
/// over which edge the printer turns the sheet) or single-sided (front and back side by side), one card per unit or per
/// card (armies only), and PNG pictures of the pages. "Review cards one by one..." (CardReviewDialog) shows each ticked
/// card as it will be printed and sets the size and place of its picture.
/// Layout: scenes/card_print_dialog.tscn (make()); the sources and the card tick boxes are filled in by code.
/// </summary>
[GlobalClass]
public partial class CardPrintDialog : ConfirmationDialog
{
	private const int FLIP_SHORT = 0;
	private const int FLIP_LONG = 1;

	public GArray _sources = new();                 // [{"army": Army} or {"nation": String}] in the drop-down's order
	public OptionButton _source_opt;
	public VBoxContainer _list;
	public GArray _checks = new();                  // one CheckBox per card of _cards
	public GArray _cards = new();                   // CardPrint card dictionaries of the source
	public CheckBox _duplex;
	public OptionButton _flip_opt;
	public HBoxContainer _flip_row;
	public CheckBox _every;
	public Button _review_btn;
	public HBoxContainer _align_row;
	public Label _align_label;
	public CheckBox _png;
	public Label _summary;
	public Label _status;
	public Button _open_btn;
	public string _saved_path = "";
	public bool _busy = false;
	public bool _close_after = false;

	/// <summary>Opens the window on an army (`army`) or a nation (`nation`); the drop-down can switch to any other.
	/// (GDScript defaults were army null, nation "".)</summary>
	public static CardPrintDialog open(Node host, Army army, string nation)
	{
		CardPrintDialog d = make();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d._build(army, nation);
		d.PopupCentered();
		UIUtil.settle_popup(d);
		return d;
	}

	/// <summary>The window (scenes/card_print_dialog.tscn); fill it with _build(army, nation).</summary>
	public static CardPrintDialog make() => GD.Load<PackedScene>("res://scenes/card_print_dialog.tscn").Instantiate<CardPrintDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_source_opt = GetNode<OptionButton>("%Source");
		_list = GetNode<VBoxContainer>("%List");
		_duplex = GetNode<CheckBox>("%Duplex");
		_flip_opt = GetNode<OptionButton>("%Flip");
		_flip_row = GetNode<HBoxContainer>("%FlipRow");
		_every = GetNode<CheckBox>("%Every");
		_review_btn = GetNode<Button>("%Review");
		_align_row = GetNode<HBoxContainer>("%AlignRow");
		_align_label = GetNode<Label>("%AlignLabel");
		_png = GetNode<CheckBox>("%Png");
		_summary = GetNode<Label>("%Summary");
		_status = GetNode<Label>("%Status");
		_open_btn = GetNode<Button>("%OpenPdf");
		Confirmed += _choose_file;
		Canceled += () =>
		{
			if (_busy)
				_close_after = true;                  // the drawing viewport lives in this window: free it when done
			else
				QueueFree();
		};
		_source_opt.ItemSelected += i => _fill_cards();
		GetNode<Button>("%TickAll").Pressed += () => _tick_all(true);
		GetNode<Button>("%UntickAll").Pressed += () => _tick_all(false);
		_duplex.Toggled += on => _update();
		GetNode<Button>("%Align").Pressed += () =>
		{
			GArray list = cards();
			if (list.Count == 0)
				return;
			CardAlignDialog d = CardAlignDialog.open(this, list, _flip_opt.GetSelectedId() == FLIP_LONG);
			d.TreeExited += () =>
			{
				if (IsInstanceValid(this) && IsInsideTree())
					_update();
			};
		};
		_every.Toggled += on => _fill_cards();
		_review_btn.Pressed += _review;
		GetNode<Button>("%Flags").Pressed += () => FlagsEmblemsDialog.open(this, _nation());
		_open_btn.Pressed += () => OS.ShellOpen(ProjectSettings.GlobalizePath(_saved_path));
	}

	/// <summary>Fills the source drop-down (every roster army, then every nation; `army` or `nation` chosen) and the card list.</summary>
	public void _build(Army army, string nation)
	{
		Title = Lang.T("Print cards");
		OkButtonText = Lang.T("Save PDF...");
		int pick = 0;
		foreach (Army a in ArmyManager.Instance.roster)
		{
			if (a == army)
				pick = _sources.Count;
			_sources.Add(new GDict { { "army", a } });
			_source_opt.AddItem(Lang.Fill(Lang.T("Army: %s (%s)"), a.army_name, RulesDB.nation_label(a.nation)));
		}
		foreach (string n in UnitDatabase.Instance.get_nations())
		{
			if (army == null && (n == nation || (nation == "" && _sources.Count > 0 && _sources[pick].AsGodotDictionary().ContainsKey("army"))))
				pick = _sources.Count;
			_sources.Add(new GDict { { "nation", n } });
			_source_opt.AddItem(Lang.Fill(Lang.T("Nation: every card of %s"), RulesDB.nation_label(n)));
		}
		_source_opt.Select(pick);
		_fill_cards();
	}

	private GDict _source()
	{
		int i = _source_opt.Selected;
		return i >= 0 && i < _sources.Count ? _sources[i].AsGodotDictionary() : new GDict();
	}

	private Army _army() => _source().TryGetValue("army", out Variant a) ? a.As<Army>() : null;

	/// <summary>The nation of the source (an army's main nation).</summary>
	public string _nation()
	{
		Army a = _army();
		return a != null ? a.nation : (_source().TryGetValue("nation", out Variant n) ? n.AsString() : "");
	}

	/// <summary>Lists the cards of the chosen source, all ticked.</summary>
	public void _fill_cards()
	{
		Army a = _army();
		_cards = a != null ? CardPrint.cards_of(a, _every.ButtonPressed) : CardPrint.cards_of_nation(_nation());
		_every.Visible = a != null;
		UIUtil.clear_children(_list);
		_checks.Clear();
		foreach (Variant cv in _cards)
		{
			var u = cv.AsGodotDictionary()["unit"].As<UnitData>();
			CheckBox cb = UIUtil.check($"{u.id}   {u.display_name}", true);
			cb.Toggled += on => _update();
			_checks.Add(cb);
			_list.AddChild(cb);
		}
		if (_cards.Count == 0)
			_list.AddChild(UIUtil.note("No cards."));
		_update();
	}

	private void _tick_all(bool on)
	{
		foreach (Variant cb in _checks)
			cb.As<CheckBox>().SetPressedNoSignal(on);
		_update();
	}

	/// <summary>The ticked cards.</summary>
	public GArray cards()
	{
		var outA = new GArray();
		for (int i = 0; i < _cards.Count; i++)
			if (i < _checks.Count && _checks[i].As<CheckBox>().ButtonPressed)
				outA.Add(_cards[i]);
		return outA;
	}

	/// <summary>"Review cards one by one...": the ticked cards in CardReviewDialog (unticking one there unticks it here).</summary>
	public void _review()
	{
		var list = new GArray();
		var ticks = new GArray();
		for (int i = 0; i < _cards.Count; i++)
		{
			if (i < _checks.Count && _checks[i].As<CheckBox>().ButtonPressed)
			{
				list.Add(_cards[i]);
				ticks.Add(_checks[i]);
			}
		}
		if (list.Count == 0)
			return;
		CardReviewDialog.open(this, list, ticks, Callable.From(() =>
		{
			if (IsInstanceValid(this) && IsInsideTree())
				_update();
		}));
	}

	public void _update()
	{
		_flip_row.Visible = _duplex.ButtonPressed;
		_align_row.Visible = _duplex.ButtonPressed;
		Vector2 seen = AppSettings.print_back_offset();
		_align_label.Text = Lang.Fill(Lang.T("Backs moved: %s, %s"), CardAlignDialog._mm_text(seen.X, Lang.T("right"), Lang.T("left")),
				CardAlignDialog._mm_text(seen.Y, Lang.T("down"), Lang.T("up")));
		int n = cards().Count;
		int pages = CardPrint.layout(n, _duplex.ButtonPressed, false, Vector2.Zero).Count;
		_summary.Text = Lang.Fill(Lang.T("%d of %d card(s) ticked, %d page(s)"), n, _cards.Count, pages);
		GetOkButton().Disabled = n == 0 || _busy;
		_review_btn.Disabled = n == 0 || _busy;
		_source_opt.Disabled = _busy;
	}

	private void _choose_file()
	{
		if (_busy)
			return;
		string problem = CardPrint.render_problem();
		if (problem != "")
		{
			_set_status(problem, true);
			return;
		}
		Army a = _army();
		CardActions.file_dialog(this, Lang.T("Save the cards as PDF"), new[] { "*.pdf ; PDF files" }, true,
				ArmyFiles.safe_name(a != null ? a.army_name : RulesDB.nation_label(_nation())) + " cards.pdf", _export);
	}

	private async void _export(string path)
	{
		if (GdPath.Ext(path).ToLowerInvariant() != "pdf")
			path += ".pdf";
		_busy = true;
		_update();
		_open_btn.Visible = false;
		GArray list = cards();
		bool flip_long = _flip_opt.GetSelectedId() == FLIP_LONG;
		string err = await CardPrint.export_pdf_async(this, list, _duplex.ButtonPressed, path, Callable.From<int, int>((done, total) =>
				_set_status(Lang.Fill(Lang.T("Drawing the cards: %d of %d sides ..."), done, total), false)),
				_png.ButtonPressed, flip_long, CardPrint.back_shift(AppSettings.print_back_offset(), flip_long));
		_busy = false;
		if (_close_after)
		{
			QueueFree();
			return;
		}
		_update();
		if (err != "")
		{
			_set_status(err, true);
			return;
		}
		_saved_path = path;
		_open_btn.Visible = true;
		string text = Lang.Fill(Lang.T("Saved %d card(s) in %s"), list.Count, path);
		if (_png.ButtonPressed)
			text += "\n" + Lang.Fill(Lang.T("Pages as pictures: %s ..."), GetFile(CardPrint.png_page_path(path, 1)));
		_set_status(text, false);
	}

	/// <summary>GDScript get_file(): the part after the last / or \.</summary>
	private static string GetFile(string p) => p[(Math.Max(p.LastIndexOf('/'), p.LastIndexOf('\\')) + 1)..];

	private void _set_status(string text, bool bad)
	{
		_status.Text = text;
		UIUtil.set_color(_status, bad ? UIUtil.BAD : UIUtil.GOOD);
	}
}
