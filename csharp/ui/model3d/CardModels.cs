using System;
using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Optional 3D model of each card, made by the Asset Explorer's card renderer (tools/card_render/export_models.py)
/// and shown in the card window by ModelView. Nothing is baked: a card_models folder holds
///   models/&lt;name&gt;.gltf + .bin   geometry shared by every card / nation with the same vehicle (materials ty_m&lt;k&gt;)
///   textures/&lt;md5&gt;.webp         the model's own textures (each file once), camo/&lt;md5&gt;.webp the camouflages
///   index.json                  {"version": 2, "cards": {id: {model, camo, camo_tile, materials: {ty_m&lt;k&gt;: {mode,
///                               tex, gain, sat, alpha}}, look, pose, turret_pivot, air, commander}}}
/// HQ cards' "commander" {model, materials, hatch, lid, turret}: a figure model of its own, stood in the hatch and
/// turned with the turret here, the closed lid cut out by the shader (_add_commander).
/// The paint is made here like blender_render.build_material does for the card picture (PAINT_SHADER: camo projected
/// in object space, the texture as detail, saturation / value; the wash and drybrushed edges are left out).
/// The turret is turned and aircraft banked as on the card picture (pose).
/// Folders, later ones win: card_models next to the program (.exe), res://card_models (from the editor; it has a
/// .gdignore: not imported), user://card_models. Files are read on WorkerThreadPool threads; geometry and textures
/// stay in memory (shared by every card that uses them; CACHE_MODELS / CACHE_TEXTURES).
/// </summary>
[GlobalClass]
public partial class CardModels : RefCounted
{
	public const string DIR_NAME = "card_models";
	public const int CACHE_MODELS = 6;
	public const int CACHE_TEXTURES = 96;

