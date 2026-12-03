using System;
using Godot;

namespace TYHelper;

/// <summary>Godot's own C++ maths where the C# versions might round differently (ported line for line from the
/// engine, real_t = float), so the 3D view classes give the same numbers as their GDScript originals.</summary>
internal static class GdGeom
{
	/// <summary>Transform3D * AABB (Transform3D::xform(AABB)): the box of the transformed box.</summary>
	public static Aabb Xform(Transform3D t, Aabb a)
	{
		Vector3 min = a.Position;
		Vector3 max = a.Position + a.Size;
		Vector3 tmin = Vector3.Zero, tmax = Vector3.Zero;
		for (int i = 0; i < 3; i++)
		{
			tmin[i] = tmax[i] = t.Origin[i];
			for (int j = 0; j < 3; j++)
			{
				float e = t.Basis[j][i] * min[j];          // C++ basis[i][j] = row i, column j
				float f = t.Basis[j][i] * max[j];
				if (e < f)
				{
					tmin[i] += e;
					tmax[i] += f;
				}
				else
				{
					tmin[i] += f;
					tmax[i] += e;
				}
			}
		}
		return new Aabb(tmin, tmax - tmin);
	}

	/// <summary>GDScript clampf / clamp on floats (no exception when min &gt; max).</summary>
	public static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);

	public static int ClampI(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
	/// <summary>AABB.intersects_ray (AABB::find_intersects_ray + its script binding): the point where the ray enters the
	/// box, `from` when it starts inside, null when it misses.</summary>
	public static Vector3? IntersectsRay(Aabb box, Vector3 from, Vector3 dir)
	{
		Vector3 end = box.Position + box.Size;
		float tmin = -1e20f, tmax = 1e20f;
		int axis = 0;
		for (int i = 0; i < 3; i++)
		{
			if (dir[i] == 0)
			{
				if (from[i] < box.Position[i] || from[i] > end[i])
					return null;
			}
			else
			{
				float t1 = (box.Position[i] - from[i]) / dir[i];
				float t2 = (end[i] - from[i]) / dir[i];
				if (t1 > t2)
					(t1, t2) = (t2, t1);
				if (t1 >= tmin)
				{
					tmin = t1;
					axis = i;
				}
				if (t2 < tmax)
				{
					if (t2 < 0)
						return null;
					tmax = t2;
				}
				if (tmin > tmax)
					return null;
			}
		}
		if (tmin < 0)
			return from;
		Vector3 p = from + dir * tmin;
		p[axis] = dir[axis] >= 0 ? box.Position[axis] : end[axis];
		return p;
	}
	/// <summary>Basis(axis, angle) as C++ Basis::set_axis_angle builds it. Sine / cosine in double, rounded to float: that
	/// matches the engine bit for bit (checked on 650k grass-card numbers); MathF.Sin / Cos and C# new Basis(axis, angle)
	/// differ in the last bit now and then.</summary>
	public static Basis AxisAngle(Vector3 axis, float angle)
	{
		var axis_sq = new Vector3(axis.X * axis.X, axis.Y * axis.Y, axis.Z * axis.Z);
		float cosine = (float)Math.Cos(angle);
		Basis b = Basis.Identity;
		b.Row0.X = axis_sq.X + cosine * (1.0f - axis_sq.X);
		b.Row1.Y = axis_sq.Y + cosine * (1.0f - axis_sq.Y);
		b.Row2.Z = axis_sq.Z + cosine * (1.0f - axis_sq.Z);
		float sine = (float)Math.Sin(angle);
		float t = 1 - cosine;
		float xyzt = axis.X * axis.Y * t;
		float zyxs = axis.Z * sine;
		b.Row0.Y = xyzt - zyxs;
		b.Row1.X = xyzt + zyxs;
		xyzt = axis.X * axis.Z * t;
		zyxs = axis.Y * sine;
		b.Row0.Z = xyzt + zyxs;
		b.Row2.X = xyzt - zyxs;
		xyzt = axis.Y * axis.Z * t;
		zyxs = axis.X * sine;
		b.Row1.Z = xyzt - zyxs;
		b.Row2.Y = xyzt + zyxs;
		return b;
	}

	/// <summary>Vector3.rotated(axis, angle) (C++: Basis(axis, angle).xform(v)).</summary>
	public static Vector3 Rotated(Vector3 v, Vector3 axis, float angle) => AxisAngle(axis, angle) * v;

	/// <summary>Basis.get_rotation_quaternion() as C++ computes it (orthonormalized, sign fixed, then get_quaternion's
	/// trace / largest-diagonal method, which differs from C#'s GetQuaternion in the last bits).</summary>
	public static Quaternion RotationQuaternion(Basis b)
	{
		Basis m = b.Orthonormalized();
		if (m.Determinant() < 0)
			m = m.Scaled(new Vector3(-1, -1, -1));
		return GetQuaternion(m);
	}

	private static float R(Basis m, int i, int j) => m[j][i];    // C++ rows[i][j] (C# m[column][row])

	public static Quaternion GetQuaternion(Basis m)
	{
		float trace = R(m, 0, 0) + R(m, 1, 1) + R(m, 2, 2);
		float[] temp = new float[4];
		if (trace > 0.0f)
		{
			float s = MathF.Sqrt(trace + 1.0f);
			temp[3] = s * 0.5f;
			s = 0.5f / s;
			temp[0] = (R(m, 2, 1) - R(m, 1, 2)) * s;
			temp[1] = (R(m, 0, 2) - R(m, 2, 0)) * s;
			temp[2] = (R(m, 1, 0) - R(m, 0, 1)) * s;
		}
		else
		{
			int i = R(m, 0, 0) < R(m, 1, 1) ? (R(m, 1, 1) < R(m, 2, 2) ? 2 : 1) : (R(m, 0, 0) < R(m, 2, 2) ? 2 : 0);
			int j = (i + 1) % 3;
			int k = (i + 2) % 3;
			float s = MathF.Sqrt(R(m, i, i) - R(m, j, j) - R(m, k, k) + 1.0f);
			temp[i] = s * 0.5f;
			s = 0.5f / s;
			temp[3] = (R(m, k, j) - R(m, j, k)) * s;
			temp[j] = (R(m, j, i) + R(m, i, j)) * s;
			temp[k] = (R(m, k, i) + R(m, i, k)) * s;
		}
		return new Quaternion(temp[0], temp[1], temp[2], temp[3]);
	}

	/// <summary>Quaternion(from, to), the shortest arc, as C++ builds it (inputs normalised, result normalised; C# skips both).</summary>
	public static Quaternion Arc(Vector3 v0, Vector3 v1)
	{
		const float ALMOST_ONE = 1.0f - 0.00001f;
		Vector3 n0 = v0.Normalized();
		Vector3 n1 = v1.Normalized();
		float d = n0.Dot(n1);
		float x, y, z, w;
		if (Math.Abs(d) > ALMOST_ONE)
		{
			if (d >= 0)
				return Quaternion.Identity;
			Vector3 axis = n0.Cross((Math.Abs(n0.X) <= Math.Abs(n0.Y) && Math.Abs(n0.X) <= Math.Abs(n0.Z))
					? new Vector3(1, 0, 0) : new Vector3(0, 1, 0)).Normalized();
			x = axis.X; y = axis.Y; z = axis.Z; w = 0;
		}
		else
		{
			Vector3 c = n0.Cross(n1);
			float s = MathF.Sqrt((1.0f + d) * 2.0f);
			float rs = 1.0f / s;
			x = c.X * rs; y = c.Y * rs; z = c.Z * rs; w = s * 0.5f;
		}
		float len = MathF.Sqrt(x * x + y * y + z * z + w * w);
		float inv = 1.0f / len;
		return new Quaternion(x * inv, y * inv, z * inv, w * inv);
	}
}
