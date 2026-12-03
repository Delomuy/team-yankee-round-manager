using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// "Export 3D print..." of a card whose vehicles have STL files (StlLibrary, user request 2026-11-28: "when having
/// multiple model options let me decide what models to use"): per vehicle a tick box (export it or not), the model
/// option (kit) and its parts - one hull, one turret / gun (or none), any extras - preset from the library or from
/// the last choice for that vehicle (StlLibrary.choice), which OK stores again.
/// open(host, unit, on_ok): on_ok(picks) with picks = {vehicle: {"kit": id, "files": [paths in the STL folder]}}.
/// Layout: scenes/stl_choice_dialog.tscn, one scenes/stl_vehicle.tscn per vehicle; the part pickers are added here.
/// </summary>
[GlobalClass]
public partial class StlChoiceDialog : RefCounted
{
	private const double WIDTH = 640.0;
	private const string VEHICLE = "res://scenes/stl_vehicle.tscn";

	/// <summary>One vehicle's row: its tick box, model option drop-down and part pickers.</summary>
	private sealed class Row
	{
		public string name;
		public CheckBox use;
		public OptionButton model;
		public VBoxContainer parts;
		public List<Group> groups = new();
	}

	/// <summary>One group of parts (Hull, Turret ...): a drop-down ("one") or tick boxes.</summary>
	private sealed class Group
	{
		public string name;
		public GArray files;
		public string pick;
		public OptionButton option;
		public int first;
		public List<CheckBox> ticks;
	}

	/// <summary>`on_ok` gets the picks (a Dictionary, see above).</summary>
	public static void open(Node host, UnitData unit, Callable on_ok)
	{
		string[] vehicles = StlLibrary.vehicles_of(unit);
		var dlg = GD.Load<PackedScene>("res://scenes/stl_choice_dialog.tscn").Instantiate<ConfirmationDialog>();
		dlg.Title = Lang.T("Export 3D print: choose the STL models");
		dlg.OkButtonText = Lang.T("Export...");
		var scroll = dlg.GetNode<ScrollContainer>("%Scroll");
		var content = dlg.GetNode<VBoxContainer>("%Content");
		dlg.GetNode<Label>("%Intro").Text = Lang.Fill(Lang.T("These vehicles have STL files in %s. Every part you pick is its own object "
				+ "in the .3mf (hull, turret, gun and extras side by side on the plate)."), StlLibrary.folder());
		var rows = new List<Row>();
		foreach (string name in vehicles)
		{
			var row = new Row { name = name };
			var frame = GD.Load<PackedScene>(VEHICLE).Instantiate<PaperPanel>();     // scenes/stl_vehicle.tscn
			var use = frame.GetNode<CheckBox>("%Use");
			use.Text = name;
			GDict ch = StlLibrary.choice(name);
			use.ButtonPressed = (ch.TryGetValue("export", out Variant ex) ? ex : true).AsBool();
			var model = frame.GetNode<OptionButton>("%Model");
			GArray opts = StlLibrary.options(name);
			foreach (Variant o in opts)
				model.AddItem(StlLibrary.option_title(o.AsGodotDictionary()));
			var parts = frame.GetNode<VBoxContainer>("%Parts");
			row.use = use;
			row.model = model;
			row.parts = parts;
			GDict saved = StlLibrary.choice(name);
			int start = saved.TryGetValue("option", out Variant sv) ? sv.AsInt32() : 0;
			if (start < 0 || start >= opts.Count)
				start = 0;
			model.Select(start);
			int saved_option = saved.TryGetValue("option", out Variant so) ? so.AsInt32() : -1;
			_fill(row, opts[start].AsGodotDictionary(),
					saved_option == start ? (saved.TryGetValue("pick", out Variant pk) ? pk.AsGodotDictionary() : new GDict()) : new GDict());
			model.ItemSelected += i => _fill(row, opts[(int)i].AsGodotDictionary(), new GDict());
			use.Toggled += on =>
			{
				model.Disabled = !on;
				parts.Modulate = new Color(parts.Modulate, on ? 1.0f : 0.4f);
			};
			model.Disabled = !use.ButtonPressed;
			parts.Modulate = new Color(parts.Modulate, use.ButtonPressed ? 1.0f : 0.4f);
			content.AddChild(frame);
			rows.Add(row);
		}
		dlg.Confirmed += () =>
		{
			var picks = new GDict();
			foreach (Row row in rows)
			{
				string name = row.name;
				int oi = row.model.Selected;
				GDict opt = StlLibrary.options(name)[oi].AsGodotDictionary();
				GDict chosen = _picked(row);
				bool on = row.use.ButtonPressed;
				StlLibrary.set_choice(name, new GDict { ["option"] = oi, ["kit"] = opt["kit"], ["pick"] = chosen, ["export"] = on });
				var files = new List<string>();
				foreach (var kv in chosen)
					foreach (Variant f in kv.Value.AsGodotArray())
						files.Add(f.AsString());
				if (on && files.Count > 0)
					picks[name] = new GDict { ["kit"] = opt["kit"].AsString(), ["files"] = files.ToArray() };
			}
			dlg.QueueFree();
			on_ok.Call(picks);
		};
		dlg.Canceled += dlg.QueueFree;
		(host.IsInsideTree() ? host.GetTree().Root : host).AddChild(dlg);
		dlg.PopupCentered();
		UIUtil.fit_popup(dlg, scroll, content, 700.0);
	}

