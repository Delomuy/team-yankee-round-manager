class_name TokenMesh
## Turns a TokenDesigns drawing into a 3D print of up to 4 colours: one closed mesh per filament, "background"
## (filament 1, the whole token except where the colours are), "marks" (filament 2, texts and pictures) and, for a
## Leader with an emblem, filaments 3 / 4 - all coloured parts set into the top `depth` mm so the face is flat. Writes them as binary STL files and as one 3MF that Bambu Studio opens as multi-part objects
## with the filaments already assigned (Metadata/model_settings.config). Used by TokenPrintDialog and the smoke test.
## With `face_down` the coloured face is printed on the plate (smooth face), so the drawing is mirrored.

const THICKNESS := 0.6           # mm, whole token
const COLOUR_DEPTH := 0.4        # mm of the face that holds the second colour
const PLATE := Vector2(256.0, 256.0)
const GAP := 3.0                 # mm between tokens on the plate
const OUT_NAME := "TY tokens"   # default file name, the user picks their own in TokenPrintDialog
const OUT_3MF := OUT_NAME + ".3mf"
const OUT_STL_DIR := OUT_NAME + " STL"
const OUT_README := OUT_NAME + " - how to print.txt"


## File names of an export called `base` (no extension): {"3mf", "stl_dir", "readme"}.
static func out_names(base: String) -> Dictionary:
	if base.strip_edges() == "":
		base = OUT_NAME
	return {"3mf": base + ".3mf", "stl_dir": base + " STL", "readme": base + " - how to print.txt"}


