using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The page shown when a battle ends (user request 2026-11-22): the result, every side's losses and shooting, the
/// awards (Best unit, Deadliest unit ...), every unit and the units lost in order (BattleStats.report_bbcode). It sits
/// inside the BattleScreen, which hides its own bars while it is shown. "Back to the battle" lets the players look at
/// the battle again or play on; ending it again replaces the saved statistics of that battle. Layout:
/// scenes/battle_end_screen.tscn.
/// </summary>
[GlobalClass]
public partial class BattleEndScreen : VBoxContainer
{
	[Signal] public delegate void back_to_battleEventHandler();
	[Signal] public delegate void armies_requestedEventHandler();

	public GDict record = new();
	private Control _title;
	private VBoxContainer _titleHolder;
	private Label _savedNote;
	private RichTextLabel _report;

	/// <summary>A new one (scenes/battle_end_screen.tscn; the battle screen has one).</summary>
	public static BattleEndScreen make() => GD.Load<PackedScene>("res://scenes/battle_end_screen.tscn").Instantiate<BattleEndScreen>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_titleHolder = GetNode<VBoxContainer>("%TitleHolder");
		_report = GetNode<RichTextLabel>("%Report");
		_savedNote = GetNode<Label>("%SavedNote");
		GetNode<Button>("%Back").Pressed += () => EmitSignal(SignalName.back_to_battle);
		// BattleStatsDialog is still GDScript (Settings opens it too)
		GetNode<Button>("%Stats").Pressed += () => GD.Load<GDScript>("res://scripts/ui/battle_stats_dialog.gd")
				.Call("open", this, record.TryGetValue("id", out Variant id) ? id.ToString() : "");
		GetNode<Button>("%Armies").Pressed += () => EmitSignal(SignalName.armies_requested);
	}

	/// <summary>Shows `rec` (BattleStats.finish); `saved_path` = its file ("" = it could not be saved).</summary>
	public void show_record(GDict rec, string saved_path)
	{
		record = rec;
		UIUtil.clear_children(_titleHolder);
		GDict result = rec.TryGetValue("result", out Variant rv) ? rv.AsGodotDictionary() : new GDict();
		int winner = result.TryGetValue("winner", out Variant wv) ? wv.AsInt32() : -1;
		Color color = AppTheme.BROWN;
		if (winner >= 0)
		{
			GArray players = rec.TryGetValue("players", out Variant pv) ? pv.AsGodotArray() : new GArray();
			for (int p = 0; p < players.Count; p++)
			{
				GDict pr = players[p].AsGodotDictionary();
				if (pr["team"].AsInt32() == winner)
				{
					color = Color.FromHtml(pr["color"].ToString());
					break;
				}
			}
		}
		_title = UIUtil.title_bar(Lang.T("Battle over"), Lang.Fill(Lang.T("after %d round(s)"), rec.TryGetValue("rounds", out Variant r) ? r.AsInt32() : 0), color, 24, "");
		_titleHolder.AddChild(_title);
		_report.Text = BattleStats.report_bbcode(rec);
		_report.ScrollToLine(0);
		_savedNote.Text = saved_path != "" ? Lang.Fill(Lang.T("Saved with the other battles: Settings > Battle statistics. (%s)"), saved_path.GetFile())
				: Lang.T("These statistics could not be saved.");
	}
}
