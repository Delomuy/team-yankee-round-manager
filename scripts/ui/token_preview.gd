class_name TokenPreview
extends Control
## One 3D-printable token (TokenDesigns) as it will be printed, used by TokenPrintDialog: drawn from the same
## triangles as the files (TokenMesh.flat of the design built with the window's settings) at a fixed `px_per_mm`,
## so tokens keep their real sizes against each other, in the filament colours chosen in the window. The exact
## drawing shows at once; a WorkerThreadPool task then replaces it with TokenRaster's simulation of the nozzle
## (parts too thin to print removed or widened). A click emits `clicked` (the window opens TokenViewDialog).

signal clicked

const BASE_COLOUR := TokenEmblem.BACKGROUND_COLOUR   # red background, white text (the window can change both)
const MARK_COLOUR := TokenEmblem.TEXT_COLOUR
const EDGE_COLOUR := Color(0.45, 0.42, 0.38)
const RASTER_MM := 0.08             # mm per pixel of the simulated picture on the card

var px_per_mm: float = 4.0
var design: Dictionary = {}        # what is shown (TokenDesigns.design result)
var colours: Dictionary = {}       # filament -> Color
var _layers: Array = []            # exact drawing until the simulation is ready: [[corner triples, Color]]
var _outline: PackedVector2Array = PackedVector2Array()
var _tex: Texture2D
var _tex_origin: Vector2 = Vector2.ZERO
var _tex_size: Vector2 = Vector2.ZERO
var _generation: int = 0
var _tasks: Array[int] = []        # WorkerThreadPool tasks, waited for once done (Godot wants every task waited)


func _init(side: float = 150.0) -> void:
	custom_minimum_size = Vector2(side, side)
	mouse_filter = Control.MOUSE_FILTER_STOP
	mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	tooltip_text = Lang.t("Click to see it large")


## Default filament colours: 1 = background, 2 = text, 3 / 4 from the design's emblem.
static func default_colours(d: Dictionary = {}) -> Dictionary:
	var out: Dictionary = {1: BASE_COLOUR, 2: MARK_COLOUR, 3: Color(0.1, 0.1, 0.1), 4: Color(0.95, 0.75, 0.1)}
	out.merge(d.get("filament_colours", {}), true)
	return out


## Shows the token `id` built at `scale` with `extra` (the Leader's emblem), like TokenDesigns.design.
func show_token(id: String, extra: Dictionary = {}, scale: float = 1.0, fil_colours: Dictionary = {}) -> void:
	var d: Dictionary = TokenDesigns.design(id, scale, extra)
	show_design(d, fil_colours if not fil_colours.is_empty() else default_colours(d))


## Shows a design in the given filament colours: the exact drawing now, the printed look when the thread is done.
func show_design(d: Dictionary, fil_colours: Dictionary) -> void:
	design = d
	colours = fil_colours
	var flat: Dictionary = TokenMesh.flat(d)
	_layers = [[flat["base"], colours.get(1, BASE_COLOUR)]]
	for f: int in flat["layers"]:
		_layers.append([flat["layers"][f], colours.get(f, MARK_COLOUR)])
	_outline = d["outline"]
	_tex = null
	_generation += 1
	var gen: int = _generation
	var outline: PackedVector2Array = _outline
	var cols: Dictionary = colours.duplicate()
	_tasks.append(WorkerThreadPool.add_task(func() -> void:
		var res: Dictionary = TokenRaster.render(flat, outline, RASTER_MM, cols)
		_raster_done.call_deferred(gen, res)))
	queue_redraw()


func _raster_done(gen: int, res: Dictionary) -> void:
	_reap(false)
	if gen != _generation:
		return
	_tex = ImageTexture.create_from_image(res["printed"])
	_tex_origin = res["origin"]
	_tex_size = res["size_mm"]
	queue_redraw()


## The token's width x height in mm.
func size_mm() -> Vector2:
	if _outline.is_empty():
		return Vector2.ZERO
	var lo: Vector2 = Vector2(INF, INF)
	var hi: Vector2 = Vector2(-INF, -INF)
	for p: Vector2 in _outline:
		lo = Vector2(minf(lo.x, p.x), minf(lo.y, p.y))
		hi = Vector2(maxf(hi.x, p.x), maxf(hi.y, p.y))
	return hi - lo


## True once the simulated picture is shown (smoke test).
func is_ready() -> bool:
	return _tex != null


func _exit_tree() -> void:
	_reap(true)


## Waits for the finished tasks (all of them with ll).
func _reap(all: bool) -> void:
	for t: int in _tasks.duplicate():
		if all or WorkerThreadPool.is_task_completed(t):
			WorkerThreadPool.wait_for_task_completion(t)
			_tasks.erase(t)


func _gui_input(event: InputEvent) -> void:
	if event is InputEventMouseButton and (event as InputEventMouseButton).pressed \
			and (event as InputEventMouseButton).button_index == MOUSE_BUTTON_LEFT:
		clicked.emit()
		accept_event()


func _draw() -> void:
	if _outline.is_empty():
		return
	var mid: Vector2 = size * 0.5
	var k: float = px_per_mm
	if _tex != null:
		draw_texture_rect(_tex, Rect2(mid + _tex_origin * k, _tex_size * k), false)
	else:
		var ci: RID = get_canvas_item()
		for pair: Array in _layers:
			var tris: PackedVector2Array = pair[0]
			if tris.is_empty():
				continue
			var pts: PackedVector2Array = PackedVector2Array()
			var idx: PackedInt32Array = PackedInt32Array()
			var cols: PackedColorArray = PackedColorArray()
			for i in tris.size():
				pts.append(mid + tris[i] * k)
				idx.append(i)
				cols.append(pair[1])
			RenderingServer.canvas_item_add_triangle_array(ci, idx, pts, cols)
	var ring: PackedVector2Array = PackedVector2Array()
	for p: Vector2 in _outline:
		ring.append(mid + p * k)
	ring.append(ring[0])
	draw_polyline(ring, EDGE_COLOUR, 1.2, true)
