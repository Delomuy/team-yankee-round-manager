using System;
using Godot;
using TYHelper;

/// <summary>
/// Asks for an army's name and description before it is saved, exported or imported under another name. The name is
/// checked while typing (`check`: name -&gt; "" or where it is already used, normally ArmyFiles.name_use): a repeated or
/// empty name cannot be OK'd, and "Use &lt;free name&gt;" fills in one that is free. An optional extra button (`extra`) is
/// for a second way out, like replacing the saved army with that name when importing.
/// Layout: scenes/army_name_dialog.tscn. C# callers use open_with (delegates); GDScript calls open with Callables, which
/// must be plain object + method Callables (C# receives GDScript lambdas as null).
/// </summary>
[GlobalClass]
public partial class ArmyNameDialog : ConfirmationDialog
{
	public const float WIDTH = 480f;

	public LineEdit _name;
	public TextEdit _desc;
	public Label _problem;
	public Button _free;
	private Func<string, string> _check;
	private Action<string, string> _on_ok;
	private Action _on_extra;

	/// <summary>For GDScript: `on_ok` gets (name, description); `on_extra` () when the extra button (text `extra`, "" =
	/// none) is pressed (an invalid Callable = nothing).</summary>
	public static ArmyNameDialog open(Node host, string title_text, string ok_text, string intro, string army_name,
			string description, Callable check, Callable on_ok, string extra, Callable on_extra) =>
		open_with(host, title_text, ok_text, intro, army_name, description, n => check.Call(n).ToString(),
				(n, d) => on_ok.Call(n, d), extra, () =>
				{
					if (on_extra.Target != null || on_extra.Delegate != null)
						on_extra.Call();
				});

	/// <summary>`on_ok` gets (name, description); `on_extra` () when the extra button (text `extra`, "" = none) is
	/// pressed.</summary>
	internal static ArmyNameDialog open_with(Node host, string title_text, string ok_text, string intro, string army_name,
			string description, Func<string, string> check, Action<string, string> on_ok, string extra, Action on_extra)
	{
		var d = GD.Load<PackedScene>("res://scenes/army_name_dialog.tscn").Instantiate<ArmyNameDialog>();
		d._build(title_text, ok_text, intro, army_name, description, check, on_ok, extra, on_extra);
		(host.IsInsideTree() ? host.GetWindow() : host).AddChild(d);
		d.PopupCentered();
		UIUtil.settle_popup(d);
		d._name.GrabFocus();
		d._name.SelectAll();
		return d;
	}

	private void _build(string title_text, string ok_text, string intro, string army_name, string description,
			Func<string, string> check, Action<string, string> on_ok, string extra, Action on_extra)
	{
		Title = title_text;
		OkButtonText = ok_text;
		_check = check;
		_on_ok = on_ok;
		_on_extra = on_extra;
		var intro_label = GetNode<Label>("%Intro");
		intro_label.Text = intro;
		intro_label.Visible = intro != "";
		_name = GetNode<LineEdit>("%ArmyName");
		_name.Text = army_name;
		_name.TextChanged += _t => _update();
		_name.TextSubmitted += _t =>
		{
			if (!GetOkButton().Disabled)
				_take();
		};
		_problem = GetNode<Label>("%Problem");
		_free = GetNode<Button>("%UseFree");
		_free.Pressed += () =>
		{
			_name.Text = suggestion();
			_update();
		};
		_desc = GetNode<TextEdit>("%Description");
		_desc.Text = description;
		if (extra != "")
		{
			AddButton(extra, true, "extra");
			CustomAction += action =>
			{
				if (action == "extra")
				{
					Hide();
					QueueFree();
					_on_extra?.Invoke();
				}
			};
		}
		GetOkButton().Pressed += _take;
		Canceled += QueueFree;
		_update();
	}

	/// <summary>What is wrong with the typed name: "" when it can be used.</summary>
	public string problem()
	{
		string n = GdPath.Strip(_name.Text);
		if (n == "")
			return Lang.T("The army needs a name.");
		string used = _check(n);
		return used != "" ? Lang.Fill(Lang.T("This name is already used by %s."), used) : "";
	}

	/// <summary>A free name made from the typed one ("Red Guard (2)").</summary>
	public string suggestion() => ArmyFiles.FreeName(_name.Text, _check);

	public void set_values(string army_name, string description)
	{
		_name.Text = army_name;
		_desc.Text = description;
		_update();
	}

	private void _update()
	{
		string p = problem();
		_problem.Text = p;
		_problem.Visible = p != "";
		GetOkButton().Disabled = p != "";
		_free.Visible = p != "" && GdPath.Strip(_name.Text) != "";
		if (_free.Visible)
			_free.Text = Lang.Fill(Lang.T("Use \"%s\""), suggestion());
	}

	/// <summary>OK: hands the name and description over (only while the name is free).</summary>
	public void _take()
	{
		if (problem() != "")
		{
			_update();
			return;
		}
		string n = GdPath.Strip(_name.Text);
		string d = _desc.Text;
		Hide();
		QueueFree();
		_on_ok(n, d);
	}
}
