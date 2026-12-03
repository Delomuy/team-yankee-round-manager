using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The folders where the program keeps its files, and opening them in the system's file explorer. Shown in Settings
/// (Program folders) and in Import, export and print (Folders tab). Run from the editor most files live in the
/// project (res://); an exported program writes to its user folder (user://), see each class's save_dir / folder.
/// </summary>
[GlobalClass]
public partial class ProgramFolders : RefCounted
{
	private const string RowScene = "res://scenes/folder_row.tscn";

	/// <summary>[{"name", "what", "path"}]: every folder, as an absolute path the system understands.</summary>
	public static GArray list()
	{
		bool editor = OS.HasFeature("editor");
		string program = editor ? ProjectSettings.GlobalizePath("res://") : OS.GetExecutablePath().GetBaseDir();
		GDict Row(string name, string what, string path) => new() { { "name", name }, { "what", what }, { "path", path } };
		return new GArray
		{
			Row("Program", "Where the program itself is.", program),
			Row("Unit data", "Cards, your own cards, formations and added nations, one folder per nation.",
					ProjectSettings.GlobalizePath(editor ? "res://data" : "user://custom_units")),
			Row("Saved armies", "One file per saved army.", ArmyFiles.folder_global()),
			Row("Battle statistics", "One file per battle that has ended.", BattleStats.folder_global()),
			Row("Card pictures", "Pictures named after the card id, like TU102.png.",
					ProjectSettings.GlobalizePath(CardImages.save_dir())),
			Row("Model icons", "Icons of the models in battle.", ProjectSettings.GlobalizePath(ModelIcons.save_dir())),
			Row("Flags and emblems", "Used on printed cards and in the program.",
					ProjectSettings.GlobalizePath(PrintAssets.save_dir())),
			Row("Settings and logs", "settings.cfg, the title picture and the run logs (logs/godot.log).",
					OS.GetUserDataDir()),
		};
	}

	/// <summary>Opens `path` in the file explorer (made first when it does not exist yet). -> "" or what went wrong.</summary>
	public static string open(string path)
	{
		if (!DirAccess.DirExistsAbsolute(path))
		{
			Error err = DirAccess.MakeDirRecursiveAbsolute(path);
			if (err != Error.Ok)
				return Lang.Fill(Lang.T("Could not make the folder %s (error %d)"), path, (long)err);
		}
		Error e = OS.ShellOpen(path);
		return e == Error.Ok ? "" : Lang.Fill(Lang.T("Could not open %s (error %d)"), path, (long)e);
	}

	/// <summary>One row (scenes/folder_row.tscn) per folder: name, what is in it, its path and an Open button. `width` =
	/// the space for the texts; `compact`: what is in it only as the tooltip (the Import, export and print window must
	/// fit). (GDScript default compact was false.)</summary>
	public static VBoxContainer rows(double width, bool compact)
	{
		VBoxContainer v = UIUtil.vbox(compact ? 2 : 4);
		Label status = UIUtil.label("", UIUtil.BAD);
		var scene = GD.Load<PackedScene>(RowScene);
		foreach (Variant fv in list())
		{
			GDict f = fv.AsGodotDictionary();
			var row = scene.Instantiate<Control>();
			var text = row.GetNode<VBoxContainer>("Row/Text");
			text.GetNode<Label>("Name").Text = Lang.t(f["name"].AsString());
			var what = text.GetNode<Label>("What");
			if (compact)
			{
				text.TooltipText = Lang.t(f["what"].AsString());
				what.Visible = false;
			}
			else
			{
				what.Text = Lang.t(f["what"].AsString());
				what.CustomMinimumSize = new Vector2((float)width, what.CustomMinimumSize.Y);
			}
			var p = text.GetNode<Label>("Path");
			p.Text = f["path"].AsString();
			p.CustomMinimumSize = new Vector2((float)width, p.CustomMinimumSize.Y);
			string path = f["path"].AsString();
			row.GetNode<Button>("Row/Open").Pressed += () => status.Text = open(path);
			v.AddChild(row);
		}
		UIUtil.wrap_label(status, width);
		v.AddChild(status);
		return v;
	}
}
