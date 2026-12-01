class_name CardModels
extends RefCounted
## Optional 3D model of each card, made by the Asset Explorer's card renderer
## (tools/card_render/export_models.py) and shown in the card window by ModelView.
## Nothing is baked: a card_models folder holds
##   models/<name>.gltf + .bin   geometry shared by every card / nation with the same vehicle (materials ty_m<k>)
##   textures/<md5>.webp         the model's own textures (each file once), camo/<md5>.webp the camouflages
##   index.json                  {"version": 2, "cards": {id: {model, camo, camo_tile, materials: {ty_m<k>: {mode,
##                               tex, gain, sat, alpha}}, look, pose, turret_pivot, air, commander}}}
## HQ cards' "commander" {model, materials, hatch, lid, turret}: a figure model of its own, stood in the hatch and
## turned with the turret here, the closed lid cut out by the shader (_add_commander).
## and the paint is made here like blender_render.build_material does for the card picture (PAINT_SHADER: camo
## projected in object space, the texture as detail, saturation / value; the wash and drybrushed edges are left out).
## The turret is turned and aircraft banked as on the card picture (pose).
## Folders, later ones win: card_models next to the program (.exe), res://card_models (from the editor; it has a
## .gdignore: not imported), user://card_models. Files are read on WorkerThreadPool threads; geometry and textures
## stay in memory (shared by every card that uses them; CACHE_MODELS / CACHE_TEXTURES).

const DIR_NAME := "card_models"
const CACHE_MODELS := 6
const CACHE_TEXTURES := 96

## blender_render.build_material / miniature() in a shader. Blender works in linear colour, so do these (textures
## are sampled as sRGB -> linear). Object coordinates are Blender's: (x, -z, y) of Godot's model space.
const PAINT_SHADER := """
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
"""
const MODES := {"paint": 0, "camo": 1, "black": 2, "glass": 3, "flat": 4, "earth": 5, "grass": 6}

static var _index: Dictionary = {}      # card id -> [folder, entry]
static var _indexed: bool = false
static var _models: Array = []          # [[path, PackedScene]] most recent last (resources: freed by themselves)
static var _textures: Dictionary = {}   # path -> Texture2D
static var _jobs: Array = []            # [task id, out {"scene", "images", "error"}, [Callable], path]
static var _shader: Shader
static var _units: float = 1.0          # file units per full-size metre of the model being assembled


## The folders looked in, lowest priority first (absolute paths).
static func folders() -> PackedStringArray:
	var out: PackedStringArray = []
	out.append(OS.get_executable_path().get_base_dir().path_join(DIR_NAME))
	if OS.has_feature("editor"):
		out.append(ProjectSettings.globalize_path("res://" + DIR_NAME))
	out.append(ProjectSettings.globalize_path("user://" + DIR_NAME))
	return out


static func _scan() -> void:
	_index.clear()
	_indexed = true
	for dir: String in folders():
		var idx: String = dir.path_join("index.json")
		if not FileAccess.file_exists(idx):
			continue
		var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(idx))
		if not (data is Dictionary) or int((data as Dictionary).get("version", 0)) != 2:
			continue
		var cards: Dictionary = (data as Dictionary).get("cards", {})
		for id: String in cards:
			var e: Dictionary = cards[id]
			if _main_file(e) != "" and FileAccess.file_exists(dir.path_join(_main_file(e))):
				_index[id] = [dir, e]


## The vehicle's file, or for infantry without a transport the card picture's team.
static func _main_file(e: Dictionary) -> String:
	if e.get("model") != null and str(e.get("model")) != "":
		return str(e["model"])
	var opts: Array = e.get("teams", [])
	if opts.is_empty():
		return ""
	return str((opts[clampi(int(e.get("team", 0)), 0, opts.size() - 1)] as Dictionary).get("model", ""))


static func find_path(id: String) -> String:
	if not _indexed:
		_scan()
	if not _index.has(id):
		return ""
	var item: Array = _index[id]
	return str(item[0]).path_join(_main_file(item[1]))


static func has_model(id: String) -> bool:
	return find_path(id) != ""


