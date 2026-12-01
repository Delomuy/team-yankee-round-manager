class_name PrintExport
extends RefCounted
## Exports a card's models for 3D printing, geometry only (no paint, no textures), into one .zip named after the unit:
##   <unit>.3mf                 filament printing, one object per part, laid out side by side on the plate:
##                              the vehicles - from the user's STL files when the library has them (StlLibrary,
##                              always preferred: every part picked in StlChoiceDialog - hull, turret, gun, extras -
##                              its own object), else from the card's WARNO model (CardModels, turret straight ahead,
##                              gun level, no HQ commander figure: the hatch closed) as two objects, the hull and the
##                              turret with its gun (never split: the gun stays on the turret). War Thunder card models
##                              are never exported (user request 2026-11-28); `last_notes` says what was left out.
##                              Infantry cards: the bare base of every team option (no static grass, no men)
##   <unit> - <role> <n>.obj    resin printing (infantry cards): every different infantryman (soldier + his weapons,
##                              posed as chosen in the 3D view) and every squad weapon (mortar, tripod MG ...) on its own
## Units: millimetres at 1:100 (the card model files' scale: 15 mm miniatures). 3MF is Z up; the OBJ files are Y up
## (the format's usual axes), each man standing on y = 0, centred on x / z. Triangles are written counter-clockwise
## (outward normals) and duplicate vertices are welded, so slicers see closed shells where the model has them.
## Use: PrintExport.ask_and_export(host, unit, button) (the card window's "Export 3D print..."), or
## await PrintExport.export_card(unit_id, unit_name, zip_path, stl_picks) -> "" or an error text.

const WELD := 0.0005             # mm: vertices closer than this are one
const GAP := 6.0                 # mm between the objects on the 3MF plate
const PLATE_CENTRE := Vector2(128.0, 128.0)
const PLATE_WIDTH := 230.0       # mm: a row of objects wraps to a new row past this

## What the last export left out (War Thunder models ...), for the message after it.
static var last_notes: PackedStringArray = []


