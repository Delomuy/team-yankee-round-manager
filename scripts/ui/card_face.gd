class_name CardFace
extends Control
## One side of a printed unit card, drawn in code at 10 pixels per millimetre (SIZE = a 110 x 80 mm card), laid out
## like the Team Yankee force-builder page (relevant docs / "American Force.html": Helvetica Neue / Arial everywhere,
## bold headings and table cells, italic notes; sizes are multiples of BASE like the page's em sizes):
##   front: the nation flag behind a parchment page, a title bar with the name between two emblems, the picture on
##          the left with the unit type line, Courage / Skill pills, Is Hit On and the save or the armour drawn over its
##          right side, the movement bar and the weapons table. The picture's size and place can be changed per card
##          (PrintAssets.picture_layout, set in CardReviewDialog).
##   back:  the same frame; on the left the picture, the name, the sizes with their points and the upgrades; on the
##          right SPECIAL RULES with the rule texts (RulesDB.card_text)
## Texts shrink to fit their boxes. CardPrint renders faces in a SubViewport and puts them in a PDF.
##
## Use: CardFace.new().setup(unit, back)

const SIZE := Vector2(1100, 800)
const MARGIN := 22.0                  # how much of the flag shows around the parchment
const PAD := 12.0                     # space inside the parchment
const BASE := 22                      # 1em of the web page (its 14px body text), in card pixels
const RED := Color(0.745, 0.122, 0.141)
const INK := Color(0.08, 0.08, 0.08)
const WHITE := Color(1, 1, 1)
const ZEBRA := Color(0.933, 0.933, 0.933)
## Default width of the front picture, as a share of the card's inner width (scaled by the card's picture size).
const PICTURE_WIDTH := 0.5
const LINE := Color(0.75, 0.75, 0.75)
const CLEAR := Color(0, 0, 0, 0)
const PAPER_FALLBACK := Color(0.93, 0.9, 0.82)
const FONT_NAMES := ["Helvetica Neue", "Helvetica", "Arial", "Liberation Sans", "DejaVu Sans"]

var unit: UnitData
var back: bool = false
var color: Color = Color(0.3, 0.3, 0.3)
var flag: Texture2D
var emblem: Texture2D
var picture: Texture2D
## The front picture's size (1 = PICTURE_WIDTH) and shift in card pixels; from PrintAssets.picture_layout.
var picture_scale: float = 1.0
var picture_offset: Vector2 = Vector2.ZERO

static var _fonts: Dictionary = {}


func setup(u: UnitData, show_back: bool) -> CardFace:
	unit = u
	back = show_back
	color = CardTile.nation_color_for(u.nation)
	flag = PrintAssets.flag_texture(u.nation)
	emblem = PrintAssets.emblem_texture(u.nation, PrintAssets.emblem_for(u))
	picture = CardImages.get_texture(String(u.id))
	var lay: Dictionary = PrintAssets.picture_layout(String(u.id))
	picture_scale = float(lay["scale"])
	picture_offset = Vector2(float(lay["x"]), float(lay["y"]))
	size = SIZE
	custom_minimum_size = SIZE
	return self


## Fonts by kind: "bold" (headings, tables, sizes), "regular" (upgrade and rule texts), "italic" (weapon notes),
## "bold_italic" (rule names). All Helvetica Neue / Helvetica / Arial, like the web page.
static func font(kind: String) -> Font:
	if _fonts.has(kind):
		return _fonts[kind]
	var f: SystemFont = SystemFont.new()
	f.font_names = PackedStringArray(FONT_NAMES)
	f.font_weight = 700 if kind.begins_with("bold") else 400
	f.font_italic = kind.ends_with("italic")
	_fonts[kind] = f
	return f


## `em` times the page's 1em, in pixels.
static func em(e: float) -> int:
	return int(round(BASE * e))


