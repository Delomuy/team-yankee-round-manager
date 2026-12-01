class_name ModelIcons
extends RefCounted
## The configurable icon of a model in the Battle tab. Pictures live in the model_icons folder and are named after a
## card id ("TU102.png": every model of that card) or a type letter ("I.png": every infantry model without a card
## icon). Looked up in user://model_icons first, then res://model_icons. Between the card picture and the type letter
## comes the fowlist.com silhouette named for the card in model_icons/fowlist/card_icons.json (tools/fetch_icons.py).
## No picture = a drawn symbol (ModelSymbol).

const EXTENSIONS := ["png", "jpg", "jpeg", "webp", "svg"]
const RES_DIR := "res://model_icons"
const USER_DIR := "user://model_icons"
const FOWLIST_DIR := "fowlist"
const MAP_FILE := "card_icons.json"
const MAX_SIDE := 128

static var _cache: Dictionary = {}       # key -> Texture2D (or null: looked, nothing found)
static var _site_map: Dictionary = {}    # card id -> file name in model_icons/fowlist/
static var _map_loaded: bool = false


static func save_dir() -> String:
	return RES_DIR if OS.has_feature("editor") else USER_DIR


static func _candidates(key: String) -> Array:
	var out: Array = []
	for dir in [USER_DIR, RES_DIR]:
		for ext in EXTENSIONS:
			out.append("%s/%s.%s" % [dir, key, ext])
	return out


static func _texture(key: String) -> Texture2D:
	if _cache.has(key):
		return _cache[key]
	var tex: Texture2D = null
	for p in _candidates(key):
		tex = _load(p)
		if tex != null:
			break
	_cache[key] = tex
	return tex


## A picture file as a texture; SVGs are drawn at MAX_SIDE so they stay sharp. null if missing or unreadable.
static func _load(p: String) -> Texture2D:
	if FileAccess.file_exists(p):
		var img: Image = PrintAssets.load_svg(p, MAX_SIDE) if p.get_extension().to_lower() == "svg" \
				else Image.load_from_file(p)
		if img != null and not img.is_empty():
			return ImageTexture.create_from_image(img)
	elif ResourceLoader.exists(p):
		var res: Resource = load(p)
		if res is Texture2D:
			return res
	return null


static func _load_map() -> void:
	if _map_loaded:
		return
	_map_loaded = true
	_site_map = {}
	for dir in [RES_DIR, USER_DIR]:       # user:// last, so a map there wins
		var path: String = "%s/%s/%s" % [dir, FOWLIST_DIR, MAP_FILE]
		if not FileAccess.file_exists(path):
			continue
		var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(path))
		if data is Dictionary and (data as Dictionary).get("icons") is Dictionary:
			var icons: Dictionary = (data as Dictionary)["icons"]
			for id: Variant in icons:
				_site_map[String(id)] = String(icons[id])


## The fowlist.com silhouette of a card (tools/fetch_icons.py), or null.
static func site_icon(card_id: String) -> Texture2D:
	_load_map()
	if not _site_map.has(card_id):
		return null
	var key: String = "%s/%s" % [FOWLIST_DIR, _site_map[card_id]]
	if _cache.has(key):
		return _cache[key]
	var tex: Texture2D = null
	for dir in [USER_DIR, RES_DIR]:
		tex = _load("%s/%s" % [dir, key])
		if tex != null:
			break
	_cache[key] = tex
	return tex


## The icon for a model: the card's own picture, else its fowlist.com silhouette, else the picture of its type
## letter, else null.
static func get_icon(card_id: String, letter: String) -> Texture2D:
	var tex: Texture2D = _texture(card_id)
	if tex == null:
		tex = site_icon(card_id)
	if tex == null and letter != "":
		tex = _texture(letter)
	return tex


## Most pictures in a formation's strip.
const STRIP_MAX := 3


