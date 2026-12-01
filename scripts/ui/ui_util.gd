class_name UIUtil
extends RefCounted
## Small helpers for building Control trees in code.


static func label(text: String, color: Color = INK) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_color_override("font_color", color)
	return l


static func heading(text: String) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_font_size_override("font_size", 20)
	l.add_theme_color_override("font_color", Color(0.30, 0.22, 0.12))
	return l


## Grey, word-wrapped helper text.
static func note(text: String) -> Label:
	var l := Label.new()
	l.text = text
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.add_theme_color_override("font_color", MUTED)
	l.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	return l


## A native file explorer to save (`save` true) or open one file; `on_selected(path)` gets the chosen path. The
## window frees itself when closed. `filters` like "*.zip ; Zip files". Every export and import uses it.
static func file_dialog(host: Node, title: String, filters: Array, save: bool, current_file: String,
		on_selected: Callable) -> FileDialog:
	var fd: FileDialog = FileDialog.new()
	fd.access = FileDialog.ACCESS_FILESYSTEM
	fd.use_native_dialog = true
	fd.file_mode = FileDialog.FILE_MODE_SAVE_FILE if save else FileDialog.FILE_MODE_OPEN_FILE
	fd.title = title
	fd.filters = PackedStringArray(filters)
	if save and current_file != "":
		fd.current_file = current_file
	fd.file_selected.connect(func(path: String) -> void:
		fd.queue_free()
		on_selected.call(path))
	fd.canceled.connect(fd.queue_free)
	host.add_child(fd)
	fd.popup_centered_ratio(0.7)
	return fd


## A question window: `ok` runs `action`, Cancel does nothing (frees itself). Added to the root window, so it also
## works from a hidden page.
static func confirm(host: Node, title: String, text: String, ok: String, action: Callable) -> ConfirmationDialog:
	var dlg: ConfirmationDialog = ConfirmationDialog.new()
	dlg.title = title
	dlg.dialog_text = text
	dlg.dialog_autowrap = true
	dlg.min_size = Vector2i(520, 0)
	dlg.ok_button_text = ok
	dlg.confirmed.connect(action)
	dlg.confirmed.connect(dlg.queue_free)
	dlg.canceled.connect(dlg.queue_free)
	(host.get_tree().root if host.is_inside_tree() else host).add_child(dlg)
	dlg.popup_centered()
	return dlg


## A small message window with an OK button (frees itself), added to `host`'s window.
static func message(host: Node, title: String, text: String) -> AcceptDialog:
	var dlg: AcceptDialog = AcceptDialog.new()
	dlg.title = title
	dlg.dialog_text = text
	dlg.dialog_autowrap = true
	dlg.min_size = Vector2i(460, 0)
	dlg.confirmed.connect(dlg.queue_free)
	dlg.canceled.connect(dlg.queue_free)
	(host.get_window() if host.is_inside_tree() else host).add_child(dlg)
	dlg.popup_centered()
	return dlg


static func button(text: String, handler: Callable) -> Button:
	var b := Button.new()
	b.text = text
	b.pressed.connect(handler)
	return b


static func hbox(separation: int = 6) -> HBoxContainer:
	var b := HBoxContainer.new()
	b.add_theme_constant_override("separation", separation)
	return b


static func vbox(separation: int = 6) -> VBoxContainer:
	var b := VBoxContainer.new()
	b.add_theme_constant_override("separation", separation)
	return b


static func expand(c: Control, horizontal: bool = true, vertical: bool = false) -> Control:
	if horizontal:
		c.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	if vertical:
		c.size_flags_vertical = Control.SIZE_EXPAND_FILL
	return c


static func spin(min_v: float, max_v: float, val: float, step: float = 1.0) -> SpinBox:
	var s := SpinBox.new()
	s.min_value = min_v
	s.max_value = max_v
	s.step = step
	s.value = val
	return s


## A narrow number box for tables of numbers: room for `chars` digits (a plain SpinBox is never narrower than about
## four characters plus its arrows, whatever its minimum size says).
static func small_spin(min_v: float, max_v: float, val: float, chars: int = 3) -> SpinBox:
	var s := spin(min_v, max_v, val)
	s.get_line_edit().add_theme_constant_override("minimum_character_width", chars)
	s.custom_minimum_size = Vector2.ZERO
	return s


