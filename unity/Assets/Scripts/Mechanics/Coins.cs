using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The coins. Each is struck with its own design, the way the medallion is modelled: a face is a height above the flat
/// field, given by a function, with a net of points laid over it (rings round the middle, crossed by lines from the middle
/// to the edge), and the small sharp things (letters, beads, leaves, stars) are shapes of their own, set on top. The metal
/// takes its colour from the model: bright where it stands up and has been rubbed, duller on the field, deep in the hollows
/// and against the sides of the relief, with whatever the years have left there (verdigris on copper, tarnish on silver).
///
/// A coin lies flat, heads up (+y), with the top of both designs toward -z: turned over top to bottom, the tails side reads
/// the right way up, as a coin's does. Angles are counted the way a face is read: 0 at the right, 90 at the top.
/// </summary>
public static class Coins
{
    /// <summary>the lines from the middle to the edge; even, so a milled edge's ridges close up</summary>
    private const int SPOKES = 112;
    private const double TAU = Math.PI * 2;

    // ---------------------------------------------------------------- small helpers

    private static double clamp01(double t) => t < 0 ? 0 : t > 1 ? 1 : t;
    private static double sq(double v) => v * v;

    private static double smooth(double a, double b, double x)
    {
        double t = clamp01((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    /// <summary>0 outside a shape, rising over a rounded shoulder of width w to 1 inside (d is negative inside).</summary>
    private static double pillow(double d, double w)
    {
        double u = clamp01(-d / w);
        return Math.Sqrt(Math.Max(0, 1 - (1 - u) * (1 - u)));
    }

    /// <summary>The same, but leaving the field gently: a shape worn soft, with no crease at its foot.</summary>
    private static double shoulder(double d, double w)
    {
        double u = clamp01(-d / w);
        double v = 1 - u * Math.Sqrt(u);
        return 1 - v * v;
    }

    private static double hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffffff) / (double)0x1000000;
        }
    }

