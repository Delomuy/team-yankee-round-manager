class_name CardPrint
extends RefCounted
## Prints cards (of an army or a whole nation) to an A4 PDF (CardPrintDialog). Every card is CARD_MM (110 x 80 mm)
## and has a front and a back (CardFace), drawn in a SubViewport and stored as JPEG pictures (PdfDocument).
## Pages are A4 landscape with 2 x 2 card places:
##   double-sided: 4 cards a page; every page of fronts is followed by a page of their backs at the mirrored place,
##                 so printed double-sided each back lands behind its front. A printer turning a landscape page over
##                 its short edge swaps left and right (the default here); over its long edge it swaps top and bottom.
##   single-sided: 2 cards a page, front and back side by side (cut out and fold or glue)
## Every card face has a thin grey outline to cut along. Drawing needs a window: it does not work headless.

const CARD_MM := Vector2(110, 80)
const GAP_MM := 6.0
const A4_MM := Vector2(210, 297)
const PAGE_MM := Vector2(297, 210)       # A4 landscape
const JPEG_QUALITY := 0.9


## All cards of a nation (also transports), sorted like the card grid.
static func cards_of_nation(nation: String) -> Array:
	var units: Array = UnitDatabase.query(nation, -1, true)
	units.sort_custom(func(a: UnitData, b: UnitData) -> bool:
		if a.is_attachment != b.is_attachment:
			return b.is_attachment
		if a.category != b.category:
			return a.category < b.category
		return a.display_name.naturalnocasecmp_to(b.display_name) < 0)
	var out: Array = []
	for u: UnitData in units:
		out.append({"unit": u})
	return out


## The cards to print for an army: [{"unit": UnitData}], in army order, with the
## cards of transports that have their own card (once each). `every_unit` = one card per unit, else one per card.
static func cards_of(army: Army, every_unit: bool) -> Array:
	var out: Array = []
	var seen: Dictionary = {}
	for e: ArmyEntry in army.entries:
		var u: UnitData = e.get_unit()
		if u == null:
			continue
		if every_unit or not seen.has(u.id):
			seen[u.id] = true
			out.append({"unit": u})
		var o: UnitOption = e.get_option()
		if o == null:
			continue
		for c in o.composition:
			var tid: String = str((c as Dictionary).get("unit_id", ""))
			var t: UnitData = UnitDatabase.get_unit(StringName(tid)) if tid != "" else null
			if t != null and not seen.has(t.id):
				seen[t.id] = true
				out.append({"unit": t})
	return out


## The 4 card places of a page (mm from the top-left): top-left, top-right, bottom-left, bottom-right.
static func places() -> Array:
	var left: float = (PAGE_MM.x - 2 * CARD_MM.x - GAP_MM) / 2.0
	var top: float = (PAGE_MM.y - 2 * CARD_MM.y - GAP_MM) / 2.0
	var out: Array = []
	for row in 2:
		for col in 2:
			out.append(Rect2(left + col * (CARD_MM.x + GAP_MM), top + row * (CARD_MM.y + GAP_MM), CARD_MM.x, CARD_MM.y))
	return out


## Where every card face goes. `flip_long_edge` (double-sided only): the printer turns the sheet over its long edge,
## so the backs swap top and bottom instead of left and right. Returns pages: [{"size": Vector2 mm, "faces":
## [{"card": index, "back": bool, "rect": Rect2 mm from the top-left}]}].
static func layout(count: int, duplex: bool, flip_long_edge: bool = false) -> Array:
	var pages: Array = []
	var spots: Array = places()
	if duplex:
		for first in range(0, count, 4):
			var fronts: Array = []
			var backs: Array = []
			for i in range(first, mini(first + 4, count)):
				var r: Rect2 = spots[i - first]
				fronts.append({"card": i, "back": false, "rect": r})
				var b: Rect2 = r
				if flip_long_edge:
					b.position.y = PAGE_MM.y - r.end.y
				else:
					b.position.x = PAGE_MM.x - r.end.x
				backs.append({"card": i, "back": true, "rect": b})
			pages.append({"size": PAGE_MM, "faces": fronts})
			pages.append({"size": PAGE_MM, "faces": backs})
	else:
		for first in range(0, count, 2):
			var faces: Array = []
			for i in range(first, mini(first + 2, count)):
				var row: int = i - first
				faces.append({"card": i, "back": false, "rect": spots[row * 2]})
				faces.append({"card": i, "back": true, "rect": spots[row * 2 + 1]})
			pages.append({"size": PAGE_MM, "faces": faces})
	return pages


## "" when card faces can be drawn here, else why not.
static func render_problem() -> String:
	if DisplayServer.get_name() == "headless":
		return Lang.t("Cards can only be drawn with a window (not in a headless run).")
	return ""


