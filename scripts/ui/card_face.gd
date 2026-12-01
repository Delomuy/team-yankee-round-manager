class_name CardFace
extends Control
## One side of a printed unit card, drawn in code at 10 pixels per millimetre (SIZE = a 110 x 80 mm card), in the
## style of the card window (UnitSheet, double-click a card): the program's font, a nation-coloured heading with
## "TEAM YANKEE", the name and "id - nation" between two emblems, parchment boxes with nation-coloured frames, red
## Courage / Skill pills, tables drawn as parchment cells on the nation colour, option rows with a points badge.
## Sizes are the card window's pixel sizes times K. The flag of the nation shows around the page.
##   front: the unit type line, the picture in a framed box (its size and place per card: PrintAssets.picture_layout,
##          set in CardReviewDialog), the Courage / Skill box, Is Hit On and the save or the armour, the movement
##          table and the weapons table
##   back:  the sizes with their points and the upgrades (left, like the card window) and SPECIAL RULES with the rule
##          texts (RulesDB.card_text)
## Texts shrink to fit their boxes. CardPrint renders faces in a SubViewport and puts them in a PDF.
##
## Use: CardFace.new().setup(unit, back)

const SIZE := Vector2(1100, 800)
const MARGIN := 20.0                  # how much of the flag shows around the parchment page
## The flag also reaches this far past the card's edges (2.5 mm): printed cards sit 5 mm apart and their flags meet
## in the gap, so a cut a little off the line shows flag, not white paper. Drawn at negative positions and beyond
## SIZE; CardPrint renders the face in a viewport BLEED bigger on every side.
const BLEED := 25.0
const PAD := 10.0                     # space inside the page
const K := 1.7                        # card window pixels -> card pixels
const RED := Color(0.745, 0.122, 0.141)
const INK := Color(0.07, 0.07, 0.07)
const WHITE := Color(1, 1, 1)
const LINK := Color("#1b5fa8")        # rule names, blue as the clickable rules of the card window
const CELL := Color(0.97, 0.955, 0.92)       # parchment cell (the card window's Paper style)
const ZEBRA := Color(0.87, 0.86, 0.82)       # every other weapon row (Paper tinted 0.88)
const PAGE_TINT := Color(0.97, 0.96, 0.93)
const CLEAR := Color(0, 0, 0, 0)
const PAPER_FALLBACK := Color(0.93, 0.9, 0.82)
## Default width of the picture box, as a share of the front's inner width.
const PICTURE_WIDTH := 0.45

var unit: UnitData
var back: bool = false
var color: Color = Color(0.3, 0.3, 0.3)
var flag: Texture2D
var emblem: Texture2D
## Right-hand emblem of HQ cards (PrintAssets.hq_emblem), null for other cards.
var hq_emblem: Texture2D
var picture: Texture2D
## The front picture's size (1 = as big as fits its box) and shift in card pixels; from PrintAssets.picture_layout.
var picture_scale: float = 1.0
var picture_offset: Vector2 = Vector2.ZERO

static var _fonts: Dictionary = {}


func setup(u: UnitData, show_back: bool) -> CardFace:
	unit = u
	back = show_back
	color = CardTile.nation_color_for(u.nation)
	flag = PrintAssets.flag_texture(u.nation)
	emblem = PrintAssets.emblem_texture(u.nation, PrintAssets.emblem_for(u))
	hq_emblem = PrintAssets.hq_emblem() if u.is_hq() else null
	picture = CardImages.get_texture(String(u.id))
	var lay: Dictionary = PrintAssets.picture_layout(String(u.id))
	picture_scale = float(lay["scale"])
	picture_offset = Vector2(float(lay["x"]), float(lay["y"]))
	size = SIZE
	custom_minimum_size = SIZE
	return self


## Fonts by kind: "regular", "bold", "italic", "bold_italic" - the program's font as in the card window (bold =
## the same font thickened, like UnitSheet._bold; italic = slanted).
static func font(kind: String) -> Font:
	if _fonts.has(kind):
		return _fonts[kind]
	var f: FontVariation = FontVariation.new()
	f.base_font = ThemeDB.fallback_font
	if kind.begins_with("bold"):
		f.variation_embolden = 0.9
	if kind.ends_with("italic"):
		f.variation_transform = Transform2D(Vector2(1, 0), Vector2(0.2, 1), Vector2.ZERO)
	_fonts[kind] = f
	return f


## A card window size in pixels, in card pixels.
static func px(window_px: float) -> int:
	return int(round(window_px * K))


func _draw() -> void:
	if unit == null:
		return
	var page: Rect2 = Rect2(MARGIN, MARGIN, SIZE.x - 2 * MARGIN, SIZE.y - 2 * MARGIN)
	_background(page)
	var head: Rect2 = Rect2(page.position.x + PAD, page.position.y + PAD, page.size.x - 2 * PAD, 112)
	_heading(head)
	var body: Rect2 = Rect2(head.position.x, head.end.y + 10, head.size.x, page.end.y - PAD - head.end.y - 10)
	if back:
		_back_side(body)
	else:
		_front_side(body)


