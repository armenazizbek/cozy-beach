using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The fish of the sea, each kind with a build of its own: a slim sardine, a deep bream, a round moonfish, a stubby clownfish,
/// a heavy old grouper. A fish is a body lofted from three outlines (its back, its belly and its width), fins with rays that
/// follow the body's curve (the front of a spiny one is jagged), a pair of pectoral and pelvic fins, eyes with a pupil and a
/// glint, a gill cover, a mouth and scales, and the markings of its kind. The tail is its own piece, so it can wag.
/// The nose is at +z (0.5) and the tail's root at z = -0.42, as every user of a fish expects.
/// </summary>
public static class FishModels
{
    /// <summary>
    /// One outline of a body along its length (0 at the nose, 1 at the tail's root): it rises to `d` at `pk` (the lower `q`,
    /// the blunter the nose), and falls away to `stalk` behind it (the lower `r`, the fuller the rear).
    /// </summary>
    private struct Line
    {
        public double d, pk, q, r, stalk;
        public Line(double d, double pk, double q, double r, double stalk) { this.d = d; this.pk = pk; this.q = q; this.r = r; this.stalk = stalk; }

        public double at(double u)
        {
            if (u <= 0) return 0;
            if (u < pk) return d * Math.Pow(Math.Sin(Math.PI / 2 * u / pk), q);
            double s = Math.Min(1, (u - pk) / (1 - pk));
            return stalk + (d - stalk) * Math.Pow((1 + Math.Cos(Math.PI * s)) / 2, r);
        }
    }

    /// <summary>A fin along the back or under the belly: from `u0` to `u1` along the body, `h` tall at `pk` of the way along it.</summary>
    private struct Fin
    {
        public double u0, u1, h, pk, full, sweep, spiny;
        public Fin(double u0, double u1, double h, double pk = 0.3, double full = 0.8, double sweep = 0.5, double spiny = 0)
        {
            this.u0 = u0; this.u1 = u1; this.h = h; this.pk = pk; this.full = full; this.sweep = sweep; this.spiny = spiny;
        }
    }

    private class Build
    {
        public Line back, belly, wide;
        public Fin[] dorsal, anal;
        /// <summary>'fork' | 'moon' | 'round' | 'square' | 'veil'; its length, how wide it fans (radians each way) and how deep its notch is</summary>
        public string tail = "fork";
        public double tailLen = 0.2, tailFan = 0.75, notch = 0.45;
        public double pec = 0.13, pelvic = 0.08;
        /// <summary>where the eye sits along the body and how big it is</summary>
        public double eyeU = 0.12, eye = 0.027;
    }

    private static Line L(double d, double pk, double q, double r, double stalk) => new Line(d, pk, q, r, stalk);

