class_name InfantryRig
extends RefCounted
## The infantry teams of the card models, posed here the way WARNO does it: every soldier model is read once
## (skinned: skeleton + mesh, the thick figures of the card pictures) and posed at run time from an animation
## frame, each man with his weapons as separate models on his hand / back bones, the squad weapon (mortar, tripod
## MG ...) on its own. Nothing is baked: any soldier, any pose, changeable while the program runs.
## Files: card_models/infantry/ (the Asset Explorer's card_render/infantry_rig.py - formats and maths there):
##   style.json             thick-figure settings: weapon cross-section scale S, hand / torso thickness, IK reach
##   teams/<team>.json      per man: place, body, pose, weapons, the bodies / poses he may switch to; squad weapons
##   soldiers/<s>.json/.bin skeleton (names, parents, bind matrices) + bind-pose mesh, 4 bone influences per vertex
##   poses/<p>.json         a WARNO animation frame: bone name -> world matrix
##   weapons/<w>.json/.bin  a weapon as modelled: mount bind, grip, preset on the hand, mesh
## Posing (inf_figures.Figures.figure): skinning matrices from the pose and the soldier's bind pose, the weapons on
## arme_1 (hands, preset applied, cross-section scaled about the grip) / arme_2 (slung, out from the thick back),
## then the hands moved onto the weapon with a two-bone IK (_support_hand). A man is a Node3D (meta "man") holding a
## Skeleton3D whose bone poses are the skinning matrices (identity binds), the soldier mesh and the weapon meshes.
## The model / pose chosen for a man (set_man) is kept in user://infantry_men.cfg, per card, team option and man.

const DIR := "infantry"
const CHOICES_FILE := "user://infantry_men.cfg"

static var _json: Dictionary = {}       # path -> parsed json
static var _bins: Dictionary = {}       # path -> PackedByteArray
static var _meshes: Dictionary = {}     # "<json path>" / "<json path>|held" -> ArrayMesh
static var _guns: Dictionary = {}       # weapon json path -> PackedVector3Array (as modelled: the IK's surface)
static var _choices: Dictionary = {}    # "card|team|man" -> {"body", "pose"}
static var _choices_loaded: bool = false

## The user's own animations (user request 2026-11-28): edited by hand in Blender, one file per animation (the
## Asset Explorer's card_render/infantry_blend.py made them), exported by its export_poses.py into USER_DIR:
## index.json {"unused": [poses], "animations": {pose: {"weapons": {weapon: file}, "excluded": [weapons]}}} and per
## (pose, weapon) {"bones": {bone: world matrix 3x4}, "gun": the held weapon's place}. Such a man is posed exactly
## as in Blender (no hand IK here). Unused animations and a weapon's excluded ones are not offered (poses_for); a man
## whose pose is one of them shows another of his poses.
const USER_DIR := "res://data/infantry_poses"
static var _user_index: Dictionary = {}
static var _user_files: Dictionary = {}  # file -> parsed pose
static var _user_loaded: bool = false


# ------------------------------------------------------------------------------------------------ user poses
static func _load_user() -> void:
	if _user_loaded:
		return
	_user_loaded = true
	var p: String = USER_DIR.path_join("index.json")
	var d: Variant = JSON.parse_string(FileAccess.get_file_as_string(p)) if FileAccess.file_exists(p) else null
	_user_index = d if d is Dictionary else {}


## Reads index.json again (after a new export from Blender); the next models posed use it.
static func reload_user_poses() -> void:
	_user_loaded = false
	_user_files.clear()
	_load_user()


## The user's pose for `pose` with held weapon `weapon` ({} = none: the game's pose and hand IK).
static func user_pose(pose: String, weapon: String) -> Dictionary:
	_load_user()
	var a: Dictionary = (_user_index.get("animations", {}) as Dictionary).get(pose, {})
	var f: String = str((a.get("weapons", {}) as Dictionary).get(weapon, ""))
	if f == "" or weapon == "":
		return {}
	if not _user_files.has(f):
		var d: Variant = JSON.parse_string(FileAccess.get_file_as_string(USER_DIR.path_join(f)))
		_user_files[f] = d if d is Dictionary and (d as Dictionary).has("bones") else {}
	return _user_files[f]