## The card's entry of index.json ({} = no model): pose, paint ...
static func info(id: String) -> Dictionary:
	if not _indexed:
		_scan()
	return (_index[id][1] as Dictionary) if _index.has(id) else {}


static func model_count() -> int:
	if not _indexed:
		_scan()
	return _index.size()


## Lists the folders again and drops what is in memory (files added or changed outside the program).
static func forget_all() -> void:
	_indexed = false
	_models.clear()
	_textures.clear()
	InfantryRig.forget_all()


## When the program quits: lets go of everything in memory while the renderer is still there (static variables
## outlive it, and Godot reported the models / shaders as leaked).
static func release() -> void:
	forget_all()
	_shader = null
	ModelView.release()


## The infantry team options of a card ([] = not an infantry card): {name, count, main, base, base_m, model,
## materials}; info(id)["team"] = the card picture's team (the one with the most copies).
static func teams(id: String) -> Array:
	return info(id).get("teams", [])


## Calls `done(node: Node3D or null, info: Dictionary, error: String)` with the card's model painted and posed
## like its card picture (`turret` false = turret straight ahead). Infantry cards: team option `team` (-1 = the
## card picture's) on its base beside the card's transport, where the render puts it. In memory: at once;
## otherwise a worker thread reads the files and `done` is called on a later frame.
static func load_model(id: String, done: Callable, turret: bool = true, team: int = -1) -> void:
	if not has_model(id):
		done.call(null, {}, Lang.t("No 3D model for this card."))
		return
	RenderingServer.set_debug_generate_wireframes(true)    # before the meshes are made: the Wireframe setting
	var dir: String = str(_index[id][0])
	var e: Dictionary = _index[id][1]
	var tm: Dictionary = {}
	var opts: Array = e.get("teams", [])
	var team_i: int = -1
	if not opts.is_empty():
		team_i = clampi(team if team >= 0 else int(e.get("team", 0)), 0, opts.size() - 1)
		tm = opts[team_i]
	# infantry: the men are posed here from card_models/infantry (InfantryRig), the team file is base + grass
	var rig: String = str(tm.get("rig", "")) if tm.get("rig") != null else ""
	var team_key: String = "%s|%d" % [id, team_i]
	InfantryRig._load_choices()                             # on this thread, before any worker reads them
	var paths: PackedStringArray = []                       # [vehicle or "", team or ""]
	paths.append(dir.path_join(str(e["model"])) if e.get("model") != null and str(e.get("model")) != "" else "")
	paths.append(dir.path_join(str(tm["model"])) if not tm.is_empty() else "")
	var cm: Dictionary = _commander(e)                      # HQ: the commander figure, stood in his hatch here
	paths.append(dir.path_join(str(cm["model"])) if not cm.is_empty() else "")
	var want: PackedStringArray = []                        # texture files not in memory yet
	for f: String in _texture_files(e) + _texture_files(tm) + _texture_files(cm):
		var p: String = dir.path_join(f)
		if not _textures.has(p) and not want.has(p):
			want.append(p)
	var need: PackedStringArray = []                        # model files not in memory yet
	for p: String in paths:
		if p != "" and _model(p) == null:
			need.append(p)
	var finish: Callable = func() -> void:
		if not done.is_valid():                     # the view may have been closed meanwhile
			return
		var node: Node3D = _assemble(paths, dir, e, tm, turret, rig, team_key)
		if node == null:
			done.call(null, {}, Lang.t("Could not read the 3D model: %s") % " ".join(paths))
		else:
			done.call(node, e, "")
	var root: Window = (Engine.get_main_loop() as SceneTree).root
	if not root.tree_exiting.is_connected(CardModels.release):
		root.tree_exiting.connect(CardModels.release)
	var rig_ready: bool = rig == "" or InfantryRig.ready(dir, rig, team_key)
	if need.is_empty() and want.is_empty() and rig_ready:
		finish.call()
		return
	var out: Dictionary = {}
	var job: Array = [] if rig_ready else [dir, rig, team_key, _textures.duplicate()]
	var task: int = WorkerThreadPool.add_task(CardModels._read.bind(need, want, out, job), false, "card model")
	_jobs.append([task, out, finish])
	var tree: SceneTree = Engine.get_main_loop() as SceneTree
	if not tree.process_frame.is_connected(CardModels._collect):
		tree.process_frame.connect(CardModels._collect)