## Draws the cards and writes the PDF. `host` = a node in the tree (holds the drawing viewport); `progress` is
## called with (done, total) after every face. `png_pages` also saves every page as an A4 PNG picture next to the PDF
## ("<name> page 1.png" ..., 10 pixels per mm = 254 dpi; print it at actual size). Returns "" or the error text.
## Must be awaited.
static func export_pdf(host: Node, cards: Array, duplex: bool, path: String, progress: Callable = Callable(),
		png_pages: bool = false, flip_long_edge: bool = false) -> String:
	var problem: String = render_problem()
	if problem != "":
		return problem
	if not host.is_inside_tree():
		return Lang.t("The cards can only be drawn from a window that is open.")
	var vp: SubViewport = SubViewport.new()
	vp.size = Vector2i(CardFace.SIZE)
	vp.disable_3d = true
	vp.transparent_bg = false
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	host.add_child(vp)
	var pdf: PdfDocument = PdfDocument.new()
	var images: Dictionary = {}                 # "card index|back" -> pdf image index
	var faces: Dictionary = {}                  # "card index|back" -> Image (only for png_pages)
	var total: int = cards.size() * 2
	var done: int = 0
	for i in cards.size():
		for side: bool in [false, true]:
			var face: CardFace = CardFace.new().setup(cards[i]["unit"], side)
			vp.add_child(face)
			await RenderingServer.frame_post_draw
			await RenderingServer.frame_post_draw
			var img: Image = vp.get_texture().get_image()
			vp.remove_child(face)
			face.free()
			if img == null or img.is_empty():
				vp.queue_free()
				return Lang.t("Could not draw the card %s.") % (cards[i]["unit"] as UnitData).display_name
			img.convert(Image.FORMAT_RGB8)
			images["%d|%s" % [i, side]] = pdf.add_jpeg(img.save_jpg_to_buffer(JPEG_QUALITY), img.get_width(), img.get_height())
			if png_pages:
				faces["%d|%s" % [i, side]] = img
			done += 1
			if progress.is_valid():
				progress.call(done, total)
	vp.queue_free()
	var pages: Array = layout(cards.size(), duplex, flip_long_edge)
	for page: Dictionary in pages:
		var size: Vector2 = page["size"]
		var p: int = pdf.add_page(size.x * PdfDocument.MM, size.y * PdfDocument.MM)
		for f: Dictionary in page["faces"]:
			var r: Rect2 = f["rect"]
			var x: float = r.position.x * PdfDocument.MM
			var y: float = (size.y - r.end.y) * PdfDocument.MM     # PDF measures from the bottom
			var w: float = r.size.x * PdfDocument.MM
			var h: float = r.size.y * PdfDocument.MM
			pdf.draw_image(p, int(images["%d|%s" % [int(f["card"]), bool(f["back"])]]), x, y, w, h)
			pdf.stroke_rect(p, x, y, w, h)
	var err: String = pdf.save(path)
	if err != "" or not png_pages:
		return err
	for pi in pages.size():
		var page_img: Image = page_image(pages[pi], faces)
		var png: String = png_page_path(path, pi + 1)
		var e: Error = page_img.save_png(png)
		if e != OK:
			return Lang.t("Could not write %s (error %d)") % [png, e]
	return ""


## "<pdf name without .pdf> page N.png" next to the PDF.
static func png_page_path(pdf_path: String, number: int) -> String:
	return pdf_path.get_basename() + (" page %d.png" % number)


## One page as a picture, 10 pixels per mm (the card faces' own scale), white, with a grey cut line round each card.
## `faces` = "card index|back" -> Image of CardFace.SIZE.
static func page_image(page: Dictionary, faces: Dictionary) -> Image:
	var px: Vector2i = Vector2i((page["size"] as Vector2) * 10.0)
	var img: Image = Image.create_empty(px.x, px.y, false, Image.FORMAT_RGB8)
	img.fill(Color.WHITE)
	var grey: Color = Color(0.6, 0.6, 0.6)
	for f: Dictionary in page["faces"]:
		var r: Rect2 = f["rect"]
		var at: Vector2i = Vector2i((r.position * 10.0).round())
		var face: Image = faces.get("%d|%s" % [int(f["card"]), bool(f["back"])])
		if face != null:
			img.blit_rect(face, Rect2i(Vector2i.ZERO, face.get_size()), at)
		var s: Vector2i = Vector2i((r.size * 10.0).round())
		img.fill_rect(Rect2i(at.x - 1, at.y - 1, s.x + 2, 1), grey)
		img.fill_rect(Rect2i(at.x - 1, at.y + s.y, s.x + 2, 1), grey)
		img.fill_rect(Rect2i(at.x - 1, at.y - 1, 1, s.y + 2), grey)
		img.fill_rect(Rect2i(at.x + s.x, at.y - 1, 1, s.y + 2), grey)
	return img
