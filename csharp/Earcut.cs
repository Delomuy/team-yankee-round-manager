using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

using TYHelper;

/// <summary>
/// Triangulates a flat polygon with holes: a port of the "earcut" algorithm by Mapbox (ISC licence).
/// Used by TokenMesh for the flat faces of 3D-printed tokens. GDScript calls the static triangulate.
/// </summary>
[GlobalClass]
public partial class Earcut : RefCounted
{
	private sealed class Node
	{
		public readonly int I;
		public readonly double X, Y;
		public Node Prev, Next, PrevZ, NextZ;
		public int Z;
		public bool Steiner;

		public Node(int i, double x, double y)
		{
			I = i;
			X = x;
			Y = y;
		}
	}

	/// <summary>For GDScript: indices into the points outer + holes[0] + holes[1] ..., three per triangle (pass [] for
	/// no holes).</summary>
	public static int[] triangulate(Vector2[] outer, Godot.Collections.Array holes) =>
			Indices(outer, holes.Select(h => h.AsVector2Array()), out _);

	/// <summary>Indices into outer + holes[0] + holes[1] ..., three per triangle.</summary>
	public int[] Triangulate(Vector2[] outer, Godot.Collections.Array holes) =>
			Indices(outer, holes.Select(h => h.AsVector2Array()), out _);

	/// <summary>The same for C# callers; `points` = outer and the holes in one list, which the indices are into.</summary>
	internal static int[] Indices(Vector2[] outer, IEnumerable<Vector2[]> holes, out Vector2[] points)
	{
		var all = new List<Vector2>(outer);
		var starts = new List<int>();
		foreach (Vector2[] hole in holes)
		{
			starts.Add(all.Count);
			all.AddRange(hole);
		}
		points = all.ToArray();
		return new Run(points).Triangles(outer.Length, starts);
	}

	private sealed class Run
	{
		private readonly Vector2[] _pts;
		private readonly List<int> _tris = new();
		private double _minX, _minY, _invSize;

		public Run(Vector2[] points) => _pts = points;

		public int[] Triangles(int outerLength, List<int> holeStarts)
		{
			Node outer = LinkedList(0, outerLength, true);
			if (outer == null || outer.Next == outer.Prev)
				return _tris.ToArray();
			if (holeStarts.Count > 0)
				outer = EliminateHoles(holeStarts, outer);
			if (_pts.Length > 80)
			{
				double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
				double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
				for (int k = 0; k < outerLength; k++)
				{
					minX = Math.Min(minX, _pts[k].X);
					minY = Math.Min(minY, _pts[k].Y);
					maxX = Math.Max(maxX, _pts[k].X);
					maxY = Math.Max(maxY, _pts[k].Y);
				}
				_minX = minX;
				_minY = minY;
				double size = Math.Max(maxX - minX, maxY - minY);
				_invSize = size != 0.0 ? 32767.0 / size : 0.0;
			}
			EarcutLinked(outer, 0);
			return _tris.ToArray();
		}

		private Node LinkedList(int start, int end, bool clockwise)
		{
			Node last = null;
			if (clockwise == (SignedArea(start, end) > 0.0))
				for (int k = start; k < end; k++)
					last = InsertNode(k, _pts[k], last);
			else
				for (int k = end - 1; k >= start; k--)
					last = InsertNode(k, _pts[k], last);
			if (last != null && Same(last, last.Next))
			{
				RemoveNode(last);
				last = last.Next;
			}
			return last;
		}

		private Node FilterPoints(Node start, Node end = null)
		{
			if (start == null)
				return start;
			end ??= start;
			Node p = start;
			bool again = true;
			while (again || p != end)
			{
				again = false;
				if (!p.Steiner && (Same(p, p.Next) || Area(p.Prev, p, p.Next) == 0.0))
				{
					RemoveNode(p);
					p = p.Prev;
					end = p;
					if (p == p.Next)
						break;
					again = true;
				}
				else
					p = p.Next;
			}
			return end;
		}

		private void AddTriangle(Node a, Node b, Node c)
		{
			_tris.Add(a.I);
			_tris.Add(b.I);
			_tris.Add(c.I);
		}