## False when the user set `pose` as unused, or left `weapon` out of it.
static func pose_allowed(pose: String, weapon: String) -> bool:
	_load_user()
	if (_user_index.get("unused", []) as Array).has(pose):
		return false
	var a: Dictionary = (_user_index.get("animations", {}) as Dictionary).get(pose, {})
	return weapon == "" or not (a.get("excluded", []) as Array).has(weapon)


## The held weapon of a team man ("" = none).
static func held_weapon(man: Dictionary) -> String:
	return str((man.get("weapons", {}) as Dictionary).get("arme_1", ""))


## The poses a man may be shown in: his options minus the ones the user does not use for his weapon (all of them
## when that would leave none).
static func poses_for(man: Dictionary) -> Array:
	var w: String = held_weapon(man)
	var out: Array = (man.get("poses", []) as Array).filter(func(p: Variant) -> bool: return pose_allowed(str(p), w))
	return out if not out.is_empty() else (man.get("poses", []) as Array)


## The card's pose for a man, or his first allowed one when the user does not use it.
static func default_pose(man: Dictionary) -> String:
	var allowed: Array = poses_for(man)
	var own: String = str(man.get("pose", ""))
	return own if allowed.has(own) or allowed.is_empty() else str(allowed[0])


# ------------------------------------------------------------------------------------------------ choices
static func _load_choices() -> void:
	_load_user()                               # here (main thread, before any worker reads choices)
	if _choices_loaded:
		return
	_choices_loaded = true
	var cfg: ConfigFile = ConfigFile.new()
	if cfg.load(CHOICES_FILE) == OK and cfg.has_section("men"):
		for k: String in cfg.get_section_keys("men"):
			var v: Variant = cfg.get_value("men", k)
			if v is Dictionary:
				_choices[k] = v


static func _save_choices() -> void:
	var cfg: ConfigFile = ConfigFile.new()
	for k: String in _choices:
		cfg.set_value("men", k, _choices[k])
	cfg.save(CHOICES_FILE)


## The body / pose shown for man `i` of a team (`team_key` = "card|team option"): the chosen one, else the card's.
static func choice(team_key: String, i: int, man: Dictionary) -> Dictionary:
	_load_choices()
	var c: Dictionary = _choices.get("%s|%d" % [team_key, i], {})
	var body: String = str(c.get("body", man.get("body", "")))
	var pose: String = str(c.get("pose", man.get("pose", "")))
	if not (man.get("bodies", []) as Array).has(body):
		body = str(man.get("body", ""))
	if not poses_for(man).has(pose):
		pose = default_pose(man)
	return {"body": body, "pose": pose}


# ------------------------------------------------------------------------------------------------ files
static func _path(dir: String, kind: String, key: String) -> String:
	return dir.path_join(DIR).path_join("%s/%s.json" % [kind, key])


## The files one man needs (soldier, pose, weapons) as [json path, has a .bin].
static func _man_files(dir: String, man: Dictionary, body: String, pose: String) -> Array:
	var out: Array = [[_path(dir, "soldiers", body), true], [_path(dir, "poses", pose), false]]
	var w: Dictionary = man.get("weapons", {})
	for b: String in w:
		out.append([_path(dir, "weapons", str(w[b])), true])
	return out


## Every file a team needs as it is shown now: [json path, has a .bin].
static func _team_files(dir: String, rel: String, team_key: String, team: Dictionary) -> Array:
	var out: Array = [[dir.path_join(DIR).path_join("style.json"), false]]
	var i: int = 0
	for man: Dictionary in team.get("men", []):
		var c: Dictionary = choice(team_key, i, man)
		out += _man_files(dir, man, c["body"], c["pose"])
		i += 1
	for sq: Dictionary in team.get("squad", []):
		out.append([_path(dir, "weapons", str(sq["weapon"])), true])
	return out