## The pictures that show what a formation is: its HQ, then the first card of each compulsory slot, one picture per
## kind of unit (the first word of the unit type: Tank, Infantry ...), each followed by its transport (the BMP of a BMP
## battalion, which tells it from a BTR-60 battalion whose infantry looks the same). At most STRIP_MAX.
static func formation_textures(f: FormationData) -> Array:
	var cards: PackedStringArray = [f.hq]
	for s in f.slots:
		if bool(s["compulsory"]) and not (s["units"] as PackedStringArray).is_empty():
			cards.append(String((s["units"] as PackedStringArray)[0]))
	var ids: PackedStringArray = []
	var kinds: PackedStringArray = []
	for id in cards:
		var u: UnitData = UnitDatabase.get_unit(StringName(id)) if id != "" else null
		if u == null:
			continue
		var kind: String = u.unit_type.strip_edges().get_slice(" ", 0).to_lower()
		if not kinds.has(kind):
			kinds.append(kind)
			ids.append(id)
		var g: GroundUnitData = u as GroundUnitData
		if g != null:
			var ride: String = String(g.transport_ids[0]) if not g.transport_ids.is_empty() else String(g.transport_id)
			if ride != "" and not ids.has(ride):
				ids.append(ride)
	var out: Array = []
	for id in ids:
		var tex: Texture2D = get_icon(id, "")
		if tex != null and not out.has(tex):
			out.append(tex)
		if out.size() >= STRIP_MAX:
			break
	return out


## The formation's pictures side by side, `height` px high (each at most twice as wide), or null when none of its
## cards has a picture. Used in formation drop-downs and on formation cards to tell formations apart. `light` paints
## every picture white (for the dark brown drop-down buttons and their dark lists).
## `min_width` pads the strip on the right so the names after it line up in a list.
static func formation_strip(f: FormationData, height: int, light: bool = false, min_width: int = 0) -> Texture2D:
	if f == null:
		return null
	var texs: Array = formation_textures(f)
	if texs.is_empty():
		return null
	var key: String = "strip|%d|%s|%d" % [height, light, min_width]
	for t: Texture2D in texs:
		key += "|%d" % t.get_instance_id()
	if _cache.has(key):
		return _cache[key]
	var gap: int = maxi(height / 5, 2)
	var parts: Array = []
	var width: int = 0
	for t: Texture2D in texs:
		var img: Image = t.get_image()
		if img == null or img.is_empty():
			continue
		img = img.duplicate()
		if img.is_compressed():
			img.decompress()
		img.convert(Image.FORMAT_RGBA8)
		var k: float = minf(float(height) / img.get_height(), float(height * 2) / img.get_width())
		img.resize(maxi(int(img.get_width() * k), 1), maxi(int(img.get_height() * k), 1), Image.INTERPOLATE_LANCZOS)
		parts.append(img)
		width += img.get_width() + (gap if parts.size() > 1 else 0)
	if parts.is_empty():
		return null
	var strip: Image = Image.create_empty(maxi(width, min_width), height, false, Image.FORMAT_RGBA8)
	var x: int = 0
	for img: Image in parts:
		strip.blend_rect(img, Rect2i(Vector2i.ZERO, img.get_size()), Vector2i(x, (height - img.get_height()) / 2))
		x += img.get_width() + gap
	if light:
		for py in strip.get_height():
			for px in strip.get_width():
				var c: Color = strip.get_pixel(px, py)
				if c.a > 0.0:
					strip.set_pixel(px, py, Color(1, 1, 1, c.a))
	var tex: Texture2D = ImageTexture.create_from_image(strip)
	_cache[key] = tex
	return tex


static func has_icon(key: String) -> bool:
	return _texture(key) != null


## Copies (and shrinks) a picture into the icon folder under `key` (a card id or a type letter).
static func set_icon(key: String, source_path: String) -> Error:
	var img: Image = Image.load_from_file(source_path)
	if img == null or img.is_empty():
		return ERR_FILE_CANT_READ
	var longest: int = maxi(img.get_width(), img.get_height())
	if longest > MAX_SIDE:
		var f: float = float(MAX_SIDE) / float(longest)
		img.resize(maxi(int(img.get_width() * f), 1), maxi(int(img.get_height() * f), 1), Image.INTERPOLATE_LANCZOS)
	clear_icon(key)
	DirAccess.make_dir_recursive_absolute(save_dir())
	var err: Error = img.save_png("%s/%s.png" % [save_dir(), key])
	_cache.erase(key)
	return err


static func clear_icon(key: String) -> void:
	for p in _candidates(key):
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)
		if FileAccess.file_exists(p + ".import"):
			DirAccess.remove_absolute(p + ".import")
	_cache.erase(key)
