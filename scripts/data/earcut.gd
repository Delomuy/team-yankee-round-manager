class_name Earcut
extends RefCounted
## Triangulates a flat polygon with holes: a GDScript port of the "earcut" algorithm by Mapbox (ISC licence).
## Used by TokenMesh for the flat faces of 3D-printed tokens (letters have holes, the token has letters as holes).
## `Earcut.triangulate(outer, holes)` -> indices into the points outer + holes[0] + holes[1] ..., three per triangle.


class ENode:
	var i: int
	var x: float
	var y: float
	var prev: ENode
	var next: ENode
	var z: int = 0
	var prev_z: ENode
	var next_z: ENode
	var steiner: bool = false

	func _init(idx: int, px: float, py: float) -> void:
		i = idx
		x = px
		y = py


var _nodes: Array[ENode] = []
var _tris: PackedInt32Array = PackedInt32Array()


## Triangles of the polygon `outer` with the holes `holes` (Array of PackedVector2Array). Index k < outer.size() is a
## point of outer, the next ones are the points of the holes in order.
static func triangulate(outer: PackedVector2Array, holes: Array = []) -> PackedInt32Array:
	var pts: PackedVector2Array = PackedVector2Array(outer)
	var starts: Array[int] = []
	for h: PackedVector2Array in holes:
		starts.append(pts.size())
		pts.append_array(h)
	var e: Earcut = Earcut.new()
	var res: PackedInt32Array = e._run(pts, outer.size(), starts)
	e._release()
	return res


func _run(pts: PackedVector2Array, outer_len: int, hole_starts: Array[int]) -> PackedInt32Array:
	var outer_node: ENode = _linked_list(pts, 0, outer_len, true)
	if outer_node == null or outer_node.next == outer_node.prev:
		return _tris
	if not hole_starts.is_empty():
		outer_node = _eliminate_holes(pts, hole_starts, outer_node)
	var min_x: float = 0.0
	var min_y: float = 0.0
	var inv_size: float = 0.0
	if pts.size() > 80:
		min_x = INF
		min_y = INF
		var max_x: float = -INF
		var max_y: float = -INF
		for k in outer_len:
			min_x = minf(min_x, pts[k].x)
			min_y = minf(min_y, pts[k].y)
			max_x = maxf(max_x, pts[k].x)
			max_y = maxf(max_y, pts[k].y)
		inv_size = maxf(max_x - min_x, max_y - min_y)
		inv_size = 32767.0 / inv_size if inv_size != 0.0 else 0.0
	_earcut_linked(outer_node, min_x, min_y, inv_size, 0)
	return _tris


## Breaks the node cycles so they can be freed.
func _release() -> void:
	for n: ENode in _nodes:
		n.prev = null
		n.next = null
		n.prev_z = null
		n.next_z = null
	_nodes.clear()


func _linked_list(pts: PackedVector2Array, start: int, end: int, clockwise: bool) -> ENode:
	var last: ENode = null
	if clockwise == (_signed_area(pts, start, end) > 0.0):
		for k in range(start, end):
			last = _insert_node(k, pts[k], last)
	else:
		for k in range(end - 1, start - 1, -1):
			last = _insert_node(k, pts[k], last)
	if last != null and _equals(last, last.next):
		_remove_node(last)
		last = last.next
	return last


func _filter_points(start: ENode, end: ENode = null) -> ENode:
	if start == null:
		return start
	if end == null:
		end = start
	var p: ENode = start
	var again: bool = true
	while again or p != end:
		again = false
		if not p.steiner and (_equals(p, p.next) or _area(p.prev, p, p.next) == 0.0):
			_remove_node(p)
			p = p.prev
			end = p
			if p == p.next:
				break
			again = true
		else:
			p = p.next
	return end


func _earcut_linked(ear: ENode, min_x: float, min_y: float, inv_size: float, step: int) -> void:
	if ear == null:
		return
	if step == 0 and inv_size != 0.0:
		_index_curve(ear, min_x, min_y, inv_size)
	var stop: ENode = ear
	while ear.prev != ear.next:
		var prev: ENode = ear.prev
		var next: ENode = ear.next
		var is_ear: bool = _is_ear_hashed(ear, min_x, min_y, inv_size) if inv_size != 0.0 else _is_ear(ear)
		if is_ear:
			_tris.append(prev.i)
			_tris.append(ear.i)
			_tris.append(next.i)
			_remove_node(ear)
			ear = next.next
			stop = next.next
			continue
		ear = next
		if ear == stop:
			if step == 0:
				_earcut_linked(_filter_points(ear), min_x, min_y, inv_size, 1)
			elif step == 1:
				ear = _cure_local_intersections(_filter_points(ear))
				_earcut_linked(ear, min_x, min_y, inv_size, 2)
			elif step == 2:
				_split_earcut(ear, min_x, min_y, inv_size)
			break