static func option(items: Array) -> OptionButton:
	var o := OptionButton.new()
	for i in items:
		o.add_item(str(i))
	return o


## A drop-down that keeps `width` instead of growing to its longest entry (long entries are cut on the button; the
## open list still shows them in full). Use it for formation and card lists.
static func narrow(o: OptionButton, width: float) -> OptionButton:
	o.fit_to_longest_item = false
	o.clip_text = true
	o.custom_minimum_size = Vector2(width, 0)
	return o


static func check(text: String, pressed: bool = false) -> CheckBox:
	var c := CheckBox.new()
	c.text = text
	c.button_pressed = pressed
	return c


static func rich(min_height: float = 120.0) -> RichTextLabel:
	var r := RichTextLabel.new()
	r.bbcode_enabled = true
	r.custom_minimum_size = Vector2(0, min_height)
	r.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	r.fit_content = false
	return r


## Dark text for a flat (background-less) button, which sits on the light parchment.
static func ink_text(b: Button) -> void:
	for key in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
		b.add_theme_color_override(key, INK)


## Popups: after the window is shown and laid out, makes its scroll area just as tall as what it holds (at most
## `max_height`), then fits and re-centres the window. Without this a short card sat in a tall empty window.
static func fit_popup(dlg: Window, scroll: ScrollContainer, content: Control, max_height: float) -> void:
	if not is_instance_valid(dlg) or not dlg.is_inside_tree():
		return
	var tree: SceneTree = dlg.get_tree()            # kept: the window may be closed (freed) while we wait
	await tree.process_frame
	await tree.process_frame
	if not is_instance_valid(dlg) or not is_instance_valid(content) or not is_instance_valid(scroll):
		return
	scroll.custom_minimum_size.y = minf(content.get_combined_minimum_size().y + 4.0, max_height)
	dlg.reset_size()
	dlg.move_to_center()


## Popups without a scroll area: once laid out, shrinks the window to its content, keeps it inside the screen and
## centres it. Wrapped labels in the window must have a fixed width (`wrap_label`): with none, a label measured
## before its first layout counts one word per line, and the window came out taller than the screen with its
## contents out of sight (the print window, "broken the third time", 2026-11-14).
static func settle_popup(dlg: Window) -> void:
	if not is_instance_valid(dlg) or not dlg.is_inside_tree():
		return
	var tree: SceneTree = dlg.get_tree()
	await tree.process_frame
	await tree.process_frame
	if not is_instance_valid(dlg) or not dlg.is_inside_tree():
		return
	dlg.reset_size()
	var room: Vector2 = dlg.get_parent().get_viewport().get_visible_rect().size if dlg.get_parent() != null else Vector2(1600, 900)
	if dlg.size.y > room.y - 40:
		dlg.size.y = int(room.y - 40)
	if dlg.size.x > room.x - 20:
		dlg.size.x = int(room.x - 20)
	dlg.move_to_center()


## A word-wrapping label `width` pixels wide (its height is right at once, see settle_popup).
static func wrap_label(l: Label, width: float) -> Label:
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size.x = width
	return l


static func clear_children(node: Node) -> void:
	for c in node.get_children():
		node.remove_child(c)
		c.queue_free()


static func set_color(l: Label, color: Color) -> void:
	l.add_theme_color_override("font_color", color)


const INK := Color(0.07, 0.07, 0.07)
const GOOD := Color(0.10, 0.48, 0.15)
const BAD := Color(0.74, 0.10, 0.10)
const WARN := Color(0.70, 0.42, 0.0)
const MUTED := Color(0.33, 0.33, 0.33)   # grey secondary text on the parchment (counts, hints, "not saved yet")


## Fill colours of the three card categories (ARMORED, GROUND, AIR) used on tiles and in army summaries.
const CATEGORY_COLORS := [Color(0.37, 0.29, 0.20), Color(0.30, 0.35, 0.22), Color(0.22, 0.33, 0.43)]

static var _bold_font: FontVariation


static func bold_font() -> Font:
	if _bold_font == null:
		_bold_font = FontVariation.new()
		_bold_font.base_font = ThemeDB.fallback_font
		_bold_font.variation_embolden = 0.9
	return _bold_font


