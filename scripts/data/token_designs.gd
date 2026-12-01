class_name TokenDesigns
## The game tokens that can be 3D printed in two colours (TokenPrintDialog): each one's shape, texts and pictures as
## flat outlines in mm (x right, y down, centred on 0,0). Sizes and places were measured on the Team Yankee token
## sheet (0.16 mm per pixel of it); the HQ token is our own, in the same style. Texts are read from the glyph outlines
## of FONT_PATH (DejaVu Sans Condensed Bold, shipped with the program; licence next to it), so they stay real letters
## at any size. That font was picked for a 0.4 mm nozzle: Impact's holes (inside of O, slit of H) are under 0.4 mm and
## fill in, Arial Bold is so wide the long texts shrink to thin strokes, Bahnschrift's outlines overlap. Texts keep
## capitals of at least ~2.2 mm for the same reason (Bogged Down is on two lines, Gone to Ground's card is 8 % wider).
## `design(id, scale)` -> {"outline": PackedVector2Array, "marks": Array of PackedVector2Array}. The marks are the
## outlines of everything printed in the second colour, holes included (the inside of an O): TokenMesh sorts out what
## is inside what. Marks must not cross each other or the token's edge.

const FONT_PATH := "res://assets/fonts/DejaVuSansCondensed-Bold.ttf"
const FONT_NAMES := ["DejaVu Sans Condensed", "Arial Narrow", "Arial"]   # if FONT_PATH is missing (bold)
const GLYPH_SIZE := 200          # font size the glyph outlines are read at, then scaled to mm
const CURVE_STEP := 0.18         # mm: length of the straight pieces that replace curves
const TRACKING := 0.04           # extra space between letters, as a part of the letter height (keeps gaps printable)
const BOLT := [Vector2(0.32, 0.0), Vector2(1.0, 0.0), Vector2(0.68, 0.40), Vector2(0.96, 0.40), Vector2(0.22, 1.0),
		Vector2(0.46, 0.56), Vector2(0.0, 0.56)]   # the lightning flash in a box 1 wide, 1 high

## id, name on the dialog, copies on the token sheet
const TOKENS := [
	{"id": "ranged_in", "name": "Ranged In", "count": 1},
	{"id": "foxholes", "name": "Foxholes", "count": 2},
	{"id": "bailed_out", "name": "Bailed Out", "count": 4},
	{"id": "pinned_down", "name": "Pinned Down", "count": 2},
	{"id": "bogged_down", "name": "Bogged Down", "count": 4},
	{"id": "gone_to_ground", "name": "Gone to Ground", "count": 2},
	{"id": "minefield", "name": "Minefield", "count": 3},
	{"id": "anti_aircraft", "name": "Anti-aircraft", "count": 4},
	{"id": "hq", "name": "HQ", "count": 2},
	{"id": "leader", "name": "Leader", "count": 4},
	{"id": "move", "name": "Move", "count": 6},
]
const LEADER_EMBLEM_BOX := Vector2(10.0, 10.0)    # mm, at size 100 %
const LEADER_EMBLEM_CENTRE := Vector2(0.0, 2.8)

static var _font: Font
static var _cap_px: float = 0.0
static var _analyses: Dictionary = {}             # [image id, box] -> TokenEmblem.analyse result


## The Leader token's emblem picture reduced to its colours, for a token `scale` times the normal size (cached).
static func leader_emblem(img: Image, scale: float = 1.0) -> Dictionary:
	var box: Vector2 = LEADER_EMBLEM_BOX * scale
	var key: String = "%d|%.3f|%.3f" % [img.get_instance_id(), box.x, box.y]
	if not _analyses.has(key):
		_analyses[key] = TokenEmblem.analyse(img, box)
	return _analyses[key]


static func ids() -> Array:
	return TOKENS.map(func(t: Dictionary) -> String: return str(t["id"]))


static func info(id: String) -> Dictionary:
	for t: Dictionary in TOKENS:
		if t["id"] == id:
			return t
	return {}


## The name of the font the letters are made from ("" = none found).
static func font_name() -> String:
	var f: Font = _get_font()
	return f.get_font_name() if f != null else ""


