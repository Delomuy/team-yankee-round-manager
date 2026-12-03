using Godot;
using TYHelper;

/// <summary>
/// "Model list..." (Import, export and print, ExportDialog): shows the models of an army and how many of each
/// (ArmyModelList) as text that can be copied to the clipboard or saved as a .txt file.
/// Layout: scenes/model_list_dialog.tscn (make()).
/// </summary>
[GlobalClass]
public partial class ModelListDialog : AcceptDialog
{
	public Army _army;
	public string _text = "";
	public Label _status;

	public static ModelListDialog open(Node host, Army army)
	{
		ModelListDialog d = make();
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d._build(army);
		d.PopupCentered();
		UIUtil.settle_popup(d);
		return d;
	}

	/// <summary>The window (scenes/model_list_dialog.tscn); _build(army) fills it.</summary>
	public static ModelListDialog make() => GD.Load<PackedScene>("res://scenes/model_list_dialog.tscn").Instantiate<ModelListDialog>();

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_status = GetNode<Label>("%Status");
		Confirmed += QueueFree;
		Canceled += QueueFree;
		CustomAction += _on_action;
	}

	public void _build(Army army)
	{
		_army = army;
		_text = ArmyModelList.text(army);
		Title = Lang.T("Model list");
		OkButtonText = Lang.T("Close");
		AddButton(Lang.T("Copy to clipboard"), false, "copy");
		AddButton(Lang.T("Save as .txt..."), false, "save");
		GetNode<TextEdit>("%Text").Text = _text;
	}

	private void _on_action(StringName action)
	{
		if (action == "copy")
		{
			DisplayServer.ClipboardSet(_text);
			_status.Text = Lang.T("Copied to the clipboard.");
			_status.AddThemeColorOverride("font_color", UIUtil.GOOD);
		}
		else if (action == "save")
			_choose_file();
	}

	/// <summary>GDScript validate_filename(): edges stripped, : / \ ? * " | % &lt; &gt; turned into _.</summary>
	private static string ValidateFilename(string s)
	{
		string name = GdPath.Strip(s);
		foreach (string c in new[] { ":", "/", "\\", "?", "*", "\"", "|", "%", "<", ">" })
			name = name.Replace(c, "_");
		return name;
	}

	private void _choose_file()
	{
		string bas = _army.army_name != "" ? ValidateFilename(_army.army_name) : "army";
		CardActions.file_dialog(this, Lang.T("Save model list"), new[] { "*.txt ; Text files" }, true, bas + " models.txt", save_to);
	}

	/// <summary>Writes the list to `path` (".txt" added when missing) and says so in the window.</summary>
	public void save_to(string path)
	{
		if (GdPath.Ext(path).ToLowerInvariant() != "txt")
			path += ".txt";
		using FileAccess f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (f == null)
		{
			_status.Text = Lang.Fill(Lang.T("Could not write %s"), path);
			_status.AddThemeColorOverride("font_color", UIUtil.BAD);
			return;
		}
		f.StoreString(_text);
		f.Close();
		_status.Text = Lang.Fill(Lang.T("Saved to %s"), path);
		_status.AddThemeColorOverride("font_color", UIUtil.GOOD);
	}
}