## Writes the zip. `stl_picks` = StlChoiceDialog's {vehicle: {kit, files}}: those STL parts replace the card model's
## vehicle. Loads every team option of an infantry card in turn (worker threads, a few frames each).
static func export_card(id: String, unit_name: String, zip_path: String, stl_picks: Dictionary = {}) -> String:
	var base_name: String = safe_name(unit_name if unit_name.strip_edges() != "" else id)
	last_notes = PackedStringArray()
	var e: Dictionary = CardModels.info(id)
	if e.is_empty() and stl_picks.is_empty():
		return Lang.t("No 3D model for this card.")
	var opts: Array = e.get("teams", [])
	var objects: Array = []          # [{"name", "mesh", "zup"}] for the 3MF
	if not stl_picks.is_empty():
		var parts: Dictionary = await _read_stl_parts(stl_picks, base_name)
		if parts.has("error"):
			return str(parts["error"])
		objects.append_array(parts["objects"])
	if e.is_empty():                 # STL vehicles only (the card has no 3D model of its own)
		return _write_zip(zip_path, base_name, objects, [])
	var source: String = str(e.get("source", ""))
	var men: Array = []              # [{"name", "mesh"}] for the OBJ files
	var seen_men: Dictionary = {}    # body|pose|weapons -> true
	var seen_bases: Dictionary = {}  # base kind -> true
	var role_count: Dictionary = {}
	var team_count: int = maxi(opts.size(), 1)
	for ti in team_count:
		var got: Array = await _load(id, ti if not opts.is_empty() else -1)
		var node: Node3D = got[0]
		if node == null:
			return str(got[1])
		var root: Node3D = node.get_child(0) as Node3D     # the 1:100 mm level (CardModels._assemble)
		# CardModels._assemble: the vehicle first (when the card has one), the team on its base last
		var has_vehicle: bool = e.get("model") != null and str(e.get("model")) != ""
		var vehicle: Node3D = root.get_child(0) as Node3D if has_vehicle and root.get_child_count() > 0 else null
		var team: Node3D = root.get_child(root.get_child_count() - 1) as Node3D \
				if not opts.is_empty() and root.get_child_count() > (1 if has_vehicle else 0) else null
		if ti == 0 and vehicle != null and not stl_picks.is_empty():
			pass                                       # the user's STL parts stand for the vehicle
		elif ti == 0 and vehicle != null and source != "warno":
			last_notes.append(Lang.t("The vehicle's 3D model comes from War Thunder, which is never exported. "
					+ "Add STL files for it to the STL library (tools/build_stl_library.py)."))
		elif ti == 0 and vehicle != null:
			# HQ cards: no commander figure (the hatch lid is only hidden by the paint shader: the print has it closed)
			var skip: Array = []
			if vehicle.has_meta("commander"):
				skip.append((vehicle.get_meta("commander") as Dictionary).get("fig"))
			for n: Node in vehicle.find_children("commander", "Node3D", true, false):
				skip.append(n)
			# WARNO: hull and turret apart, the gun kept on the turret (its "turret__gun__" parts are turret parts)
			var turret_parts: Array = []
			for n: Node in vehicle.find_children("turret__*", "MeshInstance3D", true, false):
				if not skip.has(n):
					turret_parts.append(n)
			var hm: Dictionary = _collect(vehicle, vehicle, skip + turret_parts)
			if not (hm["v"] as PackedVector3Array).is_empty():
				objects.append({"name": base_name + (" - hull" if not turret_parts.is_empty() else ""), "mesh": hm})
			if not turret_parts.is_empty():
				var tm2: Dictionary = _collect_all(turret_parts, vehicle, skip)
				if not (tm2["v"] as PackedVector3Array).is_empty():
					objects.append({"name": base_name + " - turret", "mesh": tm2})
		if team != null:
			var tm: Dictionary = opts[ti] if ti < opts.size() else {}
			var kind: String = str(tm.get("base", "base"))
			var men_node: Node = team.find_child("men", false, false)
			if not seen_bases.has(kind):
				seen_bases[kind] = true
				var bm: Dictionary = _collect(team, team, [men_node], ["team_grass"])
				if not (bm["v"] as PackedVector3Array).is_empty():
					objects.append({"name": "%s - base %s" % [base_name, _nice(kind)], "mesh": bm})
			if men_node != null:
				for m: Node in men_node.get_children():
					var key: String = _man_key(m)
					if seen_men.has(key):
						continue
					seen_men[key] = true
					var mm: Dictionary = _collect(m, team, [])
					if (mm["v"] as PackedVector3Array).is_empty():
						continue
					var role: String = _role(m)
					role_count[role] = int(role_count.get(role, 0)) + 1
					men.append({"name": "%s - %s %d" % [base_name, role, role_count[role]], "mesh": _stand(mm)})
		node.queue_free()
	return _write_zip(zip_path, base_name, objects, men)


## The zip: <base>.3mf with `objects`, an .obj per man. "" or an error text.
static func _write_zip(zip_path: String, base_name: String, objects: Array, men: Array) -> String:
	if objects.is_empty() and men.is_empty():
		return "\n".join(last_notes) if not last_notes.is_empty() else Lang.t("The 3D model has no geometry to export.")
	var files: Dictionary = {}       # name in the zip -> bytes
	if not objects.is_empty():
		var tmp: String = ProjectSettings.globalize_path("user://print_export_tmp.3mf")
		var err: String = _write_3mf(tmp, objects, base_name)
		if err != "":
			return err
		files[base_name + ".3mf"] = FileAccess.get_file_as_bytes(tmp)
		DirAccess.remove_absolute(tmp)
	for m: Dictionary in men:
		files[str(m["name"]) + ".obj"] = obj_text(m["mesh"], str(m["name"])).to_utf8_buffer()
	var zip: ZIPPacker = ZIPPacker.new()
	var zerr: Error = zip.open(zip_path)
	if zerr != OK:
		return Lang.t("Could not write %s (error %d)") % [zip_path, zerr]
	for f: String in files:
		zip.start_file(f)
		zip.write_file(files[f])
		zip.close_file()
	zip.close()
	return ""


## Asks which STL models to use (StlChoiceDialog, when the card's vehicles have STL files), then where to save
## "<unit>.zip", exports, then says what the zip holds. `button` (optional) shows the work.
static func ask_and_export(host: Node, unit: UnitData, button: Button = null) -> void:
	if not StlLibrary.vehicles_of(unit).is_empty():
		StlChoiceDialog.open(host, unit, func(picks: Dictionary) -> void: _ask_file(host, unit, button, picks))
	else:
		_ask_file(host, unit, button, {})