## The vehicle (painted, turret turned) and the infantry team on its base beside it. The files are at 1:100 in mm
## (`units_per_m` 10); the result is wrapped in a node scaled back to full-size metres, the units of the viewer's
## lights, moss, depth of field and the pose numbers.
static func _assemble(paths: PackedStringArray, dir: String, e: Dictionary, tm: Dictionary, turret: bool,
		rig: String = "", team_key: String = "") -> Node3D:
	_units = maxf(float(e.get("units_per_m", 1.0)), 0.001)
	var u: float = _units
	var root: Node3D = Node3D.new()
	var vehicle: Node3D = null
	if paths[0] != "":
		var vs: PackedScene = _model(paths[0])
		if vs == null:
			root.free()
			return null
		vehicle = _paint(vs.instantiate() as Node3D, dir, e, turret)
		root.add_child(vehicle)
		if paths.size() > 2 and paths[2] != "":
			var cs: PackedScene = _model(paths[2])
			if cs != null:
				_add_commander(vehicle, cs.instantiate() as Node3D, dir, e, turret)
	if paths[1] != "":
		var ts: PackedScene = _model(paths[1])
		if ts == null:
			root.free()
			return null
		var team: Node3D = _paint(ts.instantiate() as Node3D, dir,
				{"materials": tm.get("materials", {}), "look": e.get("look", {}), "grass": tm.get("grass")}, false)
		if rig != "":                                # the men, each posed from his own soldier model + weapons
			InfantryRig.build(team, dir, rig, team_key, e.get("look", {}))
		var base: Array = tm.get("base_mm", [50.0, 32.0])
		var depth: float = float(base[1]) / 10.0 * u      # base mm at 1:100 -> full-size m -> file units
		if vehicle != null:
			# blender_render.py: the base on the camera's side of the vehicle (right side when the camera looks from
			# the right), `gap` away from it, `forward_shift` x the length forward of its middle, on the ground
			var vb: AABB = bounds(root)
			var place: Dictionary = e.get("place", {})
			var gap: float = float(place.get("gap", 0.9)) * u
			var right: bool = float(e.get("pose", {}).get("azimuth", -48.0)) <= 0.0
			var z: float = (vb.end.z + gap + depth / 2.0) if right else (vb.position.z - gap - depth / 2.0)
			team.position = Vector3(vb.get_center().x + float(place.get("forward_shift", 0.18)) * vb.size.x,
					vb.position.y, z)
		# the team turned on its base (pose editor, Infantry page: degrees, counter-clockwise seen from above)
		team.rotation.y = deg_to_rad(float((e.get("place", {}) as Dictionary).get("yaw", 0.0)))
		root.add_child(team)
	var full: Node3D = Node3D.new()                     # back to full-size metres for the viewer
	full.scale = Vector3.ONE / u
	full.add_child(root)
	return full


## The card entry's HQ commander ({} = none): {model, materials, hatch, lid, turret} (export_models.commander_entry).
static func _commander(e: Dictionary) -> Dictionary:
	var cm: Variant = e.get("commander")
	if cm is Dictionary and str((cm as Dictionary).get("model", "")) != "" \
			and ((cm as Dictionary).get("hatch", []) as Array).size() >= 3:
		return cm
	return {}