func _is_ear(ear: ENode) -> bool:
	var a: ENode = ear.prev
	var b: ENode = ear
	var c: ENode = ear.next
	if _area(a, b, c) >= 0.0:
		return false
	var x0: float = minf(a.x, minf(b.x, c.x))
	var y0: float = minf(a.y, minf(b.y, c.y))
	var x1: float = maxf(a.x, maxf(b.x, c.x))
	var y1: float = maxf(a.y, maxf(b.y, c.y))
	var p: ENode = c.next
	while p != a:
		if p.x >= x0 and p.x <= x1 and p.y >= y0 and p.y <= y1 \
				and _point_in_triangle(a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y) and _area(p.prev, p, p.next) >= 0.0:
			return false
		p = p.next
	return true


func _is_ear_hashed(ear: ENode, min_x: float, min_y: float, inv_size: float) -> bool:
	var a: ENode = ear.prev
	var b: ENode = ear
	var c: ENode = ear.next
	if _area(a, b, c) >= 0.0:
		return false
	var x0: float = minf(a.x, minf(b.x, c.x))
	var y0: float = minf(a.y, minf(b.y, c.y))
	var x1: float = maxf(a.x, maxf(b.x, c.x))
	var y1: float = maxf(a.y, maxf(b.y, c.y))
	var min_z: int = _z_order(x0, y0, min_x, min_y, inv_size)
	var max_z: int = _z_order(x1, y1, min_x, min_y, inv_size)
	var p: ENode = ear.prev_z
	var n: ENode = ear.next_z
	while p != null and p.z >= min_z and n != null and n.z <= max_z:
		if _blocks(p, a, b, c, x0, y0, x1, y1):
			return false
		p = p.prev_z
		if _blocks(n, a, b, c, x0, y0, x1, y1):
			return false
		n = n.next_z
	while p != null and p.z >= min_z:
		if _blocks(p, a, b, c, x0, y0, x1, y1):
			return false
		p = p.prev_z
	while n != null and n.z <= max_z:
		if _blocks(n, a, b, c, x0, y0, x1, y1):
			return false
		n = n.next_z
	return true


func _blocks(p: ENode, a: ENode, b: ENode, c: ENode, x0: float, y0: float, x1: float, y1: float) -> bool:
	return p.x >= x0 and p.x <= x1 and p.y >= y0 and p.y <= y1 and p != a and p != c \
			and _point_in_triangle(a.x, a.y, b.x, b.y, c.x, c.y, p.x, p.y) and _area(p.prev, p, p.next) >= 0.0


func _cure_local_intersections(start: ENode) -> ENode:
	var p: ENode = start
	while true:
		var a: ENode = p.prev
		var b: ENode = p.next.next
		if not _equals(a, b) and _intersects(a, p, p.next, b) and _locally_inside(a, b) and _locally_inside(b, a):
			_tris.append(a.i)
			_tris.append(p.i)
			_tris.append(b.i)
			_remove_node(p)
			_remove_node(p.next)
			p = b
			start = b
		p = p.next
		if p == start:
			break
	return _filter_points(p)


func _split_earcut(start: ENode, min_x: float, min_y: float, inv_size: float) -> void:
	var a: ENode = start
	while true:
		var b: ENode = a.next.next
		while b != a.prev:
			if a.i != b.i and _is_valid_diagonal(a, b):
				var c: ENode = _split_polygon(a, b)
				a = _filter_points(a, a.next)
				c = _filter_points(c, c.next)
				_earcut_linked(a, min_x, min_y, inv_size, 0)
				_earcut_linked(c, min_x, min_y, inv_size, 0)
				return
			b = b.next
		a = a.next
		if a == start:
			break


func _eliminate_holes(pts: PackedVector2Array, hole_starts: Array[int], outer_node: ENode) -> ENode:
	var queue: Array[ENode] = []
	for k in hole_starts.size():
		var s: int = hole_starts[k]
		var e: int = hole_starts[k + 1] if k < hole_starts.size() - 1 else pts.size()
		var list: ENode = _linked_list(pts, s, e, false)
		if list == null:
			continue
		if list == list.next:
			list.steiner = true
		queue.append(_get_leftmost(list))
	queue.sort_custom(func(a: ENode, b: ENode) -> bool: return a.x < b.x)
	for h: ENode in queue:
		outer_node = _eliminate_hole(h, outer_node)
	return outer_node