class MeshAcc:
	var verts: PackedVector3Array = PackedVector3Array()
	var tris: PackedInt32Array = PackedInt32Array()
	var _index: Dictionary = {}

	func vid(p: Vector3) -> int:
		if _index.has(p):
			return _index[p]
		_index[p] = verts.size()
		verts.append(p)
		return verts.size() - 1

	func tri(a: Vector3, b: Vector3, c: Vector3) -> void:
		tris.append(vid(a))
		tris.append(vid(b))
		tris.append(vid(c))

	## Flat triangles (corner triples) at height z, facing up or down.
	func fill(corners: PackedVector2Array, z: float, up: bool) -> void:
		for k in range(0, corners.size() - 2, 3):
			var a: Vector2 = corners[k]
			var b: Vector2 = corners[k + 1]
			var c: Vector2 = corners[k + 2]
			if ((b - a).cross(c - a) > 0.0) != up:
				var t: Vector2 = b
				b = c
				c = t
			tri(Vector3(a.x, a.y, z), Vector3(b.x, b.y, z), Vector3(c.x, c.y, z))

	## Upright wall along a closed outline from z0 to z1, facing away from the material.
	func wall(c: PackedVector2Array, z0: float, z1: float, material_inside: bool) -> void:
		var pts: PackedVector2Array = c
		if (TokenMesh.plane_area(c) > 0.0) != material_inside:
			pts = PackedVector2Array(c)
			pts.reverse()
		var n: int = pts.size()
		for i in n:
			var a: Vector2 = pts[i]
			var b: Vector2 = pts[(i + 1) % n]
			tri(Vector3(a.x, a.y, z0), Vector3(b.x, b.y, z0), Vector3(b.x, b.y, z1))
			tri(Vector3(a.x, a.y, z0), Vector3(b.x, b.y, z1), Vector3(a.x, a.y, z1))

	func result() -> Dictionary:
		_drop_degenerate()
		_repair()
		_drop_degenerate()
		_drop_slivers()
		# traced emblem outlines (pixel staircases) leave more flat triangles: drop them all, close the T-junctions
		# that leaves, and repeat while edges stay unmatched
		for _round in 4:
			if int(TokenMesh.check({"verts": verts, "tris": tris})["open_edges"]) == 0:
				break
			_drop_flat()
			_repair()
		return {"verts": verts, "tris": tris}

	## Removes every zero-area triangle.
	func _drop_flat() -> void:
		var out: PackedInt32Array = PackedInt32Array()
		for k in range(0, tris.size(), 3):
			var a: Vector3 = verts[tris[k]]
			if tris[k] == tris[k + 1] or tris[k + 1] == tris[k + 2] or tris[k] == tris[k + 2] \
					or (verts[tris[k + 1]] - a).cross(verts[tris[k + 2]] - a).length_squared() < 1e-14:
				continue
			out.append(tris[k])
			out.append(tris[k + 1])
			out.append(tris[k + 2])
		tris = out

	## Removes a flat (zero-area) triangle whose long side has no opposite edge: its two short sides then pair up
	## with the triangles beside them.
	func _drop_slivers() -> void:
		var edges: Dictionary = {}
		for k in range(0, tris.size(), 3):
			for e in 3:
				edges[Vector2i(tris[k + e], tris[k + (e + 1) % 3])] = true
		var out: PackedInt32Array = PackedInt32Array()
		for k in range(0, tris.size(), 3):
			var a: Vector3 = verts[tris[k]]
			var drop: bool = false
			if (verts[tris[k + 1]] - a).cross(verts[tris[k + 2]] - a).length_squared() < 1e-14:
				var best: int = 0
				var best_len: float = -1.0
				for e in 3:
					var l: float = verts[tris[k + e]].distance_squared_to(verts[tris[k + (e + 1) % 3]])
					if l > best_len:
						best_len = l
						best = e
				drop = not edges.has(Vector2i(tris[k + (best + 1) % 3], tris[k + best]))
			if not drop:
				out.append(tris[k])
				out.append(tris[k + 1])
				out.append(tris[k + 2])
		tris = out

	## Removes triangles that use one corner twice, and pairs of flat triangles that cover each other back to back
	## (they add nothing but make edges used four times).
	func _drop_degenerate() -> void:
		var out: PackedInt32Array = PackedInt32Array()
		var seen: Dictionary = {}
		var keep: Array[bool] = []
		for k in range(0, tris.size(), 3):
			var a: int = tris[k]
			var b: int = tris[k + 1]
			var c: int = tris[k + 2]
			var ok: bool = a != b and b != c and a != c
			keep.append(ok)
			if ok and (verts[b] - verts[a]).cross(verts[c] - verts[a]).length_squared() < 1e-14:
				var sorted: Array = [a, b, c]
				sorted.sort()
				var skey: Vector3i = Vector3i(sorted[0], sorted[1], sorted[2])
				if seen.has(skey):
					keep[seen[skey]] = false
					keep[keep.size() - 1] = false
					seen.erase(skey)
				else:
					seen[skey] = keep.size() - 1
		for i in keep.size():
			if keep[i]:
				out.append(tris[i * 3])
				out.append(tris[i * 3 + 1])
				out.append(tris[i * 3 + 2])
		tris = out

	## Closes T-junctions: an edge whose opposite edge is missing but that has other vertices lying on it (the
	## triangulation can leave those where outlines are exactly in line) gets its triangle split at those vertices.
	func _repair() -> void:
		for _round in 200:
			var owner: Dictionary = {}
			for k in range(0, tris.size(), 3):
				for e in 3:
					owner[Vector2i(tris[k + e], tris[k + (e + 1) % 3])] = k
			var fixed: int = 0
			for key: Vector2i in owner.keys():
				if owner.has(Vector2i(key.y, key.x)):
					continue
				var a: Vector3 = verts[key.x]
				var b: Vector3 = verts[key.y]
				var ab: Vector3 = b - a
				var len2: float = ab.length_squared()
				if len2 < 1e-12:
					continue
				var k0: int = owner[key]
				var r: int = 0
				while tris[k0 + r] != key.x:
					r += 1
				var c: int = tris[k0 + (r + 2) % 3]
				var on: Array = []
				for v in verts.size():
					if v == key.x or v == key.y or v == c:
						continue
					var t: float = (verts[v] - a).dot(ab) / len2
					if t <= 1e-6 or t >= 1.0 - 1e-6:
						continue
					if (a + ab * t).distance_squared_to(verts[v]) < 1e-10:
						on.append([t, v])
				if on.is_empty():
					continue
				on.sort_custom(func(p: Array, q: Array) -> bool: return float(p[0]) < float(q[0]))
				var chain: Array[int] = [key.x]
				for p: Array in on:
					chain.append(int(p[1]))
				chain.append(key.y)
				tris[k0] = chain[0]
				tris[k0 + 1] = chain[1]
				tris[k0 + 2] = c
				for i in range(1, chain.size() - 1):
					tris.append(chain[i])
					tris.append(chain[i + 1])
					tris.append(c)
				fixed += 1
				break                 # the edge map is stale now: start again
			if fixed == 0:
				return


