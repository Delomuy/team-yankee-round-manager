using Godot;
using TYHelper;

/// <summary>
/// The Library section of the main menu: every nation's cards and formations (user request 2026-11-23, replacing the
/// separate Cards and Formations sections). Two tabs, like the battle screen's (a visible TabContainer), each its own
/// submenu that remembers its page while the other tab is shown:
///   Cards       CardsSection: nation cards -> the card browser of a nation (or all)
///   Formations  FormationsSection (GDScript): nation cards -> formation cards -> preview -> editor
/// New nations and every import / export are in the Import, export and print window (ExportDialog).
/// TAB_CARDS / TAB_FORMATIONS for GDScript: CardDefs.
/// </summary>
[GlobalClass]
public partial class LibrarySection : VBoxContainer
{
	/// <summary>A formation was made, changed or deleted (main tells the Armies section the next time it opens).</summary>
	[Signal] public delegate void formations_changedEventHandler();

	public const int TAB_CARDS = 0;
	public const int TAB_FORMATIONS = 1;

	public CardsSection cards;
	public Control formations;                    // FormationsSection (GDScript)
	public TabContainer _tabs;

	/// <summary>A new one (scenes/library.tscn).</summary>
	public static LibrarySection make() => GD.Load<PackedScene>("res://scenes/library.tscn").Instantiate<LibrarySection>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_tabs = GetNode<TabContainer>("%Tabs");
		cards = GetNode<CardsSection>("%Cards");
		formations = GetNode<Control>("%Formations");
		_tabs.SetTabTitle(TAB_CARDS, Lang.T("Cards"));
		_tabs.SetTabTitle(TAB_FORMATIONS, Lang.T("Formations"));
		formations.Connect("formations_changed", Callable.From(() => EmitSignal(SignalName.formations_changed)));
		_tabs.TabChanged += i => refresh_page();
	}

	/// <summary>Shows one of the tabs (TAB_CARDS, TAB_FORMATIONS).</summary>
	public void show_tab(int i) => _tabs.CurrentTab = i;

	/// <summary>The tab shown (TAB_CARDS, TAB_FORMATIONS).</summary>
	public int current_tab() => _tabs.CurrentTab;

	/// <summary>Redraws the tab shown (cards, formations or nations may have been made, imported or deleted elsewhere).</summary>
	public void refresh_page()
	{
		if (_tabs.CurrentTab == TAB_CARDS)
			cards.refresh_page();
		else
			formations.Call("refresh_page");
	}

	/// <summary>Both tabs (after an import or a new nation).</summary>
	public void refresh_all()
	{
		cards.refresh_page();
		formations.Call("refresh_page");
	}
}
