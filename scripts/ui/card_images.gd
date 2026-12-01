class_name CardImages
extends RefCounted
## Optional picture for each card. The file is named after the card id (TU102.png, TS114a.jpg ...).
## Pictures are looked up in user://card_images first, then in res://card_images.
## While running from the Godot editor new pictures are saved into res://card_images so they live in
## the project; in an exported game they go to user://card_images.

const EXTENSIONS := ["png", "jpg", "jpeg", "webp"]
const RES_DIR := "res://card_images"
const USER_DIR := "user://card_images"
const MAX_SIDE := 1024
const THUMB_WIDTH := 440                # card tiles use a smaller copy so many pictures stay cheap

static var _cache: Dictionary = {}      # card id -> Texture2D (or null: looked, nothing found)
static var _thumbs: Dictionary = {}     # card id -> small Texture2D (or null)
static var _index: Dictionary = {}      # card id -> picture path, from one scan of both folders (see _scan)
static var _indexed: bool = false
static var _jobs: Dictionary = {}       # card id -> [WorkerThreadPool task id, {"img": Image}] (thumbnails being made)
static var _waiting: Dictionary = {}    # card id -> [Callable] to call with the thumbnail when it is ready
static var _generation: int = 0         # goes up on every forget: a thumbnail started before it is not kept


static func save_dir() -> String:
	return RES_DIR if OS.has_feature("editor") else USER_DIR


static func _candidates(id: String) -> Array:
	var out: Array = []
	for dir in [USER_DIR, RES_DIR]:
		for ext in EXTENSIONS:
			out.append("%s/%s.%s" % [dir, id, ext])
	return out


## Lists both picture folders once (700 cards x 8 file checks each was slow). user:// wins over res://, and the
## extensions keep the order of EXTENSIONS, like _candidates. An exported game lists "TU102.png.import" in res://.
static func _scan() -> void:
	_index.clear()
	_indexed = true
	for dir: String in [RES_DIR, USER_DIR]:            # user:// second so it overwrites
		if not DirAccess.dir_exists_absolute(dir):
			continue
		var found: Dictionary = {}                     # id -> [extension rank, path]
		for f: String in DirAccess.get_files_at(dir):
			var name: String = f.trim_suffix(".import").trim_suffix(".remap")
			var rank: int = EXTENSIONS.find(name.get_extension().to_lower())
			if rank < 0:
				continue
			var id: String = name.get_basename()
			if not found.has(id) or int(found[id][0]) > rank:
				found[id] = [rank, "%s/%s" % [dir, name]]
		for id: String in found:
			_index[id] = found[id][1]


static func find_path(id: String) -> String:
	if not _indexed:
		_scan()
	return str(_index.get(id, ""))


## How many cards have a picture file (either folder).
static func picture_count() -> int:
	if not _indexed:
		_scan()
	return _index.size()


static func has_image(id: String) -> bool:
	return find_path(id) != ""


static func get_texture(id: String) -> Texture2D:
	if _cache.has(id):
		return _cache[id]
	var tex: Texture2D = null
	var path: String = find_path(id)
	if path != "":
		tex = _load(path)
	_cache[id] = tex
	return tex


## Small version of the picture for the card tiles (made at once, on this thread).
static func get_thumbnail(id: String) -> Texture2D:
	if _thumbs.has(id):
		return _thumbs[id]
	var path: String = find_path(id)
	var thumb: Texture2D = null
	if path != "":
		var img: Image = _thumb_image(path)
		if img != null:
			thumb = ImageTexture.create_from_image(img)
		else:
			thumb = get_texture(id)
	_thumbs[id] = thumb
	return thumb


## Calls `done(texture or null)` with the card's thumbnail: at once when it is known, else when a worker thread has
## read and shrunk the file (several cards' pictures are made side by side; the tiles show the placeholder until then).
## Returns true when `done` was already called.
static func request_thumbnail(id: String, done: Callable) -> bool:
	if _thumbs.has(id):
		done.call(_thumbs[id])
		return true
	var path: String = find_path(id)
	if path == "" or not FileAccess.file_exists(path):   # no picture, or an exported res:// one: no thread needed
		done.call(get_thumbnail(id))
		return true
	if not _waiting.has(id):
		_waiting[id] = []
	(_waiting[id] as Array).append(done)
	if not _jobs.has(id):
		var out: Dictionary = {}
		var task: int = WorkerThreadPool.add_task(func() -> void: out["img"] = CardImages._thumb_image(path), false, "card thumbnail")
		_jobs[id] = [task, out, _generation]
		var tree: SceneTree = Engine.get_main_loop() as SceneTree
		if not tree.process_frame.is_connected(CardImages._collect):
			tree.process_frame.connect(CardImages._collect)
	return false


