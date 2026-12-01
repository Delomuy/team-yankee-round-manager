class_name PrintAssets
extends RefCounted
## Nation flags and emblems for the printed cards (CardFace, CardPrint). Stored in the assets folder:
##   assets/flags/<prefix>.png                 the flag behind the card (one per nation)
##   assets/emblems/<prefix>/<name>.png         emblems beside the card name (any number per nation, e.g. the US
##                                              army star and the navy emblem)
## Files put there by hand may also sit straight in assets/flags/ or assets/emblems/, named after the nation (its
## name "Israeli", shown name, or prefix "israel"; case, spaces, "-" and "_" do not matter): such an emblem is
## listed under its file name. Any of EXTENSIONS, SVG included: SVG files are drawn at SVG_SIDE pixels.
##   assets/emblems/emblem_choices.json         {"default": {nation: emblem name}, "cards": {card id: emblem name},
##                                              "pictures": {card id: {scale, x, y}}} (picture place on printed cards)
## Run from the Godot editor the files go into res://assets; in an exported program into user://assets, which is
## looked at first. Pictures are re-saved as PNG (at most MAX_SIDE pixels); SVG files are drawn at SVG_SIDE pixels
## and kept as PNG too. UI: FlagsEmblemsDialog, and the
## "Emblem when printed" drop-down in the card window (CardBrowser).

const RES_DIR := "res://assets"
const USER_DIR := "user://assets"
const MAX_SIDE := 1600
## An SVG emblem or flag is drawn this big (longest side, pixels): when it is added (then kept as PNG) or when an
## SVG put in the folder by hand is read.
const SVG_SIDE := 1200
const CHOICES_FILE := "emblems/emblem_choices.json"
const EXTENSIONS := ["png", "jpg", "jpeg", "webp", "svg"]

static var _cache: Dictionary = {}          # path -> Texture2D or null
static var _choices: Dictionary = {}
static var _choices_loaded: bool = false
## When set, everything is read from and written to this one folder (the smoke test).
static var dir_override: String = ""


static func _dirs() -> Array:
	if dir_override != "":
		return [dir_override]
	return [USER_DIR, RES_DIR]


static func save_dir() -> String:
	if dir_override != "":
		return dir_override
	return RES_DIR if OS.has_feature("editor") else USER_DIR


static func _prefix(nation: String) -> String:
	return UnitDatabase.prefix_of(nation)


# ------------------------------------------------------------------ flags

static func flag_path(nation: String) -> String:
	for d: String in _dirs():
		var p: String = _find_image(d.path_join("flags").path_join(_prefix(nation)))
		if p != "":
			return p
	for d: String in _dirs():                       # put there by hand, named after the nation
		for base: String in _named_after(d.path_join("flags"), nation):
			var p: String = _find_image(d.path_join("flags").path_join(base))
			if p != "":
				return p
	return ""


static func flag_texture(nation: String) -> Texture2D:
	return _texture(flag_path(nation))


## Copies any picture file as the nation's flag. Returns "" or the error text.
static func set_flag(nation: String, source: String) -> String:
	clear_flag(nation)
	return _store(source, save_dir().path_join("flags").path_join(_prefix(nation) + ".png"))


static func clear_flag(nation: String) -> void:
	for d: String in _dirs():
		_remove_image(d.path_join("flags").path_join(_prefix(nation)))
		for base: String in _named_after(d.path_join("flags"), nation):
			_remove_image(d.path_join("flags").path_join(base))


## The picture files straight in `dir` named after `nation` (its name, shown name or prefix; case, spaces, "-" and
## "_" ignored), as names without extension.
static func _named_after(dir: String, nation: String) -> PackedStringArray:
	var out: PackedStringArray = []
	if not DirAccess.dir_exists_absolute(dir):
		return out
	var keys: Array = [_norm(nation), _norm(_prefix(nation)), _norm(RulesDB.nation_label(nation)), _norm(NationDB.label(nation))]
	for file in DirAccess.get_files_at(dir):
		var name: String = file.trim_suffix(".import").trim_suffix(".remap")
		if EXTENSIONS.has(name.get_extension().to_lower()) and keys.has(_norm(name.get_basename())) and not out.has(name.get_basename()):
			out.append(name.get_basename())
	return out


