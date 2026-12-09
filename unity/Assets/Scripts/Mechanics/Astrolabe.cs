using System;
using System.Collections.Generic;

/// <summary>
/// The ancient astrolabe, modelled once: a navigator's brass instrument, broken along three cracks. Its three pieces (the
/// finds) and the whole astrolabe on the camp shelf are cut from this one shape, and the camp's pages draw their little
/// picture of it from the same cracks and the same parts, so the pieces always fit each other and every place shows the
/// same thing.
///
/// It lies flat and face up (+y), with the throne it hangs by toward -z, and measures R from the middle to the edge of the
/// limb. Angles are counted the way the face is read: 0 at the right, 90 at the top.
///
/// What it is made of, from the bottom up: the mater (a round plate with a raised limb, a scale of degrees cut in the
/// limb, and the circles of the sky cut in the plate), the rete lying on it (a pierced plate: a rim, the off-centre ring
/// of the sun's path, a strut, and curved pointers each carrying a star), the rule across that, and at the top the throne
/// with the ring the navigator held it by. The pin through the middle was lost with the breaking: the pieces have a hole
/// there, and the astrolabe put together again has a new pin.
///
/// The mater is a net of points laid over a height that depends only on the distance from the middle (relief): rings
/// round the middle, crossed by lines from crack to crack. Everything that lies on it is a band of metal or a cut line
/// along a path (Band), laid piece by piece and ended wherever it meets a crack.
/// </summary>
public static class Astrolabe
{
    /// <summary>from the middle to the edge of the limb</summary>
    public const double R = 0.44;
    /// <summary>the back lies this far below the plate</summary>
    public const double BACK = 0.04;
    /// <summary>how far the limb's ridges stand above the plate</summary>
    public const double HIGH = 0.032;
    /// <summary>from the middle up to the top of the ring it hangs by</summary>
    public const double TOP = R + RING_AT + RING_R + RING_T;
    /// <summary>from the middle up to the middle of that ring, and the ring's size inside</summary>
    public const double RING_AT = 0.185, RING_R = 0.06, RING_T = 0.012;

    /// <summary>the hole the pin went through</summary>
    private const double HOLE = 0.034;
    /// <summary>half the width of a crack</summary>
    private const double GAP = 0.0035;
    /// <summary>the broken edges are worn down by this much, over the same width</summary>
    private const double WORN = 0.012;
    /// <summary>the height of the band the scale is cut in, and the two circles the scale lies between</summary>
    private const double BAND = 0.024, SCALE_IN = 0.376, SCALE_OUT = 0.424;
    /// <summary>where the limb's rounded outer edge begins</summary>
    private const double RIM_FROM = 0.4275;
    /// <summary>how high the rete's top lies, and the rule's on top of it</summary>
    private const double RETE_Y = 0.013, RULE_Y = 0.026;
    /// <summary>the rete's rim, and the ring of the sun's path: its middle is above the astrolabe's by ECL_V</summary>
    private const double RIM_R = 0.318, RIM_W = 0.032, ECL_V = 0.1, ECL_R = 0.205, ECL_W = 0.028;
    /// <summary>the way the rule points (degrees)</summary>
    private const double RULE_A = 20;
    /// <summary>the throne: the eye in its round head, the head's size, the eye's, and its thickness</summary>
    private const double EYE_V = R + 0.07, LOBE = 0.036, EYE = 0.012, THRONE_LO = -0.034, THRONE_HI = 0.026;
    /// <summary>the small link through the eye, which the ring hangs in</summary>
    private const double LINK_R = 0.04, LINK_T = 0.008;
    /// <summary>how dull the plate is next to the limb (0 bright .. 1 deep)</summary>
    private const double PLATE_DARK = 0.5;

    private static readonly THREE.Color BRIGHT = new THREE.Color(0xdfb354);
    private static readonly THREE.Color DEEP = new THREE.Color(0x33260e);
    /// <summary>the green that old brass goes in its hollows</summary>
    private static readonly THREE.Color GREEN = new THREE.Color(0x4c8d7c);
    /// <summary>the stars, and the new pin</summary>
    private static readonly THREE.Color PALE = new THREE.Color(0xfff2c6);

    /// <summary>
    /// The three cracks: the angle (degrees) each one has at every radius below, so they zigzag. They run out from the hole
    /// in the middle, clear of the rule, the strut and the throne. Piece 0 is the top with the throne, 1 the lower left,
    /// 2 the lower right.
    /// </summary>
    private static readonly double[] NODE_R = { 0.0, 0.05, 0.10, 0.16, 0.22, 0.28, 0.33, 0.37, 0.41, 0.44 };
    private static readonly double[][] CRACK =
    {
        new double[] { 42, 42, 45, 39.5, 44.5, 40, 43.5, 41, 44, 42.5 },
        new double[] { 165, 165, 161.5, 167, 162, 166.5, 163, 166, 163.5, 165 },
        new double[] { 285, 285, 288, 282, 286, 281.5, 285, 282.5, 285.5, 283.5 },
    };

    // ---------------------------------------------------------------- small helpers

    private static double clamp01(double t) => t < 0 ? 0 : t > 1 ? 1 : t;
    private static double sq(double v) => v * v;

    private static double smooth(double a, double b, double x)
    {
        double t = clamp01((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    private static double hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / (double)0xffffff;
        }
    }

    /// <summary>Soft blotches, 0..1.</summary>
    private static double noise(double x, double z)
    {
        int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z);
        double fx = x - ix, fz = z - iz;
        fx = fx * fx * (3 - 2 * fx);
        fz = fz * fz * (3 - 2 * fz);
        double a = hash(ix, iz), b = hash(ix + 1, iz), c = hash(ix, iz + 1), d = hash(ix + 1, iz + 1);
        return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
    }

    /// <summary>How green the brass has gone at a place (0..1), before how sheltered the place is has its say.</summary>
    private static double patina(double x, double z) =>
        smooth(0.42, 0.78, 0.65 * noise(x * 8 + 3.1, z * 8 - 1.7) + 0.35 * noise(x * 19 + 7.3, z * 19 + 2.9));

    /// <summary>Brass of a given depth (0 bright .. 1 deep), gone green by `green`.</summary>
    private static THREE.Color shade(double dark, double green = 0)
    {
        var c = new THREE.Color().copy(BRIGHT).lerp(DEEP, clamp01(dark));
        if (green > 0) c.lerp(GREEN, clamp01(green));
        return c;
    }

    private static readonly THREE.Color TORN = shade(0.64);
    private static readonly THREE.Color CUT_C = shade(0.9);
    private static readonly THREE.Color RULE_C = new THREE.Color().copy(BRIGHT).lerp(PALE, 0.28);

    private static double[] polar(double r, double a) => new[] { r * Math.Cos(a), -r * Math.Sin(a) };

    // ---------------------------------------------------------------- the cracks