static func _ask_file(host: Node, unit: UnitData, button: Button, picks: Dictionary) -> void:
	if not is_instance_valid(host):
		return
	var name: String = safe_name(unit.display_name)
	UIUtil.file_dialog(host, Lang.t("Export the 3D models for printing"), ["*.zip ; ZIP files"], true, name + ".zip",
			func(path: String) -> void:
				if path.get_extension().to_lower() != "zip":
					path += ".zip"
				var text: String = ""
				if button != null:
					text = button.text
					button.disabled = true
					button.text = Lang.t("Exporting...")
				var err: String = await export_card(String(unit.id), unit.display_name, path, picks)
				if button != null and is_instance_valid(button):
					button.disabled = false
					button.text = text
				if not is_instance_valid(host):
					return
				if err != "":
					UIUtil.message(host, Lang.t("Export 3D print"), err)
				else:
					var notes: String = ("\n\n" + "\n".join(last_notes)) if not last_notes.is_empty() else ""
					UIUtil.message(host, Lang.t("Export 3D print"), Lang.t("Saved %s:\n%s") % [path,
							"\n".join(zip_contents(path))] + notes))


## The names of the files in a zip, for the message after it (["a.3mf", "b.obj", ...]).
static func zip_contents(zip_path: String) -> PackedStringArray:
	var r: ZIPReader = ZIPReader.new()
	if r.open(zip_path) != OK:
		return PackedStringArray()
	var out: PackedStringArray = r.get_files()
	r.close()
	return out


## A file name from a unit name: no characters Windows refuses, no trailing dots / spaces.
static func safe_name(s: String) -> String:
	var out: String = s
	for ch: String in ["\\", "/", ":", "*", "?", "\"", "<", ">", "|", "\n", "\r", "\t"]:
		out = out.replace(ch, "-" if ch in ["/", "\\", ":", "|"] else "")
	out = out.strip_edges().rstrip(". ")
	return out if out != "" else "model"


# ------------------------------------------------------------------------------------------------ loading
## The picked STL parts as 3MF objects (already Z up), read on a worker thread: {"objects": [...]} or {"error"}.
static func _read_stl_parts(picks: Dictionary, base_name: String) -> Dictionary:
	var dir: String = StlLibrary.folder()
	if dir == "":
		return {"error": Lang.t("The STL folder (%s with %s) was not found.") % [StlLibrary.FOLDER_NAME, StlLibrary.LIBRARY_FILE]}
	var jobs: Array = []                      # [vehicle, kit, file]
	for vehicle: String in picks:
		for f: String in (picks[vehicle] as Dictionary).get("files", []):
			jobs.append([vehicle, str((picks[vehicle] as Dictionary).get("kit", "")), f])
	var out: Dictionary = {}
	StlLibrary.kit("")                        # loads the library on this thread first
	var task: int = WorkerThreadPool.add_task(func() -> void:
		var objs: Array = []
		var several: bool = picks.size() > 1
		for j: Array in jobs:
			var m: Dictionary = StlLibrary.read_part(dir, j[1], j[2])
			if m.has("error"):
				out["error"] = m["error"]
				return
			var part: String = StlChoiceDialog.part_name(j[2])
			objs.append({"name": "%s - %s" % [base_name, (str(j[0]) + " " + part) if several else part],
					"mesh": m, "zup": true})
		out["objects"] = objs, false, "STL parts")
	var tree: SceneTree = Engine.get_main_loop() as SceneTree
	while not WorkerThreadPool.is_task_completed(task):
		await tree.process_frame
	WorkerThreadPool.wait_for_task_completion(task)
	return out


static func _load(id: String, team: int) -> Array:
	var box: Dictionary = {"done": false, "node": null, "err": ""}
	CardModels.load_model(id, func(n: Node3D, _info: Dictionary, err: String) -> void:
		box["node"] = n
		box["err"] = err
		box["done"] = true, false, team)        # turret straight ahead, gun level: the way a kit is built
	var tree: SceneTree = Engine.get_main_loop() as SceneTree
	while not bool(box["done"]):
		await tree.process_frame
	return [box["node"], box["err"]]


