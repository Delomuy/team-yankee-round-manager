class_name TokenEmblem
## A nation emblem (any picture) made printable for a token of TokenDesigns: `analyse` shrinks it to the emblem's box on
## a RES mm grid and reduces it to at most MAX_COLOURS colours; `default_filaments` gives each colour a filament
## (close to the background colour -> 1, close to the text colour -> 2, others -> 3 and 4, at most 4 filaments in all);
## `trace` removes parts narrower than MIN_WIDTH (they would not print with a 0.4 mm nozzle; their pixels go to the
## colour around them) and returns the outlines of each filament and of the whole coloured area, on pixel edges so the
## outlines of neighbouring colours meet exactly. No autoloads: the caller passes the Image (PrintAssets.nation_emblem).

const RES := 0.0625              # mm per pixel of the traced emblem
const MIN_WIDTH := 0.4           # mm: narrower parts of a colour are given to the colours around them
const MAX_COLOURS := 4
const MAX_FILAMENTS := 4
# default filament colours (user request 2026-11-21: white text on a red or blue background)
const BACKGROUND_COLOUR := Color(0.72, 0.12, 0.10)    # red
const BLUE_BACKGROUND := Color(0.06, 0.20, 0.55)
const TEXT_COLOUR := Color(0.96, 0.96, 0.94)          # white


## -> {"w", "h" (pixels), "labels": PackedByteArray (0 = transparent, else colour number 1..), "colours": [Color],
## "share": [part of the coloured pixels]}; the picture keeps its proportions inside box_mm.
static func analyse(img: Image, box_mm: Vector2) -> Dictionary:
	var src: Image = img.duplicate() as Image
	if src.is_compressed():
		src.decompress()
	src.convert(Image.FORMAT_RGBA8)
	var k: float = minf(box_mm.x / RES / src.get_width(), box_mm.y / RES / src.get_height())
	var w: int = maxi(1, int(round(src.get_width() * k)))
	var h: int = maxi(1, int(round(src.get_height() * k)))
	src.resize(w, h, Image.INTERPOLATE_LANCZOS)
	var px: Array[Color] = []
	var opaque: Array[int] = []
	for y in h:
		for x in w:
			var c: Color = src.get_pixel(x, y)
			px.append(c)
			if c.a >= 0.5:
				opaque.append(y * w + x)
	var labels: PackedByteArray = PackedByteArray()
	labels.resize(w * h)
	if opaque.is_empty():
		return {"w": w, "h": h, "labels": labels, "colours": [], "share": []}
	# k-means, started from colours far apart
	var centres: Array[Color] = [px[opaque[0]]]
	while centres.size() < MAX_COLOURS + 2:          # a few spare: outlines and blends take some, small ones go
		var best: int = -1
		var best_d: float = 0.0
		for i in range(0, opaque.size(), 7):
			var d: float = INF
			for c: Color in centres:
				d = minf(d, _dist(px[opaque[i]], c))
			if d > best_d:
				best_d = d
				best = opaque[i]
		if best < 0 or best_d < 0.15:
			break
		centres.append(px[best])
	var assign: PackedInt32Array = PackedInt32Array()
	assign.resize(opaque.size())
	for _round in 12:
		var sums: Array = []
		var counts: Array[int] = []
		for c in centres:
			sums.append(Vector3.ZERO)
			counts.append(0)
		for i in opaque.size():
			var c: Color = px[opaque[i]]
			var best: int = 0
			for j in range(1, centres.size()):
				if _dist(c, centres[j]) < _dist(c, centres[best]):
					best = j
			assign[i] = best
			sums[best] += Vector3(c.r, c.g, c.b)
			counts[best] += 1
		for j in centres.size():
			if counts[j] > 0:
				var s: Vector3 = sums[j] / counts[j]
				centres[j] = Color(s.x, s.y, s.z)
	# drop colours with very few pixels (edge blends): give their pixels the nearest kept colour
	var counts2: Array[int] = []
	counts2.resize(centres.size())
	counts2.fill(0)
	for a: int in assign:
		counts2[a] += 1
	var kept: Array[int] = []
	for j in centres.size():
		if counts2[j] >= opaque.size() * 0.03:
			kept.append(j)
	kept.sort_custom(func(a: int, b: int) -> bool: return counts2[a] > counts2[b])
	if kept.size() > MAX_COLOURS:
		kept.resize(MAX_COLOURS)
	var colours: Array = []
	var share: Array = []
	for j: int in kept:
		colours.append(centres[j])
		share.append(float(counts2[j]) / opaque.size())
	for i in opaque.size():
		var c: Color = px[opaque[i]]
		var best: int = 0
		for j in range(1, colours.size()):
			if _dist(c, colours[j]) < _dist(c, colours[best]):
				best = j
		labels[opaque[i]] = best + 1
	return {"w": w, "h": h, "labels": labels, "colours": colours, "share": share}


static func _dist(a: Color, b: Color) -> float:
	return Vector3(a.r - b.r, a.g - b.g, a.b - b.b).length()