static func _norm(s: String) -> String:
	return s.to_lower().replace(" ", "").replace("-", "").replace("_", "")


# ------------------------------------------------------------------ emblems

## The emblem names of a nation, sorted (the file names without extension).
static func emblems(nation: String) -> PackedStringArray:
	var seen: Dictionary = {}
	for d: String in _dirs():
		for base: String in _named_after(d.path_join("emblems"), nation):     # put there by hand
			seen[base] = true
		var dir: String = d.path_join("emblems").path_join(_prefix(nation))
		if not DirAccess.dir_exists_absolute(dir):
			continue
		for file in DirAccess.get_files_at(dir):
			var name: String = file.trim_suffix(".import").trim_suffix(".remap")
			if EXTENSIONS.has(name.get_extension().to_lower()):
				seen[name.get_basename()] = true
	var out: PackedStringArray = PackedStringArray(seen.keys())
	out.sort()
	return out


static func emblem_texture(nation: String, emblem: String) -> Texture2D:
	if emblem == "":
		return null
	for d: String in _dirs():
		var p: String = _find_image(d.path_join("emblems").path_join(_prefix(nation)).path_join(emblem))
		if p != "":
			return _texture(p)
	for d: String in _dirs():                       # put there by hand, named after the nation
		if _named_after(d.path_join("emblems"), nation).has(emblem):
			var p: String = _find_image(d.path_join("emblems").path_join(emblem))
			if p != "":
				return _texture(p)
	return null


## Adds a picture file as an emblem of the nation. The name is the file name (made unique). Returns
## {"name", "error"}.
static func add_emblem(nation: String, source: String, emblem: String = "") -> Dictionary:
	var base: String = safe_name(emblem if emblem != "" else source.get_file().get_basename())
	var taken: PackedStringArray = emblems(nation)
	var name: String = base
	var n: int = 2
	while taken.has(name):
		name = "%s-%d" % [base, n]
		n += 1
	var err: String = _store(source, save_dir().path_join("emblems").path_join(_prefix(nation)).path_join(name + ".png"))
	return {"name": name if err == "" else "", "error": err}


static func remove_emblem(nation: String, emblem: String) -> void:
	for d: String in _dirs():
		_remove_image(d.path_join("emblems").path_join(_prefix(nation)).path_join(emblem))
		if _named_after(d.path_join("emblems"), nation).has(emblem):
			_remove_image(d.path_join("emblems").path_join(emblem))
	_ensure_choices()
	var defaults: Dictionary = _choices["default"]
	if str(defaults.get(nation, "")) == emblem:
		defaults.erase(nation)
	var cards: Dictionary = _choices["cards"]
	for id in cards.keys():
		if str(cards[id]) == emblem:
			var u: UnitData = UnitDatabase.get_unit(StringName(str(id)))
			if u == null or u.nation == nation:
				cards.erase(id)
	_save_choices()


## The nation's default emblem: the one picked as default, else the first one, else "".
static func default_emblem(nation: String) -> String:
	_ensure_choices()
	var all: PackedStringArray = emblems(nation)
	var chosen: String = str((_choices["default"] as Dictionary).get(nation, ""))
	if all.has(chosen):
		return chosen
	return all[0] if not all.is_empty() else ""


static func set_default_emblem(nation: String, emblem: String) -> void:
	_ensure_choices()
	if emblem == "":
		(_choices["default"] as Dictionary).erase(nation)
	else:
		(_choices["default"] as Dictionary)[nation] = emblem
	_save_choices()


## The emblem picked for one card ("" = the nation's default).
static func card_choice(card_id: String) -> String:
	_ensure_choices()
	return str((_choices["cards"] as Dictionary).get(card_id, ""))


