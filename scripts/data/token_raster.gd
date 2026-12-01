class_name TokenRaster
## Pictures of a 3D-printed token as it will come out of the printer (TokenPreview, TokenViewDialog): the same
## triangles the files are made of (TokenMesh.flat of the design built with the window's settings) are drawn on a grid
## of `px_mm` mm, one filament number per pixel, then the nozzle is simulated the way Bambu Studio's default wall
## generator (Arachne) prints with a 0.4 mm nozzle: parts narrower than MIN_FEATURE vanish (their pixels go to the
## colours around them) and parts narrower than MIN_WALL are printed MIN_WALL wide (they grow into their neighbours).
## Pure arrays and Images only, so it can run on a WorkerThreadPool thread.

const MIN_FEATURE := 0.1       # mm: Arachne "minimum feature size" (25 % of a 0.4 mm nozzle)
const MIN_WALL := 0.34         # mm: Arachne "minimum wall width" (85 % of a 0.4 mm nozzle)
const MAX_FIL := 4


## The token drawn on the grid: {"w", "h", "px", "origin" (mm of pixel 0,0's corner), "labels" (0 = outside,
## 1..4 = filament)}.
static func rasterize(flat: Dictionary, outline: PackedVector2Array, px_mm: float) -> Dictionary:
	var lo: Vector2 = Vector2(INF, INF)
	var hi: Vector2 = Vector2(-INF, -INF)
	for p: Vector2 in outline:
		lo = Vector2(minf(lo.x, p.x), minf(lo.y, p.y))
		hi = Vector2(maxf(hi.x, p.x), maxf(hi.y, p.y))
	var origin: Vector2 = lo - Vector2(px_mm, px_mm) * 2.0
	var w: int = int(ceil((hi.x - origin.x) / px_mm)) + 2
	var h: int = int(ceil((hi.y - origin.y) / px_mm)) + 2
	var labels: PackedByteArray = PackedByteArray()
	labels.resize(w * h)
	_fill(labels, w, h, origin, px_mm, flat["base"], 1)
	var layers: Dictionary = flat.get("layers", {})
	for f: int in layers:
		_fill(labels, w, h, origin, px_mm, layers[f], f)
	return {"w": w, "h": h, "px": px_mm, "origin": origin, "labels": labels}


## Sets every pixel whose centre lies in one of the triangles (edges included, so neighbours leave no gap).
static func _fill(labels: PackedByteArray, w: int, h: int, origin: Vector2, px_mm: float, tris: PackedVector2Array,
		value: int) -> void:
	for k in range(0, tris.size() - 2, 3):
		var a: Vector2 = (tris[k] - origin) / px_mm
		var b: Vector2 = (tris[k + 1] - origin) / px_mm
		var c: Vector2 = (tris[k + 2] - origin) / px_mm
		var area: float = (b - a).cross(c - a)
		if absf(area) < 1e-9:
			continue
		if area < 0.0:
			var t: Vector2 = b
			b = c
			c = t
		var x0: int = clampi(int(floor(minf(a.x, minf(b.x, c.x)))), 0, w - 1)
		var x1: int = clampi(int(ceil(maxf(a.x, maxf(b.x, c.x)))), 0, w - 1)
		var y0: int = clampi(int(floor(minf(a.y, minf(b.y, c.y)))), 0, h - 1)
		var y1: int = clampi(int(ceil(maxf(a.y, maxf(b.y, c.y)))), 0, h - 1)
		var eps: float = -1e-6
		for y in range(y0, y1 + 1):
			var py: float = y + 0.5
			for x in range(x0, x1 + 1):
				var p: Vector2 = Vector2(x + 0.5, py)
				if (b - a).cross(p - a) >= eps and (c - b).cross(p - b) >= eps and (a - c).cross(p - c) >= eps:
					labels[y * w + x] = value


## The nozzle applied to a raster: -> {"labels": as printed, "changed": PackedByteArray (1 = pixel prints in another
## filament than drawn)}.
static func simulate(r: Dictionary) -> Dictionary:
	var w: int = r["w"]
	var h: int = r["h"]
	var px_mm: float = r["px"]
	var src: PackedByteArray = r["labels"]
	var lab: PackedByteArray = src.duplicate()
	# 1. parts narrower than MIN_FEATURE are not printed: their pixels take the colour around them
	var thin: PackedByteArray = _thin(lab, w, h, MIN_FEATURE * 0.5 / px_mm)
	lab = _give_to_neighbours(lab, thin, w, h)
	# 2. parts narrower than MIN_WALL are printed MIN_WALL wide: they spread into the colours beside them
	var narrow: PackedByteArray = _thin(lab, w, h, MIN_WALL * 0.5 / px_mm)
	var grow3: int = int(round((MIN_WALL - MIN_FEATURE) * 0.25 / px_mm * 3.0))
	if grow3 > 0:
		var out: PackedByteArray = lab.duplicate()
		for f in range(1, MAX_FIL + 1):
			var seeds: PackedByteArray = PackedByteArray()
			seeds.resize(w * h)
			var any: bool = false
			for i in w * h:
				if narrow[i] == 1 and lab[i] == f:
					seeds[i] = 1
					any = true
			if not any:
				continue
			var d: PackedInt32Array = TokenEmblem._dt(seeds, w, h, func(v: int) -> bool: return v == 1, false)
			for i in w * h:
				if lab[i] != 0 and lab[i] != f and narrow[i] == 0 and d[i] <= grow3:
					out[i] = f
		lab = out
	var changed: PackedByteArray = PackedByteArray()
	changed.resize(w * h)
	for i in w * h:
		changed[i] = 1 if lab[i] != src[i] else 0
	return {"labels": lab, "changed": changed}