    private static readonly Dictionary<string, Build> BUILDS = new Dictionary<string, Build>
    {
        // the plain fish every kind without a build of its own is
        ["classic"] = new Build
        {
            back = L(0.2, 0.4, 0.6, 1.0, 0.03), belly = L(0.17, 0.4, 0.6, 1.0, 0.03), wide = L(0.08, 0.34, 0.6, 1.0, 0.012),
            dorsal = new[] { new Fin(0.3, 0.72, 0.1, 0.3, 0.7, 0.55, 0.5) }, anal = new[] { new Fin(0.58, 0.8, 0.065, 0.35, 0.8, 0.6) },
        },
        // a sardine: slender and silver, small fins and a deeply forked tail
        ["slim"] = new Build
        {
            back = L(0.105, 0.36, 0.62, 1.0, 0.02), belly = L(0.115, 0.4, 0.62, 1.0, 0.02), wide = L(0.055, 0.34, 0.6, 0.9, 0.01),
            dorsal = new[] { new Fin(0.4, 0.58, 0.07, 0.3, 1.0, 0.5) }, anal = new[] { new Fin(0.68, 0.84, 0.04, 0.3, 1.0, 0.5) },
            tail = "fork", tailLen = 0.19, tailFan = 0.7, notch = 0.3, pec = 0.09, pelvic = 0.055, eye = 0.026,
        },
        // a mackerel: a torpedo with two dorsal fins, a row of finlets and a crescent tail
        ["torpedo"] = new Build
        {
            back = L(0.125, 0.36, 0.6, 1.1, 0.014), belly = L(0.12, 0.38, 0.6, 1.1, 0.014), wide = L(0.075, 0.33, 0.6, 1.0, 0.012),
            dorsal = new[] { new Fin(0.27, 0.45, 0.085, 0.25, 1.2, 0.5, 1), new Fin(0.6, 0.72, 0.055, 0.3, 1.2, 0.7), new Fin(0.74, 0.79, 0.022, 0.4, 1, 0.8), new Fin(0.81, 0.86, 0.02, 0.4, 1, 0.8), new Fin(0.88, 0.93, 0.018, 0.4, 1, 0.8) },
            anal = new[] { new Fin(0.62, 0.73, 0.05, 0.3, 1.2, 0.7), new Fin(0.75, 0.8, 0.022, 0.4, 1, 0.8), new Fin(0.82, 0.87, 0.02, 0.4, 1, 0.8), new Fin(0.89, 0.94, 0.018, 0.4, 1, 0.8) },
            tail = "moon", tailLen = 0.2, tailFan = 0.95, notch = 0.28, pec = 0.1, pelvic = 0.06,
        },
        // a bream: a deep, flat-sided body under one long fin
        ["deep"] = new Build
        {
            back = L(0.235, 0.4, 0.6, 1.0, 0.03), belly = L(0.2, 0.42, 0.62, 1.05, 0.03), wide = L(0.068, 0.33, 0.6, 1.0, 0.012),
            dorsal = new[] { new Fin(0.3, 0.8, 0.095, 0.22, 0.5, 0.5, 0.55) }, anal = new[] { new Fin(0.58, 0.82, 0.075, 0.3, 0.7, 0.6, 0.3) },
            tail = "fork", tailLen = 0.21, tailFan = 0.8, notch = 0.45, pec = 0.15, pelvic = 0.09, eye = 0.03,
        },
        // a perch: a spiny fin and a soft one behind it
        ["perch"] = new Build
        {
            back = L(0.185, 0.36, 0.62, 1.0, 0.03), belly = L(0.15, 0.4, 0.6, 1.0, 0.03), wide = L(0.075, 0.33, 0.6, 1.0, 0.012),
            dorsal = new[] { new Fin(0.27, 0.56, 0.12, 0.3, 0.9, 0.45, 1), new Fin(0.6, 0.8, 0.09, 0.3, 0.9, 0.6) }, anal = new[] { new Fin(0.6, 0.8, 0.07, 0.3, 0.9, 0.6, 0.3) },
            tail = "fork", tailLen = 0.19, tailFan = 0.75, notch = 0.6, pec = 0.13, pelvic = 0.09, eye = 0.03,
        },
        // a moonfish: nearly round and very thin, its fins trailing long points
        ["disc"] = new Build
        {
            back = L(0.3, 0.46, 0.55, 0.85, 0.024), belly = L(0.3, 0.46, 0.55, 0.85, 0.024), wide = L(0.05, 0.36, 0.6, 1.0, 0.01),
            dorsal = new[] { new Fin(0.42, 0.92, 0.2, 0.12, 2.6, 1.1) }, anal = new[] { new Fin(0.42, 0.92, 0.2, 0.12, 2.6, 1.1) },
            tail = "moon", tailLen = 0.2, tailFan = 0.9, notch = 0.35, pec = 0.12, pelvic = 0.05, eyeU = 0.14, eye = 0.032,
        },
        // a darter: a long thin fish with a pointed nose
        ["dart"] = new Build
        {
            back = L(0.09, 0.4, 0.85, 1.0, 0.018), belly = L(0.085, 0.42, 0.85, 1.0, 0.018), wide = L(0.052, 0.38, 0.8, 1.0, 0.01),
            dorsal = new[] { new Fin(0.52, 0.78, 0.08, 0.25, 0.9, 0.8) }, anal = new[] { new Fin(0.56, 0.8, 0.07, 0.25, 0.9, 0.8) },
            tail = "fork", tailLen = 0.2, tailFan = 0.62, notch = 0.25, pec = 0.09, pelvic = 0.05, eyeU = 0.15, eye = 0.024,
        },
        // a snapper: a big sloping head, one long fin spiny in front
        ["snapper"] = new Build
        {
            back = L(0.205, 0.32, 0.72, 0.95, 0.034), belly = L(0.165, 0.38, 0.6, 1.0, 0.034), wide = L(0.08, 0.3, 0.6, 1.0, 0.012),
            dorsal = new[] { new Fin(0.28, 0.82, 0.1, 0.2, 0.45, 0.5, 0.6) }, anal = new[] { new Fin(0.6, 0.82, 0.07, 0.3, 0.8, 0.6, 0.3) },
            tail = "fork", tailLen = 0.2, tailFan = 0.8, notch = 0.62, pec = 0.15, pelvic = 0.1, eyeU = 0.13, eye = 0.03,
        },
        // a mullet: round as a log, blunt at the nose, two small fins on its back
        ["mullet"] = new Build
        {
            back = L(0.125, 0.34, 0.5, 0.9, 0.03), belly = L(0.125, 0.36, 0.5, 0.9, 0.03), wide = L(0.088, 0.3, 0.5, 0.9, 0.012),
            dorsal = new[] { new Fin(0.36, 0.48, 0.075, 0.3, 1.1, 0.5, 1), new Fin(0.64, 0.76, 0.065, 0.3, 1.1, 0.6) }, anal = new[] { new Fin(0.64, 0.77, 0.06, 0.3, 1.1, 0.6) },
            tail = "fork", tailLen = 0.18, tailFan = 0.8, notch = 0.55, pec = 0.11, pelvic = 0.07, eyeU = 0.1,
        },
        // a clownfish: stubby, every fin rounded
        ["clown"] = new Build
        {
            back = L(0.185, 0.42, 0.55, 0.8, 0.04), belly = L(0.175, 0.42, 0.55, 0.8, 0.04), wide = L(0.085, 0.36, 0.55, 0.85, 0.014),
            dorsal = new[] { new Fin(0.26, 0.56, 0.085, 0.45, 0.6, 0.3, 0.6), new Fin(0.56, 0.86, 0.1, 0.5, 0.55, 0.4) }, anal = new[] { new Fin(0.58, 0.86, 0.09, 0.5, 0.55, 0.4) },
            tail = "round", tailLen = 0.17, tailFan = 0.85, pec = 0.14, pelvic = 0.1, eyeU = 0.13, eye = 0.03,
        },
        // a tang: a tall oval, its fins running the whole length of it
        ["tang"] = new Build
        {
            back = L(0.265, 0.45, 0.6, 0.85, 0.028), belly = L(0.255, 0.45, 0.6, 0.85, 0.028), wide = L(0.05, 0.36, 0.6, 1.0, 0.01),
            dorsal = new[] { new Fin(0.22, 0.95, 0.075, 0.5, 0.3, 0.5) }, anal = new[] { new Fin(0.4, 0.95, 0.07, 0.5, 0.3, 0.5) },
            tail = "square", tailLen = 0.17, tailFan = 0.6, pec = 0.13, pelvic = 0.06, eyeU = 0.15, eye = 0.028,
        },
        // a wrasse: long, with one low fin along all of its back and a rounded tail
        ["wrasse"] = new Build
        {
            back = L(0.125, 0.36, 0.6, 0.85, 0.04), belly = L(0.12, 0.38, 0.6, 0.85, 0.04), wide = L(0.068, 0.33, 0.6, 0.9, 0.013),
            dorsal = new[] { new Fin(0.28, 0.9, 0.065, 0.3, 0.3, 0.5, 0.4) }, anal = new[] { new Fin(0.55, 0.9, 0.05, 0.3, 0.35, 0.5) },
            tail = "round", tailLen = 0.16, tailFan = 0.7, pec = 0.11, pelvic = 0.07,
        },
        // the golden fish: plump, with a tall fin and a long veil of a tail
        ["fancy"] = new Build
        {
            back = L(0.22, 0.42, 0.55, 0.9, 0.034), belly = L(0.235, 0.44, 0.52, 0.85, 0.034), wide = L(0.115, 0.4, 0.55, 0.9, 0.014),
            dorsal = new[] { new Fin(0.3, 0.8, 0.17, 0.3, 0.7, 0.75) }, anal = new[] { new Fin(0.62, 0.84, 0.11, 0.3, 0.8, 0.9) },
            tail = "veil", tailLen = 0.4, tailFan = 0.85, notch = 0.55, pec = 0.16, pelvic = 0.14, eye = 0.032,
        },
        // the Old One: a heavy old grouper with a big head and a thick tail
        ["grouper"] = new Build
        {
            back = L(0.2, 0.34, 0.6, 0.85, 0.05), belly = L(0.19, 0.36, 0.5, 0.85, 0.05), wide = L(0.115, 0.3, 0.5, 0.9, 0.018),
            dorsal = new[] { new Fin(0.3, 0.62, 0.085, 0.35, 0.8, 0.4, 1), new Fin(0.62, 0.86, 0.095, 0.4, 0.6, 0.5) }, anal = new[] { new Fin(0.64, 0.86, 0.08, 0.4, 0.6, 0.5) },
            tail = "round", tailLen = 0.18, tailFan = 0.8, pec = 0.16, pelvic = 0.1, eyeU = 0.14, eye = 0.026,
        },
    };

