class_name CardAlignDialog
extends AcceptDialog
## "Check front / back alignment..." (print window, double-sided): the first page of fronts and its page of backs as
## seen through the sheet from the front, laid over each other at 50 % opacity, with a zoomed view of a card corner.
## Two sliders move every back left / right and up / down (mm, as seen from the front) to make up for a printer that
## prints the back side a little off; the shift is saved (AppSettings.print_back_offset) and used by every
## double-sided print (CardPrint.layout via back_shift).

const SLIDER_MM := 5.0                   # the sliders go from -5 to +5 mm
const VIEW_SCALE := 0.26                 # the whole page: 297 mm x 10 px x 0.26 = 772 px wide
const ZOOM_MM := Vector2(40, 30)         # the zoomed corner, shown at 10 px per mm

var _cards: Array = []
var _flip_long: bool = false
var _faces: Dictionary = {}
var _front_page: Dictionary = {}
var _front_img: Image
var _front_tex: ImageTexture
var _back_tex: ImageTexture
var _page_front: TextureRect
var _page_back: TextureRect
var _zoom_front: TextureRect
var _zoom_back: TextureRect
var _zoom_at: Vector2 = Vector2.ZERO     # top-left of the zoomed area, mm
var _x: HSlider
var _y: HSlider
var _x_val: Label
var _y_val: Label
var _status: Label
var _save_timer: Timer
var _ready_to_show: bool = false


## Opens the check on the first page (up to 4) of `cards`; `flip_long_edge` = the print window's choice.
static func open(host: Node, cards: Array, flip_long_edge: bool) -> CardAlignDialog:
	var d: CardAlignDialog = CardAlignDialog.new()
	d._cards = cards.slice(0, 4)
	d._flip_long = flip_long_edge
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build()
	d.popup_centered()
	UIUtil.settle_popup(d)
	d._draw_cards()
	return d


func _build() -> void:
	title = Lang.t("Check front / back alignment")
	ok_button_text = Lang.t("Done")
	confirmed.connect(_close)
	canceled.connect(_close)
	_save_timer = Timer.new()
	_save_timer.one_shot = true
	_save_timer.wait_time = 0.4
	_save_timer.timeout.connect(_store)
	add_child(_save_timer)

	var v: VBoxContainer = UIUtil.vbox(8)
	var note: Label = UIUtil.label("The first page of fronts with its page of backs laid over it at half strength, as you see them when "
			+ "you hold the printed sheet against the light. If your printer puts the backs a little to one side, move "
			+ "them the same amount the other way (a back printed 1 mm to the left needs 1 mm to the right).")
	UIUtil.wrap_label(note, 1300)
	v.add_child(note)
	_status = UIUtil.label("")
	v.add_child(_status)

	var views: HBoxContainer = UIUtil.hbox(14)
	var page_size: Vector2 = CardPrint.PAGE_MM * 10.0 * VIEW_SCALE
	var page_box: Control = Control.new()
	page_box.custom_minimum_size = page_size
	_page_front = _view_rect(page_size)
	_page_back = _view_rect(page_size)
	_page_back.modulate = Color(1, 1, 1, 0.5)
	page_box.add_child(_page_front)
	page_box.add_child(_page_back)
	views.add_child(UIUtil.paper_frame(page_box, AppTheme.EDGE, 4, 4, 4, 1))
	var zoom_col: VBoxContainer = UIUtil.vbox(6)
	zoom_col.add_child(UIUtil.bold_label("A CARD CORNER, ENLARGED", 14, AppTheme.BROWN, HORIZONTAL_ALIGNMENT_LEFT))
	var zoom_size: Vector2 = ZOOM_MM * 10.0
	var zoom_box: Control = Control.new()
	zoom_box.custom_minimum_size = zoom_size
	zoom_box.clip_contents = true
	_zoom_front = _view_rect(zoom_size)
	_zoom_back = _view_rect(zoom_size)
	_zoom_back.modulate = Color(1, 1, 1, 0.5)
	zoom_box.add_child(_zoom_front)
	zoom_box.add_child(_zoom_back)
	zoom_col.add_child(UIUtil.paper_frame(zoom_box, AppTheme.EDGE, 4, 4, 4, 1))
	zoom_col.add_child(UIUtil.wrap_label(UIUtil.note("10 pixels = 1 mm. The thin grey lines are the cut lines of the front and the back."), 360))
	views.add_child(zoom_col)
	v.add_child(views)

	var grid: GridContainer = GridContainer.new()
	grid.columns = 3
	grid.add_theme_constant_override("h_separation", 10)
	var made: Array = _slider_row(grid, Lang.t("Move the backs left / right"))
	_x = made[0]
	_x_val = made[1]
	made = _slider_row(grid, Lang.t("Move the backs up / down"))
	_y = made[0]
	_y_val = made[1]
	v.add_child(grid)
	var row: HBoxContainer = UIUtil.hbox(8)
	row.add_child(UIUtil.button("No shift (0 mm)", func() -> void:
		_x.value = 0.0
		_y.value = 0.0))
	row.add_child(UIUtil.note("The shift is kept and used for every double-sided print."))
	v.add_child(row)
	add_child(v)
	var seen: Vector2 = AppSettings.print_back_offset()
	_x.set_value_no_signal(seen.x)
	_y.set_value_no_signal(seen.y)
	_show_values()