## HQ cards: the commander figure (its own model, origin at the hatch rim, facing forward) stood in the commander's
## hatch. On the turret it joins the turret rig (turns with it) and the closed lid is cut out of the turret parts by
## the paint shader (hatch_*); nothing of it is in the vehicle's file. `turret_on`: the card's turret turn applied.
static func _add_commander(vehicle: Node3D, fig: Node3D, dir: String, e: Dictionary, turret_on: bool) -> void:
	var cm: Dictionary = _commander(e)
	_paint(fig, dir, {"materials": cm.get("materials", {}), "look": e.get("look", {})}, false)
	var h: Array = cm["hatch"]                                   # Blender axes, full-size m
	fig.name = "commander"
	var rig: Dictionary = turret_rig(vehicle)
	var cut: Array = []                                          # meshes the lid is cut out of
	var slot: int = -1                                           # the figure's place in the turret rig
	if bool(cm.get("turret", true)) and not rig.is_empty():
		var nodes: Array = rig["nodes"]
		var gun: Array = rig.get("gun", [])
		for i in nodes.size():
			if not (i < gun.size() and bool(gun[i])):
				cut.append(nodes[i])
		(nodes[0] as Node3D).get_parent().add_child(fig)
		slot = nodes.size()
		nodes.append(fig)
		(rig["base"] as Array).append(Transform3D.IDENTITY)
		gun.append(false)
		rig["gun"] = gun
	else:
		var meshes: Array = vehicle.find_children("*", "MeshInstance3D", true, false)
		if meshes.is_empty():
			vehicle.add_child(fig)
		else:
			(meshes[0] as Node).get_parent().add_child(fig)
		cut = meshes
	var mats: Array = []                                         # the turret's own copies with the lid cut
	var lid: Array = cm.get("lid", [])
	if lid.size() < 3:
		cut = []
	for mi: MeshInstance3D in cut:
		if mi.mesh == null:
			continue
		for s in mi.mesh.get_surface_count():
			var m: ShaderMaterial = mi.get_surface_override_material(s) as ShaderMaterial
			if m == null:
				continue
			m = m.duplicate() as ShaderMaterial                  # the hull shares these materials
			mi.set_surface_override_material(s, m)
			mats.append(m)
	vehicle.set_meta("commander", {"fig": fig, "slot": slot, "mats": mats, "hatch": h, "lid": lid,
			"units": _units, "key": commander_key(e)})
	place_commander(vehicle)
	if slot >= 0:
		turn_turret(vehicle, float(rig.get("card_yaw", 0.0)) if turret_on else 0.0)


# ---------------------------------------------------------------- HQ commander: hand fixes
# The automatic hatch (export_models / card_render.commander_spot) can be wrong. A fix moves the figure from it -
# forward, right, up (full-size m, in the turret's own directions) and turns it (degrees, + = to his left) - or
# hides him; the lid cut moves with him. Kept per vehicle model (every HQ card of that model) in COMMANDER_FILE.
const COMMANDER_FILE := "user://commander_fixes.json"
const COMMANDER_FIX := {"forward": 0.0, "right": 0.0, "up": 0.0, "turn": 0.0, "lid": 1.0, "show": true}
static var _fixes: Dictionary = {}
static var _fixes_loaded: bool = false


## The fixes' key of a card entry: its vehicle model file ("" = no commander).
static func commander_key(e: Dictionary) -> String:
	return str(e.get("model", "")) if not _commander(e).is_empty() else ""


static func has_commander(id: String) -> bool:
	return commander_key(info(id)) != ""


## The card's commander fix (COMMANDER_FIX keys; all zero = the automatic place).
static func commander_fix(id: String) -> Dictionary:
	return _fix_for(commander_key(info(id)))


static func _fix_for(key: String) -> Dictionary:
	if not _fixes_loaded:
		_fixes_loaded = true
		var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(COMMANDER_FILE)) \
				if FileAccess.file_exists(COMMANDER_FILE) else null
		_fixes = data if data is Dictionary else {}
	var fix: Dictionary = COMMANDER_FIX.duplicate()
	var own: Variant = _fixes.get(key)
	if own is Dictionary:
		for k: String in COMMANDER_FIX:
			if (own as Dictionary).has(k):
				fix[k] = (own as Dictionary)[k]
	return fix


## Stores a card's commander fix (`store` false: not written to disk yet, e.g. while a slider is dragged).
## An all-default fix is removed. Move the figure of an open model with place_commander afterwards.
static func set_commander_fix(id: String, fix: Dictionary, store: bool = true) -> void:
	commander_fix(id)                                            # loads the file
	var key: String = commander_key(info(id))
	if key == "":
		return
	if fix == COMMANDER_FIX:
		_fixes.erase(key)
	else:
		_fixes[key] = fix.duplicate()
	if store:
		var f: FileAccess = FileAccess.open(COMMANDER_FILE, FileAccess.WRITE)
		if f != null:
			f.store_string(JSON.stringify(_fixes, " ", true))