	/// <summary>The part pickers of one model option. `pick` = {group: [files]} to show ticked ({} = the option's defaults).</summary>
	private static void _fill(Row row, GDict opt, GDict pick)
	{
		VBoxContainer parts = row.parts;
		foreach (Node c in parts.GetChildren())
			c.QueueFree();
		GDict want = pick.Count > 0 ? pick : (opt.TryGetValue("pick", out Variant op) ? op.AsGodotDictionary() : new GDict());
		var groups = new List<Group>();
		GDict kit = StlLibrary.kit(opt["kit"].AsString());
		GArray kit_groups = kit.TryGetValue("groups", out Variant kg) ? kg.AsGodotArray() : new GArray();
		foreach (Variant gv in kit_groups)
		{
			GDict g = gv.AsGodotDictionary();
			string gname = g["name"].AsString();
			GArray files = g.TryGetValue("files", out Variant fv) ? fv.AsGodotArray() : new GArray();
			GArray chosen = want.TryGetValue(gname, out Variant cv) ? cv.AsGodotArray() : new GArray();
			HBoxContainer line = UIUtil.hbox(6);
			Label title = UIUtil.label(Lang.T(gname) + ":", AppTheme.INK);
			title.CustomMinimumSize = new Vector2(70, title.CustomMinimumSize.Y);
			title.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
			line.AddChild(title);
			var entry = new Group { name = gname, files = files,
					pick = g.TryGetValue("pick", out Variant pv) ? pv.AsString() : "one" };
			if (entry.pick == "one")
			{
				OptionButton o = UIUtil.narrow(new OptionButton(), WIDTH - 90.0);
				int first = 0;
				if ((g.TryGetValue("optional", out Variant ov) ? ov : true).AsBool())
				{
					o.AddItem(Lang.T("(none)"));
					first = 1;
				}
				foreach (Variant f in files)
				{
					o.AddItem(part_name(f.AsString()));
					o.SetItemTooltip(o.ItemCount - 1, f.AsString());
				}
				int sel = 0;
				if (chosen.Count > 0 && files.Contains(chosen[0]))
					sel = files.IndexOf(chosen[0]) + first;
				o.Select(sel);
				entry.option = o;
				entry.first = first;
				line.AddChild(o);
			}
			else
			{
				var flow = new HFlowContainer();
				flow.CustomMinimumSize = new Vector2((float)(WIDTH - 90.0), flow.CustomMinimumSize.Y);
				flow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
				var ticks = new List<CheckBox>();
				foreach (Variant f in files)
				{
					CheckBox cb = UIUtil.check(part_name(f.AsString()), chosen.Contains(f));
					cb.TooltipText = f.AsString();
					UIUtil.ink_text(cb);
					flow.AddChild(cb);
					ticks.Add(cb);
				}
				entry.ticks = ticks;
				line.AddChild(flow);
			}
			parts.AddChild(line);
			groups.Add(entry);
		}
		row.groups = groups;
	}

	/// <summary>{group: [files]} as picked in the row now.</summary>
	private static GDict _picked(Row row)
	{
		var outD = new GDict();
		foreach (Group g in row.groups)
		{
			GArray files = g.files;
			var got = new GArray();
			if (g.option != null)
			{
				int i = g.option.Selected - g.first;
				if (i >= 0 && i < files.Count)
					got.Add(files[i]);
			}
			else
			{
				for (int k = 0; k < g.ticks.Count; k++)
					if (g.ticks[k].ButtonPressed)
						got.Add(files[k]);
			}
			outD[g.name] = got;
		}
		return outD;
	}

	/// <summary>A part's name for the lists: the file name without the "1-100 " start and the extension.</summary>
	public static string part_name(string path)
	{
		string n = GdPath.Base(path.GetFile());
		if (n.ToLower().StartsWith("1-100 ", System.StringComparison.Ordinal))
			n = n.Substring(6);
		return n;
	}
}