    /// <summary>Soft blotches between 0 and 1, the same at the same place every time.</summary>
    private static double noise(double x, double y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = hash(xi, yi, seed), b = hash(xi + 1, yi, seed), c = hash(xi, yi + 1, seed), d = hash(xi + 1, yi + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>How far a point is from a stretch of line.</summary>
    private static double segDist(double px, double pz, double ax, double az, double bx, double bz)
    {
        double ex = bx - ax, ez = bz - az, wx = px - ax, wz = pz - az;
        double t = clamp01((wx * ex + wz * ez) / Math.Max(1e-12, ex * ex + ez * ez));
        return Math.Sqrt(sq(wx - ex * t) + sq(wz - ez * t));
    }

    /// <summary>A smooth closed line through some points: `n` points for each stretch between two of them.</summary>
    internal static List<double[]> spline(IList<double[]> p, int n = 4)
    {
        var l = new List<double[]>();
        int m = p.Count;
        for (int i = 0; i < m; i++)
        {
            double[] p0 = p[(i + m - 1) % m], p1 = p[i], p2 = p[(i + 1) % m], p3 = p[(i + 2) % m];
            for (int k = 0; k < n; k++)
            {
                double t = (double)k / n, t2 = t * t, t3 = t2 * t;
                var q = new double[2];
                for (int c = 0; c < 2; c++)
                    q[c] = 0.5 * (2 * p1[c] + (p2[c] - p0[c]) * t + (2 * p0[c] - 5 * p1[c] + 4 * p2[c] - p3[c]) * t2 + (3 * p1[c] - p0[c] - 3 * p2[c] + p3[c]) * t3);
                l.Add(q);
            }
        }
        return l;
    }

    internal static double[] P(double x, double y) => new[] { x, y };

    /// <summary>A closed outline on a face, and how far a point is outside it (negative inside).</summary>
    internal sealed class Outline
    {
        private readonly double[] x, z;
        private readonly double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;

        public Outline(IList<double[]> pts)
        {
            x = new double[pts.Count];
            z = new double[pts.Count];
            for (int i = 0; i < pts.Count; i++)
            {
                x[i] = pts[i][0];
                z[i] = pts[i][1];
                x0 = Math.Min(x0, x[i]); x1 = Math.Max(x1, x[i]);
                z0 = Math.Min(z0, z[i]); z1 = Math.Max(z1, z[i]);
            }
        }

        public bool near(double px, double pz, double pad = 0) => px > x0 - pad && px < x1 + pad && pz > z0 - pad && pz < z1 + pad;

        public double dist(double px, double pz)
        {
            int n = x.Length;
            double d = double.MaxValue;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double ex = x[j] - x[i], ez = z[j] - z[i], wx = px - x[i], wz = pz - z[i];
                double t = clamp01((wx * ex + wz * ez) / Math.Max(1e-14, ex * ex + ez * ez));
                double bx = wx - ex * t, bz = wz - ez * t;
                double dd = bx * bx + bz * bz;
                if (dd < d) d = dd;
                if ((z[i] > pz) != (z[j] > pz) && px < ex * (pz - z[i]) / (z[j] - z[i]) + x[i]) inside = !inside;
            }
            return inside ? -Math.Sqrt(d) : Math.Sqrt(d);
        }
    }

    // ---------------------------------------------------------------- the metal

    /// <summary>What a coin's metal looks like: rubbed bright, and deep in its hollows, with a stain where the years sat.</summary>
    internal sealed class Tone
    {
        public readonly THREE.Color bright, deep, stain;
        /// <summary>how dull the flat field is next to what stands up from it (0 bright .. 1 deep)</summary>
        public double field = 0.5;
        /// <summary>how dark the steep sides of the relief are</summary>
        public double edge = 0.78;
        /// <summary>how dark the field is right at the foot of the relief, where the dirt of years sits</summary>
        public double halo = 0.5;
        /// <summary>how much duller the lower parts of the relief are than its tops, which every thumb has rubbed</summary>
        public double rub = 0.24;
        /// <summary>how much of the low ground the stain has taken</summary>
        public double stained;
        /// <summary>the size of the stain's blotches, as so many across one unit</summary>
        public double blotch = 9;

        public Tone(int bright, int deep, int stain = -1)
        {
            this.bright = new THREE.Color(bright);
            this.deep = new THREE.Color(deep);
            this.stain = stain < 0 ? null : new THREE.Color(stain);
        }
    }

    internal struct P3
    {
        public double x, y, z;
        public P3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    }

    /// <summary>Points, normals, colours and triangles, gathered into one geometry.</summary>
    internal sealed class Mesher
    {
        public readonly List<double> pos = new List<double>(), nrm = new List<double>();
        public readonly List<float> col = new List<float>();
        public readonly List<int> idx = new List<int>();
        public int count => pos.Count / 3;

        public int point(double x, double y, double z, double nx, double ny, double nz, double r, double g, double b)
        {
            pos.Add(x); pos.Add(y); pos.Add(z);
            nrm.Add(nx); nrm.Add(ny); nrm.Add(nz);
            col.Add((float)r); col.Add((float)g); col.Add((float)b);
            return pos.Count / 3 - 1;
        }

        /// <summary>A triangle of the net, turned so that it faces up.</summary>
        public void up(int a, int b, int c)
        {
            double ux = pos[b * 3] - pos[a * 3], uz = pos[b * 3 + 2] - pos[a * 3 + 2];
            double vx = pos[c * 3] - pos[a * 3], vz = pos[c * 3 + 2] - pos[a * 3 + 2];
            double gy = uz * vx - ux * vz;
            if (Math.Abs(gy) < 1e-16) return;
            idx.Add(a);
            if (gy > 0) { idx.Add(b); idx.Add(c); }
            else { idx.Add(c); idx.Add(b); }
        }

        /// <summary>Gives the points from `firstPoint` on the normals of the triangles from `firstIndex` on, run together.</summary>
        public void smoothed(int firstPoint, int firstIndex)
        {
            for (int i = firstPoint * 3; i < nrm.Count; i++) nrm[i] = 0;
            for (int t = firstIndex; t + 2 < idx.Count; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                double ux = pos[b * 3] - pos[a * 3], uy = pos[b * 3 + 1] - pos[a * 3 + 1], uz = pos[b * 3 + 2] - pos[a * 3 + 2];
                double vx = pos[c * 3] - pos[a * 3], vy = pos[c * 3 + 1] - pos[a * 3 + 1], vz = pos[c * 3 + 2] - pos[a * 3 + 2];
                double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx;
                foreach (int p in new[] { a, b, c })
                {
                    nrm[p * 3] += gx; nrm[p * 3 + 1] += gy; nrm[p * 3 + 2] += gz;
                }
            }
            for (int p = firstPoint; p < count; p++)
            {
                double l = Math.Sqrt(sq(nrm[p * 3]) + sq(nrm[p * 3 + 1]) + sq(nrm[p * 3 + 2]));
                if (l < 1e-20) { nrm[p * 3 + 1] = 1; continue; }
                nrm[p * 3] /= l; nrm[p * 3 + 1] /= l; nrm[p * 3 + 2] /= l;
            }
        }

        /// <summary>A flat face of three or more corners, shaded as one and facing away from `inside`.</summary>
        public void face(P3 inside, THREE.Color c, double shade, params P3[] p)
        {
            double ux = p[1].x - p[0].x, uy = p[1].y - p[0].y, uz = p[1].z - p[0].z;
            double vx = p[2].x - p[0].x, vy = p[2].y - p[0].y, vz = p[2].z - p[0].z;
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx;
            double l = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (l < 1e-18) return;
            gx /= l; gy /= l; gz /= l;
            double mx = 0, my = 0, mz = 0;
            foreach (var q in p) { mx += q.x; my += q.y; mz += q.z; }
            mx /= p.Length; my /= p.Length; mz /= p.Length;
            bool turn = gx * (mx - inside.x) + gy * (my - inside.y) + gz * (mz - inside.z) < 0;
            if (turn) { gx = -gx; gy = -gy; gz = -gz; }
            int first = count;
            foreach (var q in p) point(q.x, q.y, q.z, gx, gy, gz, c.r * shade, c.g * shade, c.b * shade);
            for (int i = 1; i + 1 < p.Length; i++)
            {
                idx.Add(first);
                if (turn) { idx.Add(first + i + 1); idx.Add(first + i); }
                else { idx.Add(first + i); idx.Add(first + i + 1); }
            }
        }

        /// <summary>Takes in another gathering as it is, or turned over top to bottom and set `drop` lower (a coin's tails side).</summary>
        public void take(Mesher o, bool turned = false, double drop = 0)
        {
            int first = count;
            double s = turned ? -1 : 1;
            for (int i = 0; i < o.pos.Count; i += 3)
            {
                pos.Add(o.pos[i]); pos.Add(s * o.pos[i + 1] - drop); pos.Add(s * o.pos[i + 2]);
                nrm.Add(o.nrm[i]); nrm.Add(s * o.nrm[i + 1]); nrm.Add(s * o.nrm[i + 2]);
            }
            col.AddRange(o.col);
            foreach (int i in o.idx) idx.Add(first + i);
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

    // ---------------------------------------------------------------- a die: one face being designed

    internal sealed class Die
    {
        /// <summary>from the middle to the edge, for a round coin</summary>
        public double R;
        /// <summary>from the middle to the edge in each direction</summary>
        public Func<double, double> flan;
        public Tone tone;
        public int seed;
        /// <summary>the rings of the net, as shares of the way out to the edge</summary>
        public double[] rings;
        public readonly Mesher parts = new Mesher();
        /// <summary>how hard the die came down at each place (1 everywhere unless given): a weak strike leaves the design faint</summary>
        public Func<double, double, double> strength;
        /// <summary>after height(): how far the place is from the nearest raised shape, if it is on the field beside one</summary>
        public double foot;
        /// <summary>after height(): how far inside the edge of the shape that shows there the place is</summary>
        public double inner;
        /// <summary>set by a shape as it is asked for its height: how far inside its own edge the place is</summary>
        public double within;
        /// <summary>set while adding small things that sit on the relief and not on the flat field</summary>
        public bool lifted;
        private readonly List<Func<double, double, double>> raised = new List<Func<double, double, double>>();
        private readonly List<Func<double, double, double>> added = new List<Func<double, double, double>>();

        /// <summary>Something that stands up from the field: where two of them meet, the higher shows.</summary>
        public void raise(Func<double, double, double> f) => raised.Add(f);

        /// <summary>Something added to (or cut from) whatever is there.</summary>
        public void add(Func<double, double, double> f) => added.Add(f);

        public double height(double x, double z)
        {
            double h = 0;
            foot = 1;
            inner = 1;
            for (int i = 0; i < raised.Count; i++)
            {
                within = 1;
                double v = raised[i](x, z);
                if (v > h) { h = v; inner = within; }
            }
            if (strength != null) h *= strength(x, z);
            for (int i = 0; i < added.Count; i++) h += added[i](x, z);
            return h;
        }

        private double power(double x, double z) => strength == null ? 1 : strength(x, z);

        /// <summary>True for a place well inside the coin's edge.</summary>
        public bool onFlan(double x, double z, double margin = 0.014)
        {
            double r = Math.Sqrt(x * x + z * z);
            return r < 1e-9 || r < flan(Math.Atan2(-z, x)) - margin;
        }

        public void colour(double dark, out double r, out double g, out double b)
        {
            dark = clamp01(dark);
            r = tone.bright.r + (tone.deep.r - tone.bright.r) * dark;
            g = tone.bright.g + (tone.deep.g - tone.bright.g) * dark;
            b = tone.bright.b + (tone.deep.b - tone.bright.b) * dark;
        }

        private THREE.Color tint(double dark)
        {
            colour(dark, out double r, out double g, out double b);
            return new THREE.Color(r, g, b);
        }

        /// <summary>The raised rim of a round coin: flat on top, rounded over at the outside, with a fine step inside it.</summary>
        public void rim(double width, double high)
        {
            double R = this.R;
            const double roll = 0.011;
            raise((x, z) =>
            {
                double r = Math.Sqrt(x * x + z * z);
                if (r < R - width - 0.005 && R - width - 0.005 - r < foot) foot = R - width - 0.005 - r;
                if (r < R - width - 0.01) return 0;
                double h = high * smooth(R - width - 0.005, R - width, r);
                if (r > R - roll) h -= high * 0.6 * (1 - Math.Sqrt(Math.Max(0, 1 - sq((r - (R - roll)) / roll))));
                return h;
            });
            var l = new List<double>();
            double inner = R - width - 0.012;
            int n = (int)Math.Round(inner / 0.0098);
            for (int i = 0; i <= n; i++) l.Add(inner * i / n / R);
            foreach (double r in new[] { R - width - 0.0055, R - width - 0.001, R - width + 0.003, R - roll, R - roll * 0.55, R - roll * 0.2, R }) l.Add(r / R);
            rings = l.ToArray();
        }

        /// <summary>A plain face with no rim: `n` rings of the net, evenly spaced.</summary>
        public void plain(int n)
        {
            rings = new double[n + 1];
            for (int i = 0; i <= n; i++) rings[i] = (double)i / n;
        }

        /// <summary>
        /// A hammered coin has no rim: its face rolls away over the last `soft` toward the edge, by `drop`, and is nowhere
        /// quite flat (`uneven`).
        /// </summary>
        public void hammered(double drop, double soft, double uneven)
        {
            add((x, z) =>
            {
                double r = Math.Sqrt(x * x + z * z);
                double e = r < 1e-9 ? 1 : flan(Math.Atan2(-z, x)) - r;
                double u = clamp01(e / soft);
                return -drop * (1 - Math.Sqrt(Math.Max(0, 1 - (1 - u) * (1 - u)))) + uneven * (noise(x * 6 + 3.1, z * 6 + 1.7, seed + 3) - 0.5) * 2;
            });
            var l = new List<double>();
            const int n = 34;
            for (int i = 0; i <= n; i++) l.Add((double)i / n);
            l.Insert(l.Count - 1, 1 - 0.65 / n);
            l.Insert(l.Count - 1, 1 - 0.3 / n);
            l.Insert(l.Count - 1, 1 - 0.1 / n);
            rings = l.ToArray();
        }

        /// <summary>A shape raised from the field with soft shoulders, and fuller toward its middle by `dome` over `reach`.</summary>
        public Outline cameo(IList<double[]> pts, double high, double soft, double dome = 0, double reach = 0.1)
        {
            var o = new Outline(pts);
            raise((x, z) =>
            {
                if (!o.near(x, z, 0.02)) return 0;
                double d = o.dist(x, z);
                if (d >= 0)
                {
                    if (d < foot) foot = d;
                    return 0;
                }
                within = -d;
                return high * shoulder(d, soft) + dome * smooth(soft * 0.5, reach, -d);
            });
            return o;
        }

        // ---- the small sharp things, each set on whatever the face is at that place

        /// <summary>The bare field at a place: flat, but for a hammered coin.</summary>
        private double fieldAt(double x, double z)
        {
            double h = 0;
            for (int i = 0; i < added.Count; i++) h += added[i](x, z);
            return h;
        }

        /// <summary>true where a small thing must be fitted to what it stands on, corner by corner</summary>
        private bool fitted => lifted || added.Count > 0;

        private double ground(double x, double z) => (lifted ? height(x, z) : fieldAt(x, z)) - 0.0012;

        /// <summary>A raised bar from one point to another, narrower on top than at its foot.</summary>
        public void ridge(double x0, double z0, double x1, double z1, double wide, double high, double dark = 0, double reachOver = 0.25)
        {
            double dx = x1 - x0, dz = z1 - z0, len = Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-9 || !onFlan(x0, z0) || !onFlan(x1, z1)) return;
            double k = power((x0 + x1) / 2, (z0 + z1) / 2);
            if (k < 0.5) return;
            high *= k;
            dx /= len; dz /= len;
            // a little longer than asked, so two bars of a letter meet at their corner
            x0 -= dx * wide * reachOver; z0 -= dz * wide * reachOver;
            x1 += dx * wide * reachOver; z1 += dz * wide * reachOver;
            double nx = -dz * wide / 2, nz = dx * wide / 2;
            double y0 = ground(x0, z0), y1 = ground(x1, z1);
            double ya = y0, yb = y0, yc = y1, yd = y1;
            if (fitted)
            {
                // on the relief its foot goes down to the relief on both sides, so it never hangs in the air
                ya = Math.Min(y0, ground(x0 + nx, z0 + nz)); yb = Math.Min(y0, ground(x0 - nx, z0 - nz));
                yc = Math.Min(y1, ground(x1 - nx, z1 - nz)); yd = Math.Min(y1, ground(x1 + nx, z1 + nz));
            }
            const double top = 0.5;
            P3 a = new P3(x0 + nx, ya, z0 + nz), b = new P3(x0 - nx, yb, z0 - nz), c = new P3(x1 - nx, yc, z1 - nz), d = new P3(x1 + nx, yd, z1 + nz);
            double ex = dx * wide * 0.2, ez = dz * wide * 0.2;
            P3 at = new P3(x0 + nx * top + ex, y0 + high, z0 + nz * top + ez), bt = new P3(x0 - nx * top + ex, y0 + high, z0 - nz * top + ez);
            P3 ct = new P3(x1 - nx * top - ex, y1 + high, z1 - nz * top - ez), dt = new P3(x1 + nx * top - ex, y1 + high, z1 + nz * top - ez);
            var inside = new P3((x0 + x1) / 2, Math.Min(y0, y1) - high, (z0 + z1) / 2);
            var c0 = tint(dark);
            var c1 = tint(dark + (1 - dark) * 0.45);
            parts.face(inside, c0, 1, at, bt, ct, dt);
            parts.face(inside, c1, 1, a, at, dt, d);
            parts.face(inside, c1, 1, b, c, ct, bt);
            parts.face(inside, c1, 1, a, b, bt, at);
            parts.face(inside, c1, 1, d, dt, ct, c);
        }

        /// <summary>A line of bars through several points.</summary>
        public void line(IList<double[]> pts, double wide, double high, double dark = 0, bool closed = false)
        {
            for (int i = 0; i + 1 < pts.Count; i++) ridge(pts[i][0], pts[i][1], pts[i + 1][0], pts[i + 1][1], wide, high, dark);
            if (closed && pts.Count > 2) ridge(pts[pts.Count - 1][0], pts[pts.Count - 1][1], pts[0][0], pts[0][1], wide, high, dark);
        }

        /// <summary>A low round bead.</summary>
        public void bead(double x, double z, double r, double high, double dark = 0)
        {
            if (!onFlan(x, z)) return;
            double k = power(x, z);
            if (k < 0.5) return;
            high *= k;
            double y = ground(x, z);
            const int n = 7;
            colour(dark, out double cr, out double cg, out double cb);
            colour(dark + (1 - dark) * 0.45, out double er, out double eg, out double eb);
            int top = parts.point(x, y + high, z, 0, 1, 0, cr, cg, cb);
            var mid = new int[n];
            var low = new int[n];
            double slope = high / r;
            for (int i = 0; i < n; i++)
            {
                double a = i * TAU / n, ux = Math.Cos(a), uz = Math.Sin(a);
                double l1 = Math.Sqrt(sq(0.7 * slope) + 1), l2 = Math.Sqrt(sq(2.2 * slope) + 1);
                mid[i] = parts.point(x + ux * r * 0.62, y + high * 0.78, z + uz * r * 0.62, ux * 0.7 * slope / l1, 1 / l1, uz * 0.7 * slope / l1, cr, cg, cb);
                low[i] = parts.point(x + ux * r, y, z + uz * r, ux * 2.2 * slope / l2, 1 / l2, uz * 2.2 * slope / l2, er, eg, eb);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                parts.idx.Add(top); parts.idx.Add(mid[j]); parts.idx.Add(mid[i]);
                parts.idx.Add(mid[i]); parts.idx.Add(mid[j]); parts.idx.Add(low[j]);
                parts.idx.Add(mid[i]); parts.idx.Add(low[j]); parts.idx.Add(low[i]);
            }
        }

        /// <summary>A leaf (or a grain, or a feather) from its stalk end to its tip, with a ridge down its middle.</summary>
        public void leaf(double x0, double z0, double x1, double z1, double wide, double high, double dark = 0, double shade = 0.32, double other = -1)
        {
            double dx = x1 - x0, dz = z1 - z0, len = Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-9 || !onFlan(x0, z0) || !onFlan(x1, z1)) return;
            double k = power((x0 + x1) / 2, (z0 + z1) / 2);
            if (k < 0.5) return;
            high *= k;
            dx /= len; dz /= len;
            double nx = -dz, nz = dx;
            double flat = ground((x0 + x1) / 2, (z0 + z1) / 2);
            // along the leaf: where, how wide there and how high its middle stands
            var along = new[] { 0.0, 0.22, 0.5, 0.78, 1.0 };
            var wideAt = new[] { 0.0, 0.8, 1.0, 0.7, 0.0 };
            var highAt = new[] { 0.2, 0.85, 1.0, 0.8, 0.15 };
            var spine = new P3[5];
            var left = new P3[5];
            var right = new P3[5];
            for (int i = 0; i < 5; i++)
            {
                double px = x0 + dx * len * along[i], pz = z0 + dz * len * along[i], w = wide / 2 * wideAt[i];
                double y = fitted ? ground(px, pz) : flat;
                spine[i] = new P3(px, y + high * highAt[i], pz);
                left[i] = new P3(px + nx * w, fitted ? Math.Min(y, ground(px + nx * w, pz + nz * w)) : flat, pz + nz * w);
                right[i] = new P3(px - nx * w, fitted ? Math.Min(y, ground(px - nx * w, pz - nz * w)) : flat, pz - nz * w);
            }
            var inside = new P3((x0 + x1) / 2, flat - high * 3 - 0.01, (z0 + z1) / 2);
            var c0 = tint(dark);
            var c1 = tint(other >= 0 ? other : dark + (1 - dark) * shade);
            for (int i = 0; i < 4; i++)
            {
                if (i == 0)
                {
                    parts.face(inside, c0, 1, spine[0], spine[1], left[1]);
                    parts.face(inside, c1, 1, spine[0], right[1], spine[1]);
                }
                else if (i == 3)
                {
                    parts.face(inside, c0, 1, spine[3], spine[4], left[3]);
                    parts.face(inside, c1, 1, spine[3], right[3], spine[4]);
                }
                else
                {
                    parts.face(inside, c0, 1, spine[i], spine[i + 1], left[i + 1], left[i]);
                    parts.face(inside, c1, 1, spine[i], right[i], right[i + 1], spine[i + 1]);
                }
            }
        }

        /// <summary>A five-pointed star, raised to a point in its middle.</summary>
        public void star(double x, double z, double r, double high, double dark = 0, double turn = 0)
        {
            if (!onFlan(x, z)) return;
            double y = ground(x, z);
            var tip = new P3(x, y + high, z);
            var inside = new P3(x, y - high, z);
            var ring = new P3[10];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI / 2 + turn + i * TAU / 10, q = i % 2 == 0 ? r : r * 0.42;
                ring[i] = new P3(x + Math.Cos(a) * q, y, z - Math.Sin(a) * q);
            }
            var c0 = tint(dark);
            var c1 = tint(dark + (1 - dark) * 0.4);
            for (int i = 0; i < 10; i++) parts.face(inside, i % 2 == 0 ? c0 : c1, 1, tip, ring[i], ring[(i + 1) % 10]);
        }

        /// <summary>A flat-topped raised shape with sloping sides: a crown, a castle, a step.</summary>
        public void block(IList<double[]> pts, double high, double dark = 0, double inset = 0.004)
        {
            int n = pts.Count;
            double mx = 0, mz = 0;
            foreach (var p in pts) { mx += p[0]; mz += p[1]; }
            mx /= n; mz /= n;
            if (!onFlan(mx, mz)) return;
            double k = power(mx, mz);
            if (k < 0.5) return;
            high *= k;
            double y = ground(mx, mz);
            var low = new P3[n];
            var top = new P3[n];
            for (int i = 0; i < n; i++)
            {
                double vx = pts[i][0] - mx, vz = pts[i][1] - mz, l = Math.Sqrt(vx * vx + vz * vz);
                double q = l > 1e-9 ? Math.Max(0.3, (l - inset) / l) : 1;
                low[i] = new P3(pts[i][0], fitted ? Math.Min(y, ground(pts[i][0], pts[i][1])) : y, pts[i][1]);
                top[i] = new P3(mx + vx * q, y + high, mz + vz * q);
            }
            var inside = new P3(mx, y, mz);
            var c0 = tint(dark);
            var c1 = tint(dark + (1 - dark) * 0.45);
            var flat = THREE.ShapeUtils.triangulateShape(pts.Select(p => new THREE.Vector2(p[0], p[1])).ToList(), new List<List<THREE.Vector2>>());
            var below = new P3(mx, y - 1, mz);
            foreach (var f in flat) parts.face(below, c0, 1, top[f[0]], top[f[1]], top[f[2]]);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                parts.face(inside, c1, 1, low[i], low[j], top[j], top[i]);
            }
        }