static func set_card_choice(card_id: String, emblem: String) -> void:
	_ensure_choices()
	if emblem == "":
		(_choices["cards"] as Dictionary).erase(card_id)
	else:
		(_choices["cards"] as Dictionary)[card_id] = emblem
	_save_choices()


## The nation's default emblem as a picture, or null (used across the interface: title bars, card window ...).
static func nation_emblem(nation: String) -> Texture2D:
	return emblem_texture(nation, default_emblem(nation)) if nation != "" else null


## The nation's default emblem shrunk to at most `px` pixels (for drop-down entries and small title strips, where a
## big texture would be drawn at its full size or look jagged), or null. Kept per nation and size.
static func emblem_icon(nation: String, px: int) -> Texture2D:
	var key: String = "icon|%s|%d|%s" % [nation, px, default_emblem(nation)]
	if _cache.has(key):
		return _cache[key]
	var tex: Texture2D = null
	var full: Texture2D = nation_emblem(nation)
	if full != null:
		var img: Image = full.get_image()
		if img != null and not img.is_empty():
			if img.is_compressed():
				img.decompress()
			var k: float = float(px) / float(maxi(img.get_width(), img.get_height()))
			if k < 1.0:
				img.resize(maxi(int(img.get_width() * k), 1), maxi(int(img.get_height() * k), 1), Image.INTERPOLATE_LANCZOS)
			tex = ImageTexture.create_from_image(img)
	_cache[key] = tex
	return tex


## The HQ emblem (white laurel + "HQ" on transparent), shown right of the name on HQ cards (UnitData.is_hq), with
## the nation's emblem on the left: card tiles, the card window and printed cards. File assets/hq_emblem.png
## (user://assets first, like the other pictures). Null when missing.
static func hq_emblem() -> Texture2D:
	for d: String in _dirs():
		var p: String = _find_image(d.path_join("hq_emblem"))
		if p != "":
			return _texture(p)
	return null


## The HQ emblem shrunk to at most `px` pixels, or null. Cached per size.
static func hq_icon(px: int) -> Texture2D:
	var key: String = "hq_icon|%d" % px
	if _cache.has(key):
		return _cache[key]
	var tex: Texture2D = null
	var full: Texture2D = hq_emblem()
	if full != null:
		var img: Image = full.get_image()
		if img != null and not img.is_empty():
			if img.is_compressed():
				img.decompress()
			var k: float = float(px) / float(maxi(img.get_width(), img.get_height()))
			if k < 1.0:
				img.resize(maxi(int(img.get_width() * k), 1), maxi(int(img.get_height() * k), 1), Image.INTERPOLATE_LANCZOS)
			tex = ImageTexture.create_from_image(img)
	_cache[key] = tex
	return tex


## The emblem printed on a card: its own choice if that emblem still exists, else the nation's default.
static func emblem_for(u: UnitData) -> String:
	var own: String = card_choice(String(u.id))
	if own != "" and emblems(u.nation).has(own):
		return own
	return default_emblem(u.nation)


## How the picture sits on a card's printed front: {"scale": 1 = default size, "x", "y": shift in card pixels
## (10 per mm)}. Set in CardReviewDialog.
static func picture_layout(card_id: String) -> Dictionary:
	_ensure_choices()
	var d: Variant = (_choices["pictures"] as Dictionary).get(card_id)
	if typeof(d) != TYPE_DICTIONARY:
		return {"scale": 1.0, "x": 0.0, "y": 0.0}
	return {"scale": float(d.get("scale", 1.0)), "x": float(d.get("x", 0.0)), "y": float(d.get("y", 0.0))}


## Stores a card's picture size and shift (the default 1, 0, 0 removes the entry).
static func set_picture_layout(card_id: String, scale: float, x: float, y: float) -> void:
	_ensure_choices()
	var pics: Dictionary = _choices["pictures"]
	if is_equal_approx(scale, 1.0) and is_zero_approx(x) and is_zero_approx(y):
		pics.erase(card_id)
	else:
		pics[card_id] = {"scale": snappedf(scale, 0.01), "x": roundf(x), "y": roundf(y)}
	_save_choices()