## Reads files (and their textures) that are not in memory into `out` ({"json", "bins", "images"}). Worker-safe:
## shared state is only read.
static func _read_files(dir: String, files: Array, out: Dictionary, have_tex: Dictionary) -> void:
	for f: Array in files:
		var jp: String = f[0]
		var meta: Dictionary = _json.get(jp, (out["json"] as Dictionary).get(jp, {}))
		if meta.is_empty():
			var d: Variant = JSON.parse_string(FileAccess.get_file_as_string(jp)) if FileAccess.file_exists(jp) else null
			meta = d if d is Dictionary else {}
			out["json"][jp] = meta
		if meta.is_empty() or not bool(f[1]):
			continue
		var bp: String = jp.get_base_dir().path_join(str(meta.get("bin", "")))
		if not _bins.has(bp) and not (out["bins"] as Dictionary).has(bp) and FileAccess.file_exists(bp):
			out["bins"][bp] = FileAccess.get_file_as_bytes(bp)
		for c: Dictionary in meta.get("chunks", []):
			var t: String = str((c.get("mat", {}) as Dictionary).get("tex", ""))
			var tp: String = dir.path_join(t)
			if t == "" or have_tex.has(tp) or (out["images"] as Dictionary).has(tp):
				continue
			var img: Image = Image.load_from_file(tp)
			if img != null and not img.is_empty():
				img.generate_mipmaps()
				out["images"][tp] = img


## Worker thread: everything a team needs as shown now. merge() takes the result on the main thread.
static func read(dir: String, rel: String, team_key: String, have_tex: Dictionary) -> Dictionary:
	var out: Dictionary = {"json": {}, "bins": {}, "images": {}}
	_read_files(dir, [[dir.path_join(rel), false]], out, have_tex)
	var team: Dictionary = _json.get(dir.path_join(rel), (out["json"] as Dictionary).get(dir.path_join(rel), {}))
	_read_files(dir, _team_files(dir, rel, team_key, team), out, have_tex)
	return out


## Main thread: keeps what read() got (textures into CardModels).
static func merge(got: Dictionary) -> void:
	_json.merge(got.get("json", {}))
	_bins.merge(got.get("bins", {}))
	var imgs: Dictionary = got.get("images", {})
	for p: String in imgs:
		CardModels._textures[p] = ImageTexture.create_from_image(imgs[p])


## True when every file the team needs is in memory (no worker needed). Reads nothing.
static func ready(dir: String, rel: String, team_key: String) -> bool:
	var team: Dictionary = _json.get(dir.path_join(rel), {})
	if team.is_empty():
		return false
	for f: Array in _team_files(dir, rel, team_key, team):
		var meta: Dictionary = _json.get(f[0], {})
		if meta.is_empty():
			return false
		if bool(f[1]) and not _bins.has(str(f[0]).get_base_dir().path_join(str(meta.get("bin", "")))):
			return false
		for c: Dictionary in meta.get("chunks", []):
			var t: String = str((c.get("mat", {}) as Dictionary).get("tex", ""))
			if t != "" and not CardModels._textures.has(str(f[0]).get_base_dir().get_base_dir().get_base_dir().path_join(t)):
				return false
	return true


# ------------------------------------------------------------------------------------------------ building
## Adds the men and the squad weapons to a team model (`team`: the base + grass, file units = 1:100 mm).
static func build(team: Node3D, dir: String, rel: String, team_key: String, look: Dictionary) -> void:
	var data: Dictionary = _json.get(dir.path_join(rel), {})
	var men: Node3D = Node3D.new()
	men.name = "men"
	team.add_child(men)
	var i: int = 0
	for man: Dictionary in data.get("men", []):
		var node: Node3D = Node3D.new()
		node.name = "man_%d" % i
		node.transform = _place(man["place"])
		node.set_meta("man", {"index": i, "data": man, "team_key": team_key, "dir": dir, "look": look})
		men.add_child(node)
		var c: Dictionary = choice(team_key, i, man)
		_pose_man(node, c["body"], c["pose"])
		i += 1
	for sq: Dictionary in data.get("squad", []):
		var w: Node3D = Node3D.new()
		w.name = "squad_weapon"
		w.transform = _place(sq["place"])
		men.add_child(w)
		_add_mesh(w, dir, _path(dir, "weapons", str(sq["weapon"])), "", Transform3D.IDENTITY, look, [])


## The men of a model (their Node3D, meta "man"), for picking.
static func men_of(model: Node) -> Array:
	var out: Array = []
	if model == null:
		return out
	for n: Node in model.find_children("man_*", "Node3D", true, false):
		if n.has_meta("man"):
			out.append(n)
	return out