## Area with y pointing up (positive = counter-clockwise seen from above).
static func plane_area(c: PackedVector2Array) -> float:
	return TokenDesigns.area(c)        # the shoelace sum is positive for counter-clockwise when y points up


## Sorts the outlines of a drawing by what is inside what. Even depth (the token, the inside of an O) = background,
## odd depth = marks. -> {"base": [{outer, holes}], "marks": [{outer, holes}], "walls": [{contour, depth}],
## "dropped": outlines outside the token}.
static func regions(outline: PackedVector2Array, marks: Array) -> Dictionary:
	var contours: Array = [outline]
	contours.append_array(marks)
	var n: int = contours.size()
	var areas: Array[float] = []
	for c: PackedVector2Array in contours:
		areas.append(absf(TokenDesigns.area(c)))
	var parent: Array[int] = []
	parent.resize(n)
	parent.fill(-1)
	for i in range(1, n):
		# middle of the first side, not a corner: traced emblem outlines may share a corner with another outline
		var ci: PackedVector2Array = contours[i]
		var probe: Vector2 = (ci[0] + ci[1]) * 0.5
		var best: int = -1
		for j in n:
			if j == i or areas[j] <= areas[i] or (best >= 0 and areas[j] >= areas[best]):
				continue
			if Geometry2D.is_point_in_polygon(probe, contours[j]):
				best = j
		parent[i] = best
	var depth: Array[int] = []
	depth.resize(n)
	depth.fill(-1)
	depth[0] = 0
	for i in range(1, n):
		var d: int = 0
		var p: int = i
		while p > 0:
			p = parent[p]
			d += 1
			if p < 0 or d > n:
				d = -1
				break
		depth[i] = d
	var children: Array = []
	for i in n:
		children.append([])
	for i in range(1, n):
		if depth[i] > 0:
			(children[parent[i]] as Array).append(contours[i])
	var out: Dictionary = {"base": [], "marks": [], "walls": [], "dropped": 0}
	for i in n:
		if depth[i] < 0:
			out["dropped"] = int(out["dropped"]) + 1
			continue
		var region: Dictionary = {"outer": contours[i], "holes": children[i]}
		(out["base"] if depth[i] % 2 == 0 else out["marks"]).append(region)
		if depth[i] > 0:
			(out["walls"] as Array).append({"contour": contours[i], "depth": depth[i]})
	return out


## Triangles (corner triples) covering a region with holes.
static func fill_region(region: Dictionary) -> PackedVector2Array:
	var outer: PackedVector2Array = region["outer"]
	var holes: Array = region.get("holes", [])
	var pts: PackedVector2Array = PackedVector2Array(outer)
	for h: PackedVector2Array in holes:
		pts.append_array(h)
	var out: PackedVector2Array = PackedVector2Array()
	for k: int in Earcut.triangulate(outer, holes):
		out.append(pts[k])
	return out


## The outline sets of each filament of a design: {1: [] (background: everything else), 2: [marks, emblem's
## filament-2 outlines], 3: [...], 4: [...]} - each set is a list of outline lists that are sorted by nesting apart
## (text and emblem outlines touch nothing of each other). Also "holes": what the background leaves open.
static func filament_sets(design: Dictionary) -> Dictionary:
	var emblem: Dictionary = design.get("emblem", {})
	var layers: Dictionary = emblem.get("layers", {})
	var holes: Array = (design["marks"] as Array).duplicate()
	holes.append_array(emblem.get("union", []))
	var out: Dictionary = {"holes": holes, 2: [design["marks"]]}
	for f: int in layers:
		if not out.has(f):
			out[f] = []
		(out[f] as Array).append(layers[f])
	return out


