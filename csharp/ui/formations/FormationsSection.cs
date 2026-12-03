using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;

/// <summary>
/// The Formations tab of the Library (LibrarySection). Four pages:
///   1. Nations:    one card per nation (its colour, how many formations, its divisions)
///   2. A nation:   one card per formation (division, name, HQ card, compulsory / optional slots, what is missing)
///                  and "+ New formation"
///   3. Preview:    the formation laid out like the army formation screen (FormationScreen.open_preview): click cards
///                  to try out choices and see the points; "Edit formation" opens the editor
///   4. Editor:     the formation editor (FormationEditor), only reached from "Edit formation" / "+ New formation"
/// Layout: scenes/formations_section.tscn (make()).
/// </summary>
[GlobalClass]
public partial class FormationsSection : VBoxContainer
{
	[Signal] public delegate void formations_changedEventHandler();

	private static readonly Vector2 NATION_CARD = new(300, 190);
	private static readonly Vector2 FORMATION_CARD = new(300, 170);

	public VBoxContainer _nations_page;
	public HFlowContainer _nation_flow;
	public VBoxContainer _nation_page;
	public Label _nation_title;
	public HFlowContainer _formation_flow;
	public FormationScreen _preview;
	public FormationEditor _editor;
	public string _nation = "";                   // the nation shown on page 2
	public bool _editor_from_preview;             // where the editor's Back button leads