	/// <summary>blender_render.build_material / miniature() in a shader. Blender works in linear colour, so do these
	/// (textures are sampled as sRGB -> linear). Object coordinates are Blender's: (x, -z, y) of Godot's model space.</summary>
	public const string PAINT_SHADER = "\n" + """
shader_type spatial;
render_mode cull_disabled;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_tex = false;
uniform sampler2D camo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform int mode = 0;               // 0 paint, 1 camo, 2 black (running gear), 3 glass, 4 flat
uniform float camo_tile = 4.0;
uniform float gain = 1.0;
uniform float saturation = 1.0;     // paint: the texture's own saturation (spec "saturation")
uniform float paint_saturation = 1.3;
uniform float paint_value = 1.1;
uniform float sat_scale = 0.82;
uniform float highlight = 0.0;
uniform float detail_strength = 0.3;
uniform bool miniature = true;
uniform bool alpha_cut = false;
uniform float rough = 0.55;
uniform float spec = 0.35;
uniform float units_per_m = 1.0;    // model files at 1:100 in mm: 10 units per full-size metre
// infantry bases' grass (mode 6): blades stretched up from the base top (build_cards.BASE_TOP 0.25 m, the cards'
// roots 4 mm below it) - as tall as the ground's grass cards (CardScenery.FIELD_TALL)
uniform float grass_tall = 2.0;
// HQ commander (turret parts only): the closed hatch lid cut out round the hatch centre (Blender x, y, full-size m),
// radius hatch_r, between heights hatch_band.x and .y; hatch_r 0 = no cut
uniform vec2 hatch_xy = vec2(0.0);
uniform float hatch_r = 0.0;
uniform vec2 hatch_band = vec2(0.0);
varying vec3 obj_pos;              // Blender object coordinates in full-size metres (camo projection)
varying vec3 raw_pos;               // the file's own coordinates (infantry base: the STL's mm)
varying vec3 obj_nrm;
//NOISE3

void vertex() {
	if (mode == 6 && has_tex) {
		float root = 0.246 * units_per_m;
		VERTEX.y = root + (VERTEX.y - root) * grass_tall;
	}
	raw_pos = vec3(VERTEX.x, -VERTEX.z, VERTEX.y);
	obj_pos = raw_pos / units_per_m;
	obj_nrm = vec3(NORMAL.x, -NORMAL.z, NORMAL.y);
}

float bw(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }

vec3 rgb2hsv(vec3 c) {
	vec4 K = vec4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
	vec4 p = mix(vec4(c.bg, K.wz), vec4(c.gb, K.xy), step(c.b, c.g));
	vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
	float d = q.x - min(q.w, q.y);
	return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + 1e-10)), d / (q.x + 1e-10), q.x);
}

vec3 hsv2rgb(vec3 c) {
	vec3 p = abs(fract(c.xxx + vec3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
	return c.z * mix(vec3(1.0), clamp(p - 1.0, 0.0, 1.0), c.y);
}

// Blender's Hue / Saturation / Value node (hue unchanged)
vec3 hsv_adjust(vec3 c, float sat, float val) {
	vec3 h = rgb2hsv(max(c, vec3(0.0)));
	h.y = clamp(h.y * sat, 0.0, 1.0);
	h.z *= val;
	return hsv2rgb(h);
}

// Blender's image texture BOX projection (blend 0.25), co = object coordinates / tile
vec3 box(vec3 co, vec3 n) {
	float blend = 0.25;
	n = abs(n);
	n /= max(dot(n, vec3(1.0)), 1e-6);
	vec3 w = vec3(0.0);
	float limit = 0.5 * (1.0 + blend);
	if (n.x > limit * (n.x + n.y) && n.x > limit * (n.x + n.z)) { w.x = 1.0; }
	else if (n.y > limit * (n.x + n.y) && n.y > limit * (n.y + n.z)) { w.y = 1.0; }
	else if (n.z > limit * (n.x + n.z) && n.z > limit * (n.y + n.z)) { w.z = 1.0; }
	else if (n.z < (1.0 - limit) * (n.y + n.x)) {
		w.x = clamp((n.x / (n.x + n.y) - 0.5 * (1.0 - blend)) / blend, 0.0, 1.0); w.y = 1.0 - w.x;
	} else if (n.x < (1.0 - limit) * (n.y + n.z)) {
		w.y = clamp((n.y / (n.y + n.z) - 0.5 * (1.0 - blend)) / blend, 0.0, 1.0); w.z = 1.0 - w.y;
	} else if (n.y < (1.0 - limit) * (n.x + n.z)) {
		w.x = clamp((n.x / (n.x + n.z) - 0.5 * (1.0 - blend)) / blend, 0.0, 1.0); w.z = 1.0 - w.x;
	} else {
		w = ((2.0 - limit) * n + (limit - 1.0)) / blend;
	}
	vec3 c = vec3(0.0);
	// Blender images start at the bottom: v flipped for Godot
	if (w.x > 0.0) { c += w.x * texture(camo_tex, vec2(co.y, 1.0 - co.z)).rgb; }
	if (w.y > 0.0) { c += w.y * texture(camo_tex, vec2(co.x, 1.0 - co.z)).rgb; }
	if (w.z > 0.0) { c += w.z * texture(camo_tex, vec2(co.x, 1.0 - co.y)).rgb; }
	return c;
}

// sat_scale: the render's drybrushed edges (lighter, greyer paint) and wash make the paint look less saturated
// than this shader (which leaves them out); measured against the card pictures
vec3 finish(vec3 c, float sat) {
	return miniature ? hsv_adjust(c, sat * sat_scale, paint_value) : c;
}

void fragment() {
	if (hatch_r > 0.0 && distance(obj_pos.xy, hatch_xy) < hatch_r
			&& obj_pos.z > hatch_band.x && obj_pos.z < hatch_band.y) {
		discard;
	}
	vec4 t = has_tex ? texture(albedo_tex, UV) : vec4(1.0);
	vec3 col;
	float r = rough;
	float s = spec;
	if (mode == 5) {
		// infantry base: blender_render.base_material (object coordinates = the base STL's mm)
		float fw = length(fwidth(raw_pos));
		float n1 = n3_fbm(raw_pos * 1.6, 6, 0.5, fw * 1.6);
		float n2 = n3_fbm(raw_pos * 40.0, 2, 0.5, fw * 40.0);
		vec3 earth = mix(vec3(0.075, 0.048, 0.026), vec3(0.20, 0.145, 0.085), clamp((n1 - 0.35) / 0.35, 0.0, 1.0));
		vec3 g = vec3(n2);
		vec3 ov = mix(2.0 * earth * g, 1.0 - 2.0 * (1.0 - earth) * (1.0 - g), step(0.5, earth));   // Overlay
		col = mix(earth, ov, 0.35);
		r = 0.92; s = 0.1;
	} else if (mode == 6) {             // its static grass: the ground's grass cards (CardScenery.FIELD_SHADER)
		col = COLOR.rgb;                // (older models: one triangle per blade, its colour in COLOR)
		r = 0.7; s = 0.25;
		if (has_tex) {
			// the atlas gives the blade's shape and light (root dark ... tip light); the colour is the ground grass's
			// (the moss's ramp, root-to-tip shading, dry patches); the card's own tint (COLOR) only brightens / darkens
			float l = clamp(bw(t.rgb) * 1.8, 0.0, 1.0);
			float n1 = 0.30 + 0.5 * l;
			float h = 1.0 - UV.y;
			float lift = 0.35 + 0.65 * h;
			vec3 c0 = vec3(0.02, 0.04, 0.01) * lift;
			vec3 cm = vec3(0.08, 0.14, 0.027) * lift;
			vec3 c1 = vec3(0.24, 0.30, 0.06) * lift;
			col = n1 <= 0.52 ? mix(c0, cm, (n1 - 0.30) / 0.22) : mix(cm, c1, clamp((n1 - 0.52) / 0.23, 0.0, 1.0));
			vec2 q = obj_pos.xy;
			float dry = clamp((n3_fbm(vec3(q * 0.35, 0.0), 1, 0.5, 0.0) - 0.55) / 0.17, 0.0, 1.0) * 0.5;
			col = mix(col, vec3(0.12, 0.09, 0.035) * lift, dry);
			col *= mix(0.45, 0.63, h) * 1.25 * clamp(bw(COLOR.rgb) * 2.5, 0.7, 1.4);
			NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(0.0, 1.5, 0.0, 0.0)).xyz);   // lit like fibres
			r = 0.9; s = 0.08;          // matt, as the ground's cards
		}
	} else if (mode == 3) {
		col = vec3(0.11, 0.125, 0.14); r = 0.18; s = 0.6;
	} else if (mode == 2) {
		col = vec3(0.008, 0.008, 0.007);
		if (has_tex) { col = mix(col, col * bw(t.rgb), 0.5); }
		r = 0.95; s = 0.08;
	} else if (mode == 1) {
		col = box(obj_pos / camo_tile, obj_nrm);
		if (has_tex) {
			float g = clamp(bw(t.rgb) * gain, 0.0, 1.25);
			col = mix(col, col * g, detail_strength);
		}
		col = finish(col, paint_saturation);
	} else if (mode == 0 && has_tex) {
		vec3 d = t.rgb;
		if (gain != 1.0) { d = hsv_adjust(d, 1.0, min(gain, 2.5)); }
		col = finish(d, saturation);
	} else {
		col = finish(vec3(0.18, 0.18, 0.16), 1.0);
	}
	if (highlight > 0.0) {             // a picked infantryman (ModelView): a warm tint, his paint still showing
		col = mix(col, col * vec3(1.6, 1.25, 0.55) + vec3(0.03, 0.02, 0.0), highlight);
		EMISSION = col * 0.25 * highlight;
	}
	ALBEDO = col;
	ROUGHNESS = r;
	SPECULAR = s;
	ALPHA = alpha_cut ? t.a : 1.0;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
}
""" + "\n";

	private static readonly Dictionary<string, int> MODES = new()
	{
		["paint"] = 0, ["camo"] = 1, ["black"] = 2, ["glass"] = 3, ["flat"] = 4, ["earth"] = 5, ["grass"] = 6,
	};

	private sealed class Job
	{
		public long task;
		public GDict output;
		public Action finish;
	}

	private static readonly Dictionary<string, (string dir, GDict entry)> _index = new();   // card id -> folder, entry
	private static bool _indexed;
	private static readonly List<(string path, PackedScene scene)> _models = new();   // most recent last
	/// <summary>path -> Texture2D (a Godot Dictionary: insertion order, oldest dropped first). InfantryRig adds to it.</summary>
	internal static readonly GDict _textures = new();
	private static readonly List<Job> _jobs = new();
	private static Shader _shader;
	private static double _units = 1.0;            // file units per full-size metre of the model being assembled
	private static Callable _collect_callable;
	private static Callable _release_callable;

