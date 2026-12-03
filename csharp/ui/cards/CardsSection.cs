using Godot;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// The Cards tab of the Library (LibrarySection). Two pages:
///   1. Nations:   an "All nations" card and one card per nation (its colour, how many cards of each kind, the cards
///                 made or changed in the program, deleted cards) - like the Formations tab
///   2. The cards: the card browser (CardBrowser, card_editing on) opened on the nation clicked ("All nations" = no
///                 nation filter); "&lt; Back to all nations" returns to page 1
/// New nations and every import / export are in the Import, export and print window (ExportDialog).
/// </summary>
[GlobalClass]
public partial class CardsSection : VBoxContainer
{
	private static readonly Vector2 NATION_CARD = new(300, 170);

	public CardBrowser browser;
	public VBoxContainer _nations_page;
	public HFlowContainer _nation_flow;

	/// <summary>A new one (scenes/cards_section.tscn).</summary>
	public static CardsSection make() => GD.Load<PackedScene>("res://scenes/cards_section.tscn").Instantiate<CardsSection>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_nations_page = GetNode<VBoxContainer>("%NationsPage");
		_nation_flow = GetNode<HFlowContainer>("%Nations");
		browser = GetNode<CardBrowser>("%CardList");
		GetNode<Button>("%FlagsAndEmblems").Pressed += () => FlagsEmblemsDialog.open(this, "");
		browser.card_editing = true;                        // New card, Edit / Copy / Delete
		browser.set_back_text("< Back to all nations");
		browser.back_requested += show_nations;
		show_nations();
	}

	private void _show(Control page)
	{
		foreach (Control p in new Control[] { _nations_page, browser })
			p.Visible = p == page;
	}

	/// <summary>Which page is shown: "nations" or "cards".</summary>
	public string page() => browser.Visible ? "cards" : "nations";

	/// <summary>Redraws the page shown (cards or nations may have been made, imported or deleted elsewhere).</summary>
	public void refresh_page()
	{
		if (page() == "nations")
			show_nations();
		else
			browser.refresh_nations();
	}

	// ------------------------------------------------------------------ page 1

	public void show_nations()
	{
		UIUtil.clear_children(_nation_flow);
		var counts = new System.Collections.Generic.Dictionary<string, int[]>();   // nation -> [all, armoured, ground, air, transports, yours]
		int total = 0;
		foreach (Variant v in UnitDatabase.Instance.units.Values)
		{
			var u = v.As<UnitData>();
			if (!counts.ContainsKey(u.nation))
				counts[u.nation] = new int[6];
			int[] c = counts[u.nation];
			if (u.is_attachment)
				c[4] += 1;
			else
			{
				c[0] += 1;
				c[1 + u.category] += 1;
				total += 1;
			}
			if (UnitDatabase.Instance.is_custom(u.id.ToString()))
				c[5] += 1;
		}
		var nations = UnitDatabase.Instance.get_nations();
		_nation_flow.AddChild(_all_card(nations.Count, total));
		foreach (string n in nations)
			_nation_flow.AddChild(_nation_card(n, counts.TryGetValue(n, out int[] cc) ? cc : new int[6]));
		_show(_nations_page);
	}

	private Control _all_card(int nations, int cards)
	{
		VBoxContainer v = UIUtil.vbox(4);
		v.CustomMinimumSize = NATION_CARD - new Vector2(20, 20);
		v.AddChild(UIUtil.title_bar(Lang.T("All nations"), "", AppTheme.BROWN, 20, ""));
		v.AddChild(UIUtil.bold_label(Lang.Fill(Lang.T("%d cards"), cards), 16, AppTheme.INK, HorizontalAlignment.Left));
		v.AddChild(UIUtil.label(Lang.Fill(Lang.T("%d nations"), nations), UIUtil.MUTED));
		return CardActions.clickable_card(v, AppTheme.BROWN, () => show_cards(""), "Every card of every nation");
	}

	private Control _nation_card(string n, int[] c)
	{
		VBoxContainer v = UIUtil.vbox(4);
		v.CustomMinimumSize = NATION_CARD - new Vector2(20, 20);
		Color color = CardTile.nation_color_for(n);
		v.AddChild(UIUtil.title_bar(RulesDB.nation_label(n), "", color, 20, n));
		v.AddChild(UIUtil.bold_label(Lang.Fill(Lang.T("%d cards"), c[0]), 16, AppTheme.INK, HorizontalAlignment.Left));
		v.AddChild(UIUtil.label(Lang.Fill(Lang.T("%d armoured, %d ground, %d air"), c[1], c[2], c[3]), UIUtil.MUTED));
		if (c[4] > 0)
			v.AddChild(UIUtil.label(Lang.Fill(Lang.T("%d transports"), c[4]), UIUtil.MUTED));
		var extra = new System.Collections.Generic.List<string>();
		if (c[5] > 0)
			extra.Add(Lang.Fill(Lang.T("%d made or changed by you"), c[5]));
		int gone = UnitDatabase.Instance.deleted_cards(n).Count;
		if (gone > 0)
			extra.Add(Lang.Fill(Lang.T("%d deleted"), gone));
		if (NationDB.is_added(n))
			extra.Add(Lang.T("added nation"));
		if (extra.Count > 0)
		{
			Label l = UIUtil.label(string.Join(", ", extra), AppTheme.BROWN);
			l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			l.CustomMinimumSize = new Vector2((float)(NATION_CARD.X - 30.0), 0);
			v.AddChild(l);
		}
		return CardActions.clickable_card(v, color, () => show_cards(n), Lang.Fill(Lang.T("Open the cards of %s"), RulesDB.nation_label(n)));
	}

	// ------------------------------------------------------------------ page 2

	/// <summary>Opens the card browser on `nation` ("" = all nations).</summary>
	public void show_cards(string nation)
	{
		browser.set_nation(nation);                         // first: the cards of this nation are built first
		_show(browser);
	}
}