static func bold_label(text: String, font_size: int, color: Color = INK, align: HorizontalAlignment = HORIZONTAL_ALIGNMENT_CENTER) -> Label:
	var l: Label = label(text, color)
	l.add_theme_font_size_override("font_size", font_size)
	l.add_theme_font_override("font", bold_font())
	l.horizontal_alignment = align
	return l


## Outline only (no fill): the coloured frame drawn on top of a rounded box.
static func border_style(color: Color, width: int, radius: int) -> StyleBoxFlat:
	var s: StyleBoxFlat = StyleBoxFlat.new()
	s.draw_center = false
	s.border_color = color
	s.set_border_width_all(width)
	s.set_corner_radius_all(radius)
	return s


const _ROUND_SHADER := """
shader_type canvas_item;
uniform float radius = 8.0;
uniform vec2 box = vec2(100.0, 100.0);
void fragment() {
	vec2 p = UV * box - box * 0.5;
	vec2 q = abs(p) - (box * 0.5 - vec2(radius));
	float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
	COLOR.a *= 1.0 - smoothstep(-1.0, 0.0, d);
}
"""
static var _round_shader: Shader


## Gives a TextureRect rounded corners (a small shader; nothing is clipped, so it works with any layout).
static func round_texture(rect: TextureRect, radius: float) -> void:
	if _round_shader == null:
		_round_shader = Shader.new()
		_round_shader.code = _ROUND_SHADER
	var mat: ShaderMaterial = ShaderMaterial.new()
	mat.shader = _round_shader
	mat.set_shader_parameter("radius", radius)
	rect.material = mat
	rect.resized.connect(fit_round_texture.bind(rect))
	fit_round_texture(rect)


## Tells the rounding shader how big the picture is drawn (call again after changing the texture).
static func fit_round_texture(rect: TextureRect) -> void:
	var mat: ShaderMaterial = rect.material as ShaderMaterial
	if mat == null:
		return
	var drawn: Vector2 = rect.size
	if rect.stretch_mode == TextureRect.STRETCH_KEEP_ASPECT_CENTERED and rect.texture != null:
		var t: Vector2 = rect.texture.get_size()
		if t.x > 0.0 and t.y > 0.0:
			drawn = t * minf(rect.size.x / t.x, rect.size.y / t.y)
	mat.set_shader_parameter("box", Vector2(maxf(drawn.x, 1.0), maxf(drawn.y, 1.0)))


## Turns `panel` into a rounded parchment (or `solid` colour) box. The margins keep the square content inside the
## rounded corners, so nothing needs clipping. Returns the holder inside it: add the content to that.
## `frame` / `border` draw a coloured outline on top.
static func round_holder(panel: PanelContainer, radius: int, margin_h: int, margin_v: int, tint: Color = Color.WHITE,
		solid: Color = Color(0, 0, 0, 0), frame: Color = Color(0, 0, 0, 0), border: int = 0) -> MarginContainer:
	var fill: Color = solid if solid.a > 0.0 else Paper.FALLBACK * tint
	panel.add_theme_stylebox_override("panel", AppTheme.box(fill, AppTheme.CLEAR, 0, radius, 0, 0))
	if solid.a <= 0.0 and Paper.texture() != null:
		var bg: TextureRect = TextureRect.new()
		bg.texture = Paper.texture()
		bg.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		bg.stretch_mode = TextureRect.STRETCH_SCALE
		bg.modulate = tint
		bg.mouse_filter = Control.MOUSE_FILTER_IGNORE
		round_texture(bg, radius)
		panel.add_child(bg)
	var holder: MarginContainer = MarginContainer.new()
	holder.add_theme_constant_override("margin_left", margin_h + border)
	holder.add_theme_constant_override("margin_right", margin_h + border)
	holder.add_theme_constant_override("margin_top", margin_v + border)
	holder.add_theme_constant_override("margin_bottom", margin_v + border)
	panel.add_child(holder)
	if border > 0:
		var outline: Panel = Panel.new()
		outline.add_theme_stylebox_override("panel", border_style(frame, border, radius))
		outline.mouse_filter = Control.MOUSE_FILTER_IGNORE
		panel.add_child(outline)
		panel.set_meta("border", outline)
	return holder


## Rounded parchment box with a coloured frame around `child` (the look of the boxes on the card sheet).
static func paper_frame(child: Control, frame: Color, radius: int = 8, margin_h: int = 6, margin_v: int = 4, border: int = 2,
		tint: Color = Color.WHITE, solid: Color = Color(0, 0, 0, 0)) -> PanelContainer:
	var box: PanelContainer = PanelContainer.new()
	var holder: MarginContainer = round_holder(box, radius, margin_h, margin_v, tint, solid, frame, border)
	holder.add_child(child)
	return box


