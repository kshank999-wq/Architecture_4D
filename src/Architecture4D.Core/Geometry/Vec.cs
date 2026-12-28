namespace Architecture4D.Core.Geometry;

/// <summary>A point or direction in model space. Model units are feet, Z up — the same as Civil Survey 4D.</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0, 0, 0);
    public static readonly Vec3 UnitX = new(1, 0, 0);
    public static readonly Vec3 UnitY = new(0, 1, 0);
    public static readonly Vec3 UnitZ = new(0, 0, 1);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator -(Vec3 a) => new(-a.X, -a.Y, -a.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static Vec3 operator *(double s, Vec3 a) => a * s;
    public static Vec3 operator /(Vec3 a, double s) => new(a.X / s, a.Y / s, a.Z / s);

    public double Dot(Vec3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public Vec3 Cross(Vec3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    [System.Text.Json.Serialization.JsonIgnore] public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public double DistanceTo(Vec3 b) => (this - b).Length;
    public Vec3 Normalized() { double l = Length; return l < 1e-12 ? Zero : this / l; }
    [System.Text.Json.Serialization.JsonIgnore] public Vec2 XY => new(X, Y);

    public override string ToString() => $"({X:0.####}, {Y:0.####}, {Z:0.####})";
}

/// <summary>A point or direction in plan.</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator -(Vec2 a) => new(-a.X, -a.Y);
    public static Vec2 operator *(Vec2 a, double s) => new(a.X * s, a.Y * s);
    public static Vec2 operator *(double s, Vec2 a) => a * s;
    public static Vec2 operator /(Vec2 a, double s) => new(a.X / s, a.Y / s);

    public double Dot(Vec2 b) => X * b.X + Y * b.Y;
    /// <summary>Z of the 3D cross product: positive when b is counter-clockwise from this.</summary>
    public double Cross(Vec2 b) => X * b.Y - Y * b.X;
    [System.Text.Json.Serialization.JsonIgnore] public double Length => Math.Sqrt(X * X + Y * Y);
    public Vec2 Normalized() { double l = Length; return l < 1e-12 ? new Vec2(0, 0) : this / l; }
    /// <summary>Rotated a quarter turn counter-clockwise (the left-hand normal of a direction).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public Vec2 Perp => new(-Y, X);
    public Vec3 At(double z) => new(X, Y, z);
    public double DistanceTo(Vec2 b) => (this - b).Length;

    public override string ToString() => $"({X:0.####}, {Y:0.####})";
}

/// <summary>An axis-aligned box.</summary>
public readonly record struct Box3(Vec3 Min, Vec3 Max)
{
    public static Box3 Empty => new(new Vec3(double.MaxValue, double.MaxValue, double.MaxValue),
                                    new Vec3(double.MinValue, double.MinValue, double.MinValue));
    [System.Text.Json.Serialization.JsonIgnore] public bool IsEmpty => Min.X > Max.X;
    public Box3 Include(Vec3 p) => new(new Vec3(Math.Min(Min.X, p.X), Math.Min(Min.Y, p.Y), Math.Min(Min.Z, p.Z)),
                                       new Vec3(Math.Max(Max.X, p.X), Math.Max(Max.Y, p.Y), Math.Max(Max.Z, p.Z)));
    public Box3 Union(Box3 b) => b.IsEmpty ? this : IsEmpty ? b : Include(b.Min).Include(b.Max);
    [System.Text.Json.Serialization.JsonIgnore] public Vec3 Center => (Min + Max) * 0.5;
    [System.Text.Json.Serialization.JsonIgnore] public Vec3 Size => Max - Min;
    public bool Intersects(Box3 b, double tol = 0) =>
        Min.X <= b.Max.X + tol && Max.X >= b.Min.X - tol &&
        Min.Y <= b.Max.Y + tol && Max.Y >= b.Min.Y - tol &&
        Min.Z <= b.Max.Z + tol && Max.Z >= b.Min.Z - tol;
}

/// <summary>
/// A rigid placement: rotation about Z then translation. Nearly every building element is placed
/// this way; a full matrix is used only where something is genuinely tilted (see <see cref="Mat4"/>).
/// </summary>
public readonly record struct Placement(Vec3 Origin, double RotationRadians)
{
    public static readonly Placement Identity = new(Vec3.Zero, 0);
    public Vec3 Apply(Vec3 p)
    {
        double c = Math.Cos(RotationRadians), s = Math.Sin(RotationRadians);
        return new Vec3(Origin.X + p.X * c - p.Y * s, Origin.Y + p.X * s + p.Y * c, Origin.Z + p.Z);
    }
    public Vec3 ApplyDirection(Vec3 d)
    {
        double c = Math.Cos(RotationRadians), s = Math.Sin(RotationRadians);
        return new Vec3(d.X * c - d.Y * s, d.X * s + d.Y * c, d.Z);
    }
    public Mat4 ToMatrix() => Mat4.Translation(Origin) * Mat4.RotationZ(RotationRadians);
}

/// <summary>Row-major 4x4 affine matrix acting on column vectors.</summary>
public readonly struct Mat4
{
    private readonly double[] _m;
    private Mat4(double[] m) { _m = m; }
    public double this[int r, int c] => _m[r * 4 + c];

    public static Mat4 Identity => new(new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 });
    /// <summary>The matrix whose columns are the axes x, y, z and the origin t.</summary>
    public static Mat4 FromColumns(Vec3 x, Vec3 y, Vec3 z, Vec3 t) =>
        new(new double[] { x.X, y.X, z.X, t.X, x.Y, y.Y, z.Y, t.Y, x.Z, y.Z, z.Z, t.Z, 0, 0, 0, 1 });
    public static Mat4 Translation(Vec3 t) => new(new double[] { 1, 0, 0, t.X, 0, 1, 0, t.Y, 0, 0, 1, t.Z, 0, 0, 0, 1 });
    /// <summary>A glTF matrix: 16 numbers, column by column.</summary>
    public static Mat4 FromColumnMajor(double[] c) => new(new double[] { c[0], c[4], c[8], c[12], c[1], c[5], c[9], c[13], c[2], c[6], c[10], c[14], c[3], c[7], c[11], c[15] });
    /// <summary>A rotation from a unit quaternion (x, y, z, w).</summary>
    public static Mat4 FromQuaternion(double x, double y, double z, double w) => new(new double[]
    {
        1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w), 0,
        2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w), 0,
        2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y), 0,
        0, 0, 0, 1,
    });
    public static Mat4 Scale(Vec3 s) => Scale(s.X, s.Y, s.Z);
    public static Mat4 Scale(double sx, double sy, double sz) => new(new double[] { sx, 0, 0, 0, 0, sy, 0, 0, 0, 0, sz, 0, 0, 0, 0, 1 });
    public static Mat4 RotationZ(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(new double[] { c, -s, 0, 0, s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }); }
    public static Mat4 RotationX(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(new double[] { 1, 0, 0, 0, 0, c, -s, 0, 0, s, c, 0, 0, 0, 0, 1 }); }
    public static Mat4 RotationY(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(new double[] { c, 0, s, 0, 0, 1, 0, 0, -s, 0, c, 0, 0, 0, 0, 1 }); }

    public static Mat4 operator *(Mat4 a, Mat4 b)
    {
        var r = new double[16];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
            {
                double s = 0;
                for (int k = 0; k < 4; k++) s += a._m[i * 4 + k] * b._m[k * 4 + j];
                r[i * 4 + j] = s;
            }
        return new Mat4(r);
    }

    /// <summary>Determinant of the linear part; negative for a mirroring transform.</summary>
    public double Det3 =>
        _m[0] * (_m[5] * _m[10] - _m[6] * _m[9]) - _m[1] * (_m[4] * _m[10] - _m[6] * _m[8]) + _m[2] * (_m[4] * _m[9] - _m[5] * _m[8]);

    public Vec3 TransformPoint(Vec3 p) => new(
        _m[0] * p.X + _m[1] * p.Y + _m[2] * p.Z + _m[3],
        _m[4] * p.X + _m[5] * p.Y + _m[6] * p.Z + _m[7],
        _m[8] * p.X + _m[9] * p.Y + _m[10] * p.Z + _m[11]);

    public Vec3 TransformDirection(Vec3 d) => new(
        _m[0] * d.X + _m[1] * d.Y + _m[2] * d.Z,
        _m[4] * d.X + _m[5] * d.Y + _m[6] * d.Z,
        _m[8] * d.X + _m[9] * d.Y + _m[10] * d.Z);
}