## The flat drawing as triangles, for previews (y down): {"base": corner triples, "marks": corner triples (filament
## 2), "layers": {filament 2..4: corner triples}, "dropped": outlines outside the token}.
static func flat(design: Dictionary) -> Dictionary:
	var sets: Dictionary = filament_sets(design)
	var reg: Dictionary = regions(design["outline"], sets["holes"])
	var base: PackedVector2Array = PackedVector2Array()
	for r: Dictionary in reg["base"]:
		base.append_array(fill_region(r))
	var layers: Dictionary = {}
	for f in range(2, TokenEmblem.MAX_FILAMENTS + 1):
		if not sets.has(f):
			continue
		var tris: PackedVector2Array = PackedVector2Array()
		for contours: Array in sets[f]:
			for r: Dictionary in regions(design["outline"], contours)["marks"]:
				tris.append_array(fill_region(r))
		layers[f] = tris
	return {"base": base, "marks": layers.get(2, PackedVector2Array()), "layers": layers, "dropped": reg["dropped"]}


## The meshes of a token, in mm, centred on x = y = 0, from z = 0 to `thickness`: {"background": {verts, tris},
## "marks": {verts, tris}, "parts": [{"filament": 1..4, "mesh"}]} (one part per filament used; "marks" = filament 2).
static func build(design: Dictionary, thickness: float = THICKNESS, depth: float = COLOUR_DEPTH,
		face_down: bool = false) -> Dictionary:
	depth = clampf(depth, 0.05, thickness - 0.05)
	var sets: Dictionary = filament_sets(design)
	var parts: Array = []
	for f in range(1, TokenEmblem.MAX_FILAMENTS + 1):
		if f > 1 and not sets.has(f):
			continue
		# the triangulation can still fold over itself where traced outlines run exactly in line; turning the
		# outlines by a millionth of a radian changes its choices, so an open part is built again that way
		var m: Dictionary = {}
		for attempt in 4:
			m = _part(design, sets, f, thickness, thickness - depth, face_down, attempt * 1e-6)
			if int(check(m)["open_edges"]) == 0:
				break
		if not (m["tris"] as PackedInt32Array).is_empty():
			parts.append({"filament": f, "mesh": m})
	if face_down:
		for p: Dictionary in parts:
			p["mesh"] = _flip(p["mesh"], thickness)
	var res: Dictionary = {"parts": parts, "background": parts[0]["mesh"],
			"marks": {"verts": PackedVector3Array(), "tris": PackedInt32Array()}}
	for p: Dictionary in parts:
		if int(p["filament"]) == 2:
			res["marks"] = p["mesh"]
	return res


## One part of a token (face up; build() turns it over): filament 1 = the whole token with the coloured parts sunk
## into its face (from zs up), filament 2..4 = that filament's areas from zs to the top. `turn` = radians the
## outlines are turned by (0 normally).
static func _part(design: Dictionary, sets: Dictionary, f: int, thickness: float, zs: float, face_down: bool,
		turn: float) -> Dictionary:
	var sx: float = -1.0 if face_down else 1.0
	var cs: float = cos(turn)
	var sn: float = sin(turn)
	var to_plane: Callable = func(c: PackedVector2Array) -> PackedVector2Array:
		var out: PackedVector2Array = PackedVector2Array()
		for p: Vector2 in c:
			out.append(Vector2((p.x * cs - p.y * sn) * sx, -(p.x * sn + p.y * cs)))
		return out
	var outline: PackedVector2Array = to_plane.call(design["outline"])
	var acc: MeshAcc = MeshAcc.new()
	if f == 1:
		var reg: Dictionary = regions(outline, (sets["holes"] as Array).map(to_plane))
		acc.fill(fill_region({"outer": outline}), 0.0, false)
		acc.wall(outline, 0.0, thickness, true)
		for r: Dictionary in reg["base"]:
			acc.fill(fill_region(r), thickness, true)
		for r: Dictionary in reg["marks"]:
			acc.fill(fill_region(r), zs, true)
		for w: Dictionary in reg["walls"]:
			acc.wall(w["contour"], zs, thickness, int(w["depth"]) % 2 == 0)
		return acc.result()
	for contours: Array in sets[f]:
		var r2: Dictionary = regions(outline, contours.map(to_plane))
		for r: Dictionary in r2["marks"]:
			var tris: PackedVector2Array = fill_region(r)
			acc.fill(tris, thickness, true)
			acc.fill(tris, zs, false)
		for w: Dictionary in r2["walls"]:
			acc.wall(w["contour"], zs, thickness, int(w["depth"]) % 2 == 1)
	return acc.result()