		private void EarcutLinked(Node ear, int step)
		{
			if (ear == null)
				return;
			if (step == 0 && _invSize != 0.0)
				IndexCurve(ear);
			Node stop = ear;
			while (ear.Prev != ear.Next)
			{
				Node prev = ear.Prev, next = ear.Next;
				if (_invSize != 0.0 ? IsEarHashed(ear) : IsEar(ear))
				{
					AddTriangle(prev, ear, next);
					RemoveNode(ear);
					ear = next.Next;
					stop = next.Next;
					continue;
				}
				ear = next;
				if (ear != stop)
					continue;
				if (step == 0)
					EarcutLinked(FilterPoints(ear), 1);
				else if (step == 1)
				{
					ear = CureLocalIntersections(FilterPoints(ear));
					EarcutLinked(ear, 2);
				}
				else if (step == 2)
					SplitEarcut(ear);
				break;
			}
		}

		private static bool IsEar(Node ear)
		{
			Node a = ear.Prev, b = ear, c = ear.Next;
			if (Area(a, b, c) >= 0.0)
				return false;
			double x0 = Math.Min(a.X, Math.Min(b.X, c.X)), y0 = Math.Min(a.Y, Math.Min(b.Y, c.Y));
			double x1 = Math.Max(a.X, Math.Max(b.X, c.X)), y1 = Math.Max(a.Y, Math.Max(b.Y, c.Y));
			for (Node p = c.Next; p != a; p = p.Next)
				if (p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1
						&& PointInTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y, p.X, p.Y) && Area(p.Prev, p, p.Next) >= 0.0)
					return false;
			return true;
		}

		private bool IsEarHashed(Node ear)
		{
			Node a = ear.Prev, b = ear, c = ear.Next;
			if (Area(a, b, c) >= 0.0)
				return false;
			double x0 = Math.Min(a.X, Math.Min(b.X, c.X)), y0 = Math.Min(a.Y, Math.Min(b.Y, c.Y));
			double x1 = Math.Max(a.X, Math.Max(b.X, c.X)), y1 = Math.Max(a.Y, Math.Max(b.Y, c.Y));
			int minZ = ZOrder(x0, y0), maxZ = ZOrder(x1, y1);
			Node p = ear.PrevZ, n = ear.NextZ;
			while (p != null && p.Z >= minZ && n != null && n.Z <= maxZ)
			{
				if (Blocks(p, a, b, c, x0, y0, x1, y1))
					return false;
				p = p.PrevZ;
				if (Blocks(n, a, b, c, x0, y0, x1, y1))
					return false;
				n = n.NextZ;
			}
			for (; p != null && p.Z >= minZ; p = p.PrevZ)
				if (Blocks(p, a, b, c, x0, y0, x1, y1))
					return false;
			for (; n != null && n.Z <= maxZ; n = n.NextZ)
				if (Blocks(n, a, b, c, x0, y0, x1, y1))
					return false;
			return true;
		}