## Filament (1..4) for each colour of `analysis`: close to the background's colour -> 1, close to the text's colour
## -> 2 (with the default white text, the white parts of a roundel), the others 3 and 4 by area; when they run out,
## the filament whose colour is closest.
static func default_filaments(analysis: Dictionary, background: Color = BACKGROUND_COLOUR,
		text: Color = TEXT_COLOUR) -> Array:
	var colours: Array = analysis.get("colours", [])
	var out: Array = []
	var slot_colour: Dictionary = {1: background, 2: text}
	for c: Color in colours:
		var f: int = 0
		var d_bg: float = _dist(c, background)
		var d_text: float = _dist(c, text)
		if minf(d_bg, d_text) < 0.25:
			f = 1 if d_bg <= d_text else 2
		else:
			for slot in range(3, MAX_FILAMENTS + 1):
				if not slot_colour.has(slot):
					slot_colour[slot] = c
					f = slot
					break
				if _dist(slot_colour[slot], c) < 0.15:
					f = slot
					break
			if f == 0:
				var best_d: float = INF
				for slot: int in slot_colour:
					var d: float = _dist(slot_colour[slot], c)
					if d < best_d:
						best_d = d
						f = slot
		out.append(f)
	return out


## Colour shown for each filament 3..4 used by an emblem (the first emblem colour put on it). -> {filament: Color}
static func filament_colours(analysis: Dictionary, filaments: Array) -> Dictionary:
	var out: Dictionary = {}
	var colours: Array = analysis.get("colours", [])
	for i in mini(colours.size(), filaments.size()):
		if not out.has(filaments[i]):
			out[filaments[i]] = colours[i]
	return out


## Outlines in mm of the emblem placed with its centre at `centre`: {"union": outlines of everything not on
## filament 1, "layers": {filament (2..4): outlines}}. Thin parts are cleaned away first.
static func trace(analysis: Dictionary, filaments: Array, centre: Vector2) -> Dictionary:
	var w: int = analysis["w"]
	var h: int = analysis["h"]
	var src: PackedByteArray = analysis["labels"]
	var fil: PackedByteArray = PackedByteArray()
	fil.resize(w * h)
	for i in w * h:
		var l: int = src[i]
		fil[i] = 1 if l == 0 or l > filaments.size() else int(filaments[l - 1])
	fil = _clean(fil, w, h)
	_unpinch(fil, w, h)
	var origin: Vector2 = centre - Vector2(w, h) * RES * 0.5
	var out: Dictionary = {"union": _outlines(fil, w, h, func(v: int) -> bool: return v != 1, origin), "layers": {}}
	for f in range(2, MAX_FILAMENTS + 1):
		var loops: Array = _outlines(fil, w, h, func(v: int) -> bool: return v == f, origin)
		if not loops.is_empty():
			out["layers"][f] = loops
	return out


## Gives every pixel in a part narrower than MIN_WIDTH the label most of its neighbours have.
static func _clean(fil: PackedByteArray, w: int, h: int) -> PackedByteArray:
	var rad3: int = int(round(MIN_WIDTH * 0.5 / RES)) * 3
	for _pass in 2:
		var thin: PackedByteArray = PackedByteArray()
		thin.resize(w * h)
		var any: bool = false
		for f in range(1, MAX_FILAMENTS + 1):
			if not fil.has(f):
				continue
			# outside the picture is the background (filament 1): it borders the other filaments, not filament 1 (a
			# roundel touching the picture's edges had its background corners judged too thin and filled in)
			var d1: PackedInt32Array = _dt(fil, w, h, func(v: int) -> bool: return v != f, f != 1)
			var core: PackedByteArray = PackedByteArray()
			core.resize(w * h)
			for i in w * h:
				core[i] = 1 if d1[i] > rad3 else 0
			var d2: PackedInt32Array = _dt(core, w, h, func(v: int) -> bool: return v == 1, false)
			for i in w * h:
				if fil[i] == f and d2[i] > rad3 + 1:
					thin[i] = 1
					any = true
		if not any:
			break
		for _sweep in 6:
			var left: int = 0
			var next: PackedByteArray = fil.duplicate()
			var was: PackedByteArray = thin.duplicate()     # votes read the state before this sweep
			for y in h:
				for x in w:
					var i: int = y * w + x
					if thin[i] == 0:
						continue
					var votes: Dictionary = {}
					for dy in range(-1, 2):
						for dx in range(-1, 2):
							var nx: int = x + dx
							var ny: int = y + dy
							var lab: int = 1
							if nx >= 0 and ny >= 0 and nx < w and ny < h:
								if was[ny * w + nx] == 1:
									continue
								lab = fil[ny * w + nx]
							votes[lab] = int(votes.get(lab, 0)) + 1
					if votes.is_empty():
						left += 1
						continue
					var best: int = -1
					for lab: int in votes:
						if best < 0 or int(votes[lab]) > int(votes[best]):
							best = lab
					next[i] = best
					thin[i] = 0
			fil = next
			if left == 0:
				break
	return fil