## Shows man `node` as another soldier / in another pose (one of his options) and remembers it. Reads any file
## that is not in memory yet (small) at once.
static func set_man(node: Node3D, body: String, pose: String) -> void:
	var m: Dictionary = node.get_meta("man")
	var man: Dictionary = m["data"]
	if not (man["bodies"] as Array).has(body) or not poses_for(man).has(pose):
		return
	var got: Dictionary = {"json": {}, "bins": {}, "images": {}}
	_read_files(str(m["dir"]), _man_files(str(m["dir"]), man, body, pose), got, CardModels._textures)
	merge(got)
	_load_choices()
	var ck: String = "%s|%d" % [str(m["team_key"]), int(m["index"])]
	if body == str(man.get("body", "")) and pose == default_pose(man):
		_choices.erase(ck)                         # back to the card's own: nothing to keep
	else:
		_choices[ck] = {"body": body, "pose": pose}
	_save_choices()
	_pose_man(node, body, pose)


## The current body / pose of a man node.
static func current(node: Node3D) -> Dictionary:
	return node.get_meta("current", {})


## Highlights a man (his materials glow a little) or not.
static func highlight(node: Node3D, on: bool) -> void:
	if node == null or not is_instance_valid(node):
		return
	for mi: MeshInstance3D in node.find_children("*", "MeshInstance3D", true, false):
		for s in mi.get_surface_override_material_count():
			var sm: ShaderMaterial = mi.get_surface_override_material(s) as ShaderMaterial
			if sm != null:
				sm.set_shader_parameter("highlight", 1.0 if on else 0.0)


## The man's box in `to`'s space: his posed joints and weapon mounts, with a margin for the flesh and kit.
static func man_box(node: Node3D, to: Node3D) -> AABB:
	var xf: Transform3D = to.global_transform.affine_inverse() * node.global_transform
	var pts: PackedVector3Array = node.get_meta("joints", PackedVector3Array())
	if pts.is_empty():
		return AABB(xf.origin, Vector3.ZERO).grow(0.5)
	var box: AABB = AABB(pts[0], Vector3.ZERO)
	for p: Vector3 in pts:
		box = box.expand(p)
	return xf * box.grow(0.12)                     # OBJ metres: ~12 cm of body around the joints


# ------------------------------------------------------------------------------------------------ posing
static func _place(a: Array) -> Transform3D:
	# column-major 4x4
	return Transform3D(Basis(Vector3(a[0], a[1], a[2]), Vector3(a[4], a[5], a[6]), Vector3(a[8], a[9], a[10])),
			Vector3(a[12], a[13], a[14]))


static func _mat(m: Array) -> Transform3D:
	# 3x4 row-major
	return Transform3D(Basis(Vector3(m[0], m[4], m[8]), Vector3(m[1], m[5], m[9]), Vector3(m[2], m[6], m[10])),
			Vector3(m[3], m[7], m[11]))