func _eliminate_hole(hole: ENode, outer_node: ENode) -> ENode:
	var bridge: ENode = _find_hole_bridge(hole, outer_node)
	if bridge == null:
		return outer_node
	var bridge_reverse: ENode = _split_polygon(bridge, hole)
	_filter_points(bridge_reverse, bridge_reverse.next)
	return _filter_points(bridge, bridge.next)


func _find_hole_bridge(hole: ENode, outer_node: ENode) -> ENode:
	var p: ENode = outer_node
	var hx: float = hole.x
	var hy: float = hole.y
	var qx: float = -INF
	var m: ENode = null
	while true:
		if hy <= p.y and hy >= p.next.y and p.next.y != p.y:
			var x: float = p.x + (hy - p.y) * (p.next.x - p.x) / (p.next.y - p.y)
			if x <= hx and x > qx:
				qx = x
				m = p if p.x < p.next.x else p.next
				if x == hx:
					return m
		p = p.next
		if p == outer_node:
			break
	if m == null:
		return null
	var stop: ENode = m
	var mx: float = m.x
	var my: float = m.y
	var tan_min: float = INF
	p = m
	while true:
		if hx >= p.x and p.x >= mx and hx != p.x and _point_in_triangle(hx if hy < my else qx, hy, mx, my,
				qx if hy < my else hx, hy, p.x, p.y):
			var tan: float = absf(hy - p.y) / (hx - p.x)
			if _locally_inside(p, hole) and (tan < tan_min or (tan == tan_min and (p.x > m.x
					or (p.x == m.x and _sector_contains_sector(m, p))))):
				m = p
				tan_min = tan
		p = p.next
		if p == stop:
			break
	return m


func _sector_contains_sector(m: ENode, p: ENode) -> bool:
	return _area(m.prev, m, p.prev) < 0.0 and _area(p.next, m, m.next) < 0.0


func _index_curve(start: ENode, min_x: float, min_y: float, inv_size: float) -> void:
	var p: ENode = start
	while true:
		if p.z == 0:
			p.z = _z_order(p.x, p.y, min_x, min_y, inv_size)
		p.prev_z = p.prev
		p.next_z = p.next
		p = p.next
		if p == start:
			break
	p.prev_z.next_z = null
	p.prev_z = null
	_sort_linked(p)


## Merge sort of the z-order list (Simon Tatham's linked list sort).
func _sort_linked(list: ENode) -> ENode:
	var in_size: int = 1
	while true:
		var p: ENode = list
		list = null
		var tail: ENode = null
		var num_merges: int = 0
		while p != null:
			num_merges += 1
			var q: ENode = p
			var p_size: int = 0
			for _k in in_size:
				p_size += 1
				q = q.next_z
				if q == null:
					break
			var q_size: int = in_size
			while p_size > 0 or (q_size > 0 and q != null):
				var e: ENode
				if p_size != 0 and (q_size == 0 or q == null or p.z <= q.z):
					e = p
					p = p.next_z
					p_size -= 1
				else:
					e = q
					q = q.next_z
					q_size -= 1
				if tail != null:
					tail.next_z = e
				else:
					list = e
				e.prev_z = tail
				tail = e
			p = q
		tail.next_z = null
		in_size *= 2
		if num_merges <= 1:
			break
	return list


static func _z_order(px: float, py: float, min_x: float, min_y: float, inv_size: float) -> int:
	var x: int = int((px - min_x) * inv_size)
	var y: int = int((py - min_y) * inv_size)
	x = (x | (x << 8)) & 0x00FF00FF
	x = (x | (x << 4)) & 0x0F0F0F0F
	x = (x | (x << 2)) & 0x33333333
	x = (x | (x << 1)) & 0x55555555
	y = (y | (y << 8)) & 0x00FF00FF
	y = (y | (y << 4)) & 0x0F0F0F0F
	y = (y | (y << 2)) & 0x33333333
	y = (y | (y << 1)) & 0x55555555
	return x | (y << 1)


func _get_leftmost(start: ENode) -> ENode:
	var p: ENode = start
	var leftmost: ENode = start
	while true:
		if p.x < leftmost.x or (p.x == leftmost.x and p.y < leftmost.y):
			leftmost = p
		p = p.next
		if p == start:
			break
	return leftmost


static func _point_in_triangle(ax: float, ay: float, bx: float, by: float, cx: float, cy: float, px: float, py: float) -> bool:
	return (cx - px) * (ay - py) >= (ax - px) * (cy - py) \
			and (ax - px) * (by - py) >= (bx - px) * (ay - py) \
			and (bx - px) * (cy - py) >= (cx - px) * (by - py)