## A name usable as a file name: letters, digits, "-" and "_" (others become "-").
static func safe_name(text: String) -> String:
	var out: String = ""
	for c in text.strip_edges():
		out += c if (c.is_valid_identifier() or c.is_valid_int() or c == "-") else "-"
	return out if out != "" else "emblem"


## An SVG file drawn as a picture whose longest side is `side` pixels (vector pictures have no size of their own that
## suits printing), or null when it cannot be read.
static func load_svg(path: String, side: int) -> Image:
	var data: PackedByteArray = FileAccess.get_file_as_bytes(path)
	if data.is_empty():
		return null
	var probe: Image = Image.new()
	if probe.load_svg_from_buffer(data, 1.0) != OK or probe.is_empty():
		return null
	var scale: float = float(side) / float(maxi(probe.get_width(), probe.get_height()))
	var img: Image = Image.new()
	if img.load_svg_from_buffer(data, scale) != OK or img.is_empty():
		return null
	return img


## Forgets loaded pictures and choices (after importing, or the smoke test).
static func forget_loaded() -> void:
	_cache.clear()
	_choices_loaded = false


# ------------------------------------------------------------------ files

static func _ensure_choices() -> void:
	if _choices_loaded:
		return
	_choices_loaded = true
	_choices = {"default": {}, "cards": {}, "pictures": {}}
	for d: String in _dirs():
		var p: String = d.path_join(CHOICES_FILE)
		if FileAccess.file_exists(p):
			var parsed: Variant = JSON.parse_string(FileAccess.get_file_as_string(p))
			if typeof(parsed) == TYPE_DICTIONARY:
				for k in ["default", "cards", "pictures"]:
					if typeof(parsed.get(k)) == TYPE_DICTIONARY:
						_choices[k] = parsed[k]
			return


static func _save_choices() -> void:
	var p: String = save_dir().path_join(CHOICES_FILE)
	DirAccess.make_dir_recursive_absolute(p.get_base_dir())
	var f: FileAccess = FileAccess.open(p, FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(_choices, "  ", true) + "\n")
		f.close()


## The picture file `base`.<ext> that exists (also only imported, in an exported program), or "".
static func _find_image(base: String) -> String:
	for ext in EXTENSIONS:
		var p: String = "%s.%s" % [base, ext]
		if FileAccess.file_exists(p) or ResourceLoader.exists(p):
			return p
	return ""


static func _remove_image(base: String) -> void:
	for ext in EXTENSIONS:
		var p: String = "%s.%s" % [base, ext]
		for q in [p, p + ".import"]:
			if FileAccess.file_exists(q):
				DirAccess.remove_absolute(q)
		_cache.erase(p)


static func _texture(path: String) -> Texture2D:
	if path == "":
		return null
	if _cache.has(path):
		return _cache[path]
	var tex: Texture2D = null
	if FileAccess.file_exists(path):
		var img: Image = load_svg(path, SVG_SIDE) if path.get_extension().to_lower() == "svg" else Image.load_from_file(path)
		if img != null and not img.is_empty():
			tex = ImageTexture.create_from_image(img)
	elif ResourceLoader.exists(path):
		tex = load(path) as Texture2D
	_cache[path] = tex
	return tex


static func _store(source: String, target: String) -> String:
	var img: Image = load_svg(source, SVG_SIDE) if source.get_extension().to_lower() == "svg" else Image.load_from_file(source)
	if img == null or img.is_empty():
		return Lang.t("%s is not a picture this program can read.") % source.get_file()
	var longest: int = maxi(img.get_width(), img.get_height())
	if longest > MAX_SIDE:
		var k: float = float(MAX_SIDE) / float(longest)
		img.resize(maxi(int(img.get_width() * k), 1), maxi(int(img.get_height() * k), 1), Image.INTERPOLATE_LANCZOS)
	DirAccess.make_dir_recursive_absolute(target.get_base_dir())
	var err: Error = img.save_png(target)
	_cache.erase(target)
	if err != OK:
		return Lang.t("Could not write %s (error %d)") % [target, err]
	return ""
