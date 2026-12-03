using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// "Flags and emblems...": the flag behind a nation's printed cards and its emblems (PrintAssets). A nation can have
/// several emblems (e.g. the US army star and the navy emblem); the default one is printed beside every card name,
/// and a card can use another one (card window > "Emblem when printed"). Opened from the Cards section and from
/// CardPrintDialog. Layout: scenes/flags_emblems_dialog.tscn (make()); one scenes/emblem_tile.tscn per emblem.
/// </summary>
[GlobalClass]
public partial class FlagsEmblemsDialog : AcceptDialog
{
	public OptionButton _nation_opt;
	public GArray _nations = new();
	public TextureRect _flag_rect;
	public Label _flag_note;
	public HFlowContainer _emblems;
	public Label _status;
	public FileDialog _file_dialog;
	public string _picking = "";               // "flag" or "emblems"

	private static PackedScene EMBLEM_TILE => GD.Load<PackedScene>("res://scenes/emblem_tile.tscn");

	/// <summary>(GDScript default was nation "".)</summary>
	public static FlagsEmblemsDialog open(Node host, string nation)
	{
		FlagsEmblemsDialog d = make();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);     // inside an open dialog: its child
		d.select_nation(nation);
		d.PopupCentered();
		d.shrink_to_content();
		return d;
	}

	/// <summary>The window (scenes/flags_emblems_dialog.tscn) with every nation in its drop-down.</summary>
	public static FlagsEmblemsDialog make() => GD.Load<PackedScene>("res://scenes/flags_emblems_dialog.tscn").Instantiate<FlagsEmblemsDialog>();

	/// <summary>Fits the window to its content inside the screen (UIUtil.settle_popup).</summary>
	public void shrink_to_content() => UIUtil.settle_popup(this);

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_nation_opt = GetNode<OptionButton>("%Nation");
		_flag_rect = GetNode<TextureRect>("%Flag");
		_flag_note = GetNode<Label>("%FlagNote");
		_emblems = GetNode<HFlowContainer>("%Emblems");
		_status = GetNode<Label>("%Status");
		Title = Lang.T("Flags and emblems");
		Confirmed += QueueFree;
		Canceled += QueueFree;
		foreach (string n in UnitDatabase.Instance.get_nations())
		{
			_nations.Add(n);
			UIUtil.add_nation_item(_nation_opt, n, "");
		}
		_nation_opt.ItemSelected += i => refresh();
		GetNode<Button>("%ChooseFlag").Pressed += () => _pick("flag");
		GetNode<Button>("%RemoveFlag").Pressed += () =>
		{
			PrintAssets.clear_flag(nation());
			refresh();
		};
		GetNode<Button>("%AddEmblems").Pressed += () => _pick("emblems");
	}

	public string nation() =>
			_nation_opt.Selected >= 0 && _nation_opt.Selected < _nations.Count ? _nations[_nation_opt.Selected].AsString() : "";

	public void select_nation(string n)
	{
		int i = _nations.IndexOf(n);
		if (i >= 0)
			_nation_opt.Select(i);
		refresh();
	}

	public void refresh()
	{
		string n = nation();
		Texture2D flag = PrintAssets.flag_texture(n);
		_flag_rect.Texture = flag;
		_flag_note.Text = flag == null ? "No flag yet: the cards get a plain background in the nation colour." : "";
		UIUtil.clear_children(_emblems);
		string[] names = PrintAssets.emblems(n);
		if (names.Length == 0)
			_emblems.AddChild(UIUtil.note("No emblems yet: the card names are printed without one."));
		var group = new ButtonGroup();
		string default_name = PrintAssets.default_emblem(n);
		foreach (string e in names)
		{
			var tile = EMBLEM_TILE.Instantiate<Control>();          // scenes/emblem_tile.tscn
			tile.GetNode<TextureRect>("%Picture").Texture = PrintAssets.emblem_texture(n, e);
			var sb = (StyleBoxFlat)tile.GetNode<PanelContainer>("%Back").GetThemeStylebox("panel");
			sb.BgColor = CardTile.nation_color_for(n);           // emblems are often white: show them on the nation colour
			tile.GetNode<Label>("%EmblemName").Text = e;
			var def = tile.GetNode<CheckBox>("%Default");
			def.ButtonPressed = e == default_name;
			def.ButtonGroup = group;
			def.Toggled += on =>
			{
				if (on)
					PrintAssets.set_default_emblem(n, e);
			};
			tile.GetNode<Button>("%Remove").Pressed += () =>
			{
				PrintAssets.remove_emblem(n, e);
				refresh();
			};
			_emblems.AddChild(tile);
		}
		if (Visible)
			shrink_to_content();
	}

	private void _pick(string what)
	{
		_picking = what;
		if (_file_dialog == null)
		{
			_file_dialog = new FileDialog();
			_file_dialog.Access = FileDialog.AccessEnum.Filesystem;
			_file_dialog.UseNativeDialog = true;
			_file_dialog.Filters = new[] { "*.png, *.jpg, *.jpeg, *.webp, *.svg ; Images" };
			_file_dialog.FileSelected += p => _chosen(new[] { p });
			_file_dialog.FilesSelected += _chosen;
			AddChild(_file_dialog);
		}
		_file_dialog.FileMode = what == "flag" ? FileDialog.FileModeEnum.OpenFile : FileDialog.FileModeEnum.OpenFiles;
		_file_dialog.Title = what == "flag" ? Lang.Fill(Lang.T("Choose the flag of %s"), RulesDB.nation_label(nation()))
				: Lang.Fill(Lang.T("Choose emblems of %s"), RulesDB.nation_label(nation()));
		_file_dialog.PopupCenteredRatio(0.7f);
	}

	private void _chosen(string[] paths)
	{
		string n = nation();
		var errors = new List<string>();
		if (_picking == "flag" && paths.Length > 0)
		{
			string err = PrintAssets.set_flag(n, paths[0]);
			if (err != "")
				errors.Add(err);
		}
		else if (_picking == "emblems")
		{
			foreach (string p in paths)
			{
				GDict res = PrintAssets.add_emblem(n, p, "");
				if (res["error"].AsString() != "")
					errors.Add(res["error"].AsString());
			}
		}
		_status.Text = string.Join("\n", errors);
		UIUtil.set_color(_status, UIUtil.BAD);
		refresh();
	}
}
