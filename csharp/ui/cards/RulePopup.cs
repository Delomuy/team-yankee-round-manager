using Godot;

/// <summary>
/// Shows what a special rule does. Any RichTextLabel that contains RulesDB.link(...) text becomes clickable
/// after RulePopup.connect_label(label). Layout: scenes/rule_popup.tscn.
/// </summary>
[GlobalClass]
public partial class RulePopup : RefCounted
{
	/// <summary>Makes the rule links inside `label` open the pop-up.</summary>
	public static void connect_label(RichTextLabel label)
	{
		label.MetaUnderlined = true;
		// a Godot connection (freed with the label), like GDScript's connect
		label.Connect(RichTextLabel.SignalName.MetaClicked, Callable.From<Variant>(meta => handle_meta(meta, label)));
	}

	/// <summary>Opens the pop-up if `meta` is a rule link (returns false for any other link).</summary>
	public static bool handle_meta(Variant meta, Node host)
	{
		string s = meta.ToString();
		if (!s.StartsWith("rule|"))
			return false;
		string[] parts = s.Split("|");
		if (parts.Length < 2)
			return false;
		open(parts[1], parts.Length > 2 ? parts[2] : "", host);
		return true;
	}

	/// <summary>`host` must be a node inside the window the pop-up should sit on top of (e.g. the label that was clicked),
	/// so it also works from inside the large card pop-up.</summary>
	public static void open(string rule_name, string nation, Node host)
	{
		var dlg = GD.Load<PackedScene>("res://scenes/rule_popup.tscn").Instantiate<AcceptDialog>();
		dlg.Title = rule_name;
		dlg.GetNode<RichTextLabel>("%Text").Text = RulesDB.describe_bbcode(rule_name, nation);
		host.AddChild(dlg);
		dlg.Confirmed += dlg.QueueFree;
		dlg.Canceled += dlg.QueueFree;
		dlg.PopupCentered();
	}
}
