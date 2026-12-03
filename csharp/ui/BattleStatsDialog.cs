using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The statistics of the saved battles (user request 2026-11-22; Settings &gt; Battle statistics, and the end-of-battle
/// page). Two tabs: "Past battles" = the list of every saved battle (BattleStats.list, newest first) and the
/// end-of-battle page of the one picked (BattleStats.report_bbcode), with "Delete this battle..."; "Global statistics"
/// = every saved battle together (BattleStats.global_bbcode). Layout: scenes/battle_stats_dialog.tscn.
/// </summary>
[GlobalClass]
public partial class BattleStatsDialog : AcceptDialog
{
	public const int TAB_PAST = 0;
	public const int TAB_GLOBAL = 1;

	public TabContainer _tabs;
	public ItemList _list;
	public RichTextLabel _report;
	public RichTextLabel _global;
	public GArray _records = new();

	/// <summary>Opens the window on `host`'s window, with the battle `select_id` picked ("" = the newest).</summary>
	public static BattleStatsDialog open(Node host, string select_id)
	{
		var dlg = GD.Load<PackedScene>("res://scenes/battle_stats_dialog.tscn").Instantiate<BattleStatsDialog>();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(dlg);
		dlg.refresh(select_id);
		dlg.PopupCentered(new Vector2I(1440, 800));
		return dlg;
	}

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		AddButton("Delete this battle...", false, "delete");
		AddButton("Open folder", false, "folder");
		CustomAction += _on_action;
		Confirmed += QueueFree;
		Canceled += QueueFree;
		_tabs = GetNode<TabContainer>("%Tabs");
		_list = GetNode<ItemList>("%List");
		_list.ItemSelected += i => _show_battle((int)i);
		_report = GetNode<RichTextLabel>("%Report");
		_global = GetNode<RichTextLabel>("%GlobalReport");
		_tabs.SetTabTitle(TAB_PAST, Lang.T("Past battles"));
		_tabs.SetTabTitle(TAB_GLOBAL, Lang.T("Global statistics"));
	}

	/// <summary>Reads the saved battles again and picks `select_id` ("" = the newest).</summary>
	public void refresh(string select_id)
	{
		_records = BattleStats.list();
		_list.Clear();
		int pick = 0;
		for (int i = 0; i < _records.Count; i++)
		{
			GDict rec = _records[i].AsGodotDictionary();
			_list.AddItem(BattleStats.summary_line(rec));
			_list.SetItemTooltip(i, GdV.Str(rec, "_path").GetFile());
			if (GdV.Str(rec, "id") == select_id)
				pick = i;
		}
		if (_records.Count == 0)
			_report.Text = "[color=#555555]" + Lang.T("No battle has been saved yet. Battles are saved when they end (the 'End battle' button, or when only one side is left).") + "[/color]";
		else
		{
			_list.Select(pick);
			_show_battle(pick);
		}
		_global.Text = BattleStats.global_bbcode(_records);
	}

	private void _show_battle(int i)
	{
		if (i < 0 || i >= _records.Count)
			return;
		_report.Text = BattleStats.report_bbcode(_records[i].AsGodotDictionary());
		_report.ScrollToLine(0);
	}

	/// <summary>The picked battle (its record), or {} when none.</summary>
	public GDict selected_record()
	{
		int[] sel = _list.GetSelectedItems();
		if (sel.Length == 0 || sel[0] >= _records.Count)
			return new GDict();
		return _records[sel[0]].AsGodotDictionary();
	}

	/// <summary>Shows "Past battles" or "Global statistics".</summary>
	public void show_tab(int i) => _tabs.CurrentTab = i;

	public void _on_action(StringName action)
	{
		if (action == "folder")
			ProgramFolders.open(BattleStats.folder_global());
		else if (action == "delete")
		{
			GDict rec = selected_record();
			if (rec.Count == 0)
				return;
			var dlg = new ConfirmationDialog();
			dlg.Title = "Delete battle";
			dlg.DialogText = Lang.Fill(Lang.T("Delete the statistics of this battle?\n%s\nThis cannot be undone."), BattleStats.summary_line(rec));
			dlg.DialogAutowrap = true;
			dlg.MinSize = new Vector2I(560, 0);
			dlg.OkButtonText = "Delete";
			dlg.Confirmed += () =>
			{
				BattleStats.delete(GdV.Str(rec, "_path"));
				refresh("");
			};
			dlg.Confirmed += dlg.QueueFree;
			dlg.Canceled += dlg.QueueFree;
			AddChild(dlg);
			dlg.PopupCentered();
		}
	}
}