## Coloured title bar (nation colour) with a small caption above the title. `nation` != "": its emblem (Flags and
## emblems, PrintAssets) on both sides of the title, like the printed cards.
static func title_bar(title: String, caption: String, color: Color, title_size: int = 22, nation: String = "") -> PanelContainer:
	var v: VBoxContainer = vbox(0)
	if caption != "":
		v.add_child(label(Lang.t(caption), Color(1, 1, 1, 0.8)))
		(v.get_child(0) as Label).horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		(v.get_child(0) as Label).add_theme_font_size_override("font_size", 12)
	v.add_child(bold_label(Lang.t(title).to_upper(), title_size, Color.WHITE))   # translated before the capitals
	var p: PanelContainer = PanelContainer.new()
	p.add_theme_stylebox_override("panel", AppTheme.box(color, AppTheme.CLEAR, 0, 10, 8, 6))
	var side: int = int(title_size * 1.6) + (14 if caption != "" else 0)
	var icon: Texture2D = PrintAssets.emblem_icon(nation, side * 2) if nation != "" else null
	if icon == null:
		p.add_child(v)
		return p
	var h: HBoxContainer = hbox(8)
	h.add_child(emblem_rect(icon, side))
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(v)
	h.add_child(emblem_rect(icon, side))
	p.add_child(h)
	return p


## A square picture `side` pixels big (an emblem), shown whole and centred.
static func emblem_rect(tex: Texture2D, side: float) -> TextureRect:
	var r: TextureRect = TextureRect.new()
	r.texture = tex
	r.custom_minimum_size = Vector2(side, side)
	r.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	r.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	r.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	r.mouse_filter = Control.MOUSE_FILTER_IGNORE
	return r


## Adds a nation to a drop-down: its shown name with its emblem as the icon (when it has one).
static func add_nation_item(opt: OptionButton, nation: String, text: String = "") -> void:
	var shown: String = text if text != "" else RulesDB.nation_label(nation)
	var icon: Texture2D = PrintAssets.emblem_icon(nation, 20)
	if icon != null:
		opt.add_icon_item(icon, shown)
	else:
		opt.add_item(shown)


const FORMATION_ITEM_ICON_W := 76


## A formation drop-down entry: its full name with the pictures of its HQ and compulsory units in front (nothing in
## front when none of them has a picture).
static func add_formation_item(opt: OptionButton, f: FormationData) -> void:
	# white: drop-downs are dark brown; two pictures wide so the names line up
	var icon: Texture2D = ModelIcons.formation_strip(f, 18, true, FORMATION_ITEM_ICON_W)
	if icon != null:
		opt.add_icon_item(icon, f.full_name())
	else:
		opt.add_item(f.full_name())


## The pictures of a formation's HQ and compulsory units as a control `height` px high, or null without pictures.
static func formation_icons(f: FormationData, height: int) -> TextureRect:
	var tex: Texture2D = ModelIcons.formation_strip(f, height)
	if tex == null:
		return null
	var pic: TextureRect = TextureRect.new()
	pic.texture = tex
	pic.stretch_mode = TextureRect.STRETCH_KEEP_CENTERED
	pic.mouse_filter = Control.MOUSE_FILTER_IGNORE
	pic.tooltip_text = "HQ and compulsory units"
	return pic


## A framed card that runs `action` when clicked (the nation and formation cards of the Cards and Formations sections).
static func clickable_card(content: Control, color: Color, action: Callable, tip: String) -> PanelContainer:
	var frame: PanelContainer = paper_frame(content, color, 10, 10, 8, 2)
	frame.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	frame.tooltip_text = tip
	frame.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
	_ignore_mouse(content)
	frame.gui_input.connect(func(ev: InputEvent) -> void:
		var mb: InputEventMouseButton = ev as InputEventMouseButton
		if mb != null and mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
			action.call())
	return frame


static func _ignore_mouse(n: Node) -> void:
	if n is Control:
		(n as Control).mouse_filter = Control.MOUSE_FILTER_IGNORE
	for c in n.get_children():
		_ignore_mouse(c)