func _draw() -> void:
	if unit == null:
		return
	var page: Rect2 = Rect2(MARGIN, MARGIN, SIZE.x - 2 * MARGIN, SIZE.y - 2 * MARGIN)
	_background(page)
	var title: Rect2 = Rect2(page.position.x + PAD, page.position.y + PAD, page.size.x - 2 * PAD, 92)
	_title_bar(title)
	var body: Rect2 = Rect2(title.position.x, title.end.y + 8, title.size.x, page.end.y - PAD - title.end.y - 8)
	if back:
		_back_side(body)
	else:
		_front_side(body)


# ------------------------------------------------------------------ frame

func _background(page: Rect2) -> void:
	if flag != null:
		_cover(flag, Rect2(Vector2.ZERO, SIZE))
	else:
		draw_rect(Rect2(Vector2.ZERO, SIZE), color.darkened(0.35))
	var paper: Texture2D = Paper.texture()
	if paper != null:
		_cover(paper, page)
	else:
		draw_rect(page, PAPER_FALLBACK)
	draw_rect(page, Color(0, 0, 0, 0.45), false, 2.0)


## The page's UnitHeading: "Team Yankee" (1em) over the name (2em), both upper case, between the emblems.
func _title_bar(r: Rect2) -> void:
	_box(r, color, color.lightened(0.45), 3, 20)
	var side: float = r.size.y - 18
	var text_rect: Rect2 = r.grow_individual(-20, -6, -20, -6)
	if emblem != null:
		_contain(emblem, Rect2(r.position.x + 12, r.position.y + 9, side, side))
		_contain(emblem, Rect2(r.end.x - 12 - side, r.position.y + 9, side, side))
		text_rect = r.grow_individual(-(side + 24), -6, -(side + 24), -6)
	var bold: Font = font("bold")
	var small: int = em(0.9)
	_text("TEAM YANKEE", font("regular"), small, Rect2(text_rect.position, Vector2(text_rect.size.x, small + 4)),
			HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	var name_rect: Rect2 = Rect2(text_rect.position.x, text_rect.position.y + small + 4, text_rect.size.x, text_rect.size.y - small - 4)
	var name: String = unit.display_name.to_upper()
	var s: int = fit_size(name, bold, em(2.0), em(1.3), name_rect.size.x)
	if bold.get_string_size(name, HORIZONTAL_ALIGNMENT_LEFT, -1, s).x <= name_rect.size.x:
		_text(name, bold, s, name_rect, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		return
	var lines: PackedStringArray = two_lines(name, bold, name_rect.size.x)
	s = mini(fit_size(lines[0], bold, em(1.5), 12, name_rect.size.x), fit_size(lines[1], bold, em(1.5), 12, name_rect.size.x))
	s = mini(s, int(name_rect.size.y / 2.1))
	var h: float = name_rect.size.y / 2.0
	_text(lines[0], bold, s, Rect2(name_rect.position, Vector2(name_rect.size.x, h)), HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	_text(lines[1], bold, s, Rect2(name_rect.position + Vector2(0, h), Vector2(name_rect.size.x, h)), HORIZONTAL_ALIGNMENT_CENTER, WHITE)


# ------------------------------------------------------------------ front

func _front_side(r: Rect2) -> void:
	var bold: Font = font("bold")
	# the picture / stats area gives up height to the weapons table when there are more than four weapons
	var top_h: float = clampf(262.0 - maxf(unit.weapons.size() - 4, 0) * 30.0, 210.0, 262.0)
	var top: Rect2 = Rect2(r.position, Vector2(r.size.x, top_h))
	var stats: Rect2 = Rect2(r.position.x + r.size.x * 0.5, top.position.y, r.size.x * 0.5, top_h)
	# the picture sits on the left, behind the stat boxes when it is big enough to reach them
	if picture != null:
		_big_picture(picture, top, r.size.x * PICTURE_WIDTH, picture_scale, picture_offset)
	var parts: PackedStringArray = [unit.unit_type.to_upper()]
	for rule in unit.special_rules:
		parts.append(String(rule).to_upper())
	var type_line: String = "• " + " • ".join(parts) + " •"
	var type_rect: Rect2 = Rect2(stats.position, Vector2(stats.size.x, em(1.2)))
	_paragraph(type_line, bold, em(0.8), type_rect, HORIZONTAL_ALIGNMENT_CENTER, INK)
	var pills: Rect2 = Rect2(stats.position.x, type_rect.end.y + 4, stats.size.x, stats.end.y - type_rect.end.y - 4)
	var used: float = _pills(pills)
	var boxes: Rect2 = Rect2(stats.position.x, used + 6, stats.size.x, stats.end.y - used - 6)
	if unit.get("armour_front") != null:
		_armour_boxes(boxes)
	else:
		_hit_save_boxes(boxes)

	var move_rect: Rect2 = Rect2(r.position.x, top.end.y + 8, r.size.x, 64)
	_movement(move_rect)
	var weapons_rect: Rect2 = Rect2(r.position.x, move_rect.end.y + 8, r.size.x, r.end.y - move_rect.end.y - 8)
	_weapons(weapons_rect)


## Courage / Skill pills with Morale, Rally / Remount, Assault / Counterattack under them, in one white box like
## the page's UTopCSOuter. Returns the bottom.
func _pills(r: Rect2) -> float:
	var bold: Font = font("bold")
	var half: float = (r.size.x - 8) / 2.0
	var left_lines: Array = [["MORALE", unit.morale]]
	if unit.rally > 0:
		left_lines.append(["RALLY", unit.rally])
	if unit.remount > 0:
		left_lines.append(["REMOUNT", unit.remount])
	var right_lines: Array = []
	if unit.category != UnitData.Category.AIR:
		right_lines = [["ASSAULT", unit.assault], ["COUNTERATTACK", unit.counterattack]]
	var rows: int = maxi(left_lines.size(), right_lines.size())
	var line_h: float = em(0.8) * 1.4
	var pill_h: float = em(1.0) + 12
	var outer: Rect2 = Rect2(r.position, Vector2(r.size.x, pill_h + 6 + rows * line_h + 4))
	_box(outer, WHITE, color, 2, 10)
	for col in 2:
		var x: float = r.position.x + 3 + col * (half + 2)
		var lines: Array = left_lines if col == 0 else right_lines
		var head: String = "%s %s" % ["COURAGE" if col == 0 else "SKILL", CardView._stat(unit.courage if col == 0 else unit.skill)]
		var pill: Rect2 = Rect2(x, r.position.y + 3, half, pill_h)
		_box(pill, RED, CLEAR, 0, 8)
		_text(head, bold, fit_size(head, bold, em(1.0), 10, half - 10), pill, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		for i in lines.size():
			var p: Array = lines[i]
			var t: String = "%s %s" % [String(p[0]), CardView._stat(int(p[1]))]
			_text(t, bold, fit_size(t, bold, em(0.8), 9, half - 6),
					Rect2(x, pill.end.y + 4 + i * line_h, half, line_h), HORIZONTAL_ALIGNMENT_CENTER, INK)
	return outer.end.y


## A white box with a header strip in the nation colour (1em, upper case) and a big value (1.4em), like the page's
## ISIHOOut boxes.
func _stat_box(r: Rect2, title: String, value: String) -> void:
	var bold: Font = font("bold")
	_box(r, WHITE, color, 2, 10)
	var head: Rect2 = Rect2(r.position + Vector2(3, 3), Vector2(r.size.x - 6, em(1.0) + 10))
	_box(head, color, CLEAR, 0, 8)
	_text(title, bold, fit_size(title, bold, em(1.0), 9, head.size.x - 8), head, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	var rest: Rect2 = Rect2(r.position.x, head.end.y, r.size.x, r.end.y - head.end.y)
	_text(value, bold, mini(em(1.6), int(rest.size.y * 0.8)), rest, HORIZONTAL_ALIGNMENT_CENTER, INK)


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


## The page's ArmorSave box: "IS HIT ON n+" in a white pill on the nation colour, then Front / Side / Top.
func _armour_boxes(r: Rect2) -> void:
	var bold: Font = font("bold")
	_box(r, color, color, 2, 10)
	var hit: String = "IS HIT ON %s" % CardView._stat(unit.is_hit_on)
	var pill_w: float = minf(r.size.x * 0.6, bold.get_string_size(hit, HORIZONTAL_ALIGNMENT_LEFT, -1, em(1.1)).x + 30)
	var pill: Rect2 = Rect2(r.position.x + (r.size.x - pill_w) / 2.0, r.position.y + 4, pill_w, em(1.1) + 8)
	_box(pill, WHITE, CLEAR, 0, 8)
	_text(hit, bold, fit_size(hit, bold, em(1.1), 9, pill_w - 10), pill, HORIZONTAL_ALIGNMENT_CENTER, INK)
	var table: Rect2 = Rect2(r.position.x + 4, pill.end.y + 4, r.size.x - 8, r.end.y - pill.end.y - 8)
	var head_h: float = em(1.2) + 6
	var col_w: float = table.size.x / 3.0
	var heads: Array = ["FRONT", "SIDE", "TOP"]
	var values: Array = [unit.get("armour_front"), unit.get("armour_side"), unit.get("armour_top")]
	var cells: Rect2 = Rect2(table.position.x, table.position.y + head_h, table.size.x, table.size.y - head_h)
	_box(cells, WHITE, CLEAR, 0, 8)
	for i in 3:
		var x: float = table.position.x + i * col_w
		_text(String(heads[i]), bold, em(1.2), Rect2(x, table.position.y, col_w, head_h), HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		_text(str(values[i]), bold, mini(em(1.6), int(cells.size.y * 0.8)), Rect2(x, cells.position.y, col_w, cells.size.y),
				HORIZONTAL_ALIGNMENT_CENTER, INK)
		if i > 0:
			draw_line(Vector2(x, cells.position.y), Vector2(x, cells.end.y), color, 2.0)


## The page's movement table: headings 0.8em bold, values 1em bold.
func _movement(r: Rect2) -> void:
	var bold: Font = font("bold")
	_box(r, WHITE, color, 2, 10)
	var head: Rect2 = Rect2(r.position + Vector2(2, 2), Vector2(r.size.x - 4, em(0.8) + 12))
	_box(head, color, CLEAR, 0, 8)
	var widths: Array = [0.19, 0.19, 0.25, 0.19, 0.18]
	var heads: Array = ["TACTICAL", "TERRAIN DASH", "CROSS COUNTRY DASH", "ROAD DASH", "CROSS"]
	var values: Array = [CardView._move(unit.tactical), CardView._move(unit.terrain_dash), CardView._move(unit.cross_dash),
			CardView._move(unit.road_dash), CardView._stat(unit.cross_skill).to_upper()]
	var x: float = head.position.x
	var row: Rect2 = Rect2(r.position.x, head.end.y, r.size.x, r.end.y - head.end.y)
	var unlimited: bool = unit.tactical == UnitData.AUTO and unit.terrain_dash == UnitData.AUTO \
			and unit.cross_dash == UnitData.AUTO and unit.road_dash == UnitData.AUTO
	for i in 5:
		var w: float = head.size.x * float(widths[i])
		_text(String(heads[i]), bold, fit_size(String(heads[i]), bold, em(0.8), 9, w - 8), Rect2(x, head.position.y, w, head.size.y),
				HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		if not unlimited or i == 4:
			var v: String = String(values[i])
			_text(v, bold, fit_size(v, bold, em(1.0), 10, w - 10), Rect2(x, row.position.y, w, row.size.y), HORIZONTAL_ALIGNMENT_CENTER, INK)
		if i > 0 and (not unlimited or i == 4):
			draw_line(Vector2(x, row.position.y), Vector2(x, row.end.y - 2), color, 2.0)
		x += w
	if unlimited:
		var span: float = head.size.x * (1.0 - float(widths[4]))
		var line_y: float = row.position.y + row.size.y / 2.0
		_text("UNLIMITED", bold, em(1.0), Rect2(head.position.x, row.position.y, span, row.size.y), HORIZONTAL_ALIGNMENT_CENTER, INK)
		var tw: float = bold.get_string_size("UNLIMITED", HORIZONTAL_ALIGNMENT_LEFT, -1, em(1.0)).x
		draw_line(Vector2(head.position.x + 20, line_y), Vector2(head.position.x + span / 2 - tw / 2 - 14, line_y), INK, 2.0)
		draw_line(Vector2(head.position.x + span / 2 + tw / 2 + 14, line_y), Vector2(head.position.x + span - 20, line_y), INK, 2.0)


## The page's weapons table: headings 0.8em bold upper case, rows 0.9em bold, notes 0.8em italic.
func _weapons(r: Rect2) -> void:
	var bold: Font = font("bold")
	var italic: Font = font("italic")
	_box(r, WHITE, color, 2, 10)
	var widths: Array = [0.26, 0.13, 0.075, 0.075, 0.085, 0.085, 0.29]
	var heads: Array = ["WEAPON", "RANGE", "HALTED", "MOVING", "ANTI-TANK", "FIRE-POWER", "NOTES"]
	var head: Rect2 = Rect2(r.position + Vector2(2, 2), Vector2(r.size.x - 4, em(0.8) * 2 + 10))
	_box(head, color, CLEAR, 0, 8)
	var xs: Array = []
	var x: float = head.position.x
	for i in widths.size():
		xs.append(x)
		var w: float = head.size.x * float(widths[i])
		var hr: Rect2 = Rect2(x + 4, head.position.y + head.size.y * 0.45, w - 8, head.size.y * 0.55)
		_text(String(heads[i]), bold, fit_size(String(heads[i]), bold, em(0.8), 8, w - 10), hr,
				HORIZONTAL_ALIGNMENT_LEFT if i == 0 or i == 6 else HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		x += w
	xs.append(x)
	_text("ROF", bold, em(0.8), Rect2(float(xs[2]), head.position.y + 2, float(xs[4]) - float(xs[2]), head.size.y * 0.45),
			HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	var rows: Array = unit.weapons
	if rows.is_empty():
		_text("No weapons", italic, em(0.9), Rect2(r.position.x, head.end.y, r.size.x, r.end.y - head.end.y), HORIZONTAL_ALIGNMENT_CENTER, INK)
		return
	var avail: float = r.end.y - head.end.y - 4
	var row_h: float = minf(em(0.9) * 2.6, avail / rows.size())
	var y: float = head.end.y + 1
	for wi in rows.size():
		var w: WeaponData = rows[wi]
		var rr: Rect2 = Rect2(head.position.x, y, head.size.x, row_h)
		if wi % 2 == 1:
			draw_rect(rr, ZEBRA)
		var cells: Array = [w.weapon_name, UnitSheet._range_text(w), CardView._rof(w, false), CardView._rof(w, true),
				str(w.anti_tank) if w.anti_tank > 0 else "-", CardView._stat(w.firepower), ", ".join(w.rules)]
		for ci in cells.size():
			var cx: float = float(xs[ci])
			var cw: float = float(xs[ci + 1]) - cx
			var text: String = String(cells[ci])
			if (w.salvo or w.artillery) and ci == 3:
				continue
			if (w.salvo or w.artillery) and ci == 2:
				cw = float(xs[4]) - cx
				text = text.to_upper()
			var cell: Rect2 = Rect2(cx + 4, y, cw - 8, row_h)
			var f: Font = italic if ci == 6 else bold
			var align: HorizontalAlignment = HORIZONTAL_ALIGNMENT_LEFT if ci == 0 or ci == 6 else HORIZONTAL_ALIGNMENT_CENTER
			_paragraph(text, f, em(0.8) if ci == 6 else em(0.9), cell, align, INK)
		y += row_h
	for ci in range(1, xs.size() - 1):
		if ci == 3:
			continue
		draw_line(Vector2(float(xs[ci]), head.end.y), Vector2(float(xs[ci]), y - 2), color, 1.5)


# ------------------------------------------------------------------ back

func _back_side(r: Rect2) -> void:
	var left: Rect2 = Rect2(r.position, Vector2(r.size.x * 0.44, r.size.y))
	var right: Rect2 = Rect2(left.end.x + 14, r.position.y, r.end.x - left.end.x - 14, r.size.y - em(0.9) - 6)
	_options_box(left)
	_rules_box(right)
	_text(String(unit.id), font("bold"), em(0.9), Rect2(right.position.x, right.end.y + 2, right.size.x, em(0.9) + 4),
			HORIZONTAL_ALIGNMENT_RIGHT, INK)


func _options_box(r: Rect2) -> void:
	_box(r, WHITE, color, 2, 12)
	var inner: Rect2 = r.grow(-10)
	for scale: float in [1.0, 0.9, 0.8, 0.7, 0.6, 0.5]:
		if _options_content(inner, scale, true) <= inner.end.y:
			_options_content(inner, scale, false)
			return
	_options_content(inner, 0.45, false)


## Draws (or only measures, `measure`) the picture, the name (1.2em), the sizes (0.9em bold) and the upgrades.
## Returns the bottom.
func _options_content(r: Rect2, scale: float, measure: bool) -> float:
	var bold: Font = font("bold")
	var regular: Font = font("regular")
	var y: float = r.position.y
	var pic_h: float = 150.0 * scale
	if picture != null:
		if not measure:
			_contain(picture, Rect2(r.position.x, y, r.size.x, pic_h))
		y += pic_h + 4
	var name_size: int = int(em(1.2) * scale)
	var name_lines: Array = wrap_runs([[unit.display_name.to_upper(), bold, INK]], r.size.x, name_size)
	if not measure:
		_draw_lines(name_lines, Rect2(r.position.x, y, r.size.x, 0), name_size, HORIZONTAL_ALIGNMENT_CENTER)
	y += name_lines.size() * name_size * 1.2 + 8 * scale
	var badge_w: float = 150.0 * scale
	var text_size: int = int(em(0.9) * scale)
	for i in unit.options.size():
		var o: UnitOption = unit.options[i]
		var lines: PackedStringArray = []
		if o.composition.is_empty():
			lines = o.label.split(" + ")
		else:
			for c in o.composition:
				lines.append("%dx %s" % [int((c as Dictionary).get("count", 1)), str((c as Dictionary).get("name", ""))])
		var wrapped: Array = wrap_runs([["\n".join(lines), bold, INK]], r.size.x - badge_w - 10, text_size)
		var h: float = maxf(wrapped.size() * text_size * 1.2, 34 * scale)
		if not measure:
			_draw_lines(wrapped, Rect2(r.position.x, y + (h - wrapped.size() * text_size * 1.2) / 2.0, r.size.x - badge_w - 10, 0),
					text_size, HORIZONTAL_ALIGNMENT_LEFT)
			var badge: Rect2 = Rect2(r.end.x - badge_w, y + (h - 34 * scale) / 2.0, badge_w, 34 * scale)
			_box(badge, color, CLEAR, 0, 8)
			var pts: String = Lang.t("%d POINTS") % o.cost(ArmyManager.use_dynamic_points)
			_text(pts, bold, fit_size(pts, bold, int(em(0.9) * scale), 8, badge_w - 10), badge, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
		y += h + 8 * scale
	if not unit.upgrades.is_empty():
		var small: int = int(em(0.8) * scale)
		y += 2 * scale
		if not measure:
			_text("OPTIONS", bold, int(em(0.9) * scale), Rect2(r.position.x, y, r.size.x, em(0.9) * scale + 4), HORIZONTAL_ALIGNMENT_LEFT, INK)
		y += em(0.9) * scale + 6
		for i in unit.upgrades.size():
			var up: Dictionary = unit.upgrades[i]
			var text: String = "%s (%s)" % [str(up.get("text", "")), unit.upgrade_price_text(i)]
			var wl: Array = wrap_runs([["• " + text, regular, INK]], r.size.x, small)
			if not measure:
				_draw_lines(wl, Rect2(r.position.x, y, r.size.x, 0), small, HORIZONTAL_ALIGNMENT_LEFT)
			y += wl.size() * small * 1.2 + 3 * scale
	return y


func _rules_box(r: Rect2) -> void:
	var bold: Font = font("bold")
	var head: Rect2 = Rect2(r.position, Vector2(r.size.x, em(1.1) + 14))
	var body: Rect2 = Rect2(r.position.x, head.end.y - 6, r.size.x, r.end.y - head.end.y + 6)
	_box(body, WHITE, color, 2, 10)
	_box(head, color, color.lightened(0.45), 2, 12)
	_text("SPECIAL RULES", bold, em(1.1), head, HORIZONTAL_ALIGNMENT_CENTER, WHITE)
	var names: Array = card_rules(unit)
	var inner: Rect2 = body.grow_individual(-12, -14, -12, -10)
	if names.is_empty():
		_text("No special rules.", font("italic"), em(0.9), inner, HORIZONTAL_ALIGNMENT_CENTER, INK)
		return
	for short: bool in [false, true]:
		var paragraphs: Array = _rule_paragraphs(names, short)
		for s in range(em(0.9), 10, -1):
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
		var runs: Array = [[n + ":", font("bold_italic"), INK]]
		if text != "":
			runs.append([" " + text, font("regular"), INK])
		out.append(runs)
	return out


## The front picture: at scale 1 as big as fits `max_width` wide and the area's height, times `scale`; against the left
## side of `area` and centred on it vertically, then moved by `offset`. Whatever sticks out of the area is cut off
## (the pictures fade out at their edges).
func _big_picture(tex: Texture2D, area: Rect2, max_width: float, scale: float = 1.0, offset: Vector2 = Vector2.ZERO) -> void:
	var ts: Vector2 = tex.get_size()
	var k: float = minf(max_width / ts.x, area.size.y / ts.y) * scale
	var s: Vector2 = ts * k
	var dest: Rect2 = Rect2(area.position.x + offset.x, area.position.y + (area.size.y - s.y) / 2.0 + offset.y, s.x, s.y)
	var shown: Rect2 = dest.intersection(area)
	if shown.size.x <= 0 or shown.size.y <= 0:
		return
	var src: Rect2 = Rect2((shown.position - dest.position) / k, shown.size / k)
	draw_texture_rect_region(tex, shown, src)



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
func _cover(tex: Texture2D, r: Rect2) -> void:
	var ts: Vector2 = tex.get_size()
	var k: float = maxf(r.size.x / ts.x, r.size.y / ts.y)
	var src_size: Vector2 = r.size / k
	draw_texture_rect_region(tex, r, Rect2((ts - src_size) / 2.0, src_size))


## The picture as big as fits inside `r`, centred.
func _contain(tex: Texture2D, r: Rect2) -> void:
	var ts: Vector2 = tex.get_size()
	var k: float = minf(r.size.x / ts.x, r.size.y / ts.y)
	var s: Vector2 = ts * k
	draw_texture_rect(tex, Rect2(r.position + (r.size - s) / 2.0, s), false)