## Each frame: hands the finished thumbnails to whoever asked (main thread: textures are made here).
static func _collect() -> void:
	for id: String in _jobs.keys():
		var job: Array = _jobs[id]
		if not WorkerThreadPool.is_task_completed(int(job[0])):
			continue
		WorkerThreadPool.wait_for_task_completion(int(job[0]))
		_jobs.erase(id)
		var callbacks: Array = _waiting.get(id, [])
		_waiting.erase(id)
		if int(job[2]) != _generation:                 # pictures were reloaded meanwhile: read the file again
			for cb: Callable in callbacks:
				if cb.is_valid():
					request_thumbnail(id, cb)
			continue
		var img: Image = (job[1] as Dictionary).get("img") as Image
		var tex: Texture2D = ImageTexture.create_from_image(img) if img != null else null
		_thumbs[id] = tex
		for cb: Callable in callbacks:
			if cb.is_valid():
				cb.call(tex)
	if _jobs.is_empty():
		var tree: SceneTree = Engine.get_main_loop() as SceneTree
		if tree.process_frame.is_connected(CardImages._collect):
			tree.process_frame.disconnect(CardImages._collect)


## Reads a picture file and shrinks it to THUMB_WIDTH (safe on a worker thread). Null if it is not a plain file.
static func _thumb_image(path: String) -> Image:
	if not FileAccess.file_exists(path):
		return null
	var img: Image = Image.load_from_file(path)
	if img == null or img.is_empty():
		return null
	if img.is_compressed():
		img.decompress()
	if img.get_width() > THUMB_WIDTH:
		var k: float = float(THUMB_WIDTH) / float(img.get_width())
		img.resize(THUMB_WIDTH, maxi(int(img.get_height() * k), 1), Image.INTERPOLATE_BILINEAR)
	return img


static func _load(path: String) -> Texture2D:
	if FileAccess.file_exists(path):
		var img: Image = Image.load_from_file(path)       # works for imported and not-yet-imported files
		if img != null and not img.is_empty():
			return ImageTexture.create_from_image(img)
		return null
	if ResourceLoader.exists(path):                       # exported game: only the imported version exists
		var res = load(path)
		if res is Texture2D:
			return res
	return null


## Copies any image file onto a card (re-saved as PNG, shrunk to MAX_SIDE). Returns an Error code.
static func set_image(id: String, source_path: String) -> Error:
	var img: Image = Image.load_from_file(source_path)
	if img == null or img.is_empty():
		return ERR_FILE_UNRECOGNIZED
	var longest: int = maxi(img.get_width(), img.get_height())
	if longest > MAX_SIDE:
		var f: float = float(MAX_SIDE) / float(longest)
		img.resize(maxi(int(img.get_width() * f), 1), maxi(int(img.get_height() * f), 1), Image.INTERPOLATE_LANCZOS)
	clear_image(id)
	var dir: String = save_dir()
	DirAccess.make_dir_recursive_absolute(dir)
	var err: Error = img.save_png("%s/%s.png" % [dir, id])
	_forget(id)
	return err


## Makes an image the card's picture (ModelView.render_picture: "Render picture" in the card window), saved as
## PNG like set_image. Returns an Error code.
static func set_image_data(id: String, img: Image) -> Error:
	if img == null or img.is_empty():
		return ERR_INVALID_DATA
	clear_image(id)
	var dir: String = save_dir()
	DirAccess.make_dir_recursive_absolute(dir)
	var err: Error = img.save_png("%s/%s.png" % [dir, id])
	_forget(id)
	return err


## Removes the picture (every extension, in both folders).
static func clear_image(id: String) -> void:
	for p in _candidates(id):
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)
		if FileAccess.file_exists(p + ".import"):
			DirAccess.remove_absolute(p + ".import")
	_forget(id)


## Forgets every loaded picture and lists the folders again (after importing pictures, DataTransfer.import_images,
## and the Cards tab's "Reload pictures": files added, changed or removed outside the program are picked up).
static func forget_all() -> void:
	_cache.clear()
	_thumbs.clear()
	_indexed = false
	_generation += 1


static func _forget(id: String) -> void:
	_cache.erase(id)
	_thumbs.erase(id)
	_indexed = false
	_generation += 1