## Turns a mesh upside down in place (z -> thickness - z), keeping its faces pointing outwards.
static func _flip(m: Dictionary, thickness: float) -> Dictionary:
	var verts: PackedVector3Array = m["verts"]
	var tris: PackedInt32Array = m["tris"]
	for i in verts.size():
		verts[i] = Vector3(verts[i].x, verts[i].y, thickness - verts[i].z)
	for k in range(0, tris.size(), 3):
		var t: int = tris[k + 1]
		tris[k + 1] = tris[k + 2]
		tris[k + 2] = t
	return {"verts": verts, "tris": tris}


## Is the mesh closed? -> {"open_edges": edges not matched by one opposite edge, "volume": mm3 (> 0 = faces out)}.
static func check(m: Dictionary) -> Dictionary:
	var verts: PackedVector3Array = m["verts"]
	var tris: PackedInt32Array = m["tris"]
	var edges: Dictionary = {}
	var vol: float = 0.0
	for k in range(0, tris.size(), 3):
		for e in 3:
			var key: Vector2i = Vector2i(tris[k + e], tris[k + (e + 1) % 3])
			edges[key] = int(edges.get(key, 0)) + 1
		vol += verts[tris[k]].dot(verts[tris[k + 1]].cross(verts[tris[k + 2]])) / 6.0
	var open: int = 0
	for key: Vector2i in edges:
		if int(edges[key]) != 1 or int(edges.get(Vector2i(key.y, key.x), 0)) != 1:
			open += 1
	return {"open_edges": open, "volume": vol}


# ------------------------------------------------------------------ files

static func stl_bytes(m: Dictionary, title: String) -> PackedByteArray:
	var verts: PackedVector3Array = m["verts"]
	var tris: PackedInt32Array = m["tris"]
	var buf: StreamPeerBuffer = StreamPeerBuffer.new()
	var header: PackedByteArray = ("TY helper token: " + title).to_ascii_buffer()
	header.resize(80)
	buf.put_data(header)
	buf.put_u32(tris.size() / 3)
	for k in range(0, tris.size(), 3):
		var a: Vector3 = verts[tris[k]]
		var b: Vector3 = verts[tris[k + 1]]
		var c: Vector3 = verts[tris[k + 2]]
		var nrm: Vector3 = (b - a).cross(c - a).normalized()
		for v: Vector3 in [nrm, a, b, c]:
			buf.put_float(v.x)
			buf.put_float(v.y)
			buf.put_float(v.z)
		buf.put_u16(0)
	return buf.data_array


static func _xml(s: String) -> String:
	return s.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace("\"", "&quot;")


static func _mesh_xml(id: int, title: String, m: Dictionary, parts: PackedStringArray) -> void:
	var verts: PackedVector3Array = m["verts"]
	var tris: PackedInt32Array = m["tris"]
	parts.append(' <object id="%d" name="%s" type="model">\n  <mesh>\n   <vertices>\n' % [id, _xml(title)])
	for v: Vector3 in verts:
		parts.append('    <vertex x="%.4f" y="%.4f" z="%.4f"/>\n' % [v.x, v.y, v.z])
	parts.append('   </vertices>\n   <triangles>\n')
	for k in range(0, tris.size(), 3):
		parts.append('    <triangle v1="%d" v2="%d" v3="%d"/>\n' % [tris[k], tris[k + 1], tris[k + 2]])
	parts.append('   </triangles>\n  </mesh>\n </object>\n')


