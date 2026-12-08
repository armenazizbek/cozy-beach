using System;
using System.Collections.Generic;

/// <summary>
/// The pirate medallion, modelled once: a round gold piece with a raised rim, a ring of beads and a smug skull over crossed
/// bones, broken along three cracks. Its three pieces (the finds), the whole medallion on the camp shelf and the one seated in
/// the great door are all cut from this one shape, and the camp's pages draw their little picture of it from the same
/// cracks and face, so the pieces always fit each other and every place shows the same thing.
///
/// It lies flat and face up (+y), with the top of the skull toward -z, and measures R from the middle to the rim. Angles
/// are counted the way the face is read: 0 at the right, 90 at the top of the skull.
///
/// The face is a height above the flat field, given by a function (relief), and each piece is a net of points laid over it:
/// rings round the middle, crossed by lines from crack to crack. The rings follow the skull's edge inside and the round bands
/// outside, and the first and last lines follow the cracks, so every edge that must be sharp runs along the net and not
/// across it. The small sharp things (beads, bones, eyelids, teeth) are shapes of their own, set on top.
/// </summary>
public static class Medallion
{
    /// <summary>from the middle to the rim</summary>
    public const double R = 0.5;
    /// <summary>the back lies this far below the field</summary>
    public const double BACK = 0.05;
    /// <summary>how far the top of the skull stands above the field</summary>
    public const double HIGH = 0.074;
    /// <summary>half the width of a crack</summary>
    private const double GAP = 0.0035;
    /// <summary>the broken edges are worn down by this much, over the same width</summary>
    private const double WORN = 0.014;
    /// <summary>from this circle outward the rings are round; inside it they follow the skull</summary>
    private const double INNER = 0.3;
    private const double BEAD_R = 0.378, BEAD = 0.027;
    private const int BEADS = 24;
    private const double EYE_X = 0.086, EYE_Z = -0.05;
    /// <summary>how dull the flat field is next to what stands up from it (0 bright .. 1 deep)</summary>
    private const double FIELD = 0.55;
    private static readonly THREE.Color BRIGHT = new THREE.Color(0xf2bd38);
    private static readonly THREE.Color DEEP = new THREE.Color(0x4a2e0c);

    /// <summary>
    /// The three cracks: the angle (degrees) each one has at every radius below, so they zigzag. They start between the eyes,
    /// run out between the cheeks and the bones, and pass between two beads. Piece 0 is the left eye, 1 the grin, 2 the right eye.
    /// </summary>
    private static readonly double[] NODE_R = { 0.0, 0.06, 0.12, 0.18, 0.235, 0.30, 0.336, 0.378, 0.42, 0.464, 0.5 };
    private static readonly double[][] CRACK =
    {
        new double[] { 90, 90, 93, 86.5, 93.5, 87.5, 91, 90, 92.6, 88.6, 90.6 },
        new double[] { 205, 205, 199, 208.5, 201, 209, 205.5, 210, 212.4, 208.4, 210.6 },
        new double[] { 335, 335, 341, 331.5, 339, 331, 334.5, 330, 327.6, 331.6, 329.6 },
    };

    // ---------------------------------------------------------------- small helpers

    private static double clamp01(double t) => t < 0 ? 0 : t > 1 ? 1 : t;
    private static double sq(double v) => v * v;