## inf_figures.Figures.figure() without the skinning: {"mats": skinning matrix per bone, "posed": bone world
## matrices (before the hand IK), "guns": [{bone, weapon (json path), T, held}]}. `user` = the user's own pose for
## this animation and weapon (user_pose): its bones replace the animation's, its "gun" places the held weapon, and
## there is no hand IK (the hands are where the user put them).
static func pose_soldier(sol: Dictionary, pose: Dictionary, weapons: Dictionary, style: Dictionary,
		user: Dictionary = {}) -> Dictionary:
	var names: Array = sol["names"]
	var parents: Array = sol["parents"]
	var n: int = names.size()
	var bind: Array = []
	var inv: Array = []
	for b: Array in sol["bind"]:
		var t: Transform3D = _mat(b)
		bind.append(t)
		inv.append(t.affine_inverse())
	var pb: Dictionary = user.get("bones", {}) if not user.is_empty() else pose.get("bones", {})
	# skinning matrices (baf.Pose.skin_matrices): bones the animation lacks follow their parent
	var posed: Array = []
	posed.resize(n)
	for i in n:
		posed[i] = _posed(i, names, parents, bind, inv, pb, posed)
	var ka: int = names.find("arme_2")
	var ks: int = names.find("bip01 spine1")
	if not user.is_empty() and ka >= 0 and ks >= 0:
		# the slung weapon's bone hangs from the right hand in the skeleton: in the user's pose it stays where the
		# game's animation has it on the back, relative to the upper spine (follows the torso, not the hand)
		var game: Array = []
		game.resize(n)
		for i in n:
			game[i] = _posed(i, names, parents, bind, inv, pose.get("bones", {}), game)
		posed[ka] = (posed[ks] as Transform3D) * (game[ks] as Transform3D).affine_inverse() * (game[ka] as Transform3D)
	var mats: Array = []
	for i in n:
		mats.append((posed[i] as Transform3D) * (inv[i] as Transform3D))
	var S: Vector3 = Vector3(style.get("S", [1, 1, 1])[0], style.get("S", [1, 1, 1])[1], style.get("S", [1, 1, 1])[2])
	var torso: float = float(style.get("torso", 1.0))
	var guns: Array = []
	var held: Dictionary = {}
	for bone: String in ["arme_1", "arme_2"]:
		if not weapons.has(bone) or not names.has(bone):
			continue
		var w: Dictionary = weapons[bone]["meta"]
		var k: int = names.find(bone)
		var pk: Transform3D = posed[k]
		var wbi: Transform3D = _mat(w["bind"]).affine_inverse()
		var T0: Transform3D = pk * wbi
		var T: Transform3D = (pk * _mat(w["preset"]) * wbi) if bone == "arme_1" else T0
		if bone == "arme_1" and user.has("gun"):
			T = _mat(user["gun"])
		if bone != "arme_1" and torso != 1.0 and names.has("bip01 neck") and names.has("bip01 pelvis"):
			# slung weapon: out from the spine onto the thicker back
			var a: Vector3 = (posed[names.find("bip01 pelvis")] as Transform3D).origin
			var b: Vector3 = (posed[names.find("bip01 neck")] as Transform3D).origin
			var c: Vector3 = pk.origin
			var ab: Vector3 = b - a
			var foot: Vector3 = a + ab * clampf((c - a).dot(ab) / maxf(ab.dot(ab), 1e-12), 0.0, 1.0)
			T.origin += (torso - 1.0) * (c - foot)
		var g: Dictionary = {"bone": bone, "weapon": weapons[bone]["path"], "T": T, "T0": T0,
				"held": bone == "arme_1", "grip": w["grip"]}
		guns.append(g)
		if bone == "arme_1":
			held = g
	if not held.is_empty() and user.is_empty():
		var moved: bool = not (held["T"] as Transform3D).is_equal_approx(held["T0"])
		if moved or S != Vector3.ONE or float(style.get("hand", 1.0)) != 1.0:
			_support_hand(names, parents, bind, mats, held, S, float(style.get("hand", 1.0)),
					float(style.get("reach", 0.18)), moved)
	return {"mats": mats, "posed": posed, "guns": guns}


static func _posed(i: int, names: Array, parents: Array, bind: Array, inv: Array, pb: Dictionary, posed: Array) -> Transform3D:
	if posed[i] != null:
		return posed[i]
	var t: Transform3D
	if pb.has(names[i]):
		t = _mat(pb[names[i]])
	elif int(parents[i]) >= 0:
		var p: int = int(parents[i])
		t = _posed(p, names, parents, bind, inv, pb, posed) * (inv[p] as Transform3D) * (bind[i] as Transform3D)
	else:
		t = bind[i]
	posed[i] = t
	return t


static func _turn(a: Vector3, b: Vector3) -> Basis:
	# rotation taking direction a onto direction b, the shortest way (inf_figures._turn)
	var an: Vector3 = a.normalized()
	var bn: Vector3 = b.normalized()
	if an.dot(bn) < -0.999999 or an.is_zero_approx() or bn.is_zero_approx():
		return Basis.IDENTITY
	return Basis(Quaternion(an, bn))


static func _about(R: Basis, frm: Vector3, to: Vector3) -> Transform3D:
	return Transform3D(R, to - R * frm)


static func _below(i: int, top: int, parents: Array) -> bool:
	while i >= 0:
		if i == top:
			return true
		i = int(parents[i])
	return false


