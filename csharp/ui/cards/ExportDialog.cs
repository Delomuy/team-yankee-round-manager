using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "Import, export and print" (start menu, the navigation bar's button, each army on the Armies overview): the one
/// place for everything the program reads from or writes to files, and for adding nations. Four tabs:
///   Print:       cards as an A4 PDF (CardPrintDialog), 3D print tokens (TokenPrintDialog)
///   Armies:      the model list of the army in the drop-down (ModelListDialog); every saved army as a .zip (export
///                / import, ArmyFiles); one saved army file (import)
///   Cards and nations: unit data and card pictures as .zip (export / import, DataTransfer), cards from FowList text
///                (CardImportDialog), New nation (NationDialog)
///   Folders:     the program's folders, each opened in the file explorer (ProgramFolders, also in Settings)
/// After an import or a new nation every node of DATA_GROUP gets on_data_changed() (main.gd redraws its pages).
/// Layout: scenes/export_dialog.tscn (make()). DATA_GROUP for GDScript: CardDefs.DATA_GROUP.
/// </summary>
[GlobalClass]
public partial class ExportDialog : AcceptDialog
{
	private const double WIDTH = 900.0;              // the texts' width in scenes/export_dialog.tscn
	public static readonly StringName DATA_GROUP = "data_listeners";


	public OptionButton _army_opt;
	public Label _status;
	public GArray _army_buttons = new();             // buttons that need an army with units

	/// <summary>(GDScript default was army null.)</summary>
	public static ExportDialog open(Node host, Army army)
	{
		ExportDialog d = make();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d._build(army);
		d.PopupCentered();
		UIUtil.settle_popup(d);
		return d;
	}

	/// <summary>The window (scenes/export_dialog.tscn); fill it with _build(army).</summary>
	public static ExportDialog make() => GD.Load<PackedScene>("res://scenes/export_dialog.tscn").Instantiate<ExportDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_army_opt = GetNode<OptionButton>("%Army");
		_status = GetNode<Label>("%Status");
		_army_buttons = new GArray { GetNode("%ModelList"), GetNode("%ExportArmyFile") };
		GetNode<Button>("%PrintCards").Pressed += _print_cards;
		GetNode<Button>("%PrintTokens").Pressed += () => TokenPrintDialog.open(this);
		GetNode<Button>("%ModelList").Pressed += _model_list;
		GetNode<Button>("%ExportArmies").Pressed += () => _choose_zip("armies", true);
		GetNode<Button>("%ImportArmies").Pressed += () => _choose_zip("armies", false);
		GetNode<Button>("%ExportArmyFile").Pressed += _export_army_file;
		GetNode<Button>("%ImportArmyFile").Pressed += _choose_army_file;
		GetNode<Button>("%ExportData").Pressed += () => _choose_zip("data", true);
		GetNode<Button>("%ImportData").Pressed += () => _choose_zip("data", false);
		GetNode<Button>("%ExportImages").Pressed += () => _choose_zip("images", true);
		GetNode<Button>("%ImportImages").Pressed += () => _choose_zip("images", false);
		GetNode<Button>("%ImportCards").Pressed += _import_cards;
		GetNode<Button>("%NewNation").Pressed += _new_nation;
		_army_opt.ItemSelected += i => _update();
	}

	/// <summary>Fills the window: the armies of the drop-down (`army` chosen, its tab first), the tab titles, the folders.</summary>
	public void _build(Army army)
	{
		Title = Lang.T("Import, export and print");
		OkButtonText = Lang.T("Close");
		Confirmed += QueueFree;
		Canceled += QueueFree;
		var tabs = GetNode<TabContainer>("%Tabs");
		tabs.SetTabTitle(0, Lang.T("Print"));
		tabs.SetTabTitle(1, Lang.T("Armies"));
		tabs.SetTabTitle(2, Lang.T("Cards and nations"));
		tabs.SetTabTitle(3, Lang.T("Folders"));
		int pick = 0;
		var roster = ArmyManager.Instance.roster;
		for (int i = 0; i < roster.Count; i++)
		{
			Army a = roster[i];
			if (a == army)
				pick = i;
			_army_opt.AddItem(Lang.Fill(Lang.T("Player %d: %s (%s)"), i + 1, a.army_name, RulesDB.nation_label(a.nation)));
		}
		if (_army_opt.ItemCount > 0)
			_army_opt.Select(pick);
		GetNode<VBoxContainer>("%Folders").AddChild(ProgramFolders.rows(WIDTH - 200.0, true));
		if (army != null)
			tabs.CurrentTab = 1;                        // opened for an army: its tab first
		_update();
	}

	/// <summary>The army chosen in the drop-down (null when there is none).</summary>
	public Army army()
	{
		int i = _army_opt != null ? _army_opt.Selected : -1;
		var roster = ArmyManager.Instance.roster;
		return i >= 0 && i < roster.Count ? roster[i] : null;
	}

	private void _update()
	{
		Army a = army();
		foreach (Variant bv in _army_buttons)
		{
			var b = bv.As<Button>();
			b.Disabled = a == null || a.entries.Count == 0;
			b.TooltipText = b.Disabled ? Lang.T("This army has no units yet") : "";
		}
	}

	private void _print_cards()
	{
		Army a = army();
		CardPrintDialog.open(this, a != null && a.entries.Count > 0 ? a : null, "");
	}

	private void _model_list()
	{
		Army a = army();
		if (a != null)
			ModelListDialog.open(this, a);
	}

	private void _import_cards()
	{
		CardImportDialog d = CardImportDialog.open(this, "");
		d.imported += ids =>
		{
			_set_status(Lang.Fill(Lang.T("Imported %d card(s). "), ids.Length), false);
			_data_changed();
		};
	}

	private void _new_nation()
	{
		NationDialog.open_with(this, n =>
		{
			_set_status(Lang.Fill(Lang.T("Added the nation %s."), RulesDB.nation_label(n)), false);
			_data_changed();
		});
	}

	/// <summary>Tells every page that shows cards, nations, formations or saved armies to redraw (main.gd on_data_changed).</summary>
	public void _data_changed()
	{
		if (IsInsideTree())
			GetTree().CallGroup(DATA_GROUP, "on_data_changed");
	}

	// ------------------------------------------------------------------ .zip files

	private static readonly Dictionary<string, string> ZIP_NAMES = new()
	{
		["data"] = "TY helper unit data.zip", ["images"] = "TY helper card pictures.zip", ["armies"] = "TY helper saved armies.zip",
	};
	private static readonly Dictionary<string, string> ZIP_EXPORT_TITLES = new()
	{
		["data"] = "Export unit data", ["images"] = "Export card pictures", ["armies"] = "Export saved armies",
	};
	private static readonly Dictionary<string, string> ZIP_IMPORT_TITLES = new()
	{
		["data"] = "Import unit data", ["images"] = "Import card pictures", ["armies"] = "Import saved armies",
	};

	private void _choose_zip(string what, bool save)
	{
		string t = save ? ZIP_EXPORT_TITLES[what] : ZIP_IMPORT_TITLES[what];
		CardActions.file_dialog(this, Lang.t(t), new[] { "*.zip ; Zip files" }, save, ZIP_NAMES[what], path =>
		{
			if (save)
				save_zip(what, path);
			else
				read_zip(what, path);
		});
	}

	/// <summary>Writes the "data", "images" or "armies" zip to `path` (".zip" added when missing) and says so in the
	/// window. -> {"count", "error"}</summary>
	public GDict save_zip(string what, string path)
	{
		if (GdPath.Ext(path).ToLowerInvariant() != "zip")
			path += ".zip";
		GDict res = what switch
		{
			"data" => DataTransfer.export_data(path),
			"images" => DataTransfer.export_images(path),
			_ => ArmyFiles.export_zip(path),
		};
		if (res["error"].AsString() != "")
			_set_status(Lang.T("Export failed") + ": " + res["error"].AsString(), true);
		else if (what == "images")
			_set_status(Lang.Fill(Lang.T("%d picture(s) saved in %s"), res["count"].AsInt32(), path), false);
		else
			_set_status(Lang.Fill(Lang.T("%d file(s) saved in %s"), res["count"].AsInt32(), path), false);
		return res;
	}

	private static string[] Strings(Variant v)
	{
		if (v.VariantType == Variant.Type.PackedStringArray)
			return v.AsStringArray();
		var l = new List<string>();
		foreach (Variant x in v.AsGodotArray())
			l.Add(x.AsString());
		return l.ToArray();
	}

	/// <summary>Reads a "data", "images" or "armies" zip, says what it holds and asks before writing anything.</summary>
	public void read_zip(string what, string path)
	{
		GDict read = what switch
		{
			"data" => DataTransfer.read_data_zip(path),
			"images" => DataTransfer.read_images_zip(path),
			_ => ArmyFiles.read_zip(path),
		};
		string left_out = _skipped_text(Strings(read["skipped"]));
		if (read["error"].AsString() != "")
		{
			_set_status(Lang.T("Import failed") + ": " + read["error"].AsString() + left_out.Replace("\n", " "), true);
			return;
		}
		GDict files = read["files"].AsGodotDictionary();
		string text;
		switch (what)
		{
			case "data":
				text = Lang.Fill(Lang.T("The zip holds %d unit data file(s). They replace the files of the same name (cards, your own cards, formations, nations); other files stay as they are."), files.Count);
				break;
			case "images":
				text = Lang.Fill(Lang.T("The zip holds %d card picture(s). They replace the pictures of those cards."), files.Count);
				break;
			default:
				_confirm_army_zip(read, left_out);
				return;
		}
		CardActions.confirm(this, Lang.t(ZIP_IMPORT_TITLES[what]), text + left_out, Lang.T("Import"), () => write_import(what, files));
	}

	/// <summary>Saved armies zip: says what it holds; armies whose name is already used are either given free names
	/// ("Red Guard (2)") or, when the saved file is the same (same name and nation), replace it.</summary>
	private void _confirm_army_zip(GDict read, string left_out)
	{
		GDict files = read["files"].AsGodotDictionary();
		GDict names = read["names"].AsGodotDictionary();
		GArray replace = read["replace"].AsGodotArray();
		GArray clash = read["clash"].AsGodotArray();
		string text = Lang.Fill(Lang.T("The zip holds %d saved army file(s)."), files.Count);
		string[] renamed = Strings(read["renamed"]);
		if (renamed.Length > 0)
			text += "\n\n" + Lang.T("Armies with the same name inside the zip were renamed:") + "\n- " + string.Join("\n- ", renamed);
		var conflicts = new List<string>(Strings(replace));
		foreach (string f in Strings(clash))
			if (!conflicts.Contains(f))
				conflicts.Add(f);
		if (conflicts.Count == 0)
		{
			CardActions.confirm(this, Lang.T("Import saved armies"), text + left_out, Lang.T("Import"), () => write_import("armies", files));
			return;
		}
		var shown = new List<string>();
		foreach (string f in conflicts.GetRange(0, Math.Min(15, conflicts.Count)))
			shown.Add((names.TryGetValue(f, out Variant nv) ? nv.AsString() : f) + (replace.Contains(f) ? Lang.T(" (same saved file)") : ""));
		text += "\n\n" + Lang.T("These names are already used by a saved army or a player's army:") + "\n- " + string.Join("\n- ", shown)
				+ (conflicts.Count > 15 ? "\n- ..." : "");
		text += "\n\n" + Lang.T("Import them under free names (\"Name (2)\"), or replace the saved armies that have the same name and nation (the others are still renamed)?");
		ConfirmationDialog dlg = CardActions.confirm(this, Lang.T("Import saved armies"), text + left_out,
				Lang.T("Import with new names"), () => import_army_zip(read, false));
		if (replace.Count > 0)
		{
			dlg.AddButton(Lang.T("Replace same-named"), true, "replace");
			dlg.CustomAction += action =>
			{
				if (action == "replace")
				{
					dlg.Hide();
					dlg.QueueFree();
					import_army_zip(read, true);
				}
			};
		}
	}

	/// <summary>Writes a saved armies zip read by ArmyFiles.read_zip: names already used become free ones; with `replace`,
	/// the armies whose saved file exists (same name and nation) replace it instead. -> {"count", "error"}</summary>
	public GDict import_army_zip(GDict read, bool replace)
	{
		var which = new GArray();
		GArray rep = read["replace"].AsGodotArray();
		foreach (Variant f in read["clash"].AsGodotArray())
			if (!(replace && rep.Contains(f)))
				which.Add(f);
		if (!replace)
			foreach (Variant f in rep)
				if (!which.Contains(f))
					which.Add(f);
		GDict ren = ArmyFiles.rename_zip_files(read["files"].AsGodotDictionary(), read["names"].AsGodotDictionary(), which);
		GDict res = write_import("armies", ren["files"].AsGodotDictionary());
		string[] renamed = Strings(ren["renamed"]);
		if (res["error"].AsString() == "" && renamed.Length > 0)
			_set_status(_status.Text + " " + Lang.Fill(Lang.T("Renamed: %s."), string.Join(", ", renamed)), false);
		return res;
	}

	/// <summary>Writes what read_zip found. -> {"count", "error"}</summary>
	public GDict write_import(string what, GDict files)
	{
		GDict res;
		switch (what)
		{
			case "data":
				res = DataTransfer.import_data(files, "");
				UnitDatabase.Instance.reload_all();
				break;
			case "images":
				res = DataTransfer.import_images(files, "");
				break;
			default:
				res = ArmyFiles.import_zip_files(files);
				break;
		}
		if (res["error"].AsString() != "")
			_set_status(Lang.T("Import failed") + ": " + Lang.Fill(Lang.T("%d file(s) written before the problem."), res["count"].AsInt32())
					+ " " + res["error"].AsString(), true);
		else if (what == "data")
			_set_status(Lang.Fill(Lang.T("%d file(s) imported. The cards and formations were read again."), res["count"].AsInt32()), false);
		else if (what == "images")
			_set_status(Lang.Fill(Lang.T("%d picture(s) imported."), res["count"].AsInt32()), false);
		else
			_set_status(Lang.Fill(Lang.T("Imported %d saved army file(s). Load them into a player in Armies > Saved armies."), res["count"].AsInt32()), false);
		_data_changed();
		return res;
	}

	/// <summary>The first entries of a zip that were left out, as extra lines for a message.</summary>
	public static string _skipped_text(string[] skipped)
	{
		if (skipped.Length == 0)
			return "";
		string[] shown = skipped[..Math.Min(10, skipped.Length)];
		string outS = "\n\n" + Lang.Fill(Lang.T("Left out (%d):"), skipped.Length) + "\n- " + string.Join("\n- ", shown);
		if (skipped.Length > shown.Length)
			outS += "\n- ...";
		return outS;
	}

	// ------------------------------------------------------------------ one saved army file

	/// <summary>Asks for the name and description the exported file gets (filled in with the army's own), then where to save it.</summary>
	public void _export_army_file()
	{
		Army a = army();
		if (a == null)
			return;
		ArmyNameDialog.open_with(this, Lang.T("Export army file"), Lang.T("Save as..."),
				Lang.T("The file gets this name and description. The army in the program keeps its own."),
				a.army_name, a.description,
				n => ArmyFiles.name_use(n, a, a.saved_path, new GArray()),
				(n, desc) => CardActions.file_dialog(this, Lang.T("Export army file"), new[] { "*.json ; Saved armies" }, true,
						ArmyFiles.file_name_for(n, a.nation), path => export_army_file(a, path, n, desc)),
				"", null);
	}

	/// <summary>Writes the army file (".json" added when missing) and says so in the window. Returns "" or the error text.</summary>
	public string export_army_file(Army a, string path, string export_name, string export_description)
	{
		if (GdPath.Ext(path).ToLowerInvariant() != "json")
			path += ".json";
		string err = ArmyFiles.export_file(a, path, export_name, export_description);
		if (err != "")
			_set_status(Lang.T("Export failed") + ": " + err, true);
		else
			_set_status(Lang.Fill(Lang.T("Saved %s as %s"), export_name, path), false);
		return err;
	}

	private void _choose_army_file() =>
			CardActions.file_dialog(this, Lang.T("Import a saved army"), new[] { "*.json ; Saved armies" }, false, "", import_army_file);

	/// <summary>Copies a saved army file into the saved_army folder. When its name is already used, asks for another name
	/// (and description); when the saved file is the same (same name and nation), that window also offers to replace it.</summary>
	public void import_army_file(string source)
	{
		GDict res = ArmyFiles.load_file(source);
		var a = res["army"].As<Army>();
		if (a == null)
		{
			_set_status(res["error"].AsString(), true);
			return;
		}
		string target = ArmyFiles.path_for(a);
		if (ProjectSettings.GlobalizePath(target) == ProjectSettings.GlobalizePath(source))
		{
			_set_status(Lang.T("That file is already in the saved_army folder."), false);
			return;
		}
		string used = ArmyFiles.name_use(a.army_name, null, "", new GArray());
		if (used == "")
		{
			_copy_army_file(source, "", "");
			return;
		}
		System.Func<string, string> check = n => ArmyFiles.name_use(n, null, "", new GArray());
		bool same_file = FileAccess.FileExists(target);
		ArmyNameDialog d = ArmyNameDialog.open_with(this, Lang.T("Import a saved army"), Lang.T("Import"),
				Lang.Fill(Lang.T("The name %s is already used by %s. Import the army under another name%s."), a.army_name, used,
						same_file ? Lang.T(", or replace the saved one") : ""),
				a.army_name, a.description, check,
				(n, desc) => _copy_army_file(source, n, desc),
				same_file ? Lang.T("Replace the saved one") : "", () => _copy_army_file(source, "", ""));
		d.set_values(ArmyFiles.FreeName(a.army_name, check), a.description);
	}

	/// <summary>(GDScript defaults were new_name "", new_description "".)</summary>
	private void _copy_army_file(string source, string new_name, string new_description)
	{
		GDict r = ArmyFiles.import_file(source, new_name, new_description);
		if (r["error"].AsString() != "")
			_set_status(r["error"].AsString(), true);
		else
		{
			string p = r["path"].AsString();
			_set_status(Lang.Fill(Lang.T("Imported as %s. Load it into a player in Armies > Saved armies."),
					p[(Math.Max(p.LastIndexOf('/'), p.LastIndexOf('\\')) + 1)..]), false);
		}
		_data_changed();
	}

	public void _set_status(string text, bool bad)
	{
		_status.Text = text;
		UIUtil.set_color(_status, bad ? UIUtil.BAD : UIUtil.GOOD);
	}
}
