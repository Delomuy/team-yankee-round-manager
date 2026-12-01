class_name TokenViewDialog
extends AcceptDialog
## One token large, as it will be printed (TokenPrintDialog: click a token's picture). TokenRaster draws the design
## built with the window's settings on a fine grid and simulates the 0.4 mm nozzle; *Mark what the nozzle changes*
## shows in light blue the parts that print in another colour than drawn (too thin to print, or widened).

const RASTER_MM := 0.05            # 8 pixels across a 0.4 mm line; finer took seconds in GDScript
const SIDE := 620.0

var _pic: TextureRect
var _mark: CheckBox
var _info: Label
var _result: Dictionary = {}
var _task: int = -1


static func open(host: Node, title_text: String, design: Dictionary, colours: Dictionary) -> TokenViewDialog:
	var d: TokenViewDialog = TokenViewDialog.new()
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build(title_text, design, colours)
	d.popup_centered()
	UIUtil.settle_popup(d)
	return d


func _build(title_text: String, design: Dictionary, colours: Dictionary) -> void:
	title = title_text
	ok_button_text = Lang.t("Close")
	confirmed.connect(queue_free)
	canceled.connect(queue_free)
	var v: VBoxContainer = UIUtil.vbox(8)
	_pic = TextureRect.new()
	_pic.custom_minimum_size = Vector2(SIDE, SIDE)
	_pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	_pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	_pic.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR
	v.add_child(_pic)
	_mark = UIUtil.check("Mark what the nozzle changes")
	_mark.tooltip_text = "Light blue: parts drawn in one colour that print in another (too thin to print, or widened to the narrowest line the nozzle makes)"
	_mark.toggled.connect(func(_on: bool) -> void: _show())
	v.add_child(_mark)
	_info = UIUtil.wrap_label(UIUtil.label(Lang.t("Working out the printed look...")), SIDE)
	v.add_child(_info)
	add_child(v)
	var flat: Dictionary = TokenMesh.flat(design)
	var outline: PackedVector2Array = design["outline"]
	var cols: Dictionary = colours.duplicate()
	_task = WorkerThreadPool.add_task(func() -> void:
		var res: Dictionary = TokenRaster.render(flat, outline, RASTER_MM, cols)
		_done.call_deferred(res))


func _done(res: Dictionary) -> void:
	_result = res
	var mm: Vector2 = res["size_mm"]
	var changed_mm2: float = float(res["changed"]) * RASTER_MM * RASTER_MM
	_info.text = Lang.t("About %.0f x %.0f mm. As printed with a 0.4 mm nozzle (Bambu Studio's default walls): parts narrower than 0.1 mm are left out and parts narrower than 0.34 mm print 0.34 mm wide. Changed: %.2f mm2.") \
			% [mm.x, mm.y, changed_mm2]
	_show()


func _show() -> void:
	if _result.is_empty():
		return
	_pic.texture = ImageTexture.create_from_image(_result["marked"] if _mark.button_pressed else _result["printed"])


func _exit_tree() -> void:
	if _task >= 0:
		WorkerThreadPool.wait_for_task_completion(_task)
		_task = -1