## The flat drawing of a token, `scale` times the size of the original token. `extra` (Leader only):
## {"emblem": Image, "filaments": [filament per emblem colour, see TokenEmblem.default_filaments]}; without an emblem
## the Leader gets a star. With an emblem the result also has "emblem" = TokenEmblem.trace result (outlines in mm,
## already at `scale`) and "filament_colours" = {filament 3..4: Color}.
static func design(id: String, scale: float = 1.0, extra: Dictionary = {}) -> Dictionary:
	var outline: PackedVector2Array = PackedVector2Array()
	var marks: Array = []
	var emblem: Dictionary = {}
	var filament_colours: Dictionary = {}
	match id:
		"leader":
			# same triangle as Bogged Down, 10 % bigger to leave room for an emblem
			outline = _rounded([Vector2(0.0, -13.0), Vector2(15.0, 13.0), Vector2(-15.0, 13.0)], 2.4)
			marks.append_array(_text_line("LEADER", 2.6, Vector2(0.0, 10.0), 17.0))
			var img: Image = extra.get("emblem", null)
			if img != null:
				var analysis: Dictionary = leader_emblem(img, scale)
				var filaments: Array = extra.get("filaments", [])
				if filaments.size() != (analysis["colours"] as Array).size():
					filaments = TokenEmblem.default_filaments(analysis)
				emblem = TokenEmblem.trace(analysis, filaments, LEADER_EMBLEM_CENTRE * scale)
				filament_colours = TokenEmblem.filament_colours(analysis, filaments)
			else:
				marks.append(_star(LEADER_EMBLEM_CENTRE + Vector2(0.0, 0.6), 5.4))
		"move":
			# an arrow pointing right, 30 x 16 mm: a rounded shaft joined to a rounded head (the arrow is not convex,
			# so it is two convex shapes put together; the shaft ends inside the head)
			var shaft: PackedVector2Array = _rounded([Vector2(-15.0, -4.5), Vector2(6.0, -4.5), Vector2(6.0, 4.5),
					Vector2(-15.0, 4.5)], 1.2)
			var head: PackedVector2Array = _rounded([Vector2(3.0, -8.0), Vector2(15.0, 0.0), Vector2(3.0, 8.0)], 1.0)
			outline = union([shaft, head])[0]
			marks.append_array(_text_line("MOVE", 3.2, Vector2(-5.5, 0.0), 16.0))
		"ranged_in":
			outline = _circle(Vector2.ZERO, 12.0)
			marks.append_array(_text_arc("RANGED IN", 2.8, -90.0, 11.1, 150.0))
			marks.append_array(_text_arc("RANGED IN", 2.8, 90.0, 11.1, 150.0))
			marks.append(_circle(Vector2.ZERO, 6.2))
			marks.append(_circle(Vector2.ZERO, 4.15))
			marks.append(_circle(Vector2.ZERO, 2.1))
		"foxholes":
			outline = _rounded([Vector2(-10.4, -8.5), Vector2(10.4, -8.5), Vector2(10.4, 8.5), Vector2(-10.4, 8.5)], 1.2)
			marks.append_array(_text_line("FOXHOLES", 2.6, Vector2(0.0, 5.9), 18.8))
			marks.append(_bolt(Vector2(0.0, -1.95), 10.4))
		"bailed_out":
			outline = _circle(Vector2.ZERO, 12.0)
			marks.append_array(_text_arc("BAILED OUT", 2.8, -90.0, 11.1, 150.0))
			marks.append_array(_text_arc("BAILED OUT", 2.8, 90.0, 11.1, 150.0))
			marks.append(_bolt(Vector2.ZERO, 11.0))
		"pinned_down":
			outline = _rounded([Vector2(-14.3, 0.0), Vector2(-8.8, -10.15), Vector2(8.8, -10.15), Vector2(14.3, 0.0),
					Vector2(8.8, 10.15), Vector2(-8.8, 10.15)], 1.0)
			marks.append_array(_text_line("PINNED", 2.6, Vector2(0.0, -7.4), 15.0))
			marks.append_array(_text_line("DOWN", 2.6, Vector2(0.0, 7.4), 15.0))
			marks.append(_bolt(Vector2.ZERO, 10.2))
		"bogged_down":
			outline = _rounded([Vector2(0.0, -11.8), Vector2(13.6, 11.8), Vector2(-13.6, 11.8)], 2.2)
			marks.append_array(_text_line("BOGGED", 2.4, Vector2(0.0, 5.0), 16.0))
			marks.append_array(_text_line("DOWN", 2.4, Vector2(0.0, 8.9), 16.0))
			marks.append(_bolt(Vector2(0.0, -1.0), 7.6))
		"gone_to_ground":
			outline = _rounded([Vector2(-16.8, -7.1), Vector2(16.8, -7.1), Vector2(16.8, 7.1), Vector2(-16.8, 7.1)], 1.0)
			marks.append_array(_text_line("GONE TO GROUND", 2.4, Vector2(0.0, -4.5), 31.6))
			marks.append(_bolt(Vector2(0.0, 1.9), 8.4))
		"minefield":
			outline = _circle(Vector2.ZERO, 12.0)
			marks.append_array(_text_arc("MINEFIELD", 2.8, -122.0, 11.1, 125.0))
			marks.append_array(_text_arc("MINEFIELD", 2.8, 58.0, 11.1, 125.0))
			marks.append_array(_skull_and_bones(Vector2(0.0, 0.3)))
		"anti_aircraft":
			var oct: Array = []
			for k in 8:
				var a: float = deg_to_rad(22.5 + 45.0 * k)
				oct.append(Vector2(15.69 * cos(a), 13.85 * sin(a)))
			outline = _rounded(oct, 1.0)
			marks.append_array(_text_arc("ANTI-AIRCRAFT", 2.8, -90.0, 11.6, 168.0))
			marks.append(_bolt(Vector2(0.0, 3.4), 13.0))
		"hq":
			outline = _circle(Vector2.ZERO, 12.0)
			marks.append_array(_text_arc("HEADQUARTERS", 2.6, -90.0, 11.1, 176.0))
			marks.append_array(_text_line("HQ", 6.0, Vector2(0.0, -0.6), 13.0))
			marks.append(_star(Vector2(0.0, 6.6), 2.3))
	if scale != 1.0:
		outline = _scaled(outline, scale)
		marks = marks.map(func(c: PackedVector2Array) -> PackedVector2Array: return _scaled(c, scale))
	var kept: Array = []
	for c: PackedVector2Array in marks:
		var cleaned: PackedVector2Array = clean(c)
		if cleaned.size() >= 3 and absf(area(cleaned)) > 0.0005:
			# a nudge of a few 1/100000 mm per outline: letters standing on one baseline are no longer exactly in
			# line, which made the triangulation leave zero-area slivers (open mesh edges)
			var nudge: Vector2 = Vector2(1.3e-5, 2.9e-5) * (kept.size() + 1)
			for i in cleaned.size():
				cleaned[i] += nudge
			kept.append(cleaned)
	var out: Dictionary = {"outline": clean(outline), "marks": kept}
	if not emblem.is_empty():
		out["emblem"] = emblem
		out["filament_colours"] = filament_colours
	return out


