class_name CardReviewDialog
extends AcceptDialog
## "Review cards one by one..." in the print window (CardPrintDialog): shows every card that is going to be printed,
## one at a time, as it will be printed (a CardFace scaled down), with Previous / Next. For each card the front
## picture's size and its left / right and up / down place can be changed with sliders (saved per card at once in
## PrintAssets.picture_layout, so later prints use them too), the back can be looked at, and the card can be left
## out of the print ("Print this card" = its tick box in the print window).

## Preview scale: the 1100 x 800 card face at 60 %.
const PREVIEW_SCALE := 0.6

var _cards: Array = []                   # CardPrint card dictionaries
var _checks: Array = []                  # the print window's tick box of each card (same order)
var _index: int = 0
var _face: CardFace
var _holder: Control
var _title: Label
var _prev: Button
var _next: Button
var _print_tick: CheckBox
var _show_back: CheckBox
var _size: HSlider
var _x: HSlider
var _y: HSlider
var _size_val: Label
var _x_val: Label
var _y_val: Label
var _no_picture: Label
var _loading: bool = false              # filling the sliders from a card: do not save
var _save_timer: Timer


## Opens the review on `cards` with their tick boxes `checks` (CheckBox each). Closing calls `on_close`.
static func open(host: Node, cards: Array, checks: Array, on_close: Callable = Callable()) -> CardReviewDialog:
	var d: CardReviewDialog = CardReviewDialog.new()
	d._cards = cards
	d._checks = checks
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d._build()
	if on_close.is_valid():
		d.tree_exited.connect(on_close)
	d.popup_centered()
	d._show_card(0)
	UIUtil.settle_popup(d)
	return d


func _build() -> void:
	title = Lang.t("Review the cards")
	ok_button_text = Lang.t("Done")
	confirmed.connect(_close)
	canceled.connect(_close)
	_save_timer = Timer.new()
	_save_timer.one_shot = true
	_save_timer.wait_time = 0.4
	_save_timer.timeout.connect(_save_layout)
	add_child(_save_timer)

	var v: VBoxContainer = UIUtil.vbox(8)
	var top: HBoxContainer = UIUtil.hbox(8)
	_prev = UIUtil.button("< Previous", func() -> void: _show_card(_index - 1))
	top.add_child(_prev)
	_title = UIUtil.bold_label("", 16, UIUtil.INK, HORIZONTAL_ALIGNMENT_CENTER)
	_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_title.clip_text = true
	top.add_child(_title)
	_next = UIUtil.button("Next >", func() -> void: _show_card(_index + 1))
	top.add_child(_next)
	v.add_child(top)

	_holder = Control.new()
	_holder.custom_minimum_size = CardFace.SIZE * PREVIEW_SCALE
	_holder.clip_contents = true
	var center: CenterContainer = CenterContainer.new()
	center.add_child(_holder)
	v.add_child(center)

	var ticks: HBoxContainer = UIUtil.hbox(16)
	_print_tick = UIUtil.check("Print this card", true)
	_print_tick.toggled.connect(func(on: bool) -> void:
		if _index < _checks.size():
			(_checks[_index] as CheckBox).button_pressed = on
		_update_title())
	ticks.add_child(_print_tick)
	_show_back = UIUtil.check("Show the back", false)
	_show_back.toggled.connect(func(_on: bool) -> void: _show_card(_index))
	ticks.add_child(_show_back)
	_no_picture = UIUtil.note("This card has no picture (attach one in Unit library > Cards).")
	ticks.add_child(_no_picture)
	v.add_child(ticks)

	var grid: GridContainer = GridContainer.new()
	grid.columns = 3
	grid.add_theme_constant_override("h_separation", 10)
	var made: Array = _slider_row(grid, Lang.t("Picture size"), 0.3, 2.0, 0.01)
	_size = made[0]
	_size_val = made[1]
	made = _slider_row(grid, Lang.t("Left / right"), -600.0, 600.0, 1.0)
	_x = made[0]
	_x_val = made[1]
	made = _slider_row(grid, Lang.t("Up / down"), -300.0, 300.0, 1.0)
	_y = made[0]
	_y_val = made[1]
	v.add_child(grid)
	var row: HBoxContainer = UIUtil.hbox(8)
	row.add_child(UIUtil.button("Reset the picture", func() -> void:
		_loading = true
		_size.value = 1.0
		_x.value = 0.0
		_y.value = 0.0
		_loading = false
		_apply_sliders(true)))
	var note: Label = UIUtil.note("Changes are kept for this card and used every time it is printed.")
	row.add_child(note)
	v.add_child(row)
	add_child(v)