static func _man_key(m: Node) -> String:
	if not m.has_meta("man"):                      # a squad weapon: its (shared) mesh
		var ids: PackedStringArray = []
		for mi: MeshInstance3D in m.find_children("*", "MeshInstance3D", true, false):
			ids.append(str(mi.mesh.get_instance_id()) if mi.mesh != null else "")
		return "squad|" + ",".join(ids)
	var cur: Dictionary = InfantryRig.current(m as Node3D)
	var data: Dictionary = (m.get_meta("man") as Dictionary).get("data", {})
	var w: Dictionary = data.get("weapons", {})
	var wk: Array = w.keys()
	wk.sort()
	var ws: PackedStringArray = []
	for k: Variant in wk:
		ws.append("%s=%s" % [k, w[k]])
	return "%s|%s|%s" % [cur.get("body", ""), cur.get("pose", ""), ",".join(ws)]


static func _role(m: Node) -> String:
	if not m.has_meta("man"):
		return "squad weapon"
	var data: Dictionary = (m.get_meta("man") as Dictionary).get("data", {})
	var r: String = str(data.get("role", "")).strip_edges()
	return _nice(r) if r != "" else "soldier"


static func _nice(s: String) -> String:
	return s.replace("_", " ").strip_edges()


# ------------------------------------------------------------------------------------------------ geometry
## Every visible mesh below `top` (skinned ones posed on the CPU like the GPU does), in `frame`'s space, welded:
## {"v": PackedVector3Array, "t": PackedInt32Array (counter-clockwise)}. `skip`: nodes left out with everything
## below them; `skip_mats`: surfaces whose material name starts with one of these.
static func _collect(top: Node, frame: Node, skip: Array, skip_mats: Array = []) -> Dictionary:
	var verts: PackedVector3Array = PackedVector3Array()
	var tris: PackedInt32Array = PackedInt32Array()
	var weld: Dictionary = {}
	var stack: Array = [top]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		if skip.has(n) or (n is Node3D and not (n as Node3D).visible):
			continue
		for c: Node in n.get_children():
			stack.append(c)
		var mi: MeshInstance3D = n as MeshInstance3D
		if mi == null or mi.mesh == null:
			continue
		# a skinned mesh (InfantryRig: skeleton = "..") follows its skeleton, not its own transform:
		# v' = skeleton * sum(w * bone global pose * bind) * v
		var skel: Skeleton3D = mi.get_parent() as Skeleton3D if mi.skin != null else null
		var xf: Transform3D = _to(skel if skel != null else mi, frame)
		var bone_mats: Array = []
		if skel != null:
			for k in mi.skin.get_bind_count():
				var bone: int = mi.skin.get_bind_bone(k)
				bone = k if bone < 0 else bone
				bone_mats.append(skel.get_bone_global_pose(bone) * mi.skin.get_bind_pose(k))
		for s in mi.mesh.get_surface_count():
			var mat: Material = mi.mesh.surface_get_material(s)
			var mname: String = mat.resource_name if mat != null else ""
			var drop: bool = false
			for p: String in skip_mats:
				if mname.begins_with(p):
					drop = true
			if drop or mi.mesh.surface_get_primitive_type(s) != Mesh.PRIMITIVE_TRIANGLES:
				continue
			var arr: Array = mi.mesh.surface_get_arrays(s)
			var pos: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
			var nv: int = pos.size()
			if nv == 0:
				continue
			var placed: PackedVector3Array = PackedVector3Array()
			placed.resize(nv)
			if skel != null and arr[Mesh.ARRAY_BONES] != null and (arr[Mesh.ARRAY_BONES] as PackedInt32Array).size() >= nv:
				var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
				var wts: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
				var per: int = bones.size() / nv
				for i in nv:
					var p: Vector3 = Vector3.ZERO
					var wsum: float = 0.0
					for k in per:
						var w: float = wts[i * per + k]
						if w <= 0.0:
							continue
						var b: int = bones[i * per + k]
						if b < bone_mats.size():
							p += ((bone_mats[b] as Transform3D) * pos[i]) * w
							wsum += w
					placed[i] = xf * (p / wsum if wsum > 0.0 else pos[i])
			else:
				for i in nv:
					placed[i] = xf * pos[i]
			var idx: PackedInt32Array = arr[Mesh.ARRAY_INDEX] if arr[Mesh.ARRAY_INDEX] != null else PackedInt32Array()
			if idx.is_empty():
				idx.resize(nv - nv % 3)
				for i in idx.size():
					idx[i] = i
			var remap: PackedInt32Array = PackedInt32Array()
			remap.resize(nv)
			for i in nv:
				var v: Vector3 = placed[i]
				var key: Vector3i = Vector3i(roundi(v.x / WELD), roundi(v.y / WELD), roundi(v.z / WELD))
				var at: Variant = weld.get(key)
				if at == null:
					at = verts.size()
					weld[key] = at
					verts.append(v)
				remap[i] = int(at)
			# Godot's front faces are clockwise: written the other way round (counter-clockwise = outward)
			for t in range(0, idx.size() - 2, 3):
				var a: int = remap[idx[t]]
				var b2: int = remap[idx[t + 2]]
				var c2: int = remap[idx[t + 1]]
				if a == b2 or b2 == c2 or a == c2:
					continue                           # collapsed by the weld
				tris.append(a)
				tris.append(b2)
				tris.append(c2)
	return {"v": verts, "t": tris}