## Puts the commander of a loaded model (below `model`) where the automatic hatch + the fix say, and moves the lid
## cut with him. A commander on the turret: turn the turret again afterwards (ModelView.apply_settings does).
static func place_commander(model: Node) -> void:
	var holder: Node = model
	if not holder.has_meta("commander"):
		holder = null
		for n: Node in model.find_children("*", "Node3D", true, false):
			if n.has_meta("commander"):
				holder = n
				break
	if holder == null:
		return
	var c: Dictionary = holder.get_meta("commander")
	var fig: Node3D = c["fig"]
	if not is_instance_valid(fig):
		return
	var fix: Dictionary = _fix_for(str(c["key"]))
	var h: Array = c["hatch"]
	var u: float = float(c["units"])
	var f: float = float(fix["forward"])
	var r: float = float(fix["right"])
	var hx: float = float(h[0]) + f                              # Blender axes: x forward, y left, z up
	var hy: float = float(h[1]) - r
	var straight: Transform3D = Transform3D(Basis(Vector3.UP, deg_to_rad(float(fix["turn"]))),
			Vector3(hx, float(h[2]) + float(fix["up"]), -hy) * u)
	fig.visible = bool(fix["show"])
	var slot: int = int(c["slot"])
	var rig: Dictionary = turret_rig(holder)
	if slot >= 0 and not rig.is_empty():
		(rig["base"] as Array)[slot] = straight
	fig.transform = straight
	var lid: Array = c["lid"]
	for m: ShaderMaterial in c["mats"]:
		m.set_shader_parameter("hatch_xy", Vector2(hx, hy))
		m.set_shader_parameter("hatch_r", float(lid[0]) * float(fix["lid"]) if fix["show"] else 0.0)
		m.set_shader_parameter("hatch_band", Vector2(float(lid[1]), float(lid[2])))


static func _texture_files(e: Dictionary) -> PackedStringArray:
	var out: PackedStringArray = []
	for k: String in ["camo", "sky", "grass"]:
		if e.get(k) != null and str(e.get(k)) != "":
			out.append(str(e[k]))
	var mats: Dictionary = e.get("materials", {})
	for m: String in mats:
		var t: String = str((mats[m] as Dictionary).get("tex", ""))
		if t != "" and not out.has(t):
			out.append(t)
	return out


static func _model(path: String) -> PackedScene:
	for i in _models.size():
		if _models[i][0] == path:
			var item: Array = _models[i]
			_models.remove_at(i)
			_models.append(item)                    # most recently used last
			return item[1]
	return null


## Worker thread: the model files (scenes), the texture images and an infantry team's men (rig: [dir, team file,
## team key, textures in memory] or []).
static func _read(paths: PackedStringArray, images: PackedStringArray, out: Dictionary, rig: Array = []) -> void:
	if not rig.is_empty():
		out["rig"] = InfantryRig.read(rig[0], rig[1], rig[2], rig[3])
	var scenes: Dictionary = {}
	for path: String in paths:
		var doc: GLTFDocument = GLTFDocument.new()
		var state: GLTFState = GLTFState.new()
		if doc.append_from_file(path, state) == OK:
			scenes[path] = doc.generate_scene(state)
	out["scenes"] = scenes
	var imgs: Dictionary = {}
	for p: String in images:
		var img: Image = Image.load_from_file(p)
		if img != null and not img.is_empty():
			img.generate_mipmaps()
			imgs[p] = img
	out["images"] = imgs