    private static double crackAngle(int k, double r)
    {
        var a = CRACK[k];
        int i = 0;
        while (i < NODE_R.Length - 2 && r > NODE_R[i + 1]) i++;
        double t = clamp01((r - NODE_R[i]) / (NODE_R[i + 1] - NODE_R[i]));
        return (a[i] + (a[i + 1] - a[i]) * t) * Math.PI / 180;
    }

    /// <summary>The crack a piece starts at, going round against the clock, and the one it ends at.</summary>
    private static double angleA(int p, double r) => crackAngle(p, r);
    private static double angleB(int p, double r) => crackAngle((p + 1) % 3, r) + (p == 2 ? Math.PI * 2 : 0);
    private static double middle(int p) => (angleA(p, 0) + angleB(p, 0)) / 2;

    /// <summary>How far a point lies inside a piece, measured from the nearer of its two broken edges (negative outside).</summary>
    private static double inside(int p, double x, double z, double gap = GAP)
    {
        double r = Math.Sqrt(x * x + z * z);
        if (r < 1e-6) return -1;
        double mid = middle(p);
        double th = Math.Atan2(-z, x);
        th += Math.PI * 2 * Math.Round((mid - th) / (Math.PI * 2));
        return Math.Min((th - angleA(p, r)) * r, (angleB(p, r) - th) * r) - gap;
    }

    /// <summary>How much lower the face is near a piece's broken edges: they are worn, so the join shows as a fine groove.</summary>
    private static double worn(int p, double x, double z)
    {
        double d = inside(p, x, z);
        return d >= WORN ? 0 : WORN - Math.Max(d, 0);
    }

    // ---------------------------------------------------------------- the mater's shape

    /// <summary>The height of the mater's face above the plate at a distance from the middle, and how deep the brass is there (0 bright .. 1 deep).</summary>
    private static double relief(double r, out double dark)
    {
        // the fine gap between the plate and the limb round it
        double g = Math.Abs(r - 0.347) / 0.005;
        double groove = g < 1 ? sq(1 - g * g) : 0;
        double h = -0.006 * groove;
        // the limb: up to the band the scale is cut in, a rounded ridge inside that and a rounded edge outside it
        h += BAND * smooth(0.350, 0.358, r);
        double q = Math.Abs(r - 0.365) / 0.008;
        double inner = q < 1 ? sq(1 - q * q) : 0;
        double outer = smooth(RIM_FROM, 0.433, r);
        h += (HIGH - BAND) * Math.Max(inner, outer);
        if (r > 0.433) h -= 0.01 * (1 - Math.Sqrt(Math.Max(0, 1 - sq((r - 0.433) / (R - 0.433)))));
        // the plate is duller than the limb, the gap is deep, and what stands up is bright
        dark = r < 0.352 ? Math.Max(PLATE_DARK, groove) : 0.24 * (1 - Math.Max(inner, outer));
        return h;
    }

    /// <summary>The back, as a height below the plate: flat, with a low rounded rim, and how fast that changes going outward.</summary>
    private static double backAt(double r, out double grade)
    {
        const double e = 0.0008;
        double f(double q)
        {
            double rim = 0.008 * smooth(RIM_FROM, 0.433, q);
            if (q > 0.433) rim -= 0.008 * (1 - Math.Sqrt(Math.Max(0, 1 - sq((q - 0.433) / (R - 0.433)))));
            return -BACK - rim;
        }
        grade = (f(r + e) - f(r - e)) / (2 * e);
        return f(r);
    }

    private static void slope(Func<double, double, double> h, double x, double z, out double nx, out double ny, out double nz)
    {
        const double e = 0.0012;
        double hx = (h(x + e, z) - h(x - e, z)) / (2 * e), hz = (h(x, z + e) - h(x, z - e)) / (2 * e);
        double l = Math.Sqrt(hx * hx + 1 + hz * hz);
        nx = -hx / l;
        ny = 1 / l;
        nz = -hz / l;
    }

    /// <summary>the rings of the net: close together wherever the face rises or falls</summary>
    private static readonly double[] FACE_R =
    {
        HOLE, 0.06, 0.09, 0.12, 0.15, 0.18, 0.21, 0.24, 0.27, 0.30, 0.325, 0.340,
        0.3445, 0.347, 0.3495, 0.352, 0.3545, 0.357, 0.361, 0.365, 0.369, 0.373,
        0.40, RIM_FROM, 0.430, 0.433, 0.4365, 0.4385, R,
    };
    /// <summary>a much coarser net over the same shape, for the stand-in that rays meet (see Slabbed)</summary>
    private static readonly double[] ROUGH_R = { HOLE, 0.2, 0.345, RIM_FROM, R };

    // ---------------------------------------------------------------- the net

    /// <summary>Points, normals, colours and triangles, gathered into one geometry.</summary>
    private class Net
    {
        public readonly List<double> pos = new List<double>(), nrm = new List<double>();
        public readonly List<float> col = new List<float>();
        public readonly List<int> idx = new List<int>();

        public int point(double x, double y, double z, double nx, double ny, double nz, THREE.Color c)
        {
            pos.Add(x); pos.Add(y); pos.Add(z);
            nrm.Add(nx); nrm.Add(ny); nrm.Add(nz);
            col.Add((float)c.r); col.Add((float)c.g); col.Add((float)c.b);
            return pos.Count / 3 - 1;
        }

        /// <summary>A triangle, turned to face the way its points' normals do. One with no area is left out.</summary>
        public void tri(int a, int b, int c)
        {
            double ax = pos[a * 3], ay = pos[a * 3 + 1], az = pos[a * 3 + 2];
            double ux = pos[b * 3] - ax, uy = pos[b * 3 + 1] - ay, uz = pos[b * 3 + 2] - az;
            double vx = pos[c * 3] - ax, vy = pos[c * 3 + 1] - ay, vz = pos[c * 3 + 2] - az;
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx;
            if (gx * gx + gy * gy + gz * gz < 1e-18) return;
            double facing = gx * (nrm[a * 3] + nrm[b * 3] + nrm[c * 3]) + gy * (nrm[a * 3 + 1] + nrm[b * 3 + 1] + nrm[c * 3 + 1]) + gz * (nrm[a * 3 + 2] + nrm[b * 3 + 2] + nrm[c * 3 + 2]);
            idx.Add(a);
            if (facing >= 0) { idx.Add(b); idx.Add(c); }
            else { idx.Add(c); idx.Add(b); }
        }

        public void quad(int a, int b, int c, int d)
        {
            tri(a, b, c);
            tri(a, c, d);
        }

        /// <summary>A ready-made shape, in one colour, as it stands.</summary>
        public void add(THREE.BufferGeometry g, THREE.Color c)
        {
            var gp = g.attributes.position;
            var gn = g.attributes.normal;
            int start = pos.Count / 3;
            for (int i = 0; i < gp.count; i++)
                point(gp.array[i * 3], gp.array[i * 3 + 1], gp.array[i * 3 + 2], gn.array[i * 3], gn.array[i * 3 + 1], gn.array[i * 3 + 2], c);
            if (g.index != null) for (int i = 0; i < g.index.count; i++) idx.Add((int)g.index.array[i] + start);
            else for (int i = 0; i < gp.count; i++) idx.Add(start + i);
        }