# ------------------------------------------------------------------ outlines

static func _scaled(c: PackedVector2Array, k: float) -> PackedVector2Array:
	var out: PackedVector2Array = PackedVector2Array()
	for p: Vector2 in c:
		out.append(p * k)
	return out


static func _circle(c: Vector2, r: float, steps: int = 0) -> PackedVector2Array:
	var n: int = steps if steps > 0 else clampi(int(ceil(TAU * r / 0.35)), 24, 220)
	var out: PackedVector2Array = PackedVector2Array()
	for k in n:
		var a: float = TAU * k / n
		out.append(c + Vector2(cos(a), sin(a)) * r)
	return out


## A convex polygon with its corners rounded to radius r.
static func _rounded(corners: Array, r: float) -> PackedVector2Array:
	var n: int = corners.size()
	var poly: PackedVector2Array = PackedVector2Array(corners)
	var mid: Vector2 = Vector2.ZERO
	for p: Vector2 in poly:
		mid += p / n
	var inward: Array = []
	for k in n:
		var d: Vector2 = (poly[(k + 1) % n] - poly[k]).normalized()
		var nrm: Vector2 = Vector2(-d.y, d.x)
		if nrm.dot(mid - poly[k]) < 0.0:
			nrm = -nrm
		inward.append(nrm)
	var out: PackedVector2Array = PackedVector2Array()
	for k in n:
		var prev: int = (k - 1 + n) % n
		var a_from: Vector2 = poly[prev] + inward[prev] * r
		var a_dir: Vector2 = poly[k] - poly[prev]
		var b_from: Vector2 = poly[k] + inward[k] * r
		var b_dir: Vector2 = poly[(k + 1) % n] - poly[k]
		var hit: Variant = Geometry2D.line_intersects_line(a_from, a_dir, b_from, b_dir)
		var centre: Vector2 = hit if hit != null else poly[k]
		var a0: float = (-(inward[prev] as Vector2)).angle()
		var a1: float = (-(inward[k] as Vector2)).angle()
		var delta: float = wrapf(a1 - a0, -PI, PI)
		var steps: int = maxi(2, int(ceil(absf(delta) * r / 0.25)))
		for s in steps + 1:
			var a: float = a0 + delta * s / steps
			out.append(centre + Vector2(cos(a), sin(a)) * r)
	return out