        // ---- lettering

        /// <summary>One letter, its middle at (cx, cz), with `ux, uz` the way the writing runs and `vx, vz` the way its tops point.</summary>
        private void glyph(char ch, double cx, double cz, double ux, double uz, double vx, double vz, double tall, double high, double dark)
        {
            if (!GLYPHS.TryGetValue(ch, out var strokes)) return;
            double unit = tall / 6, wide = tall * 0.17;
            foreach (var s in strokes)
            {
                for (int i = 0; i + 3 < s.Length; i += 2)
                {
                    double ax = (s[i] - 2) * unit, ay = (s[i + 1] - 3) * unit, bx = (s[i + 2] - 2) * unit, by = (s[i + 3] - 3) * unit;
                    ridge(cx + ux * ax + vx * ay, cz + uz * ax + vz * ay, cx + ux * bx + vx * by, cz + uz * bx + vz * by, wide, high, dark, 0.3);
                }
            }
        }

        /// <summary>How much room a letter takes along the line, in letter heights.</summary>
        private static double advance(char ch) => ch == ' ' ? 0.42 : ch == 'I' || ch == '1' ? 0.42 : ch == 'M' || ch == 'W' ? 0.9 : 0.82;

        /// <summary>Words in a straight line, their middle at (cx, cz).</summary>
        public void text(string s, double cx, double cz, double tall, double high = 0.011, double dark = 0, double spread = 1)
        {
            double total = s.Sum(ch => advance(ch)) * tall * spread, at = -total / 2;
            foreach (char ch in s)
            {
                double w = advance(ch) * tall * spread;
                if (ch != ' ') glyph(ch, cx + at + w / 2, cz, 1, 0, 0, -1, tall, high, dark);
                at += w;
            }
        }

        /// <summary>
        /// Words set round the coin at `radius`, their middle at `midDeg`. Along the top they read clockwise with their tops
        /// outward; along the bottom (`below`) they read the other way round with their tops toward the middle.
        /// </summary>
        public void legend(string s, double radius, double midDeg, double tall, bool below = false, double high = 0.011, double dark = 0, double spread = 1)
        {
            double total = s.Sum(ch => advance(ch)) * tall * spread / radius;
            double a = midDeg * Math.PI / 180 + (below ? -total / 2 : total / 2);
            foreach (char ch in s)
            {
                double w = advance(ch) * tall * spread / radius;
                double m = below ? a + w / 2 : a - w / 2;
                if (ch != ' ')
                {
                    double ox = Math.Cos(m), oz = -Math.Sin(m);
                    if (below) glyph(ch, ox * radius, oz * radius, -Math.Sin(m), -Math.Cos(m), -ox, -oz, tall, high, dark);
                    else glyph(ch, ox * radius, oz * radius, Math.Sin(m), Math.Cos(m), ox, oz, tall, high, dark);
                }
                a += below ? w : -w;
            }
        }

        /// <summary>A ring of beads inside the rim.</summary>
        public void beads(int n, double radius, double r, double high)
        {
            for (int i = 0; i < n; i++)
            {
                double a = (i + 0.5) * TAU / n;
                bead(Math.Cos(a) * radius, -Math.Sin(a) * radius, r, high);
            }
        }

