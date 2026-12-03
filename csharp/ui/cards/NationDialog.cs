using System;
using Godot;
using TYHelper;

/// <summary>
/// "New nation...": adds a nation to the program (NationDB): its name as written on the cards, the name shown, the
/// file prefix of its files (made from the name) and the colour of its cards. Opened from the Cards tab, the card
/// import window, the card editor and the Formations overview. Emits `created(name)`.
/// Layout: scenes/nation_dialog.tscn (make()).
/// </summary>
[GlobalClass]
public partial class NationDialog : ConfirmationDialog
{
	[Signal] public delegate void createdEventHandler(string nation);

	public LineEdit _name;
	public LineEdit _label;
	public LineEdit _prefix;
	public ColorPickerButton _color;
	public Label _status;
	public bool _prefix_typed = false;

	public override void _Notification(int what)
	{
		if (what != NotificationSceneInstantiated)
			return;
		_name = GetNode<LineEdit>("%NationName");
		_label = GetNode<LineEdit>("%ShownAs");
		_prefix = GetNode<LineEdit>("%Prefix");
		_color = GetNode<ColorPickerButton>("%Colour");
		_status = GetNode<Label>("%Status");
		_color.Color = Color.FromHtml("#4a5a8a");
		_name.TextChanged += _on_name_changed;
		_prefix.TextChanged += t =>
		{
			_prefix_typed = true;
			_check();
		};
		GetOkButton().Pressed += _on_ok;
		Canceled += QueueFree;
		_check();
	}

	private void _on_name_changed(string text)
	{
		if (!_prefix_typed)
		{
			_prefix.SetBlockSignals(true);
			_prefix.Text = GdPath.Strip(text) != "" ? NationDB.prefix_for_name(text) : "";
			_prefix.SetBlockSignals(false);
		}
		_check();
	}

	public void _check()
	{
		string p = NationDB.add_problem(_name.Text, GdPath.Strip(_prefix.Text));
		_status.Text = p;
		GetOkButton().Disabled = p != "";
	}

	public void _on_ok()
	{
		string err = NationDB.add(_name.Text, _label.Text, GdPath.Strip(_prefix.Text), _color.Color);
		if (err != "")
		{
			_status.Text = err;
			return;
		}
		string nm = GdPath.Strip(_name.Text);
		Hide();
		EmitSignal(SignalName.created, nm);
		QueueFree();
	}

	/// <summary>Opens the window over `host`; `on_created` is called with the new nation's name (an invalid Callable =
	/// nothing).</summary>
	public static NationDialog open(Node host, Callable on_created)
	{
		NationDialog d = make();
		if (on_created.Target != null || on_created.Delegate != null)
			d.Connect(SignalName.created, on_created);
		host.AddChild(d);
		d.PopupCentered();
		return d;
	}

	/// <summary>The same, for C# callers.</summary>
	public static NationDialog open_with(Node host, Action<string> on_created)
	{
		NationDialog d = make();
		if (on_created != null)
			d.created += n => on_created(n);
		host.AddChild(d);
		d.PopupCentered();
		return d;
	}

	/// <summary>The window (scenes/nation_dialog.tscn), empty.</summary>
	public static NationDialog make() => GD.Load<PackedScene>("res://scenes/nation_dialog.tscn").Instantiate<NationDialog>();
}