    private static readonly double[] ROWS = { 0, 0.5, 0.86, 1 };

    /// <summary>a fixed number in 0..1 for a pair of whole numbers, for speckles and blotches that come out the same every time</summary>
    private static double hash(int a, int b)
    {
        double v = Math.Sin(a * 127.1 + b * 311.7) * 43758.5453;
        return v - Math.Floor(v);
    }

    /// <summary>
    /// A fin as a thin sheet: `cols` rays, each from its root out to its edge. The colour runs from `root` to `edge` with
    /// every other ray a little darker, so the rays show, and `rim` (if any) is the colour of the outermost edge.
    /// </summary>
    private static THREE.BufferGeometry sheet(int cols, Func<int, double, (double x, double y, double z)> at, THREE.Color root, THREE.Color edge, THREE.Color rim)
    {
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var c = new THREE.Color();
        int rows = ROWS.Length;
        for (int k = 0; k <= cols; k++)
        {
            for (int r = 0; r < rows; r++)
            {
                var (x, y, z) = at(k, ROWS[r]);
                pos.Add(x);
                pos.Add(y);
                pos.Add(z);
                c.copy(root).lerp(edge, Math.Pow(ROWS[r], 0.8));
                if (r > 0 && k % 2 == 1) c.multiplyScalar(0.86);
                if (r == rows - 1 && rim != null) c.copy(rim);
                col.Add(c.r);
                col.Add(c.g);
                col.Add(c.b);
            }
        }
        for (int k = 0; k < cols; k++)
        {
            for (int r = 0; r < rows - 1; r++)
            {
                int a = k * rows + r, b = a + rows;
                idx.Add(a);
                idx.Add(b);
                idx.Add(a + 1);
                idx.Add(a + 1);
                idx.Add(b);
                idx.Add(b + 1);
            }
        }
        return SeaModels.mesh(pos, col, idx);
    }