static func _collect() -> void:
	for job: Array in _jobs.duplicate():
		if not WorkerThreadPool.is_task_completed(int(job[0])):
			continue
		WorkerThreadPool.wait_for_task_completion(int(job[0]))
		_jobs.erase(job)
		var out: Dictionary = job[1]
		if out.has("rig"):
			InfantryRig.merge(out["rig"])
			var ri: Dictionary = (out["rig"] as Dictionary).get("images", {})
			for p: String in ri:
				_textures[p] = ImageTexture.create_from_image(ri[p])
		var imgs: Dictionary = out.get("images", {})
		for p: String in imgs:
			_textures[p] = ImageTexture.create_from_image(imgs[p])
		while _textures.size() > CACHE_TEXTURES:
			_textures.erase(_textures.keys()[0])
		var scenes: Dictionary = out.get("scenes", {})
		for path: String in scenes:
			var scene: Node3D = scenes[path]
			for n: Node in scene.find_children("*", "", true, false):
				n.owner = scene                     # so pack() keeps every part
			var template: PackedScene = PackedScene.new()
			template.pack(scene)
			scene.free()
			_models.append([path, template])
			while _models.size() > CACHE_MODELS:
				_models.pop_front()
		var finish: Callable = job[2]
		if finish.is_valid():
			finish.call()
	if _jobs.is_empty():
		var tree: SceneTree = Engine.get_main_loop() as SceneTree
		if tree.process_frame.is_connected(CardModels._collect):
			tree.process_frame.disconnect(CardModels._collect)


## A picture of the card's entry ("sky" = the card picture's sky), once the model is loaded (null = none).
static func card_texture(id: String, key: String) -> Texture2D:
	if not _index.has(id):
		return null
	return _texture(str(_index[id][0]), (_index[id][1] as Dictionary).get(key))


static func _texture(dir: String, rel: Variant) -> Texture2D:
	if rel == null or str(rel) == "":
		return null
	return _textures.get(dir.path_join(str(rel))) as Texture2D


## Card paint on every part, the turret turned and the aircraft attitude of the card picture.
static func _paint(root: Node3D, dir: String, e: Dictionary, turret: bool) -> Node3D:
	if _shader == null:
		_shader = Shader.new()
		_shader.code = PAINT_SHADER.replace("//NOISE3", CardScenery.NOISE3_FUNC)
	var look: Dictionary = e.get("look", {})
	var mats: Dictionary = e.get("materials", {})
	var camo: Texture2D = _texture(dir, e.get("camo"))
	var made: Dictionary = {}
	var turret_nodes: Array = []
	for mi: MeshInstance3D in root.find_children("*", "MeshInstance3D", true, false):
		if String(mi.name).begins_with("turret__"):
			turret_nodes.append(mi)
		if mi.mesh == null:
			continue
		for s in mi.mesh.get_surface_count():
			var src: Material = mi.mesh.surface_get_material(s)
			var name: String = src.resource_name if src != null else ""
			if not made.has(name):
				var m: Dictionary = mats.get(name, {"mode": "flat"})
				if name.begins_with("team_base"):          # infantry base: blender_render.base_material
					m = {"mode": "earth"}
				elif name.begins_with("team_grass"):       # its static grass: cards cut out of the blade atlas
					m = {"mode": "grass"}
					if e.get("grass") != null and str(e.get("grass")) != "":
						m = {"mode": "grass", "tex": e["grass"], "alpha": true}
				made[name] = _material(m, look, camo, float(e.get("camo_tile", 4.0)), dir)
			mi.set_surface_override_material(s, made[name])
	var pose: Dictionary = e.get("pose", {})
	if not turret_nodes.is_empty():
		# the turret rig (turn_turret): the turret parts, their straight-ahead transforms and the pivot
		var pivot: Vector3
		var piv: Variant = e.get("turret_pivot")
		if piv is Array and (piv as Array).size() >= 3:                       # Blender axes, full-size m
			pivot = Vector3(float(piv[0]), float(piv[2]), -float(piv[1])) * _units
		else:                                       # no skeleton: the middle of the turret parts (as the render)
			var b: AABB = AABB()
			for i in turret_nodes.size():
				var n: MeshInstance3D = turret_nodes[i]
				var nb: AABB = n.transform * n.mesh.get_aabb()
				b = nb if i == 0 else b.merge(nb)
			pivot = b.get_center()
		var base: Array = []
		var gun: Array = []                         # per turret node: true = the main gun (it also elevates)
		for n: Node3D in turret_nodes:
			base.append(n.transform)
			gun.append(String(n.name).begins_with("turret__gun__"))
		var gp: Variant = e.get("gun_pivot")
		var rig: Dictionary = {"nodes": turret_nodes, "base": base, "pivot": pivot, "gun": gun,
				"card_yaw": float(pose.get("turret_yaw", 0.0))}
		var lim: Variant = e.get("gun_limits")     # main gun traverse / elevation (export_models gun_limits.json)
		if lim is Dictionary and not (lim as Dictionary).is_empty():
			rig["limits"] = lim
		if gp is Array and (gp as Array).size() >= 3 and gun.has(true):     # Blender axes, full-size m
			rig["gun_pivot"] = Vector3(float(gp[0]), float(gp[2]), -float(gp[1])) * _units
			var ga: Variant = e.get("gun_axis")                             # Blender axes; + = muzzle up
			rig["gun_axis"] = Vector3(float(ga[0]), float(ga[2]), -float(ga[1])).normalized() \
					if ga is Array and (ga as Array).size() >= 3 else Vector3(0, 0, 1)
		root.set_meta("turret_rig", rig)
		turn_turret(root, float(pose.get("turret_yaw", 0.0)) if turret else 0.0)
	var bank: float = float(pose.get("bank", 0.0))
	var pitch: float = float(pose.get("pitch", 0.0))
	if bank != 0.0 or pitch != 0.0:                 # Blender RotY(pitch) @ RotX(bank) about the middle
		var c: Vector3 = bounds(root).get_center()
		var att: Basis = Basis(Vector3(0, 0, -1), deg_to_rad(pitch)) * Basis(Vector3.RIGHT, deg_to_rad(bank))
		root.transform = Transform3D(Basis.IDENTITY, c) * Transform3D(att, Vector3.ZERO) \
				* Transform3D(Basis.IDENTITY, -c) * root.transform
	return root


