using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Exports a card's models for 3D printing, geometry only (no paint, no textures), into one .zip named after the unit:
///   &lt;unit&gt;.3mf                 filament printing, one object per part, laid out side by side on the plate:
///                              the vehicles - from the user's STL files when the library has them (StlLibrary,
///                              always preferred: every part picked in StlChoiceDialog - hull, turret, gun, extras -
///                              its own object), else from the card's WARNO model (CardModels, turret straight ahead,
///                              gun level, no HQ commander figure: the hatch closed) as two objects, the hull and the
///                              turret with its gun (never split: the gun stays on the turret). War Thunder card models
///                              are never exported (user request 2026-11-28); get_last_notes() says what was left out.
///                              Infantry cards: the bare base of every team option (no static grass, no men)
///   &lt;unit&gt; - &lt;role&gt; &lt;n&gt;.obj    resin printing (infantry cards): every different infantryman (soldier + his weapons,
///                              posed as chosen in the 3D view) and every squad weapon (mortar, tripod MG ...) on its own
/// Units: millimetres at 1:100 (the card model files' scale: 15 mm miniatures). 3MF is Z up; the OBJ files are Y up
/// (the format's usual axes), each man standing on y = 0, centred on x / z. Triangles are written counter-clockwise
/// (outward normals) and duplicate vertices are welded, so slicers see closed shells where the model has them.
/// Use: PrintExport.ask_and_export(host, unit, button) (the card window's "Export 3D print..."), or
/// export_card_async (C#) / `await TYRules.job_result(PrintExport.export_card(...))` (GDScript) -> "" or an error text.
/// </summary>
[GlobalClass]
public partial class PrintExport : RefCounted
{
	/// <summary>What the last export left out (War Thunder models ...), for the message after it.</summary>
	private static List<string> _last_notes = new();

	public static string[] get_last_notes() => _last_notes.ToArray();

	private static PrintGeometry CS => new();          // a fresh one per call, like the GDScript version (no static Godot object)

	/// <summary>GDScript callers: a RollJob whose result is "" or an error text (see export_card_async).</summary>
	public static RollJob export_card(string id, string unit_name, string zip_path, GDict stl_picks) =>
			RollJob.Start(async () => (Variant)await export_card_async(id, unit_name, zip_path, stl_picks));

