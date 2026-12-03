using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The Saved armies page of the Armies section (ArmyFiles: one NAME_NATION_army.json per army in saved_army/).
///   top:     Back, Open folder (importing and exporting saved armies: Import, export and print, ExportDialog)
///   left:    the players' armies with whether each is saved, and Save / Save all
///   right:   every saved army (name, nation, formation, points, units, date) with Load as player N / as a new
///            player, Delete, and a description box written straight into the file (ArmyFiles.set_description)
/// Loading over an army with unsaved changes asks first. With Settings &gt; Use formations on, armies without a
/// formation are refused. Layout: scenes/saved_armies.tscn (make()), rows player_save_row.tscn / saved_army_row.tscn.
/// </summary>
[GlobalClass]
public partial class SavedArmiesPage : VBoxContainer
{
	[Signal] public delegate void back_requestedEventHandler();
	/// <summary>The roster changed (an army was loaded): the Armies screen redraws its pages.</summary>
	[Signal] public delegate void roster_changedEventHandler();
	/// <summary>An army was saved (the overview shows "Saved as ...").</summary>
	[Signal] public delegate void army_savedEventHandler();

	public Label _status;
	public VBoxContainer _players;
	public VBoxContainer _list;
	public Label _folder_note;

	private static PackedScene PLAYER_ROW => GD.Load<PackedScene>("res://scenes/player_save_row.tscn");
	private static PackedScene FILE_ROW => GD.Load<PackedScene>("res://scenes/saved_army_row.tscn");

	private static ArmyManager AM => ArmyManager.Instance;

