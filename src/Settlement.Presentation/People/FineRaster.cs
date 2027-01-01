using Settlement.Core.Geometry;
using Settlement.Presentation.Colour;
using Settlement.Presentation.Flora;
using Settlement.Presentation.Iso;

namespace Settlement.Presentation.People;

/// <summary>What a shape is made of: its grain, folds and shine in the near view.</summary>
internal enum Surface : byte { Plain, Skin, Cloth, Hair, Leather, Metal, Mail, Wood, Straw, Fur, Hide, Wool, Feather, Horn, Eye, Stone }

/// <summary>
/// The painter of figures seen from close by. The shapes are exact (no slices), cloth hangs in
/// folds, every surface has its grain; light is worked out after everything is in place: seams
/// between shapes are smoothed, the sun casts shadows of an arm on the chest or of a hat on the
/// face, and creases are darker. A whole figure is one picture in its own colours.
/// </summary>
internal sealed class FineRaster : FigureRaster
{
    private readonly float[] _nx, _ny, _nz, _shade;
    private readonly Surface[] _surface;
    private readonly Vec3 _sunDir;
    // World steps of one sample to the right and one down (on the plane the rays start from).
    private readonly Vec3 _origin, _stepX, _stepY;

    public FineRaster(int width, int height, Vec2 anchor, IsoProjection iso, SunLight sun, int scale, int supersample)
        : base(width, height, anchor, iso, sun, scale, supersample)
    {
        var n = Depth.Length;
        _nx = new float[n]; _ny = new float[n]; _nz = new float[n]; _shade = new float[n];
        _surface = new Surface[n];
        _sunDir = sun.Direction.Normalized();
        _origin = RayOrigin(0, 0);
        _stepX = RayOrigin(1, 0) - _origin;
        _stepY = RayOrigin(0, 1) - _origin;
    }

    public override bool Fine => true;

    /// <summary>The same as <see cref="FigureRaster.RayOrigin"/> without the projection's divisions.</summary>
    private Vec3 Ray(int x, int y) => new(_origin.X + _stepX.X * x + _stepY.X * y, _origin.Y + _stepX.Y * x + _stepY.Y * y, 0);

    /// <summary>Which surface a colour of the shapes painted now is (tools and beasts: wood and steel in one shape); null = <see cref="FigureRaster.Surface"/>.</summary>
    public Func<Rgb, Surface>? Materials { get; set; }
    /// <summary>The colour of the patches on a hide of this colour; null = a hide of one colour.</summary>
    public Func<Rgb, Rgb?>? Patches { get; set; }
    private Surface _now;

    // =====================================================================
    // Shapes
    // =====================================================================

    /// <param name="along">Unit direction of the grain on the surface.</param>
    /// <param name="u">Metres along the grain, <paramref name="v"/> across it.</param>
    private void Put(int i, double t, Vec3 n, Vec3 along, double u, double v, Rgb colour)
    {
        if (!Take(i, t + Lift)) return;
        if (Patches is not null && _now == Surface.Hide && Patches(colour) is { } patch)
            colour = colour.Lerp(patch, Math.Clamp((Noise(u / 0.3, v / 0.26, 53) + 0.25 * Noise(u / 0.07, v / 0.07, 54) - 0.7) * 14, 0, 1));
        var c = colour * Tint;
        var (shade, du, dv) = Grain(_now, u, v);
        if (du != 0 || dv != 0)
        {
            var side = Vec3.Cross(n, along).Normalized();
            n = (n - along * du - side * dv).Normalized();
        }
        R[i] = (float)c.R; G[i] = (float)c.G; B[i] = (float)c.B;
        _shade[i] = (float)shade;
        _nx[i] = (float)n.X; _ny[i] = (float)n.Y; _nz[i] = (float)n.Z;
        _surface[i] = _now;
    }

    private static double Noise(double x, double y, ulong seed) => SpriteCanvas.Value(x, y, seed);