	/// <summary>Writes the zip. `stl_picks` = StlChoiceDialog's {vehicle: {kit, files}}: those STL parts replace the card
	/// model's vehicle. Loads every team option of an infantry card in turn (worker threads, a few frames each).</summary>
	public static async Task<string> export_card_async(string id, string unit_name, string zip_path, GDict stl_picks)
	{
		string base_name = safe_name(GdPath.Strip(unit_name) != "" ? unit_name : id);
		_last_notes = new List<string>();
		GDict e = CardModels.info(id);
		if (e.Count == 0 && stl_picks.Count == 0)
			return Lang.T("No 3D model for this card.");
		GArray opts = CardModels.A(e, "teams");
		var objects = new GArray();      // [{"name", "mesh", "zup"}] for the 3MF
		if (stl_picks.Count > 0)
		{
			GDict parts = await _read_stl_parts(stl_picks, base_name);
			if (parts.ContainsKey("error"))
				return parts["error"].AsString();
			foreach (Variant o in parts["objects"].AsGodotArray())
				objects.Add(o);
		}
		if (e.Count == 0)                // STL vehicles only (the card has no 3D model of its own)
			return _write_zip(zip_path, base_name, objects, new List<(string, GDict)>());
		string source = e.TryGetValue("source", out Variant sv) ? sv.AsString() : "";
		var men = new List<(string name, GDict mesh)>();     // for the OBJ files
		var seen_men = new HashSet<string>();                // body|pose|weapons
		var seen_bases = new HashSet<string>();              // base kind
		var role_count = new Dictionary<string, int>();
		int team_count = Math.Max(opts.Count, 1);
		for (int ti = 0; ti < team_count; ti++)
		{
			(Node3D node, string err) = await _load(id, opts.Count > 0 ? ti : -1);
			if (node == null)
				return err;
			var root = node.GetChild(0) as Node3D;          // the 1:100 mm level (CardModels._assemble)
			// CardModels._assemble: the vehicle first (when the card has one), the team on its base last
			bool has_vehicle = e.TryGetValue("model", out Variant mv) && mv.VariantType != Variant.Type.Nil && mv.AsString() != "";
			Node3D vehicle = has_vehicle && root.GetChildCount() > 0 ? root.GetChild(0) as Node3D : null;
			Node3D team = opts.Count > 0 && root.GetChildCount() > (has_vehicle ? 1 : 0)
					? root.GetChild(root.GetChildCount() - 1) as Node3D : null;
			if (ti == 0 && vehicle != null && stl_picks.Count > 0)
			{
				// the user's STL parts stand for the vehicle
			}
			else if (ti == 0 && vehicle != null && source != "warno")
				_last_notes.Add(Lang.T("The vehicle's 3D model comes from War Thunder, which is never exported. "
						+ "Add STL files for it to the STL library (tools/build_stl_library.py)."));
			else if (ti == 0 && vehicle != null)
			{
				// HQ cards: no commander figure (the hatch lid is only hidden by the paint shader: the print has it closed)
				var skip = new GArray();
				if (vehicle.HasMeta("commander"))
					skip.Add(CardModels.GV(vehicle.GetMeta("commander").AsGodotDictionary(), "fig", default));
				foreach (Node n in vehicle.FindChildren("commander", "Node3D", true, false))
					skip.Add(n);
				// WARNO: hull and turret apart, the gun kept on the turret (its "turret__gun__" parts are turret parts)
				var turret_parts = new GArray();
				foreach (Node n in vehicle.FindChildren("turret__*", "MeshInstance3D", true, false))
					if (!skip.Contains(n))
						turret_parts.Add(n);
				var skip_all = skip.Duplicate();
				foreach (Variant n in turret_parts)
					skip_all.Add(n);
				GDict hm = CS.Collect(vehicle, vehicle, skip_all, Array.Empty<string>());
				if (hm["v"].AsVector3Array().Length > 0)
					objects.Add(new GDict { ["name"] = base_name + (turret_parts.Count > 0 ? " - hull" : ""), ["mesh"] = hm });
				if (turret_parts.Count > 0)
				{
					GDict tm2 = CS.CollectAll(turret_parts, vehicle, skip);
					if (tm2["v"].AsVector3Array().Length > 0)
						objects.Add(new GDict { ["name"] = base_name + " - turret", ["mesh"] = tm2 });
				}
			}
			if (team != null)
			{
				GDict tm = ti < opts.Count ? opts[ti].AsGodotDictionary() : new GDict();
				string kind = tm.TryGetValue("base", out Variant bv) ? bv.AsString() : "base";
				Node men_node = team.FindChild("men", false, false);
				if (seen_bases.Add(kind))
				{
					GDict bm = CS.Collect(team, team, new GArray { men_node }, new[] { "team_grass" });
					if (bm["v"].AsVector3Array().Length > 0)
						objects.Add(new GDict { ["name"] = Lang.Fill("%s - base %s", base_name, _nice(kind)), ["mesh"] = bm });
				}
				if (men_node != null)
				{
					foreach (Node m in men_node.GetChildren())
					{
						if (!seen_men.Add(_man_key(m)))
							continue;
						GDict mm = CS.Collect(m, team, new GArray(), Array.Empty<string>());
						if (mm["v"].AsVector3Array().Length == 0)
							continue;
						string role = _role(m);
						role_count[role] = (role_count.TryGetValue(role, out int rc) ? rc : 0) + 1;
						men.Add((Lang.Fill("%s - %s %d", base_name, role, role_count[role]), CS.Stand(mm)));
					}
				}
			}
			node.QueueFree();
		}
		return _write_zip(zip_path, base_name, objects, men);
	}