    /// <summary>A fan of rays from a short upright root at the origin, reaching toward -z: a tail, or a paired fin before it is set in place.</summary>
    internal static THREE.BufferGeometry fan(int cols, double spread, double rootHalf, Func<double, double> length, double ruffle, THREE.Color root, THREE.Color edge, THREE.Color rim) =>
        sheet(cols, (k, t) =>
        {
            double f = (double)k / cols * 2 - 1, th = f * spread, len = length(f) * t;
            return (Math.Sin(th * 5 + t * 2) * ruffle * t, f * rootHalf + Math.Sin(th) * len, -Math.Cos(th) * len);
        }, root, edge, rim);

    /// <summary>
    /// One kind of fish in these colours: its body and, as its own piece, its tail. `pattern` is its marking (1 pale bands,
    /// 2 a stripe along the flank, 3 a tail-coloured rear); `shape` picks its build (see BUILDS). With `detail` off it is
    /// built from fewer points, for the schools seen from far off.
    /// </summary>
    public static (THREE.BufferGeometry body, THREE.BufferGeometry tail) build(int top, int belly, int accent, int pattern, string shape = null, bool detail = true)
    {
        if (shape == null || !BUILDS.ContainsKey(shape)) shape = "classic";
        var b = BUILDS[shape];
        var cTop = new THREE.Color(top);
        var cBelly = new THREE.Color(belly);
        var cAcc = new THREE.Color(accent);
        var white = new THREE.Color(0xf6f6f2);
        var black = new THREE.Color(0x15161a);
        var cDark = cTop.clone().multiplyScalar(0.55);
        var cShine = cBelly.clone().lerp(white, 0.5);
        double zAt(double u) => 0.5 - u * 0.92;

        // ---- the body
        int along = detail ? 30 : 18, around = detail ? 20 : 12;
        int gill = (int)Math.Round(0.25 * along);
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var c = new THREE.Color();
        for (int i = 0; i <= along; i++)
        {
            double u = (double)i / along;
            double hb = b.back.at(u), hl = b.belly.at(u), w = b.wide.at(u);
            for (int j = 0; j < around; j++)
            {
                // the points of a ring crowd toward the flanks, where the markings are
                double psi = (double)j / around * Math.PI * 2, phi = psi - 0.3 * Math.Sin(2 * psi);
                double sy = Math.Sin(phi);
                pos.Add(Math.Cos(phi) * w);
                pos.Add(sy * (sy > 0 ? hb : hl));
                pos.Add(zAt(u));

                // countershaded: the back's colour above, the belly's below, a darker ridge along the top and a line of
                // shine along the flank
                c.copy(cBelly).lerp(cTop, SeaModels.smooth(-0.3, 0.5, sy));
                c.lerp(cDark, 0.4 * SeaModels.smooth(0.7, 1, sy));
                c.lerp(cShine, 0.35 * Math.Max(0, 1 - Math.Abs(sy + 0.12) / 0.2) * SeaModels.smooth(0.15, 0.3, u));
                mark(shape, pattern, u, sy, i, j, along, c, cTop, cAcc, cDark, white, black);
                // scales, behind the head
                if (detail && u > 0.27 && u < 0.94) c.multiplyScalar(((i + j) & 1) == 0 ? 1.04 : 0.96);
                // the edge of the gill cover, and the mouth
                if (i == gill && Math.Abs(sy) < 0.8) c.multiplyScalar(0.78);
                if (u < 0.05 && sy < 0.1 && sy > -0.6) c.lerp(black, shape == "grouper" ? 0.75 : 0.5);
                col.Add(c.r);
                col.Add(c.g);
                col.Add(c.b);
            }
        }
        for (int i = 0; i < along; i++)
        {
            for (int j = 0; j < around; j++)
            {
                int a0 = i * around + j, b0 = i * around + (j + 1) % around;
                idx.Add(a0);
                idx.Add(a0 + around);
                idx.Add(b0);
                idx.Add(b0);
                idx.Add(a0 + around);
                idx.Add(b0 + around);
            }
        }
        // closed at the tail's root
        int centre = pos.Count / 3;
        pos.Add(0); pos.Add(0); pos.Add(zAt(1));
        c.copy(cTop).lerp(cBelly, 0.5);
        col.Add(c.r); col.Add(c.g); col.Add(c.b);
        for (int j = 0; j < around; j++)
        {
            idx.Add(along * around + j);
            idx.Add(centre);
            idx.Add(along * around + (j + 1) % around);
        }
        var parts = new List<THREE.BufferGeometry> { SeaModels.mesh(pos, col, idx) };

        // ---- the fins: the colours of each kind's
        THREE.Color finRoot, finEdge, finRim = null, tailRoot, tailEdge, tailRim = null;
        finRoot = cAcc.clone().lerp(cTop, 0.35).multiplyScalar(0.85);
        finEdge = cAcc.clone().lerp(white, 0.3);
        tailRoot = cAcc.clone().multiplyScalar(0.8);
        tailEdge = cAcc.clone().lerp(white, 0.3);
        if (shape == "clown")
        {
            finRoot = tailRoot = cTop.clone();
            finEdge = tailEdge = cTop.clone().lerp(white, 0.15);
            finRim = tailRim = black;
        }
        else if (shape == "tang")
        {
            finRoot = cTop.clone().multiplyScalar(0.8);
            finEdge = cTop.clone().lerp(white, 0.2);
            finRim = new THREE.Color(0x14224a);
            tailRim = new THREE.Color(0x14224a);
        }
        else if (shape == "fancy")
        {
            finEdge = tailEdge = cAcc.clone().lerp(new THREE.Color(0xfff3c4), 0.6);
            finRim = tailRim = new THREE.Color(0xfff6d8);
        }
        else if (shape == "disc") finRim = tailRim = cAcc.clone().lerp(white, 0.6);

        // the fins along the back and under the belly follow the body's curve; the front of a spiny one is jagged
        void ridge(Fin f, bool under)
        {
            int cols = Math.Max(3, (int)Math.Round((f.u1 - f.u0) * (detail ? 26 : 14)));
            parts.Add(sheet(cols, (k, t) =>
            {
                double s = (double)k / cols, u = f.u0 + (f.u1 - f.u0) * s;
                double h = s < f.pk
                    ? f.h * Math.Pow(Math.Sin(Math.PI / 2 * s / f.pk), 0.7)
                    : f.h * Math.Pow(Math.Max(0, Math.Cos(Math.PI / 2 * (s - f.pk) / (1 - f.pk))), f.full);
                if (s < f.spiny && k % 2 == 1) h *= 0.74;
                double rootY = (under ? b.belly.at(u) : b.back.at(u)) * 0.86;
                double y = rootY + h * t;
                return (0, under ? -y : y, zAt(u) - f.sweep * h * t);
            }, finRoot, finEdge, finRim));
        }
        foreach (var f in b.dorsal) ridge(f, false);
        foreach (var f in b.anal) ridge(f, true);

        foreach (var side in new[] { -1, 1 })
        {
            // the pectoral fin: a rounded paddle on the flank behind the gill, held out and back
            const double pu = 0.3;
            var pec = fan(detail ? 6 : 4, 0.6, 0.012, f => b.pec * (1 - 0.3 * f * f), 0, finRoot, finEdge, finRim);
            pec.rotateX(-0.35);
            pec.rotateZ(side * 0.5);
            pec.rotateY(-side * 0.65);
            pec.translate(side * b.wide.at(pu) * 0.94, -b.belly.at(pu) * 0.28, zAt(pu));
            parts.Add(pec);
            // the pelvic fin under the belly, pointing down and back
            const double vu = 0.42;
            var pel = fan(detail ? 4 : 3, 0.4, 0.008, f => b.pelvic * (1 - 0.25 * (f + 1) / 2), 0, finRoot, finEdge, finRim);
            pel.rotateX(-0.7);
            pel.rotateZ(side * 0.4);
            pel.translate(side * b.wide.at(vu) * 0.3, -b.belly.at(vu) * 0.9, zAt(vu));
            parts.Add(pel);

            // the eye: a pale ring, a dark pupil and a speck of light
            double ez = zAt(b.eyeU), ex = b.wide.at(b.eyeU), ey = b.back.at(b.eyeU) * 0.3, er = b.eye;
            var ring = SeaModels.paint(new THREE.SphereGeometry(er, detail ? 10 : 6, detail ? 8 : 5), shape == "fancy" ? new THREE.Color(0xfff0b8) : white);
            ring.scale(0.5, 1, 1);
            ring.translate(side * (ex - er * 0.12), ey, ez);
            parts.Add(ring);
            var pupil = SeaModels.paint(new THREE.SphereGeometry(er * 0.62, detail ? 8 : 5, detail ? 6 : 4), black);
            pupil.scale(0.5, 1, 1);
            pupil.translate(side * (ex + er * 0.18), ey, ez + er * 0.06);
            parts.Add(pupil);
            if (!detail) continue;
            var glint = SeaModels.paint(new THREE.SphereGeometry(er * 0.2, 5, 4), new THREE.Color(0xffffff));
            glint.translate(side * (ex + er * 0.46), ey + er * 0.28, ez + er * 0.24);
            parts.Add(glint);
        }

        // ---- the tail, in its own space: its root at the origin, reaching back
        Func<double, double> len = b.tail switch
        {
            "moon" => f => b.tailLen * (b.notch + (1 - b.notch) * Math.Pow(Math.Abs(f), 2.4)),
            "round" => f => b.tailLen * (1 - 0.28 * f * f),
            "square" => f => b.tailLen * (0.92 + 0.08 * Math.Abs(f)) / Math.Cos(f * b.tailFan * 0.75),
            "veil" => f => b.tailLen * (b.notch + (1 - b.notch) * Math.Pow(Math.Abs(f), 1.2)) * (1 + 0.06 * Math.Sin(f * 11)),
            _ => f => b.tailLen * (b.notch + (1 - b.notch) * Math.Pow(Math.Abs(f), 1.4)) * (1 - 0.1 * Math.Pow(Math.Abs(f), 6)),
        };
        var tail = fan(detail ? 12 : 8, b.tailFan, b.back.stalk * 0.9, len, b.tail == "veil" ? 0.035 : 0, tailRoot, tailEdge, tailRim);
        return (THREE.BufferGeometryUtils.mergeGeometries(parts, false), tail);
    }