static func _bolt(centre: Vector2, h: float) -> PackedVector2Array:
	var w: float = h * 0.72
	var out: PackedVector2Array = PackedVector2Array()
	for p: Vector2 in BOLT:
		out.append(centre + Vector2((p.x - 0.5) * w, (p.y - 0.5) * h))
	return out


## A five-pointed star, point up, `r` = centre to point.
static func _star(c: Vector2, r: float) -> PackedVector2Array:
	var out: PackedVector2Array = PackedVector2Array()
	for k in 10:
		var a: float = deg_to_rad(-90.0 + 36.0 * k)
		out.append(c + Vector2(cos(a), sin(a)) * (r if k % 2 == 0 else r * 0.45))
	return out


## A skull over two crossed bones (Minefield): the outline plus the eyes, nose and teeth as holes.
static func _skull_and_bones(c: Vector2) -> Array:
	var parts: Array = []
	for sgn: float in [-1.0, 1.0]:
		var dir: Vector2 = Vector2(sgn, 1.0).normalized()
		var e1: Vector2 = c + Vector2(0.0, 0.4) - dir * 5.0
		var e2: Vector2 = c + Vector2(0.0, 0.4) + dir * 5.0
		var perp: Vector2 = Vector2(-dir.y, dir.x)
		parts.append(PackedVector2Array([e1 + perp * 0.5, e2 + perp * 0.5, e2 - perp * 0.5, e1 - perp * 0.5]))
		for e: Vector2 in [e1, e2]:
			var out_dir: Vector2 = (e - c - Vector2(0.0, 0.4)).normalized()
			parts.append(_circle(e + out_dir * 0.15 + perp * 0.55, 0.72, 28))
			parts.append(_circle(e + out_dir * 0.15 - perp * 0.55, 0.72, 28))
	parts.append(_circle(c + Vector2(0.0, -1.0), 3.1, 72))
	parts.append(_rounded([c + Vector2(-1.9, 0.6), c + Vector2(1.9, 0.6), c + Vector2(1.9, 3.6), c + Vector2(-1.9, 3.6)], 0.5))
	var out: Array = union(parts)
	out.append(_circle(c + Vector2(-1.25, -0.6), 0.95, 32))
	out.append(_circle(c + Vector2(1.25, -0.6), 0.95, 32))
	out.append(PackedVector2Array([c + Vector2(0.0, 0.55), c + Vector2(0.48, 1.4), c + Vector2(-0.48, 1.4)]))
	for x: float in [-0.6, 0.6]:
		out.append(PackedVector2Array([c + Vector2(x - 0.25, 2.1), c + Vector2(x + 0.25, 2.1), c + Vector2(x + 0.25, 3.0),
				c + Vector2(x - 0.25, 3.0)]))
	return out


## The outline of overlapping shapes put together (plus any hole they close in).
static func union(polys: Array) -> Array:
	var acc: PackedVector2Array = polys[0]
	var extra: Array = []
	for k in range(1, polys.size()):
		var res: Array = Geometry2D.merge_polygons(acc, polys[k])
		var best: int = 0
		for j in res.size():
			if absf(area(res[j])) > absf(area(res[best])):
				best = j
		acc = res[best]
		for j in res.size():
			if j != best:
				extra.append(res[j])
	var out: Array = [acc]
	out.append_array(extra)
	return out


# ------------------------------------------------------------------ text

static func _get_font() -> Font:
	if _font == null:
		if ResourceLoader.exists(FONT_PATH):
			var ff: FontFile = (load(FONT_PATH) as FontFile).duplicate() as FontFile
			ff.hinting = TextServer.HINTING_NONE
			_font = ff
		else:
			var f: SystemFont = SystemFont.new()
			f.font_names = PackedStringArray(FONT_NAMES)
			f.font_weight = 700
			f.hinting = TextServer.HINTING_NONE
			_font = f
	return _font