	/// <summary>A new page (scenes/saved_armies.tscn).</summary>
	public static SavedArmiesPage make() => GD.Load<PackedScene>("res://scenes/saved_armies.tscn").Instantiate<SavedArmiesPage>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_folder_note = GetNode<Label>("%FolderNote");
		_status = GetNode<Label>("%Status");
		_players = GetNode<VBoxContainer>("%Players");
		_list = GetNode<VBoxContainer>("%List");
		GetNode<Button>("%Back").Pressed += () => EmitSignal(SignalName.back_requested);
		GetNode<Button>("%OpenFolder").Pressed += () =>
		{
			if (!DirAccess.DirExistsAbsolute(ArmyFiles.folder()))
				DirAccess.MakeDirRecursiveAbsolute(ArmyFiles.folder());
			OS.ShellOpen(ArmyFiles.folder_global());
		};
	}

	/// <summary>Redraws both lists.</summary>
	public void refresh()
	{
		_folder_note.Text = Lang.Fill(Lang.T("Each army is one file NAME_NATION_army.json in %s"), ArmyFiles.folder_global());
		UIUtil.clear_children(_players);
		for (int i = 0; i < AM.roster.Count; i++)
			_players.AddChild(_player_row(i));
		Button all = CardActions.button("Save all", _on_save_all);
		_players.AddChild(all);
		UIUtil.clear_children(_list);
		GArray files = ArmyFiles.list();
		if (files.Count == 0)
			_list.AddChild(UIUtil.note("No saved armies yet. Save one on the left (or on the armies overview)."));
		foreach (Variant info in files)
			_list.AddChild(_file_row(info.AsGodotDictionary()));
	}

	private Control _player_row(int i)
	{
		Army a = AM.roster[i];
		var v = PLAYER_ROW.Instantiate<Control>();
		v.GetNode<Label>("Row/Name").Text = Lang.Fill(Lang.T("Player %d: %s (%s)"), i + 1, a.army_name, RulesDB.nation_label(a.nation));
		v.GetNode<Button>("Row/Save").Pressed += () => save_player(i);
		var state = v.GetNode<Label>("State");
		state.Text = saved_text(a);
		state.AddThemeColorOverride("font_color", a.is_saved() ? UIUtil.GOOD : UIUtil.MUTED);
		return v;
	}

	/// <summary>"Saved as ...", "Changed since it was saved" or "Not saved yet".</summary>
	public static string saved_text(Army a)
	{
		if (a.is_saved())
			return Lang.Fill(Lang.T("Saved as %s"), a.saved_path.GetFile());
		if (a.saved_path != "")
			return Lang.Fill(Lang.T("Changed since it was saved (%s)"), a.saved_path.GetFile());
		return Lang.T("Not saved yet") + (a.entries.Count > 0 ? "" : " (no units)");
	}

	private Control _file_row(GDict info)
	{
		var row = FILE_ROW.Instantiate<Control>();
		bool bad = info["error"].ToString() != "";
		row.GetNode<Label>("Rows/Top/Name").Text = $"{info["name"]}  -  {RulesDB.nation_label(info["nation"].ToString())}";
		var target = row.GetNode<OptionButton>("Rows/Top/Target");
		for (int i = 0; i < AM.roster.Count; i++)
			target.AddItem(Lang.Fill(Lang.T("as player %d (%s)"), i + 1, AM.roster[i].army_name));
		if (AM.roster.Count < AM.MAX_PLAYERS)
			target.AddItem("as a new player");
		target.Disabled = bad;
		var load_btn = row.GetNode<Button>("Rows/Top/Load");
		string path = info["path"].ToString();
		load_btn.Pressed += () => load_into(path, target.Selected);
		load_btn.Disabled = bad;
		row.GetNode<Button>("Rows/Top/Delete").Pressed += () => _on_delete(info);
		string when = Time.GetDatetimeStringFromUnixTime(info["modified"].AsInt64(), true);
		var detail = row.GetNode<Label>("Rows/Detail");
		if (bad)
		{
			detail.Text = $"{info["file"]}: {info["error"]}";
			detail.AddThemeColorOverride("font_color", UIUtil.BAD);
		}
		else
		{
			string formation = info["formation"].ToString();
			detail.Text = Lang.Fill(Lang.T("%d pts, %d units, %s   -   %s   -   saved %s"), info["points"].AsInt64(), info["units"].AsInt64(),
					formation != "" ? Lang.T("formation: ") + formation : "no formation", info["file"].ToString(), when);
		}
		var box = row.GetNode<TextEdit>("Rows/Description");
		box.Visible = !bad;
		if (!bad)
			_wire_description(box, path, info["description"].ToString());
		return row;
	}

	/// <summary>The description of a saved army: typed text is written into its file 0.6 s after the last key (and on
	/// leaving the box).</summary>
	private void _wire_description(TextEdit box, string path, string text)
	{
		box.Text = text;
		var timer = box.GetNode<Timer>("SaveTimer");
		void store()
		{
			timer.Stop();
			string err = ArmyFiles.set_description(path, box.Text);
			if (err != "")
				_set_status(err, true);
		}
		timer.Timeout += store;
		box.TextChanged += () => timer.Start();
		box.FocusExited += () =>
		{
			if (!timer.IsStopped())
				store();
		};
	}

	// ------------------------------------------------------------------ saving

	/// <summary>Saves player `i`'s army: first asks for its name and description (filled in with the current ones; a
	/// name another saved army or player's army has is refused, ArmyFiles.name_use).</summary>
	public void save_player(int i)
	{
		Army a = AM.roster[i];
		ArmyNameDialog.open_with(this, Lang.T("Save army"), Lang.T("Save"),
				Lang.Fill(Lang.T("Player %d's army is saved under this name and description."), i + 1), a.army_name, a.description,
				n => ArmyFiles.name_use(n, a, a.saved_path, new GArray()),
				(n, d) => save_player_as(i, n, d), "", null);
	}

	/// <summary>Renames player `i`'s army, sets its description and saves it (asks first when it would still replace the
	/// file of another army, e.g. one renamed by hand).</summary>
	public void save_player_as(int i, string army_name, string description)
	{
		Army a = AM.roster[i];
		bool renamed = a.army_name != army_name;
		a.army_name = army_name;
		a.description = description;
		if (renamed)
			EmitSignal(SignalName.roster_changed);
		if (ArmyFiles.would_replace_other(a))
		{
			_confirm("Replace saved army",
					Lang.Fill(Lang.T("There is already a saved army called %s.\nReplace it with %s's army?"), ArmyFiles.file_name(a), a.army_name),
					"Replace", () => _do_save(i));
			return;
		}
		_do_save(i);
	}

	private void _do_save(int i)
	{
		Army a = AM.roster[i];
		string err = ArmyFiles.save(a);
		_set_status(err != "" ? err : Lang.Fill(Lang.T("Saved %s's army as %s."), a.army_name, a.saved_path.GetFile()), err != "");
		refresh();
		EmitSignal(SignalName.army_saved);
	}

	public void _on_save_all()
	{
		var done = new List<string>();
		var skipped = new List<string>();
		foreach (Army a in AM.roster)
		{
			if (ArmyFiles.would_replace_other(a) || ArmyFiles.name_use(a.army_name, a, a.saved_path, new GArray()) != "")
			{
				skipped.Add(a.army_name);
				continue;
			}
			string err = ArmyFiles.save(a);
			if (err != "")
			{
				_set_status(err, true);
				refresh();
				return;
			}
			done.Add(a.army_name);
		}
		string text = done.Count > 0 ? Lang.Fill(Lang.T("Saved: %s."), string.Join(", ", done)) : "Nothing saved.";
		if (skipped.Count > 0)
			text += Lang.Fill(Lang.T(" Not saved, another army has the same name (use its own Save button to give it another one): %s."), string.Join(", ", skipped));
		_set_status(text, skipped.Count > 0);
		refresh();
	}

	// ------------------------------------------------------------------ loading

	/// <summary>Loads a saved army file into roster slot `slot` (== roster size: as a new player).</summary>
	public void load_into(string path, int slot)
	{
		if (slot < 0)
			return;
		GDict res = ArmyFiles.load_file(path);
		var a = res["army"].As<Army>();
		if (a == null)
		{
			_set_status(res["error"].ToString(), true);
			return;
		}
		string[] warnings = res["warnings"].AsStringArray();
		if (slot < AM.roster.Count)
		{
			Army old = AM.roster[slot];
			if (old.entries.Count > 0 && !old.is_saved())
			{
				_confirm("Replace an army that is not saved",
						Lang.Fill(Lang.T("Player %d's army (%s) has changes that are not saved.\nLoad %s over it anyway?"), slot + 1, old.army_name, a.army_name),
						"Load anyway", () => _put(a, slot, warnings));
				return;
			}
		}
		_put(a, slot, warnings);
	}

	private void _put(Army a, int slot, string[] warnings)
	{
		if (slot >= AM.roster.Count)
		{
			if (AM.roster.Count >= AM.MAX_PLAYERS)
			{
				_set_status(Lang.Fill(Lang.T("There are already %d players."), AM.MAX_PLAYERS), true);
				return;
			}
			AM.roster.Add(a);
			slot = AM.roster.Count - 1;
		}
		else
			AM.roster[slot] = a;
		string text = Lang.Fill(Lang.T("Loaded %s as player %d."), a.army_name, slot + 1);
		if (warnings.Length > 0)
			text += " " + string.Join(" ", warnings);
		_set_status(text, warnings.Length > 0);
		EmitSignal(SignalName.roster_changed);
		refresh();
	}

	public void _on_delete(GDict info)
	{
		_confirm("Delete saved army", Lang.Fill(Lang.T("Delete the saved army %s (%s)?\nThis cannot be undone; the players' armies are not changed."),
				info["name"].ToString(), info["file"].ToString()), "Delete", () =>
				{
					ArmyFiles.delete(info["path"].ToString());
					foreach (Army a in AM.roster)
					{
						if (a.saved_path == info["path"].ToString())
						{
							a.saved_path = "";
							a.saved_json = "";
						}
					}
					_set_status(Lang.Fill(Lang.T("Deleted %s."), info["file"].ToString()), false);
					refresh();
				});
	}

	// ------------------------------------------------------------------ small helpers

	private void _set_status(string text, bool bad)
	{
		_status.Text = text;
		UIUtil.set_color(_status, bad ? UIUtil.BAD : UIUtil.GOOD);
	}

	private void _confirm(string title_text, string text, string ok, Action action) =>
			CardActions.confirm(this, title_text, text, ok, action);
}