        public THREE.BufferGeometry geometry()
        {
            var g = new THREE.BufferGeometry();
            g.setIndex(idx);
            g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
            g.setAttribute("normal", new THREE.Float32BufferAttribute(nrm, 3));
            g.setAttribute("color", new THREE.BufferAttribute(col.ToArray(), 3));
            return g;
        }
    }

    /// <summary>
    /// The mater's share of one piece: its face, the worn broken edges, the outer edge, the edge of the hole and the back.
    /// With rough set it is a plain slab of the same outline on a far coarser net, a little proud of the real one, so
    /// everything on the face lies inside it.
    /// </summary>
    private static void body(Net net, int p, bool rough)
    {
        double[] rs = rough ? ROUGH_R : FACE_R;
        double sweep = angleB(p, 0) - angleA(p, 0);
        int lines = rough ? 8 : (int)Math.Round(sweep / (Math.PI / 54));        // a line every 3.3 degrees
        int cols = lines + 3, rows = rs.Length;
        Func<double, double, double> h = (x, z) => relief(Math.Sqrt(x * x + z * z), out _) - worn(p, x, z);
        var at = new int[rows, cols];
        var px = new double[rows, cols];
        var pz = new double[rows, cols];
        var py = new double[rows, cols];
        for (int j = 0; j < rows; j++)
        {
            double r = rs[j];
            double gap = Math.Asin(Math.Min(0.95, GAP / r));
            double a0 = angleA(p, r) + gap, a1 = angleB(p, r) - gap;
            // the second line from each edge lies where the wear ends; the rest are spread evenly
            double near = Math.Min(WORN / Math.Max(r * (a1 - a0), 1e-6), 0.45 / lines);
            for (int i = 0; i < cols; i++)
            {
                double t = i == 0 ? 0 : i == 1 ? near : i == cols - 2 ? 1 - near : i == cols - 1 ? 1 : (i - 1.0) / lines;
                double a = a0 + (a1 - a0) * t;
                double x = r * Math.Cos(a), z = -r * Math.Sin(a);
                double y = relief(r, out double dark) - worn(p, x, z);
                double nx = 0, ny = 1, nz = 0;
                if (rough) y = HIGH + 0.012;
                else slope(h, x, z, out nx, out ny, out nz);
                px[j, i] = x;
                pz[j, i] = z;
                py[j, i] = y;
                // green in the hollows, hardly any on what stands up and is rubbed bright
                at[j, i] = net.point(x, y, z, nx, ny, nz, shade(dark, 0.85 * (0.1 + 0.9 * dark) * patina(x, z)));
            }
        }
        for (int j = 0; j < rows - 1; j++)
        for (int i = 0; i < cols - 1; i++)
        {
            int a = at[j, i], b = at[j, i + 1], c = at[j + 1, i + 1], d = at[j + 1, i];
            // split each square along the diagonal that changes height least, so the triangles' edges follow the shapes
            if (Math.Abs(py[j, i] - py[j + 1, i + 1]) <= Math.Abs(py[j, i + 1] - py[j + 1, i])) { net.tri(a, b, c); net.tri(a, c, d); }
            else { net.tri(a, b, d); net.tri(b, c, d); }
        }
        double under(int j) => rough ? -BACK - 0.01 : backAt(rs[j], out _);
        // the two broken edges: flat faces down to the back, a duller brass where the metal tore
        foreach (int i in new[] { 0, cols - 1 })
        {
            int inner = i == 0 ? 2 : cols - 3;
            for (int j = 0; j < rows - 1; j++)
            {
                double dx = px[j + 1, i] - px[j, i], dz = pz[j + 1, i] - pz[j, i];
                double l = Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-9) continue;
                double nx = dz / l, nz = -dx / l;
                // facing away from the piece
                if (nx * (px[j + 1, i] - px[j + 1, inner]) + nz * (pz[j + 1, i] - pz[j + 1, inner]) < 0) { nx = -nx; nz = -nz; }
                int a = net.point(px[j, i], py[j, i], pz[j, i], nx, 0, nz, TORN);
                int b = net.point(px[j + 1, i], py[j + 1, i], pz[j + 1, i], nx, 0, nz, TORN);
                int c = net.point(px[j + 1, i], under(j + 1), pz[j + 1, i], nx, 0, nz, shade(0.72));
                int d = net.point(px[j, i], under(j), pz[j, i], nx, 0, nz, shade(0.72));
                net.quad(a, b, c, d);
            }
        }
        // the outer edge, and the edge of the hole in the middle
        foreach (int j in new[] { rows - 1, 0 })
        {
            double way = j == 0 ? -1 : 1;
            var top = new int[cols];
            var foot = new int[cols];
            for (int i = 0; i < cols; i++)
            {
                double nx = way * px[j, i] / rs[j], nz = way * pz[j, i] / rs[j];
                top[i] = net.point(px[j, i], py[j, i], pz[j, i], nx, 0, nz, shade(j == 0 ? 0.5 : 0.1));
                foot[i] = net.point(px[j, i], under(j), pz[j, i], nx, 0, nz, shade(j == 0 ? 0.62 : 0.3));
            }
            for (int i = 0; i < cols - 1; i++) net.quad(top[i], top[i + 1], foot[i + 1], foot[i]);
        }
        // the back: a low rim on the same rings as the face's edge, and inside it a flat field cut to the piece's outline
        int rimFrom = Array.IndexOf(rs, RIM_FROM);
        var below = new int[rows, cols];
        for (int j = rimFrom; j < rows; j++)
        for (int i = 0; i < cols; i++)
        {
            double grade = 0;
            if (!rough) backAt(rs[j], out grade);
            double l = Math.Sqrt(grade * grade + 1);
            double dull = 0.5 * (1 - smooth(0.002, 0.007, -BACK - under(j)));
            below[j, i] = net.point(px[j, i], under(j), pz[j, i], grade * px[j, i] / rs[j] / l, -1 / l, grade * pz[j, i] / rs[j] / l, shade(dull, 0.35 * patina(px[j, i] + 5, pz[j, i])));
        }
        for (int j = rimFrom; j < rows - 1; j++)
        for (int i = 0; i < cols - 1; i++)
            net.quad(below[j, i], below[j, i + 1], below[j + 1, i + 1], below[j + 1, i]);
        var loop = new List<THREE.Vector2>();
        var ids = new List<int>();
        void corner(int j, int i)
        {
            var v = new THREE.Vector2(px[j, i], pz[j, i]);
            if (loop.Count > 0 && loop[loop.Count - 1].distanceTo(v) < 1e-7) return;
            loop.Add(v);
            ids.Add(j == rimFrom ? below[j, i] : net.point(v.x, under(j), v.y, 0, -1, 0, shade(0.5, 0.35 * patina(v.x + 5, v.y))));
        }
        for (int j = 0; j <= rimFrom; j++) corner(j, 0);
        for (int i = 1; i < cols; i++) corner(rimFrom, i);
        for (int j = rimFrom - 1; j >= 0; j--) corner(j, cols - 1);
        for (int i = cols - 2; i > 0; i--) corner(0, i);
        foreach (var f in THREE.ShapeUtils.triangulateShape(new List<THREE.Vector2>(loop), new List<List<THREE.Vector2>>()))
            net.tri(ids[f[0]], ids[f[1]], ids[f[2]]);
    }

    // ---------------------------------------------------------------- what lies on the mater

    private const int CUT = 0, RETE = 1, RULE = 2;

    /// <summary>
    /// A band of metal lying on the face, or a line cut into it, along a path: the points of its middle line (x, and z down
    /// the face) and its width at each. A cut is only a dark line on the surface it is cut in, which lies at height y.
    /// </summary>
    private class Band
    {
        public int kind;
        public double[] x, z, w;
        /// <summary>the path comes back to where it began</summary>
        public bool closed;
        /// <summary>a cut in the back, not the face</summary>
        public bool back;
        public double y;
        /// <summary>it is laid no nearer the middle than this, and no further out than that</summary>
        public double beyond, within = 1e9;
        /// <summary>a star pointer: its two sides run together to a point</summary>
        public bool flame;
        /// <summary>the little picture draws it</summary>
        public bool pictured = true;
    }

    /// <summary>A whole circle round a point v above the astrolabe's middle.</summary>
    private static Band ring(int kind, double v, double r, double w, double step = 0.012)
    {
        int n = Math.Max(24, (int)Math.Ceiling(Math.PI * 2 * r / step));
        var b = new Band { kind = kind, x = new double[n], z = new double[n], w = new double[n], closed = true };
        for (int i = 0; i < n; i++)
        {
            double a = i * Math.PI * 2 / n;
            b.x[i] = r * Math.Cos(a);
            b.z[i] = -(v + r * Math.Sin(a));
            b.w[i] = w;
        }
        return b;
    }

    /// <summary>A straight run from one point to another (each x, and v up the face), its width changing evenly along it.</summary>
    private static Band run(int kind, double x0, double v0, double x1, double v1, double w0, double w1, double step = 0.02)
    {
        int n = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(sq(x1 - x0) + sq(v1 - v0)) / step) + 1);
        var b = new Band { kind = kind, x = new double[n], z = new double[n], w = new double[n] };
        for (int i = 0; i < n; i++)
        {
            double t = i / (n - 1.0);
            b.x[i] = x0 + (x1 - x0) * t;
            b.z[i] = -(v0 + (v1 - v0) * t);
            b.w[i] = w0 + (w1 - w0) * t;
        }
        return b;
    }

    /// <summary>
    /// A star pointer: a flame of metal that leaves a ring at (x0, v0), bends by way of (xc, vc) and comes to a point at
    /// (x1, v1). Its star sits most of the way along it.
    /// </summary>
    private static Band flame(double x0, double v0, double xc, double vc, double x1, double v1, double w = 0.024)
    {
        const int n = 10;
        var b = new Band { kind = RETE, x = new double[n], z = new double[n], w = new double[n], flame = true };
        for (int i = 0; i < n; i++)
        {
            double t = i / (n - 1.0), u = 1 - t;
            b.x[i] = u * u * x0 + 2 * u * t * xc + t * t * x1;
            b.z[i] = -(u * u * v0 + 2 * u * t * vc + t * t * v1);
            b.w[i] = w * Math.Pow(u, 0.7);
        }
        return b;
    }

    /// <summary>The nine star pointers: where each leaves its ring, the way it bends, and where it points (x, and v up the face).</summary>
    private static readonly double[][] FLAMES =
    {
        // inside the ring of the sun's path, at the top
        new[] { 0.098, 0.268, 0.085, 0.2, 0.028, 0.176 },
        new[] { -0.136, 0.236, -0.07, 0.225, -0.062, 0.15 },
        new[] { 0.02, 0.071, 0.075, 0.085, 0.08, 0.15 },
        // between that ring and the rim, lower left
        new[] { -0.176, -0.249, -0.17, -0.17, -0.118, -0.135 },
        new[] { -0.011, -0.205, -0.06, -0.19, -0.098, -0.236 },
        new[] { -0.206, 0.025, -0.25, 0.03, -0.266, -0.03 },
        // and lower right
        new[] { 0.226, -0.203, 0.2, -0.14, 0.142, -0.118 },
        new[] { 0.152, -0.263, 0.15, -0.2, 0.1, -0.165 },
        new[] { 0.212, 0.043, 0.255, 0.05, 0.276, -0.014 },
    };

    /// <summary>where along its pointer a star sits</summary>
    private const double STAR_AT = 0.56;

    private static double[] star(double[] f)
    {
        double t = STAR_AT, u = 1 - t;
        return new[] { u * u * f[0] + 2 * u * t * f[2] + t * t * f[4], -(u * u * f[1] + 2 * u * t * f[3] + t * t * f[5]) };
    }

    /// <summary>The rule's two arms: how far from the middle, and how wide there. Each ends in a point just short of the limb.</summary>
    private static readonly double[][] ARM = { new[] { 0.058, 0.03 }, new[] { 0.1, 0.03 }, new[] { 0.16, 0.028 }, new[] { 0.22, 0.026 }, new[] { 0.28, 0.024 }, new[] { 0.3, 0.022 }, new[] { 0.322, 0.012 }, new[] { 0.34, 0 } };

    private static readonly List<Band> BANDS = bands();

    private static List<Band> bands()
    {
        var l = new List<Band>();
        Band plate(Band b, bool pictured = false)
        {
            b.beyond = HOLE + 0.005;
            b.within = 0.337;
            b.pictured = pictured;
            return b;
        }
        // -- cut in the plate: the circles of the sky, the circles of height above the horizon, and the two lines that quarter it
        foreach (double r in new[] { 0.118, 0.186, 0.262 }) l.Add(plate(ring(CUT, 0, r, 0.005, 0.02), true));
        foreach (var (v, r) in new[] { (0.085, 0.07), (0.105, 0.13), (0.14, 0.2), (0.2, 0.3) }) l.Add(plate(ring(CUT, v, r, 0.0045, 0.02)));
        l.Add(plate(run(CUT, 0, -0.34, 0, 0.34, 0.0045, 0.0045)));
        l.Add(plate(run(CUT, -0.34, 0, 0.34, 0, 0.0045, 0.0045)));
        // -- cut in the limb: the scale of degrees, between two circles
        foreach (double r in new[] { SCALE_IN, SCALE_OUT })
        {
            var c = ring(CUT, 0, r, 0.004, 0.02);
            c.y = BAND;
            c.pictured = false;
            l.Add(c);
        }
        for (int k = 0; k < 72; k++)
        {
            // every fifth degree; every fifteenth is longer, and every thirtieth runs right across
            double a = k * Math.PI / 36;
            double to = k % 6 == 0 ? SCALE_OUT : k % 3 == 0 ? 0.406 : 0.393;
            var t = run(CUT, SCALE_IN * Math.Cos(a), SCALE_IN * Math.Sin(a), to * Math.Cos(a), to * Math.Sin(a), k % 3 == 0 ? 0.006 : 0.0045, k % 3 == 0 ? 0.006 : 0.0045, 1);
            t.y = BAND;
            t.pictured = k % 3 == 0;
            l.Add(t);
        }
        // -- cut in the back: two circles and a cross
        foreach (double r in new[] { 0.19, 0.33 })
        {
            var c = ring(CUT, 0, r, 0.005, 0.02);
            c.back = true;
            c.y = -BACK;
            c.pictured = false;
            l.Add(c);
        }
        foreach (var (x, v) in new[] { (0.41, 0.0), (0.0, 0.41) })
        {
            var c = run(CUT, -x, -v, x, v, 0.005, 0.005);
            c.back = true;
            c.y = -BACK;
            c.beyond = HOLE + 0.005;
            c.pictured = false;
            l.Add(c);
        }
        // -- the rete: its rim, the ring of the sun's path, the ring round the pin, the strut down to the rim, and the pointers
        l.Add(ring(RETE, 0, RIM_R, RIM_W));
        l.Add(ring(RETE, ECL_V, ECL_R, ECL_W));
        l.Add(ring(RETE, 0, 0.055, 0.038));
        l.Add(run(RETE, 0, -0.07, 0, -(RIM_R - RIM_W / 2 + 0.004), 0.022, 0.022));
        foreach (var f in FLAMES) l.Add(flame(f[0], f[1], f[2], f[3], f[4], f[5]));
        // -- the rule: a ring round the pin and an arm each way
        l.Add(ring(RULE, 0, 0.051, 0.03));
        foreach (double turn in new[] { 0, Math.PI })
        {
            double a = RULE_A * Math.PI / 180 + turn;
            var arm = new Band { kind = RULE, x = new double[ARM.Length], z = new double[ARM.Length], w = new double[ARM.Length], flame = true };
            for (int i = 0; i < ARM.Length; i++)
            {
                arm.x[i] = ARM[i][0] * Math.Cos(a);
                arm.z[i] = -ARM[i][0] * Math.Sin(a);
                arm.w[i] = ARM[i][1];
            }
            l.Add(arm);
        }
        return l;
    }

    /// <summary>How far a point lies inside a piece and inside a band's own bounds (negative outside).</summary>
    private static double clip(Band b, int p, double gap, double x, double z)
    {
        double r = Math.Sqrt(x * x + z * z);
        return Math.Min(inside(p, x, z, gap), Math.Min(b.within - r, r - b.beyond));
    }

    /// <summary>How much of the straight line from one point to another a piece holds: from `from` to `to` of the way along it. False if none of it.</summary>
    private static bool span(Band b, int p, double gap, double x0, double z0, double x1, double z1, out double from, out double to)
    {
        double d0 = clip(b, p, gap, x0, z0), d1 = clip(b, p, gap, x1, z1);
        from = 0;
        to = 1;
        if (d0 >= 0 && d1 >= 0) return true;
        if (d0 < 0 && d1 < 0) return false;
        // lo stays on the first point's side of the edge
        double lo = 0, hi = 1;
        for (int it = 0; it < 14; it++)
        {
            double m = (lo + hi) / 2;
            if ((clip(b, p, gap, x0 + (x1 - x0) * m, z0 + (z1 - z0) * m) >= 0) == (d0 >= 0)) lo = m;
            else hi = m;
        }
        if (d0 >= 0) to = lo;
        else from = hi;
        return to - from > 1e-4;
    }

    /// <summary>The way across a band at each of its points (to the left of the way it runs): square to the path there.</summary>
    private static void across(Band b, out double[] ax, out double[] az)
    {
        int n = b.x.Length;
        ax = new double[n];
        az = new double[n];
        for (int i = 0; i < n; i++)
        {
            int i0 = b.closed ? (i + n - 1) % n : Math.Max(0, i - 1), i1 = b.closed ? (i + 1) % n : Math.Min(n - 1, i + 1);
            double dx = b.x[i1] - b.x[i0], dz = b.z[i1] - b.z[i0], l = Math.Sqrt(dx * dx + dz * dz);
            ax[i] = dz / l;
            az[i] = -dx / l;
        }
    }

    /// <summary>
    /// Lays one piece's share of a band. A band of metal has a flat top, its two upper edges taken off, and upright sides;
    /// where a crack ends it, the end is closed with a face of torn metal. A cut is only its flat top.
    /// </summary>
    private static void lay(Net net, Band b, int p)
    {
        int n = b.x.Length;
        bool cut = b.kind == CUT;
        double lo = cut ? b.y + (b.back ? -0.0012 : 0.0012) : b.kind == RETE ? -WORN - 0.002 : RETE_Y - 0.002;
        double hi = cut ? lo : b.kind == RETE ? RETE_Y : RULE_Y;
        double bevel = cut ? 0 : 0.004;
        var topC = cut ? CUT_C : b.kind == RETE ? shade(0.04) : RULE_C;
        var edgeC = cut ? CUT_C : b.kind == RETE ? shade(0) : new THREE.Color().copy(BRIGHT).lerp(PALE, 0.5);
        var sideC = shade(0.42);
        double up = b.back ? -1 : 1;
        across(b, out var ax, out var az);
        int segs = b.closed ? n : n - 1;
        for (int s = 0; s < segs; s++)
        {
            int i = s, k = (s + 1) % n;
            double h0 = b.w[i] / 2, h1 = b.w[k] / 2;
            if (h0 <= 0 && h1 <= 0) continue;
            // the top is narrower than the foot by the bevel on each side (less where the band itself is very narrow)
            double b0 = Math.Min(bevel, h0 * 0.45), b1 = Math.Min(bevel, h1 * 0.45);
            // a point on one side of this stretch (side 1 or -1), at the band's foot or on its narrower top, t of the way along
            double X(double side, bool top, double t) => b.x[i] + side * ax[i] * (h0 - (top ? b0 : 0)) + (b.x[k] + side * ax[k] * (h1 - (top ? b1 : 0)) - b.x[i] - side * ax[i] * (h0 - (top ? b0 : 0))) * t;
            double Z(double side, bool top, double t) => b.z[i] + side * az[i] * (h0 - (top ? b0 : 0)) + (b.z[k] + side * az[k] * (h1 - (top ? b1 : 0)) - b.z[i] - side * az[i] * (h0 - (top ? b0 : 0))) * t;
            if (!span(b, p, GAP, X(1, false, 0), Z(1, false, 0), X(1, false, 1), Z(1, false, 1), out double la, out double lb)) continue;
            if (!span(b, p, GAP, X(-1, false, 0), Z(-1, false, 0), X(-1, false, 1), Z(-1, false, 1), out double ra, out double rb)) continue;
            int P(double side, bool top, double y, double t, double nx, double ny, double nz, THREE.Color c)
            {
                double x = X(side, top, t), z = Z(side, top, t);
                if (cut && !b.back) y -= worn(p, x, z);
                return net.point(x, y, z, nx, ny, nz, c);
            }
            net.quad(P(1, true, hi, la, 0, up, 0, topC), P(1, true, hi, lb, 0, up, 0, topC), P(-1, true, hi, rb, 0, up, 0, topC), P(-1, true, hi, ra, 0, up, 0, topC));
            if (cut) continue;
            double shoulder = hi - bevel;
            foreach (int side in new[] { 1, -1 })
            {
                double ta = side == 1 ? la : ra, tb = side == 1 ? lb : rb;
                // the way out from the band on this side, at each end of the stretch
                double ox0 = side * (ax[i] + (ax[k] - ax[i]) * ta), oz0 = side * (az[i] + (az[k] - az[i]) * ta);
                double ox1 = side * (ax[i] + (ax[k] - ax[i]) * tb), oz1 = side * (az[i] + (az[k] - az[i]) * tb);
                // the edge taken off
                net.quad(P(side, true, hi, ta, ox0 * 0.7, 0.7, oz0 * 0.7, edgeC), P(side, true, hi, tb, ox1 * 0.7, 0.7, oz1 * 0.7, edgeC),
                    P(side, false, shoulder, tb, ox1 * 0.7, 0.7, oz1 * 0.7, edgeC), P(side, false, shoulder, ta, ox0 * 0.7, 0.7, oz0 * 0.7, edgeC));
                // the upright side
                net.quad(P(side, false, shoulder, ta, ox0, 0, oz0, sideC), P(side, false, shoulder, tb, ox1, 0, oz1, sideC),
                    P(side, false, lo, tb, ox1, 0, oz1, sideC), P(side, false, lo, ta, ox0, 0, oz0, sideC));
            }
            // where a crack ends it
            double dx = b.x[k] - b.x[i], dz = b.z[k] - b.z[i], dl = Math.Sqrt(dx * dx + dz * dz);
            dx /= dl;
            dz /= dl;
            void end(double tl, double tr, double way)
            {
                int a = P(1, false, lo, tl, dx * way, 0, dz * way, TORN), c = P(1, false, shoulder, tl, dx * way, 0, dz * way, TORN), d = P(1, true, hi, tl, dx * way, 0, dz * way, TORN);
                int e = P(-1, true, hi, tr, dx * way, 0, dz * way, TORN), f = P(-1, false, shoulder, tr, dx * way, 0, dz * way, TORN), g = P(-1, false, lo, tr, dx * way, 0, dz * way, TORN);
                net.tri(a, c, f);
                net.tri(a, f, g);
                net.tri(c, d, e);
                net.tri(c, e, f);
            }
            if (la > 0 || ra > 0) end(la, ra, -1);
            if (lb < 1 || rb < 1) end(lb, rb, 1);
        }
    }

    /// <summary>A star: a small bright stud, cut like a stone, on its pointer.</summary>
    private static void stud(Net net, double x, double z)
    {
        var g = new THREE.OctahedronGeometry(0.018);
        g.scale(1, 0.62, 1);
        g.translate(x, RETE_Y + 0.004, z);
        net.add(g, PALE);
    }

    // ---------------------------------------------------------------- the throne and the ring

    private static double[] bend(double x0, double v0, double xc, double vc, double x1, double v1, double t)
    {
        double u = 1 - t;
        return new[] { u * u * x0 + 2 * u * t * xc + t * t * x1, u * u * v0 + 2 * u * t * vc + t * t * v1 };
    }

    /// <summary>
    /// The throne's outline, as points (x to the right, v up from the middle), going round against the clock: up a hollow
    /// flank from the limb, round the head the eye is in, down the other flank and back along the limb.
    /// </summary>
    private static List<double[]> throneOutline()
    {
        var pts = new List<double[]>();
        double foot = R - 0.004, a = 24 * Math.PI / 180;
        double fx = foot * Math.Sin(a), fv = foot * Math.Cos(a);
        double la = -40 * Math.PI / 180;
        double jx = LOBE * Math.Cos(la), jv = EYE_V + LOBE * Math.Sin(la);
        for (int i = 0; i < 8; i++) pts.Add(bend(fx, fv, 0.07, R + 0.012, jx, jv, i / 8.0));
        for (int i = 0; i <= 18; i++)
        {
            double t = la + (Math.PI - 2 * la) * i / 18;
            pts.Add(new[] { LOBE * Math.Cos(t), EYE_V + LOBE * Math.Sin(t) });
        }
        for (int i = 1; i <= 8; i++) pts.Add(bend(-jx, jv, -0.07, R + 0.012, -fx, fv, i / 8.0));
        for (int i = 1; i < 8; i++)
        {
            double t = -a + 2 * a * i / 8;
            pts.Add(new[] { foot * Math.Sin(t), foot * Math.Cos(t) });
        }
        return pts;
    }

    /// <summary>The throne, the link through its eye, and the ring that hangs in the link: they belong to the top piece.</summary>
    private static void throne(Net net)
    {
        var pts = new List<THREE.Vector2>();
        foreach (var q in throneOutline()) pts.Add(new THREE.Vector2(q[0], q[1]));
        var shape = new THREE.Shape(pts);
        var eye = new List<THREE.Vector2>();
        for (int i = 0; i < 14; i++) eye.Add(new THREE.Vector2(EYE * Math.Cos(i * Math.PI / 7), EYE_V + EYE * Math.Sin(i * Math.PI / 7)));
        shape.holes.Add(new THREE.Path(eye));
        const double bevel = 0.005;
        var g = new THREE.ExtrudeGeometry(shape, new THREE.ExtrudeGeometryOptions { depth = THRONE_HI - THRONE_LO - bevel * 2, bevelEnabled = true, bevelSize = bevel, bevelThickness = bevel, bevelSegments = 1, curveSegments = 4 });
        // drawn standing up; laid down, with the top of the head toward -z
        g.rotateX(-Math.PI / 2);
        g.translate(0, THRONE_LO + bevel, 0);
        net.add(g, shade(0.1));
        double mid = (THRONE_LO + THRONE_HI) / 2;
        // the link stands across the throne, through the eye and over the top of the head
        var link = new THREE.TorusGeometry(LINK_R, LINK_T, 6, 18);
        link.rotateY(Math.PI / 2);
        link.translate(0, mid, -(EYE_V + LINK_R));
        net.add(link, shade(0.06));
        var hang = new THREE.TorusGeometry(RING_R, RING_T, 8, 30);
        hang.rotateX(Math.PI / 2);
        hang.translate(0, mid, -(R + RING_AT));
        net.add(hang, shade(0.02));
    }

    /// <summary>The new pin that holds the astrolabe together again: a shaft with a round head, and the wedge through it.</summary>
    private static void pin(Net net)
    {
        var bright = new THREE.Color().copy(BRIGHT).lerp(PALE, 0.1);
        double top = RULE_Y + 0.013;
        var shaft = new THREE.CylinderGeometry(0.03, 0.03, top + BACK + 0.004, 14);
        shaft.translate(0, (top - BACK - 0.004) / 2, 0);
        net.add(shaft, bright);
        var cap = new THREE.SphereGeometry(0.03, 14, 4, 0, Math.PI * 2, 0, Math.PI / 2);
        cap.scale(1, 0.4, 1);
        cap.translate(0, top, 0);
        net.add(cap, bright);
        var head = new THREE.CylinderGeometry(0.044, 0.05, 0.008, 16);
        head.translate(0, -BACK - 0.004, 0);
        net.add(head, bright);
        // the wedge: wider at one end, so it is driven in tight
        var wedge = new THREE.BoxGeometry(0.16, 0.012, 0.02);
        var wp = wedge.attributes.position.array;
        for (int i = 0; i < wp.Length; i += 3) wp[i + 2] *= wp[i] > 0 ? 1.35f : 0.6f;
        wedge.rotateY(0.7);
        wedge.translate(0, RULE_Y + 0.006, 0);
        net.add(wedge, shade(0.14));
    }

    // ---------------------------------------------------------------- what the game uses

    /// <summary>Old brass that takes its colour from the model: bright where it stands up, deep and a little green in the hollows.</summary>
    public static THREE.MeshStandardMaterial brass() =>
        new THREE.MeshStandardMaterial { vertexColors = true, metalness = 0.8, roughness = 0.34 };

    /// <summary>Everything one piece is made of.</summary>
    private static void build(Net net, int p)
    {
        body(net, p, false);
        foreach (var b in BANDS) lay(net, b, p);
        foreach (var f in FLAMES)
        {
            var s = star(f);
            if (inside(p, s[0], s[1]) > 0) stud(net, s[0], s[1]);
        }
        if (p == 0) throne(net);
    }

    /// <summary>A plain block over the throne and the ring, for the stand-in that rays meet.</summary>
    private static THREE.BufferGeometry throneBlock()
    {
        var g = new THREE.BoxGeometry(0.4, 0.1, TOP - R + 0.06);
        g.translate(0, -0.004, -(R - 0.06 + TOP) / 2);
        return g;
    }

    /// <summary>One broken piece (0 the top with the throne, 1 the lower left, 2 the lower right), lying where it belongs in the whole astrolabe.</summary>
    public static THREE.Mesh piece(int p)
    {
        p = ((p % 3) + 3) % 3;
        var drawn = new Net();
        build(drawn, p);
        var rough = new Net();
        body(rough, p, true);
        if (p == 0) rough.add(throneBlock(), BRIGHT);
        var m = new Slabbed(drawn.geometry(), brass(), rough.geometry());
        m.castShadow = true;
        return m;
    }

    /// <summary>The whole astrolabe: the three pieces put together, the joins showing as fine dark lines, and a new pin through the middle.</summary>
    public static THREE.Group whole()
    {
        var g = new THREE.Group();
        var net = new Net();
        for (int p = 0; p < 3; p++) build(net, p);
        pin(net);
        var slab = new THREE.CylinderGeometry(R, R, BACK + HIGH + 0.012, 24);
        slab.translate(0, (HIGH + 0.012 - BACK) / 2, 0);
        var m = new Slabbed(net.geometry(), brass(), THREE.BufferGeometryUtils.mergeGeometries(new List<THREE.BufferGeometry> { slab, throneBlock() }, false));
        m.castShadow = true;
        g.add(m);
        // what the pieces are glued to: only seen down the joins
        var glue = new THREE.Mesh(new THREE.CylinderGeometry(R - 0.006, R - 0.006, 0.01, 40), new THREE.MeshStandardMaterial { color = 0x2a2112, roughness = 0.9 });
        glue.position.y = -BACK + 0.008;
        g.add(glue);
        return g;
    }

    // ---------------------------------------------------------------- the flat picture

    /// <summary>
    /// The outline of one piece's share of the mater seen from the front, as points (x to the right, y down), for drawing
    /// it flat: all of it, or only the band of it between two circles. `gap` is half the width left open along each crack.
    /// </summary>
    private static List<double[]> outline(int p, double gap, double from = HOLE, double to = R)
    {
        var pts = new List<double[]>();
        double a(double r) => angleA(p, r) + Math.Asin(Math.Min(0.95, gap / r));
        double b(double r) => angleB(p, r) - Math.Asin(Math.Min(0.95, gap / r));
        void arc(double r, double a0, double a1)
        {
            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(a1 - a0) / (Math.PI / 36)));
            for (int i = 0; i <= n; i++) pts.Add(polar(r, a0 + (a1 - a0) * i / n));
        }
        // out along the first crack, round the outside, back in along the second, and round the inside
        pts.Add(polar(from, a(from)));
        foreach (double r in NODE_R)
            if (r > from + 1e-6 && r < to - 1e-6) pts.Add(polar(r, a(r)));
        arc(to, a(to), b(to));
        for (int i = NODE_R.Length - 1; i >= 0; i--)
            if (NODE_R[i] > from + 1e-6 && NODE_R[i] < to - 1e-6) pts.Add(polar(NODE_R[i], b(NODE_R[i])));
        arc(from, b(from), a(from));
        return pts;
    }

    /// <summary>The stretches of a band's middle line that one piece holds, each as a row of points.</summary>
    private static List<List<double[]>> stretches(Band b, int p, double gap)
    {
        var all = new List<List<double[]>>();
        int n = b.x.Length, segs = b.closed ? n : n - 1;
        List<double[]> now = null;
        for (int s = 0; s < segs; s++)
        {
            int i = s, k = (s + 1) % n;
            if (!span(b, p, gap, b.x[i], b.z[i], b.x[k], b.z[k], out double t0, out double t1))
            {
                now = null;
                continue;
            }
            if (now == null || t0 > 0)
            {
                now = new List<double[]> { new[] { b.x[i] + (b.x[k] - b.x[i]) * t0, b.z[i] + (b.z[k] - b.z[i]) * t0 } };
                all.Add(now);
            }
            now.Add(new[] { b.x[i] + (b.x[k] - b.x[i]) * t1, b.z[i] + (b.z[k] - b.z[i]) * t1 });
            if (t1 < 1) now = null;
        }
        return all;
    }

    private static string num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The astrolabe drawn flat, as SVG shapes on a square grid with its middle at (cx, cy) and its limb `half` from there
    /// (the middle is below the grid's, to leave room for the throne and the ring): the picture on the workbench page. The
    /// pieces in `have` (bit p for piece p) are drawn in brass; the others only as the outline of the place they belong, so
    /// the page shows which are still to be found. It is drawn from the same cracks and the same parts as the model, so a
    /// piece in the picture is the piece in the hand. With all three it has its pin again.
    /// </summary>
    public static string picture(int have, double cx = 32, double cy = 39.6, double half = 22.2)
    {
        const string bright = "#e7bb55", light = "#f8e3a6", plate = "#c0933a", edge = "#6f5215", deep = "#3b2a10", pale = "#fff6d6", faint = "#b39c72";
        const double gap = 0.008;
        double s = half / R;
        string X(double v) => num(cx + v * s);
        string Y(double v) => num(cy + v * s);
        string path(List<double[]> pts, bool close = true)
        {
            var d = new System.Text.StringBuilder();
            for (int i = 0; i < pts.Count; i++) d.Append(i == 0 ? "M" : "L").Append(X(pts[i][0])).Append(' ').Append(Y(pts[i][1]));
            if (close) d.Append('Z');
            return d.ToString();
        }
        string line(string d, string colour, double width, string more = "") => $"<path d='{d}' fill='none' stroke='{colour}' stroke-width='{num(width)}'{more}/>";
        var crown = new List<double[]>();
        foreach (var q in throneOutline()) crown.Add(new[] { q[0], -q[1] });
        string hung = $"cx='{X(0)}' cy='{Y(-(R + RING_AT))}' r='{num(RING_R * s)}' fill='none'";
        string link = $"M{X(0)} {Y(-EYE_V)}L{X(0)} {Y(-(EYE_V + LINK_R * 2))}";
        var sb = new System.Text.StringBuilder();
        for (int p = 0; p < 3; p++)
        {
            string whole = path(outline(p, gap));
            if ((have & (1 << p)) == 0)
            {
                // a place still empty
                if (p == 0)
                {
                    sb.Append($"<circle {hung} stroke='{faint}' stroke-width='1.1'/>");
                    sb.Append($"<path d='{path(crown)}' fill='{faint}' opacity='0.2'/>");
                    sb.Append(line(path(crown), faint, 1.1, " stroke-linejoin='round'"));
                }
                sb.Append($"<path d='{whole}' fill='{faint}' opacity='0.2'/>");
                sb.Append(line(whole, faint, 1.1, " stroke-linejoin='round'"));
                continue;
            }
            if (p == 0)
            {
                // the ring, the throne it hangs from and the link between them: the limb lies over the throne's foot
                sb.Append($"<circle {hung} stroke='{edge}' stroke-width='{num(RING_T * 2 * s + 1.1)}'/>");
                sb.Append($"<circle {hung} stroke='{bright}' stroke-width='{num(RING_T * 2 * s)}'/>");
                sb.Append($"<path d='{path(crown)}' fill='{bright}' stroke='{edge}' stroke-width='0.9' stroke-linejoin='round'/>");
                sb.Append($"<circle cx='{X(0)}' cy='{Y(-EYE_V)}' r='{num(EYE * s)}' fill='{deep}'/>");
                sb.Append(line(link, edge, LINK_T * 2 * s + 1, " stroke-linecap='round'"));
                sb.Append(line(link, light, LINK_T * 2 * s, " stroke-linecap='round'"));
            }
            // the plate, and the limb round it
            sb.Append($"<path d='{whole}' fill='{plate}'/>");
            sb.Append($"<path d='{path(outline(p, gap, 0.352, R))}' fill='{bright}'/>");
            sb.Append($"<path d='{path(outline(p, gap, 0.357, 0.373))}' fill='{light}'/>");
            // what is cut in them
            foreach (var b in BANDS)
                if (b.kind == CUT && b.pictured)
                    foreach (var part in stretches(b, p, gap))
                        sb.Append(line(path(part, false), edge, b.y > 0 ? 0.7 : 0.5, b.y > 0 ? "" : " opacity='0.55'"));
            // the rete: every part first in its dark edge, then in brass, so the parts run into each other
            foreach (bool inked in new[] { true, false })
            foreach (var b in BANDS)
            {
                if (b.kind != RETE) continue;
                if (b.flame)
                {
                    if (inside(p, b.x[0], b.z[0], gap) < 0) continue;
                    across(b, out var ax, out var az);
                    var tongue = new List<double[]>();
                    for (int i = 0; i < b.x.Length; i++) tongue.Add(new[] { b.x[i] + ax[i] * b.w[i] / 2, b.z[i] + az[i] * b.w[i] / 2 });
                    for (int i = b.x.Length - 2; i >= 0; i--) tongue.Add(new[] { b.x[i] - ax[i] * b.w[i] / 2, b.z[i] - az[i] * b.w[i] / 2 });
                    sb.Append(inked ? $"<path d='{path(tongue)}' fill='{edge}' stroke='{edge}' stroke-width='1' stroke-linejoin='round'/>" : $"<path d='{path(tongue)}' fill='{bright}'/>");
                    continue;
                }
                foreach (var part in stretches(b, p, gap))
                    sb.Append(line(path(part, false), inked ? edge : bright, b.w[0] * s + (inked ? 1 : 0)));
            }
            // the stars
            foreach (var f in FLAMES)
            {
                var at = star(f);
                if (inside(p, at[0], at[1], gap) > 0)
                    sb.Append($"<circle cx='{X(at[0])}' cy='{Y(at[1])}' r='{num(0.017 * s)}' fill='{pale}' stroke='{edge}' stroke-width='0.5'/>");
            }
            // the rule, over everything
            foreach (bool inked in new[] { true, false })
            foreach (var b in BANDS)
            {
                if (b.kind != RULE) continue;
                if (b.flame)
                {
                    if (inside(p, b.x[1], b.z[1], gap) < 0) continue;
                    across(b, out var ax, out var az);
                    var arm = new List<double[]>();
                    for (int i = 0; i < b.x.Length; i++) arm.Add(new[] { b.x[i] + ax[i] * b.w[i] / 2, b.z[i] + az[i] * b.w[i] / 2 });
                    for (int i = b.x.Length - 2; i >= 0; i--) arm.Add(new[] { b.x[i] - ax[i] * b.w[i] / 2, b.z[i] - az[i] * b.w[i] / 2 });
                    sb.Append(inked ? $"<path d='{path(arm)}' fill='{edge}' stroke='{edge}' stroke-width='1' stroke-linejoin='round'/>" : $"<path d='{path(arm)}' fill='{light}'/>");
                    continue;
                }
                foreach (var part in stretches(b, p, gap))
                    sb.Append(line(path(part, false), inked ? edge : light, b.w[0] * s + (inked ? 1 : 0)));
            }
            sb.Append(line(whole, edge, 1, " stroke-linejoin='round'"));
        }
        if ((have & 7) == 7)
        {
            // put together again: the pin and its wedge
            double wx = 0.08 * Math.Cos(0.7), wz = -0.08 * Math.Sin(0.7);
            string wedge = $"M{X(-wx)} {Y(-wz)}L{X(wx)} {Y(wz)}";
            sb.Append(line(wedge, edge, 2.2, " stroke-linecap='round'"));
            sb.Append(line(wedge, bright, 1.1, " stroke-linecap='round'"));
            sb.Append($"<circle cx='{X(0)}' cy='{Y(0)}' r='{num(0.034 * s)}' fill='{light}' stroke='{edge}' stroke-width='0.7'/>");
        }
        return sb.ToString();
    }
}