## inf_figures._support_hand: the hands follow the weapon's surface as it is scaled / moved, back off by the
## thicker palm, and each arm bends by a two-bone IK (shoulder fixed, elbow in the arm's own plane). Edits mats.
## Returns the hand bones it put on the weapon.
static func _support_hand(names: Array, parents: Array, bind: Array, mats: Array, held: Dictionary, S: Vector3,
		hand_k: float, reach: float, carry: bool) -> Array:
	var placed: Array = []
	var gun: PackedVector3Array = _guns.get(held["weapon"], PackedVector3Array())
	if gun.is_empty():
		return placed
	var T: Transform3D = held["T"]
	var T0: Transform3D = held["T0"]
	var Ti: Transform3D = T0.affine_inverse()
	var g: Array = held["grip"]
	var grip: Vector3 = Vector3(g[0], g[1], g[2])
	var k_carry: int = int(parents[names.find("arme_1")])
	for side: String in ["l", "r"]:
		var up: String = "bip01 %s upperarm" % side
		var fo: String = "bip01 %s forearm" % side
		var ha: String = "bip01 %s hand" % side
		if not names.has(ha) or not names.has(up) or not names.has(fo) or (names.find(ha) == k_carry and not carry):
			continue
		var iu: int = names.find(up)
		var i_f: int = names.find(fo)
		var ih: int = names.find(ha)
		var Sh: Vector3 = ((mats[iu] as Transform3D) * (bind[iu] as Transform3D)).origin
		var E: Vector3 = ((mats[i_f] as Transform3D) * (bind[i_f] as Transform3D)).origin
		var Wp: Vector3 = ((mats[ih] as Transform3D) * (bind[ih] as Transform3D)).origin
		var palm: Vector3 = Wp + (Wp - E) * 0.2
		var pl: Vector3 = Ti * palm
		var best: float = INF
		var j: int = -1
		for q in gun.size():
			var dd: float = gun[q].distance_squared_to(pl)
			if dd < best:
				best = dd
				j = q
		if j < 0 or sqrt(best) > reach:
			continue                                # that hand is not on the weapon in this pose
		var touch: Vector3 = T0 * gun[j]
		var moved: Vector3 = T * (grip + (gun[j] - grip) * S)
		var ax: Vector3 = Wp - E
		var foot: Vector3 = Wp + ax * ((touch - Wp).dot(ax) / maxf(ax.dot(ax), 1e-12))
		var Wt: Vector3 = Wp + (moved - touch) + (hand_k - 1.0) * (foot - touch)
		_bend_arm(names, parents, bind, mats, iu, i_f, ih, Wt)
		placed.append(ih)
	return placed


## Two-bone IK of one arm: the wrist to `Wt` (shoulder fixed, elbow in the arm's own plane); the hand only moves,
## keeping its grip angle on the weapon. Edits mats.
static func _bend_arm(names: Array, parents: Array, bind: Array, mats: Array, iu: int, i_f: int, ih: int, Wt: Vector3) -> void:
	var Sh: Vector3 = ((mats[iu] as Transform3D) * (bind[iu] as Transform3D)).origin
	var E: Vector3 = ((mats[i_f] as Transform3D) * (bind[i_f] as Transform3D)).origin
	var Wp: Vector3 = ((mats[ih] as Transform3D) * (bind[ih] as Transform3D)).origin
	var a: float = E.distance_to(Sh)
	var b: float = Wp.distance_to(E)
	var d: Vector3 = Wt - Sh
	var c: float = minf(d.length(), a + b - 1e-5)
	var u: Vector3 = d.normalized()
	var v: Vector3 = (E - Sh) - (E - Sh).dot(u) * u
	v = v.normalized() if v.length() > 1e-8 else u.cross(Vector3.UP).normalized()
	var cA: float = clampf((a * a + c * c - b * b) / (2.0 * a * c), -1.0, 1.0)
	var E2: Vector3 = Sh + a * (cA * u + sqrt(1.0 - cA * cA) * v)
	var W2: Vector3 = Sh + u * c
	var R1: Basis = _turn(E - Sh, E2 - Sh)
	var R2: Basis = _turn(R1 * (Wp - E), W2 - E2) * R1
	var D_up: Transform3D = _about(R1, Sh, Sh)
	var D_fo: Transform3D = _about(R2, E, E2)
	var D_ha: Transform3D = _about(Basis.IDENTITY, Wp, W2)   # the hand keeps its grip angle on the weapon
	for i in names.size():
		if _below(i, ih, parents):
			mats[i] = D_ha * (mats[i] as Transform3D)
		elif _below(i, i_f, parents):
			mats[i] = D_fo * (mats[i] as Transform3D)
		elif _below(i, iu, parents):
			mats[i] = D_up * (mats[i] as Transform3D)