func _view_rect(sz: Vector2) -> TextureRect:
	var r: TextureRect = TextureRect.new()
	r.custom_minimum_size = sz
	r.size = sz
	r.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	r.stretch_mode = TextureRect.STRETCH_SCALE
	r.mouse_filter = Control.MOUSE_FILTER_IGNORE
	return r


func _slider_row(grid: GridContainer, text: String) -> Array:
	grid.add_child(UIUtil.label(text))
	var s: HSlider = HSlider.new()
	s.min_value = -SLIDER_MM
	s.max_value = SLIDER_MM
	s.step = 0.1
	s.custom_minimum_size = Vector2(520, 0)
	s.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	s.value_changed.connect(func(_v: float) -> void: _on_slider())
	grid.add_child(s)
	var val: Label = UIUtil.label("")
	val.custom_minimum_size = Vector2(150, 0)
	grid.add_child(val)
	return [s, val]


## Draws the cards of the first page (takes a moment), then shows the overlay.
func _draw_cards() -> void:
	_status.text = Lang.t("Drawing the cards ...")
	var drawn: Dictionary = await CardPrint.render_faces(self, _cards)
	if not is_inside_tree():
		return
	if str(drawn["error"]) != "":
		_status.text = str(drawn["error"])
		UIUtil.set_color(_status, UIUtil.BAD)
		return
	_faces = drawn["faces"]
	_front_page = CardPrint.layout(_cards.size(), true, _flip_long)[0]
	_front_img = CardPrint.page_image(_front_page, _faces)
	_front_tex = ImageTexture.create_from_image(_front_img)
	var first: Rect2 = (_front_page["faces"] as Array)[0]["rect"]
	_zoom_at = first.position - Vector2(6, 6)               # the top-left corner of the first card
	_page_front.texture = _front_tex
	_status.text = ""
	_ready_to_show = true
	_update_back()


## Makes the back page with the current shift, turns it as seen from the front and lays it over the front.
func _update_back() -> void:
	if not _ready_to_show:
		return
	var shift: Vector2 = CardPrint.back_shift(Vector2(_x.value, _y.value), _flip_long)
	var back_page: Dictionary = CardPrint.layout(_cards.size(), true, _flip_long, shift)[1]
	var seen: Image = CardPrint.seen_from_front(CardPrint.page_image(back_page, _faces), _flip_long)
	if _back_tex == null:
		_back_tex = ImageTexture.create_from_image(seen)
	else:
		_back_tex.update(seen)
	_page_back.texture = _back_tex
	var region: Rect2 = Rect2(_zoom_at * 10.0, ZOOM_MM * 10.0)
	_zoom_front.texture = _atlas(_front_tex, region)
	_zoom_back.texture = _atlas(_back_tex, region)


func _atlas(tex: Texture2D, region: Rect2) -> AtlasTexture:
	var a: AtlasTexture = AtlasTexture.new()
	a.atlas = tex
	a.region = region
	return a


func _on_slider() -> void:
	_show_values()
	_update_back()
	_save_timer.start()


func _show_values() -> void:
	_x_val.text = _mm_text(_x.value, Lang.t("right"), Lang.t("left"))
	_y_val.text = _mm_text(_y.value, Lang.t("down"), Lang.t("up"))


static func _mm_text(v: float, plus: String, minus: String) -> String:
	if is_zero_approx(v):
		return Lang.t("no shift")
	return Lang.t("%.1f mm %s") % [absf(v), plus if v > 0.0 else minus]


func _store() -> void:
	AppSettings.set_print_back_offset(Vector2(snappedf(_x.value, 0.1), snappedf(_y.value, 0.1)))


func _close() -> void:
	if not _save_timer.is_stopped():
		_save_timer.stop()
	_store()
	queue_free()