	/// <summary>The folders looked in, lowest priority first (absolute paths).</summary>
	public static string[] folders()
	{
		var outL = new List<string>();
		outL.Add(OS.GetExecutablePath().GetBaseDir().PathJoin(DIR_NAME));
		if (OS.HasFeature("editor"))
			outL.Add(ProjectSettings.GlobalizePath("res://" + DIR_NAME));
		outL.Add(ProjectSettings.GlobalizePath("user://" + DIR_NAME));
		return outL.ToArray();
	}

	private static void _scan()
	{
		_index.Clear();
		_indexed = true;
		foreach (string dir in folders())
		{
			string idx = dir.PathJoin("index.json");
			if (!FileAccess.FileExists(idx))
				continue;
			Variant data = Json.ParseString(FileAccess.GetFileAsString(idx));
			if (data.VariantType != Variant.Type.Dictionary || GV(data.AsGodotDictionary(), "version", 0).AsInt32() != 2)
				continue;
			GDict cards = GV(data.AsGodotDictionary(), "cards", new GDict()).AsGodotDictionary();
			foreach (var kv in cards)
			{
				GDict e = kv.Value.AsGodotDictionary();
				if (_main_file(e) != "" && FileAccess.FileExists(dir.PathJoin(_main_file(e))))
					_index[kv.Key.AsString()] = (dir, e);
			}
		}
	}