## Where each copy goes on the plate: [{"index": item, "pos": Vector2 (centre)}], tokens in rows, the whole group
## centred on the plate.
static func layout(sizes: Array, copies: Array, plate: Vector2 = PLATE) -> Array:
	var placed: Array = []
	var x: float = 0.0
	var y: float = 0.0
	var row_h: float = 0.0
	var max_w: float = plate.x - 2.0 * GAP
	var right: float = 0.0
	for i in sizes.size():
		var s: Vector2 = sizes[i]
		for _c in int(copies[i]):
			if x > 0.0 and x + s.x > max_w:
				x = 0.0
				y += row_h + GAP
				row_h = 0.0
			placed.append({"index": i, "pos": Vector2(x + s.x * 0.5, y + s.y * 0.5)})
			x += s.x + GAP
			right = maxf(right, x - GAP)
			row_h = maxf(row_h, s.y)
	var total: Vector2 = Vector2(right, y + row_h)
	var shift: Vector2 = (plate - total) * 0.5
	for p: Dictionary in placed:
		var pos: Vector2 = p["pos"]
		p["pos"] = Vector2(shift.x + pos.x, plate.y - (shift.y + pos.y))   # first row at the back of the plate
	return placed


static func _size_of(m: Dictionary) -> Vector2:
	var lo: Vector2 = Vector2(INF, INF)
	var hi: Vector2 = Vector2(-INF, -INF)
	for v: Vector3 in (m["verts"] as PackedVector3Array):
		lo = Vector2(minf(lo.x, v.x), minf(lo.y, v.y))
		hi = Vector2(maxf(hi.x, v.x), maxf(hi.y, v.y))
	return Vector2(maxf(absf(lo.x), absf(hi.x)), maxf(absf(lo.y), absf(hi.y))) * 2.0   # room around x = y = 0


## Name of a part in files and in Bambu Studio.
static func part_name(filament: int) -> String:
	match filament:
		1:
			return "background"
		2:
			return "marks"
	return "filament %d" % filament