static func _pose_man(node: Node3D, body: String, pose: String) -> void:
	var m: Dictionary = node.get_meta("man")
	var dir: String = m["dir"]
	var man: Dictionary = m["data"]
	for c: Node in node.get_children():
		node.remove_child(c)
		c.queue_free()
	node.set_meta("current", {"body": body, "pose": pose})
	var sol_p: String = _path(dir, "soldiers", body)
	var sol: Dictionary = _json.get(sol_p, {})
	var pz: Dictionary = _json.get(_path(dir, "poses", pose), {})
	var style: Dictionary = _json.get(dir.path_join(DIR).path_join("style.json"), {})
	if sol.is_empty() or pz.is_empty():
		return
	var weapons: Dictionary = {}
	var wk: Dictionary = man.get("weapons", {})
	for b: String in wk:
		var wp: String = _path(dir, "weapons", str(wk[b]))
		if _json.has(wp):
			weapons[b] = {"meta": _json[wp], "path": wp}
			_gun_points(wp)
	var r: Dictionary = pose_soldier(sol, pz, weapons, style, user_pose(pose, held_weapon(man)))
	var mats: Array = r["mats"]
	# the soldier, skinned by a skeleton whose bone poses are the skinning matrices (binds = identity)
	var skel: Skeleton3D = Skeleton3D.new()
	skel.name = "skeleton"
	node.add_child(skel)
	var skin: Skin = Skin.new()
	var joints: PackedVector3Array = PackedVector3Array()
	for b in mats.size():
		skel.add_bone("b%d" % b)
		skin.add_bind(b, Transform3D.IDENTITY)
	var bind: Array = sol["bind"]
	for b in mats.size():
		var t: Transform3D = mats[b]
		skel.set_bone_pose_position(b, t.origin)
		skel.set_bone_pose_rotation(b, t.basis.get_rotation_quaternion())
		skel.set_bone_pose_scale(b, t.basis.get_scale())
		joints.append((t * _mat(bind[b])).origin)
	var all_mats: Array = []
	var mi: MeshInstance3D = _add_mesh(skel, dir, sol_p, "", Transform3D.IDENTITY, m["look"], all_mats)
	if mi != null:
		mi.skin = skin
		mi.skeleton = NodePath("..")
	for g: Dictionary in r["guns"]:
		_add_mesh(node, dir, g["weapon"], "held" if g["held"] else "", g["T"], m["look"], all_mats)
		joints.append((g["T"] as Transform3D).origin)
	node.set_meta("joints", joints)


static func _gun_points(wp: String) -> void:
	if _guns.has(wp):
		return
	var meta: Dictionary = _json.get(wp, {})
	var raw: PackedByteArray = _bins.get(wp.get_base_dir().path_join(str(meta.get("bin", ""))), PackedByteArray())
	if raw.is_empty():
		return
	var f: PackedFloat32Array = raw.to_float32_array()
	var pts: PackedVector3Array = PackedVector3Array()
	var o: int = 0
	for c: Dictionary in meta["chunks"]:
		var n: int = int(c["verts"])
		for i in n:
			pts.append(Vector3(f[o + 3 * i], f[o + 3 * i + 1], f[o + 3 * i + 2]))
		o += 8 * n + 3 * int(c["tris"])             # pos, normal, uv, triangles
	_guns[wp] = pts