func _is_valid_diagonal(a: ENode, b: ENode) -> bool:
	return a.next.i != b.i and a.prev.i != b.i and not _intersects_polygon(a, b) \
			and ((_locally_inside(a, b) and _locally_inside(b, a) and _middle_inside(a, b)
				and (_area(a.prev, a, b.prev) != 0.0 or _area(a, b.prev, b) != 0.0))
				or (_equals(a, b) and _area(a.prev, a, a.next) > 0.0 and _area(b.prev, b, b.next) > 0.0))


static func _area(p: ENode, q: ENode, r: ENode) -> float:
	return (q.y - p.y) * (r.x - q.x) - (q.x - p.x) * (r.y - q.y)


static func _equals(p1: ENode, p2: ENode) -> bool:
	return p1.x == p2.x and p1.y == p2.y


func _intersects(p1: ENode, q1: ENode, p2: ENode, q2: ENode) -> bool:
	var o1: int = int(signf(_area(p1, q1, p2)))
	var o2: int = int(signf(_area(p1, q1, q2)))
	var o3: int = int(signf(_area(p2, q2, p1)))
	var o4: int = int(signf(_area(p2, q2, q1)))
	if o1 != o2 and o3 != o4:
		return true
	if o1 == 0 and _on_segment(p1, p2, q1):
		return true
	if o2 == 0 and _on_segment(p1, q2, q1):
		return true
	if o3 == 0 and _on_segment(p2, p1, q2):
		return true
	if o4 == 0 and _on_segment(p2, q1, q2):
		return true
	return false


static func _on_segment(p: ENode, q: ENode, r: ENode) -> bool:
	return q.x <= maxf(p.x, r.x) and q.x >= minf(p.x, r.x) and q.y <= maxf(p.y, r.y) and q.y >= minf(p.y, r.y)


func _intersects_polygon(a: ENode, b: ENode) -> bool:
	var p: ENode = a
	while true:
		if p.i != a.i and p.next.i != a.i and p.i != b.i and p.next.i != b.i and _intersects(p, p.next, a, b):
			return true
		p = p.next
		if p == a:
			break
	return false


func _locally_inside(a: ENode, b: ENode) -> bool:
	if _area(a.prev, a, a.next) < 0.0:
		return _area(a, b, a.next) >= 0.0 and _area(a, a.prev, b) >= 0.0
	return _area(a, b, a.prev) < 0.0 or _area(a, a.next, b) < 0.0


func _middle_inside(a: ENode, b: ENode) -> bool:
	var p: ENode = a
	var inside: bool = false
	var px: float = (a.x + b.x) / 2.0
	var py: float = (a.y + b.y) / 2.0
	while true:
		if ((p.y > py) != (p.next.y > py)) and p.next.y != p.y \
				and (px < (p.next.x - p.x) * (py - p.y) / (p.next.y - p.y) + p.x):
			inside = not inside
		p = p.next
		if p == a:
			break
	return inside


func _split_polygon(a: ENode, b: ENode) -> ENode:
	var a2: ENode = _new_node(a.i, a.x, a.y)
	var b2: ENode = _new_node(b.i, b.x, b.y)
	var an: ENode = a.next
	var bp: ENode = b.prev
	a.next = b
	b.prev = a
	a2.next = an
	an.prev = a2
	b2.next = a2
	a2.prev = b2
	bp.next = b2
	b2.prev = bp
	return b2


func _new_node(idx: int, px: float, py: float) -> ENode:
	var n: ENode = ENode.new(idx, px, py)
	_nodes.append(n)
	return n


func _insert_node(idx: int, pt: Vector2, last: ENode) -> ENode:
	var p: ENode = _new_node(idx, pt.x, pt.y)
	if last == null:
		p.prev = p
		p.next = p
	else:
		p.next = last.next
		p.prev = last
		last.next.prev = p
		last.next = p
	return p


func _remove_node(p: ENode) -> void:
	p.next.prev = p.prev
	p.prev.next = p.next
	if p.prev_z != null:
		p.prev_z.next_z = p.next_z
	if p.next_z != null:
		p.next_z.prev_z = p.prev_z


static func _signed_area(pts: PackedVector2Array, start: int, end: int) -> float:
	var sum: float = 0.0
	var j: int = end - 1
	for k in range(start, end):
		sum += (pts[j].x - pts[k].x) * (pts[k].y + pts[j].y)
		j = k
	return sum