## The turret's rig below `model` ({} = no turret): nodes, base transforms, pivot, card_yaw (the card picture's
## turn, degrees).
static func turret_rig(model: Node) -> Dictionary:
	if model == null:
		return {}
	if model.has_meta("turret_rig"):
		return model.get_meta("turret_rig")
	for n: Node in model.find_children("*", "Node3D", true, false):
		if n.has_meta("turret_rig"):
			return n.get_meta("turret_rig")
	return {}


## Turns the turret (with cupola and roof MGs) to `yaw` degrees from straight ahead, about the turret ring
## (positive = to the left, as blender_render.py's turret_yaw), and elevates the main gun by `elevation` degrees
## about its trunnion (positive = muzzle up; WARNO models with a "Turret Gun" part and a gun_pivot). Nothing
## happens for a model without a turret.
## The turret / gun limits are the real vehicle's (card entry "gun_limits": War Thunder data or published figures,
## user request 2026-11-28): the turret stays inside its traverse and the gun inside its depression / elevation
## (the "table" ones where they change with the turret's direction, e.g. over the engine deck).
static func turn_turret(model: Node, yaw: float, elevation: float = 0.0) -> void:
	var rig: Dictionary = turret_rig(model)
	if rig.is_empty():
		return
	var aim: Vector2 = clamp_aim(rig, yaw, elevation)
	yaw = aim.x
	elevation = aim.y
	var pivot: Vector3 = rig["pivot"]
	var rot: Transform3D = Transform3D(Basis(Vector3.UP, deg_to_rad(yaw)), Vector3.ZERO)
	var move: Transform3D = Transform3D(Basis.IDENTITY, pivot) * rot * Transform3D(Basis.IDENTITY, -pivot)
	var lift: Transform3D = Transform3D.IDENTITY
	if rig.has("gun_pivot") and elevation != 0.0:
		# about the horizontal axis across the hull (card entry gun_axis: forward x up, so + lifts the muzzle)
		var gp: Vector3 = rig["gun_pivot"]
		var ax: Vector3 = rig.get("gun_axis", Vector3(0, 0, 1))
		lift = Transform3D(Basis.IDENTITY, gp) * Transform3D(Basis(ax, deg_to_rad(elevation)), Vector3.ZERO) \
				* Transform3D(Basis.IDENTITY, -gp)
	var nodes: Array = rig["nodes"]
	var base: Array = rig["base"]
	var gun: Array = rig.get("gun", [])
	for i in nodes.size():
		if is_instance_valid(nodes[i]):
			var is_gun: bool = i < gun.size() and bool(gun[i])
			(nodes[i] as Node3D).transform = move * (lift if is_gun else Transform3D.IDENTITY) * (base[i] as Transform3D)


