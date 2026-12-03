using System;
using Godot;

/// <summary>
/// The C# twins of UIActions (scripts/ui/ui_actions.gd, kept for the GDScript screens): a button, a question window,
/// a file box and a clickable card, taking C# callbacks. They build exactly the same nodes as the GDScript ones.
/// </summary>
internal static class CardActions
{
	/// <summary>A native file explorer to save (`save` true) or open one file; `on_selected(path)` gets the chosen path.</summary>
	public static FileDialog file_dialog(Node host, string title, string[] filters, bool save, string current_file,
			Action<string> on_selected)
	{
		var fd = new FileDialog();
		fd.Access = FileDialog.AccessEnum.Filesystem;
		fd.UseNativeDialog = true;
		fd.FileMode = save ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile;
		fd.Title = title;
		fd.Filters = filters;
		if (save && current_file != "")
			fd.CurrentFile = current_file;
		fd.FileSelected += path =>
		{
			fd.QueueFree();
			on_selected(path);
		};
		fd.Canceled += fd.QueueFree;
		host.AddChild(fd);
		fd.PopupCenteredRatio(0.7f);
		return fd;
	}

	/// <summary>A question window: `ok` runs `action`, Cancel does nothing (frees itself). Added to the root window.</summary>
	public static ConfirmationDialog confirm(Node host, string title, string text, string ok, Action action)
	{
		var dlg = new ConfirmationDialog();
		dlg.Title = title;
		dlg.DialogText = text;
		dlg.DialogAutowrap = true;
		dlg.MinSize = new Vector2I(520, 0);
		dlg.OkButtonText = ok;
		dlg.Confirmed += action;
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		(host.IsInsideTree() ? host.GetTree().Root : host).AddChild(dlg);
		dlg.PopupCentered();
		return dlg;
	}

	public static Button button(string text, Action handler)
	{
		var b = new Button();
		b.Text = text;
		b.Pressed += handler;
		return b;
	}

	/// <summary>A framed card that runs `action` when clicked (the nation cards of the Cards section).</summary>
	public static PanelContainer clickable_card(Control content, Color color, Action action, string tip)
	{
		PanelContainer frame = UIUtil.paper_frame(content, color, 10, 10, 8, 2, Colors.White, new Color(0, 0, 0, 0));
		frame.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
		frame.TooltipText = tip;
		frame.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
		_ignore_mouse(content);
		frame.GuiInput += ev =>
		{
			if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				action();
		};
		return frame;
	}

	private static void _ignore_mouse(Node n)
	{
		if (n is Control c)
			c.MouseFilter = Control.MouseFilterEnum.Ignore;
		foreach (Node ch in n.GetChildren())
			_ignore_mouse(ch);
	}
}