    /// <summary>Brightness of the grain at a point and the slope of its relief along and across it.</summary>
    private static (double Shade, double Du, double Dv) Grain(Surface s, double u, double v)
    {
        switch (s)
        {
            case Surface.Skin:
                return (0.97 + 0.06 * Noise(u / 0.03, v / 0.03, 11), 0, 0);
            case Surface.Cloth:
            {
                // Soft creases across the pull of the cloth, and its weave.
                double H(double a, double b) => Noise(a / 0.11 + b * 3, b / 0.055, 21) * 0.022;
                const double e = 0.012;
                var h = H(u, v);
                return (0.93 + 0.14 * Noise(u / 0.016, v / 0.016, 22), (H(u + e, v) - h) / e, (H(u, v + e) - h) / e);
            }
            case Surface.Hair:
            {
                var strand = Noise(u / 0.16, v / 0.013, 31);
                return (0.72 + 0.5 * strand, 0, (Noise(u / 0.16, v / 0.013 + 0.6, 31) - strand) * 0.7);
            }
            case Surface.Fur:
            {
                var strand = Noise(u / 0.05, v / 0.014, 41);
                var patch = Noise(u / 0.13, v / 0.1, 42);
                return (0.78 + 0.26 * strand + 0.14 * patch, (strand - 0.5) * 0.25, (Noise(u / 0.05, v / 0.014 + 0.6, 41) - strand) * 0.6);
            }
            case Surface.Hide:
                return (0.93 + 0.08 * Noise(u / 0.04, v / 0.016, 51) + 0.06 * Noise(u / 0.2, v / 0.16, 52), 0, 0);
            case Surface.Wool:
            {
                // Curls: small round lumps.
                double H(double a, double b) => (Noise(a / 0.034, b / 0.034, 61) + 0.5 * Noise(a / 0.017, b / 0.017, 62)) * 0.026;
                const double e = 0.008;
                var h = H(u, v);
                return (0.8 + 9 * h * 0.8, (H(u + e, v) - h) / e, (H(u, v + e) - h) / e);
            }
            case Surface.Feather:
            {
                // Rows of overlapping rounded tips.
                const double row = 0.045, wide = 0.036;
                var k = Math.Floor(u / row);
                var x = v / wide + (k % 2 == 0 ? 0 : 0.5);
                x -= Math.Floor(x) + 0.5;
                var y = u / row - k;
                var tip = y + x * x * 1.6;
                return (0.72 + 0.34 * Math.Clamp(1.25 - Math.Abs(tip - 0.35), 0, 1) - (tip > 0.95 ? 0.14 : 0), 0, x * 0.35);
            }
            case Surface.Leather:
                return (0.86 + 0.2 * Noise(u / 0.05, v / 0.05, 71) + 0.06 * Noise(u / 0.015, v / 0.015, 72), 0, 0);
            case Surface.Mail:
            {
                const double ring = 0.03;
                var k = Math.Floor(u / ring);
                var x = v / ring + (((long)k & 1) == 0 ? 0 : 0.5);
                x = (x - Math.Floor(x) - 0.5) * 2;
                var y = (u / ring - k - 0.5) * 2;
                var d = Math.Abs(Math.Sqrt(x * x + y * y) - 0.72);
                return (d < 0.42 ? 1.12 - d * 0.5 : 0.52, y * 0.5, x * 0.5);
            }
            case Surface.Metal:
                return (0.94 + 0.1 * Noise(u / 0.06, v / 0.02, 81), 0, 0);
            case Surface.Wood:
                return (0.78 + 0.34 * Noise(u / 0.16, v / 0.012, 91), 0, 0);
            case Surface.Straw:
            {
                var weave = ((long)Math.Floor(u / 0.028) + (long)Math.Floor(v / 0.028) & 1) == 0 ? 0.08 : -0.08;
                return (0.96 + weave + 0.12 * (Noise(u / 0.02, v / 0.02, 95) - 0.5), 0, 0);
            }
            case Surface.Horn:
                return (0.88 + 0.16 * Noise(u / 0.025, 0, 97), 0, 0);
            case Surface.Stone:
                return (0.8 + 0.36 * Noise(u / 0.07, v / 0.07, 98), (Noise(u / 0.09, v / 0.09, 99) - 0.5) * 0.7, (Noise(u / 0.09 + 9, v / 0.09, 99) - 0.5) * 0.7);
            default:
                return (1, 0, 0);
        }
    }