## Pixels (inside the token) in parts of their filament narrower than 2 x `rad` pixels (morphological opening).
static func _thin(lab: PackedByteArray, w: int, h: int, rad: float) -> PackedByteArray:
	var out: PackedByteArray = PackedByteArray()
	out.resize(w * h)
	var r3: int = int(round(rad * 3.0))
	if r3 < 2:
		return out
	for f in range(1, MAX_FIL + 1):
		if not lab.has(f):
			continue
		var d1: PackedInt32Array = TokenEmblem._dt(lab, w, h, func(v: int) -> bool: return v != f, true)
		var core: PackedByteArray = PackedByteArray()
		core.resize(w * h)
		for i in w * h:
			core[i] = 1 if d1[i] > r3 else 0
		var d2: PackedInt32Array = TokenEmblem._dt(core, w, h, func(v: int) -> bool: return v == 1, false)
		for i in w * h:
			if lab[i] == f and d2[i] > r3 + 1:
				out[i] = 1
	return out


## Gives each marked pixel the filament most of its unmarked neighbours inside the token have (repeats inwards).
## Returns the new labels (packed arrays are passed as values).
static func _give_to_neighbours(lab_in: PackedByteArray, marked_in: PackedByteArray, w: int, h: int) -> PackedByteArray:
	var lab: PackedByteArray = lab_in.duplicate()
	var marked: PackedByteArray = marked_in.duplicate()
	for _sweep in 8:
		var left: int = 0
		var next: PackedByteArray = lab.duplicate()
		var was: PackedByteArray = marked.duplicate()   # votes read the state before this sweep
		for y in h:
			for x in w:
				var i: int = y * w + x
				if marked[i] == 0:
					continue
				var votes: Dictionary = {}
				for dy in range(-1, 2):
					for dx in range(-1, 2):
						var nx: int = x + dx
						var ny: int = y + dy
						if nx < 0 or ny < 0 or nx >= w or ny >= h:
							continue
						var j: int = ny * w + nx
						if was[j] == 1 or lab[j] == 0:
							continue
						votes[lab[j]] = int(votes.get(lab[j], 0)) + 1
				if votes.is_empty():
					left += 1
					continue
				var best: int = -1
				for v: int in votes:
					if best < 0 or int(votes[v]) > int(votes[best]):
						best = v
				next[i] = best
				marked[i] = 0
		lab = next
		if left == 0:
			break
	return lab


## The picture: one colour per filament (`colours` = {1..4: Color}), outside transparent; with `mark`, pixels whose
## filament changed in printing are drawn in MARK_COLOUR.
static func image(labels: PackedByteArray, w: int, h: int, colours: Dictionary, changed: PackedByteArray = PackedByteArray(),
		mark: bool = false) -> Image:
	var data: PackedByteArray = PackedByteArray()
	data.resize(w * h * 4)
	var table: Array = []
	for f in MAX_FIL + 1:
		var c: Color = Color(0, 0, 0, 0) if f == 0 else colours.get(f, Color.MAGENTA)
		table.append(PackedByteArray([c.r8, c.g8, c.b8, c.a8]))
	var hl: PackedByteArray = PackedByteArray([0, 200, 255, 255])
	for i in w * h:
		var px: PackedByteArray = table[labels[i]]
		if mark and changed.size() == w * h and changed[i] == 1:
			px = hl
		data[i * 4] = px[0]
		data[i * 4 + 1] = px[1]
		data[i * 4 + 2] = px[2]
		data[i * 4 + 3] = px[3]
	return Image.create_from_data(w, h, false, Image.FORMAT_RGBA8, data)


## Everything in one go (for a worker thread): {"printed": Image, "marked": Image, "size_mm": Vector2, "changed": int}.
static func render(flat: Dictionary, outline: PackedVector2Array, px_mm: float, colours: Dictionary) -> Dictionary:
	var r: Dictionary = rasterize(flat, outline, px_mm)
	var sim: Dictionary = simulate(r)
	var n: int = 0
	for v: int in (sim["changed"] as PackedByteArray):
		n += v
	return {"printed": image(sim["labels"], r["w"], r["h"], colours),
			"marked": image(sim["labels"], r["w"], r["h"], colours, sim["changed"], true),
			"size_mm": Vector2(r["w"], r["h"]) * px_mm, "origin": r["origin"], "changed": n}
