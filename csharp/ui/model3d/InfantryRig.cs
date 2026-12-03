using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The infantry teams of the card models, posed here the way WARNO does it: every soldier model is read once (skinned:
/// skeleton + mesh, the thick figures of the card pictures) and posed at run time from an animation frame, each man with
/// his weapons as separate models on his hand / back bones, the squad weapon (mortar, tripod MG ...) on its own.
/// Nothing is baked: any soldier, any pose, changeable while the program runs.
/// Files: card_models/infantry/ (the Asset Explorer's card_render/infantry_rig.py - formats and maths there):
///   style.json             thick-figure settings: weapon cross-section scale S, hand / torso thickness, IK reach
///   teams/&lt;team&gt;.json      per man: place, body, pose, weapons, the bodies / poses he may switch to; squad weapons
///   soldiers/&lt;s&gt;.json/.bin skeleton (names, parents, bind matrices) + bind-pose mesh, 4 bone influences per vertex
///   poses/&lt;p&gt;.json         a WARNO animation frame: bone name -> world matrix
///   weapons/&lt;w&gt;.json/.bin  a weapon as modelled: mount bind, grip, preset on the hand, mesh
/// Posing (inf_figures.Figures.figure): skinning matrices from the pose and the soldier's bind pose, the weapons on
/// arme_1 (hands, preset applied, cross-section scaled about the grip) / arme_2 (slung, out from the thick back), then
/// the hands moved onto the weapon with a two-bone IK (_support_hand). A man is a Node3D (meta "man") holding a
/// Skeleton3D whose bone poses are the skinning matrices (identity binds), the soldier mesh and the weapon meshes.
/// The model / pose chosen for a man (set_man) is kept in user://infantry_men.cfg, per card, team option and man.
/// </summary>
[GlobalClass]
public partial class InfantryRig : RefCounted
{
	public const string DIR = "infantry";
	public const string CHOICES_FILE = "user://infantry_men.cfg";

	private static readonly GDict _json = new();       // path -> parsed json
	private static readonly GDict _bins = new();       // path -> PackedByteArray
	private static readonly GDict _meshes = new();     // "<json path>|<variant>" -> ArrayMesh
	private static readonly GDict _guns = new();       // weapon json path -> PackedVector3Array (as modelled: the IK's surface)
	private static readonly GDict _choices = new();    // "card|team|man" -> {"body", "pose"}
	private static bool _choices_loaded;

	/// <summary>The user's own animations (user request 2026-11-28): edited by hand in Blender, one file per animation
	/// (the Asset Explorer's card_render/infantry_blend.py made them), exported by its export_poses.py into USER_DIR:
	/// index.json {"unused": [poses], "animations": {pose: {"weapons": {weapon: file}, "excluded": [weapons]}}} and per
	/// (pose, weapon) {"bones": {bone: world matrix 3x4}, "gun": the held weapon's place}. Such a man is posed exactly as
	/// in Blender (no hand IK here). Unused animations and a weapon's excluded ones are not offered (poses_for); a man
	/// whose pose is one of them shows another of his poses.</summary>
	public const string USER_DIR = "res://data/infantry_poses";
	private static GDict _user_index = new();
	private static readonly GDict _user_files = new();  // file -> parsed pose
	private static bool _user_loaded;

	private static Variant GV(GDict d, Variant key, Variant def) => d.TryGetValue(key, out Variant v) ? v : def;
	private static GDict D(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.AsGodotDictionary() : new GDict();
	private static GArray A(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.AsGodotArray() : new GArray();
	private static string S(GDict d, string key, string def) => d.TryGetValue(key, out Variant v) ? v.AsString() : def;

	// ------------------------------------------------------------------------------------------------ user poses
	private static void _load_user()
	{
		if (_user_loaded)
			return;
		_user_loaded = true;
		string p = USER_DIR.PathJoin("index.json");
		Variant d = FileAccess.FileExists(p) ? Json.ParseString(FileAccess.GetFileAsString(p)) : default;
		_user_index = d.VariantType == Variant.Type.Dictionary ? d.AsGodotDictionary() : new GDict();
	}

	/// <summary>Reads index.json again (after a new export from Blender); the next models posed use it.</summary>
	public static void reload_user_poses()
	{
		_user_loaded = false;
		_user_files.Clear();
		_load_user();
	}

	/// <summary>The user's pose for `pose` with held weapon `weapon` ({} = none: the game's pose and hand IK).</summary>
	public static GDict user_pose(string pose, string weapon)
	{
		_load_user();
		GDict a = D(D(_user_index, "animations"), pose);
		string f = S(D(a, "weapons"), weapon, "");
		if (f == "" || weapon == "")
			return new GDict();
		if (!_user_files.ContainsKey(f))
		{
			Variant d = Json.ParseString(FileAccess.GetFileAsString(USER_DIR.PathJoin(f)));
			_user_files[f] = d.VariantType == Variant.Type.Dictionary && d.AsGodotDictionary().ContainsKey("bones")
					? d.AsGodotDictionary() : new GDict();
		}
		return _user_files[f].AsGodotDictionary();
	}

	/// <summary>False when the user set `pose` as unused, or left `weapon` out of it.</summary>
	public static bool pose_allowed(string pose, string weapon)
	{
		_load_user();
		if (A(_user_index, "unused").Contains(pose))
			return false;
		GDict a = D(D(_user_index, "animations"), pose);
		return weapon == "" || !A(a, "excluded").Contains(weapon);
	}

	/// <summary>The held weapon of a team man ("" = none).</summary>
	public static string held_weapon(GDict man) => S(D(man, "weapons"), "arme_1", "");

	/// <summary>The poses a man may be shown in: his options minus the ones the user does not use for his weapon (all of
	/// them when that would leave none).</summary>
	public static GArray poses_for(GDict man)
	{
		string w = held_weapon(man);
		GArray all = A(man, "poses");
		var outA = new GArray();
		foreach (Variant p in all)
			if (pose_allowed(p.AsString(), w))
				outA.Add(p);
		return outA.Count > 0 ? outA : all;
	}

	/// <summary>The card's pose for a man, or his first allowed one when the user does not use it.</summary>
	public static string default_pose(GDict man)
	{
		GArray allowed = poses_for(man);
		string own = S(man, "pose", "");
		return allowed.Contains(own) || allowed.Count == 0 ? own : allowed[0].AsString();
	}

	// ------------------------------------------------------------------------------------------------ choices
	public static void _load_choices()
	{
		_load_user();                              // here (main thread, before any worker reads choices)
		if (_choices_loaded)
			return;
		_choices_loaded = true;
		var cfg = new ConfigFile();
		if (cfg.Load(CHOICES_FILE) == Error.Ok && cfg.HasSection("men"))
		{
			foreach (string k in cfg.GetSectionKeys("men"))
			{
				Variant v = cfg.GetValue("men", k);
				if (v.VariantType == Variant.Type.Dictionary)
					_choices[k] = v;
			}
		}
	}

	private static void _save_choices()
	{
		var cfg = new ConfigFile();
		foreach (var kv in _choices)
			cfg.SetValue("men", kv.Key.AsString(), kv.Value);
		cfg.Save(CHOICES_FILE);
	}

	/// <summary>The body / pose shown for man `i` of a team (`team_key` = "card|team option"): the chosen one, else the card's.</summary>
	public static GDict choice(string team_key, int i, GDict man)
	{
		_load_choices();
		GDict c = GV(_choices, team_key + "|" + i, new GDict()).AsGodotDictionary();
		string body = GV(c, "body", GV(man, "body", "")).AsString();
		string pose = GV(c, "pose", GV(man, "pose", "")).AsString();
		if (!A(man, "bodies").Contains(body))
			body = S(man, "body", "");
		if (!poses_for(man).Contains(pose))
			pose = default_pose(man);
		return new GDict { ["body"] = body, ["pose"] = pose };
	}

	// ------------------------------------------------------------------------------------------------ files
	private static string _path(string dir, string kind, string key) => dir.PathJoin(DIR).PathJoin(kind + "/" + key + ".json");

	/// <summary>The files one man needs (soldier, pose, weapons) as (json path, has a .bin).</summary>
	private static List<(string path, bool bin)> _man_files(string dir, GDict man, string body, string pose)
	{
		var outL = new List<(string, bool)> { (_path(dir, "soldiers", body), true), (_path(dir, "poses", pose), false) };
		GDict w = D(man, "weapons");
		foreach (var kv in w)
			outL.Add((_path(dir, "weapons", kv.Value.AsString()), true));
		return outL;
	}

	/// <summary>Every file a team needs as it is shown now.</summary>
	private static List<(string path, bool bin)> _team_files(string dir, string rel, string team_key, GDict team)
	{
		var outL = new List<(string, bool)> { (dir.PathJoin(DIR).PathJoin("style.json"), false) };
		int i = 0;
		foreach (Variant mv in A(team, "men"))
		{
			GDict man = mv.AsGodotDictionary();
			GDict c = choice(team_key, i, man);
			outL.AddRange(_man_files(dir, man, c["body"].AsString(), c["pose"].AsString()));
			i += 1;
		}
		foreach (Variant sq in A(team, "squad"))
			outL.Add((_path(dir, "weapons", sq.AsGodotDictionary()["weapon"].AsString()), true));
		return outL;
	}

	/// <summary>Reads files (and their textures) that are not in memory into `out` ({"json", "bins", "images"}).
	/// Worker-safe: shared state is only read.</summary>
	private static void _read_files(string dir, List<(string path, bool bin)> files, GDict output, GDict have_tex)
	{
		GDict oj = output["json"].AsGodotDictionary();
		GDict ob = output["bins"].AsGodotDictionary();
		GDict oi = output["images"].AsGodotDictionary();
		foreach (var f in files)
		{
			string jp = f.path;
			GDict meta = GV(_json, jp, GV(oj, jp, new GDict())).AsGodotDictionary();
			if (meta.Count == 0)
			{
				Variant d = FileAccess.FileExists(jp) ? Json.ParseString(FileAccess.GetFileAsString(jp)) : default;
				meta = d.VariantType == Variant.Type.Dictionary ? d.AsGodotDictionary() : new GDict();
				oj[jp] = meta;
			}
			if (meta.Count == 0 || !f.bin)
				continue;
			string bp = jp.GetBaseDir().PathJoin(GV(meta, "bin", "").AsString());
			if (!_bins.ContainsKey(bp) && !ob.ContainsKey(bp) && FileAccess.FileExists(bp))
				ob[bp] = FileAccess.GetFileAsBytes(bp);
			foreach (Variant cv in A(meta, "chunks"))
			{
				string t = S(D(cv.AsGodotDictionary(), "mat"), "tex", "");
				string tp = dir.PathJoin(t);
				if (t == "" || have_tex.ContainsKey(tp) || oi.ContainsKey(tp))
					continue;
				Image img = Image.LoadFromFile(tp);
				if (img != null && !img.IsEmpty())
				{
					img.GenerateMipmaps();
					oi[tp] = img;
				}
			}
		}
	}

	/// <summary>Worker thread: everything a team needs as shown now. merge() takes the result on the main thread.</summary>
	public static GDict read(string dir, string rel, string team_key, GDict have_tex)
	{
		var output = new GDict { ["json"] = new GDict(), ["bins"] = new GDict(), ["images"] = new GDict() };
		_read_files(dir, new List<(string, bool)> { (dir.PathJoin(rel), false) }, output, have_tex);
		GDict team = GV(_json, dir.PathJoin(rel), GV(output["json"].AsGodotDictionary(), dir.PathJoin(rel), new GDict())).AsGodotDictionary();
		_read_files(dir, _team_files(dir, rel, team_key, team), output, have_tex);
		return output;
	}

	/// <summary>Main thread: keeps what read() got (textures into CardModels).</summary>
	public static void merge(GDict got)
	{
		_json.Merge(D(got, "json"));
		_bins.Merge(D(got, "bins"));
		GDict imgs = D(got, "images");
		foreach (var kv in imgs)
			CardModels._textures[kv.Key] = ImageTexture.CreateFromImage(kv.Value.As<Image>());
	}

	/// <summary>True when every file the team needs is in memory (no worker needed). Reads nothing.</summary>
	public static bool ready(string dir, string rel, string team_key)
	{
		GDict team = GV(_json, dir.PathJoin(rel), new GDict()).AsGodotDictionary();
		if (team.Count == 0)
			return false;
		foreach (var f in _team_files(dir, rel, team_key, team))
		{
			GDict meta = GV(_json, f.path, new GDict()).AsGodotDictionary();
			if (meta.Count == 0)
				return false;
			if (f.bin && !_bins.ContainsKey(f.path.GetBaseDir().PathJoin(GV(meta, "bin", "").AsString())))
				return false;
			foreach (Variant cv in A(meta, "chunks"))
			{
				string t = S(D(cv.AsGodotDictionary(), "mat"), "tex", "");
				if (t != "" && !CardModels._textures.ContainsKey(f.path.GetBaseDir().GetBaseDir().GetBaseDir().PathJoin(t)))
					return false;
			}
		}
		return true;
	}

	// ------------------------------------------------------------------------------------------------ building
	/// <summary>Adds the men and the squad weapons to a team model (`team`: the base + grass, file units = 1:100 mm).</summary>
	public static void build(Node3D team, string dir, string rel, string team_key, GDict look)
	{
		GDict data = GV(_json, dir.PathJoin(rel), new GDict()).AsGodotDictionary();
		var men = new Node3D();
		men.Name = "men";
		team.AddChild(men);
		int i = 0;
		foreach (Variant mv in A(data, "men"))
		{
			GDict man = mv.AsGodotDictionary();
			var node = new Node3D();
			node.Name = "man_" + i;
			node.Transform = _place(man["place"].AsGodotArray());
			node.SetMeta("man", new GDict { ["index"] = i, ["data"] = man, ["team_key"] = team_key, ["dir"] = dir, ["look"] = look });
			men.AddChild(node);
			GDict c = choice(team_key, i, man);
			_pose_man(node, c["body"].AsString(), c["pose"].AsString());
			i += 1;
		}
		foreach (Variant sv in A(data, "squad"))
		{
			GDict sq = sv.AsGodotDictionary();
			var w = new Node3D();
			w.Name = "squad_weapon";
			w.Transform = _place(sq["place"].AsGodotArray());
			men.AddChild(w);
			_add_mesh(w, dir, _path(dir, "weapons", sq["weapon"].AsString()), "", Transform3D.Identity, look, new GArray());
		}
	}

	/// <summary>The men of a model (their Node3D, meta "man"), for picking.</summary>
	public static GArray men_of(Node model)
	{
		var outA = new GArray();
		if (model == null)
			return outA;
		foreach (Node n in model.FindChildren("man_*", "Node3D", true, false))
			if (n.HasMeta("man"))
				outA.Add(n);
		return outA;
	}

	/// <summary>Shows man `node` as another soldier / in another pose (one of his options) and remembers it. Reads any
	/// file that is not in memory yet (small) at once.</summary>
	public static void set_man(Node3D node, string body, string pose)
	{
		GDict m = node.GetMeta("man").AsGodotDictionary();
		GDict man = m["data"].AsGodotDictionary();
		if (!man["bodies"].AsGodotArray().Contains(body) || !poses_for(man).Contains(pose))
			return;
		var got = new GDict { ["json"] = new GDict(), ["bins"] = new GDict(), ["images"] = new GDict() };
		_read_files(m["dir"].AsString(), _man_files(m["dir"].AsString(), man, body, pose), got, CardModels._textures);
		merge(got);
		_load_choices();
		string ck = m["team_key"].AsString() + "|" + m["index"].AsInt32();
		if (body == S(man, "body", "") && pose == default_pose(man))
			_choices.Remove(ck);                       // back to the card's own: nothing to keep
		else
			_choices[ck] = new GDict { ["body"] = body, ["pose"] = pose };
		_save_choices();
		_pose_man(node, body, pose);
	}

	/// <summary>The current body / pose of a man node.</summary>
	public static GDict current(Node3D node) => node.GetMeta("current", new GDict()).AsGodotDictionary();

	/// <summary>Highlights a man (his materials glow a little) or not.</summary>
	public static void highlight(Node3D node, bool on)
	{
		if (node == null || !GodotObject.IsInstanceValid(node))
			return;
		foreach (Node n in node.FindChildren("*", "MeshInstance3D", true, false))
		{
			var mi = (MeshInstance3D)n;
			for (int s = 0; s < mi.GetSurfaceOverrideMaterialCount(); s++)
			{
				if (mi.GetSurfaceOverrideMaterial(s) is ShaderMaterial sm)
					sm.SetShaderParameter("highlight", on ? 1.0 : 0.0);
			}
		}
	}

	/// <summary>The man's box in `to`'s space: his posed joints and weapon mounts, with a margin for the flesh and kit.</summary>
	public static Aabb man_box(Node3D node, Node3D to)
	{
		Transform3D xf = to.GlobalTransform.AffineInverse() * node.GlobalTransform;
		Vector3[] pts = node.GetMeta("joints", new Vector3[0]).AsVector3Array();
		if (pts.Length == 0)
			return new Aabb(xf.Origin, Vector3.Zero).Grow(0.5f);
		var box = new Aabb(pts[0], Vector3.Zero);
		foreach (Vector3 p in pts)
			box = box.Expand(p);
		return GdGeom.Xform(xf, box.Grow(0.12f));      // OBJ metres: ~12 cm of body around the joints
	}

	// ------------------------------------------------------------------------------------------------ posing
	private static float N(GArray a, int i) => (float)a[i].AsDouble();

	private static Transform3D _place(GArray a)
	{
		// column-major 4x4
		return new Transform3D(new Basis(new Vector3(N(a, 0), N(a, 1), N(a, 2)), new Vector3(N(a, 4), N(a, 5), N(a, 6)),
				new Vector3(N(a, 8), N(a, 9), N(a, 10))), new Vector3(N(a, 12), N(a, 13), N(a, 14)));
	}

	private static Transform3D _mat(GArray m)
	{
		// 3x4 row-major
		return new Transform3D(new Basis(new Vector3(N(m, 0), N(m, 4), N(m, 8)), new Vector3(N(m, 1), N(m, 5), N(m, 9)),
				new Vector3(N(m, 2), N(m, 6), N(m, 10))), new Vector3(N(m, 3), N(m, 7), N(m, 11)));
	}

	/// <summary>inf_figures.Figures.figure() without the skinning: {"mats": skinning matrix per bone, "posed": bone world
	/// matrices (before the hand IK), "guns": [{bone, weapon (json path), T, held}]}. `user` = the user's own pose for
	/// this animation and weapon (user_pose): its bones replace the animation's, its "gun" places the held weapon, and
	/// there is no hand IK (the hands are where the user put them).</summary>
	public static GDict pose_soldier(GDict sol, GDict pose, GDict weapons, GDict style, GDict user)
	{
		GArray names = sol["names"].AsGodotArray();
		GArray parents = sol["parents"].AsGodotArray();
		int n = names.Count;
		var bind = new Transform3D[n];
		var inv = new Transform3D[n];
		GArray sb = sol["bind"].AsGodotArray();
		for (int i = 0; i < sb.Count; i++)
		{
			Transform3D t = _mat(sb[i].AsGodotArray());
			bind[i] = t;
			inv[i] = t.AffineInverse();
		}
		int[] par = new int[n];
		for (int i = 0; i < n; i++)
			par[i] = parents[i].AsInt32();
		GDict pb = user.Count > 0 ? D(user, "bones") : D(pose, "bones");
		// skinning matrices (baf.Pose.skin_matrices): bones the animation lacks follow their parent
		var posed = new Transform3D?[n];
		for (int i = 0; i < n; i++)
			posed[i] = _posed(i, names, par, bind, inv, pb, posed);
		int ka = names.IndexOf("arme_2");
		int ks = names.IndexOf("bip01 spine1");
		if (user.Count > 0 && ka >= 0 && ks >= 0)
		{
			// the slung weapon's bone hangs from the right hand in the skeleton: in the user's pose it stays where the
			// game's animation has it on the back, relative to the upper spine (follows the torso, not the hand)
			var game = new Transform3D?[n];
			GDict gpb = D(pose, "bones");
			for (int i = 0; i < n; i++)
				game[i] = _posed(i, names, par, bind, inv, gpb, game);
			posed[ka] = posed[ks].Value * game[ks].Value.AffineInverse() * game[ka].Value;
		}
		var mats = new Transform3D[n];
		for (int i = 0; i < n; i++)
			mats[i] = posed[i].Value * inv[i];
		GArray sa = style.ContainsKey("S") ? style["S"].AsGodotArray() : new GArray { 1, 1, 1 };
		var Sv = new Vector3((float)sa[0].AsDouble(), (float)sa[1].AsDouble(), (float)sa[2].AsDouble());
		double torso = GV(style, "torso", 1.0).AsDouble();
		var guns = new GArray();
		GDict held = new GDict();
		foreach (string bone in new[] { "arme_1", "arme_2" })
		{
			if (!weapons.ContainsKey(bone) || !names.Contains(bone))
				continue;
			GDict w = weapons[bone].AsGodotDictionary()["meta"].AsGodotDictionary();
			int k = names.IndexOf(bone);
			Transform3D pk = posed[k].Value;
			Transform3D wbi = _mat(w["bind"].AsGodotArray()).AffineInverse();
			Transform3D T0 = pk * wbi;
			Transform3D T = bone == "arme_1" ? (pk * _mat(w["preset"].AsGodotArray()) * wbi) : T0;
			if (bone == "arme_1" && user.ContainsKey("gun"))
				T = _mat(user["gun"].AsGodotArray());
			if (bone != "arme_1" && torso != 1.0 && names.Contains("bip01 neck") && names.Contains("bip01 pelvis"))
			{
				// slung weapon: out from the spine onto the thicker back
				Vector3 a = posed[names.IndexOf("bip01 pelvis")].Value.Origin;
				Vector3 b = posed[names.IndexOf("bip01 neck")].Value.Origin;
				Vector3 c = pk.Origin;
				Vector3 ab = b - a;
				double tt = GdGeom.Clamp((double)(c - a).Dot(ab) / Math.Max((double)ab.Dot(ab), 1e-12), 0.0, 1.0);
				Vector3 foot = a + ab * (float)tt;
				T.Origin += (c - foot) * (float)(torso - 1.0);
			}
			var g = new GDict
			{
				["bone"] = bone, ["weapon"] = weapons[bone].AsGodotDictionary()["path"], ["T"] = T, ["T0"] = T0,
				["held"] = bone == "arme_1", ["grip"] = w["grip"],
			};
			guns.Add(g);
			if (bone == "arme_1")
				held = g;
		}
		if (held.Count > 0 && user.Count == 0)
		{
			bool moved = !held["T"].AsTransform3D().IsEqualApprox(held["T0"].AsTransform3D());
			double hand = GV(style, "hand", 1.0).AsDouble();
			if (moved || Sv != Vector3.One || hand != 1.0)
				_support_hand(names, par, bind, mats, held, Sv, hand, GV(style, "reach", 0.18).AsDouble(), moved);
		}
		var mats_a = new GArray();
		foreach (Transform3D t in mats)
			mats_a.Add(t);
		var posed_a = new GArray();
		foreach (Transform3D? t in posed)
			posed_a.Add(t.Value);
		return new GDict { ["mats"] = mats_a, ["posed"] = posed_a, ["guns"] = guns };
	}

	private static Transform3D _posed(int i, GArray names, int[] parents, Transform3D[] bind, Transform3D[] inv, GDict pb,
			Transform3D?[] posed)
	{
		if (posed[i] != null)
			return posed[i].Value;
		Transform3D t;
		if (pb.TryGetValue(names[i], out Variant m))
			t = _mat(m.AsGodotArray());
		else if (parents[i] >= 0)
		{
			int p = parents[i];
			t = _posed(p, names, parents, bind, inv, pb, posed) * inv[p] * bind[i];
		}
		else
			t = bind[i];
		posed[i] = t;
		return t;
	}

	private static Basis _turn(Vector3 a, Vector3 b)
	{
		// rotation taking direction a onto direction b, the shortest way (inf_figures._turn)
		Vector3 an = a.Normalized();
		Vector3 bn = b.Normalized();
		if (an.Dot(bn) < -0.999999 || an.IsZeroApprox() || bn.IsZeroApprox())
			return Basis.Identity;
		return new Basis(GdGeom.Arc(an, bn));
	}

	private static Transform3D _about(Basis R, Vector3 frm, Vector3 to) => new(R, to - R * frm);

	private static bool _below(int i, int top, int[] parents)
	{
		while (i >= 0)
		{
			if (i == top)
				return true;
			i = parents[i];
		}
		return false;
	}

	/// <summary>inf_figures._support_hand: the hands follow the weapon's surface as it is scaled / moved, back off by the
	/// thicker palm, and each arm bends by a two-bone IK (shoulder fixed, elbow in the arm's own plane). Edits mats.
	/// Returns the hand bones it put on the weapon.</summary>
	private static List<int> _support_hand(GArray names, int[] parents, Transform3D[] bind, Transform3D[] mats, GDict held,
			Vector3 S, double hand_k, double reach, bool carry)
	{
		var placed = new List<int>();
		Vector3[] gun = _guns.TryGetValue(held["weapon"], out Variant gv) ? gv.AsVector3Array() : new Vector3[0];
		if (gun.Length == 0)
			return placed;
		Transform3D T = held["T"].AsTransform3D();
		Transform3D T0 = held["T0"].AsTransform3D();
		Transform3D Ti = T0.AffineInverse();
		GArray g = held["grip"].AsGodotArray();
		var grip = new Vector3((float)g[0].AsDouble(), (float)g[1].AsDouble(), (float)g[2].AsDouble());
		int k_carry = parents[names.IndexOf("arme_1")];
		foreach (string side in new[] { "l", "r" })
		{
			string up = "bip01 " + side + " upperarm";
			string fo = "bip01 " + side + " forearm";
			string ha = "bip01 " + side + " hand";
			if (!names.Contains(ha) || !names.Contains(up) || !names.Contains(fo) || (names.IndexOf(ha) == k_carry && !carry))
				continue;
			int iu = names.IndexOf(up);
			int i_f = names.IndexOf(fo);
			int ih = names.IndexOf(ha);
			Vector3 E = (mats[i_f] * bind[i_f]).Origin;
			Vector3 Wp = (mats[ih] * bind[ih]).Origin;
			Vector3 palm = Wp + (Wp - E) * 0.2f;
			Vector3 pl = Ti * palm;
			double best = double.PositiveInfinity;
			int j = -1;
			for (int q = 0; q < gun.Length; q++)
			{
				double dd = gun[q].DistanceSquaredTo(pl);
				if (dd < best)
				{
					best = dd;
					j = q;
				}
			}
			if (j < 0 || Math.Sqrt(best) > reach)
				continue;                                // that hand is not on the weapon in this pose
			Vector3 touch = T0 * gun[j];
			Vector3 moved = T * (grip + (gun[j] - grip) * S);
			Vector3 ax = Wp - E;
			Vector3 foot = Wp + ax * (float)((double)(touch - Wp).Dot(ax) / Math.Max((double)ax.Dot(ax), 1e-12));
			Vector3 Wt = Wp + (moved - touch) + (foot - touch) * (float)(hand_k - 1.0);
			_bend_arm(names, parents, bind, mats, iu, i_f, ih, Wt);
			placed.Add(ih);
		}
		return placed;
	}

	/// <summary>Two-bone IK of one arm: the wrist to `Wt` (shoulder fixed, elbow in the arm's own plane); the hand only
	/// moves, keeping its grip angle on the weapon. Edits mats.</summary>
	private static void _bend_arm(GArray names, int[] parents, Transform3D[] bind, Transform3D[] mats, int iu, int i_f, int ih,
			Vector3 Wt)
	{
		Vector3 Sh = (mats[iu] * bind[iu]).Origin;
		Vector3 E = (mats[i_f] * bind[i_f]).Origin;
		Vector3 Wp = (mats[ih] * bind[ih]).Origin;
		double a = E.DistanceTo(Sh);
		double b = Wp.DistanceTo(E);
		Vector3 d = Wt - Sh;
		double c = Math.Min((double)d.Length(), a + b - 1e-5);
		Vector3 u = d.Normalized();
		Vector3 v = (E - Sh) - u * (float)(double)(E - Sh).Dot(u);
		v = v.Length() > 1e-8 ? v.Normalized() : u.Cross(Vector3.Up).Normalized();
		double cA = GdGeom.Clamp((a * a + c * c - b * b) / (2.0 * a * c), -1.0, 1.0);
		Vector3 E2 = Sh + (u * (float)cA + v * (float)Math.Sqrt(1.0 - cA * cA)) * (float)a;
		Vector3 W2 = Sh + u * (float)c;
		Basis R1 = _turn(E - Sh, E2 - Sh);
		Basis R2 = _turn(R1 * (Wp - E), W2 - E2) * R1;
		Transform3D D_up = _about(R1, Sh, Sh);
		Transform3D D_fo = _about(R2, E, E2);
		Transform3D D_ha = _about(Basis.Identity, Wp, W2);    // the hand keeps its grip angle on the weapon
		for (int i = 0; i < names.Count; i++)
		{
			if (_below(i, ih, parents))
				mats[i] = D_ha * mats[i];
			else if (_below(i, i_f, parents))
				mats[i] = D_fo * mats[i];
			else if (_below(i, iu, parents))
				mats[i] = D_up * mats[i];
		}
	}

	private static void _pose_man(Node3D node, string body, string pose)
	{
		GDict m = node.GetMeta("man").AsGodotDictionary();
		string dir = m["dir"].AsString();
		GDict man = m["data"].AsGodotDictionary();
		foreach (Node c in node.GetChildren())
		{
			node.RemoveChild(c);
			c.QueueFree();
		}
		node.SetMeta("current", new GDict { ["body"] = body, ["pose"] = pose });
		string sol_p = _path(dir, "soldiers", body);
		GDict sol = GV(_json, sol_p, new GDict()).AsGodotDictionary();
		GDict pz = GV(_json, _path(dir, "poses", pose), new GDict()).AsGodotDictionary();
		GDict style = GV(_json, dir.PathJoin(DIR).PathJoin("style.json"), new GDict()).AsGodotDictionary();
		if (sol.Count == 0 || pz.Count == 0)
			return;
		var weapons = new GDict();
		GDict wk = D(man, "weapons");
		foreach (var kv in wk)
		{
			string wp = _path(dir, "weapons", kv.Value.AsString());
			if (_json.ContainsKey(wp))
			{
				weapons[kv.Key] = new GDict { ["meta"] = _json[wp], ["path"] = wp };
				_gun_points(wp);
			}
		}
		GDict r = pose_soldier(sol, pz, weapons, style, user_pose(pose, held_weapon(man)));
		GArray mats = r["mats"].AsGodotArray();
		// the soldier, skinned by a skeleton whose bone poses are the skinning matrices (binds = identity)
		var skel = new Skeleton3D();
		skel.Name = "skeleton";
		node.AddChild(skel);
		var skin = new Skin();
		var joints = new List<Vector3>();
		for (int b = 0; b < mats.Count; b++)
		{
			skel.AddBone("b" + b);
			skin.AddBind(b, Transform3D.Identity);
		}
		GArray bind = sol["bind"].AsGodotArray();
		for (int b = 0; b < mats.Count; b++)
		{
			Transform3D t = mats[b].AsTransform3D();
			skel.SetBonePosePosition(b, t.Origin);
			skel.SetBonePoseRotation(b, GdGeom.RotationQuaternion(t.Basis));
			skel.SetBonePoseScale(b, t.Basis.Scale);
			joints.Add((t * _mat(bind[b].AsGodotArray())).Origin);
		}
		var all_mats = new GArray();
		MeshInstance3D mi = _add_mesh(skel, dir, sol_p, "", Transform3D.Identity, m["look"].AsGodotDictionary(), all_mats);
		if (mi != null)
		{
			mi.Skin = skin;
			mi.Skeleton = new NodePath("..");
		}
		foreach (Variant gv in r["guns"].AsGodotArray())
		{
			GDict g = gv.AsGodotDictionary();
			_add_mesh(node, dir, g["weapon"].AsString(), g["held"].AsBool() ? "held" : "", g["T"].AsTransform3D(),
					m["look"].AsGodotDictionary(), all_mats);
			joints.Add(g["T"].AsTransform3D().Origin);
		}
		node.SetMeta("joints", joints.ToArray());
	}

	private static float[] _floats(byte[] raw)
	{
		var f = new float[raw.Length / 4];
		Buffer.BlockCopy(raw, 0, f, 0, f.Length * 4);
		return f;
	}

	private static int[] _ints(byte[] raw)
	{
		var f = new int[raw.Length / 4];
		Buffer.BlockCopy(raw, 0, f, 0, f.Length * 4);
		return f;
	}

	private static void _gun_points(string wp)
	{
		if (_guns.ContainsKey(wp))
			return;
		GDict meta = GV(_json, wp, new GDict()).AsGodotDictionary();
		string bp = wp.GetBaseDir().PathJoin(GV(meta, "bin", "").AsString());
		byte[] raw = _bins.TryGetValue(bp, out Variant rv) ? rv.AsByteArray() : new byte[0];
		if (raw.Length == 0)
			return;
		float[] f = _floats(raw);
		var pts = new List<Vector3>();
		int o = 0;
		foreach (Variant cv in meta["chunks"].AsGodotArray())
		{
			GDict c = cv.AsGodotDictionary();
			int n = c["verts"].AsInt32();
			for (int i = 0; i < n; i++)
				pts.Add(new Vector3(f[o + 3 * i], f[o + 3 * i + 1], f[o + 3 * i + 2]));
			o += 8 * n + 3 * c["tris"].AsInt32();       // pos, normal, uv, triangles
		}
		_guns[wp] = pts.ToArray();
	}

	private static MeshInstance3D _add_mesh(Node3D parent, string dir, string jp, string variant, Transform3D xf, GDict look,
			GArray mats)
	{
		ArrayMesh mesh = _mesh(jp, variant, GV(_json, dir.PathJoin(DIR).PathJoin("style.json"), new GDict()).AsGodotDictionary());
		if (mesh == null)
			return null;
		var mi = new MeshInstance3D();
		mi.Name = jp.GetBaseDir().GetFile().TrimSuffix("s");
		mi.Mesh = mesh;
		mi.Transform = xf;
		parent.AddChild(mi);
		GArray chunks = _json[jp].AsGodotDictionary()["chunks"].AsGodotArray();
		for (int s = 0; s < chunks.Count; s++)
		{
			GDict cm = chunks[s].AsGodotDictionary();
			GDict md = cm.ContainsKey("mat") ? cm["mat"].AsGodotDictionary() : new GDict { ["mode"] = "flat" };
			ShaderMaterial mat = CardModels._material(md, look, null, 4.0, dir);
			mi.SetSurfaceOverrideMaterial(s, mat);
			mats.Add(mat);
		}
		return mi;
	}

	/// <summary>The ArrayMesh of a soldier (skinned: 4 bones per vertex) or weapon file, made once; variant "held" = the
	/// weapon's cross-section scaled about its grip by the style's S (the thick figures' guns).</summary>
	private static ArrayMesh _mesh(string jp, string variant, GDict style)
	{
		string key = jp + "|" + variant;
		if (_meshes.TryGetValue(key, out Variant have))
			return have.As<ArrayMesh>();
		GDict meta = GV(_json, jp, new GDict()).AsGodotDictionary();
		if (meta.Count == 0)
			return null;
		string bp = jp.GetBaseDir().PathJoin(meta["bin"].AsString());
		byte[] raw = _bins.TryGetValue(bp, out Variant rv) ? rv.AsByteArray() : new byte[0];
		if (raw.Length == 0)
			return null;
		bool skinned = meta.ContainsKey("names");
		Vector3 S = Vector3.One;
		Vector3 grip = Vector3.Zero;
		if (variant == "held")
		{
			GArray s = style.ContainsKey("S") ? style["S"].AsGodotArray() : new GArray { 1, 1, 1 };
			S = new Vector3((float)s[0].AsDouble(), (float)s[1].AsDouble(), (float)s[2].AsDouble());
			GArray g = meta.ContainsKey("grip") ? meta["grip"].AsGodotArray() : new GArray { 0, 0, 0 };
			grip = new Vector3((float)g[0].AsDouble(), (float)g[1].AsDouble(), (float)g[2].AsDouble());
		}
		float[] f = _floats(raw);
		int[] ints = _ints(raw);
		var mesh = new ArrayMesh();
		int o = 0;
		foreach (Variant cv in meta["chunks"].AsGodotArray())
		{
			GDict c = cv.AsGodotDictionary();
			int n = c["verts"].AsInt32();
			int t = c["tris"].AsInt32();
			var pos = new Vector3[n];
			var nrm = new Vector3[n];
			var uv = new Vector2[n];
			for (int i = 0; i < n; i++)
				pos[i] = grip + (new Vector3(f[o + 3 * i], f[o + 3 * i + 1], f[o + 3 * i + 2]) - grip) * S;
			o += 3 * n;
			for (int i = 0; i < n; i++)
				nrm[i] = (new Vector3(f[o + 3 * i], f[o + 3 * i + 1], f[o + 3 * i + 2]) / S).Normalized();
			o += 3 * n;
			for (int i = 0; i < n; i++)                 // the files' v is the OBJ export's (bottom up): Godot's is top down
				uv[i] = new Vector2(f[o + 2 * i], (float)(1.0 - f[o + 2 * i + 1]));
			o += 2 * n;
			var arrays = new GArray();
			arrays.Resize((int)Mesh.ArrayType.Max);
			arrays[(int)Mesh.ArrayType.Vertex] = pos;
			arrays[(int)Mesh.ArrayType.Normal] = nrm;
			arrays[(int)Mesh.ArrayType.TexUV] = uv;
			if (skinned)
			{
				arrays[(int)Mesh.ArrayType.Bones] = ints[o..(o + 4 * n)];
				o += 4 * n;
				arrays[(int)Mesh.ArrayType.Weights] = f[o..(o + 4 * n)];
				o += 4 * n;
			}
			int[] idx = ints[o..(o + 3 * t)];
			o += 3 * t;
			for (int k = 0; k < t; k++)                  // OBJ / glTF winding (counter-clockwise) -> Godot's (clockwise)
			{
				int a = idx[3 * k + 1];
				idx[3 * k + 1] = idx[3 * k + 2];
				idx[3 * k + 2] = a;
			}
			arrays[(int)Mesh.ArrayType.Index] = idx;
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		}
		_meshes[key] = mesh;
		return mesh;
	}

	/// <summary>Lets go of everything in memory (CardModels.forget_all).</summary>
	public static void forget_all()
	{
		_json.Clear();
		_bins.Clear();
		_meshes.Clear();
		_guns.Clear();
		_user_loaded = false;                      // the user's poses (a new export from Blender) are read again
		_user_files.Clear();
	}
}