## Several nodes' meshes (each with what is below it) as one welded mesh in `frame`'s space.
static func _collect_all(tops: Array, frame: Node, skip: Array) -> Dictionary:
	var verts: PackedVector3Array = PackedVector3Array()
	var tris: PackedInt32Array = PackedInt32Array()
	for top: Node in tops:
		var m: Dictionary = _collect(top, frame, skip)
		var off: int = verts.size()
		verts.append_array(m["v"])
		for t: int in (m["t"] as PackedInt32Array):
			tris.append(t + off)
	return {"v": verts, "t": tris}


## `n`'s transform in `frame`'s space (walks the parents: works outside the scene tree).
static func _to(n: Node, frame: Node) -> Transform3D:
	var t: Transform3D = Transform3D.IDENTITY
	var cur: Node = n
	while cur != null and cur != frame:
		if cur is Node3D:
			t = (cur as Node3D).transform * t
		cur = cur.get_parent()
	return t


static func _box(v: PackedVector3Array) -> AABB:
	var b: AABB = AABB(v[0], Vector3.ZERO)
	for p: Vector3 in v:
		b = b.expand(p)
	return b


## A man (Y up) standing on y = 0, centred on x / z.
static func _stand(m: Dictionary) -> Dictionary:
	var v: PackedVector3Array = m["v"]
	var b: AABB = _box(v)
	var off: Vector3 = Vector3(-b.get_center().x, -b.position.y, -b.get_center().z)
	for i in v.size():
		v[i] += off
	return {"v": v, "t": m["t"]}


# ------------------------------------------------------------------------------------------------ files
static func obj_text(m: Dictionary, name: String) -> String:
	var v: PackedVector3Array = m["v"]
	var t: PackedInt32Array = m["t"]
	var lines: PackedStringArray = PackedStringArray()
	lines.append("# %s - made by TY helper (1:100, millimetres, Y up)" % name)
	lines.append("o " + name.replace(" ", "_"))
	for p: Vector3 in v:
		lines.append("v %.4f %.4f %.4f" % [p.x, p.y, p.z])
	for i in range(0, t.size(), 3):
		lines.append("f %d %d %d" % [t[i] + 1, t[i + 1] + 1, t[i + 2] + 1])
	return "\n".join(lines) + "\n"


## Godot axes (Y up, front +X) -> 3MF (Z up): (x, -z, y), a rotation, so the winding stays outward.
static func _to_zup(v: PackedVector3Array) -> PackedVector3Array:
	var out: PackedVector3Array = PackedVector3Array()
	out.resize(v.size())
	for i in v.size():
		out[i] = Vector3(v[i].x, -v[i].z, v[i].y)
	return out


static func _xml(s: String) -> String:
	return s.xml_escape(true)