	/// <summary>A new one (scenes/formations_section.tscn).</summary>
	public static FormationsSection make() =>
			GD.Load<PackedScene>("res://scenes/formations_section.tscn").Instantiate<FormationsSection>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_nations_page = GetNode<VBoxContainer>("%NationsPage");
		_nation_flow = GetNode<HFlowContainer>("%Nations");
		_nation_page = GetNode<VBoxContainer>("%NationPage");
		_nation_title = GetNode<Label>("%NationTitle");
		_formation_flow = GetNode<HFlowContainer>("%Formations");
		_editor = GetNode<FormationEditor>("%Editor");
		GetNode<Button>("%BackToNations").Pressed += show_nations;
		GetNode<Button>("%NewFormation").Pressed += () => open_editor(_nation, "", true, false);
		_preview = FormationScreen.make();               // scenes/formation_screen.tscn
		_preview.back_requested += () => show_nation(_nation);
		_preview.edit_requested += fid => open_editor(_nation, fid, false, true);
		AddChild(_preview);
		_editor.formations_changed += () => EmitSignal(SignalName.formations_changed);
		_editor.back_requested += _on_editor_back;
		show_nations();
	}

	private void _show(Control page)
	{
		foreach (Control p in new Control[] { _nations_page, _nation_page, _preview, _editor })
			p.Visible = p == page;
	}

	/// <summary>Redraws the page shown (formations or nations may have changed elsewhere).</summary>
	public void refresh_page()
	{
		switch (page())
		{
			case "nations":
				show_nations();
				break;
			case "nation":
				show_nation(_nation);
				break;
			case "preview":
				FormationData f = _preview._army != null ? _preview._army.main_formation() : null;
				if (f == null || FormationDB.get_formation(f.id) == null)
					show_nation(_nation);
				break;
		}
	}

	/// <summary>Which page is shown: "nations", "nation", "preview" or "editor".</summary>
	public string page()
	{
		if (_nation_page.Visible)
			return "nation";
		if (_preview.Visible)
			return "preview";
		if (_editor.Visible)
			return "editor";
		return "nations";
	}

	// ------------------------------------------------------------------ page 1

	public void show_nations()
	{
		UIUtil.clear_children(_nation_flow);
		foreach (string n in UnitDatabase.Instance.get_nations())
			_nation_flow.AddChild(_nation_card(n));
		_show(_nations_page);
	}

	private Control _nation_card(string n)
	{
		GArray forms = FormationDB.for_nation(n);
		int filled = 0;
		foreach (Variant v0 in forms)
			if (v0.As<FormationData>().slots.Count > 0)
				filled += 1;
		VBoxContainer v = UIUtil.vbox(4);
		v.CustomMinimumSize = NATION_CARD - new Vector2(20, 20);
		v.AddChild(UIUtil.title_bar(RulesDB.nation_label(n).ToUpperInvariant(), "", CardTile.nation_color_for(n), 20, n));
		v.AddChild(UIUtil.bold_label(Lang.Fill(Lang.T("%d formation(s)"), forms.Count), 16, UIUtil.INK, HorizontalAlignment.Left));
		v.AddChild(UIUtil.label(Lang.Fill(Lang.T("%d with slots, %d still blank"), filled, forms.Count - filled), UIUtil.MUTED));
		string[] divs = FormationDB.divisions(n);
		Label dl = UIUtil.label(Lang.T("Divisions: ") + (divs.Length > 0 ? string.Join(", ", divs) : "none yet"), AppTheme.BROWN);
		dl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		dl.CustomMinimumSize = new Vector2(NATION_CARD.X - 30f, 0);
		v.AddChild(dl);
		int cards = 0;
		foreach (Variant u in UnitDatabase.Instance.units.Values)
			if (u.As<UnitData>().nation == n)
				cards += 1;
		v.AddChild(UIUtil.label(Lang.Fill(Lang.T("%d cards%s"), cards, NationDB.is_added(n) ? "  (added nation)" : ""), UIUtil.MUTED));
		return CardActions.clickable_card(v, CardTile.nation_color_for(n), () => show_nation(n),
				Lang.Fill(Lang.T("Open the formations of %s"), RulesDB.nation_label(n)));
	}

	// ------------------------------------------------------------------ page 2

	public void show_nation(string n)
	{
		_nation = n;
		_nation_title.Text = Lang.Fill(Lang.T("%s  -  formations"), RulesDB.nation_label(n));
		UIUtil.clear_children(_formation_flow);
		var list = FormationDB.for_nation(n).Select(x => x.As<FormationData>()).ToList();
		GdSort.SortCustom(list, (a, b) => GdMath.NaturalNoCaseCompare(a.full_name(), b.full_name()) < 0);
		foreach (FormationData f in list)
			_formation_flow.AddChild(_formation_card(f));
		if (list.Count == 0)
			_formation_flow.AddChild(UIUtil.note(Lang.Fill(Lang.T("%s has no formations yet. Press + New formation."), RulesDB.nation_label(n))));
		_show(_nation_page);
	}

	private Control _formation_card(FormationData f)
	{
		VBoxContainer v = UIUtil.vbox(3);
		v.CustomMinimumSize = FORMATION_CARD - new Vector2(20, 20);
		HBoxContainer top = UIUtil.hbox(6);
		Label div = UIUtil.label(f.division != "" ? f.division : "(no division)", AppTheme.BROWN);
		div.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		div.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		top.AddChild(div);
		TextureRect pics = UIUtil.formation_icons(f, 28);
		if (pics != null)
			top.AddChild(pics);
		v.AddChild(top);
		Label nm = UIUtil.bold_label(f.name, 16, UIUtil.INK, HorizontalAlignment.Left);
		nm.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		nm.CustomMinimumSize = new Vector2(FORMATION_CARD.X - 30f, 0);
		v.AddChild(nm);
		UnitData hq = f.hq_unit();
		v.AddChild(UIUtil.label(Lang.Fill(Lang.T("HQ: %s"), hq != null ? hq.display_name : f.hq), new Color(0.25f, 0.25f, 0.25f)));
		int comp = 0;
		foreach (Variant s in f.slots)
			if (s.AsGodotDictionary()["compulsory"].AsBool())
				comp += 1;
		v.AddChild(UIUtil.label(Lang.Fill(Lang.T("%d compulsory, %d optional slots"), comp, f.slots.Count - comp), UIUtil.MUTED));
		string[] p = f.problems();
		Label state = UIUtil.label(p.Length == 0 ? "Ready" : Lang.T("To check: ") + p[0] + (p.Length == 1 ? "" : $" (+{p.Length - 1})"),
				p.Length == 0 ? UIUtil.GOOD : UIUtil.WARN);
		state.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		state.CustomMinimumSize = new Vector2(FORMATION_CARD.X - 30f, 0);
		v.AddChild(state);
		string fid = f.id;
		return CardActions.clickable_card(v, CardTile.nation_color_for(f.nation), () => show_preview(fid),
				Lang.Fill(Lang.T("Open %s"), f.full_name()));
	}

	// ------------------------------------------------------------------ pages 3 and 4

	public void show_preview(string formation_id)
	{
		FormationData f = FormationDB.get_formation(formation_id);
		if (f == null)
		{
			show_nation(_nation);
			return;
		}
		_nation = f.nation;
		_preview.open_preview(formation_id);
		_show(_preview);
	}

	/// <summary>Opens the editor on `nation` / `formation_id`; `is_new` makes a new formation. `from_preview`: Back returns
	/// to the preview of that formation, otherwise to the nation page.</summary>
	public void open_editor(string n, string formation_id, bool is_new, bool from_preview)
	{
		_nation = n;
		_editor_from_preview = from_preview;
		_editor.set_back_text(from_preview ? "< Back to the formation" : Lang.Fill(Lang.T("< Back to %s"), RulesDB.nation_label(n)));
		_show(_editor);
		if (is_new)
			_editor.start_new(n);
		else
			_editor.open_for(n, formation_id);
	}

	public void _on_editor_back()
	{
		FormationData f = _editor.current();
		if (_editor_from_preview && f != null)
			show_preview(f.id);
		else
			show_nation(f != null ? f.nation : _nation);
	}
}