	/// <summary>The zip: &lt;base&gt;.3mf with `objects`, an .obj per man. "" or an error text.</summary>
	private static string _write_zip(string zip_path, string base_name, GArray objects, List<(string name, GDict mesh)> men)
	{
		if (objects.Count == 0 && men.Count == 0)
			return _last_notes.Count > 0 ? string.Join("\n", _last_notes) : Lang.T("The 3D model has no geometry to export.");
		var files = new GDict();         // name in the zip -> bytes (in order; a repeated name replaces the earlier one)
		if (objects.Count > 0)
		{
			string tmp = ProjectSettings.GlobalizePath("user://print_export_tmp.3mf");
			string err = _write_3mf(tmp, objects, base_name);
			if (err != "")
				return err;
			files[base_name + ".3mf"] = FileAccess.GetFileAsBytes(tmp);
			DirAccess.RemoveAbsolute(tmp);
		}
		foreach (var m in men)
			files[m.name + ".obj"] = obj_text(m.mesh, m.name).ToUtf8Buffer();
		var zip = new ZipPacker();
		Error zerr = zip.Open(zip_path);
		if (zerr != Error.Ok)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), zip_path, (long)zerr);
		foreach (var kv in files)
		{
			zip.StartFile(kv.Key.AsString());
			zip.WriteFile(kv.Value.AsByteArray());
			zip.CloseFile();
		}
		zip.Close();
		return "";
	}

	/// <summary>Asks which STL models to use (StlChoiceDialog, when the card's vehicles have STL files), then where to save
	/// "&lt;unit&gt;.zip", exports, then says what the zip holds. `button` (may be null) shows the work.</summary>
	public static void ask_and_export(Node host, UnitData unit, Button button)
	{
		if (StlLibrary.vehicles_of(unit).Length > 0)
			StlChoiceDialog.open(host, unit, Callable.From<GDict>(picks => _ask_file(host, unit, button, picks)));
		else
			_ask_file(host, unit, button, new GDict());
	}

	private static void _ask_file(Node host, UnitData unit, Button button, GDict picks)
	{
		if (!GodotObject.IsInstanceValid(host))
			return;
		string name = safe_name(unit.display_name);
		CardActions.file_dialog(host, Lang.T("Export the 3D models for printing"), new[] { "*.zip ; ZIP files" }, true,
				name + ".zip", path => _export_to(host, unit, button, picks, path));
	}

	private static async void _export_to(Node host, UnitData unit, Button button, GDict picks, string path)
	{
		if (GdPath.Ext(path).ToLower() != "zip")
			path += ".zip";
		string text = "";
		if (button != null)
		{
			text = button.Text;
			button.Disabled = true;
			button.Text = Lang.T("Exporting...");
		}
		string err = await export_card_async(unit.id.ToString(), unit.display_name, path, picks);
		if (button != null && GodotObject.IsInstanceValid(button))
		{
			button.Disabled = false;
			button.Text = text;
		}
		if (!GodotObject.IsInstanceValid(host))
			return;
		if (err != "")
			UIUtil.message(host, Lang.T("Export 3D print"), err);
		else
		{
			string notes = _last_notes.Count > 0 ? "\n\n" + string.Join("\n", _last_notes) : "";
			UIUtil.message(host, Lang.T("Export 3D print"), Lang.Fill(Lang.T("Saved %s:\n%s"), path,
					string.Join("\n", zip_contents(path))) + notes);
		}
	}

	/// <summary>The names of the files in a zip, for the message after it (["a.3mf", "b.obj", ...]).</summary>
	public static string[] zip_contents(string zip_path)
	{
		var r = new ZipReader();
		if (r.Open(zip_path) != Error.Ok)
			return Array.Empty<string>();
		string[] outA = r.GetFiles();
		r.Close();
		return outA;
	}

	private static readonly string[] UNSAFE = { "\\", "/", ":", "*", "?", "\"", "<", ">", "|", "\n", "\r", "\t" };

	/// <summary>A file name from a unit name: no characters Windows refuses, no trailing dots / spaces.</summary>
	public static string safe_name(string s)
	{
		string outS = s;
		foreach (string ch in UNSAFE)
			outS = outS.Replace(ch, ch is "/" or "\\" or ":" or "|" ? "-" : "");
		outS = GdPath.Strip(outS).TrimEnd('.', ' ');
		return outS != "" ? outS : "model";
	}

	// ------------------------------------------------------------------------------------------------ loading
	/// <summary>The picked STL parts as 3MF objects (already Z up), read on a worker thread: {"objects": [...]} or {"error"}.</summary>
	private static async Task<GDict> _read_stl_parts(GDict picks, string base_name)
	{
		string dir = StlLibrary.folder();
		if (dir == "")
			return new GDict { ["error"] = Lang.Fill(Lang.T("The STL folder (%s with %s) was not found."), StlLibrary.folder_name(),
					StlLibrary.library_file()) };
		var jobs = new List<(string vehicle, string kit, string file)>();
		foreach (var kv in picks)
		{
			GDict p = kv.Value.AsGodotDictionary();
			GArray files = p.TryGetValue("files", out Variant fv) ? fv.AsGodotArray() : new GArray();
			foreach (Variant f in files)
				jobs.Add((kv.Key.AsString(), p.TryGetValue("kit", out Variant k) ? k.AsString() : "", f.AsString()));
		}
		var outD = new GDict();
		StlLibrary.kit("");                        // loads the library on this thread first
		bool several = picks.Count > 1;
		long task = WorkerThreadPool.AddTask(Callable.From(() =>
		{
			var objs = new GArray();
			foreach (var j in jobs)
			{
				GDict m = StlLibrary.read_part(dir, j.kit, j.file);
				if (m.ContainsKey("error"))
				{
					outD["error"] = m["error"];
					return;
				}
				string part = StlChoiceDialog.part_name(j.file);
				objs.Add(new GDict { ["name"] = Lang.Fill("%s - %s", base_name, several ? j.vehicle + " " + part : part),
						["mesh"] = m, ["zup"] = true });
			}
			outD["objects"] = objs;
		}), false, "STL parts");
		var tree = (SceneTree)Engine.GetMainLoop();
		while (!WorkerThreadPool.IsTaskCompleted(task))
			await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		WorkerThreadPool.WaitForTaskCompletion(task);
		return outD;
	}

	private static async Task<(Node3D node, string err)> _load(string id, int team)
	{
		bool done = false;
		Node3D node = null;
		string err = "";
		CardModels.load_model(id, Callable.From<Node3D, GDict, string>((n, _info, e) =>
		{
			node = n;
			err = e;
			done = true;
		}), false, team);                          // turret straight ahead, gun level: the way a kit is built
		var tree = (SceneTree)Engine.GetMainLoop();
		while (!done)
			await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		return (node, err);
	}

	private static string _man_key(Node m)
	{
		if (!m.HasMeta("man"))                      // a squad weapon: its (shared) mesh
		{
			var ids = new List<string>();
			foreach (Node n in m.FindChildren("*", "MeshInstance3D", true, false))
			{
				var mi = (MeshInstance3D)n;
				ids.Add(mi.Mesh != null ? ((long)mi.Mesh.GetInstanceId()).ToString() : "");
			}
			return "squad|" + string.Join(",", ids);
		}
		GDict cur = InfantryRig.current((Node3D)m);
		GDict data = CardModels.D(m.GetMeta("man").AsGodotDictionary(), "data");
		GDict w = CardModels.D(data, "weapons");
		var wk = new GArray();
		foreach (Variant k in w.Keys)
			wk.Add(k);
		wk.Sort();
		var ws = new List<string>();
		foreach (Variant k in wk)
			ws.Add(k.AsString() + "=" + w[k].AsString());
		return CardModels.GV(cur, "body", "").AsString() + "|" + CardModels.GV(cur, "pose", "").AsString() + "|" + string.Join(",", ws);
	}

	private static string _role(Node m)
	{
		if (!m.HasMeta("man"))
			return "squad weapon";
		GDict data = CardModels.D(m.GetMeta("man").AsGodotDictionary(), "data");
		string r = GdPath.Strip(CardModels.GV(data, "role", "").AsString());
		return r != "" ? _nice(r) : "soldier";
	}

	private static string _nice(string s) => GdPath.Strip(s.Replace("_", " "));

	// ------------------------------------------------------------------------------------------------ files
	public static string obj_text(GDict m, string name) => CS.ObjText(m, name);

	/// <summary>One 3MF (core spec: opens in Bambu Studio, PrusaSlicer, OrcaSlicer, Cura) with every object on the floor,
	/// in rows, centred on the plate (PrintGeometry.ThreeMf). "" or an error text.</summary>
	private static string _write_3mf(string path, GArray objects, string title)
	{
		GDict entries = CS.ThreeMf(objects, title);
		var zip = new ZipPacker();
		Error err = zip.Open(path);
		if (err != Error.Ok)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (long)err);
		foreach (var kv in entries)
		{
			zip.StartFile(kv.Key.AsString());
			zip.WriteFile(kv.Value.AsByteArray());
			zip.CloseFile();
		}
		zip.Close();
		return "";
	}
}