## One 3MF (core spec: opens in Bambu Studio, PrusaSlicer, OrcaSlicer, Cura) with every object on the floor,
## in rows along X (a new row past PLATE_WIDTH), the whole layout centred on the plate. Objects with "zup" true
## (STL parts) are already in 3MF axes; the others are Godot meshes (Y up).
static func _write_3mf(path: String, objects: Array, title: String) -> String:
	var meshes: Array = []
	for o: Dictionary in objects:
		var v: PackedVector3Array = (o["mesh"]["v"] as PackedVector3Array).duplicate() if bool(o.get("zup", false)) \
				else _to_zup(o["mesh"]["v"])
		var b: AABB = _box(v)
		var off: Vector3 = -b.position                  # corner at 0, on z = 0
		for i in v.size():
			v[i] += off
		meshes.append([v, b.size])
	# shelf layout: places (x, y) of every object's corner, rows of at most PLATE_WIDTH
	var places: Array = []
	var x: float = 0.0
	var y: float = 0.0
	var row_depth: float = 0.0
	var width: float = 0.0
	for m: Array in meshes:
		var s: Vector3 = m[1]
		if x > 0.0 and x + s.x > PLATE_WIDTH:
			x = 0.0
			y += row_depth + GAP
			row_depth = 0.0
		places.append(Vector2(x, y))
		x += s.x + GAP
		width = maxf(width, x - GAP)
		row_depth = maxf(row_depth, s.y)
	var depth: float = y + row_depth
	var corner: Vector2 = PLATE_CENTRE - Vector2(width, depth) / 2.0
	var model: PackedStringArray = PackedStringArray()
	model.append('<?xml version="1.0" encoding="UTF-8"?>\n')
	model.append('<model unit="millimeter" xml:lang="en-US" xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02">\n')
	model.append(' <metadata name="Application">TY helper</metadata>\n <metadata name="Title">%s</metadata>\n' % _xml(title))
	model.append(' <resources>\n')
	var build: PackedStringArray = PackedStringArray()
	for i in objects.size():
		var v: PackedVector3Array = meshes[i][0]
		var at: Vector2 = corner + (places[i] as Vector2)
		var t: PackedInt32Array = objects[i]["mesh"]["t"]
		model.append(' <object id="%d" name="%s" type="model">\n  <mesh>\n   <vertices>\n' % [i + 1, _xml(str(objects[i]["name"]))])
		var vs: PackedStringArray = PackedStringArray()
		vs.resize(v.size())
		for k in v.size():
			vs[k] = '    <vertex x="%.4f" y="%.4f" z="%.4f"/>' % [v[k].x, v[k].y, v[k].z]
		model.append("\n".join(vs) + "\n")
		model.append('   </vertices>\n   <triangles>\n')
		var ts: PackedStringArray = PackedStringArray()
		ts.resize(t.size() / 3)
		for k in ts.size():
			ts[k] = '    <triangle v1="%d" v2="%d" v3="%d"/>' % [t[3 * k], t[3 * k + 1], t[3 * k + 2]]
		model.append("\n".join(ts) + "\n")
		model.append('   </triangles>\n  </mesh>\n </object>\n')
		build.append('  <item objectid="%d" transform="1 0 0 0 1 0 0 0 1 %.3f %.3f 0" printable="1"/>\n' % [i + 1, at.x, at.y])
	model.append(' </resources>\n <build>\n')
	model.append_array(build)
	model.append(' </build>\n</model>\n')
	var types: String = '<?xml version="1.0" encoding="UTF-8"?>\n<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">\n' \
			+ ' <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>\n' \
			+ ' <Default Extension="model" ContentType="application/vnd.ms-package.3dmanufacturing-3dmodel+xml"/>\n</Types>\n'
	var rels: String = '<?xml version="1.0" encoding="UTF-8"?>\n<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">\n' \
			+ ' <Relationship Target="/3D/3dmodel.model" Id="rel-1" Type="http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel"/>\n</Relationships>\n'
	var zip: ZIPPacker = ZIPPacker.new()
	var err: Error = zip.open(path)
	if err != OK:
		return Lang.t("Could not write %s (error %d)") % [path, err]
	var entries: Dictionary = {"[Content_Types].xml": types.to_utf8_buffer(), "_rels/.rels": rels.to_utf8_buffer(),
			"3D/3dmodel.model": "".join(model).to_utf8_buffer()}
	for inner: String in entries:
		zip.start_file(inner)
		zip.write_file(entries[inner])
		zip.close_file()
	zip.close()
	return ""