		private static bool Blocks(Node p, Node a, Node b, Node c, double x0, double y0, double x1, double y1) =>
				p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1 && p != a && p != c
				&& PointInTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y, p.X, p.Y) && Area(p.Prev, p, p.Next) >= 0.0;

		private Node CureLocalIntersections(Node start)
		{
			Node p = start;
			while (true)
			{
				Node a = p.Prev, b = p.Next.Next;
				if (!Same(a, b) && Intersects(a, p, p.Next, b) && LocallyInside(a, b) && LocallyInside(b, a))
				{
					AddTriangle(a, p, b);
					RemoveNode(p);
					RemoveNode(p.Next);
					p = b;
					start = b;
				}
				p = p.Next;
				if (p == start)
					break;
			}
			return FilterPoints(p);
		}

		private void SplitEarcut(Node start)
		{
			Node a = start;
			while (true)
			{
				for (Node b = a.Next.Next; b != a.Prev; b = b.Next)
				{
					if (a.I == b.I || !IsValidDiagonal(a, b))
						continue;
					Node c = SplitPolygon(a, b);
					a = FilterPoints(a, a.Next);
					c = FilterPoints(c, c.Next);
					EarcutLinked(a, 0);
					EarcutLinked(c, 0);
					return;
				}
				a = a.Next;
				if (a == start)
					break;
			}
		}

		private Node EliminateHoles(List<int> holeStarts, Node outer)
		{
			var queue = new List<Node>();
			for (int k = 0; k < holeStarts.Count; k++)
			{
				int end = k < holeStarts.Count - 1 ? holeStarts[k + 1] : _pts.Length;
				Node list = LinkedList(holeStarts[k], end, false);
				if (list == null)
					continue;
				if (list == list.Next)
					list.Steiner = true;
				queue.Add(Leftmost(list));
			}
			foreach (Node hole in queue.OrderBy(n => n.X))
				outer = EliminateHole(hole, outer);
			return outer;
		}

		private Node EliminateHole(Node hole, Node outer)
		{
			Node bridge = FindHoleBridge(hole, outer);
			if (bridge == null)
				return outer;
			Node reverse = SplitPolygon(bridge, hole);
			FilterPoints(reverse, reverse.Next);
			return FilterPoints(bridge, bridge.Next);
		}

		private static Node FindHoleBridge(Node hole, Node outer)
		{
			Node p = outer, m = null;
			double hx = hole.X, hy = hole.Y, qx = double.NegativeInfinity;
			while (true)
			{
				if (hy <= p.Y && hy >= p.Next.Y && p.Next.Y != p.Y)
				{
					double x = p.X + (hy - p.Y) * (p.Next.X - p.X) / (p.Next.Y - p.Y);
					if (x <= hx && x > qx)
					{
						qx = x;
						m = p.X < p.Next.X ? p : p.Next;
						if (x == hx)
							return m;
					}
				}
				p = p.Next;
				if (p == outer)
					break;
			}
			if (m == null)
				return null;
			Node stop = m;
			double mx = m.X, my = m.Y, tanMin = double.PositiveInfinity;
			p = m;
			while (true)
			{
				if (hx >= p.X && p.X >= mx && hx != p.X
						&& PointInTriangle(hy < my ? hx : qx, hy, mx, my, hy < my ? qx : hx, hy, p.X, p.Y))
				{
					double tan = Math.Abs(hy - p.Y) / (hx - p.X);
					if (LocallyInside(p, hole) && (tan < tanMin
							|| (tan == tanMin && (p.X > m.X || (p.X == m.X && SectorContainsSector(m, p))))))
					{
						m = p;
						tanMin = tan;
					}
				}
				p = p.Next;
				if (p == stop)
					break;
			}
			return m;
		}

		private static bool SectorContainsSector(Node m, Node p) =>
				Area(m.Prev, m, p.Prev) < 0.0 && Area(p.Next, m, m.Next) < 0.0;

		private void IndexCurve(Node start)
		{
			Node p = start;
			while (true)
			{
				if (p.Z == 0)
					p.Z = ZOrder(p.X, p.Y);
				p.PrevZ = p.Prev;
				p.NextZ = p.Next;
				p = p.Next;
				if (p == start)
					break;
			}
			p.PrevZ.NextZ = null;
			p.PrevZ = null;
			SortLinked(p);
		}

		/// <summary>Merge sort of the z-order list (Simon Tatham's linked list sort).</summary>
		private static void SortLinked(Node list)
		{
			int inSize = 1;
			while (true)
			{
				Node p = list, tail = null;
				list = null;
				int merges = 0;
				while (p != null)
				{
					merges++;
					Node q = p;
					int pSize = 0;
					for (int k = 0; k < inSize; k++)
					{
						pSize++;
						q = q.NextZ;
						if (q == null)
							break;
					}
					int qSize = inSize;
					while (pSize > 0 || (qSize > 0 && q != null))
					{
						Node e;
						if (pSize != 0 && (qSize == 0 || q == null || p.Z <= q.Z))
						{
							e = p;
							p = p.NextZ;
							pSize--;
						}
						else
						{
							e = q;
							q = q.NextZ;
							qSize--;
						}
						if (tail != null)
							tail.NextZ = e;
						else
							list = e;
						e.PrevZ = tail;
						tail = e;
					}
					p = q;
				}
				tail.NextZ = null;
				inSize *= 2;
				if (merges <= 1)
					break;
			}
		}

		private int ZOrder(double px, double py)
		{
			long x = (long)((px - _minX) * _invSize);
			long y = (long)((py - _minY) * _invSize);
			x = (x | (x << 8)) & 0x00FF00FF;
			x = (x | (x << 4)) & 0x0F0F0F0F;
			x = (x | (x << 2)) & 0x33333333;
			x = (x | (x << 1)) & 0x55555555;
			y = (y | (y << 8)) & 0x00FF00FF;
			y = (y | (y << 4)) & 0x0F0F0F0F;
			y = (y | (y << 2)) & 0x33333333;
			y = (y | (y << 1)) & 0x55555555;
			return (int)(x | (y << 1));
		}

		private static Node Leftmost(Node start)
		{
			Node p = start, leftmost = start;
			while (true)
			{
				if (p.X < leftmost.X || (p.X == leftmost.X && p.Y < leftmost.Y))
					leftmost = p;
				p = p.Next;
				if (p == start)
					break;
			}
			return leftmost;
		}

		private static bool PointInTriangle(double ax, double ay, double bx, double by, double cx, double cy,
				double px, double py) =>
				(cx - px) * (ay - py) >= (ax - px) * (cy - py)
				&& (ax - px) * (by - py) >= (bx - px) * (ay - py)
				&& (bx - px) * (cy - py) >= (cx - px) * (by - py);

		private static bool IsValidDiagonal(Node a, Node b) =>
				a.Next.I != b.I && a.Prev.I != b.I && !IntersectsPolygon(a, b)
				&& ((LocallyInside(a, b) && LocallyInside(b, a) && MiddleInside(a, b)
						&& (Area(a.Prev, a, b.Prev) != 0.0 || Area(a, b.Prev, b) != 0.0))
					|| (Same(a, b) && Area(a.Prev, a, a.Next) > 0.0 && Area(b.Prev, b, b.Next) > 0.0));

		private static double Area(Node p, Node q, Node r) =>
				(q.Y - p.Y) * (r.X - q.X) - (q.X - p.X) * (r.Y - q.Y);

		private static bool Same(Node a, Node b) => a.X == b.X && a.Y == b.Y;

		private static bool Intersects(Node p1, Node q1, Node p2, Node q2)
		{
			int o1 = Math.Sign(Area(p1, q1, p2)), o2 = Math.Sign(Area(p1, q1, q2));
			int o3 = Math.Sign(Area(p2, q2, p1)), o4 = Math.Sign(Area(p2, q2, q1));
			return (o1 != o2 && o3 != o4)
					|| (o1 == 0 && OnSegment(p1, p2, q1)) || (o2 == 0 && OnSegment(p1, q2, q1))
					|| (o3 == 0 && OnSegment(p2, p1, q2)) || (o4 == 0 && OnSegment(p2, q1, q2));
		}

		private static bool OnSegment(Node p, Node q, Node r) =>
				q.X <= Math.Max(p.X, r.X) && q.X >= Math.Min(p.X, r.X)
				&& q.Y <= Math.Max(p.Y, r.Y) && q.Y >= Math.Min(p.Y, r.Y);

		private static bool IntersectsPolygon(Node a, Node b)
		{
			Node p = a;
			while (true)
			{
				if (p.I != a.I && p.Next.I != a.I && p.I != b.I && p.Next.I != b.I && Intersects(p, p.Next, a, b))
					return true;
				p = p.Next;
				if (p == a)
					return false;
			}
		}

		private static bool LocallyInside(Node a, Node b) =>
				Area(a.Prev, a, a.Next) < 0.0
					? Area(a, b, a.Next) >= 0.0 && Area(a, a.Prev, b) >= 0.0
					: Area(a, b, a.Prev) < 0.0 || Area(a, a.Next, b) < 0.0;

		private static bool MiddleInside(Node a, Node b)
		{
			Node p = a;
			bool inside = false;
			double px = (a.X + b.X) / 2.0, py = (a.Y + b.Y) / 2.0;
			while (true)
			{
				if ((p.Y > py) != (p.Next.Y > py) && p.Next.Y != p.Y
						&& px < (p.Next.X - p.X) * (py - p.Y) / (p.Next.Y - p.Y) + p.X)
					inside = !inside;
				p = p.Next;
				if (p == a)
					return inside;
			}
		}

		private static Node SplitPolygon(Node a, Node b)
		{
			var a2 = new Node(a.I, a.X, a.Y);
			var b2 = new Node(b.I, b.X, b.Y);
			Node an = a.Next, bp = b.Prev;
			a.Next = b;
			b.Prev = a;
			a2.Next = an;
			an.Prev = a2;
			b2.Next = a2;
			a2.Prev = b2;
			bp.Next = b2;
			b2.Prev = bp;
			return b2;
		}

		private static Node InsertNode(int index, Vector2 point, Node last)
		{
			var p = new Node(index, point.X, point.Y);
			if (last == null)
			{
				p.Prev = p;
				p.Next = p;
			}
			else
			{
				p.Next = last.Next;
				p.Prev = last;
				last.Next.Prev = p;
				last.Next = p;
			}
			return p;
		}

		private static void RemoveNode(Node p)
		{
			p.Next.Prev = p.Prev;
			p.Prev.Next = p.Next;
			if (p.PrevZ != null)
				p.PrevZ.NextZ = p.NextZ;
			if (p.NextZ != null)
				p.NextZ.PrevZ = p.PrevZ;
		}

		private double SignedArea(int start, int end)
		{
			double sum = 0.0;
			int j = end - 1;
			for (int k = start; k < end; k++)
			{
				// float subtraction, as the GDScript did: the Vector2 components are read into doubles first
				sum += ((double)_pts[j].X - _pts[k].X) * ((double)_pts[k].Y + _pts[j].Y);
				j = k;
			}
			return sum;
		}
	}
}
