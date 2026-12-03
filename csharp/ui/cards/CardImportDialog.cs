using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// Cards > "Import cards...": makes cards from text copied from FowList's list view (CardTextImport, the same rules
/// as tools/convert_units.py) for any nation, also one added with "New nation...".
///   1. pick the nation (or add one), 2. paste the text or load a .txt file, 3. "Read the cards" shows every card
///   found with what will happen to it (new / replaces ...) and the converter's warnings, 4. untick cards you do not
///   want and press "Import". The cards are saved like cards made in the editor (data/&lt;prefix&gt;/&lt;prefix&gt;_custom_units.json).
/// Layout: scenes/card_import_dialog.tscn (make()); one scenes/import_card_row.tscn per card found.
/// </summary>
[GlobalClass]
public partial class CardImportDialog : ConfirmationDialog
{
	[Signal] public delegate void importedEventHandler(string[] ids);

	public GArray _nations = new();
	public OptionButton _nation_opt;
	public TextEdit _text;
	public VBoxContainer _list;
	public Label _warn;
	public Label _status;
	public GArray _found = new();          // unit dictionaries read from the text
	public GArray _ticks = new();          // CheckBox per found card
	public FileDialog _file_dialog;

	private static PackedScene CARD_ROW => GD.Load<PackedScene>("res://scenes/import_card_row.tscn");

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_nation_opt = GetNode<OptionButton>("%Nation");
		_text = GetNode<TextEdit>("%Text");
		_list = GetNode<VBoxContainer>("%List");
		_warn = GetNode<Label>("%Warn");
		_status = GetNode<Label>("%Status");
		GetNode<Button>("%NewNation").Pressed += () => NationDialog.open_with(this, _on_nation_created);
		GetNode<Button>("%LoadFile").Pressed += _on_load_file;
		GetNode<Button>("%Read").Pressed += read_cards;
		GetOkButton().Pressed += () => import_ticked();
		Canceled += QueueFree;
		_fill_nations("");
		_show_found();
	}

	private void _fill_nations(string select)
	{
		_nation_opt.Clear();
		_nations = NationDB.all();
		foreach (Variant n in _nations)
			UIUtil.add_nation_item(_nation_opt, n.AsString(), "");
		int at = _nations.IndexOf(select);
		if (at >= 0)
			_nation_opt.Select(at);
	}

	/// <summary>The nation picked ("" when there is none).</summary>
	public string nation()
	{
		int i = _nation_opt.Selected;
		return i >= 0 && i < _nations.Count ? _nations[i].AsString() : "";
	}

	/// <summary>Opens with `nation` picked.</summary>
	public void set_nation(string n) => _fill_nations(n);

	/// <summary>Puts `t` in the text box (AcceptDialog has its own set_text, hence the name).</summary>
	public void set_cards_text(string t) => _text.Text = t;

	private void _on_nation_created(string n)
	{
		_fill_nations(n);
		if (_found.Count > 0)
			read_cards();
	}

	private void _on_load_file()
	{
		if (_file_dialog == null)
		{
			_file_dialog = new FileDialog();
			_file_dialog.FileMode = FileDialog.FileModeEnum.OpenFile;
			_file_dialog.Access = FileDialog.AccessEnum.Filesystem;
			_file_dialog.Title = "Load cards copied from FowList";
			_file_dialog.Filters = new[] { "*.txt ; Text" };
			_file_dialog.UseNativeDialog = true;
			_file_dialog.FileSelected += p =>
			{
				_text.Text = FileAccess.GetFileAsString(p);
				read_cards();
			};
			AddChild(_file_dialog);
		}
		_file_dialog.PopupCenteredRatio(0.7f);
	}

	/// <summary>Reads the text and lists the cards found.</summary>
	public void read_cards()
	{
		if (nation() == "")
		{
			_status.Text = "Pick the nation of the cards first (or add one with New nation...).";
			return;
		}
		GDict res = CardTextImport.parse(_text.Text, nation());
		_found = res["units"].AsGodotArray();
		string[] w = res["warnings"].AsStringArray();
		_warn.Text = w.Length == 0 ? "" : "Check:\n- " + string.Join("\n- ", w);
		_status.Text = "";
		_show_found();
	}

	/// <summary>What importing card `d` would do: "new", "replaces your card" or "replaces the original card".</summary>
	public static string fate(GDict d)
	{
		string id = d.TryGetValue("id", out Variant v) ? v.AsString() : "";
		if (UnitDatabase.Instance.get_unit(new StringName(id)) == null)
			return "new";
		if (UnitDatabase.Instance.has_original(id))
			return "replaces the original card (Restore original brings it back)";
		return "replaces your card";
	}

	private void _show_found()
	{
		UIUtil.clear_children(_list);
		_ticks.Clear();
		if (_found.Count == 0)
			_list.AddChild(UIUtil.note("Nothing read yet. Paste the text and press 'Read the cards'."));
		foreach (Variant dv in _found)
		{
			GDict d = dv.AsGodotDictionary();
			var row = CARD_ROW.Instantiate<Control>();
			var cb = row.GetNode<CheckBox>("%Tick");
			_ticks.Add(cb);
			int sizes = d.TryGetValue("options", out Variant ov) ? ov.AsGodotArray().Count : 0;
			int weapons = d["weapons"].AsGodotArray().Count;
			bool attach = d.TryGetValue("is_attachment", out Variant av) && av.AsBool();
			string text = Lang.Fill(Lang.T("%s  %s   (%s, %d size%s, %d weapon%s%s)"), d["id"].AsString(), d["name"].AsString(),
					d["category"].AsString(), sizes, sizes == 1 ? "" : "s", weapons, weapons == 1 ? "" : "s", attach ? ", transport" : "");
			var l = row.GetNode<Label>("%Text");
			l.Text = text;
			l.TooltipText = text;
			string f = fate(d);
			string shortText = f == "new" ? "new" : (f.StartsWith("replaces the original") ? "replaces original" : "replaces yours");
			var fl = row.GetNode<Label>("%Fate");
			fl.Text = shortText;
			UIUtil.set_color(fl, f == "new" ? UIUtil.GOOD : UIUtil.WARN);
			fl.TooltipText = f;
			_list.AddChild(row);
		}
		GetOkButton().Disabled = _found.Count == 0;
	}

	/// <summary>Saves the ticked cards. Returns how many were imported.</summary>
	public int import_ticked()
	{
		var chosen = new GArray();
		var ids = new System.Collections.Generic.List<string>();
		for (int i = 0; i < _found.Count; i++)
		{
			if (i < _ticks.Count && _ticks[i].As<CheckBox>().ButtonPressed)
			{
				chosen.Add(_found[i]);
				ids.Add(_found[i].AsGodotDictionary()["id"].AsString());
			}
		}
		if (chosen.Count == 0)
		{
			_status.Text = "No card is ticked.";
			return 0;
		}
		string err = UnitDatabase.Instance.save_custom_many(chosen);
		if (err != "")
		{
			_status.Text = err;
			return 0;
		}
		EmitSignal(SignalName.imported, ids.ToArray());
		Hide();
		QueueFree();
		return chosen.Count;
	}

	/// <summary>Opens the window over `host` with `nation_name` picked. (GDScript default was nation_name "".)</summary>
	public static CardImportDialog open(Node host, string nation_name)
	{
		CardImportDialog d = make();
		host.AddChild(d);
		d.set_nation(nation_name);
		d.PopupCentered();
		return d;
	}

	/// <summary>The window (scenes/card_import_dialog.tscn), with no cards read.</summary>
	public static CardImportDialog make() => GD.Load<PackedScene>("res://scenes/card_import_dialog.tscn").Instantiate<CardImportDialog>();
}