	// ------------------------------------------------------------------------------------- Variant helpers
	internal static Variant GV(GDict d, Variant key, Variant def) => d.TryGetValue(key, out Variant v) ? v : def;
	internal static Variant G(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v : default;
	internal static bool IsNull(Variant v) => v.VariantType == Variant.Type.Nil;
	internal static double F(GDict d, string key, double def) => d.TryGetValue(key, out Variant v) ? v.AsDouble() : def;
	internal static GDict D(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.AsGodotDictionary() : new GDict();
	internal static GArray A(GDict d, string key) => d.TryGetValue(key, out Variant v) ? v.AsGodotArray() : new GArray();
	/// <summary>GDScript str(d.get(key)) != "" for a value that is not null.</summary>
	private static bool Filled(GDict d, string key) => !IsNull(G(d, key)) && G(d, key).AsString() != "";

	/// <summary>False for a method of a freed object (GDScript's Callable.is_valid()).</summary>
	internal static bool CallableValid(Callable c)
	{
		if (c.Delegate != null)
			return c.Delegate.Target is not GodotObject go || GodotObject.IsInstanceValid(go);
		GodotObject t = c.Target;
		return t != null && GodotObject.IsInstanceValid(t) && t.HasMethod(c.Method);
	}

	/// <summary>The vehicle's file, or for infantry without a transport the card picture's team.</summary>
	private static string _main_file(GDict e)
	{
		if (Filled(e, "model"))
			return e["model"].AsString();
		GArray opts = A(e, "teams");
		if (opts.Count == 0)
			return "";
		GDict t = opts[GdGeom.ClampI(G(e, "team").VariantType == Variant.Type.Nil ? 0 : e["team"].AsInt32(), 0, opts.Count - 1)].AsGodotDictionary();
		return GV(t, "model", "").AsString();
	}

	public static string find_path(string id)
	{
		if (!_indexed)
			_scan();
		if (!_index.TryGetValue(id, out var item))
			return "";
		return item.dir.PathJoin(_main_file(item.entry));
	}

	public static bool has_model(string id) => find_path(id) != "";

	/// <summary>The card's entry of index.json ({} = no model): pose, paint ...</summary>
	public static GDict info(string id)
	{
		if (!_indexed)
			_scan();
		return _index.TryGetValue(id, out var item) ? item.entry : new GDict();
	}

	public static int model_count()
	{
		if (!_indexed)
			_scan();
		return _index.Count;
	}

	/// <summary>Lists the folders again and drops what is in memory (files added or changed outside the program).</summary>
	public static void forget_all()
	{
		_indexed = false;
		_models.Clear();
		_textures.Clear();
		InfantryRig.forget_all();
	}

	/// <summary>The program is closing (autoload CleanShutdown): waits for the model-reading threads still running.</summary>
	public static void finish_jobs()
	{
		foreach (Job job in _jobs)
			WorkerThreadPool.WaitForTaskCompletion(job.task);
		_jobs.Clear();
	}

	/// <summary>When the program quits: lets go of everything in memory while the renderer is still there (static
	/// variables outlive it, and Godot reported the models / shaders as leaked).</summary>
	public static void release()
	{
		forget_all();
		_shader = null;
		ModelView.release();
	}

	/// <summary>The infantry team options of a card ([] = not an infantry card): {name, count, main, base, base_m, model,
	/// materials}; info(id)["team"] = the card picture's team (the one with the most copies).</summary>
	public static GArray teams(string id) => A(info(id), "teams");

	/// <summary>Calls `done(node: Node3D or null, info: Dictionary, error: String)` with the card's model painted and posed
	/// like its card picture (`turret` false = turret straight ahead). Infantry cards: team option `team` (-1 = the
	/// card picture's) on its base beside the card's transport, where the render puts it. In memory: at once;
	/// otherwise a worker thread reads the files and `done` is called on a later frame.</summary>
	public static void load_model(string id, Callable done, bool turret, int team)
	{
		if (!has_model(id))
		{
			done.Call(default, new GDict(), Lang.T("No 3D model for this card."));
			return;
		}
		RenderingServer.SetDebugGenerateWireframes(true);    // before the meshes are made: the Wireframe setting
		var (dir, e) = _index[id];
		var tm = new GDict();
		GArray opts = A(e, "teams");
		int team_i = -1;
		if (opts.Count > 0)
		{
			team_i = GdGeom.ClampI(team >= 0 ? team : (int)F(e, "team", 0), 0, opts.Count - 1);
			tm = opts[team_i].AsGodotDictionary();
		}
		// infantry: the men are posed here from card_models/infantry (InfantryRig), the team file is base + grass
		string rig = !IsNull(G(tm, "rig")) ? G(tm, "rig").AsString() : "";
		string team_key = id + "|" + team_i;
		InfantryRig._load_choices();                         // on this thread, before any worker reads them
		var paths = new string[3];                           // [vehicle or "", team or "", commander or ""]
		paths[0] = Filled(e, "model") ? dir.PathJoin(e["model"].AsString()) : "";
		paths[1] = tm.Count > 0 ? dir.PathJoin(tm["model"].AsString()) : "";
		GDict cm = _commander(e);                            // HQ: the commander figure, stood in his hatch here
		paths[2] = cm.Count > 0 ? dir.PathJoin(cm["model"].AsString()) : "";
		var want = new List<string>();                       // texture files not in memory yet
		var files = new List<string>();
		files.AddRange(_texture_files(e));
		files.AddRange(_texture_files(tm));
		files.AddRange(_texture_files(cm));
		foreach (string f in files)
		{
			string p = dir.PathJoin(f);
			if (!_textures.ContainsKey(p) && !want.Contains(p))
				want.Add(p);
		}
		var need = new List<string>();                       // model files not in memory yet
		foreach (string p in paths)
			if (p != "" && _model(p) == null)
				need.Add(p);
		Action finish = () =>
		{
			if (!CallableValid(done))                        // the view may have been closed meanwhile
				return;
			Node3D node = _assemble(paths, dir, e, tm, turret, rig, team_key);
			if (node == null)
				done.Call(default, new GDict(), Lang.Fill(Lang.T("Could not read the 3D model: %s"), string.Join(" ", paths)));
			else
				done.Call(node, e, "");
		};
		Window root = ((SceneTree)Engine.GetMainLoop()).Root;
		if (_release_callable.Delegate == null)
			_release_callable = Callable.From(release);
		if (!root.IsConnected(Node.SignalName.TreeExiting, _release_callable))
			root.Connect(Node.SignalName.TreeExiting, _release_callable);
		bool rig_ready = rig == "" || InfantryRig.ready(dir, rig, team_key);
		if (need.Count == 0 && want.Count == 0 && rig_ready)
		{
			finish();
			return;
		}
		var output = new GDict();
		GArray job = rig_ready ? new GArray() : new GArray { dir, rig, team_key, _textures.Duplicate() };
		string[] need_a = need.ToArray();
		string[] want_a = want.ToArray();
		long task = WorkerThreadPool.AddTask(Callable.From(() => _read(need_a, want_a, output, job)), false, "card model");
		_jobs.Add(new Job { task = task, output = output, finish = finish });
		var tree = (SceneTree)Engine.GetMainLoop();
		if (_collect_callable.Delegate == null)
			_collect_callable = Callable.From(_collect);
		if (!tree.IsConnected(SceneTree.SignalName.ProcessFrame, _collect_callable))
			tree.Connect(SceneTree.SignalName.ProcessFrame, _collect_callable);
	}

	/// <summary>The vehicle (painted, turret turned) and the infantry team on its base beside it. The files are at 1:100
	/// in mm (`units_per_m` 10); the result is wrapped in a node scaled back to full-size metres, the units of the
	/// viewer's lights, moss, depth of field and the pose numbers.</summary>
	private static Node3D _assemble(string[] paths, string dir, GDict e, GDict tm, bool turret, string rig, string team_key)
	{
		_units = Math.Max(F(e, "units_per_m", 1.0), 0.001);
		double u = _units;
		var root = new Node3D();
		Node3D vehicle = null;
		if (paths[0] != "")
		{
			PackedScene vs = _model(paths[0]);
			if (vs == null)
			{
				root.Free();
				return null;
			}
			vehicle = _paint(vs.Instantiate<Node3D>(), dir, e, turret);
			root.AddChild(vehicle);
			if (paths.Length > 2 && paths[2] != "")
			{
				PackedScene cs = _model(paths[2]);
				if (cs != null)
					_add_commander(vehicle, cs.Instantiate<Node3D>(), dir, e, turret);
			}
		}
		if (paths[1] != "")
		{
			PackedScene ts = _model(paths[1]);
			if (ts == null)
			{
				root.Free();
				return null;
			}
			var pe = new GDict { ["materials"] = D(tm, "materials"), ["look"] = D(e, "look"), ["grass"] = G(tm, "grass") };
			Node3D team = _paint(ts.Instantiate<Node3D>(), dir, pe, false);
			if (rig != "")                                   // the men, each posed from his own soldier model + weapons
				InfantryRig.build(team, dir, rig, team_key, D(e, "look"));
			GArray b = tm.ContainsKey("base_mm") ? tm["base_mm"].AsGodotArray() : new GArray { 50.0, 32.0 };
			double depth = b[1].AsDouble() / 10.0 * u;        // base mm at 1:100 -> full-size m -> file units
			if (vehicle != null)
			{
				// blender_render.py: the base on the camera's side of the vehicle (right side when the camera looks from
				// the right), `gap` away from it, `forward_shift` x the length forward of its middle, on the ground
				Aabb vb = bounds(root);
				GDict place = D(e, "place");
				double gap = F(place, "gap", 0.9) * u;
				bool right = F(D(e, "pose"), "azimuth", -48.0) <= 0.0;
				double z = right ? (vb.End.Z + gap + depth / 2.0) : (vb.Position.Z - gap - depth / 2.0);
				team.Position = new Vector3((float)(vb.GetCenter().X + F(place, "forward_shift", 0.18) * vb.Size.X),
						vb.Position.Y, (float)z);
			}
			// the team turned on its base (pose editor, Infantry page: degrees, counter-clockwise seen from above)
			Vector3 rot = team.Rotation;
			rot.Y = (float)Mathf.DegToRad(F(D(e, "place"), "yaw", 0.0));
			team.Rotation = rot;
			root.AddChild(team);
		}
		var full = new Node3D();                             // back to full-size metres for the viewer
		full.Scale = Vector3.One / (float)u;
		full.AddChild(root);
		return full;
	}

	/// <summary>The card entry's HQ commander ({} = none): {model, materials, hatch, lid, turret}
	/// (export_models.commander_entry).</summary>
	private static GDict _commander(GDict e)
	{
		Variant cm = G(e, "commander");
		if (cm.VariantType == Variant.Type.Dictionary)
		{
			GDict c = cm.AsGodotDictionary();
			if (GV(c, "model", "").AsString() != "" && A(c, "hatch").Count >= 3)
				return c;
		}
		return new GDict();
	}

	/// <summary>HQ cards: the commander figure (its own model, origin at the hatch rim, facing forward) stood in the
	/// commander's hatch. On the turret it joins the turret rig (turns with it) and the closed lid is cut out of the
	/// turret parts by the paint shader (hatch_*); nothing of it is in the vehicle's file. `turret_on`: the card's turret
	/// turn applied.</summary>
	private static void _add_commander(Node3D vehicle, Node3D fig, string dir, GDict e, bool turret_on)
	{
		GDict cm = _commander(e);
		_paint(fig, dir, new GDict { ["materials"] = D(cm, "materials"), ["look"] = D(e, "look") }, false);
		GArray h = cm["hatch"].AsGodotArray();                       // Blender axes, full-size m
		fig.Name = "commander";
		GDict rig = turret_rig(vehicle);
		var cut = new GArray();                                      // meshes the lid is cut out of
		int slot = -1;                                               // the figure's place in the turret rig
		if (GV(cm, "turret", true).AsBool() && rig.Count > 0)
		{
			GArray nodes = rig["nodes"].AsGodotArray();
			GArray gun = A(rig, "gun");
			for (int i = 0; i < nodes.Count; i++)
				if (!(i < gun.Count && gun[i].AsBool()))
					cut.Add(nodes[i]);
			nodes[0].As<Node3D>().GetParent().AddChild(fig);
			slot = nodes.Count;
			nodes.Add(fig);
			rig["base"].AsGodotArray().Add(Transform3D.Identity);
			gun.Add(false);
			rig["gun"] = gun;
		}
		else
		{
			var meshes = new GArray();
			foreach (Node mn in vehicle.FindChildren("*", "MeshInstance3D", true, false))
				meshes.Add(mn);
			if (meshes.Count == 0)
				vehicle.AddChild(fig);
			else
				meshes[0].As<Node>().GetParent().AddChild(fig);
			cut = meshes;
		}
		var mats = new GArray();                                     // the turret's own copies with the lid cut
		GArray lid = A(cm, "lid");
		if (lid.Count < 3)
			cut = new GArray();
		foreach (Variant v in cut)
		{
			var mi = v.As<MeshInstance3D>();
			if (mi.Mesh == null)
				continue;
			for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
			{
				var m = mi.GetSurfaceOverrideMaterial(s) as ShaderMaterial;
				if (m == null)
					continue;
				m = (ShaderMaterial)m.Duplicate();                   // the hull shares these materials
				mi.SetSurfaceOverrideMaterial(s, m);
				mats.Add(m);
			}
		}
		vehicle.SetMeta("commander", new GDict
		{
			["fig"] = fig, ["slot"] = slot, ["mats"] = mats, ["hatch"] = h, ["lid"] = lid, ["units"] = _units,
			["key"] = commander_key(e),
		});
		place_commander(vehicle);
		if (slot >= 0)
			turn_turret(vehicle, turret_on ? F(rig, "card_yaw", 0.0) : 0.0, 0.0);
	}

	// ---------------------------------------------------------------- HQ commander: hand fixes
	// The automatic hatch (export_models / card_render.commander_spot) can be wrong. A fix moves the figure from it -
	// forward, right, up (full-size m, in the turret's own directions) and turns it (degrees, + = to his left) - or
	// hides him; the lid cut moves with him. Kept per vehicle model (every HQ card of that model) in COMMANDER_FILE.
	public const string COMMANDER_FILE = "user://commander_fixes.json";
	private static GDict _fixes = new();
	private static bool _fixes_loaded;

	/// <summary>A new copy of the default fix (GDScript COMMANDER_FIX): every value as the automatic place.</summary>
	public static GDict commander_fix_default() => new()
	{
		["forward"] = 0.0, ["right"] = 0.0, ["up"] = 0.0, ["turn"] = 0.0, ["lid"] = 1.0, ["show"] = true,
	};

	/// <summary>The fixes' key of a card entry: its vehicle model file ("" = no commander).</summary>
	public static string commander_key(GDict e) =>
			_commander(e).Count > 0 ? GV(e, "model", "").AsString() : "";

	public static bool has_commander(string id) => commander_key(info(id)) != "";

	/// <summary>The card's commander fix (commander_fix_default keys; all zero = the automatic place).</summary>
	public static GDict commander_fix(string id) => _fix_for(commander_key(info(id)));

	private static GDict _fix_for(string key)
	{
		if (!_fixes_loaded)
		{
			_fixes_loaded = true;
			Variant data = FileAccess.FileExists(COMMANDER_FILE)
					? Json.ParseString(FileAccess.GetFileAsString(COMMANDER_FILE)) : default;
			_fixes = data.VariantType == Variant.Type.Dictionary ? data.AsGodotDictionary() : new GDict();
		}
		GDict fix = commander_fix_default();
		Variant own = G(_fixes, key);
		if (own.VariantType == Variant.Type.Dictionary)
		{
			GDict o = own.AsGodotDictionary();
			foreach (Variant k in commander_fix_default().Keys)
				if (o.ContainsKey(k))
					fix[k] = o[k];
		}
		return fix;
	}

	/// <summary>GDScript's Dictionary == (same keys, values of the same type and equal).</summary>
	private static bool _same(GDict a, GDict b)
	{
		if (a.Count != b.Count)
			return false;
		foreach (var kv in a)
		{
			if (!b.TryGetValue(kv.Key, out Variant v) || v.VariantType != kv.Value.VariantType)
				return false;
			bool eq = v.VariantType switch
			{
				Variant.Type.Float => v.AsDouble() == kv.Value.AsDouble(),
				Variant.Type.Int => v.AsInt64() == kv.Value.AsInt64(),
				Variant.Type.Bool => v.AsBool() == kv.Value.AsBool(),
				_ => v.AsString() == kv.Value.AsString(),
			};
			if (!eq)
				return false;
		}
		return true;
	}

	/// <summary>Stores a card's commander fix (`store` false: not written to disk yet, e.g. while a slider is dragged).
	/// An all-default fix is removed. Move the figure of an open model with place_commander afterwards.</summary>
	public static void set_commander_fix(string id, GDict fix, bool store)
	{
		commander_fix(id);                                           // loads the file
		string key = commander_key(info(id));
		if (key == "")
			return;
		if (_same(fix, commander_fix_default()))
			_fixes.Remove(key);
		else
			_fixes[key] = fix.Duplicate();
		if (store)
		{
			using FileAccess f = FileAccess.Open(COMMANDER_FILE, FileAccess.ModeFlags.Write);
			if (f != null)
				f.StoreString(Json.Stringify(_fixes, " ", true));
		}
	}

	/// <summary>Puts the commander of a loaded model (below `model`) where the automatic hatch + the fix say, and moves
	/// the lid cut with him. A commander on the turret: turn the turret again afterwards (ModelView.apply_settings does).</summary>
	public static void place_commander(Node model)
	{
		Node holder = model;
		if (!holder.HasMeta("commander"))
		{
			holder = null;
			foreach (Node n in model.FindChildren("*", "Node3D", true, false))
				if (n.HasMeta("commander"))
				{
					holder = n;
					break;
				}
		}
		if (holder == null)
			return;
		GDict c = holder.GetMeta("commander").AsGodotDictionary();
		GodotObject figo = c["fig"].AsGodotObject();
		if (!GodotObject.IsInstanceValid(figo))
			return;
		var fig = (Node3D)figo;
		GDict fix = _fix_for(c["key"].AsString());
		GArray h = c["hatch"].AsGodotArray();
		double u = c["units"].AsDouble();
		double f = fix["forward"].AsDouble();
		double r = fix["right"].AsDouble();
		double hx = h[0].AsDouble() + f;                             // Blender axes: x forward, y left, z up
		double hy = h[1].AsDouble() - r;
		var straight = new Transform3D(GdGeom.AxisAngle(Vector3.Up, (float)Mathf.DegToRad(fix["turn"].AsDouble())),
				new Vector3((float)hx, (float)(h[2].AsDouble() + fix["up"].AsDouble()), (float)(-hy)) * (float)u);
		fig.Visible = fix["show"].AsBool();
		int slot = c["slot"].AsInt32();
		GDict rig = turret_rig(holder);
		if (slot >= 0 && rig.Count > 0)
			rig["base"].AsGodotArray()[slot] = straight;
		fig.Transform = straight;
		GArray lid = c["lid"].AsGodotArray();
		foreach (Variant mv in c["mats"].AsGodotArray())
		{
			var m = mv.As<ShaderMaterial>();
			m.SetShaderParameter("hatch_xy", new Vector2((float)hx, (float)hy));
			m.SetShaderParameter("hatch_r", fix["show"].AsBool() ? lid[0].AsDouble() * fix["lid"].AsDouble() : 0.0);
			m.SetShaderParameter("hatch_band", new Vector2((float)lid[1].AsDouble(), (float)lid[2].AsDouble()));
		}
	}

	private static List<string> _texture_files(GDict e)
	{
		var outL = new List<string>();
		foreach (string k in new[] { "camo", "sky", "grass" })
			if (Filled(e, k))
				outL.Add(e[k].AsString());
		GDict mats = D(e, "materials");
		foreach (var kv in mats)
		{
			string t = GV(kv.Value.AsGodotDictionary(), "tex", "").AsString();
			if (t != "" && !outL.Contains(t))
				outL.Add(t);
		}
		return outL;
	}

	private static PackedScene _model(string path)
	{
		for (int i = 0; i < _models.Count; i++)
		{
			if (_models[i].path == path)
			{
				var item = _models[i];
				_models.RemoveAt(i);
				_models.Add(item);                       // most recently used last
				return item.scene;
			}
		}
		return null;
	}

	/// <summary>Worker thread: the model files (scenes), the texture images and an infantry team's men (rig: [dir, team
	/// file, team key, textures in memory] or []).</summary>
	private static void _read(string[] paths, string[] images, GDict output, GArray rig)
	{
		if (rig.Count > 0)
			output["rig"] = InfantryRig.read(rig[0].AsString(), rig[1].AsString(), rig[2].AsString(), rig[3].AsGodotDictionary());
		var scenes = new GDict();
		foreach (string path in paths)
		{
			var doc = new GltfDocument();
			var state = new GltfState();
			if (doc.AppendFromFile(path, state) == Error.Ok)
				scenes[path] = doc.GenerateScene(state);
		}
		output["scenes"] = scenes;
		var imgs = new GDict();
		foreach (string p in images)
		{
			Image img = Image.LoadFromFile(p);
			if (img != null && !img.IsEmpty())
			{
				img.GenerateMipmaps();
				imgs[p] = img;
			}
		}
		output["images"] = imgs;
	}

	private static void _collect()
	{
		foreach (Job job in _jobs.ToArray())
		{
			if (!WorkerThreadPool.IsTaskCompleted(job.task))
				continue;
			WorkerThreadPool.WaitForTaskCompletion(job.task);
			_jobs.Remove(job);
			GDict output = job.output;
			if (output.ContainsKey("rig"))
			{
				InfantryRig.merge(output["rig"].AsGodotDictionary());
				GDict ri = D(output["rig"].AsGodotDictionary(), "images");
				foreach (var kv in ri)
					_textures[kv.Key] = ImageTexture.CreateFromImage(kv.Value.As<Image>());
			}
			GDict imgs = D(output, "images");
			foreach (var kv in imgs)
				_textures[kv.Key] = ImageTexture.CreateFromImage(kv.Value.As<Image>());
			while (_textures.Count > CACHE_TEXTURES)
				_textures.Remove(new GArray(_textures.Keys)[0]);
			GDict scenes = D(output, "scenes");
			foreach (var kv in scenes)
			{
				var scene = kv.Value.As<Node3D>();
				foreach (Node n in scene.FindChildren("*", "", true, false))
					n.Owner = scene;                     // so pack() keeps every part
				var template = new PackedScene();
				template.Pack(scene);
				scene.Free();
				_models.Add((kv.Key.AsString(), template));
				while (_models.Count > CACHE_MODELS)
					_models.RemoveAt(0);
			}
			job.finish?.Invoke();
		}
		if (_jobs.Count == 0)
		{
			var tree = (SceneTree)Engine.GetMainLoop();
			if (tree.IsConnected(SceneTree.SignalName.ProcessFrame, _collect_callable))
				tree.Disconnect(SceneTree.SignalName.ProcessFrame, _collect_callable);
		}
	}

	/// <summary>A picture of the card's entry ("sky" = the card picture's sky), once the model is loaded (null = none).</summary>
	public static Texture2D card_texture(string id, string key)
	{
		if (!_index.TryGetValue(id, out var item))
			return null;
		return _texture(item.dir, G(item.entry, key));
	}

	internal static Texture2D _texture(string dir, Variant rel)
	{
		if (IsNull(rel) || rel.AsString() == "")
			return null;
		return _textures.TryGetValue(dir.PathJoin(rel.AsString()), out Variant t) ? t.As<Texture2D>() : null;
	}

	/// <summary>Card paint on every part, the turret turned and the aircraft attitude of the card picture.</summary>
	private static Node3D _paint(Node3D root, string dir, GDict e, bool turret)
	{
		if (_shader == null)
		{
			_shader = new Shader();
			_shader.Code = CardScenery.lf(PAINT_SHADER.Replace("//NOISE3", CardScenery.NOISE3_FUNC));
		}
		GDict look = D(e, "look");
		GDict mats = D(e, "materials");
		Texture2D camo = _texture(dir, G(e, "camo"));
		var made = new Dictionary<string, ShaderMaterial>();
		var turret_nodes = new GArray();
		foreach (Node n in root.FindChildren("*", "MeshInstance3D", true, false))
		{
			var mi = (MeshInstance3D)n;
			if (((string)mi.Name).StartsWith("turret__", System.StringComparison.Ordinal))
				turret_nodes.Add(mi);
			if (mi.Mesh == null)
				continue;
			for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
			{
				Material src = mi.Mesh.SurfaceGetMaterial(s);
				string name = src != null ? src.ResourceName : "";
				if (!made.ContainsKey(name))
				{
					GDict m = mats.ContainsKey(name) ? mats[name].AsGodotDictionary() : new GDict { ["mode"] = "flat" };
					if (name.StartsWith("team_base", System.StringComparison.Ordinal))            // infantry base: blender_render.base_material
						m = new GDict { ["mode"] = "earth" };
					else if (name.StartsWith("team_grass", System.StringComparison.Ordinal))      // its static grass: cards cut out of the blade atlas
					{
						m = new GDict { ["mode"] = "grass" };
						if (Filled(e, "grass"))
							m = new GDict { ["mode"] = "grass", ["tex"] = e["grass"], ["alpha"] = true };
					}
					made[name] = _material(m, look, camo, F(e, "camo_tile", 4.0), dir);
				}
				mi.SetSurfaceOverrideMaterial(s, made[name]);
			}
		}
		GDict pose = D(e, "pose");
		if (turret_nodes.Count > 0)
		{
			// the turret rig (turn_turret): the turret parts, their straight-ahead transforms and the pivot
			Vector3 pivot;
			Variant piv = G(e, "turret_pivot");
			if (piv.VariantType == Variant.Type.Array && piv.AsGodotArray().Count >= 3)   // Blender axes, full-size m
			{
				GArray pa = piv.AsGodotArray();
				pivot = new Vector3((float)pa[0].AsDouble(), (float)pa[2].AsDouble(), (float)(-pa[1].AsDouble())) * (float)_units;
			}
			else                                       // no skeleton: the middle of the turret parts (as the render)
			{
				var b = new Aabb();
				for (int i = 0; i < turret_nodes.Count; i++)
				{
					var n = turret_nodes[i].As<MeshInstance3D>();
					Aabb nb = GdGeom.Xform(n.Transform, n.Mesh.GetAabb());
					b = i == 0 ? nb : b.Merge(nb);
				}
				pivot = b.GetCenter();
			}
			var bases = new GArray();
			var gun = new GArray();                    // per turret node: true = the main gun (it also elevates)
			foreach (Variant v in turret_nodes)
			{
				var n = v.As<Node3D>();
				bases.Add(n.Transform);
				gun.Add(((string)n.Name).StartsWith("turret__gun__", System.StringComparison.Ordinal));
			}
			Variant gp = G(e, "gun_pivot");
			var rig = new GDict
			{
				["nodes"] = turret_nodes, ["base"] = bases, ["pivot"] = pivot, ["gun"] = gun,
				["card_yaw"] = F(pose, "turret_yaw", 0.0),
			};
			Variant lim = G(e, "gun_limits");          // main gun traverse / elevation (export_models gun_limits.json)
			if (lim.VariantType == Variant.Type.Dictionary && lim.AsGodotDictionary().Count > 0)
				rig["limits"] = lim;
			if (gp.VariantType == Variant.Type.Array && gp.AsGodotArray().Count >= 3 && gun.Contains(true))   // Blender axes
			{
				GArray ga0 = gp.AsGodotArray();
				rig["gun_pivot"] = new Vector3((float)ga0[0].AsDouble(), (float)ga0[2].AsDouble(), (float)(-ga0[1].AsDouble())) * (float)_units;
				Variant ga = G(e, "gun_axis");                                  // Blender axes; + = muzzle up
				rig["gun_axis"] = ga.VariantType == Variant.Type.Array && ga.AsGodotArray().Count >= 3
						? new Vector3((float)ga.AsGodotArray()[0].AsDouble(), (float)ga.AsGodotArray()[2].AsDouble(),
								(float)(-ga.AsGodotArray()[1].AsDouble())).Normalized()
						: new Vector3(0, 0, 1);
			}
			root.SetMeta("turret_rig", rig);
			turn_turret(root, turret ? F(pose, "turret_yaw", 0.0) : 0.0, 0.0);
		}
		double bank = F(pose, "bank", 0.0);
		double pitch = F(pose, "pitch", 0.0);
		if (bank != 0.0 || pitch != 0.0)               // Blender RotY(pitch) @ RotX(bank) about the middle
		{
			Vector3 c = bounds(root).GetCenter();
			Basis att = new Basis(new Vector3(0, 0, -1), (float)Mathf.DegToRad(pitch))
					* GdGeom.AxisAngle(Vector3.Right, (float)Mathf.DegToRad(bank));
			root.Transform = new Transform3D(Basis.Identity, c) * new Transform3D(att, Vector3.Zero)
					* new Transform3D(Basis.Identity, -c) * root.Transform;
		}
		return root;
	}

	/// <summary>The turret's rig below `model` ({} = no turret): nodes, base transforms, pivot, card_yaw (the card
	/// picture's turn, degrees).</summary>
	public static GDict turret_rig(Node model)
	{
		if (model == null)
			return new GDict();
		if (model.HasMeta("turret_rig"))
			return model.GetMeta("turret_rig").AsGodotDictionary();
		foreach (Node n in model.FindChildren("*", "Node3D", true, false))
			if (n.HasMeta("turret_rig"))
				return n.GetMeta("turret_rig").AsGodotDictionary();
		return new GDict();
	}

	/// <summary>Turns the turret (with cupola and roof MGs) to `yaw` degrees from straight ahead, about the turret ring
	/// (positive = to the left, as blender_render.py's turret_yaw), and elevates the main gun by `elevation` degrees
	/// about its trunnion (positive = muzzle up; WARNO models with a "Turret Gun" part and a gun_pivot). Nothing
	/// happens for a model without a turret.
	/// The turret / gun limits are the real vehicle's (card entry "gun_limits": War Thunder data or published figures,
	/// user request 2026-11-28): the turret stays inside its traverse and the gun inside its depression / elevation
	/// (the "table" ones where they change with the turret's direction, e.g. over the engine deck).</summary>
	public static void turn_turret(Node model, double yaw, double elevation)
	{
		GDict rig = turret_rig(model);
		if (rig.Count == 0)
			return;
		Vector2 aim = clamp_aim(rig, yaw, elevation);
		yaw = aim.X;
		elevation = aim.Y;
		Vector3 pivot = rig["pivot"].AsVector3();
		var rot = new Transform3D(GdGeom.AxisAngle(Vector3.Up, (float)Mathf.DegToRad(yaw)), Vector3.Zero);
		Transform3D move = new Transform3D(Basis.Identity, pivot) * rot * new Transform3D(Basis.Identity, -pivot);
		Transform3D lift = Transform3D.Identity;
		if (rig.ContainsKey("gun_pivot") && elevation != 0.0)
		{
			// about the horizontal axis across the hull (card entry gun_axis: forward x up, so + lifts the muzzle)
			Vector3 gp = rig["gun_pivot"].AsVector3();
			Vector3 ax = rig.ContainsKey("gun_axis") ? rig["gun_axis"].AsVector3() : new Vector3(0, 0, 1);
			lift = new Transform3D(Basis.Identity, gp) * new Transform3D(GdGeom.AxisAngle(ax, (float)Mathf.DegToRad(elevation)), Vector3.Zero)
					* new Transform3D(Basis.Identity, -gp);
		}
		GArray nodes = rig["nodes"].AsGodotArray();
		GArray bases = rig["base"].AsGodotArray();
		GArray gun = A(rig, "gun");
		for (int i = 0; i < nodes.Count; i++)
		{
			GodotObject o = nodes[i].AsGodotObject();
			if (GodotObject.IsInstanceValid(o))
			{
				bool is_gun = i < gun.Count && gun[i].AsBool();
				((Node3D)o).Transform = move * (is_gun ? lift : Transform3D.Identity) * bases[i].AsTransform3D();
			}
		}
	}

	/// <summary>(turret yaw, gun elevation) in degrees, kept inside the rig's "limits" (unchanged without them). Yaw is
	/// measured from straight ahead and wrapped to -180..180 first; a traverse of 360 deg or more is not limited.</summary>
	public static Vector2 clamp_aim(GDict rig, double yaw, double elevation)
	{
		GDict lim = D(rig, "limits");
		if (lim.Count == 0)
			return new Vector2((float)yaw, (float)elevation);
		yaw = Mathf.Wrap(yaw, -180.0, 180.0);
		GArray ly = lim.ContainsKey("yaw") ? lim["yaw"].AsGodotArray() : new GArray { -180.0, 180.0 };
		if (ly[1].AsDouble() - ly[0].AsDouble() < 360.0)
			yaw = GdGeom.Clamp(yaw, ly[0].AsDouble(), ly[1].AsDouble());
		GArray lp = lim.ContainsKey("pitch") ? lim["pitch"].AsGodotArray() : new GArray { -90.0, 90.0 };
		double lo = lp[0].AsDouble();
		double hi = lp[1].AsDouble();
		foreach (Variant row in A(lim, "table"))       // [yaw_from, yaw_to, pitch_min, pitch_max]
		{
			GArray r = row.AsGodotArray();
			if (r.Count >= 4 && yaw >= r[0].AsDouble() && yaw <= r[1].AsDouble())
			{
				lo = r[2].AsDouble();
				hi = r[3].AsDouble();
				break;
			}
		}
		return new Vector2((float)yaw, (float)GdGeom.Clamp(elevation, Math.Min(lo, hi), Math.Max(lo, hi)));
	}

	/// <summary>The model's main gun limits ({} = none): {"yaw": [min, max], "pitch": [min, max], "table": [...]}.</summary>
	public static GDict gun_limits(Node model) => D(turret_rig(model), "limits");

	/// <summary>True when the model's main gun can be elevated.</summary>
	public static bool has_gun_elevation(Node model) => turret_rig(model).ContainsKey("gun_pivot");

	internal static ShaderMaterial _material(GDict m, GDict look, Texture2D camo, double tile, string dir)
	{
		var mat = new ShaderMaterial();
		mat.Shader = _shader;
		string mode_name = GV(m, "mode", "flat").AsString();
		int mode = MODES.TryGetValue(mode_name, out int md) ? md : 4;
		if (mode == 1 && camo == null)
			mode = 0;
		Texture2D tex = _texture(dir, G(m, "tex"));
		mat.SetShaderParameter("mode", mode);
		mat.SetShaderParameter("has_tex", tex != null);
		if (tex != null)
			mat.SetShaderParameter("albedo_tex", tex);
		if (camo != null)
			mat.SetShaderParameter("camo_tex", camo);
		mat.SetShaderParameter("camo_tile", tile);
		mat.SetShaderParameter("units_per_m", _units);
		mat.SetShaderParameter("gain", F(m, "gain", 1.0));
		mat.SetShaderParameter("saturation", F(m, "sat", 1.0));
		mat.SetShaderParameter("alpha_cut", GV(m, "alpha", false).AsBool());
		mat.SetShaderParameter("paint_saturation", F(look, "paint_saturation", 1.3));
		mat.SetShaderParameter("paint_value", F(look, "paint_value", 1.1));
		mat.SetShaderParameter("detail_strength", F(look, "detail_strength", 0.3));
		mat.SetShaderParameter("miniature", GV(look, "miniature", true).AsBool());
		mat.SetShaderParameter("rough", F(look, "roughness", 0.55));
		mat.SetShaderParameter("spec", F(look, "specular", 0.35));
		return mat;
	}

	/// <summary>The box around every mesh below `root`, in `root`'s space.</summary>
	public static Aabb bounds(Node3D root)
	{
		var box = new Aabb();
		bool first = true;
		var stack = new List<(Node n, Transform3D t)> { (root, Transform3D.Identity) };
		while (stack.Count > 0)
		{
			var item = stack[^1];
			stack.RemoveAt(stack.Count - 1);
			Node n = item.n;
			Transform3D t = item.t;
			if (n is Node3D n3 && n != root)
				t = t * n3.Transform;
			if (n is MeshInstance3D mi && mi.Mesh != null)
			{
				Aabb b = GdGeom.Xform(t, mi.Mesh.GetAabb());
				box = first ? b : box.Merge(b);
				first = false;
			}
			foreach (Node c in n.GetChildren())
				stack.Add((c, t));
		}
		return !first ? box : new Aabb(new Vector3(-2, 0, -1), new Vector3(4, 2, 2));
	}
}