## The files of a 3MF project (path inside the zip -> bytes). items = [{"name", "parts": [{"filament", "mesh"}],
## "copies"}] (or the older {"background", "marks"}). Every copy is one object with a part per filament, each part
## set to its filament. Copies are written as separate objects, not instances of one: Bambu Studio makes every build
## item its own object and gave the part settings (names, filaments) only to the first one (checked with its command
## line, 2026-11-19).
static func three_mf(items: Array, plate: Vector2 = PLATE) -> Dictionary:
	var model: PackedStringArray = PackedStringArray()
	model.append('<?xml version="1.0" encoding="UTF-8"?>\n')
	model.append('<model unit="millimeter" xml:lang="en-US" xmlns="http://schemas.microsoft.com/3dmanufacturing/core/2015/02">\n')
	model.append(' <metadata name="Application">TY helper</metadata>\n <metadata name="Title">Team Yankee tokens</metadata>\n')
	model.append(' <resources>\n')
	var config: PackedStringArray = PackedStringArray()
	config.append('<?xml version="1.0" encoding="UTF-8"?>\n<config>\n')
	var sizes: Array = []
	var copies: Array = []
	var item_parts: Array = []
	for it: Dictionary in items:
		var parts: Array = it.get("parts", [{"filament": 1, "mesh": it.get("background", {})},
				{"filament": 2, "mesh": it.get("marks", {})}])
		item_parts.append(parts)
		sizes.append(_size_of(parts[0]["mesh"]))
		copies.append(int(it.get("copies", 1)))
	var placed: Array = layout(sizes, copies, plate)
	var next_id: int = 1
	var build: PackedStringArray = PackedStringArray()
	var copy_no: Dictionary = {}
	for p: Dictionary in placed:
		var idx: int = int(p["index"])
		var it: Dictionary = items[idx]
		copy_no[idx] = int(copy_no.get(idx, 0)) + 1
		var name: String = str(it["name"]) if copies[idx] == 1 else "%s %d" % [it["name"], copy_no[idx]]
		var part_ids: Array = []
		for part: Dictionary in item_parts[idx]:
			_mesh_xml(next_id, name + " " + part_name(int(part["filament"])), part["mesh"], model)
			part_ids.append(next_id)
			next_id += 1
		var obj_id: int = next_id
		next_id += 1
		model.append(' <object id="%d" name="%s" type="model">\n  <components>\n' % [obj_id, _xml(name)])
		for pid: int in part_ids:
			model.append('   <component objectid="%d"/>\n' % pid)
		model.append('  </components>\n </object>\n')
		config.append('  <object id="%d">\n   <metadata key="name" value="%s"/>\n   <metadata key="extruder" value="1"/>\n' % [obj_id, _xml(name)])
		for k in part_ids.size():
			var fil: int = int((item_parts[idx][k] as Dictionary)["filament"])
			config.append('   <part id="%d" subtype="normal_part">\n    <metadata key="name" value="%s"/>\n    <metadata key="extruder" value="%d"/>\n   </part>\n'
					% [part_ids[k], _xml(name + " " + part_name(fil)), fil])
		config.append('  </object>\n')
		var pos: Vector2 = p["pos"]
		build.append('  <item objectid="%d" transform="1 0 0 0 1 0 0 0 1 %.3f %.3f 0" printable="1"/>\n' % [obj_id, pos.x, pos.y])
	model.append(' </resources>\n <build>\n')
	model.append_array(build)
	model.append(' </build>\n</model>\n')
	config.append('</config>\n')
	var types: String = '<?xml version="1.0" encoding="UTF-8"?>\n<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">\n' \
			+ ' <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>\n' \
			+ ' <Default Extension="model" ContentType="application/vnd.ms-package.3dmanufacturing-3dmodel+xml"/>\n' \
			+ ' <Default Extension="config" ContentType="text/xml"/>\n</Types>\n'
	var rels: String = '<?xml version="1.0" encoding="UTF-8"?>\n<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">\n' \
			+ ' <Relationship Target="/3D/3dmodel.model" Id="rel-1" Type="http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel"/>\n</Relationships>\n'
	return {
		"[Content_Types].xml": types.to_utf8_buffer(),
		"_rels/.rels": rels.to_utf8_buffer(),
		"3D/3dmodel.model": "".join(model).to_utf8_buffer(),
		"Metadata/model_settings.config": "".join(config).to_utf8_buffer(),
	}


## The how-to text saved next to the files.
## ilament_colours = {filament: Color} of the filaments the files use (listed when given).
static func readme(thickness: float, depth: float, face_down: bool, filament_colours: Dictionary = {}, base: String = OUT_NAME) -> String:
	var names: Dictionary = out_names(base)
	var extra_lines: PackedStringArray = PackedStringArray()
	var keys: Array = filament_colours.keys()
	keys.sort()
	for f: int in keys:
		extra_lines.append(Lang.t("Filament %d: colour #%s.") % [f, (filament_colours[f] as Color).to_html(false)])
	var lines: PackedStringArray = PackedStringArray([
		Lang.t("Team Yankee tokens for a two-colour 3D print (made by TY helper)."),
		"",
		Lang.t("Thickness %.2f mm, second colour in the top %.2f mm.") % [thickness, depth],
		Lang.t("Coloured face printed on the plate (the drawing is mirrored; the plate side is the front).") if face_down
				else Lang.t("Coloured face on top."),
		"",
		Lang.t("Bambu Studio: open \"%s\". Every token is one object of two parts: background = filament 1, text and pictures = filament 2. Set the two filaments' colours and slice.") % names["3mf"],
		Lang.t("If the project shows only one filament, add a second one (+ in the Filament list): the text and pictures are already set to filament 2."),
		Lang.t("Recommended: 0.4 mm nozzle, 0.2 mm layers (0.6 mm = 3 layers), line width 0.42 mm, first layer 0.2 mm."),
		"",
		Lang.t("Other slicers: the folder \"%s\" has two STL files per token. Load both at once and answer Yes to \"load as a single object with multiple parts\", then give the marks the second filament.") % names["stl_dir"],
	])
	if keys.has(3) or keys.has(4):
		lines.append("")
		lines.append(Lang.t("The Leader token's emblem uses more filaments (its STL files are named \"filament 3\" / \"filament 4\"):"))
	if not extra_lines.is_empty():
		lines.append("")
		lines.append(Lang.t("Colours chosen in the program:"))
		lines.append_array(extra_lines)
	return "\n".join(lines) + "\n"