    private static Vec3 AnyAcross(Vec3 axis) =>
        Vec3.Cross(axis, Math.Abs(axis.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0)).Normalized();

    public override void Sphere(Vec3 c, double r, Rgb colour)
    {
        if (r > 0) Ellipsoid(c, new Vec3(r, 0, 0), new Vec3(0, r, 0), new Vec3(0, 0, r), colour);
    }

    public override void Ellipsoid(Vec3 c, Vec3 a1, Vec3 a2, Vec3 a3, Rgb colour)
    {
        _now = Materials?.Invoke(colour) ?? Surface;
        double r1 = a1.Length, r2 = a2.Length, r3 = a3.Length;
        if (r1 <= 0 || r2 <= 0 || r3 <= 0) return;
        Vec3 u1 = a1 * (1 / r1), u2 = a2 * (1 / r2), u3 = a3 * (1 / r3);
        double d1 = Vec3.Dot(View, u1) / r1, d2 = Vec3.Dot(View, u2) / r2, d3 = Vec3.Dot(View, u3) / r3;
        var a = d1 * d1 + d2 * d2 + d3 * d3;
        var around = (r1 + r2) / 2;
        var (x0, y0, x1, y1) = Bounds(c, Math.Max(r1, Math.Max(r2, r3)));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var o = Ray(x, y) - c;
            double o1 = Vec3.Dot(o, u1) / r1, o2 = Vec3.Dot(o, u2) / r2, o3 = Vec3.Dot(o, u3) / r3;
            var b = o1 * d1 + o2 * d2 + o3 * d3;
            var disc = b * b - a * (o1 * o1 + o2 * o2 + o3 * o3 - 1);
            if (disc < 0) continue;
            var t = (-b + Math.Sqrt(disc)) / a;
            var i = y * Width + x;
            if (t + Lift <= Depth[i]) continue;
            double l1 = o1 + d1 * t, l2 = o2 + d2 * t, l3 = o3 + d3 * t;
            var n = (u1 * (l1 / r1) + u2 * (l2 / r2) + u3 * (l3 / r3)).Normalized();
            // Round the axis; at its ends across it, or the grain would run together there.
            if (Math.Abs(l3) > 0.75 && _now is not (Surface.Hair or Surface.Fur or Surface.Wood)) Put(i, t, n, Math.Abs(l1) > 0.7 ? u2 : u1, l1 * r1, l2 * r2, colour);
            else Put(i, t, n, u3, l3 * r3, Math.Atan2(l2, l1) * around, colour);
        }
    }

    public override void Box(Vec3 c, Vec3 u1, double e1, Vec3 u2, double e2, Vec3 u3, double e3, Rgb colour)
    {
        _now = Materials?.Invoke(colour) ?? Surface;
        if (e1 <= 0 || e2 <= 0 || e3 <= 0) return;
        Span<Vec3> axes = [u1.Normalized(), u2.Normalized(), u3.Normalized()];
        Span<double> ext = [e1, e2, e3];
        var (x0, y0, x1, y1) = Bounds(c, Math.Sqrt(e1 * e1 + e2 * e2 + e3 * e3));
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var o = Ray(x, y) - c;
            double tMin = double.NegativeInfinity, tMax = double.PositiveInfinity;
            var exit = 0;
            var hit = true;
            for (var k = 0; k < 3 && hit; k++)
            {
                var oo = Vec3.Dot(o, axes[k]);
                var dd = Vec3.Dot(View, axes[k]);
                if (Math.Abs(dd) < 1e-9) { hit = Math.Abs(oo) <= ext[k]; continue; }
                double t1 = (-ext[k] - oo) / dd, t2 = (ext[k] - oo) / dd;
                if (t1 > t2) (t1, t2) = (t2, t1);
                tMin = Math.Max(tMin, t1);
                if (t2 < tMax) { tMax = t2; exit = k; }
                hit = tMin <= tMax;
            }
            if (!hit || double.IsInfinity(tMax)) continue;
            var p = o + View * tMax;
            var normal = axes[exit] * Math.Sign(Vec3.Dot(View, axes[exit]));
            var (g, w) = exit == 0 ? (1, 2) : exit == 1 ? (0, 2) : (0, 1);
            Put(y * Width + x, tMax, normal, axes[g], Vec3.Dot(p, axes[g]), Vec3.Dot(p, axes[w]), colour);
        }
    }

    /// <summary>Two balls and the cone that touches both, met exactly by each ray.</summary>
    public override void Capsule(Vec3 a, Vec3 b, double r0, double r1, Rgb colour)
    {
        _now = Materials?.Invoke(colour) ?? Surface;
        var ba = b - a;
        var m0 = Vec3.Dot(ba, ba);
        var rr = r0 - r1;
        var d2 = m0 - rr * rr;
        if (d2 <= 1e-9) { if (r0 >= r1) Sphere(a, r0, colour); else Sphere(b, r1, colour); return; }
        var len = Math.Sqrt(m0);
        var axis = ba * (1 / len);
        var e1 = AnyAcross(axis);
        var e2 = Vec3.Cross(axis, e1);
        var around = (r0 + r1) / 2;
        var rd = -View;
        var m2 = Vec3.Dot(ba, rd);
        var k2 = d2 - m2 * m2;
        var (ax0, ay0, ax1, ay1) = Bounds(a, r0);
        var (bx0, by0, bx1, by1) = Bounds(b, r1);
        for (var y = Math.Min(ay0, by0); y <= Math.Max(ay1, by1); y++)
        for (var x = Math.Min(ax0, bx0); x <= Math.Max(ax1, bx1); x++)
        {
            var oa = Ray(x, y) - a;
            var ob = oa - ba;
            double m1 = Vec3.Dot(ba, oa), m3 = Vec3.Dot(rd, oa), m5 = Vec3.Dot(oa, oa);
            double s;
            Vec3 n;
            var found = false;
            (s, n) = (0, default);
            if (Math.Abs(k2) > 1e-12)
            {
                var k1 = d2 * m3 - m1 * m2 + m2 * rr * r0;
                var k0 = d2 * m5 - m1 * m1 + m1 * rr * r0 * 2 - m0 * r0 * r0;
                var h = k1 * k1 - k0 * k2;
                if (h < 0) continue;
                s = (-Math.Sqrt(h) - k1) / k2;
                var at = m1 - r0 * rr + s * m2;
                if (at > 0 && at < d2)
                {
                    n = ((oa + rd * s) * d2 - ba * at).Normalized();
                    found = true;
                }
            }
            if (!found)
            {
                double m6 = Vec3.Dot(ob, rd), m7 = Vec3.Dot(ob, ob);
                double h1 = m3 * m3 - m5 + r0 * r0, h2 = m6 * m6 - m7 + r1 * r1;
                if (h1 < 0 && h2 < 0) continue;
                s = double.PositiveInfinity;
                if (h1 >= 0) { s = -m3 - Math.Sqrt(h1); n = (oa + rd * s) * (1 / r0); }
                if (h2 >= 0 && -m6 - Math.Sqrt(h2) < s && r1 > 0) { s = -m6 - Math.Sqrt(h2); n = (ob + rd * s) * (1 / r1); }
            }
            var i = y * Width + x;
            if (-s + Lift <= Depth[i]) continue;
            var p = oa + rd * s;
            Put(i, -s, n, axis, Vec3.Dot(p, axis), Math.Atan2(Vec3.Dot(p, e2), Vec3.Dot(p, e1)) * around, colour);
        }
    }

    public override void Tube(Vec3 top, Vec3 axisDown, double length, Vec3 side, Vec3 front, double side0, double side1, double front0, double front1, Rgb colour) =>
        Drape(top, axisDown, length, side, front, side0, side1, front0, front1, colour, Surface == Surface.Cloth ? 0.05 : 0.02);

    /// <summary>
    /// A hanging piece of cloth: an elliptic tube, wider or narrower at the hem, in folds that
    /// deepen towards it.
    /// </summary>
    /// <param name="folds">Depth of the folds at the hem (share of the radius).</param>
    /// <param name="arc">Only the part turned this much to the front (cosine; -1 = all round, 0.3 = an apron).</param>
    /// <param name="trim">Share of the length at the hem that is a darker border.</param>
    public void Drape(Vec3 top, Vec3 axisDown, double length, Vec3 side, Vec3 front, double side0, double side1, double front0, double front1, Rgb colour,
        double folds, double arc = -1, double trim = 0)
    {
        _now = Materials?.Invoke(colour) ?? Surface;
        if (length <= 0) return;
        var down = axisDown.Normalized();
        // Square the ellipse to the axis.
        var ex = (side - down * Vec3.Dot(side, down)).Normalized();
        var ey = Vec3.Cross(down, ex);
        if (Vec3.Dot(ey, front) < 0) ey = -ey;
        double sMax = Math.Max(side0, side1) * (1 + folds), fMax = Math.Max(front0, front1) * (1 + folds);
        double vx = Vec3.Dot(View, ex), vy = Vec3.Dot(View, ey), vz = Vec3.Dot(View, down);
        var around = (side0 + side1 + front0 + front1) / 4;
        var n = Math.Clamp(Math.Round(around * 58), 5, 15);

        double F(double x, double y, double z)
        {
            var k = Math.Clamp(z / length, 0, 1);
            var r = 1.0;
            if (folds > 0)
            {
                var angle = Math.Atan2(y, x);
                r += folds * Math.Sqrt(k) * (Math.Cos(angle * n + 1.3 * Math.Sin(angle * 2 + 1)) * 0.7 + 0.3 * Math.Cos(angle * (n * 2 - 3) + 2));
            }
            var sx = x / ((side0 + (side1 - side0) * k) * r);
            var sy = y / ((front0 + (front1 - front0) * k) * r);
            return sx * sx + sy * sy - 1;
        }

        var (x0, y0, x1, y1) = Bounds(top + down * (length / 2), Math.Sqrt(length * length / 4 + Math.Max(sMax, fMax) * Math.Max(sMax, fMax)));
        for (var py = y0; py <= y1; py++)
        for (var px = x0; px <= x1; px++)
        {
            var o = Ray(px, py) - top;
            double ox = Vec3.Dot(o, ex), oy = Vec3.Dot(o, ey), oz = Vec3.Dot(o, down);
            // Where the ray is inside the widest ellipse and between the ends.
            var qa = vx * vx / (sMax * sMax) + vy * vy / (fMax * fMax);
            var qb = ox * vx / (sMax * sMax) + oy * vy / (fMax * fMax);
            var qc = ox * ox / (sMax * sMax) + oy * oy / (fMax * fMax) - 1;
            double lo, hi;
            if (qa < 1e-9) { if (qc > 0) continue; (lo, hi) = (-1e3, 1e3); }
            else
            {
                var disc = qb * qb - qa * qc;
                if (disc < 0) continue;
                var root = Math.Sqrt(disc);
                (lo, hi) = ((-qb - root) / qa, (-qb + root) / qa);
            }
            if (Math.Abs(vz) > 1e-9)
            {
                double z1 = -oz / vz, z2 = (length - oz) / vz;
                if (z1 > z2) (z1, z2) = (z2, z1);
                lo = Math.Max(lo, z1); hi = Math.Min(hi, z2);
            }
            else if (oz < 0 || oz > length) continue;
            if (lo >= hi) continue;
            var i = py * Width + px;
            if (hi + Lift <= Depth[i]) continue;

            const int steps = 9;
            double t = hi, step = (hi - lo) / steps;
            var inside = F(ox + vx * hi, oy + vy * hi, oz + vz * hi) <= 0;
            var cap = inside;
            if (!inside)
            {
                var before = hi;
                for (var k = 1; k <= steps; k++)
                {
                    t = hi - step * k;
                    if (F(ox + vx * t, oy + vy * t, oz + vz * t) <= 0) { inside = true; break; }
                    before = t;
                }
                if (!inside) continue;
                for (var k = 0; k < 6; k++)
                {
                    var mid = (t + before) / 2;
                    if (F(ox + vx * mid, oy + vy * mid, oz + vz * mid) <= 0) t = mid; else before = mid;
                }
            }
            double lx = ox + vx * t, ly = oy + vy * t, lz = oz + vz * t;
            var turn = Math.Atan2(ly, lx);
            if (arc > -1 && Math.Sin(turn) < arc) continue;
            Vec3 normal;
            if (cap && (lz < 0.002 || lz > length - 0.002)) normal = lz < length / 2 ? -down : down;
            else
            {
                const double e = 0.002;
                var f = F(lx, ly, lz);
                normal = (ex * (F(lx + e, ly, lz) - f) + ey * (F(lx, ly + e, lz) - f) + down * (F(lx, ly, Math.Min(length, lz + e)) - F(lx, ly, Math.Min(length, lz + e) - e))).Normalized();
            }
            var c = trim > 0 && lz > length * (1 - trim) ? colour * 0.62 : colour;
            Put(i, t, normal, down, lz, turn * around, c);
        }
    }

    // =====================================================================
    // Light
    // =====================================================================

    private static readonly (int X, int Y)[] Round =
        [(2, 0), (-2, 0), (0, 2), (0, -2), (3, 3), (-3, 3), (3, -3), (-3, -3), (7, 0), (-7, 0), (0, 7), (0, -7), (9, 9), (-9, 9), (9, -9), (-9, -9)];

    private static (double Power, double Strength) Shine(Surface s) => s switch
    {
        Surface.Skin => (10, 0.1),
        Surface.Hair => (14, 0.2),
        Surface.Leather => (16, 0.16),
        Surface.Metal => (26, 0.75),
        Surface.Mail => (14, 0.45),
        Surface.Horn => (18, 0.25),
        Surface.Eye => (30, 0.3),
        Surface.Feather => (12, 0.12),
        Surface.Hide => (8, 0.07),
        Surface.Wood => (10, 0.05),
        _ => (1, 0),
    };

    /// <summary>Lights every sample, then averages them as the far painter does.</summary>
    public override PaintedSprite Resolve(double edgeDepth = 0.05, double edgeDarken = 0.3)
    {
        var (x0, y0, x1, y1) = Dirty;
        if (x1 < x0) return PaintedSprite.Empty;
        var w = x1 - x0 + 1;
        var lit = new Rgb[w * (y1 - y0 + 1)];
        var half = (_sunDir + View).Normalized();
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var i = y * Width + x;
            var t = Depth[i];
            if (float.IsNegativeInfinity(t)) continue;
            var s = _surface[i];
            var n = Smooth(x, y, i, t, s);

            // Creases: how much of the sky near this point is hidden by the figure itself.
            var hidden = 0.0;
            foreach (var (dx, dy) in Round)
            {
                int nx = x + dx, ny = y + dy;
                if ((uint)nx >= (uint)Width || (uint)ny >= (uint)Height) continue;
                var d = Depth[ny * Width + nx];
                if (float.IsNegativeInfinity(d)) continue;
                var to = _stepX * dx + _stepY * dy + View * (d - t);
                var l = to.Length;
                if (l > 0.32) continue;
                hidden += Math.Clamp(Vec3.Dot(to, n) / Math.Max(l, 1e-6) - 0.12, 0, 1) * (1 - l / 0.32);
            }
            var open = Math.Clamp(1 - hidden / Round.Length * 2.1, 0.35, 1);

            var facing = Vec3.Dot(n, _sunDir);
            var sun = Math.Clamp((facing + 0.12) / 1.12, 0, 1);
            if (sun > 0) sun *= 1 - 0.75 * Shadow(x, y, t, n);
            var sky = 0.5 + 0.5 * n.Z;
            var warm = new Rgb(1.0, 0.95, 0.85) * (0.74 * sun);
            var cool = new Rgb(0.4, 0.44, 0.5).Lerp(new Rgb(0.54, 0.58, 0.64), sky) * open;
            var ground = 0.88 + 0.12 * Math.Clamp((Ray(x, y) + View * t).Z / 0.9, 0, 1);
            var c = Coat(x, y, i, t, s) * _shade[i] * (warm + cool) * ground;
            // Light goes a little way into skin: its shaded side is warm.
            if (s == Surface.Skin) c = new Rgb(c.R * 1.05, c.G, c.B * (0.92 + 0.08 * sun));
            var (power, strength) = Shine(s);
            if (strength > 0)
            {
                var gleam = Math.Pow(Math.Max(0, Vec3.Dot(n, half)), power) * strength * (0.25 + 0.75 * sun);
                if (s is Surface.Metal or Surface.Mail) c = c * (0.75 + 0.45 * sky);
                c += new Rgb(1, 0.97, 0.9) * gleam;
            }
            lit[(y - y0) * w + x - x0] = c;
        }
        for (var y = y0; y <= y1; y++)
        for (var x = x0; x <= x1; x++)
        {
            var i = y * Width + x;
            var c = lit[(y - y0) * w + x - x0];
            R[i] = (float)Math.Min(1, c.R); G[i] = (float)Math.Min(1, c.G); B[i] = (float)Math.Min(1, c.B);
        }
        return base.Resolve(edgeDepth, edgeDarken);
    }

    /// <summary>The colour of a coat: where fur of two colours meets, one runs into the other.</summary>
    private Rgb Coat(int x, int y, int i, float t, Surface s)
    {
        var c = new Rgb(R[i], G[i], B[i]);
        if (s is not (Surface.Fur or Surface.Hide)) return c;
        var n = 1;
        foreach (var (dx, dy) in Round)
        {
            int px = x + dx, py = y + dy;
            if ((uint)px >= (uint)Width || (uint)py >= (uint)Height) continue;
            var j = py * Width + px;
            if (_surface[j] != s || Math.Abs(Depth[j] - t) > 0.12) continue;
            c += new Rgb(R[j], G[j], B[j]);
            n++;
        }
        return c * (1.0 / n);
    }

    /// <summary>The normal averaged with its neighbours on the same surface: where two shapes meet the seam becomes a bend.</summary>
    private Vec3 Smooth(int x, int y, int i, float t, Surface s)
    {
        double nx = _nx[i] * 2, ny = _ny[i] * 2, nz = _nz[i] * 2;
        if (s is not (Surface.Metal or Surface.Mail or Surface.Eye or Surface.Wool or Surface.Hair))
            for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
            {
                int px = x + dx, py = y + dy;
                if ((dx | dy) == 0 || (uint)px >= (uint)Width || (uint)py >= (uint)Height) continue;
                var j = py * Width + px;
                if (_surface[j] != s || Math.Abs(Depth[j] - t) > 0.05) continue;
                nx += _nx[j]; ny += _ny[j]; nz += _nz[j];
            }
        return new Vec3(nx, ny, nz).Normalized();
    }

    /// <summary>How far something on the figure stands between this point and the sun (0..1).</summary>
    private double Shadow(int x, int y, float t, Vec3 n)
    {
        var from = Ray(x, y) + View * t + n * 0.012;
        const int steps = 11;
        for (var k = 1; k <= steps; k++)
        {
            var p = from + _sunDir * (0.045 * k);
            var at = Project(p);
            int px = (int)at.X, py = (int)at.Y;
            if ((uint)px >= (uint)Width || (uint)py >= (uint)Height) return 0;
            var d = Depth[py * Width + px];
            if (float.IsNegativeInfinity(d)) continue;
            var over = d - Vec3.Dot(p - Ray(px, py), View);
            if (over is > 0.02 and < 0.3) return 1 - 0.5 * (k - 1.0) / steps;
        }
        return 0;
    }
}