## Removes places where pixels of one filament (or of the coloured area as a whole) touch only at a corner: two
## outlines would share that corner and their walls one edge (an open / non-manifold mesh). One of the two other
## pixels of the 2 x 2 block takes the corner pixels' filament.
static func _unpinch(fil: PackedByteArray, w: int, h: int) -> void:
	for _round in 20:
		var changed: bool = false
		for y in h - 1:
			for x in w - 1:
				var i: int = y * w + x
				var a: int = fil[i]
				var b: int = fil[i + 1]
				var c: int = fil[i + w]
				var d: int = fil[i + w + 1]
				if (a == d and b != a and c != a) or (a != 1 and d != 1 and b == 1 and c == 1):
					fil[i + 1] = a
					changed = true
				elif (b == c and a != b and d != b) or (b != 1 and c != 1 and a == 1 and d == 1):
					fil[i] = b
					changed = true
		if not changed:
			return


## Chamfer (3-4) distance to the nearest seed pixel; outside the picture counts as a seed when `edge_seed`.
static func _dt(cls: PackedByteArray, w: int, h: int, is_seed: Callable, edge_seed: bool) -> PackedInt32Array:
	var big: int = 1 << 28
	var edge: int = 0 if edge_seed else big
	var d: PackedInt32Array = PackedInt32Array()
	d.resize(w * h)
	for i in w * h:
		d[i] = 0 if is_seed.call(cls[i]) else big
	for y in h:
		for x in w:
			var i: int = y * w + x
			if d[i] == 0:
				continue
			var v: int = d[i]
			v = mini(v, (d[i - 1] if x > 0 else edge) + 3)
			v = mini(v, (d[i - w] if y > 0 else edge) + 3)
			v = mini(v, (d[i - w - 1] if x > 0 and y > 0 else edge) + 4)
			v = mini(v, (d[i - w + 1] if x < w - 1 and y > 0 else edge) + 4)
			d[i] = v
	for y in range(h - 1, -1, -1):
		for x in range(w - 1, -1, -1):
			var i: int = y * w + x
			if d[i] == 0:
				continue
			var v: int = d[i]
			v = mini(v, (d[i + 1] if x < w - 1 else edge) + 3)
			v = mini(v, (d[i + w] if y < h - 1 else edge) + 3)
			v = mini(v, (d[i + w + 1] if x < w - 1 and y < h - 1 else edge) + 4)
			v = mini(v, (d[i + w - 1] if x > 0 and y < h - 1 else edge) + 4)
			d[i] = v
	return d


## Closed outlines (mm) along the pixel edges of the pixels where `inside` is true. Pixels touching only at a corner
## are kept apart (the walk turns towards the inside first).
static func _outlines(fil: PackedByteArray, w: int, h: int, inside: Callable, origin: Vector2) -> Array:
	var is_in: Callable = func(x: int, y: int) -> bool:
		return x >= 0 and y >= 0 and x < w and y < h and inside.call(fil[y * w + x])
	var edges: Dictionary = {}      # Vector2i start corner -> Array of Vector2i directions
	var add: Callable = func(a: Vector2i, d: Vector2i) -> void:
		if not edges.has(a):
			edges[a] = []
		(edges[a] as Array).append(d)
	for y in h:
		for x in w:
			if not is_in.call(x, y):
				continue
			if not is_in.call(x, y - 1):
				add.call(Vector2i(x, y), Vector2i(1, 0))
			if not is_in.call(x + 1, y):
				add.call(Vector2i(x + 1, y), Vector2i(0, 1))
			if not is_in.call(x, y + 1):
				add.call(Vector2i(x + 1, y + 1), Vector2i(-1, 0))
			if not is_in.call(x - 1, y):
				add.call(Vector2i(x, y + 1), Vector2i(0, -1))
	var loops: Array = []
	while not edges.is_empty():
		var start: Vector2i = edges.keys()[0]
		var p: Vector2i = start
		var d: Vector2i = (edges[p] as Array)[0]
		var pts: PackedVector2Array = PackedVector2Array()
		while true:
			var outs: Array = edges[p]
			var pick: Vector2i = outs[0]
			if outs.size() > 1:
				for want: Vector2i in [Vector2i(-d.y, d.x), d, Vector2i(d.y, -d.x)]:   # right, straight, left
					if outs.has(want):
						pick = want
						break
			outs.erase(pick)
			if outs.is_empty():
				edges.erase(p)
			if pick != d or pts.is_empty():
				pts.append(origin + Vector2(p) * RES)
			d = pick
			p += pick
			if p == start or not edges.has(p):     # back at the start: the loop is closed
				break
		if pts.size() >= 3:
			# the start corner may sit in the middle of a straight side
			var n: int = pts.size()
			var a: Vector2 = pts[n - 1]
			var b: Vector2 = pts[0]
			var c: Vector2 = pts[1]
			if absf((b - a).cross(c - b)) < 1e-12:
				pts.remove_at(0)
			loops.append(pts)
	return loops