    /// <summary>The markings of a kind, laid over its colours at a point of the body: `u` along it, `sy` from the belly (-1) to the back (1).</summary>
    private static void mark(string shape, int pattern, double u, double sy, int i, int j, int along, THREE.Color c,
        THREE.Color cTop, THREE.Color cAcc, THREE.Color cDark, THREE.Color white, THREE.Color black)
    {
        double flank = Math.Max(0, 1 - Math.Abs(sy - 0.05) / 0.22);
        switch (shape)
        {
            case "clown":
            {
                // three white bands, each edged with black
                double[] mid = { 0.2, 0.52, 0.9 }, half = { 0.045, 0.06, 0.04 };
                for (int k = 0; k < 3; k++)
                {
                    double d = Math.Abs(u - mid[k] - (k == 1 ? 0.03 * (1 - sy * sy) : 0));
                    if (d < half[k]) c.copy(white);
                    else if (d < half[k] + 0.04) c.copy(black);
                }
                return;
            }
            case "tang":
            {
                // the dark mark along the upper flank that hooks down before the tail, and the tail's colour behind it
                bool bar = u > 0.2 && u < 0.9 && sy > 0.25 && sy < 0.72;
                bool hook = u > 0.7 && u < 0.9 && sy > -0.2 && sy <= 0.25;
                if (bar || hook) c.set(0x14224a);
                c.lerp(cAcc, SeaModels.smooth(0.9, 0.98, u) * (sy > -0.5 && sy < 0.5 ? 1 : 0));
                return;
            }
            case "torpedo":
                // wavy dark bars over the back, and a thin line along the flank
                if (sy > 0.25 && u > 0.14 && u < 0.92 && (i + (sy > 0.7 ? 1 : 0)) % 2 == 0) c.lerp(cDark, 0.75);
                c.lerp(cAcc, 0.5 * flank);
                return;
            case "perch":
                // dark bars down the flank, fading toward the belly
                if (u > 0.2 && u < 0.9 && i % 4 == 1) c.lerp(cDark, 0.6 * SeaModels.smooth(-0.4, 0.4, sy));
                break;
            case "wrasse":
                // two stripes from the eye to the tail
                c.lerp(cAcc, 0.85 * Math.Max(0, 1 - Math.Abs(sy - 0.36) / 0.16));
                c.lerp(cAcc, 0.85 * Math.Max(0, 1 - Math.Abs(sy + 0.16) / 0.14));
                return;
            case "slim":
                // a row of dark spots along the flank
                if (i % 3 == 1 && u > 0.25 && u < 0.85) c.lerp(cDark, 0.7 * Math.Max(0, 1 - Math.Abs(sy - 0.3) / 0.14));
                break;
            case "dart":
                // one bright line from nose to tail
                c.lerp(cAcc.clone().lerp(white, 0.35), 0.9 * Math.Max(0, 1 - Math.Abs(sy - 0.14) / 0.14));
                return;
            case "mullet":
                // thin dark lines along the scales
                c.lerp(cDark, 0.3 * Math.Max(0, 1 - Math.Abs(sy - 0.34) / 0.1));
                c.lerp(cDark, 0.25 * Math.Max(0, 1 - Math.Abs(sy - 0.05) / 0.1));
                c.lerp(cAcc, 0.3 * SeaModels.smooth(0.0, 0.2, u) * SeaModels.smooth(0.35, 0.15, u) * (sy > -0.2 ? 1 : 0));
                return;
            case "deep":
                // a dark spot on the shoulder
                if (Math.Abs(u - 0.31) < 0.04 && sy > 0.2 && sy < 0.5) c.lerp(cDark, 0.75);
                break;
            case "disc":
                // faint bars, and pale spots like craters
                if (i % 3 == 0 && u > 0.2 && u < 0.9) c.lerp(cDark, 0.22 * SeaModels.smooth(-0.6, 0.3, sy));
                if (hash(i, j) > 0.86 && u > 0.2 && u < 0.9) c.lerp(white, 0.55);
                break;
            case "grouper":
                // old and blotched
                if (u > 0.12 && hash(i / 2, j / 2) > 0.55) c.lerp(cAcc, 0.55);
                if (hash(i, j) > 0.9) c.lerp(white, 0.25);
                c.lerp(cAcc, 0.4 * flank);
                return;
            case "fancy":
                // a redder cap on the head
                c.lerp(new THREE.Color(0xff7a1e), 0.6 * SeaModels.smooth(0.3, 0.12, u) * SeaModels.smooth(0.1, 0.5, sy));
                break;
        }
        if (pattern == 1 && ((u > 0.2 && u < 0.3) || (u > 0.5 && u < 0.6))) c.copy(white);
        else if (pattern == 2) c.lerp(cAcc, 0.8 * flank);
        else if (pattern == 3) c.lerp(cAcc, SeaModels.smooth(0.6, 0.76, u));
    }
}