## Height of a capital H in glyph units (pixels at GLYPH_SIZE).
static func _cap_height_px() -> float:
	if _cap_px > 0.0:
		return _cap_px
	var ts: TextServer = TextServerManager.get_primary_interface()
	var rid: RID = _get_font().get_rids()[0]
	var gi: int = ts.font_get_glyph_index(rid, GLYPH_SIZE, "H".unicode_at(0), 0)
	var cont: Dictionary = ts.font_get_glyph_contours(rid, GLYPH_SIZE, gi)
	var top: float = INF
	var bottom: float = -INF
	for p: Vector3 in (cont.get("points", PackedVector3Array()) as PackedVector3Array):
		top = minf(top, p.y)
		bottom = maxf(bottom, p.y)
	_cap_px = bottom - top if bottom > top else GLYPH_SIZE * 0.72
	return _cap_px


## The outlines of a line of text with capitals `cap` mm high: baseline y = 0, starting at x = 0.
## -> {"contours": Array of PackedVector2Array, "width": mm}.
static func _glyphs(text: String, cap: float) -> Dictionary:
	var f: Font = _get_font()
	var ts: TextServer = TextServerManager.get_primary_interface()
	var k: float = cap / _cap_height_px()
	var sid: RID = ts.create_shaped_text()
	ts.shaped_text_add_string(sid, text, f.get_rids(), GLYPH_SIZE)
	var glyphs: Array = ts.shaped_text_get_glyphs(sid)
	ts.free_rid(sid)
	var pen: float = 0.0
	var track: float = cap * TRACKING
	var out: Array = []
	for gl: Dictionary in glyphs:
		var cont: Dictionary = ts.font_get_glyph_contours(gl["font_rid"], int(gl["font_size"]), int(gl["index"]))
		var off: Vector2 = gl.get("offset", Vector2.ZERO)
		for c: PackedVector2Array in _flatten_glyph(cont, k):
			var moved: PackedVector2Array = PackedVector2Array()
			for p: Vector2 in c:
				moved.append(p + Vector2(pen + off.x * k, off.y * k))
			out.append(moved)
		pen += float(gl["advance"]) * k + track
	return {"contours": out, "width": maxf(pen - track, 0.0)}


## Glyph outlines (FreeType points with on-curve / conic / cubic tags) as straight-sided polygons in mm.
static func _flatten_glyph(cont: Dictionary, k: float) -> Array:
	var pts: PackedVector3Array = cont.get("points", PackedVector3Array())
	var ends: PackedInt32Array = cont.get("contours", PackedInt32Array())
	var out: Array = []
	var start: int = 0
	for e: int in ends:
		var p: Array[Vector2] = []
		var t: Array[int] = []
		for i in range(start, e + 1):
			p.append(Vector2(pts[i].x, pts[i].y) * k)
			t.append(int(pts[i].z) & 3)
		start = e + 1
		if p.size() < 3:
			continue
		# implied on-curve points between two conic control points
		var ep: Array[Vector2] = []
		var et: Array[int] = []
		for i in p.size():
			var j: int = (i + 1) % p.size()
			ep.append(p[i])
			et.append(t[i])
			if t[i] == 0 and t[j] == 0:
				ep.append((p[i] + p[j]) * 0.5)
				et.append(1)
		var s: int = et.find(1)
		if s < 0:
			continue
		var rp: Array[Vector2] = []
		var rt: Array[int] = []
		for i in ep.size():
			rp.append(ep[(s + i) % ep.size()])
			rt.append(et[(s + i) % ep.size()])
		var m: int = rp.size()
		var poly: PackedVector2Array = PackedVector2Array([rp[0]])
		var cur: Vector2 = rp[0]
		var i: int = 1
		while i <= m:
			var kind: int = rt[i % m]
			if kind == 1:
				cur = rp[i % m]
				poly.append(cur)
				i += 1
			elif kind == 0:
				var c1: Vector2 = rp[i % m]
				var end: Vector2 = rp[(i + 1) % m]
				var n: int = clampi(int(ceil((cur.distance_to(c1) + c1.distance_to(end)) / CURVE_STEP)), 2, 16)
				for q in range(1, n + 1):
					var tt: float = float(q) / n
					poly.append(cur.lerp(c1, tt).lerp(c1.lerp(end, tt), tt))
				cur = end
				i += 2
			else:
				var a: Vector2 = rp[i % m]
				var b: Vector2 = rp[(i + 1) % m]
				var end: Vector2 = rp[(i + 2) % m]
				var n: int = clampi(int(ceil((cur.distance_to(a) + a.distance_to(b) + b.distance_to(end)) / CURVE_STEP)), 2, 20)
				for q in range(1, n + 1):
					var tt: float = float(q) / n
					poly.append(cur.bezier_interpolate(a, b, end, tt))
				cur = end
				i += 3
		if poly.size() > 1 and poly[poly.size() - 1].distance_to(poly[0]) < 0.0001:
			poly.remove_at(poly.size() - 1)
		out.append(poly)
	return out


