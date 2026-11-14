class_name PdfDocument
extends RefCounted
## A minimal PDF writer: pages of any size with JPEG pictures and thin rectangles (enough for printed cards,
## CardPrint). Units are PDF points (1/72 inch), measured from the bottom-left corner of the page.
##
## Use: var pdf := PdfDocument.new(); var im := pdf.add_jpeg(img.save_jpg_to_buffer(0.92), w, h)
##      var p := pdf.add_page(595.28, 841.89); pdf.draw_image(p, im, x, y, w, h); pdf.save("file.pdf")

const MM := 72.0 / 25.4               # points per millimetre

var _images: Array = []               # [{"data": PackedByteArray (JPEG), "w": int, "h": int}]
## [{"w": float, "h": float, "ops": Array of String, "images": {index: true}}]. "ops" must be a plain Array: a
## PackedStringArray taken out of a Dictionary is a copy, and appending to it changed nothing (the pages were white).
var _pages: Array = []


## Adds a JPEG picture (its pixel size `w` x `h`). Returns its index for draw_image.
func add_jpeg(jpeg: PackedByteArray, w: int, h: int) -> int:
	_images.append({"data": jpeg, "w": w, "h": h})
	return _images.size() - 1


## Adds an empty page (size in points). Returns its index.
func add_page(w: float, h: float) -> int:
	_pages.append({"w": w, "h": h, "ops": [], "images": {}})
	return _pages.size() - 1


func page_count() -> int:
	return _pages.size()


## Draws picture `image` stretched over the rectangle (points, from the bottom-left).
func draw_image(page: int, image: int, x: float, y: float, w: float, h: float) -> void:
	var p: Dictionary = _pages[page]
	(p["images"] as Dictionary)[image] = true
	(p["ops"] as Array).append("q %s 0 0 %s %s %s cm /Im%d Do Q" % [_n(w), _n(h), _n(x), _n(y), image])


## A thin grey outline (gray 0 = black, 1 = white).
func stroke_rect(page: int, x: float, y: float, w: float, h: float, gray: float = 0.6, width: float = 0.3) -> void:
	(_pages[page]["ops"] as Array).append("q %s G %s w %s %s %s %s re S Q" % [_n(gray), _n(width), _n(x), _n(y), _n(w), _n(h)])


func save(path: String) -> String:
	var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		return Lang.t("Could not write %s (error %d)") % [path, FileAccess.get_open_error()]
	f.store_buffer(to_bytes())
	f.close()
	return ""


## The whole file. Objects: 1 catalog, 2 page tree, then the pictures, then a content stream and a page per page.
func to_bytes() -> PackedByteArray:
	var out: PackedByteArray = PackedByteArray()
	var offsets: Array = []
	out.append_array("%PDF-1.4\n".to_ascii_buffer())
	out.append_array(PackedByteArray([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A]))
	var first_image: int = 3
	var first_page: int = first_image + _images.size()
	var kids: PackedStringArray = []
	for i in _pages.size():
		kids.append("%d 0 R" % (first_page + 2 * i + 1))
	_obj(out, offsets, "<< /Type /Catalog /Pages 2 0 R >>")
	_obj(out, offsets, "<< /Type /Pages /Kids [%s] /Count %d >>" % [" ".join(kids), _pages.size()])
	for im: Dictionary in _images:
		var data: PackedByteArray = im["data"]
		_stream(out, offsets, "/Type /XObject /Subtype /Image /Width %d /Height %d /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode"
				% [int(im["w"]), int(im["h"])], data)
	for i in _pages.size():
		var p: Dictionary = _pages[i]
		_stream(out, offsets, "", "\n".join(PackedStringArray(p["ops"] as Array)).to_ascii_buffer())
		var xobjects: PackedStringArray = []
		for im_index: int in (p["images"] as Dictionary):
			xobjects.append("/Im%d %d 0 R" % [im_index, first_image + im_index])
		_obj(out, offsets, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 %s %s] /Contents %d 0 R /Resources << /XObject << %s >> >> >>"
				% [_n(float(p["w"])), _n(float(p["h"])), first_page + 2 * i, " ".join(xobjects)])
	var xref_at: int = out.size()
	var xref: String = "xref\n0 %d\n0000000000 65535 f \n" % (offsets.size() + 1)
	for o: int in offsets:
		xref += "%010d 00000 n \n" % o
	xref += "trailer\n<< /Size %d /Root 1 0 R >>\nstartxref\n%d\n%%%%EOF\n" % [offsets.size() + 1, xref_at]
	out.append_array(xref.to_ascii_buffer())
	return out


func _obj(out: PackedByteArray, offsets: Array, body: String) -> void:
	offsets.append(out.size())
	out.append_array(("%d 0 obj\n%s\nendobj\n" % [offsets.size(), body]).to_ascii_buffer())


func _stream(out: PackedByteArray, offsets: Array, dict: String, data: PackedByteArray) -> void:
	offsets.append(out.size())
	out.append_array(("%d 0 obj\n<< %s /Length %d >>\nstream\n" % [offsets.size(), dict, data.size()]).to_ascii_buffer())
	out.append_array(data)
	out.append_array("\nendstream\nendobj\n".to_ascii_buffer())


## A number for the PDF: at most 3 decimals, a dot, no exponent.
static func _n(v: float) -> String:
	var s: String = "%.3f" % v
	s = s.rstrip("0").rstrip(".")
	return s if s != "" and s != "-" else "0"