        /// <summary>Stars round the coin at `radius`, spread evenly from one angle to another.</summary>
        public void stars(int n, double radius, double fromDeg, double toDeg, double r, double high = 0.012)
        {
            for (int i = 0; i < n; i++)
            {
                double a = (fromDeg + (toDeg - fromDeg) * (n == 1 ? 0.5 : (double)i / (n - 1))) * Math.PI / 180;
                star(Math.Cos(a) * radius, -Math.Sin(a) * radius, r, high, 0, a - Math.PI / 2);
            }
        }
    }

    /// <summary>
    /// The letters, each as strokes on a grid four wide and six tall (x to the right, y up): every stroke is a run of
    /// points, x then y.
    /// </summary>
    private static readonly Dictionary<char, double[][]> GLYPHS = new Dictionary<char, double[][]>
    {
        { 'A', new[] { new double[] { 0, 0, 2, 6, 4, 0 }, new double[] { 0.9, 2.2, 3.1, 2.2 } } },
        { 'B', new[] { new double[] { 0, 0, 0, 6, 3, 6, 4, 5, 4, 4, 3, 3, 0, 3 }, new double[] { 3, 3, 4, 2, 4, 1, 3, 0, 0, 0 } } },
        { 'C', new[] { new double[] { 4, 5, 3, 6, 1, 6, 0, 5, 0, 1, 1, 0, 3, 0, 4, 1 } } },
        { 'D', new[] { new double[] { 0, 0, 0, 6, 2.5, 6, 4, 4.5, 4, 1.5, 2.5, 0, 0, 0 } } },
        { 'E', new[] { new double[] { 4, 6, 0, 6, 0, 0, 4, 0 }, new double[] { 0, 3, 3, 3 } } },
        { 'F', new[] { new double[] { 4, 6, 0, 6, 0, 0 }, new double[] { 0, 3, 3, 3 } } },
        { 'G', new[] { new double[] { 4, 5, 3, 6, 1, 6, 0, 5, 0, 1, 1, 0, 3, 0, 4, 1, 4, 3, 2.2, 3 } } },
        { 'H', new[] { new double[] { 0, 0, 0, 6 }, new double[] { 4, 0, 4, 6 }, new double[] { 0, 3, 4, 3 } } },
        { 'I', new[] { new double[] { 2, 0, 2, 6 } } },
        { 'J', new[] { new double[] { 4, 6, 4, 1, 3, 0, 1, 0, 0, 1 } } },
        { 'K', new[] { new double[] { 0, 0, 0, 6 }, new double[] { 4, 6, 0, 2.5 }, new double[] { 1.4, 3.6, 4, 0 } } },
        { 'L', new[] { new double[] { 0, 6, 0, 0, 4, 0 } } },
        { 'M', new[] { new double[] { 0, 0, 0, 6, 2, 2.6, 4, 6, 4, 0 } } },
        { 'N', new[] { new double[] { 0, 0, 0, 6, 4, 0, 4, 6 } } },
        { 'O', new[] { new double[] { 1, 0, 0, 1, 0, 5, 1, 6, 3, 6, 4, 5, 4, 1, 3, 0, 1, 0 } } },
        { 'P', new[] { new double[] { 0, 0, 0, 6, 3, 6, 4, 5, 4, 4, 3, 3, 0, 3 } } },
        { 'Q', new[] { new double[] { 1, 0, 0, 1, 0, 5, 1, 6, 3, 6, 4, 5, 4, 1, 3, 0, 1, 0 }, new double[] { 2.4, 1.6, 4.2, -0.3 } } },
        { 'R', new[] { new double[] { 0, 0, 0, 6, 3, 6, 4, 5, 4, 4, 3, 3, 0, 3 }, new double[] { 2, 3, 4, 0 } } },
        { 'S', new[] { new double[] { 4, 5, 3, 6, 1, 6, 0, 5, 0, 4, 1, 3, 3, 3, 4, 2, 4, 1, 3, 0, 1, 0, 0, 1 } } },
        { 'T', new[] { new double[] { 0, 6, 4, 6 }, new double[] { 2, 6, 2, 0 } } },
        { 'U', new[] { new double[] { 0, 6, 0, 1, 1, 0, 3, 0, 4, 1, 4, 6 } } },
        { 'V', new[] { new double[] { 0, 6, 2, 0, 4, 6 } } },
        { 'W', new[] { new double[] { 0, 6, 1, 0, 2, 3.6, 3, 0, 4, 6 } } },
        { 'X', new[] { new double[] { 0, 0, 4, 6 }, new double[] { 0, 6, 4, 0 } } },
        { 'Y', new[] { new double[] { 0, 6, 2, 3, 4, 6 }, new double[] { 2, 3, 2, 0 } } },
        { 'Z', new[] { new double[] { 0, 6, 4, 6, 0, 0, 4, 0 } } },
        { '0', new[] { new double[] { 1, 0, 0, 1, 0, 5, 1, 6, 3, 6, 4, 5, 4, 1, 3, 0, 1, 0 } } },
        { '1', new[] { new double[] { 0.9, 4.6, 2, 6, 2, 0 } } },
        { '2', new[] { new double[] { 0, 5, 1, 6, 3, 6, 4, 5, 4, 3.8, 0, 0, 4, 0 } } },
        { '3', new[] { new double[] { 0, 5, 1, 6, 3, 6, 4, 5, 4, 4, 3, 3, 1.6, 3 }, new double[] { 3, 3, 4, 2, 4, 1, 3, 0, 1, 0, 0, 1 } } },
        { '4', new[] { new double[] { 3, 0, 3, 6, 0, 2, 4, 2 } } },
        { '5', new[] { new double[] { 4, 6, 0, 6, 0, 3.5, 3, 3.5, 4, 2.5, 4, 1, 3, 0, 1, 0, 0, 1 } } },
        { '6', new[] { new double[] { 4, 5, 3, 6, 1, 6, 0, 5, 0, 1, 1, 0, 3, 0, 4, 1, 4, 2.5, 3, 3.5, 0, 3.5 } } },
        { '7', new[] { new double[] { 0, 6, 4, 6, 1.5, 0 } } },
        { '8', new[] { new double[] { 1, 3, 0, 4, 0, 5, 1, 6, 3, 6, 4, 5, 4, 4, 3, 3, 1, 3, 0, 2, 0, 1, 1, 0, 3, 0, 4, 1, 4, 2, 3, 3 } } },
        { '9', new[] { new double[] { 0, 1, 1, 0, 3, 0, 4, 1, 4, 5, 3, 6, 1, 6, 0, 5, 0, 3.5, 1, 2.5, 4, 2.5 } } },
    };

    // ---------------------------------------------------------------- striking: the net over a face

    /// <summary>
    /// Lays the net over a die's face and gathers it. Returns the height of the face at the edge, along every spoke.
    /// </summary>
    private static double[] strike(Die d, Mesher m, int spokes = SPOKES)
    {
        var rings = d.rings;
        int rows = rings.Length, n = spokes;
        var px = new double[rows, n];
        var pz = new double[rows, n];
        var py = new double[rows, n];
        var pr = new double[rows, n];
        var pf = new double[rows, n];
        var pin = new double[rows, n];
        for (int j = 0; j < rows; j++)
        for (int i = 0; i < n; i++)
        {
            double a = i * TAU / n, r = rings[j] * d.flan(a);
            pr[j, i] = r;
            px[j, i] = r * Math.Cos(a);
            pz[j, i] = -r * Math.Sin(a);
            if (j == 0 && i > 0)
            {
                py[0, i] = py[0, 0];
                pf[0, i] = pf[0, 0];
                pin[0, i] = pin[0, 0];
                continue;
            }
            py[j, i] = d.height(px[j, i], pz[j, i]);
            pf[j, i] = d.foot;
            pin[j, i] = d.inner;
        }
        int firstPoint = m.count, firstIndex = m.idx.Count;
        var at = new int[rows, n];
        var tone = d.tone;
        double highest = 0.012;
        for (int j = 0; j < rows; j++)
        for (int i = 0; i < n; i++)
            if (py[j, i] > highest && pin[j, i] < 1) highest = py[j, i];
        for (int j = 0; j < rows; j++)
        for (int i = 0; i < n; i++)
        {
            if (j == 0 && i > 0) { at[0, i] = at[0, 0]; continue; }
            double h = py[j, i], x = px[j, i], z = pz[j, i];
            // how steep the face is here, along the spoke and round the ring
            int j0 = Math.Max(0, j - 1), j1 = Math.Min(rows - 1, j + 1);
            double along = (py[j1, i] - py[j0, i]) / Math.Max(1e-6, pr[j1, i] - pr[j0, i]);
            double round = j == 0 ? 0 : (py[j, (i + 1) % n] - py[j, (i + n - 1) % n]) / Math.Max(1e-6, 2 * pr[j, i] * TAU / n);
            double steep = Math.Sqrt(along * along + round * round);
            // what stands up is bright, the field is duller, the sides of the relief and the hollows are deep
            double lift = smooth(0.0015, 0.011, h);
            double dark = tone.field * (1 - lift);
            // the tops of the relief are rubbed brightest, its lower parts a little less
            if (pin[j, i] < 1) dark = Math.Max(dark, tone.rub * (1 - smooth(0.5, 0.95, h / highest)));
            // its sides are deep: by how near the edge of the shape a place is, and by how steep the face is there
            if (pin[j, i] < 0.014) dark = Math.Max(dark, tone.edge * (1 - smooth(0.001, 0.014, pin[j, i])));
            dark = Math.Max(dark, tone.edge * smooth(0.5, 1.8, steep));
            if (h < 0) dark = Math.Max(dark, tone.field + (1 - tone.field) * smooth(0, -0.012, h));
            // and the field is darkest right at the foot of whatever stands on it
            double near = 1 - smooth(0.001, 0.024, pf[j, i]);
            if (near > 0) dark = Math.Max(dark, tone.field + (1 - tone.field) * tone.halo * near);
            d.colour(dark, out double r, out double g, out double b);
            if (tone.stain != null && tone.stained > 0)
            {
                // the stain gathers against the foot of the relief and thins out over the open field, in blotches
                double low = (1 - lift) * (0.35 + 0.65 * (1 - smooth(0.0, 0.05, pf[j, i]))) + (pin[j, i] < 0.01 ? 0.35 : 0);
                double s = tone.stained * clamp01(low) * smooth(0.42, 0.72, noise(x * tone.blotch + 7.3, z * tone.blotch - 2.1, d.seed));
                r += (tone.stain.r - r) * s; g += (tone.stain.g - g) * s; b += (tone.stain.b - b) * s;
            }
            // no two coins wore quite alike
            double life = 0.92 + 0.16 * noise(x * 23 + 1.7, z * 23 + 9.2, d.seed + 5);
            at[j, i] = m.point(x, h, z, 0, 1, 0, r * life, g * life, b * life);
        }
        for (int i = 0; i < n; i++) m.up(at[0, 0], at[1, i], at[1, (i + 1) % n]);
        for (int j = 1; j < rows - 1; j++)
        for (int i = 0; i < n; i++)
        {
            int k = (i + 1) % n;
            int a = at[j, i], b = at[j, k], c = at[j + 1, k], e = at[j + 1, i];
            // split each square along the diagonal that changes height least, so the triangles' edges follow the shapes
            if (Math.Abs(py[j, i] - py[j + 1, k]) <= Math.Abs(py[j, k] - py[j + 1, i])) { m.up(a, b, c); m.up(a, c, e); }
            else { m.up(a, b, e); m.up(b, c, e); }
        }
        m.smoothed(firstPoint, firstIndex);
        var edge = new double[n];
        for (int i = 0; i < n; i++) edge[i] = py[rows - 1, i];
        return edge;
    }

    // ---------------------------------------------------------------- a coin

    private sealed class Spec
    {
        /// <summary>every coin is designed at one size (R from the middle to the edge) and made this much larger or smaller</summary>
        public double size = 1;
        /// <summary>from one field to the other</summary>
        public double T = 0.05;
        public Tone tone;
        public double rough = 0.3, metal = 0.9;
        public int seed = 1;
        /// <summary>a milled edge: fine ridges all round</summary>
        public bool reeded;
        /// <summary>how far the edge swells out between the two faces (a hammered coin)</summary>
        public double bulge;
        /// <summary>from the middle to the edge in each direction, for a coin that is not round</summary>
        public Func<double, double> shape;
        public Action<Die> heads, tails;
    }

    /// <summary>the size every coin is designed at, from the middle to the edge</summary>
    internal const double R = 0.35;
    private const double REED = 0.003;

    /// <summary>A coin as numbers, kept so that the next one of its kind need not be struck again.</summary>
    private sealed class Minted
    {
        public float[] pos, nrm, col, slabPos, slabNrm;
        public int[] idx, slabIdx;
        public double rough, metal;
    }

    private static float[] floats(List<double> l, double k = 1)
    {
        var a = new float[l.Count];
        for (int i = 0; i < a.Length; i++) a[i] = (float)(l[i] * k);
        return a;
    }

    private static Minted mint(Spec s)
    {
        double step = TAU / SPOKES;
        Func<double, double> flan = s.shape ?? (a =>
        {
            if (!s.reeded) return R;
            int i = (int)Math.Round(a / step);
            return (i & 1) == 1 ? R - REED : R;
        });
        var m = new Mesher();
        var heads = new Die { R = R, flan = flan, tone = s.tone, seed = s.seed };
        s.heads(heads);
        var top = strike(heads, m);
        m.take(heads.parts);
        // the tails side is designed face up like the other, then turned over top to bottom
        var tails = new Die { R = R, flan = a => flan(-a), tone = s.tone, seed = s.seed + 77 };
        s.tails(tails);
        var under = new Mesher();
        var foot = strike(tails, under);
        under.take(tails.parts);
        m.take(under, true, s.T);
        // the edge, between the two
        int n = SPOKES;
        var ring = new int[3, n];
        var edge = new Mesher();
        for (int i = 0; i < n; i++)
        {
            double a = i * step, r = flan(a), ux = Math.Cos(a), uz = -Math.Sin(a);
            double y0 = top[i], y1 = -s.T - foot[(n - i) % n];
            double dark = (s.shape != null ? 0.5 : 0.3) + 0.25 * noise(i * 0.37, 3.3, s.seed + 31);
            heads.colour(dark, out double cr, out double cg, out double cb);
            heads.colour(dark + 0.18, out double mr, out double mg, out double mb);
            ring[0, i] = edge.point(ux * r, y0, uz * r, ux, 0, uz, cr, cg, cb);
            ring[1, i] = edge.point(ux * (r + s.bulge), (y0 + y1) / 2, uz * (r + s.bulge), ux, 0, uz, mr, mg, mb);
            ring[2, i] = edge.point(ux * r, y1, uz * r, ux, 0, uz, cr, cg, cb);
        }
        for (int i = 0; i < n; i++)
        {
            int k = (i + 1) % n;
            for (int row = 0; row < 2; row++)
            {
                edge.idx.Add(ring[row, i]); edge.idx.Add(ring[row + 1, k]); edge.idx.Add(ring[row, k]);
                edge.idx.Add(ring[row, i]); edge.idx.Add(ring[row + 1, i]); edge.idx.Add(ring[row + 1, k]);
            }
        }
        edge.smoothed(0, 0);
        m.take(edge);

        // rays meet a plain slab of the same outline (see Slabbed): the sand lies on that, not on every letter
        var slab = new Mesher();
        const int sn = 28;
        const double high = 0.016;
        int ct = slab.point(0, high, 0, 0, 1, 0, 1, 1, 1), cb2 = slab.point(0, -s.T - high, 0, 0, -1, 0, 1, 1, 1);
        var st = new int[sn];
        var sb = new int[sn];
        for (int i = 0; i < sn; i++)
        {
            double a = i * TAU / sn, r = (s.shape != null ? s.shape(a) : R) + s.bulge, ux = Math.Cos(a), uz = -Math.Sin(a);
            st[i] = slab.point(ux * r, high, uz * r, ux, 0, uz, 1, 1, 1);
            sb[i] = slab.point(ux * r, -s.T - high, uz * r, ux, 0, uz, 1, 1, 1);
        }
        for (int i = 0; i < sn; i++)
        {
            int k = (i + 1) % sn;
            slab.idx.AddRange(new[] { ct, st[i], st[k], cb2, sb[k], sb[i], st[i], sb[i], sb[k], st[i], sb[k], st[k] });
        }
        return new Minted
        {
            pos = floats(m.pos, s.size), nrm = floats(m.nrm), col = m.col.ToArray(), idx = m.idx.ToArray(),
            slabPos = floats(slab.pos, s.size), slabNrm = floats(slab.nrm), slabIdx = slab.idx.ToArray(),
            rough = s.rough, metal = s.metal,
        };
    }

    // ---------------------------------------------------------------- a head in profile

    /// <summary>
    /// The outline of a head and shoulders facing left, x to the right and y up: the chin at 0, the crown at 1. It runs down
    /// the face, under the chin, down the throat, along the cut-off of the shoulders and back up over the head.
    /// </summary>
    private static readonly double[][] PROFILE =
    {
        P(0.02, 1.0), P(-0.2, 0.975), P(-0.35, 0.89), P(-0.43, 0.77), P(-0.455, 0.66), P(-0.438, 0.59), P(-0.5, 0.49), P(-0.548, 0.41),
        P(-0.5, 0.375), P(-0.445, 0.365), P(-0.462, 0.315), P(-0.432, 0.285), P(-0.452, 0.245), P(-0.42, 0.2), P(-0.428, 0.12),
        P(-0.375, 0.045), P(-0.27, 0.015), P(-0.15, 0.05), P(-0.105, -0.06), P(-0.115, -0.22), P(-0.2, -0.36), P(-0.31, -0.45),
        P(-0.06, -0.53), P(0.24, -0.525), P(0.5, -0.45), P(0.45, -0.31), P(0.345, -0.13), P(0.31, 0.05), P(0.4, 0.19), P(0.5, 0.37),
        P(0.53, 0.58), P(0.46, 0.78), P(0.3, 0.93),
    };

    /// <summary>The hairline of that head, from the brow back over the ear and down to the nape.</summary>
    private static readonly double[][] HAIRLINE =
    {
        P(-0.4, 0.9), P(-0.3, 0.8), P(-0.18, 0.7), P(-0.04, 0.6), P(0.08, 0.54), P(0.17, 0.42), P(0.22, 0.26), P(0.27, 0.1), P(0.3, 0.0),
    };

    /// <summary>The part of that head the hair covers: along the hairline, then round outside the skull.</summary>
    private static readonly double[][] HAIR = HAIRLINE.Concat(new[]
    {
        P(0.45, 0.05), P(0.6, 0.35), P(0.63, 0.62), P(0.54, 0.86), P(0.33, 1.04), P(0.02, 1.1), P(-0.25, 1.06), P(-0.44, 0.98),
    }).ToArray();

    private sealed class Head
    {
        public double cx, cz, s, side, high;
        /// <summary>A place on the head, given the way the outline is drawn.</summary>
        public double[] at(double hx, double hy) => new[] { cx + side * s * hx, cz - s * (hy - 0.25) };
        public List<double[]> all(IEnumerable<double[]> pts) => pts.Select(p => at(p[0], p[1])).ToList();
    }

    /// <summary>
    /// A head and shoulders in profile, `s` from chin to crown, facing left or right. `extra` are more outlines that belong
    /// to the same mass (a knot of hair, a queue), drawn like the head; the hair's waves run over them too.
    /// </summary>
    private static Head head(Die d, double cx, double cz, double s, bool right, double high, IList<double[][]> extra = null, bool hair = true)
    {
        var hd = new Head { cx = cx, cz = cz, s = s, side = right ? -1 : 1, high = high };
        var outline = new Outline(hd.all(spline(PROFILE)));
        var hairEdge = new Outline(hd.all(spline(HAIR)));
        var more = (extra ?? new List<double[][]>()).Select(e => new Outline(hd.all(spline(e)))).ToList();
        var temple = hd.at(-0.04, 0.5);
        var skull = hd.at(0.06, 0.56);
        double[] jawA = hd.at(-0.3, 0.06), jawB = hd.at(0.02, 0.27);
        // the hair lies in waves swept back from the brow
        double waves(double x, double z)
        {
            double rho = Math.Sqrt(sq(x - temple[0]) + sq(z - temple[1])) / s;
            double bend = 0.25 * noise(x / s * 3.1 + 4, z / s * 3.1 + 9, d.seed + 13);
            return 0.2 + 0.08 * Math.Sin((rho + bend * 0.2) / 0.14 * TAU);
        }
        d.raise((x, z) =>
        {
            double h = 0;
            if (outline.near(x, z, 0.02))
            {
                double dd = outline.dist(x, z);
                if (dd >= 0)
                {
                    if (dd < d.foot) d.foot = dd;
                }
                else
                {
                    double hy = 0.25 - (z - cz) / s;
                    d.within = -dd;
                    h = high * shoulder(dd, 0.12 * s);
                    // the neck and shoulders lie lower than the head
                    h *= 0.68 + 0.32 * smooth(-0.1, 0.14, hy);
                    // the skull is fullest behind the cheek
                    double q = Math.Sqrt(sq(x - skull[0]) + sq(z - skull[1])) / (0.5 * s);
                    h += high * 0.2 * (1 - smooth(0, 1, q)) * shoulder(dd, 0.06 * s);
                    // the line of the jaw
                    double j = segDist(x, z, jawA[0], jawA[1], jawB[0], jawB[1]) / (0.045 * s);
                    if (j < 1) h -= high * 0.06 * sq(1 - j * j);
                    if (hair)
                    {
                        double dh = hairEdge.dist(x, z);
                        if (dh < 0) h += high * waves(x, z) * shoulder(dh, 0.04 * s) * shoulder(dd, 0.05 * s);
                    }
                }
            }
            foreach (var o in more)
            {
                if (!o.near(x, z, 0.02)) continue;
                double dd = o.dist(x, z);
                if (dd >= 0)
                {
                    if (h <= 0 && dd < d.foot) d.foot = dd;
                }
                else
                {
                    double v = high * (0.9 + waves(x, z)) * shoulder(dd, 0.07 * s);
                    if (v > h) { h = v; d.within = Math.Min(d.within, -dd); }
                }
            }
            return h;
        });
        // the eye under its brow, the ear and the corner of the mouth
        d.lifted = true;
        double[] e0 = hd.at(-0.355, 0.612), e1 = hd.at(-0.25, 0.624);
        d.leaf(e0[0], e0[1], e1[0], e1[1], 0.05 * s, high * 0.05, 0.95);
        double[] b0 = hd.at(-0.385, 0.675), b1 = hd.at(-0.235, 0.68);
        d.ridge(b0[0], b0[1], b1[0], b1[1], 0.024 * s, high * 0.06, 0.55);
        double[] r0 = hd.at(0.07, 0.38), r1 = hd.at(0.105, 0.53);
        d.leaf(r0[0], r0[1], r1[0], r1[1], 0.085 * s, high * 0.2, 0.05);
        double[] m0 = hd.at(-0.436, 0.283), m1 = hd.at(-0.37, 0.272);
        d.ridge(m0[0], m0[1], m1[0], m1[1], 0.016 * s, high * 0.03, 0.9);
        d.lifted = false;
        return hd;
    }

    // ---------------------------------------------------------------- pieces of the designs

    internal static List<double[]> rect(double x0, double z0, double x1, double z1) => new List<double[]> { P(x0, z0), P(x1, z0), P(x1, z1), P(x0, z1) };

    /// <summary>Points drawn x to the right and y up, `s` to the unit, set on the face with their origin at (cx, cz).</summary>
    internal static List<double[]> local(double cx, double cz, double s, params double[][] pts) => pts.Select(p => P(cx + p[0] * s, cz - p[1] * s)).ToList();

    internal static double[] polar(double deg, double r, double side = 1)
    {
        double a = deg * Math.PI / 180;
        return P(side * Math.Cos(a) * r, -Math.Sin(a) * r);
    }

    /// <summary>A sprig: a stem through some points, with a pair of leaves at each of them and one at the tip.</summary>
    internal static void sprig(Die d, IList<double[]> pts, double leaf, double wide, double high, int from = 1, double shade = 0.32)
    {
        d.line(pts, 0.009, high * 0.55);
        for (int i = from; i < pts.Count; i++)
        {
            double[] a = pts[Math.Max(0, i - 1)], b = pts[Math.Min(pts.Count - 1, i + 1)], p = pts[i];
            double tx = b[0] - a[0], tz = b[1] - a[1], l = Math.Sqrt(tx * tx + tz * tz);
            tx /= l; tz /= l;
            double nx = -tz, nz = tx;
            if (i == pts.Count - 1)
            {
                d.leaf(p[0], p[1], p[0] + tx * leaf, p[1] + tz * leaf, wide, high, 0, shade);
                continue;
            }
            d.leaf(p[0], p[1], p[0] + (tx * 0.74 + nx * 0.64) * leaf, p[1] + (tz * 0.74 + nz * 0.64) * leaf, wide, high, 0, shade);
            d.leaf(p[0], p[1], p[0] + (tx * 0.74 - nx * 0.64) * leaf, p[1] + (tz * 0.74 - nz * 0.64) * leaf, wide, high, 0, shade);
        }
    }

    /// <summary>A stalk of wheat bending up one side of the coin: grains in pairs along it, and the beard beyond the last.</summary>
    private static void wheat(Die d, double side, double radius)
    {
        var stalk = new List<double[]>();
        for (double deg = 262; deg >= 196; deg -= 11) stalk.Add(polar(deg, radius, side));
        d.line(stalk, 0.011, 0.008);
        var ear = new List<double[]>();
        for (int k = 0; k <= 8; k++) ear.Add(polar(194 - k * 10.2, radius, side));
        sprig(d, ear, 0.046, 0.027, 0.011, 0);
        foreach (double off in new[] { -0.028, 0.0, 0.028 })
        {
            double[] a = polar(104, radius + off * 0.5, side), b = polar(93, radius + off * 1.2 + 0.004, side);
            d.ridge(a[0], a[1], b[0], b[1], 0.005, 0.005);
        }
    }

    /// <summary>A crown: a band, five points and a pearl on each.</summary>
    internal static void crown(Die d, double cx, double cz, double w, double high)
    {
        d.block(local(cx, cz, w, P(-1, 0), P(1, 0), P(1.1, 0.62), P(0.75, 0.3), P(0.5, 0.76), P(0.25, 0.3), P(0, 0.92), P(-0.25, 0.3), P(-0.5, 0.76), P(-0.75, 0.3), P(-1.1, 0.62)),
            high, 0.04, w * 0.07);
        d.ridge(cx - w * 0.92, cz + w * 0.02, cx + w * 0.92, cz + w * 0.02, w * 0.24, high * 1.3, 0, 0);
        foreach (var t in new[] { P(1.1, 0.7), P(0.5, 0.84), P(0, 1.0), P(-0.5, 0.84), P(-1.1, 0.7) }) d.bead(cx + t[0] * w, cz - t[1] * w, w * 0.12, high * 1.2);
    }

    /// <summary>A castle of three towers, standing on (cx, cz).</summary>
    private static void castle(Die d, double cx, double cz, double a, double high)
    {
        d.block(local(cx, cz, a, P(-1, 0), P(1, 0), P(1, 1.0), P(0.56, 1.0), P(0.56, 0.62), P(0.3, 0.62), P(0.3, 1.4), P(-0.3, 1.4), P(-0.3, 0.62), P(-0.56, 0.62), P(-0.56, 1.0), P(-1, 1.0)),
            high, 0.03, a * 0.09);
    }

    /// <summary>A lion standing up on its hind legs, as a few strokes: its body, its head, a tail curled over its back and two legs.</summary>
    private static void lion(Die d, double cx, double cz, double a, double high, double side = 1)
    {
        double[] at(double x, double y) => P(cx + side * x * a, cz - y * a);
        double[] b0 = at(-0.5, -0.6), b1 = at(0.42, 0.6);
        d.leaf(b0[0], b0[1], b1[0], b1[1], a * 0.72, high, 0.03);
        double[] h = at(0.6, 0.82);
        d.bead(h[0], h[1], a * 0.3, high * 1.1, 0.02);
        d.line(new[] { at(-0.5, -0.4), at(-0.95, 0.05), at(-0.85, 0.7), at(-0.5, 0.95) }, a * 0.17, high * 0.7, 0.03);
        double[] p0 = at(0.1, 0.3), p1 = at(0.9, 0.25), q0 = at(-0.2, -0.3), q1 = at(0.5, -0.8);
        d.ridge(p0[0], p0[1], p1[0], p1[1], a * 0.18, high * 0.7, 0.03);
        d.ridge(q0[0], q0[1], q1[0], q1[1], a * 0.18, high * 0.7, 0.03);
    }

    /// <summary>A coat of arms: a shield quartered with castles and lions.</summary>
    private static void arms(Die d, double cx, double cz, double w, double h, double high)
    {
        var o = local(cx, cz, 1, P(-w, h), P(w, h), P(w, -0.15 * h), P(0.86 * w, -0.55 * h), P(0.5 * w, -0.86 * h), P(0, -h), P(-0.5 * w, -0.86 * h), P(-0.86 * w, -0.55 * h), P(-w, -0.15 * h));
        d.cameo(o, high * 0.5, 0.014);
        d.lifted = true;
        d.line(o, 0.013, high * 0.5, 0, true);
        d.ridge(cx, cz - h, cx, cz + h * 0.96, 0.011, high * 0.45, 0, 0);
        d.ridge(cx - w, cz, cx + w, cz, 0.011, high * 0.45, 0, 0);
        double a = w * 0.3;
        castle(d, cx - w * 0.5, cz - h * 0.2, a, high * 0.55);
        lion(d, cx + w * 0.5, cz - h * 0.5, a * 0.95, high * 0.55);
        lion(d, cx - w * 0.46, cz + h * 0.4, a * 0.85, high * 0.55);
        castle(d, cx + w * 0.44, cz + h * 0.62, a * 0.8, high * 0.55);
        d.lifted = false;
    }

    /// <summary>The outline of a cross with a bar across the end of each arm.</summary>
    private static List<double[]> crossPts(double cx, double cz, double reach, double w, double bar, double thick)
    {
        var pts = new List<double[]>();
        var arm = new[] { P(w, -w), P(reach - thick, -w), P(reach - thick, -bar), P(reach, -bar), P(reach, bar), P(reach - thick, bar), P(reach - thick, w), P(w, w) };
        for (int k = 0; k < 4; k++)
        {
            double c = Math.Cos(k * Math.PI / 2), s = Math.Sin(k * Math.PI / 2);
            foreach (var p in arm) pts.Add(P(cx + p[0] * c - p[1] * s, cz + p[0] * s + p[1] * c));
        }
        return pts;
    }

    /// <summary>A border of four (or more) lobes, as a closed line.</summary>
    private static List<double[]> foil(double cx, double cz, double r, int lobes = 4, double turn = 0)
    {
        var pts = new List<double[]>();
        for (int i = 0; i < 64; i++)
        {
            double a = i * TAU / 64;
            double k = 0.8 + 0.2 * Math.Pow(Math.Abs(Math.Cos(lobes / 2.0 * (a - turn))), 0.7);
            pts.Add(P(cx + Math.Cos(a) * r * k, cz - Math.Sin(a) * r * k));
        }
        return pts;
    }

    /// <summary>A cross in its border, with castles and lions in the four corners: the back of a Spanish coin.</summary>
    private static void crossSide(Die d, double cx, double cz, double high, int lobes = 4)
    {
        d.cameo(crossPts(cx, cz, 0.15, 0.017, 0.048, 0.022), high, 0.012);
        d.line(foil(cx, cz, 0.232, lobes), 0.012, high * 0.6, 0, true);
        castle(d, cx - 0.085, cz - 0.045, 0.034, high * 0.8);
        lion(d, cx + 0.085, cz - 0.085, 0.034, high * 0.8);
        lion(d, cx - 0.085, cz + 0.085, 0.034, high * 0.8);
        castle(d, cx + 0.085, cz + 0.125, 0.034, high * 0.8);
    }

    /// <summary>Two crowned pillars standing in the sea, with the motto written across them: the other side of a Spanish coin.</summary>
    private static void pillarSide(Die d, double cx, double cz, double high, string above, string below)
    {
        foreach (int sx in new[] { -1, 1 })
        {
            double x = cx + sx * 0.118;
            d.ridge(x, cz + 0.105, x, cz - 0.085, 0.042, high, 0.02, 0);
            d.block(rect(x - 0.034, cz - 0.105, x + 0.034, cz - 0.085), high * 1.1, 0.02);
            d.block(rect(x - 0.036, cz + 0.105, x + 0.036, cz + 0.125), high * 1.1, 0.02);
            crown(d, x, cz - 0.112, 0.03, high * 0.8);
        }
        for (int k = 0; k < 3; k++)
        {
            var w = new List<double[]>();
            double z0 = cz + 0.158 + k * 0.03, half = 0.2 - k * 0.04;
            for (int i = 0; i <= 12; i++) w.Add(P(cx - half + 2 * half * i / 12, z0 + 0.008 * Math.Sin(i * 1.6 + k)));
            d.line(w, 0.012, high * 0.6);
        }
        foreach (double z in new[] { cz - 0.038, cz + 0.04 })
        foreach (var (x0, x1) in new[] { (-0.25, -0.145), (-0.09, 0.09), (0.145, 0.25) })
            d.ridge(cx + x0, z, cx + x1, z, 0.008, high * 0.5);
        d.text("PLV", cx - 0.2, cz + 0.001, 0.034, high * 0.7);
        d.text("SVL", cx, cz + 0.001, 0.034, high * 0.7);
        d.text("TRA", cx + 0.2, cz + 0.001, 0.034, high * 0.7);
        d.text(above, cx, cz - 0.075, 0.042, high * 0.7, 0, 1.15);
        d.text(below, cx, cz + 0.085, 0.042, high * 0.7, 0, 1.15);
    }

    /// <summary>The outline of an eagle with its wings spread, seen from the front: the right half, mirrored for the left.</summary>
    private static readonly double[][] EAGLE_HALF =
    {
        P(0.0, 0.5), P(0.1, 0.46), P(0.2, 0.6), P(0.36, 0.84), P(0.6, 0.98), P(0.8, 0.9), P(0.72, 0.76), P(0.92, 0.66), P(0.78, 0.54),
        P(0.95, 0.38), P(0.75, 0.3), P(0.86, 0.1), P(0.62, 0.1), P(0.64, -0.1), P(0.42, 0.0), P(0.26, -0.06), P(0.3, -0.3),
        P(0.52, -0.52), P(0.6, -0.68), P(0.44, -0.62), P(0.3, -0.5), P(0.2, -0.52), P(0.3, -0.86), P(0.12, -0.78), P(0.0, -0.92),
    };

    private static readonly double[][] EAGLE_HEAD =
    {
        P(-0.11, 0.44), P(-0.13, 0.66), P(-0.24, 0.72), P(-0.4, 0.66), P(-0.27, 0.82), P(-0.13, 0.93), P(0.04, 0.92), P(0.13, 0.8), P(0.11, 0.44),
    };

    /// <summary>An eagle with its wings spread and a striped shield on its breast.</summary>
    private static void eagle(Die d, double cx, double cz, double s, double high)
    {
        double[] at(double x, double y) => P(cx + x * s, cz - y * s);
        var pts = new List<double[]>();
        foreach (var p in EAGLE_HALF) pts.Add(at(p[0], p[1]));
        for (int i = EAGLE_HALF.Length - 2; i >= 1; i--) pts.Add(at(-EAGLE_HALF[i][0], EAGLE_HALF[i][1]));
        d.cameo(pts, high * 0.75, 0.13 * s, high * 0.2, 0.25 * s);
        d.cameo(EAGLE_HEAD.Select(p => at(p[0], p[1])).ToList(), high, 0.09 * s);
        d.lifted = true;
        // the feathers of each wing, from the shoulder out to the tips, and of the tail
        foreach (int sx in new[] { -1, 1 })
        {
            foreach (var tip in new[] { P(0.62, 0.9), P(0.8, 0.68), P(0.83, 0.42), P(0.74, 0.16), P(0.56, -0.02) })
            {
                double[] a = at(sx * (0.2 + (tip[0] - 0.2) * 0.3), 0.34 + (tip[1] - 0.34) * 0.3), b = at(sx * tip[0], tip[1]);
                d.leaf(a[0], a[1], b[0], b[1], 0.085 * s, high * 0.2, 0.03, 0.7);
            }
            double[] t0 = at(sx * 0.06, -0.48), t1 = at(sx * 0.21, -0.82);
            d.leaf(t0[0], t0[1], t1[0], t1[1], 0.08 * s, high * 0.2, 0.03, 0.7);
        }
        double[] tc0 = at(0, -0.48), tc1 = at(0, -0.88);
        d.leaf(tc0[0], tc0[1], tc1[0], tc1[1], 0.08 * s, high * 0.2, 0.03, 0.7);
        // the shield on its breast: a plain band over stripes
        d.block(local(cx, cz, s, P(-0.2, 0.38), P(0.2, 0.38), P(0.2, 0.0), P(0.12, -0.24), P(0.0, -0.36), P(-0.12, -0.24), P(-0.2, 0.0)), high * 0.28, 0.12, 0.022 * s);
        foreach (double x in new[] { -0.1, 0.0, 0.1 })
        {
            double[] a = at(x, 0.2), b = at(x, -0.2 + Math.Abs(x) * 0.8);
            d.ridge(a[0], a[1], b[0], b[1], 0.034 * s, high * 0.42, 0.02, 0);
        }
        double[] bar0 = at(-0.165, 0.29), bar1 = at(0.165, 0.29);
        d.ridge(bar0[0], bar0[1], bar1[0], bar1[1], 0.075 * s, high * 0.42, 0, 0);
        double[] eye = at(-0.12, 0.8);
        d.bead(eye[0], eye[1], 0.028 * s, high * 0.08, 0.95);
        d.lifted = false;
    }

    /// <summary>The outline of a bison facing left, standing: x across its length, y up from the ground.</summary>
    private static readonly double[][] BISON =
    {
        P(-0.95, 0.3), P(-0.99, 0.42), P(-0.91, 0.56), P(-0.8, 0.66), P(-0.75, 0.79), P(-0.66, 0.71), P(-0.5, 0.88), P(-0.28, 0.99), P(-0.02, 0.93),
        P(0.25, 0.81), P(0.55, 0.75), P(0.78, 0.7), P(0.93, 0.58), P(0.99, 0.34), P(0.92, 0.3), P(0.87, 0.5), P(0.8, 0.34), P(0.83, 0.02),
        P(0.68, 0.0), P(0.64, 0.3), P(0.46, 0.37), P(0.1, 0.33), P(-0.2, 0.31), P(-0.22, 0.02), P(-0.37, 0.0), P(-0.4, 0.27), P(-0.52, 0.22),
        P(-0.66, 0.11), P(-0.74, 0.24), P(-0.86, 0.24),
    };

    /// <summary>A bison on a mound of earth.</summary>
    private static void bison(Die d, double cx, double cz, double s, double high)
    {
        double[] at(double x, double y) => P(cx + x * s, cz - y * s);
        // the mound, and the two legs on its far side
        d.cameo(local(cx, cz, s, P(-1.12, 0.03), P(-0.5, 0.06), P(0.5, 0.06), P(1.12, 0.03), P(1.0, -0.1), P(-1.0, -0.1)), high * 0.4, 0.03 * s * 2);
        d.cameo(local(cx, cz, s, P(-0.14, 0.34), P(-0.02, 0.34), P(-0.04, 0.03), P(-0.16, 0.03)), high * 0.5, 0.05 * s);
        d.cameo(local(cx, cz, s, P(0.46, 0.4), P(0.6, 0.4), P(0.56, 0.03), P(0.44, 0.03)), high * 0.5, 0.05 * s);
        d.cameo(spline(BISON, 3).Select(p => at(p[0], p[1])).ToList(), high * 0.8, 0.16 * s, high * 0.25, 0.3 * s);
        d.lifted = true;
        // the shaggy mane over its shoulders, its horn and its eye
        foreach (var m in new[] { P(-0.62, 0.62), P(-0.5, 0.74), P(-0.36, 0.8), P(-0.5, 0.5), P(-0.36, 0.58), P(-0.22, 0.66) })
        {
            double[] a = at(m[0], m[1]), b = at(m[0] - 0.05, m[1] - 0.17);
            d.leaf(a[0], a[1], b[0], b[1], 0.1 * s, high * 0.16, 0.05, 0.8);
        }
        double[] h0 = at(-0.8, 0.62), h1 = at(-0.73, 0.8);
        d.leaf(h0[0], h0[1], h1[0], h1[1], 0.07 * s, high * 0.22, 0);
        double[] eye = at(-0.86, 0.5);
        d.bead(eye[0], eye[1], 0.028 * s, high * 0.06, 0.95);
        d.lifted = false;
    }

    // ---------------------------------------------------------------- the metals

    private static readonly Tone COPPER = new Tone(0xdb8d55, 0x3f2010, 0x4b9778) { field = 0.5, stained = 0.6, blotch = 14 };
    private static readonly Tone SILVER = new Tone(0xe2e5e9, 0x2a2e34, 0x1c1f24) { field = 0.64, stained = 0.35, blotch = 12 };
    private static readonly Tone NICKEL = new Tone(0xc3c8cc, 0x30343a, 0x4a4338) { field = 0.6, stained = 0.35, blotch = 13 };
    private static readonly Tone GOLD = new Tone(0xffd24a, 0x6b3d08) { field = 0.42, rub = 0.16 };
    private static readonly Tone OLD_GOLD = new Tone(0xf6c33a, 0x5a3307, 0x3a2608) { field = 0.48, stained = 0.3, blotch = 9 };
    private static readonly Tone SEA_SILVER = new Tone(0xcdd1d5, 0x1b1d20, 0x121416) { field = 0.62, stained = 0.6, blotch = 8, halo = 0.7 };
    private static readonly Tone OLD_SILVER = new Tone(0xbfa67c, 0x2e2014, 0x4a7a5e) { field = 0.58, stained = 0.45, blotch = 13, halo = 0.65 };

    /// <summary>
    /// The outline of a coin cut and hammered by hand: not quite round (`wobble`: pairs of how much and where, for two, three
    /// and five bulges round it), with straight cuts (`cuts`: each the angle it faces in degrees and how far out it lies, as a
    /// share of R) and cracks in from the edge (`cracks`: the angles).
    /// </summary>
    private static Func<double, double> flanOf(double[] wobble, double[][] cuts = null, double[] cracks = null) => a =>
    {
        double r = R * (1 + wobble[0] * Math.Cos(2 * a + wobble[1]) + wobble[2] * Math.Cos(3 * a + wobble[3]) + wobble[4] * Math.Cos(5 * a + wobble[5]));
        if (cuts != null)
        {
            foreach (var c in cuts)
            {
                double q = Math.Cos(a - c[0] * Math.PI / 180);
                if (q > 0.2) r = Math.Min(r, c[1] * R / q);
            }
        }
        if (cracks != null)
        {
            foreach (double at in cracks)
            {
                double da = Math.Abs(Math.IEEERemainder(a - at * Math.PI / 180, TAU));
                if (da < 0.08) r *= 1 - 0.11 * (1 - da / 0.08);
            }
        }
        return r;
    };

    /// <summary>Where a hand-held die came down hard and where it barely touched.</summary>
    private static Func<double, double, double> weakStrike(int seed, double least = 0.3) =>
        (x, z) => least + (1 - least) * smooth(0.22, 0.55, noise(x * 5.2 + 2.3, z * 5.2 - 1.1, seed));

    // ---------------------------------------------------------------- the coins

    private static Spec penny() => new Spec
    {
        tone = COPPER, rough = 0.5, metal = 0.85, seed = 11,
        heads = d =>
        {
            d.rim(0.026, 0.012);
            head(d, -0.028, 0.012, 0.3, true, 0.022);
            d.legend("LIBERTY", 0.272, 132, 0.047, false, 0.009, 0, 1.05);
            d.text("1919", 0.2, 0.135, 0.046, 0.009);
        },
        tails = d =>
        {
            d.rim(0.026, 0.012);
            wheat(d, -1, 0.262);
            wheat(d, 1, 0.262);
            d.text("ONE", 0, -0.062, 0.088, 0.011, 0, 1.08);
            d.text("CENT", 0, 0.062, 0.088, 0.011, 0, 1.08);
            d.bead(0, -0.17, 0.011, 0.008);
            d.bead(0, 0.17, 0.011, 0.008);
        },
    };

    /// <summary>Hair tied back at the nape and hanging in a queue.</summary>
    private static readonly double[][] QUEUE = { P(0.3, 0.2), P(0.42, 0.17), P(0.54, 0.03), P(0.6, -0.14), P(0.52, -0.27), P(0.44, -0.14), P(0.37, 0.0), P(0.3, 0.07) };

    private static Spec nickel() => new Spec
    {
        size = 0.88, tone = NICKEL, rough = 0.48, metal = 0.85, seed = 31,
        heads = d =>
        {
            d.rim(0.025, 0.012);
            var hd = head(d, 0.0, -0.004, 0.29, false, 0.023, new[] { QUEUE });
            // the ribbon that ties it
            d.lifted = true;
            double[] k = hd.at(0.37, 0.13), a = hd.at(0.56, 0.3), b = hd.at(0.6, 0.1);
            d.leaf(k[0], k[1], a[0], a[1], 0.07 * hd.s, 0.007, 0.02);
            d.leaf(k[0], k[1], b[0], b[1], 0.07 * hd.s, 0.007, 0.02);
            d.bead(k[0], k[1], 0.03 * hd.s, 0.008);
            d.lifted = false;
            d.legend("LIBERTY", 0.274, 31, 0.044, false, 0.01);
            d.legend("1938", 0.274, 323, 0.044, true, 0.01);
            d.star(0.27, 0.047, 0.024, 0.009, 0, -Math.PI / 2 - 0.17);
            d.stars(5, 0.278, 148, 212, 0.024, 0.009);
        },
        tails = d =>
        {
            d.rim(0.025, 0.012);
            bison(d, 0.0, 0.122, 0.24, 0.026);
            d.legend("FIVE CENTS", 0.276, 270, 0.045, true, 0.01, 0, 1.08);
            d.legend("E PLVRIBVS VNVM", 0.278, 90, 0.036, false, 0.01, 0, 1.12);
        },
    };

    private static Spec dime() => new Spec
    {
        size = 0.78, tone = SILVER, rough = 0.42, seed = 41, reeded = true,
        heads = d =>
        {
            d.rim(0.026, 0.013);
            var hd = head(d, 0.012, -0.005, 0.29, false, 0.025, null, false);
            d.lifted = true;
            // a close cap, its edge along the hairline, with a wing at the side
            d.line(hd.all(HAIRLINE), 0.045 * hd.s, 0.006, 0.3);
            double[] root = hd.at(0.02, 0.56);
            foreach (var tip in new[] { P(0.1, 1.1), P(0.3, 1.04), P(0.46, 0.9), P(0.55, 0.72) })
            {
                double[] t = hd.at(tip[0], tip[1]);
                d.leaf(root[0], root[1], t[0], t[1], 0.15 * hd.s, 0.009, 0, 0.55);
            }
            foreach (var tip in new[] { P(0.12, 0.84), P(0.27, 0.76), P(0.36, 0.62) })
            {
                double[] t = hd.at(tip[0], tip[1]);
                d.leaf(root[0], root[1], t[0], t[1], 0.11 * hd.s, 0.013, 0, 0.55);
            }
            // curls showing under the cap, at the brow and the nape
            foreach (var c in new[] { P(-0.36, 0.8), P(-0.27, 0.7), P(0.2, 0.2), P(0.25, 0.08) })
            {
                double[] q = hd.at(c[0], c[1]);
                d.bead(q[0], q[1], 0.05 * hd.s, 0.006, 0.25);
            }
            d.lifted = false;
            d.legend("LIBERTY", 0.276, 90, 0.046, false, 0.011, 0, 1.7);
            d.text("1942", 0, 0.268, 0.04, 0.011);
        },
        tails = d =>
        {
            d.rim(0.026, 0.013);
            // a torch, with a sprig of olive on one side and of oak on the other
            d.cameo(new List<double[]> { P(-0.017, 0.205), P(0.017, 0.205), P(0.027, -0.07), P(-0.027, -0.07) }, 0.02, 0.014);
            d.block(new List<double[]> { P(-0.042, -0.068), P(0.042, -0.068), P(0.034, -0.096), P(-0.034, -0.096) }, 0.024, 0.02);
            d.cameo(spline(new[] { P(0, -0.235), P(0.03, -0.175), P(0.036, -0.125), P(0.0, -0.096), P(-0.036, -0.125), P(-0.026, -0.17), P(-0.012, -0.195) }), 0.024, 0.02);
            d.lifted = true;
            foreach (double z in new[] { 0.0, 0.07, 0.14 }) d.ridge(-0.026, z, 0.026, z, 0.016, 0.005, 0.02, 0);
            d.lifted = false;
            foreach (int sx in new[] { -1, 1 })
            {
                var stem = new List<double[]> { P(sx * 0.035, 0.2), P(sx * 0.1, 0.165), P(sx * 0.158, 0.105), P(sx * 0.19, 0.03), P(sx * 0.192, -0.05), P(sx * 0.165, -0.125) };
                sprig(d, stem, sx < 0 ? 0.072 : 0.062, sx < 0 ? 0.03 : 0.042, 0.012);
            }
            d.legend("ONE DIME", 0.276, 270, 0.046, true, 0.011, 0, 1.1);
            d.stars(2, 0.276, 205, 335, 0.021, 0.008);
        },
    };

    /// <summary>A knot of hair at the back of the head.</summary>
    private static readonly double[][] KNOT = { P(0.44, 0.52), P(0.56, 0.64), P(0.72, 0.62), P(0.8, 0.48), P(0.74, 0.34), P(0.58, 0.3), P(0.46, 0.38) };

    private static Spec quarter() => new Spec
    {
        tone = SILVER, rough = 0.42, seed = 23, reeded = true,
        heads = d =>
        {
            d.rim(0.024, 0.013);
            var hd = head(d, 0.012, -0.012, 0.275, false, 0.025, new[] { KNOT });
            // the band across her hair
            d.lifted = true;
            d.line(hd.all(new[] { P(-0.37, 0.86), P(-0.26, 0.86), P(-0.12, 0.8), P(0.04, 0.72), P(0.18, 0.62), P(0.32, 0.54), P(0.45, 0.47) }), 0.05 * hd.s, 0.005, 0.02);
            d.lifted = false;
            d.legend("LIBERTY", 0.276, 90, 0.05, false, 0.011, 0, 1.25);
            d.text("1932", 0, 0.262, 0.044, 0.01);
            d.stars(3, 0.282, 204, 239, 0.027, 0.009);
            d.stars(3, 0.282, 301, 336, 0.027, 0.009);
        },
        tails = d =>
        {
            d.rim(0.024, 0.013);
            eagle(d, 0, -0.02, 0.2, 0.025);
            d.legend("QUARTER DOLLAR", 0.282, 270, 0.04, true, 0.01);
            d.stars(7, 0.282, 150, 30, 0.026, 0.009);
        },
    };

    /// <summary>Long hair falling behind the neck.</summary>
    private static readonly double[][] LONG_HAIR = { P(0.3, 0.26), P(0.48, 0.3), P(0.62, 0.16), P(0.67, -0.06), P(0.61, -0.28), P(0.49, -0.37), P(0.42, -0.2), P(0.36, -0.02), P(0.3, 0.09) };

    private static Spec silverDollar() => new Spec
    {
        size = 1.15, tone = SILVER, rough = 0.4, seed = 53, reeded = true,
        heads = d =>
        {
            d.rim(0.022, 0.012);
            var hd = head(d, 0.006, -0.002, 0.262, false, 0.026, new[] { LONG_HAIR });
            // a band across her hair, and the rays of light that stand up from it
            d.lifted = true;
            d.line(hd.all(new[] { P(-0.37, 0.88), P(-0.25, 0.87), P(-0.1, 0.82), P(0.06, 0.75), P(0.2, 0.66), P(0.34, 0.56) }), 0.045 * hd.s, 0.005, 0.02);
            d.lifted = false;
            foreach (var ray in new[] { P(-0.3, 0.93), P(-0.14, 1.0), P(0.04, 1.03), P(0.22, 0.99), P(0.38, 0.9), P(0.5, 0.76) })
            {
                double[] c = P(0.05, 0.52);
                double vx = ray[0] - c[0], vy = ray[1] - c[1], l = Math.Sqrt(vx * vx + vy * vy);
                double[] a = hd.at(ray[0] - vx / l * 0.03, ray[1] - vy / l * 0.03), b = hd.at(ray[0] + vx / l * 0.13, ray[1] + vy / l * 0.13);
                d.leaf(a[0], a[1], b[0], b[1], 0.07 * hd.s, 0.009, 0);
            }
            d.legend("LIBERTY", 0.284, 90, 0.045, false, 0.011, 0, 2.2);
            d.text("1922", 0, 0.27, 0.04, 0.01, 0, 1.1);
            d.stars(2, 0.288, 232, 308, 0.02, 0.008);
            d.text("IN GOD WE", -0.175, 0.165, 0.028, 0.008);
            d.text("TRVST", 0.215, 0.165, 0.028, 0.008);
        },
        tails = d =>
        {
            d.rim(0.022, 0.012);
            // the sun coming up out of the sea
            const double sea = 0.062;
            var sun = new List<double[]>();
            for (int i = 0; i <= 16; i++) sun.Add(P(Math.Cos(i * Math.PI / 16) * 0.088, sea - Math.Sin(i * Math.PI / 16) * 0.088));
            d.cameo(sun, 0.022, 0.03);
            for (int i = 0; i < 13; i++)
            {
                double a = (10 + i * 160.0 / 12) * Math.PI / 180, far = i % 2 == 0 ? 0.265 : 0.2;
                d.leaf(Math.Cos(a) * 0.108, sea - Math.Sin(a) * 0.108, Math.Cos(a) * far, sea - Math.Sin(a) * far, i % 2 == 0 ? 0.026 : 0.02, 0.009);
            }
            d.ridge(-0.3, sea, -0.104, sea, 0.01, 0.007);
            d.ridge(0.104, sea, 0.3, sea, 0.01, 0.007);
            for (int k = 0; k < 3; k++)
            {
                var w = new List<double[]>();
                double z0 = sea + 0.036 + k * 0.034, half = Math.Sqrt(Math.Max(0, 0.3 * 0.3 - z0 * z0)) * (0.9 - k * 0.12);
                for (int i = 0; i <= 14; i++) w.Add(P(-half + 2 * half * i / 14, z0 + 0.007 * Math.Sin(i * 1.5 + k * 2)));
                d.line(w, 0.011, 0.006);
            }
            d.legend("ONE DOLLAR", 0.286, 270, 0.042, true, 0.011, 0, 1.15);
            d.stars(2, 0.288, 207, 333, 0.02, 0.008);
        },
    };

    private static Spec sovereign() => new Spec
    {
        size = 0.95, tone = GOLD, rough = 0.3, metal = 0.92, seed = 61, reeded = true,
        heads = d =>
        {
            d.rim(0.02, 0.012);
            d.beads(64, 0.313, 0.0068, 0.006);
            var hd = head(d, 0.012, -0.008, 0.262, false, 0.026, new[] { KNOT });
            // two ribbons through her hair
            d.lifted = true;
            d.line(hd.all(new[] { P(-0.37, 0.87), P(-0.25, 0.86), P(-0.1, 0.8), P(0.06, 0.72), P(0.2, 0.62), P(0.34, 0.54), P(0.46, 0.48) }), 0.04 * hd.s, 0.005, 0.02);
            d.line(hd.all(new[] { P(-0.16, 0.985), P(-0.04, 0.93), P(0.12, 0.86), P(0.28, 0.76), P(0.42, 0.66), P(0.52, 0.6) }), 0.04 * hd.s, 0.005, 0.02);
            d.lifted = false;
            d.legend("DEI GRATIA REGINA", 0.266, 90, 0.036, false, 0.01, 0, 1.3);
            d.text("1852", 0, 0.252, 0.04, 0.01);
        },
        tails = d =>
        {
            d.rim(0.02, 0.012);
            d.beads(64, 0.313, 0.0068, 0.006);
            // a crowned shield in a wreath of laurel
            arms(d, 0, 0.018, 0.105, 0.125, 0.022);
            crown(d, 0, -0.116, 0.074, 0.017);
            foreach (int sx in new[] { -1, 1 })
            {
                var stem = new List<double[]>();
                for (int k = 0; k <= 10; k++) stem.Add(polar(266 - k * 15.5, 0.232, sx));
                sprig(d, stem, 0.056, 0.027, 0.011);
            }
            d.bead(0, 0.236, 0.012, 0.01);
        },
    };

    private static Spec doubloon() => new Spec
    {
        T = 0.056, tone = OLD_GOLD, rough = 0.36, metal = 0.9, seed = 71, bulge = 0.006,
        shape = flanOf(new[] { 0.016, 1.0, 0.012, 2.1, 0.008, 0.4 }),
        heads = d =>
        {
            d.hammered(0.014, 0.03, 0.0016);
            d.beads(46, 0.312, 0.0095, 0.008);
            arms(d, 0, 0.03, 0.105, 0.128, 0.024);
            crown(d, 0, -0.108, 0.072, 0.017);
            d.text("8", -0.192, 0.035, 0.07, 0.012);
            d.text("S", 0.192, 0.035, 0.07, 0.012);
            d.legend("PHILIPPVS V D G", 0.264, 90, 0.038, false, 0.011, 0, 1.25);
            d.legend("1714", 0.262, 270, 0.04, true, 0.011, 0, 1.1);
        },
        tails = d =>
        {
            d.hammered(0.014, 0.03, 0.0016);
            d.beads(46, 0.312, 0.0095, 0.008);
            crossSide(d, 0, 0, 0.022);
            d.legend("HISPANIARVM REX", 0.27, 90, 0.034, false, 0.01, 0, 1.6);
            d.stars(3, 0.272, 250, 290, 0.017, 0.007);
        },
    };

    private static Spec real() => new Spec
    {
        T = 0.07, tone = SEA_SILVER, rough = 0.55, metal = 0.82, seed = 83, bulge = 0.012,
        shape = flanOf(new[] { 0.03, 0.6, 0.022, 1.9, 0.014, 3.3 }, new[] { new double[] { 38, 0.93 }, new double[] { 172, 0.9 }, new double[] { 287, 0.91 } }),
        heads = d =>
        {
            d.hammered(0.02, 0.045, 0.004);
            d.strength = weakStrike(83);
            pillarSide(d, -0.012, 0.012, 0.02, "L 2 H", "715");
        },
        tails = d =>
        {
            d.hammered(0.02, 0.045, 0.004);
            d.strength = weakStrike(97);
            crossSide(d, 0.02, -0.014, 0.021);
        },
    };

    private static Spec pieceOfEight() => new Spec
    {
        size = 1.05, T = 0.078, tone = SEA_SILVER, rough = 0.55, metal = 0.82, seed = 101, bulge = 0.014,
        shape = flanOf(new[] { 0.02, 2.2, 0.03, 0.5, 0.012, 1.3 },
            new[] { new double[] { 22, 0.9 }, new double[] { 96, 0.87 }, new double[] { 158, 0.93 }, new double[] { 216, 0.85 }, new double[] { 291, 0.9 }, new double[] { 333, 0.95 } }),
        heads = d =>
        {
            d.hammered(0.024, 0.05, 0.005);
            d.strength = weakStrike(101, 0.35);
            arms(d, -0.02, 0.03, 0.125, 0.15, 0.024);
            crown(d, -0.02, -0.132, 0.085, 0.018);
            d.text("8", 0.19, 0.0, 0.085, 0.013);
            d.text("P", -0.225, 0.0, 0.06, 0.012);
            d.bead(0.19, 0.085, 0.012, 0.009);
        },
        tails = d =>
        {
            d.hammered(0.024, 0.05, 0.005);
            d.strength = weakStrike(113, 0.35);
            crossSide(d, 0.018, 0.012, 0.022, 8);
        },
    };

    private static Spec denarius() => new Spec
    {
        size = 0.85, T = 0.064, tone = OLD_SILVER, rough = 0.55, metal = 0.8, seed = 127, bulge = 0.012,
        shape = flanOf(new[] { 0.035, 0.3, 0.018, 2.6, 0.012, 1.1 }, null, new[] { 62.0, 205 }),
        heads = d =>
        {
            d.hammered(0.02, 0.05, 0.004);
            d.strength = weakStrike(127, 0.55);
            var hd = head(d, -0.012, 0.022, 0.335, true, 0.026);
            // a wreath of laurel
            d.lifted = true;
            var wreath = new[] { P(0.44, 0.34), P(0.5, 0.5), P(0.47, 0.68), P(0.36, 0.84), P(0.2, 0.94), P(0.02, 0.97), P(-0.16, 0.93), P(-0.3, 0.84) };
            sprig(d, hd.all(wreath), 0.15 * hd.s, 0.075 * hd.s, 0.009, 1, 0.75);
            d.lifted = false;
            d.legend("IMP CAESAR AVG", 0.286, 100, 0.04, false, 0.011, 0, 1.5);
        },
        tails = d =>
        {
            d.hammered(0.02, 0.05, 0.004);
            d.strength = weakStrike(139, 0.55);
            // a temple front: steps, four columns and the gable over them
            const double cz = -0.012;
            d.block(rect(-0.18, cz + 0.128, 0.18, cz + 0.15), 0.012, 0.02);
            d.block(rect(-0.16, cz + 0.106, 0.16, cz + 0.128), 0.014, 0.02);
            foreach (double x in new[] { -0.123, -0.041, 0.041, 0.123 })
            {
                d.ridge(x, cz + 0.104, x, cz - 0.07, 0.032, 0.015, 0.02, 0);
                d.block(rect(x - 0.022, cz - 0.084, x + 0.022, cz - 0.068), 0.017, 0.02, 0.003);
            }
            d.block(rect(-0.165, cz - 0.104, 0.165, cz - 0.084), 0.016, 0.02);
            d.block(new List<double[]> { P(-0.176, cz - 0.104), P(0.176, cz - 0.104), P(0, cz - 0.19) }, 0.016, 0.03, 0.01);
            d.bead(0, cz - 0.134, 0.012, 0.022);
            d.text("ROMA", 0, 0.208, 0.052, 0.012, 0, 1.2);
            d.beads(40, 0.292, 0.008, 0.007);
        },
    };

    private static Spec specFor(string id)
    {
        switch (id)
        {
            case "penny": return penny();
            case "nickel": return nickel();
            case "dime": return dime();
            case "silver_dollar": return silverDollar();
            case "sovereign": return sovereign();
            case "doubloon": return doubloon();
            case "real": return real();
            case "piece_eight": return pieceOfEight();
            case "denarius": return denarius();
            default: return quarter();
        }
    }

    /// <summary>
    /// One struck face by itself, for things that are not coins: a watch's dial, the seal of a ring, the top of a bottle
    /// cap. It lies face up with its field at y = 0 and its top toward -z, `across` wide (or by `shape`, which gives the
    /// way from the middle to the edge in each direction, as a share of the half width). The design is drawn at the size
    /// of a coin, R from the middle to the edge, whatever the size asked for.
    /// </summary>
    internal static THREE.BufferGeometry plaque(Tone tone, int seed, double across, Action<Die> design, Func<double, double> shape = null, int spokes = 64, bool bare = false)
    {
        var d = new Die { R = R, flan = shape == null ? (Func<double, double>)(a => R) : a => R * shape(a), tone = tone, seed = seed };
        design(d);
        var m = new Mesher();
        // `bare` leaves the face itself out: only what was set on it (lettering for something that has a face of its own)
        if (!bare) strike(d, m, spokes);
        m.take(d.parts);
        double k = across / 2 / R;
        var g = new THREE.BufferGeometry();
        g.setIndex(m.idx);
        g.setAttribute("position", new THREE.BufferAttribute(floats(m.pos, k), 3));
        g.setAttribute("normal", new THREE.BufferAttribute(floats(m.nrm), 3));
        g.setAttribute("color", new THREE.BufferAttribute(m.col.ToArray(), 3));
        return g;
    }

    private static readonly Dictionary<string, Minted> MINTED = new Dictionary<string, Minted>();

    private static THREE.BufferGeometry geometry(float[] pos, float[] nrm, float[] col, int[] idx)
    {
        var g = new THREE.BufferGeometry();
        g.setIndex(idx);
        g.setAttribute("position", new THREE.BufferAttribute((float[])pos.Clone(), 3));
        g.setAttribute("normal", new THREE.BufferAttribute((float[])nrm.Clone(), 3));
        if (col != null) g.setAttribute("color", new THREE.BufferAttribute((float[])col.Clone(), 3));
        return g;
    }

    /// <summary>One coin, lying flat and heads up. A kind of coin is struck once; every later one is a copy of it.</summary>
    public static THREE.Mesh build(string id)
    {
        Minted m;
        lock (MINTED)
        {
            if (!MINTED.TryGetValue(id, out m)) MINTED[id] = m = mint(specFor(id));
        }
        var mesh = new Slabbed(geometry(m.pos, m.nrm, m.col, m.idx),
            new THREE.MeshStandardMaterial { vertexColors = true, metalness = m.metal, roughness = m.rough }, geometry(m.slabPos, m.slabNrm, null, m.slabIdx));
        mesh.castShadow = true;
        return mesh;
    }
}