    private static double smooth(double a, double b, double x)
    {
        double t = clamp01((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    /// <summary>The smaller of two distances, with the corner between them rounded over k.</summary>
    private static double smin(double a, double b, double k)
    {
        double h = clamp01(0.5 + 0.5 * (b - a) / k);
        return b + (a - b) * h - k * h * (1 - h);
    }

    /// <summary>0 outside a shape, rising over a rounded shoulder of width w to 1 inside (d is negative inside).</summary>
    private static double pillow(double d, double w)
    {
        double u = clamp01(-d / w);
        return Math.Sqrt(Math.Max(0, 1 - (1 - u) * (1 - u)));
    }

    private static double ellipse(double x, double z, double cx, double cz, double a, double b) =>
        (Math.Sqrt(sq((x - cx) / a) + sq((z - cz) / b)) - 1) * Math.Min(a, b);

    private static double roundBox(double x, double z, double cx, double cz, double hx, double hz, double r)
    {
        double qx = Math.Abs(x - cx) - hx + r, qz = Math.Abs(z - cz) - hz + r;
        return Math.Sqrt(sq(Math.Max(qx, 0)) + sq(Math.Max(qz, 0))) + Math.Min(Math.Max(qx, qz), 0) - r;
    }

    // ---------------------------------------------------------------- the face

    /// <summary>How far a point is outside the skull's edge (negative inside): a round cranium and a squarer jaw, run together.</summary>
    private static double skullEdge(double x, double z) =>
        smin(ellipse(x, z, 0, -0.045, 0.2, 0.172), roundBox(x, z, 0, 0.13, 0.104, 0.086, 0.04), 0.05);

    /// <summary>The skull as a smooth dome, before the eyes, nose and mouth are sunk into it.</summary>
    private static double dome(double x, double z)
    {
        double d = skullEdge(x, z);
        return d < 0 ? 0.07 * pillow(d, 0.115) + 0.004 * pillow(d, 0.014) : 0;
    }

    /// <summary>The line of the grin: it curls up at both ends, and higher on one side, which is what makes it a smirk.</summary>
    private static double grin(double x)
    {
        double u = x / 0.1;
        return 0.158 - 0.03 * u * u - 0.012 * u;
    }

    /// <summary>The height of the face above the field at a point, and how deep the gold's colour is there (0 bright .. 1 deep).</summary>
    private static double relief(double x, double z, out double dark)
    {
        double r = Math.Sqrt(x * x + z * z);
        // the rim, rounded over at the outside, and a fine step inside it
        double rim = 0.034 * smooth(0.432, 0.45, r);
        if (r > 0.478) rim -= 0.02 * (1 - Math.Sqrt(Math.Max(0, 1 - sq((r - 0.478) / 0.022))));
        double step = 0.012 * smooth(0.412, 0.42, r) * (1 - smooth(0.432, 0.44, r));
        double h = Math.Max(rim, step);
        // the ring that frames the skull
        double ring = Math.Abs(r - 0.318) / 0.014;
        if (ring < 1) h = Math.Max(h, 0.02 * Math.Sqrt(1 - ring * ring));
        double pit = 0;
        if (r < 0.26)
        {
            double edge = skullEdge(x, z);
            if (edge < 0)
            {
                h = dome(x, z);
                // the eye sockets: soft hollows
                foreach (int sx in new[] { -1, 1 })
                {
                    double e = ellipse(x, z, sx * EYE_X, EYE_Z, 0.056, 0.053);
                    h -= 0.05 * smooth(0.004, -0.02, e);
                    pit = Math.Max(pit, smooth(0, -0.012, e));
                }
                // the nose: a small hollow, pointed at the top
                double n = Math.Max(Math.Max(Math.Abs(x) * 0.92 - (z - 0.03) * 0.42, z - 0.086), 0.03 - z) - 0.004;
                h -= 0.04 * smooth(0.003, -0.012, n);
                pit = Math.Max(pit, smooth(0, -0.008, n));
                // the mouth: a dark band along the grin, in which the teeth stand
                if (edge < -0.004)
                {
                    double m = Math.Max(Math.Abs(z - grin(x)) - 0.031, Math.Abs(x) - 0.092);
                    double band = smooth(0.004, -0.008, m);
                    h -= 0.018 * band;
                    pit = Math.Max(pit, band);
                }
            }
        }
        // what stands up is bright, the field is duller, the hollows are deep
        dark = Math.Max(pit, FIELD * (1 - smooth(0.004, 0.02, h)));
        return h;
    }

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

    /// <summary>How much lower the face is near a piece's broken edges: they are worn, so the join shows as a fine groove.</summary>
    private static double worn(int p, double x, double z)
    {
        double r = Math.Sqrt(x * x + z * z);
        if (r < 1e-6) return WORN;
        double mid = middle(p);
        double th = Math.Atan2(-z, x);
        th += Math.PI * 2 * Math.Round((mid - th) / (Math.PI * 2));
        double d = Math.Min((th - angleA(p, r)) * r, (angleB(p, r) - th) * r) - GAP;
        return d >= WORN ? 0 : WORN - d;
    }

    private static double height(int p, double x, double z, out double dark) => relief(x, z, out dark) - worn(p, x, z);

    /// <summary>The back, as a height below the field: flat, with a low rounded rim, and how fast that changes going outward.</summary>
    private static double backAt(double r, out double grade)
    {
        const double e = 0.0008;
        double f(double q)
        {
            double rim = 0.012 * smooth(0.432, 0.45, q);
            if (q > 0.478) rim -= 0.012 * (1 - Math.Sqrt(Math.Max(0, 1 - sq((q - 0.478) / 0.022))));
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

    // ---------------------------------------------------------------- the net

    /// <summary>The skull's edge, as its distance from the middle in every direction (every half degree).</summary>
    private static readonly double[] RHO = skullOutline();

    private static double[] skullOutline()
    {
        var t = new double[720];
        for (int i = 0; i < t.Length; i++)
        {
            double a = i * Math.PI / 360, lo = 0.02, hi = 0.3;
            for (int it = 0; it < 32; it++)
            {
                double mid = (lo + hi) / 2;
                if (skullEdge(mid * Math.Cos(a), -mid * Math.Sin(a)) < 0) lo = mid;
                else hi = mid;
            }
            t[i] = (lo + hi) / 2;
        }
        return t;
    }

    private static double rho(double a)
    {
        double f = a / (Math.PI * 2) * RHO.Length;
        f -= Math.Floor(f / RHO.Length) * RHO.Length;
        int i = (int)Math.Floor(f) % RHO.Length;
        double t = f - Math.Floor(f);
        return RHO[i] + (RHO[(i + 1) % RHO.Length] - RHO[i]) * t;
    }

    private struct Ring
    {
        /// <summary>0: the skull's edge shrunk by v; 1: between the skull's edge and the round rings, v of the way; 2: a circle of radius v</summary>
        public int kind;
        public double v;
        /// <summary>a sharp fold: the two sides of it shade apart</summary>
        public bool fold;
    }

    private static readonly Ring[] RINGS = rings();
    /// <summary>a much coarser net over the same shape, for the stand-in that rays meet (see Slabbed)</summary>
    private static readonly Ring[] ROUGH = roughRings();

    private static Ring[] roughRings()
    {
        var l = new List<Ring> { new Ring { kind = 0, v = 0 } };
        foreach (double s in new[] { 0.25, 0.5, 0.75, 0.93, 1 }) l.Add(new Ring { kind = 0, v = s });
        foreach (double r in new[] { INNER, 0.318, 0.336, 0.378, 0.42, 0.432, 0.45, 0.478, R }) l.Add(new Ring { kind = 2, v = r });
        return l.ToArray();
    }

    private static Ring[] rings()
    {
        var l = new List<Ring> { new Ring { kind = 0, v = 0 } };
        for (int i = 1; i <= 20; i++) l.Add(new Ring { kind = 0, v = i * 0.04 });
        foreach (double s in new[] { 0.84, 0.89, 0.94, 0.98 }) l.Add(new Ring { kind = 0, v = s });
        l.Add(new Ring { kind = 0, v = 1, fold = true });
        l.Add(new Ring { kind = 1, v = 0.35 });
        l.Add(new Ring { kind = 1, v = 0.7 });
        foreach (double r in new[] { INNER, 0.304, 0.3075, 0.311, 0.318, 0.325, 0.3285, 0.332, 0.336, 0.378, 0.412, 0.416, 0.42, 0.432, 0.4365, 0.441, 0.4455, 0.45, 0.464, 0.478, 0.4835, 0.489, 0.4945, R })
            l.Add(new Ring { kind = 2, v = r });
        return l.ToArray();
    }

    private static double ringRadius(Ring g, double a) =>
        g.kind == 0 ? rho(a) * g.v : g.kind == 1 ? rho(a) + (INNER - rho(a)) * g.v : g.v;

    /// <summary>Where a ring meets one of a piece's two broken edges: the angle, half a crack's width in from the crack itself.</summary>
    private static double edgeAngle(Ring g, int p, bool end)
    {
        double th = end ? angleB(p, 0.1) : angleA(p, 0.1);
        for (int it = 0; it < 8; it++)
        {
            double r = ringRadius(g, th);
            double gap = Math.Asin(Math.Min(0.95, GAP / Math.Max(r, 1e-4)));
            th = end ? angleB(p, r) - gap : angleA(p, r) + gap;
        }
        return th;
    }

    /// <summary>Points, normals, colours and triangles, gathered into one geometry.</summary>
    private class Net
    {
        public readonly List<double> pos = new List<double>(), nrm = new List<double>();
        public readonly List<float> col = new List<float>();
        public readonly List<int> idx = new List<int>();

        public int point(double x, double y, double z, double nx, double ny, double nz, double dark)
        {
            pos.Add(x); pos.Add(y); pos.Add(z);
            nrm.Add(nx); nrm.Add(ny); nrm.Add(nz);
            col.Add((float)(BRIGHT.r + (DEEP.r - BRIGHT.r) * dark));
            col.Add((float)(BRIGHT.g + (DEEP.g - BRIGHT.g) * dark));
            col.Add((float)(BRIGHT.b + (DEEP.b - BRIGHT.b) * dark));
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

    /// <summary>One colour for a ready-made shape, so it can be joined to the rest.</summary>
    private static THREE.BufferGeometry tint(THREE.BufferGeometry g, double dark)
    {
        g.deleteAttribute("uv");
        int n = g.attributes.position.count;
        var c = new float[n * 3];
        for (int i = 0; i < n; i++)
        {
            c[i * 3] = (float)(BRIGHT.r + (DEEP.r - BRIGHT.r) * dark);
            c[i * 3 + 1] = (float)(BRIGHT.g + (DEEP.g - BRIGHT.g) * dark);
            c[i * 3 + 2] = (float)(BRIGHT.b + (DEEP.b - BRIGHT.b) * dark);
        }
        g.setAttribute("color", new THREE.BufferAttribute(c, 3));
        return g;
    }

    /// <summary>
    /// The body of one piece: its face, the worn broken edges, the outer edge and the back. With rough set it is the same
    /// shape on a far coarser net, a little proud of the real one and without the hollows, so everything on the face lies
    /// inside it.
    /// </summary>
    private static THREE.BufferGeometry body(int p, bool rough = false)
    {
        var net = new Net();
        var ringSet = rough ? ROUGH : RINGS;
        double span = angleB(p, 0) - angleA(p, 0);
        int lines = rough ? 9 : (int)Math.Round(span / (Math.PI / 54));        // a line every 3.3 degrees
        int cols = lines + 3;
        int rows = ringSet.Length;
        Func<double, double, double> h = (x, z) => height(p, x, z, out _);
        var at = new int[rows, cols];
        var outer = new int[rows, cols];
        var px = new double[rows, cols];
        var pz = new double[rows, cols];
        var py = new double[rows, cols];
        // the tip: where the piece's two edges meet, just short of the middle
        double mid = middle(p);
        double tip = GAP / Math.Sin(span / 2);
        for (int j = 0; j < rows; j++)
        {
            var g = ringSet[j];
            double a0 = edgeAngle(g, p, false), a1 = edgeAngle(g, p, true);
            for (int i = 0; i < cols; i++)
            {
                double x, z;
                if (j == 0)
                {
                    x = tip * Math.Cos(mid);
                    z = -tip * Math.Sin(mid);
                }
                else
                {
                    // the second line from each edge lies where the wear ends; the rest are spread evenly
                    double arc = ringRadius(g, (a0 + a1) / 2) * (a1 - a0);
                    double near = Math.Min(WORN / Math.Max(arc, 1e-6), 0.45 / lines);
                    double t = i == 0 ? 0 : i == 1 ? near : i == cols - 2 ? 1 - near : i == cols - 1 ? 1 : (i - 1.0) / lines;
                    double a = a0 + (a1 - a0) * t;
                    double r = ringRadius(g, a);
                    x = r * Math.Cos(a);
                    z = -r * Math.Sin(a);
                }
                double y = height(p, x, z, out double dark);
                if (rough) y = Math.Max(y, dome(x, z)) + 0.02;
                px[j, i] = x;
                pz[j, i] = z;
                py[j, i] = y;
                double len = Math.Sqrt(x * x + z * z), ux = len > 1e-9 ? x / len : 0, uz = len > 1e-9 ? z / len : 0;
                // at a fold the inner side takes its shading from just inside, the outer side from just outside
                double nudge = g.fold ? -0.003 : 0;
                slope(h, x + ux * nudge, z + uz * nudge, out double nx, out double ny, out double nz);
                at[j, i] = net.point(x, y, z, nx, ny, nz, dark);
                outer[j, i] = at[j, i];
                if (g.fold)
                {
                    slope(h, x + ux * 0.003, z + uz * 0.003, out nx, out ny, out nz);
                    height(p, x + ux * 0.003, z + uz * 0.003, out double beyond);
                    outer[j, i] = net.point(x, y, z, nx, ny, nz, beyond);
                }
            }
        }
        for (int j = 0; j < rows - 1; j++)
        for (int i = 0; i < cols - 1; i++)
        {
            int a = outer[j, i], b = outer[j, i + 1], c = at[j + 1, i + 1], d = at[j + 1, i];
            // split each square along the diagonal that changes height least, so the triangles' edges follow the shapes
            if (Math.Abs(py[j, i] - py[j + 1, i + 1]) <= Math.Abs(py[j, i + 1] - py[j + 1, i])) { net.tri(a, b, c); net.tri(a, c, d); }
            else { net.tri(a, b, d); net.tri(b, c, d); }
        }
        double under(int j, int i) => backAt(Math.Sqrt(sq(px[j, i]) + sq(pz[j, i])), out _);
        // the two broken edges: flat faces down to the back, a duller gold where the metal tore
        foreach (int i in new[] { 0, cols - 1 })
        {
            int inside = i == 0 ? 2 : cols - 3;
            for (int j = 0; j < rows - 1; j++)
            {
                double dx = px[j + 1, i] - px[j, i], dz = pz[j + 1, i] - pz[j, i];
                double l = Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-9) continue;
                double nx = dz / l, nz = -dx / l;
                // facing away from the piece
                if (nx * (px[j + 1, i] - px[j + 1, inside]) + nz * (pz[j + 1, i] - pz[j + 1, inside]) < 0) { nx = -nx; nz = -nz; }
                int a = net.point(px[j, i], py[j, i], pz[j, i], nx, 0, nz, 0.62);
                int b = net.point(px[j + 1, i], py[j + 1, i], pz[j + 1, i], nx, 0, nz, 0.62);
                int c = net.point(px[j + 1, i], under(j + 1, i), pz[j + 1, i], nx, 0, nz, 0.7);
                int d = net.point(px[j, i], under(j, i), pz[j, i], nx, 0, nz, 0.7);
                net.quad(a, b, c, d);
            }
        }
        // the outer edge
        int last = rows - 1;
        var top = new int[cols];
        var foot = new int[cols];
        for (int i = 0; i < cols; i++)
        {
            double nx = px[last, i] / R, nz = pz[last, i] / R;
            top[i] = net.point(px[last, i], py[last, i], pz[last, i], nx, 0, nz, 0.1);
            foot[i] = net.point(px[last, i], -BACK, pz[last, i], nx, 0, nz, 0.3);
        }
        for (int i = 0; i < cols - 1; i++) net.quad(top[i], top[i + 1], foot[i + 1], foot[i]);
        // the back: a flat field cut to the piece's outline, and a low rim round it on the same rings as the face's rim
        int rimFrom = 0;
        while (ringSet[rimFrom].kind != 2 || ringSet[rimFrom].v < 0.4319) rimFrom++;
        var loop = new List<THREE.Vector2>();
        var under2 = new List<int>();
        var below = new int[rows, cols];
        for (int j = rimFrom; j < rows; j++)
        for (int i = 0; i < cols; i++)
        {
            double r = Math.Sqrt(sq(px[j, i]) + sq(pz[j, i]));
            double y = backAt(r, out double grade);
            double l = Math.Sqrt(grade * grade + 1);
            below[j, i] = net.point(px[j, i], y, pz[j, i], grade * px[j, i] / r / l, -1 / l, grade * pz[j, i] / r / l, FIELD * (1 - smooth(0.003, 0.01, -BACK - y)));
        }
        for (int j = rimFrom; j < rows - 1; j++)
        for (int i = 0; i < cols - 1; i++)
            net.quad(below[j, i], below[j, i + 1], below[j + 1, i + 1], below[j + 1, i]);
        void corner(int j, int i)
        {
            var v = new THREE.Vector2(px[j, i], pz[j, i]);
            if (loop.Count > 0 && loop[loop.Count - 1].distanceTo(v) < 1e-7) return;
            loop.Add(v);
            under2.Add(j == rimFrom ? below[j, i] : net.point(v.x, -BACK, v.y, 0, -1, 0, FIELD));
        }
        for (int j = 0; j <= rimFrom; j++) corner(j, 0);
        for (int i = 1; i < cols; i++) corner(rimFrom, i);
        for (int j = rimFrom - 1; j > 0; j--) corner(j, cols - 1);
        foreach (var f in THREE.ShapeUtils.triangulateShape(new List<THREE.Vector2>(loop), new List<List<THREE.Vector2>>()))
            net.tri(under2[f[0]], under2[f[1]], under2[f[2]]);
        return net.geometry();
    }

    /// <summary>True when a direction from the middle lies well inside a piece, at a given radius.</summary>
    private static bool holds(int p, double a, double r)
    {
        double mid = middle(p);
        a += Math.PI * 2 * Math.Round((mid - a) / (Math.PI * 2));
        return a > angleA(p, r) && a < angleB(p, r);
    }

    /// <summary>The piece's share of the beads round the rim: low domes on the field.</summary>
    private static void beads(int p, List<THREE.BufferGeometry> parts)
    {
        for (int k = 0; k < BEADS; k++)
        {
            double a = (k + 0.5) * Math.PI * 2 / BEADS;
            if (!holds(p, a, BEAD_R)) continue;
            var b = new THREE.SphereGeometry(BEAD, 10, 4, 0, Math.PI * 2, 0, Math.PI / 2);
            b.scale(1, 0.03 / BEAD, 1);
            b.translate(BEAD_R * Math.Cos(a), -0.0005, -BEAD_R * Math.Sin(a));
            parts.Add(tint(b, 0));
        }
    }

    /// <summary>The piece's share of the crossed bones: each arm runs out from under the skull and ends in two knuckles.</summary>
    private static void bones(int p, List<THREE.BufferGeometry> parts)
    {
        foreach (double deg in new[] { 45.0, 135, 225, 315 })
        {
            double a = deg * Math.PI / 180;
            if (!holds(p, a, 0.2)) continue;
            double ux = Math.Cos(a), uz = -Math.Sin(a);
            const double from = 0.11, to = 0.2376;
            var rod = new THREE.CylinderGeometry(0.023, 0.023, to - from, 10, 1, true);
            rod.rotateZ(Math.PI / 2);
            rod.rotateY(a);
            rod.translate(ux * (from + to) / 2, 0.007, uz * (from + to) / 2);
            parts.Add(tint(rod, 0));
            foreach (int s in new[] { -1, 1 })
            {
                var knuckle = new THREE.SphereGeometry(0.029, 10, 7);
                knuckle.scale(1, 0.95, 1);
                knuckle.translate(ux * (to + 0.012) + s * -uz * 0.025, 0.006, uz * (to + 0.012) + s * ux * 0.025);
                parts.Add(tint(knuckle, 0));
            }
        }
    }

    /// <summary>
    /// A heavy eyelid, half closed over a socket, which is what makes the skull look pleased with itself. It follows the
    /// skull's dome and ends in a straight edge that drops into the socket.
    /// </summary>
    private static THREE.BufferGeometry lid(int sx)
    {
        const double a = 0.064, b = 0.061;
        double cx = sx * EYE_X;
        // the lid's straight edge: a little lower toward the nose
        double line(double x) => EYE_Z - 0.0085 - 0.05 * (x * sx - EYE_X);
        double over(double x, double z) => Math.Max(ellipse(x, z, cx, EYE_Z, a, b), z - line(x));
        double lidHeight(double x, double z) => dome(x, z) + 0.008 * pillow(over(x, z), 0.03);
        // where the straight edge meets the round one, on each side
        double end(int side)
        {
            double lo = cx, hi = cx + side * a;
            for (int it = 0; it < 30; it++)
            {
                double m = (lo + hi) / 2;
                if (sq((m - cx) / a) + sq((line(m) - EYE_Z) / b) < 1) lo = m;
                else hi = m;
            }
            return lo;
        }
        double x0 = end(-1), x1 = end(1);
        var net = new Net();
        const int nx = 14, nz = 4;
        var at = new int[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++)
        {
            double x = x0 + (x1 - x0) * i / nx;
            double zTop = EYE_Z - b * Math.Sqrt(Math.Max(0, 1 - sq((x - cx) / a)));
            double zEdge = Math.Max(zTop, line(x));
            for (int k = 0; k <= nz; k++)
            {
                double z = zTop + (zEdge - zTop) * k / nz;
                slope(lidHeight, x, z, out double px, out double py, out double pz);
                at[i, k] = net.point(x, lidHeight(x, z), z, px, py, pz, 0);
            }
        }
        for (int i = 0; i < nx; i++)
        for (int k = 0; k < nz; k++)
            net.quad(at[i, k], at[i + 1, k], at[i + 1, k + 1], at[i, k + 1]);
        // the edge's face, looking down the skull's cheek
        double fx = 0.05 * sx, fz = 1, fl = Math.Sqrt(fx * fx + fz * fz);
        var hi2 = new int[nx + 1];
        var lo2 = new int[nx + 1];
        for (int i = 0; i <= nx; i++)
        {
            double x = x0 + (x1 - x0) * i / nx, z = line(x), y = lidHeight(x, z);
            hi2[i] = net.point(x, y, z, fx / fl, 0, fz / fl, 0.25);
            lo2[i] = net.point(x, y - 0.034, z, fx / fl, 0, fz / fl, 0.8);
        }
        for (int i = 0; i < nx; i++) net.quad(hi2[i], hi2[i + 1], lo2[i + 1], lo2[i]);
        return net.geometry();
    }

    /// <summary>Two rows of square teeth along the grin, each set on the skull's dome.</summary>
    private static void teeth(List<THREE.BufferGeometry> parts)
    {
        Func<double, double, double> skull = dome;
        for (int k = -2; k <= 2; k++)
        {
            double x = k * 0.035;
            double turn = -Math.Atan((grin(x + 0.001) - grin(x - 0.001)) / 0.002);
            foreach (int row in new[] { -1, 1 })
            {
                double z = grin(x) + row * 0.0155;
                slope(skull, x, z, out double nx, out double ny, out double nz);
                var tooth = new THREE.BoxGeometry(0.029, 0.018, 0.025);
                tooth.rotateY(turn);
                tooth.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), new THREE.Vector3(nx, ny, nz)));
                double y = dome(x, z) - 0.004 - 0.009;
                tooth.translate(x, y, z);
                parts.Add(tint(tooth, 0.04));
            }
        }
    }

    // ---------------------------------------------------------------- what the game uses

    /// <summary>Polished gold that takes its colour from the model: bright where it stands up, deep in the hollows.</summary>
    public static THREE.MeshStandardMaterial gold() =>
        new THREE.MeshStandardMaterial { vertexColors = true, metalness = 0.85, roughness = 0.3 };

    /// <summary>
    /// A mesh that is drawn as it is, but that rays meet as a far simpler stand-in of the same outline: a Raycaster tries
    /// every triangle of a mesh for each ray, and the fine net has thousands. A piece's sand crust is shaped by rays as
    /// well (LootGenerator.shrinkToItem); those go through a RayTree, which takes the stand-in too, so the sand lies on
    /// the plain slab and not on every bead of the relief.
    /// </summary>
    private class Slabbed : THREE.Mesh, IRayStandIn
    {
        private readonly THREE.BufferGeometry standIn;

        public THREE.BufferGeometry rayGeometry => standIn;

        public Slabbed(THREE.BufferGeometry drawn, THREE.Material m, THREE.BufferGeometry standIn) : base(drawn, m)
        {
            this.standIn = standIn;
        }

        public override void raycast(THREE.Raycaster raycaster, List<THREE.Intersection> intersects)
        {
            var drawn = geometry;
            geometry = standIn;
            try { base.raycast(raycaster, intersects); }
            finally { geometry = drawn; }
        }
    }

    private static THREE.BufferGeometry pieceGeometry(int p)
    {
        var parts = new List<THREE.BufferGeometry> { body(p) };
        beads(p, parts);
        bones(p, parts);
        if (p == 0) parts.Add(lid(-1));
        if (p == 2) parts.Add(lid(1));
        if (p == 1) teeth(parts);
        return THREE.BufferGeometryUtils.mergeGeometries(parts, false);
    }

    /// <summary>One broken piece (0 the left eye, 1 the grin, 2 the right eye), lying where it belongs in the whole medallion.</summary>
    public static THREE.Mesh piece(int p)
    {
        p = ((p % 3) + 3) % 3;
        var m = new Slabbed(pieceGeometry(p), gold(), body(p, true));
        m.castShadow = true;
        return m;
    }

    /// <summary>The whole medallion: the three pieces put together, with the joins showing as fine dark lines.</summary>
    public static THREE.Group whole()
    {
        var g = new THREE.Group();
        var parts = new List<THREE.BufferGeometry>();
        for (int p = 0; p < 3; p++) parts.Add(pieceGeometry(p));
        var slab = new THREE.CylinderGeometry(R, R, BACK + HIGH, 24);
        slab.translate(0, (HIGH - BACK) / 2, 0);
        var m = new Slabbed(THREE.BufferGeometryUtils.mergeGeometries(parts, false), gold(), slab);
        m.castShadow = true;
        g.add(m);
        // what the pieces are glued to: only seen down the joins
        var glue = new THREE.Mesh(new THREE.CylinderGeometry(R - 0.02, R - 0.02, 0.01, 40), new THREE.MeshStandardMaterial { color = 0x2e1f0c, roughness = 0.9 });
        glue.position.y = -BACK + 0.008;
        g.add(glue);
        return g;
    }

    // ---------------------------------------------------------------- the flat picture

    private static double[] polar(double r, double a) => new[] { r * Math.Cos(a), -r * Math.Sin(a) };

    /// <summary>
    /// The outline of one piece seen from the front, as points (x to the right, y down), for drawing it flat: the whole
    /// piece, or only the band of it between two circles. `gap` is half the width left open along each crack.
    /// </summary>
    public static List<double[]> outline(int p, double gap = GAP, double from = 0, double to = R)
    {
        var pts = new List<double[]>();
        double a(double r) => angleA(p, r) + Math.Asin(Math.Min(0.95, gap / r));
        double b(double r) => angleB(p, r) - Math.Asin(Math.Min(0.95, gap / r));
        void arc(double r, double a0, double a1)
        {
            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(a1 - a0) / (Math.PI / 36)));
            for (int i = 0; i <= n; i++) pts.Add(polar(r, a0 + (a1 - a0) * i / n));
        }
        // out along the first crack, round the outside, back in along the second
        if (from <= 0) pts.Add(polar(gap / Math.Sin((angleB(p, 0) - angleA(p, 0)) / 2), middle(p)));
        foreach (double r in NODE_R)
            if (r > from + 1e-6 && r < to - 1e-6) pts.Add(polar(r, a(r)));
        arc(to, a(to), b(to));
        for (int i = NODE_R.Length - 1; i >= 0; i--)
            if (NODE_R[i] > from + 1e-6 && NODE_R[i] < to - 1e-6) pts.Add(polar(NODE_R[i], b(NODE_R[i])));
        if (from > 0) arc(from, b(from), a(from));
        return pts;
    }

    /// <summary>The outline of a piece's share of the skull, drawn the same way: along the cracks and round the skull's edge.</summary>
    private static List<double[]> skullShare(int p, double gap)
    {
        // where each crack leaves the skull
        double leaves(bool end)
        {
            double r = 0.18;
            for (int it = 0; it < 12; it++) r = rho(end ? angleB(p, r) : angleA(p, r));
            return r;
        }
        double ra = leaves(false), rb = leaves(true);
        double a(double r) => angleA(p, r) + Math.Asin(Math.Min(0.95, gap / r));
        double b(double r) => angleB(p, r) - Math.Asin(Math.Min(0.95, gap / r));
        var pts = new List<double[]> { polar(gap / Math.Sin((angleB(p, 0) - angleA(p, 0)) / 2), middle(p)) };
        foreach (double r in NODE_R)
            if (r > 0 && r < ra - 0.004) pts.Add(polar(r, a(r)));
        double a0 = a(ra), a1 = b(rb);
        int n = (int)Math.Ceiling((a1 - a0) / (Math.PI / 45));
        for (int i = 0; i <= n; i++)
        {
            double th = a0 + (a1 - a0) * i / n;
            pts.Add(polar(rho(th), th));
        }
        for (int i = NODE_R.Length - 1; i > 0; i--)
            if (NODE_R[i] < rb - 0.004) pts.Add(polar(NODE_R[i], b(NODE_R[i])));
        return pts;
    }

    private static string num(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The medallion drawn flat, as SVG shapes on a square grid with its middle at (c, c) and its rim `half` from there: the
    /// picture on the workbench page. The pieces in `have` (bit p for piece p) are drawn in gold; the others only as the
    /// outline of the place they belong, so the page shows which are still to be found. It is drawn from the same cracks and
    /// the same face as the model, so a piece in the picture is the piece in the hand.
    /// </summary>
    public static string picture(int have, double c = 32, double half = 28)
    {
        const string bright = "#f6c93f", field = "#cf992a", edge = "#7d590e", deep = "#452a0a", faint = "#b39c72";
        const double gap = 0.006;
        double s = half / R;
        string X(double v) => num(c + v * s);
        string L(double v) => num(v * s);
        string path(List<double[]> pts)
        {
            var d = new System.Text.StringBuilder();
            for (int i = 0; i < pts.Count; i++) d.Append(i == 0 ? "M" : "L").Append(X(pts[i][0])).Append(' ').Append(X(pts[i][1]));
            return d.Append('Z').ToString();
        }
        var sb = new System.Text.StringBuilder();
        for (int p = 0; p < 3; p++)
        {
            string whole = path(outline(p, gap));
            if ((have & (1 << p)) == 0)
            {
                // a place still empty
                sb.Append($"<path d='{whole}' fill='{faint}' opacity='0.2'/>");
                sb.Append($"<path d='{whole}' fill='none' stroke='{faint}' stroke-width='1.1' stroke-linejoin='round'/>");
                continue;
            }
            sb.Append($"<path d='{whole}' fill='{field}'/>");
            // the rim, the ring round the skull and the beads between them
            sb.Append($"<path d='{path(outline(p, gap, 0.44, R))}' fill='{bright}'/>");
            sb.Append($"<path d='{path(outline(p, gap, 0.304, 0.332))}' fill='{bright}'/>");
            for (int k = 0; k < BEADS; k++)
            {
                double a = (k + 0.5) * Math.PI * 2 / BEADS;
                if (holds(p, a, BEAD_R)) sb.Append($"<circle cx='{X(BEAD_R * Math.Cos(a))}' cy='{X(-BEAD_R * Math.Sin(a))}' r='{L(BEAD)}' fill='{bright}'/>");
            }
            // the bones, which the skull lies over
            foreach (double deg in new[] { 45.0, 135, 225, 315 })
            {
                double a = deg * Math.PI / 180;
                if (!holds(p, a, 0.2)) continue;
                double ux = Math.Cos(a), uy = -Math.Sin(a);
                const double from = 0.11, to = 0.2376;
                string rod = $"M{X(ux * from)} {X(uy * from)}L{X(ux * to)} {X(uy * to)}";
                sb.Append($"<path d='{rod}' fill='none' stroke='{edge}' stroke-width='{L(0.046 + 0.02)}'/>");
                foreach (int side in new[] { -1, 1 })
                    sb.Append($"<circle cx='{X(ux * (to + 0.012) - side * uy * 0.025)}' cy='{X(uy * (to + 0.012) + side * ux * 0.025)}' r='{L(0.029)}' fill='{bright}' stroke='{edge}' stroke-width='0.6'/>");
                sb.Append($"<path d='{rod}' fill='none' stroke='{bright}' stroke-width='{L(0.046)}'/>");
            }
            sb.Append($"<path d='{path(skullShare(p, gap))}' fill='{bright}' stroke='{edge}' stroke-width='0.8' stroke-linejoin='round'/>");
            if (p != 1)
            {
                // a socket, half shut by its heavy lid
                int sx = p == 0 ? -1 : 1;
                const double ea = 0.056, eb = 0.053;
                double cx = sx * EYE_X;
                double line(double x) => EYE_Z - 0.0085 - 0.05 * (x * sx - EYE_X);
                double tr = 0, tl = Math.PI;
                for (int it = 0; it < 8; it++)
                {
                    tr = Math.Asin((line(cx + ea * Math.Cos(tr)) - EYE_Z) / eb);
                    tl = Math.PI - Math.Asin((line(cx + ea * Math.Cos(tl)) - EYE_Z) / eb);
                }
                var socket = new List<double[]>();
                for (int i = 0; i <= 16; i++)
                {
                    double t = tr + (tl - tr) * i / 16;
                    socket.Add(new[] { cx + ea * Math.Cos(t), EYE_Z + eb * Math.Sin(t) });
                }
                sb.Append($"<path d='{path(socket)}' fill='{deep}'/>");
                double x0 = cx - 0.066, x1 = cx + 0.066;
                sb.Append($"<path d='M{X(x0)} {X(line(x0))}L{X(x1)} {X(line(x1))}' fill='none' stroke='{edge}' stroke-width='1' stroke-linecap='round'/>");
            }
            else
            {
                // the nose, and the teeth in the dark of the grin
                sb.Append($"<path d='M{X(0)} {X(0.027)}L{X(0.029)} {X(0.089)}L{X(-0.029)} {X(0.089)}Z' fill='{deep}'/>");
                var band = new List<double[]>();
                for (int i = 0; i <= 10; i++) { double x = -0.092 + 0.184 * i / 10; band.Add(new[] { x, grin(x) - 0.031 }); }
                for (int i = 10; i >= 0; i--) { double x = -0.092 + 0.184 * i / 10; band.Add(new[] { x, grin(x) + 0.031 }); }
                sb.Append($"<path d='{path(band)}' fill='{deep}'/>");
                for (int k = -2; k <= 2; k++)
                foreach (int row in new[] { -1, 1 })
                {
                    double x0 = k * 0.035 - 0.0145, x1 = k * 0.035 + 0.0145, off = row * 0.0155;
                    var tooth = new List<double[]>
                    {
                        new[] { x0, grin(x0) + off - 0.0125 }, new[] { x1, grin(x1) + off - 0.0125 },
                        new[] { x1, grin(x1) + off + 0.0125 }, new[] { x0, grin(x0) + off + 0.0125 },
                    };
                    sb.Append($"<path d='{path(tooth)}' fill='{bright}'/>");
                }
            }
            sb.Append($"<path d='{whole}' fill='none' stroke='{edge}' stroke-width='1' stroke-linejoin='round'/>");
        }
        return sb.ToString();
    }
}