## One labelled slider in `grid`: [HSlider, value Label].
func _slider_row(grid: GridContainer, text: String, lo: float, hi: float, step: float) -> Array:
	grid.add_child(UIUtil.label(text))
	var s: HSlider = HSlider.new()
	s.min_value = lo
	s.max_value = hi
	s.step = step
	s.custom_minimum_size = Vector2(420, 0)
	s.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	s.value_changed.connect(func(_v: float) -> void: _apply_sliders(false))
	grid.add_child(s)
	var val: Label = UIUtil.label("")
	val.custom_minimum_size = Vector2(70, 0)
	grid.add_child(val)
	return [s, val]


func _show_card(i: int) -> void:
	if _cards.is_empty():
		_title.text = Lang.t("No cards to review.")
		return
	_save_now()
	_index = clampi(i, 0, _cards.size() - 1)
	var u: UnitData = _cards[_index]["unit"]
	if _face != null:
		_face.queue_free()
	_face = CardFace.new().setup(u, _show_back.button_pressed)
	_face.scale = Vector2(PREVIEW_SCALE, PREVIEW_SCALE)
	_face.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_holder.add_child(_face)
	_loading = true
	var lay: Dictionary = PrintAssets.picture_layout(String(u.id))
	_size.value = float(lay["scale"])
	_x.value = float(lay["x"])
	_y.value = float(lay["y"])
	_loading = false
	_show_values()
	_print_tick.set_pressed_no_signal(_index >= _checks.size() or (_checks[_index] as CheckBox).button_pressed)
	var has_pic: bool = _face.picture != null
	_no_picture.visible = not has_pic
	for s: HSlider in [_size, _x, _y]:
		s.editable = has_pic and not _show_back.button_pressed
	_prev.disabled = _index == 0
	_next.disabled = _index >= _cards.size() - 1
	_update_title()


func _update_title() -> void:
	if _cards.is_empty():
		return
	var u: UnitData = _cards[_index]["unit"]
	var left_out: String = "" if _print_tick.button_pressed else Lang.t("  (not printed)")
	_title.text = Lang.t("Card %d of %d: %s  %s") % [_index + 1, _cards.size(), String(u.id), u.display_name] + left_out


## The sliders moved: redraw the card and save a moment later (`now` = save at once).
func _apply_sliders(now: bool) -> void:
	_show_values()
	if _loading or _face == null:
		return
	_face.picture_scale = _size.value
	_face.picture_offset = Vector2(_x.value, _y.value)
	_face.queue_redraw()
	if now:
		_save_timer.stop()
		_save_layout()
	else:
		_save_timer.start()


func _show_values() -> void:
	_size_val.text = "%d %%" % int(round(_size.value * 100.0))
	_x_val.text = "%+d mm" % int(round(_x.value / 10.0))
	_y_val.text = "%+d mm" % int(round(_y.value / 10.0))


func _save_now() -> void:
	if _save_timer != null and not _save_timer.is_stopped():
		_save_timer.stop()
		_save_layout()


func _save_layout() -> void:
	if _face == null or _face.unit == null:
		return
	PrintAssets.set_picture_layout(String(_face.unit.id), _face.picture_scale, _face.picture_offset.x, _face.picture_offset.y)


func _close() -> void:
	_save_now()
	queue_free()