## Text on a straight line, centred on `centre` (middle of the capitals), at most `max_w` mm wide.
static func _text_line(text: String, cap: float, centre: Vector2, max_w: float) -> Array:
	var g: Dictionary = _glyphs(text, cap)
	var w: float = g["width"]
	if w > max_w and w > 0.0:
		cap *= max_w / w * 0.99
		g = _glyphs(text, cap)
		w = g["width"]
	var origin: Vector2 = Vector2(centre.x - w * 0.5, centre.y + _cap_of(g, cap) * 0.5)
	var out: Array = []
	for c: PackedVector2Array in g["contours"]:
		var moved: PackedVector2Array = PackedVector2Array()
		for p: Vector2 in c:
			moved.append(p + origin)
		out.append(moved)
	return out


## Real capital height of laid-out glyphs (the highest point above the baseline), else `fallback`.
static func _cap_of(g: Dictionary, fallback: float) -> float:
	var top: float = 0.0
	for c: PackedVector2Array in g["contours"]:
		for p: Vector2 in c:
			top = minf(top, p.y)
	return -top if top < 0.0 else fallback


## Text bent round a circle, letters' tops outwards, read clockwise: centred on the angle `centre_deg` (0 = right,
## 90 = down), the tops of the capitals `top_r` mm from the middle; the letter height shrinks to fit `max_deg`.
static func _text_arc(text: String, cap: float, centre_deg: float, top_r: float, max_deg: float) -> Array:
	var g: Dictionary = _glyphs(text, cap)
	var mid_r: float = top_r - cap * 0.5
	var span: float = float(g["width"]) / mid_r
	if span > deg_to_rad(max_deg):
		return _text_arc(text, cap * deg_to_rad(max_deg) / span * 0.99, centre_deg, top_r, max_deg)
	var base_r: float = top_r - cap
	var start: float = deg_to_rad(centre_deg) - span * 0.5
	var out: Array = []
	for c: PackedVector2Array in g["contours"]:
		var bent: PackedVector2Array = PackedVector2Array()
		for p: Vector2 in c:
			var a: float = start + p.x / mid_r
			bent.append(Vector2(cos(a), sin(a)) * (base_r - p.y))
		out.append(bent)
	return out


# ------------------------------------------------------------------ helpers

## Signed area (positive = clockwise on screen with y down, counter-clockwise with y up).
static func area(c: PackedVector2Array) -> float:
	var s: float = 0.0
	var n: int = c.size()
	for i in n:
		var a: Vector2 = c[i]
		var b: Vector2 = c[(i + 1) % n]
		s += a.x * b.y - b.x * a.y
	return s * 0.5


## Drops repeated points and points on a straight line between their neighbours.
static func clean(c: PackedVector2Array) -> PackedVector2Array:
	var pts: PackedVector2Array = PackedVector2Array(c)
	var changed: bool = true
	while changed and pts.size() >= 3:
		changed = false
		var out: PackedVector2Array = PackedVector2Array()
		var n: int = pts.size()
		for i in n:
			var prev: Vector2 = pts[(i - 1 + n) % n] if out.is_empty() else out[out.size() - 1]
			var p: Vector2 = pts[i]
			var next: Vector2 = pts[(i + 1) % n]
			if p.distance_to(prev) < 0.003 or absf((p - prev).cross(next - p)) < 1e-7:
				changed = true
				continue
			out.append(p)
		pts = out
	return pts