## (turret yaw, gun elevation) in degrees, kept inside the rig's "limits" (unchanged without them). Yaw is
## measured from straight ahead and wrapped to -180..180 first; a traverse of 360 deg or more is not limited.
static func clamp_aim(rig: Dictionary, yaw: float, elevation: float) -> Vector2:
	var lim: Dictionary = rig.get("limits", {})
	if lim.is_empty():
		return Vector2(yaw, elevation)
	yaw = wrapf(yaw, -180.0, 180.0)
	var ly: Array = lim.get("yaw", [-180.0, 180.0])
	if float(ly[1]) - float(ly[0]) < 360.0:
		yaw = clampf(yaw, float(ly[0]), float(ly[1]))
	var lp: Array = lim.get("pitch", [-90.0, 90.0])
	var lo: float = float(lp[0])
	var hi: float = float(lp[1])
	for row: Variant in lim.get("table", []):       # [yaw_from, yaw_to, pitch_min, pitch_max]
		var r: Array = row
		if r.size() >= 4 and yaw >= float(r[0]) and yaw <= float(r[1]):
			lo = float(r[2])
			hi = float(r[3])
			break
	return Vector2(yaw, clampf(elevation, minf(lo, hi), maxf(lo, hi)))


## The model's main gun limits ({} = none): {"yaw": [min, max], "pitch": [min, max], "table": [...]}.
static func gun_limits(model: Node) -> Dictionary:
	return turret_rig(model).get("limits", {})


## True when the model's main gun can be elevated.
static func has_gun_elevation(model: Node) -> bool:
	return turret_rig(model).has("gun_pivot")


static func _material(m: Dictionary, look: Dictionary, camo: Texture2D, tile: float, dir: String) -> ShaderMaterial:
	var mat: ShaderMaterial = ShaderMaterial.new()
	mat.shader = _shader
	var mode: int = int(MODES.get(str(m.get("mode", "flat")), 4))
	if mode == 1 and camo == null:
		mode = 0
	var tex: Texture2D = _texture(dir, m.get("tex"))
	mat.set_shader_parameter("mode", mode)
	mat.set_shader_parameter("has_tex", tex != null)
	if tex != null:
		mat.set_shader_parameter("albedo_tex", tex)
	if camo != null:
		mat.set_shader_parameter("camo_tex", camo)
	mat.set_shader_parameter("camo_tile", tile)
	mat.set_shader_parameter("units_per_m", _units)
	mat.set_shader_parameter("gain", float(m.get("gain", 1.0)))
	mat.set_shader_parameter("saturation", float(m.get("sat", 1.0)))
	mat.set_shader_parameter("alpha_cut", bool(m.get("alpha", false)))
	mat.set_shader_parameter("paint_saturation", float(look.get("paint_saturation", 1.3)))
	mat.set_shader_parameter("paint_value", float(look.get("paint_value", 1.1)))
	mat.set_shader_parameter("detail_strength", float(look.get("detail_strength", 0.3)))
	mat.set_shader_parameter("miniature", bool(look.get("miniature", true)))
	mat.set_shader_parameter("rough", float(look.get("roughness", 0.55)))
	mat.set_shader_parameter("spec", float(look.get("specular", 0.35)))
	return mat


## The box around every mesh below `root`, in `root`'s space.
static func bounds(root: Node3D) -> AABB:
	var box: AABB = AABB()
	var first: bool = true
	var stack: Array = [[root, Transform3D.IDENTITY]]
	while not stack.is_empty():
		var item: Array = stack.pop_back()
		var n: Node = item[0]
		var t: Transform3D = item[1]
		if n is Node3D and n != root:
			t = t * (n as Node3D).transform
		var mi: MeshInstance3D = n as MeshInstance3D
		if mi != null and mi.mesh != null:
			var b: AABB = t * mi.mesh.get_aabb()
			box = b if first else box.merge(b)
			first = false
		for c: Node in n.get_children():
			stack.append([c, t])
	return box if not first else AABB(Vector3(-2, 0, -1), Vector3(4, 2, 2))