## Builds the chosen tokens and writes the 3MF, the STL files and the how-to text into `dir`.
## picks = [{"id", "copies"}]; options: scale, thickness, depth, face_down, "extra" = {token id: extra of
## TokenDesigns.design} (the Leader's emblem), "name" = file name chosen by the user (no extension, default
## OUT_NAME; see out_names). -> {"files": [paths], "error": ""}.
static func export_files(dir: String, picks: Array, options: Dictionary) -> Dictionary:
	var base: String = str(options.get("name", OUT_NAME))
	var names: Dictionary = out_names(base)
	var scale: float = float(options.get("scale", 1.0))
	var thickness: float = float(options.get("thickness", THICKNESS))
	var depth: float = float(options.get("depth", COLOUR_DEPTH))
	var face_down: bool = bool(options.get("face_down", false))
	var extras: Dictionary = options.get("extra", {})
	var items: Array = []
	var files: Dictionary = {}
	var extra_filaments: Dictionary = {}
	for p: Dictionary in picks:
		if int(p.get("copies", 0)) <= 0:
			continue
		var id: String = p["id"]
		var name: String = str(TokenDesigns.info(id).get("name", id))
		var d: Dictionary = TokenDesigns.design(id, scale, extras.get(id, {}))
		var meshes: Dictionary = build(d, thickness, depth, face_down)
		items.append({"name": name, "parts": meshes["parts"], "copies": p["copies"]})
		var fc: Dictionary = d.get("filament_colours", {})
		var stl_dir: String = dir.path_join(names["stl_dir"])
		for part: Dictionary in meshes["parts"]:
			var fil: int = int(part["filament"])
			var chosen: Dictionary = options.get("colours", {})
			if chosen.has(fil):
				extra_filaments[fil] = chosen[fil]
			elif fil >= 3 and fc.has(fil):
				extra_filaments[fil] = fc[fil]
			files[stl_dir.path_join(name + " - " + part_name(fil) + ".stl")] = stl_bytes(part["mesh"], name + " " + part_name(fil))
	if items.is_empty():
		return {"files": [], "error": Lang.t("No token chosen.")}
	files[dir.path_join(names["readme"])] = readme(thickness, depth, face_down, extra_filaments, base).to_utf8_buffer()
	for path: String in files:
		DirAccess.make_dir_recursive_absolute(path.get_base_dir())
		var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
		if f == null:
			return {"files": [], "error": Lang.t("Could not write %s (error %d)") % [path, FileAccess.get_open_error()]}
		f.store_buffer(files[path])
		f.close()
	var mf_path: String = dir.path_join(names["3mf"])
	var err: String = write_3mf(mf_path, items)
	if err != "":
		return {"files": [], "error": err}
	var written: Array = [mf_path]
	written.append_array(files.keys())
	return {"files": written, "error": ""}


## Writes three_mf(items) as a zip file. -> "" or the error.
static func write_3mf(path: String, items: Array) -> String:
	var entries: Dictionary = three_mf(items)
	var zip: ZIPPacker = ZIPPacker.new()
	var err: Error = zip.open(path)
	if err != OK:
		return Lang.t("Could not write %s (error %d)") % [path, err]
	for inner: String in entries:
		zip.start_file(inner)
		zip.write_file(entries[inner])
		zip.close_file()
	zip.close()
	return ""