static func _add_mesh(parent: Node3D, dir: String, jp: String, variant: String, xf: Transform3D,
		look: Dictionary, mats: Array) -> MeshInstance3D:
	var mesh: ArrayMesh = _mesh(jp, variant, _json.get(dir.path_join(DIR).path_join("style.json"), {}))
	if mesh == null:
		return null
	var mi: MeshInstance3D = MeshInstance3D.new()
	mi.name = jp.get_base_dir().get_file().trim_suffix("s")
	mi.mesh = mesh
	mi.transform = xf
	parent.add_child(mi)
	var chunks: Array = (_json[jp] as Dictionary)["chunks"]
	for s in chunks.size():
		var mat: ShaderMaterial = CardModels._material((chunks[s] as Dictionary).get("mat", {"mode": "flat"}), look,
				null, 4.0, dir)
		mi.set_surface_override_material(s, mat)
		mats.append(mat)
	return mi


## The ArrayMesh of a soldier (skinned: 4 bones per vertex) or weapon file, made once; variant "held" = the
## weapon's cross-section scaled about its grip by the style's S (the thick figures' guns).
static func _mesh(jp: String, variant: String, style: Dictionary) -> ArrayMesh:
	var key: String = jp + "|" + variant
	if _meshes.has(key):
		return _meshes[key]
	var meta: Dictionary = _json.get(jp, {})
	if meta.is_empty():
		return null
	var raw: PackedByteArray = _bins.get(jp.get_base_dir().path_join(str(meta["bin"])), PackedByteArray())
	if raw.is_empty():
		return null
	var skinned: bool = meta.has("names")
	var S: Vector3 = Vector3.ONE
	var grip: Vector3 = Vector3.ZERO
	if variant == "held":
		var s: Array = style.get("S", [1, 1, 1])
		S = Vector3(s[0], s[1], s[2])
		var g: Array = meta.get("grip", [0, 0, 0])
		grip = Vector3(g[0], g[1], g[2])
	var f: PackedFloat32Array = raw.to_float32_array()
	var ints: PackedInt32Array = raw.to_int32_array()
	var mesh: ArrayMesh = ArrayMesh.new()
	var o: int = 0
	for c: Dictionary in meta["chunks"]:
		var n: int = int(c["verts"])
		var t: int = int(c["tris"])
		var pos: PackedVector3Array = PackedVector3Array()
		var nrm: PackedVector3Array = PackedVector3Array()
		var uv: PackedVector2Array = PackedVector2Array()
		pos.resize(n)
		nrm.resize(n)
		uv.resize(n)
		for i in n:
			pos[i] = grip + (Vector3(f[o + 3 * i], f[o + 3 * i + 1], f[o + 3 * i + 2]) - grip) * S
		o += 3 * n
		for i in n:
			nrm[i] = (Vector3(f[o + 3 * i], f[o + 3 * i + 1], f[o + 3 * i + 2]) / S).normalized()
		o += 3 * n
		for i in n:                               # the files' v is the OBJ export's (bottom up): Godot's is top down
			uv[i] = Vector2(f[o + 2 * i], 1.0 - f[o + 2 * i + 1])
		o += 2 * n
		var arrays: Array = []
		arrays.resize(Mesh.ARRAY_MAX)
		arrays[Mesh.ARRAY_VERTEX] = pos
		arrays[Mesh.ARRAY_NORMAL] = nrm
		arrays[Mesh.ARRAY_TEX_UV] = uv
		if skinned:
			arrays[Mesh.ARRAY_BONES] = ints.slice(o, o + 4 * n)
			o += 4 * n
			arrays[Mesh.ARRAY_WEIGHTS] = f.slice(o, o + 4 * n)
			o += 4 * n
		var idx: PackedInt32Array = ints.slice(o, o + 3 * t)
		o += 3 * t
		for k in t:                               # OBJ / glTF winding (counter-clockwise) -> Godot's (clockwise)
			var a: int = idx[3 * k + 1]
			idx[3 * k + 1] = idx[3 * k + 2]
			idx[3 * k + 2] = a
		arrays[Mesh.ARRAY_INDEX] = idx
		mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	_meshes[key] = mesh
	return mesh


## Lets go of everything in memory (CardModels.forget_all).
static func forget_all() -> void:
	_json.clear()
	_bins.clear()
	_meshes.clear()
	_guns.clear()
	_user_loaded = false                       # the user's poses (a new export from Blender) are read again
	_user_files.clear()