# ------------------------------------------------------------------ frame

func _background(page: Rect2) -> void:
	if flag != null:
		_cover(flag, Rect2(-BLEED, -BLEED, SIZE.x + 2 * BLEED, SIZE.y + 2 * BLEED))
	else:
		draw_rect(Rect2(-BLEED, -BLEED, SIZE.x + 2 * BLEED, SIZE.y + 2 * BLEED), color.darkened(0.35))
	var paper: Texture2D = Paper.texture()
	if paper != null:
		_cover(paper, page, PAGE_TINT)
	else:
		draw_rect(page, PAPER_FALLBACK)
	draw_rect(page, Color(0, 0, 0, 0.45), false, 2.0)


## The card window's heading: "TEAM YANKEE" (12), the name (26 bold), "id  -  nation" (12), emblems on both sides.
func _heading(r: Rect2) -> void:
	_box(r, color, CLEAR, 0, px(10))
	var text_rect: Rect2 = r.grow_individual(-16, -6, -16, -6)
	var right: Texture2D = hq_emblem if hq_emblem != null else emblem     # HQ cards: the HQ emblem on the right
	if emblem != null or right != null:
		var side: float = r.size.y - 16
		if emblem != null:
			_contain(emblem, Rect2(r.position.x + 12, r.position.y + 8, side, side))
		_contain(right, Rect2(r.end.x - 12 - side, r.position.y + 8, side, side))
		text_rect = r.grow_individual(-(side + 24), -6, -(side + 24), -6)
	var small: int = px(12)
	var bold: Font = font("bold")
	_text("TEAM YANKEE", font("regular"), small, Rect2(text_rect.position, Vector2(text_rect.size.x, small + 4)),
			HORIZONTAL_ALIGNMENT_CENTER, Color(1, 1, 1, 0.85))
	var id_line: String = "%s  -  %s" % [String(unit.id), RulesDB.nation_label(unit.nation)]
	_text(id_line, font("regular"), small, Rect2(text_rect.position.x, text_rect.end.y - small - 4, text_rect.size.x, small + 4),
			HORIZONTAL_ALIGNMENT_CENTER, Color(1, 1, 1, 0.7))
	var name_rect: Rect2 = Rect2(text_rect.position.x, text_rect.position.y + small + 4, text_rect.size.x,
			text_rect.size.y - 2 * (small + 4))
	var name: String = unit.display_name.to_upper()
	var s: int = fit_size(name, bold, px(26), 18, name_rect.size.x)
	if bold.get_string_size(name, HORIZONTAL_ALIGNMENT_LEFT, -1, s).x <= name_rect.size.x:
		_text(name, bold, s, name_rect, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		return
	var lines: PackedStringArray = two_lines(name, bold, name_rect.size.x)
	s = mini(fit_size(lines[0], bold, px(20), 12, name_rect.size.x), fit_size(lines[1], bold, px(20), 12, name_rect.size.x))
	s = mini(s, int(name_rect.size.y / 2.1))
	var h: float = name_rect.size.y / 2.0
	_text(lines[0], bold, s, Rect2(name_rect.position, Vector2(name_rect.size.x, h)), HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	_text(lines[1], bold, s, Rect2(name_rect.position + Vector2(0, h), Vector2(name_rect.size.x, h)), HORIZONTAL_ALIGNMENT_CENTER, WHITE)


# ------------------------------------------------------------------ front

func _front_side(r: Rect2) -> void:
	# "• TANK UNIT • ERA • INFRA-RED (IR) •": the unit type in bold, the rules in the card window's link blue
	var runs: Array = [["• " + unit.unit_type.to_upper(), font("bold"), INK]]
	for rule in unit.special_rules:
		runs.append([" •", font("bold"), INK])
		runs.append([" " + String(rule).to_upper(), font("bold"), LINK])
	runs.append([" •", font("bold"), INK])
	var type_rect: Rect2 = Rect2(r.position, Vector2(r.size.x, px(12) * 1.3))
	var ts: int = px(12)
	while ts > 10 and _runs_width(runs, ts) > type_rect.size.x:
		ts -= 1
	_draw_lines(wrap_runs(runs, type_rect.size.x * 2.0, ts), Rect2(type_rect.position, Vector2(type_rect.size.x, 0)), ts,
			HORIZONTAL_ALIGNMENT_CENTER)

	# picture box | Courage / Skill + Is Hit On and save / armour; the box gives up height to many weapons
	var top_y: float = type_rect.end.y + 8
	var top_h: float = clampf(250.0 - maxf(unit.weapons.size() - 4, 0) * 30.0, 196.0, 250.0)
	var pic_w: float = r.size.x * PICTURE_WIDTH
	_picture_box(Rect2(r.position.x, top_y, pic_w, top_h))
	var stats: Rect2 = Rect2(r.position.x + pic_w + 12, top_y, r.size.x - pic_w - 12, top_h)
	var used: float = _pills(stats)
	var boxes: Rect2 = Rect2(stats.position.x, used + 8, stats.size.x, stats.end.y - used - 8)
	if unit.get("armour_front") != null:
		_armour_box(boxes)
	else:
		_hit_save_boxes(boxes)

	var move_rect: Rect2 = Rect2(r.position.x, top_y + top_h + 10, r.size.x, px(11) + px(14) + 30)
	_movement(move_rect)
	var weapons_rect: Rect2 = Rect2(r.position.x, move_rect.end.y + 10, r.size.x, r.end.y - move_rect.end.y - 10)
	_weapons(weapons_rect)


## The card window's picture holder: a framed parchment box; the picture fits it at scale 1, then is scaled and moved
## by the card's picture size and place, and cut to the box.
func _picture_box(r: Rect2) -> void:
	_frame(r, px(8))
	var inner: Rect2 = r.grow(-6)
	if picture == null:
		_text("No picture yet", font("regular"), px(12), inner, HORIZONTAL_ALIGNMENT_CENTER, Color(0.45, 0.45, 0.45))
		return
	var ts: Vector2 = picture.get_size()
	var k: float = minf(inner.size.x / ts.x, inner.size.y / ts.y) * picture_scale
	var s: Vector2 = ts * k
	var dest: Rect2 = Rect2(inner.position + (inner.size - s) / 2.0 + picture_offset, s)
	var shown: Rect2 = dest.intersection(inner)
	if shown.size.x <= 0 or shown.size.y <= 0:
		return
	draw_texture_rect_region(picture, shown, Rect2((shown.position - dest.position) / k, shown.size / k))


## The card window's pills: red COURAGE / SKILL (14 bold) with MORALE / RALLY / REMOUNT and ASSAULT / COUNTERATTACK
## (11 bold) under them, in a framed parchment box. Returns its bottom.
func _pills(r: Rect2) -> float:
	var bold: Font = font("bold")
	var left_lines: Array = [["MORALE", unit.morale]]
	if unit.rally > 0:
		left_lines.append(["RALLY", unit.rally])
	if unit.remount > 0:
		left_lines.append(["REMOUNT", unit.remount])
	var right_lines: Array = []
	if unit.category != UnitData.Category.AIR:
		right_lines = [["ASSAULT", unit.assault], ["COUNTERATTACK", unit.counterattack]]
	var rows: int = maxi(left_lines.size(), right_lines.size())
	var line_h: float = px(11) * 1.3
	var pill_h: float = px(14) + 10
	var outer: Rect2 = Rect2(r.position, Vector2(r.size.x, 6 + pill_h + 4 + rows * line_h + 6))
	_frame(outer, px(8))
	var half: float = (outer.size.x - 12 - 4) / 2.0
	for col in 2:
		var x: float = outer.position.x + 6 + col * (half + 4)
		var lines: Array = left_lines if col == 0 else right_lines
		var head: String = "%s %s" % ["COURAGE" if col == 0 else "SKILL", CardView._stat(unit.courage if col == 0 else unit.skill)]
		var pill: Rect2 = Rect2(x, outer.position.y + 6, half, pill_h)
		_box(pill, RED, CLEAR, 0, px(6))
		_text(head, bold, fit_size(head, bold, px(14), 10, half - 10), pill, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		for i in lines.size():
			var p: Array = lines[i]
			var t: String = "%s %s" % [String(p[0]), CardView._stat(int(p[1]))]
			_text(t, bold, fit_size(t, bold, px(11), 9, half - 4), Rect2(x, pill.end.y + 4 + i * line_h, half, line_h),
					HORIZONTAL_ALIGNMENT_CENTER, INK)
	return outer.end.y


## The card window's stat box: a framed parchment box with a nation-coloured title (11 bold) and the value (22 bold).
func _stat_box(r: Rect2, title: String, value: String) -> void:
	var bold: Font = font("bold")
	_frame(r, px(8))
	var head: Rect2 = Rect2(r.position + Vector2(5, 5), Vector2(r.size.x - 10, px(11) + 8))
	_box(head, color, CLEAR, 0, px(7))
	_text(title, bold, fit_size(title, bold, px(11), 9, head.size.x - 8), head, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	var rest: Rect2 = Rect2(r.position.x, head.end.y, r.size.x, r.end.y - head.end.y)
	_text(value, bold, mini(px(22), int(rest.size.y * 0.8)), rest, HORIZONTAL_ALIGNMENT_CENTER, INK)


func _hit_save_boxes(r: Rect2) -> void:
	var save: int = int(unit.get("save")) if unit.get("save") != null else 0
	if save <= 0:
		_stat_box(Rect2(r.position.x + r.size.x * 0.25, r.position.y, r.size.x * 0.5, r.size.y), "IS HIT ON", CardView._stat(unit.is_hit_on))
		return
	var half: float = (r.size.x - 8) / 2.0
	_stat_box(Rect2(r.position, Vector2(half, r.size.y)), "IS HIT ON", CardView._stat(unit.is_hit_on))
	_stat_box(Rect2(r.position.x + half + 8, r.position.y, half, r.size.y), save_title(unit), CardView._stat(save))


## "AIRCRAFT SAVE", "GUN SAVE", "INFANTRY SAVE", "UNARMOURED SAVE" or "SAVE".
static func save_title(u: UnitData) -> String:
	if u.category == UnitData.Category.AIR:
		return "AIRCRAFT SAVE"
	var t: String = u.unit_type.to_lower()
	if t.contains("gun"):
		return "GUN SAVE"
	if u.category == UnitData.Category.GROUND:
		return "INFANTRY SAVE"
	if u.category == UnitData.Category.ARMORED:
		return "UNARMOURED SAVE"
	return "SAVE"


## The card window's armour box: nation colour, "IS HIT ON n+" in a parchment pill (13 bold), then FRONT / SIDE / TOP
## (11 bold, white) over parchment cells with the values (16 bold).
func _armour_box(r: Rect2) -> void:
	var bold: Font = font("bold")
	_box(r, color, CLEAR, 0, px(10))
	var hit: String = "IS HIT ON %s" % CardView._stat(unit.is_hit_on)
	var pill_w: float = minf(r.size.x * 0.7, bold.get_string_size(hit, HORIZONTAL_ALIGNMENT_LEFT, -1, px(13)).x + 34)
	var pill: Rect2 = Rect2(r.position.x + (r.size.x - pill_w) / 2.0, r.position.y + 6, pill_w, px(13) + 10)
	_box(pill, CELL, CLEAR, 0, px(10))
	_text(hit, bold, fit_size(hit, bold, px(13), 9, pill_w - 10), pill, HORIZONTAL_ALIGNMENT_CENTER, INK)
	var grid: Rect2 = Rect2(r.position.x + 6, pill.end.y + 4, r.size.x - 12, r.end.y - pill.end.y - 10)
	var head_h: float = px(11) + 10
	# like the official force builder: FRONT / SIDE / TOP cells with a line per armour type ("M1 18" / "IPM1 19")
	var cols: Array = ArmoredUnitData.armour_columns(unit)
	var lines: int = maxi((cols[0] as PackedStringArray).size(), 1)
	var notes: String = ArmoredUnitData.armour_rules_note(unit)
	var note_h: float = (px(9) * 1.2) * notes.split("\n").size() + 2 if notes != "" else 0.0
	var col_w: float = (grid.size.x - 4) / 3.0
	var heads: Array = ["FRONT", "SIDE", "TOP"]
	var cell_h: float = grid.size.y - head_h - note_h
	var line_h: float = cell_h / lines
	var fs: int = mini(px(16) if lines < 2 else px(14), int(line_h * 0.92))
	for i in 3:
		var x: float = grid.position.x + i * (col_w + 2)
		_text(String(heads[i]), bold, px(11), Rect2(x, grid.position.y, col_w, head_h), HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		var cell: Rect2 = Rect2(x, grid.position.y + head_h, col_w, cell_h)
		draw_rect(cell, CELL)
		var col: PackedStringArray = cols[i]
		for j in col.size():
			var t: String = col[j]
			_text(t, bold, fit_size(t, bold, fs, 9, col_w - 4), Rect2(x, cell.position.y + j * line_h, col_w, line_h),
					HORIZONTAL_ALIGNMENT_CENTER, INK)
	if notes != "":
		var nr: Rect2 = Rect2(grid.position.x, grid.end.y - note_h + 2, grid.size.x, note_h - 2)
		var nl: PackedStringArray = notes.split("\n")
		for j in nl.size():
			_text(nl[j], bold, fit_size(nl[j], bold, px(9), 7, grid.size.x), Rect2(nr.position.x, nr.position.y + j * px(9) * 1.2,
					nr.size.x, px(9) * 1.2), HORIZONTAL_ALIGNMENT_CENTER, WHITE)


## The card window's movement table: nation-coloured headings (11 bold, white) over parchment cells (14 bold).
func _movement(r: Rect2) -> void:
	var bold: Font = font("bold")
	var heads: Array = ["TACTICAL", "TERRAIN DASH", "CROSS COUNTRY DASH", "ROAD DASH", "CROSS"]
	var values: Array = [CardView._move(unit.tactical), CardView._move(unit.terrain_dash), CardView._move(unit.cross_dash),
			CardView._move(unit.road_dash), CardView._stat(unit.cross_skill).to_upper()]
	var widths: Array = [0.19, 0.19, 0.25, 0.19, 0.18]
	var grid: Rect2 = _table_frame(r)
	var head_h: float = px(11) + 10
	var unlimited: bool = unit.tactical == UnitData.AUTO and unit.terrain_dash == UnitData.AUTO \
			and unit.cross_dash == UnitData.AUTO and unit.road_dash == UnitData.AUTO
	var x: float = grid.position.x
	var span_x: float = grid.position.x
	for i in 5:
		var w: float = (grid.size.x - 8) * float(widths[i])
		_text(String(heads[i]), bold, fit_size(String(heads[i]), bold, px(11), 9, w - 6), Rect2(x, grid.position.y, w, head_h),
				HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		if i < 4 and unlimited:
			pass
		else:
			var cell: Rect2 = Rect2(x, grid.position.y + head_h, w, grid.end.y - grid.position.y - head_h)
			if i == 4 and unlimited:
				var span: Rect2 = Rect2(span_x, cell.position.y, x - 2 - span_x, cell.size.y)
				draw_rect(span, CELL)
				_text("UNLIMITED", bold, px(14), span, HORIZONTAL_ALIGNMENT_CENTER, INK)
			draw_rect(cell, CELL)
			var v: String = String(values[i])
			_text(v, bold, fit_size(v, bold, px(14), 10, w - 8), cell, HORIZONTAL_ALIGNMENT_CENTER, INK)
		x += w + 2


## The card window's weapons table: headings 11 bold (ROF HALTED / ROF MOVING on two lines), rows 13 bold on
## parchment, every other row darker, notes in italic link blue.
func _weapons(r: Rect2) -> void:
	var bold: Font = font("bold")
	var italic: Font = font("bold_italic")
	var grid: Rect2 = _table_frame(r)
	var widths: Array = [0.25, 0.13, 0.08, 0.08, 0.085, 0.085, 0.29]
	var heads: Array = ["WEAPON", "RANGE", "ROF\nHALTED", "ROF\nMOVING", "ANTI-\nTANK", "FIRE-\nPOWER", "NOTES"]
	var head_h: float = px(11) * 2.3 + 6
	var xs: Array = []
	var x: float = grid.position.x
	for i in widths.size():
		xs.append(x)
		var w: float = (grid.size.x - 12) * float(widths[i])
		_paragraph(String(heads[i]), bold, px(11), Rect2(x + 2, grid.position.y, w - 4, head_h), HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		x += w + 2
	xs.append(x)
	var rows: Array = unit.weapons
	var body_top: float = grid.position.y + head_h
	if rows.is_empty():
		draw_rect(Rect2(grid.position.x, body_top, grid.size.x, grid.end.y - body_top), CELL)
		_text("No weapons", italic, px(13), Rect2(grid.position.x, body_top, grid.size.x, grid.end.y - body_top), HORIZONTAL_ALIGNMENT_CENTER, INK)
		return
	var avail: float = grid.end.y - body_top
	var row_h: float = minf(px(13) * 2.7, (avail - (rows.size() - 1) * 2) / rows.size())
	var y: float = body_top
	for wi in rows.size():
		var wpn: WeaponData = rows[wi]
		var bg: Color = ZEBRA if wi % 2 == 1 else CELL
		var cells: Array = [wpn.weapon_name, UnitSheet._range_text(wpn), CardView._rof(wpn, false), CardView._rof(wpn, true),
				str(wpn.anti_tank) if wpn.anti_tank > 0 else "-", CardView._stat(wpn.firepower), ", ".join(wpn.rules)]
		for ci in cells.size():
			var cx: float = float(xs[ci])
			var cw: float = float(xs[ci + 1]) - cx - 2
			var text: String = String(cells[ci])
			if (wpn.salvo or wpn.artillery) and ci == 3:
				continue
			if (wpn.salvo or wpn.artillery) and ci == 2:
				cw = float(xs[4]) - cx - 2
				text = text.to_upper()
			var cell: Rect2 = Rect2(cx, y, cw, row_h)
			draw_rect(cell, bg)
			var f: Font = italic if ci == 6 else bold
			var align: HorizontalAlignment = HORIZONTAL_ALIGNMENT_LEFT if ci == 0 or ci == 6 else HORIZONTAL_ALIGNMENT_CENTER
			_paragraph(text, f, px(12) if ci == 6 else px(13), cell.grow_individual(-5, -2, -5, -2), align, LINK if ci == 6 else INK)
		y += row_h + 2
	if y - 2 < grid.end.y:                      # the rest of the table stays parchment
		draw_rect(Rect2(grid.position.x, y, grid.size.x, grid.end.y - y), CELL)


## A table's frame: the nation colour behind (it shows in the 2 px gaps between cells, like the card window's 1px
## grid lines) inside a rounded border. Returns the area for the cells.
func _table_frame(r: Rect2) -> Rect2:
	_box(r, color, color, 2, px(8))
	return r.grow(-4)


# ------------------------------------------------------------------ back

func _back_side(r: Rect2) -> void:
	var left: Rect2 = Rect2(r.position, Vector2(r.size.x * 0.44, r.size.y))
	var right: Rect2 = Rect2(left.end.x + 12, r.position.y, r.end.x - left.end.x - 12, r.size.y)
	_options_box(left)
	_rules_box(right)


func _options_box(r: Rect2) -> void:
	_frame(r, px(10))
	var inner: Rect2 = r.grow(-8)
	for scale: float in [1.0, 0.92, 0.85, 0.78, 0.7, 0.62, 0.55, 0.5]:
		if _options_content(inner, scale, true) <= inner.end.y:
			_options_content(inner, scale, false)
			return
	_options_content(inner, 0.45, false)


## The card window's options panel: the name (16 bold), one framed row per size (13 bold lines, a points badge 12 bold
## at the bottom right), then OPTIONS (14 bold) and "- upgrade  (price)" lines (12). Draws, or only measures
## (`measure`). Returns the bottom.
func _options_content(r: Rect2, scale: float, measure: bool) -> float:
	var bold: Font = font("bold")
	var regular: Font = font("regular")
	var y: float = r.position.y
	var name_size: int = int(px(16) * scale)
	var name_lines: Array = wrap_runs([[unit.display_name.to_upper(), bold, INK]], r.size.x, name_size)
	if not measure:
		_draw_lines(name_lines, Rect2(r.position.x, y, r.size.x, 0), name_size, HORIZONTAL_ALIGNMENT_CENTER)
	y += name_lines.size() * name_size * 1.2 + 6 * scale
	var text_size: int = int(px(13) * scale)
	var badge_text: int = int(px(12) * scale)
	var badge_w: float = 0.0
	for o: UnitOption in unit.options:
		var pts: String = Lang.t("%d POINTS") % o.cost(ArmyManager.use_dynamic_points)
		badge_w = maxf(badge_w, bold.get_string_size(pts, HORIZONTAL_ALIGNMENT_LEFT, -1, badge_text).x + 20)
	for o: UnitOption in unit.options:
		var lines: PackedStringArray = []
		if o.composition.is_empty():
			lines = o.label.split(" + ")
		else:
			for c in o.composition:
				lines.append("%dx %s" % [int((c as Dictionary).get("count", 1)), str((c as Dictionary).get("name", ""))])
		var text_w: float = r.size.x - badge_w - 22
		var wrapped: Array = wrap_runs([["\n".join(lines), bold, INK]], text_w, text_size)
		var h: float = maxf(wrapped.size() * text_size * 1.2, badge_text * 1.6) + 10
		if not measure:
			var row: Rect2 = Rect2(r.position.x, y, r.size.x, h)
			_frame(row, px(7))
			_draw_lines(wrapped, Rect2(row.position.x + 8, row.position.y + 5, text_w, 0), text_size, HORIZONTAL_ALIGNMENT_LEFT)
			var badge: Rect2 = Rect2(row.end.x - badge_w - 6, row.end.y - badge_text * 1.6 - 5, badge_w, badge_text * 1.6)
			_box(badge, color, CLEAR, 0, px(6))
			var pts: String = Lang.t("%d POINTS") % o.cost(ArmyManager.use_dynamic_points)
			_text(pts, bold, badge_text, badge, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		y += h + 5 * scale
	if not unit.upgrades.is_empty():
		var head: int = int(px(14) * scale)
		var small: int = int(px(12) * scale)
		y += 3 * scale
		if not measure:
			_text("OPTIONS", bold, head, Rect2(r.position.x, y, r.size.x, head * 1.2), HORIZONTAL_ALIGNMENT_LEFT, INK)
		y += head * 1.3
		for i in unit.upgrades.size():
			var up: Dictionary = unit.upgrades[i]
			var text: String = "- %s  (%s)" % [str(up.get("text", "")), unit.upgrade_price_text(i)]
			var wl: Array = wrap_runs([[text, regular, INK]], r.size.x, small)
			if not measure:
				_draw_lines(wl, Rect2(r.position.x, y, r.size.x, 0), small, HORIZONTAL_ALIGNMENT_LEFT)
			y += wl.size() * small * 1.2 + 3 * scale
	return y


## SPECIAL RULES: a framed parchment box with a nation-coloured title strip; each rule's name in bold italic (link
## blue, as in the card window), then its text.
func _rules_box(r: Rect2) -> void:
	var bold: Font = font("bold")
	_frame(r, px(10))
	var head: Rect2 = Rect2(r.position + Vector2(5, 5), Vector2(r.size.x - 10, px(14) + 10))
	_box(head, color, CLEAR, 0, px(7))
	_text("SPECIAL RULES", bold, px(14), head, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	var names: Array = card_rules(unit)
	var inner: Rect2 = Rect2(r.position.x + 10, head.end.y + 8, r.size.x - 20, r.end.y - head.end.y - 16)
	if names.is_empty():
		_text("No special rules.", font("italic"), px(13), inner, HORIZONTAL_ALIGNMENT_CENTER, INK)
		return
	for short: bool in [false, true]:
		var paragraphs: Array = _rule_paragraphs(names, short)
		for s in range(px(13), 10, -1):
			if _paragraphs_height(paragraphs, inner.size.x, s) <= inner.size.y:
				_draw_paragraphs(paragraphs, inner, s)
				return
	_draw_paragraphs(_rule_paragraphs(names, true), inner, 11, true)


## The rules printed on the back: the card's rules and its weapons' rules, each once, sorted. An aircraft also gets
## the rule of its unit type ("Strike Aircraft Unit" -> Strike Aircraft) when there is one.
static func card_rules(u: UnitData) -> Array:
	var seen: Dictionary = {}
	var type_rule: String = u.unit_type.trim_suffix(" Unit").strip_edges()
	if u.category == UnitData.Category.AIR and type_rule != "" and RulesDB.has(type_rule, u.nation):
		seen[type_rule] = true
	for r in u.special_rules:
		seen[String(r)] = true
	for w: WeaponData in u.weapons:
		for r in w.rules:
			seen[String(r)] = true
	var out: Array = seen.keys()
	out.sort_custom(func(a: String, b: String) -> bool: return a.naturalnocasecmp_to(b) < 0)
	return out


## [[runs]] per rule: the name in bold italic, then the text (the first sentence when `short`).
func _rule_paragraphs(names: Array, short: bool) -> Array:
	var out: Array = []
	for n: String in names:
		var text: String = RulesDB.card_text(n, unit.nation).replace("\n", " ")
		if short:
			text = first_sentence(text)
		var runs: Array = [[n + ":", font("bold_italic"), LINK]]
		if text != "":
			runs.append([" " + text, font("regular"), INK])
		out.append(runs)
	return out


## Width of runs on one line at size `s`.
static func _runs_width(runs: Array, s: int) -> float:
	var w: float = 0.0
	for run: Array in runs:
		w += (run[1] as Font).get_string_size(String(run[0]), HORIZONTAL_ALIGNMENT_LEFT, -1, s).x
	return w


## A parchment box with a nation-coloured frame (the card window's UIUtil.paper_frame).
func _frame(r: Rect2, radius: int) -> void:
	_box(r, CELL, color, 2, radius)


static func first_sentence(text: String) -> String:
	var at: int = text.find(". ")
	return text.substr(0, at + 1) if at > 0 else text


func _paragraphs_height(paragraphs: Array, width: float, s: int) -> float:
	var h: float = 0.0
	for p: Array in paragraphs:
		h += wrap_runs(p, width, s).size() * s * 1.2 + s * 0.35
	return h


func _draw_paragraphs(paragraphs: Array, r: Rect2, s: int, clip: bool = false) -> void:
	var y: float = r.position.y
	for p: Array in paragraphs:
		var lines: Array = wrap_runs(p, r.size.x, s)
		if clip:
			var room: int = int((r.end.y - y) / (s * 1.2))
			if room <= 0:
				return
			lines = lines.slice(0, room)
		_draw_lines(lines, Rect2(r.position.x, y, r.size.x, 0), s, HORIZONTAL_ALIGNMENT_LEFT)
		y += lines.size() * s * 1.2 + s * 0.35


# ------------------------------------------------------------------ text

## The biggest size from `max_size` down to `min_size` at which `text` fits `width` on one line.
static func fit_size(text: String, f: Font, max_size: int, min_size: int, width: float) -> int:
	for s in range(max_size, min_size - 1, -1):
		if f.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, s).x <= width:
			return s
	return min_size


## Splits a title in two lines of about the same width.
static func two_lines(text: String, f: Font, _width: float) -> PackedStringArray:
	var words: PackedStringArray = text.split(" ", false)
	if words.size() < 2:
		return PackedStringArray([text, ""])
	var best: int = 1
	var best_diff: float = INF
	for i in range(1, words.size()):
		var a: float = f.get_string_size(" ".join(words.slice(0, i)), HORIZONTAL_ALIGNMENT_LEFT, -1, 20).x
		var b: float = f.get_string_size(" ".join(words.slice(i)), HORIZONTAL_ALIGNMENT_LEFT, -1, 20).x
		if absf(a - b) < best_diff:
			best_diff = absf(a - b)
			best = i
	return PackedStringArray([" ".join(words.slice(0, best)), " ".join(words.slice(best))])


## Word-wraps runs of text ([[text, font, colour], ...]) to `width` at size `s`. "\n" starts a new line.
## Returns lines; each line is an Array of [x, word, font, colour].
static func wrap_runs(runs: Array, width: float, s: int) -> Array:
	var lines: Array = []
	var line: Array = []
	var x: float = 0.0
	for run: Array in runs:
		var f: Font = run[1]
		var space: float = f.get_string_size(" ", HORIZONTAL_ALIGNMENT_LEFT, -1, s).x
		var hard: PackedStringArray = String(run[0]).split("\n")
		for hi in hard.size():
			if hi > 0:
				lines.append(line)
				line = []
				x = 0.0
			var piece: String = hard[hi]
			var lead: bool = piece.begins_with(" ")
			var words: PackedStringArray = piece.split(" ", false)
			for wi in words.size():
				var word: String = words[wi]
				var ww: float = f.get_string_size(word, HORIZONTAL_ALIGNMENT_LEFT, -1, s).x
				var gap: float = space if (x > 0.0 and (wi > 0 or lead)) else 0.0
				if x > 0.0 and x + gap + ww > width:
					lines.append(line)
					line = []
					x = 0.0
					gap = 0.0
				line.append([x + gap, word, f, run[2]])
				x += gap + ww
	if not line.is_empty() or lines.is_empty():
		lines.append(line)
	return lines


func _draw_lines(lines: Array, r: Rect2, s: int, align: HorizontalAlignment) -> void:
	var y: float = r.position.y
	for line: Array in lines:
		var shift: float = 0.0
		if align != HORIZONTAL_ALIGNMENT_LEFT and not line.is_empty():
			var last: Array = line[line.size() - 1]
			var w: float = float(last[0]) + (last[2] as Font).get_string_size(String(last[1]), HORIZONTAL_ALIGNMENT_LEFT, -1, s).x
			shift = (r.size.x - w) / (2.0 if align == HORIZONTAL_ALIGNMENT_CENTER else 1.0)
		for item: Array in line:
			var f: Font = item[2]
			draw_string(f, Vector2(r.position.x + shift + float(item[0]), y + f.get_ascent(s)), String(item[1]),
					HORIZONTAL_ALIGNMENT_LEFT, -1, s, item[3])
		y += s * 1.2


## A plain text wrapped inside `r` (shrunk until it fits), centred vertically.
func _paragraph(text: String, f: Font, max_size: int, r: Rect2, align: HorizontalAlignment, c: Color) -> void:
	var s: int = max_size
	var lines: Array = wrap_runs([[text, f, c]], r.size.x, s)
	while s > 9 and (lines.size() * s * 1.2 > r.size.y or _too_wide(lines, s, r.size.x)):
		s -= 1
		lines = wrap_runs([[text, f, c]], r.size.x, s)
	var h: float = lines.size() * s * 1.2
	_draw_lines(lines, Rect2(r.position.x, r.position.y + (r.size.y - h) / 2.0, r.size.x, 0), s, align)


## A single word wider than the cell.
static func _too_wide(lines: Array, s: int, width: float) -> bool:
	for line: Array in lines:
		for item: Array in line:
			if float(item[0]) + (item[2] as Font).get_string_size(String(item[1]), HORIZONTAL_ALIGNMENT_LEFT, -1, s).x > width + 0.5:
				return true
	return false


## One line of text in `r`, centred vertically.
func _text(text: String, f: Font, s: int, r: Rect2, align: HorizontalAlignment, c: Color) -> void:
	var y: float = r.position.y + (r.size.y + f.get_ascent(s) - f.get_descent(s)) / 2.0
	draw_string(f, Vector2(r.position.x, y), text, align, r.size.x, s, c)


# ------------------------------------------------------------------ shapes and pictures

func _box(r: Rect2, fill: Color, border: Color, border_w: int, radius: int) -> void:
	var sb: StyleBoxFlat = StyleBoxFlat.new()
	sb.bg_color = fill
	sb.border_color = border
	sb.set_border_width_all(border_w)
	sb.set_corner_radius_all(radius)
	sb.anti_aliasing = true
	draw_style_box(sb, r)


## The picture fills `r`, cut to its shape.
func _cover(tex: Texture2D, r: Rect2, tint: Color = Color.WHITE) -> void:
	var ts: Vector2 = tex.get_size()
	var k: float = maxf(r.size.x / ts.x, r.size.y / ts.y)
	var src_size: Vector2 = r.size / k
	draw_texture_rect_region(tex, r, Rect2((ts - src_size) / 2.0, src_size), tint)


## The picture as big as fits inside `r`, centred.
func _contain(tex: Texture2D, r: Rect2) -> void:
	var ts: Vector2 = tex.get_size()
	var k: float = minf(r.size.x / ts.x, r.size.y / ts.y)
	var s: Vector2 = ts * k
	draw_texture_rect(tex, Rect2(r.position + (r.size - s) / 2.0, s), false)
