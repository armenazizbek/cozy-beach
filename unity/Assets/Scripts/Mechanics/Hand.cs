using System;
using System.Collections.Generic;
using System.Linq;

// Port of src/mechanics/Hand.ts

public static class Hand
{
    /// <summary>How far the middle of a finger sits from the centre of whatever the hand holds.</summary>
    public static double gripRadius(double r) => Math.Max(r, 0.012) + 0.0095;

    /// <summary>Where the wrist sits in the hand's own space. With `slant` it moves back along the rod, in line with a handle held like a handshake.</summary>
    public static THREE.Vector3 wristAt(double r, double slant)
    {
        double R = gripRadius(r);
        return slant > 0 ? new THREE.Vector3(-slant, R * 0.35, -R * 0.1) : new THREE.Vector3(0, R * 0.3, -(R + 0.03));
    }

    // ---------------------------------------------------------------- the forearm

    /// <summary>How thick the arm is at the wrist (its radius).</summary>
    public const double WRIST_R = 0.026;
    /// <summary>How much the forearm fills out behind the wrist, and over what length it does most of it.</summary>
    private const double ARM_SWELL = 0.014, ARM_EASE = 0.1;
    /// <summary>
    /// A hand made for a fixed arm ends in a flat cut this far up the forearm (ARM_CUT), and the rest of the arm, a plain
    /// turned tube of the same thickness, starts a little before it (ARM_JOIN): the two lie on one another there, so no
    /// seam shows between the hand and the arm.
    /// </summary>
    public const double ARM_JOIN = 0.07, ARM_CUT = 0.09;
    /// <summary>A hand whose arm swings about the wrist keeps only this much forearm, with a rounded end.</summary>
    public const double ARM_STUB = 0.035;

    /// <summary>The forearm's radius `t` metres up from the wrist: slim at the wrist, filling out toward the elbow.</summary>
    public static double armRadius(double t) => WRIST_R + ARM_SWELL * (1 - Math.Exp(-Math.Max(0, t) / ARM_EASE));

    /// <summary>The start of the forearm, as a shape: from the wrist along a unit direction, to a rounded end (`end` &gt; 0) or on without one.</summary>
    private struct Arm
    {
        public double wx, wy, wz, ex, ey, ez, end;
    }

    private static Arm armFrom(THREE.Vector3 wrist, THREE.Vector3 toElbow, bool cut) =>
        new Arm { wx = wrist.x, wy = wrist.y, wz = wrist.z, ex = toElbow.x, ey = toElbow.y, ez = toElbow.z, end = cut ? 0 : ARM_STUB };

    /// <summary>How far up the arm a point is, from the wrist.</summary>
    private static double alongArm(in Arm a, double x, double y, double z) => (x - a.wx) * a.ex + (y - a.wy) * a.ey + (z - a.wz) * a.ez;

    private static double toArm(in Arm a, double x, double y, double z)
    {
        double px = x - a.wx, py = y - a.wy, pz = z - a.wz;
        double t = px * a.ex + py * a.ey + pz * a.ez;
        double far2 = px * px + py * py + pz * pz;
        if (t < 0) return Math.Sqrt(far2) - WRIST_R;
        double q = Math.Sqrt(Math.Max(0, far2 - t * t));
        if (a.end > 0 && t > a.end)
        {
            double dt = t - a.end;
            return Math.Sqrt(q * q + dt * dt) - armRadius(a.end);
        }
        // the surface leans out a little as the arm fills out, so the true distance is a shade less than the gap across
        return (q - armRadius(t)) * 0.99;
    }

    // ---------------------------------------------------------------- bones and blending

    /// <summary>A bone of the hand: a capsule that tapers from `ra` at a to `rb` at b.</summary>
    private struct Bone
    {
        public double ax, ay, az, bx, by, bz, ra, rb;
    }

    private static Bone bone(THREE.Vector3 a, THREE.Vector3 b, double ra, double rb = double.NaN) =>
        new Bone { ax = a.x, ay = a.y, az = a.z, bx = b.x, by = b.y, bz = b.z, ra = ra, rb = double.IsNaN(rb) ? ra : rb };

    /// <summary>A ball, as a bone with no length: a knuckle.</summary>
    private static Bone ball(THREE.Vector3 at, double r) => bone(at, at, r);

    /// <summary>Signed distance from a point to a bone: negative inside it.</summary>
    private static double toBone(in Bone s, double x, double y, double z)
    {
        double dx = s.bx - s.ax, dy = s.by - s.ay, dz = s.bz - s.az;
        double px = x - s.ax, py = y - s.ay, pz = z - s.az;
        double len2 = dx * dx + dy * dy + dz * dz;
        double t = len2 > 1e-14 ? Math.Min(1, Math.Max(0, (px * dx + py * dy + pz * dz) / len2)) : 0;
        double qx = px - dx * t, qy = py - dy * t, qz = pz - dz * t;
        return Math.Sqrt(qx * qx + qy * qy + qz * qz) - (s.ra + (s.rb - s.ra) * t);
    }

    /// <summary>The union of two shapes, with the crease between them filled in over a distance of about `k`.</summary>
    public static double blendShapes(double a, double b, double k)
    {
        double h = Math.Max(k - Math.Abs(a - b), 0) / k;
        return Math.Min(a, b) - h * h * k / 4;
    }

    private static double merged(List<Bone> bones, double k, double x, double y, double z)
    {
        double d = double.PositiveInfinity;
        foreach (var s in bones) d = blendShapes(d, toBone(s, x, y, z), k);
        return d;
    }

    // how much each join is filled in: between the bones of one finger and of the thumb, across the bones of the palm,
    // where the fingers and the thumb grow out of the palm, and where the palm runs into the forearm
    private const double IN_FINGER = 0.003, IN_THUMB = 0.004, IN_PALM = 0.014, FINGER_ROOT = 0.007, THUMB_ROOT = 0.006, WRIST_FILL = 0.016;
    /// <summary>
    /// Where two parts only lie against each other (neighbouring fingers, a finger tip on the palm, the thumb across a
    /// finger) the gap that narrows between them is filled to a shallow V: its bottom runs where both parts are PRESS away,
    /// and its two faces rise from there to meet each part where the other is PRESS / PRESS_LEAN away. Each part keeps its
    /// own round surface down to that V, so the groove between two fingers is one clean line, wide open enough for the
    /// mesh to follow. (Left to narrow to nothing, the gap came out ragged: closed in one cell of the mesh, open in the next.)
    /// </summary>
    private const double PRESS = 0.0014, PRESS_LEAN = 0.25;
    /// <summary>How much nearer a finger's root must be than the rest of it for a place to count as all root (or all the rest).</summary>
    private const double ROOT_ZONE = 0.003;

    /// <summary>The union of two shapes that only lie against each other, the gap filled where they are `press` apart (see PRESS; 0 leaves it bare).</summary>
    private static double pressed(double a, double b, double press)
    {
        double lo = Math.Min(a, b), hi = Math.Max(a, b);
        return Math.Min(lo, PRESS_LEAN * hi + (1 - PRESS_LEAN) * lo - press);
    }

    /// <summary>1 where `root` is the nearer of the two by ROOT_ZONE or more, 0 where `rest` is, easing between.</summary>
    private static double rootness(double root, double rest)
    {
        double w = Math.Max(0, Math.Min(1, 0.5 + (rest - root) / (2 * ROOT_ZONE)));
        return w * w * (3 - 2 * w);
    }

    /// <summary>
    /// A hand from its parts: the palm (with whatever arm it has), the fingers, and the thumb (its ball, its first bone,
    /// its last). Each finger is one smooth piece. Its root (the knuckle and the first bone after it) grows out of the palm
    /// with a soft join; everything else only lies against what it touches: finger against finger, a tip closed right
    /// round a thin pole against the palm, the thumb across the fingers. The thumb grows out of the palm and the fingers'
    /// roots the same way. With `press` 0 the gaps between parts that lie against each other are left bare, which is the
    /// shape the mesh's lines are drawn from: how deep under the fill a place is tells how near it is to such a line.
    /// </summary>
    private static double joinHand(double body, List<List<Bone>> digits, List<Bone> thumb, double x, double y, double z, double press = PRESS)
    {
        double fingers = double.PositiveInfinity, roots = double.PositiveInfinity, rests = double.PositiveInfinity;
        foreach (var d in digits)
        {
            double root = blendShapes(toBone(d[0], x, y, z), toBone(d[1], x, y, z), IN_FINGER);
            double rest = blendShapes(toBone(d[2], x, y, z), toBone(d[3], x, y, z), IN_FINGER);
            fingers = pressed(fingers, blendShapes(root, rest, IN_FINGER), press);
            roots = Math.Min(roots, root);
            rests = Math.Min(rests, rest);
        }
        double w = rootness(roots, rests);
        double hand = w * blendShapes(body, fingers, FINGER_ROOT) + (1 - w) * pressed(body, fingers, press);
        double tRoot = blendShapes(toBone(thumb[0], x, y, z), toBone(thumb[1], x, y, z), IN_THUMB), tTip = toBone(thumb[2], x, y, z);
        double whole = blendShapes(tRoot, tTip, IN_THUMB);
        double wt = rootness(tRoot, tTip) * rootness(Math.Min(body, roots), rests);
        return wt * blendShapes(hand, whole, THUMB_ROOT) + (1 - wt) * pressed(hand, whole, press);
    }

    /// <summary>The whole hand from its parts: the fingers, the palm with the start of the forearm, and the thumb.</summary>
    private static double handShape(List<List<Bone>> digits, List<Bone> palm, List<Bone> thumb, in Arm arm, bool cut, double x, double y, double z, double press = PRESS)
    {
        double body = blendShapes(merged(palm, IN_PALM, x, y, z), toArm(arm, x, y, z), WRIST_FILL);
        double hand = joinHand(body, digits, thumb, x, y, z, press);
        return cut ? Math.Max(hand, alongArm(arm, x, y, z) - ARM_CUT) : hand;
    }

    /// <summary>The box a hand is meshed in: round all of its bones and the start of its forearm.</summary>
    private static THREE.Box3 boundsOf(IEnumerable<Bone> bones, in Arm arm, bool cut)
    {
        var box = new THREE.Box3();
        foreach (var s in bones)
        {
            box.expandByPoint(new THREE.Vector3(s.ax, s.ay, s.az));
            box.expandByPoint(new THREE.Vector3(s.bx, s.by, s.bz));
        }
        double far = cut ? ARM_CUT + 0.004 : ARM_STUB + 0.01;
        box.expandByPoint(new THREE.Vector3(arm.wx, arm.wy, arm.wz));
        box.expandByPoint(new THREE.Vector3(arm.wx + arm.ex * far, arm.wy + arm.ey * far, arm.wz + arm.ez * far));
        box.expandByScalar(0.04);
        return box;
    }

    // ---------------------------------------------------------------- meshing

    /// <summary>
    /// Turns a distance function into one closed mesh (surface nets), with normals taken from the function so it shades
    /// perfectly smooth. With `crease` the mesh is finished as skin: every vertex is put on the surface itself, and where
    /// two faces of it meet, on the line they meet in, so a crease runs true (it wobbled from cell to cell); and it gets
    /// vertex colours, white in the open and shading toward `crease` wherever the surface is hemmed in by more of itself
    /// (round the root of the thumb, in the bend of a knuckle, under fingers closed on the palm) and along the lines
    /// where two parts lie against each other, which `bare` tells: the same shape with the gaps between such parts left
    /// unfilled. That is what lets the parts of a hand be told apart in flat light. The material must use vertex colours
    /// to show it.
    /// </summary>
    public static THREE.BufferGeometry solidSurface(Func<double, double, double, double> f, THREE.Vector3 lo, THREE.Vector3 hi, double step, THREE.Color crease = null,
        Func<double, double, double, double> bare = null)
    {
        int nx = (int)Math.Ceiling((hi.x - lo.x) / step) + 1;
        int ny = (int)Math.Ceiling((hi.y - lo.y) / step) + 1;
        int nz = (int)Math.Ceiling((hi.z - lo.z) / step) + 1;
        int at(int i, int j, int k) => i + nx * (j + ny * k);
        var field = new float[nx * ny * nz];
        // blocks that a coarse sample shows are nowhere near the surface are filled in without asking the function about every point
        const int B = 4;
        double reach = Math.Sqrt(3) * B * step / 2 + 0.01;
        // the slabs of blocks along z are filled at the same time on the CPU's cores: each writes only its own samples, and the
        // function is plain arithmetic over shapes that do not change, so the result is exactly what one thread made (the
        // hands on every tool are made this way, and were the longest part of loading)
        double lx = lo.x, ly = lo.y, lz = lo.z;
        System.Threading.Tasks.Parallel.For(0, (nz + B - 1) / B, slab =>
        {
            int bk = slab * B;
            for (int bj = 0; bj < ny; bj += B)
            for (int bi = 0; bi < nx; bi += B)
            {
                double mid = f(lx + (bi + B / 2.0) * step, ly + (bj + B / 2.0) * step, lz + (bk + B / 2.0) * step);
                bool far = Math.Abs(mid) > reach;
                for (int k = bk; k < Math.Min(nz, bk + B); k++)
                for (int j = bj; j < Math.Min(ny, bj + B); j++)
                for (int i = bi; i < Math.Min(nx, bi + B); i++)
                    field[i + nx * (j + ny * k)] = (float)(far ? mid : f(lx + i * step, ly + j * step, lz + k * step));
            }
        });
        // one vertex in every cell the surface passes through, at the average of where it crosses the cell's edges
        var cell = new int[field.Length];
        for (int i = 0; i < cell.Length; i++) cell[i] = -1;
        var pos = new List<double>();
        var corner = new float[8];
        var bits = new[] { 1, 2, 4 };
        // a skin mesh also keeps, for every vertex, its cell and the grid edges the surface crosses there (each edge once,
        // however many cells share it): its vertices are put where the surface's own planes meet (see below)
        bool skin = crease != null;
        var home = skin ? new List<int>() : null;
        var edges = skin ? new List<int>() : null;
        var edgeIx = skin ? new Dictionary<int, int>() : null;
        var edgeOf = skin ? new List<int>() : null;
        var edgeFrom = skin ? new List<int>() : null;
        for (int k = 0; k < nz - 1; k++)
        for (int j = 0; j < ny - 1; j++)
        for (int i = 0; i < nx - 1; i++)
        {
            int inside = 0;
            for (int c = 0; c < 8; c++)
            {
                corner[c] = field[at(i + (c & 1), j + ((c >> 1) & 1), k + ((c >> 2) & 1))];
                if (corner[c] < 0) inside++;
            }
            if (inside == 0 || inside == 8) continue;
            if (skin) { home.Add(at(i, j, k)); edgeFrom.Add(edgeOf.Count); }
            double sx = 0, sy = 0, sz = 0;
            int n = 0;
            for (int c = 0; c < 8; c++)
            {
                foreach (var bit in bits)
                {
                    if ((c & bit) != 0 || (corner[c] < 0) == (corner[c | bit] < 0)) continue;
                    if (skin)
                    {
                        int id = 3 * at(i + (c & 1), j + ((c >> 1) & 1), k + ((c >> 2) & 1)) + (bit == 1 ? 0 : bit == 2 ? 1 : 2);
                        if (!edgeIx.TryGetValue(id, out int ei)) { ei = edges.Count; edgeIx[id] = ei; edges.Add(id); }
                        edgeOf.Add(ei);
                    }
                    double t = corner[c] / (corner[c] - corner[c | bit]);
                    sx += (c & 1) + (bit == 1 ? t : 0);
                    sy += ((c >> 1) & 1) + (bit == 2 ? t : 0);
                    sz += ((c >> 2) & 1) + (bit == 4 ? t : 0);
                    n++;
                }
            }
            cell[at(i, j, k)] = pos.Count / 3;
            pos.Add(lo.x + (i + sx / n) * step);
            pos.Add(lo.y + (j + sy / n) * step);
            pos.Add(lo.z + (k + sz / n) * step);
        }
        // one quad across every grid edge the surface crosses, joining the four cells around it
        var idx = new List<int>();
        void quad(bool ins, int a, int b, int c, int d)
        {
            if (ins) { idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(a); idx.Add(c); idx.Add(d); }
            else { idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(a); idx.Add(d); idx.Add(c); }
        }
        for (int k = 1; k < nz - 1; k++)
        for (int j = 1; j < ny - 1; j++)
        for (int i = 1; i < nx - 1; i++)
        {
            bool v = field[at(i, j, k)] < 0;
            if (v != field[at(i + 1, j, k)] < 0) quad(v, cell[at(i, j - 1, k - 1)], cell[at(i, j, k - 1)], cell[at(i, j, k)], cell[at(i, j - 1, k)]);
            if (v != field[at(i, j + 1, k)] < 0) quad(v, cell[at(i - 1, j, k - 1)], cell[at(i - 1, j, k)], cell[at(i, j, k)], cell[at(i, j, k - 1)]);
            if (v != field[at(i, j, k + 1)] < 0) quad(v, cell[at(i - 1, j - 1, k)], cell[at(i, j - 1, k)], cell[at(i, j, k)], cell[at(i - 1, j, k)]);
        }
        var P = pos.ToArray();
        var nor = new float[P.Length];
        float[] col = crease != null ? new float[P.Length] : null;
        double cr = crease?.r ?? 1, cg = crease?.g ?? 1, cb = crease?.b ?? 1;
        const double e = 0.001;
        // a skin mesh: at every crossing, the plane the surface lies in there (a point of the surface and which way it faces)
        double[] plane = null;
        int[] EO = null, EF = null, HOME = null;
        if (skin)
        {
            var E = edges.ToArray();
            plane = new double[E.Length * 6];
            EO = edgeOf.ToArray();
            edgeFrom.Add(EO.Length);
            EF = edgeFrom.ToArray();
            HOME = home.ToArray();
            int sxy = nx * ny;
            System.Threading.Tasks.Parallel.For(0, E.Length, ei =>
            {
                int axis = E[ei] % 3, pt = E[ei] / 3;
                double ax = lx + pt % nx * step, ay = ly + pt / nx % ny * step, az = lz + pt / sxy * step;
                double dx = axis == 0 ? step : 0, dy = axis == 1 ? step : 0, dz = axis == 2 ? step : 0;
                double va = field[pt], vb = field[pt + (axis == 0 ? 1 : axis == 1 ? nx : sxy)];
                // where along the edge: a straight-line guess from the samples at its ends, then one closer look
                double ta = 0, tb = 1, t = va / (va - vb);
                double vt = f(ax + dx * t, ay + dy * t, az + dz * t);
                if ((vt < 0) == (va < 0)) { ta = t; va = vt; } else { tb = t; vb = vt; }
                t = ta + (tb - ta) * va / (va - vb);
                double x = ax + dx * t, y = ay + dy * t, z = az + dz * t;
                const double h = 0.0005;
                double a = f(x + h, y - h, z - h), b = f(x - h, y - h, z + h), c = f(x - h, y + h, z - h), d = f(x + h, y + h, z + h);
                double gx = a - b - c + d, gy = -a - b + c + d, gz = -a + b - c + d;
                double len = Math.Sqrt(gx * gx + gy * gy + gz * gz);
                if (len < 1e-12) { gx = dx; gy = dy; gz = dz; len = step; }
                gx /= len; gy /= len; gz /= len;
                double off = Math.Max(-step * 0.5, Math.Min(step * 0.5, (a + b + c + d) / 4 / (len / (4 * h))));
                int o = ei * 6;
                plane[o] = x - gx * off; plane[o + 1] = y - gy * off; plane[o + 2] = z - gz * off;
                plane[o + 3] = gx; plane[o + 4] = gy; plane[o + 5] = gz;
            });
        }
        // each vertex on its own, so they are worked out on all the cores at once too
        int cols = nx, rows = ny;
        System.Threading.Tasks.Parallel.For(0, P.Length / 3, vi =>
        {
            int i = vi * 3;
            double x = P[i], y = P[i + 1], z = P[i + 2];
            bool flat = true;
            if (skin)
            {
                // where the planes of the cell's crossings meet, as nearly as they do: on a rounded place that is the
                // surface itself, and in the groove between two fingers it is the bottom of the groove, so a crease runs
                // as one clean line instead of stepping from one finger's side to the other's
                int e0 = EF[vi], e1 = EF[vi + 1], n = e1 - e0;
                double mx = 0, my = 0, mz = 0, tx = 0, ty = 0, tz = 0;
                for (int q = e0; q < e1; q++)
                {
                    int w = EO[q] * 6;
                    mx += plane[w]; my += plane[w + 1]; mz += plane[w + 2];
                    tx += plane[w + 3]; ty += plane[w + 4]; tz += plane[w + 5];
                }
                mx /= n; my /= n; mz /= n;
                // how alike the crossings face: 1 when they all face one way
                flat = Math.Sqrt(tx * tx + ty * ty + tz * tz) / n > FLAT_FACING;
                double a00 = 0, a01 = 0, a02 = 0, a11 = 0, a12 = 0, a22 = 0, r0 = 0, r1 = 0, r2 = 0;
                for (int q = e0; q < e1; q++)
                {
                    int w = EO[q] * 6;
                    double n0 = plane[w + 3], n1 = plane[w + 4], n2 = plane[w + 5];
                    double off = n0 * (plane[w] - mx) + n1 * (plane[w + 1] - my) + n2 * (plane[w + 2] - mz);
                    a00 += n0 * n0; a01 += n0 * n1; a02 += n0 * n2; a11 += n1 * n1; a12 += n1 * n2; a22 += n2 * n2;
                    r0 += n0 * off; r1 += n1 * off; r2 += n2 * off;
                }
                // the three directions the planes pin the point down along, and how firmly (the matrix turned until
                // it is diagonal); a direction they barely pin is left alone, so the point stays in the middle along it
                double v00 = 1, v01 = 0, v02 = 0, v10 = 0, v11 = 1, v12 = 0, v20 = 0, v21 = 0, v22 = 1;
                for (int sweep = 0; sweep < 6; sweep++)
                {
                    turn(ref a00, ref a11, ref a01, ref a02, ref a12, ref v00, ref v01, ref v10, ref v11, ref v20, ref v21);
                    turn(ref a00, ref a22, ref a02, ref a01, ref a12, ref v00, ref v02, ref v10, ref v12, ref v20, ref v22);
                    turn(ref a11, ref a22, ref a12, ref a01, ref a02, ref v01, ref v02, ref v11, ref v12, ref v21, ref v22);
                }
                double top = Math.Max(a00, Math.Max(a11, a22));
                double k0 = pinned(a00, top) * (v00 * r0 + v10 * r1 + v20 * r2);
                double k1 = pinned(a11, top) * (v01 * r0 + v11 * r1 + v21 * r2);
                double k2 = pinned(a22, top) * (v02 * r0 + v12 * r1 + v22 * r2);
                x = mx + v00 * k0 + v01 * k1 + v02 * k2;
                y = my + v10 * k0 + v11 * k1 + v12 * k2;
                z = mz + v20 * k0 + v21 * k1 + v22 * k2;
                // never far out of its own cell, so the mesh cannot fold over itself
                int at0 = HOME[vi];
                double cx = lx + at0 % cols * step, cy = ly + at0 / cols % rows * step, cz = lz + at0 / (cols * rows) * step;
                x = Math.Max(cx - step * OUT_OF_CELL, Math.Min(cx + step * (1 + OUT_OF_CELL), x));
                y = Math.Max(cy - step * OUT_OF_CELL, Math.Min(cy + step * (1 + OUT_OF_CELL), y));
                z = Math.Max(cz - step * OUT_OF_CELL, Math.Min(cz + step * (1 + OUT_OF_CELL), z));
            }
            double gx = 0, gy = 0, gz = 0, inv = 1;
            // four samples at the corners of a little tetrahedron give the same slope as six along the axes, and their
            // average is the distance at the middle: on a skin mesh, a step down that slope puts the vertex on the
            // surface (it is nearly there already). In a crease only a vertex that came out inside the shape is moved (out
            // to the floor of the crease): one in the open there has a side to either hand, and a step would pull it over
            // to one of them
            for (int pass = skin ? 1 : 0; pass >= 0; pass--)
            {
                double a = f(x + e, y - e, z - e), b = f(x - e, y - e, z + e), c = f(x - e, y + e, z - e), d = f(x + e, y + e, z + e);
                gx = a - b - c + d; gy = -a - b + c + d; gz = -a + b - c + d;
                double len = Math.Sqrt(gx * gx + gy * gy + gz * gz);
                inv = 1 / JS.Or(len, 1);
                if (pass == 0 || (!flat && a + b + c + d >= 0)) break;
                // how far the surface is along the slope: the distance over how fast it changes (len is 4e times that)
                double move = len > 1e-9 ? (a + b + c + d) / 4 / (len / (4 * e)) : 0;
                move = Math.Max(-step * 0.5, Math.Min(step * 0.5, move));
                x -= gx * inv * move; y -= gy * inv * move; z -= gz * inv * move;
            }
            P[i] = x; P[i + 1] = y; P[i + 2] = z;
            double nx = gx * inv, ny = gy * inv, nz = gz * inv;
            nor[i] = (float)nx;
            nor[i + 1] = (float)ny;
            nor[i + 2] = (float)nz;
            if (col == null) return;
            // how hemmed in the vertex is: out along its normal the distance to the surface should grow as fast as one
            // walks; where it lags, more of the surface is close by. Three reaches, the nearest counting most
            double shut = 0;
            for (int n = 0; n < HEM_REACH.Length; n++)
            {
                double r = HEM_REACH[n];
                shut += HEM_WEIGHT[n] * Math.Max(0, Math.Min(1, 1 - f(x + nx * r, y + ny * r, z + nz * r) / r));
            }
            double o = Math.Max(0, Math.Min(1, (shut - HEM_FROM) / (HEM_FULL - HEM_FROM)));
            o = o * o * (3 - 2 * o);
            if (bare != null)
            {
                // where two parts lie against each other the mesh is on the fill between them, and how far that is above
                // the bare shape says how near the line where they meet: the line is drawn full along its bottom
                double line = Math.Max(0, Math.Min(1, bare(x, y, z) / LINE_FULL));
                o = Math.Max(o, line * line * (3 - 2 * line));
            }
            col[i] = (float)(1 + (cr - 1) * o);
            col[i + 1] = (float)(1 + (cg - 1) * o);
            col[i + 2] = (float)(1 + (cb - 1) * o);
        });
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(P, 3));
        geo.setAttribute("normal", new THREE.BufferAttribute(nor, 3));
        if (col != null) geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
        geo.setIndex(idx);
        return geo;
    }

    /// <summary>One turn of a symmetric 3x3 matrix that brings its (p, q) entry to nothing; `r` is the row left over, v the turns so far.</summary>
    private static void turn(ref double app, ref double aqq, ref double apq, ref double arp, ref double arq,
        ref double v0p, ref double v0q, ref double v1p, ref double v1q, ref double v2p, ref double v2q)
    {
        if (Math.Abs(apq) < 1e-14) return;
        double th = (aqq - app) / (2 * apq);
        double t = (th < 0 ? -1 : 1) / (Math.Abs(th) + Math.Sqrt(th * th + 1));
        double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
        app -= t * apq; aqq += t * apq; apq = 0;
        double rp = arp, rq = arq;
        arp = c * rp - s * rq; arq = s * rp + c * rq;
        double p0 = v0p, p1 = v1p, p2 = v2p;
        v0p = c * p0 - s * v0q; v0q = s * p0 + c * v0q;
        v1p = c * p1 - s * v1q; v1q = s * p1 + c * v1q;
        v2p = c * p2 - s * v2q; v2q = s * p2 + c * v2q;
    }

    /// <summary>How far to go along a direction the planes pin down with weight `w` (the firmest is `top`): all the way, less where they barely do.</summary>
    private static double pinned(double w, double top)
    {
        if (w <= 1e-12 || top <= 1e-12) return 0;
        double u = Math.Max(0, Math.Min(1, (w / top - PIN_FROM) / (PIN_FULL - PIN_FROM)));
        return u * u * (3 - 2 * u) / w;
    }

    // a skin mesh's vertices: the crossings of a cell face one way where their unit normals add up to nearly their number;
    // a direction counts from PIN_FROM of the firmest one's weight, fully from PIN_FULL (two faces 35 degrees apart weigh
    // 0.1, 53 degrees 0.25, and the round of a finger within one cell under 0.08); and a vertex may leave its cell by
    // this share of a cell and no more, or several would gather at one point of a crease
    private const double FLAT_FACING = 0.92, PIN_FROM = 0.1, PIN_FULL = 0.25, OUT_OF_CELL = 0.1;

    // the creases of a skin mesh: how far out from the surface it is asked what is near, how much each answer counts, and
    // between which answers the shading runs from none to full (a flat or outward-rounded place answers 0, the bottom of
    // the groove between two fingers about 0.6)
    private static readonly double[] HEM_REACH = { 0.005, 0.011, 0.02 }, HEM_WEIGHT = { 0.5, 0.3, 0.2 };
    private const double HEM_FROM = 0.1, HEM_FULL = 0.62, LINE_FULL = 0.0011;

    // ---------------------------------------------------------------- the fingers

    private class Finger
    {
        public double x, rad, len;
    }

    /// <summary>The four fingers, first to little: where each lies across the hand, how thick it is and how long.</summary>
    private static readonly Finger[] FINGERS =
    {
        new Finger { x = 0.0297, rad = 0.0099, len = 0.079 },
        new Finger { x = 0.0099, rad = 0.0103, len = 0.087 },
        new Finger { x = -0.0099, rad = 0.0098, len = 0.08 },
        new Finger { x = -0.029, rad = 0.0088, len = 0.064 },
    };

    /// <summary>The knuckles do not stand in a straight row: the middle one is highest, the little finger's lower and further back.</summary>
    private static readonly double[] KNUCKLE_UP = { 0, 0.0016, 0.0002, -0.0028 }, KNUCKLE_BACK = { 0, -0.0015, 0.0008, 0.0055 };

    private static THREE.Vector3 around(double x, double rad, double th) => new THREE.Vector3(x, Math.Cos(th) * rad, Math.Sin(th) * rad);

    /// <summary>
    /// A finger closed round a rod along the x axis: its knuckle, then its three bones, wrapping on from the knuckle. The
    /// middle of each bone rests on the rod (`R` is how far the finger's middle is from the rod's centre there) and its
    /// joints stand out from it, as bent knuckles do, where the bones used to sink into whatever was held. `drift` slides
    /// the finger back along the rod as it wraps.
    /// </summary>
    private static List<Bone> curled(Finger f, THREE.Vector3 knuckle, double R, double most, double drift)
    {
        double th0 = Math.Atan2(knuckle.z, knuckle.y);
        double wrap = Math.Min(most, f.len / R);
        double a1 = wrap * 0.44, a2 = wrap * 0.31, a3 = wrap * 0.25;
        double r1 = R / Math.Cos(Math.Min(1.0, Math.Max(a1, a2) * 0.5));
        double r2 = R / Math.Cos(Math.Min(1.0, Math.Max(a2, a3) * 0.5));
        var p1 = around(knuckle.x - drift * 0.44, r1, th0 + a1);
        var p2 = around(knuckle.x - drift * 0.75, r2, th0 + a1 + a2);
        var tip = around(knuckle.x - drift, R - 0.0005, th0 + wrap);
        return new List<Bone>
        {
            ball(knuckle, f.rad + 0.0024),
            bone(knuckle, p1, f.rad, f.rad * 0.97),
            bone(p1, p2, f.rad * 0.97, f.rad * 0.92),
            bone(p2, tip, f.rad * 0.92, f.rad * 0.84),
        };
    }

    /// <summary>Where the wrist sits in the space of <see cref="buildCameraGrip"/>: out to the side of the camera's end, below it and behind it.</summary>
    public static readonly THREE.Vector3 cameraWrist = new THREE.Vector3(0.05, -0.055, 0.052);

    /// <summary>
    /// A right hand holding the right-hand end of a camera, the way a camera is held: the palm against the end, the fingers flat across
    /// the front, the thumb flat across the back. In its own space the middle of the camera's end is at the origin, x runs out to the
    /// right, y is up and z comes back toward the photographer. `halfDepth` is half the camera's thickness and `top` how far its top is
    /// above the origin. With `shutter` the first finger lies along the top instead, its tip on the shutter button. `toElbow` is the unit
    /// direction the forearm leaves in; with `cutArm` the hand ends in a flat cut for a fixed arm to carry on from (see ARM_CUT).
    /// Mirror it in x for the left hand.
    /// </summary>
    public static THREE.Mesh buildCameraGrip(double halfDepth, double top, bool shutter, THREE.Vector3 toElbow, THREE.Material mat, bool cutArm = false, THREE.Color crease = null)
    {
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        var W = cameraWrist;
        var arm = armFrom(W, toElbow, cutArm);
        // finger and thumb centres lie this far out, so their skin rests on the camera's faces
        double front = -(halfDepth + 0.0094), back = halfDepth + 0.0105;
        var palm = new List<Bone>();
        var digits = new List<List<Bone>>();

        // the fingers that wrap the front: from the knuckle at the camera's end, round its corner and flat along the front face
        double[] heights = shutter ? new[] { 0.02, -0.002, -0.024 } : new[] { 0.03, 0.009, -0.012, -0.032 };
        double[] rads = shutter ? new[] { 0.0103, 0.0098, 0.0088 } : new[] { 0.0099, 0.0103, 0.0098, 0.0088 };
        double[] reach = shutter ? new[] { 0.026, 0.022, 0.012 } : new[] { 0.022, 0.026, 0.022, 0.012 };
        for (int i = 0; i < heights.Length; i++)
        {
            double y = heights[i], r = rads[i];
            var k = v(0.039, y, -0.004);
            var p1 = v(0.03, y, front + 0.006);
            var p2 = v(0.006, y, front);
            var tip = v(-reach[i], y - 0.002, front + 0.001);
            palm.Add(bone(v(W.x - 0.004, W.y + 0.012 + i * 0.004, W.z - 0.006), v(k.x - 0.002, k.y, k.z + 0.003), 0.015, 0.0112));
            digits.Add(new List<Bone> { ball(k, r + 0.0022), bone(k, p1, r, r * 0.97), bone(p1, p2, r * 0.97, r * 0.92), bone(p2, tip, r * 0.92, r * 0.84) });
        }
        if (shutter)
        {
            // the first finger goes up over the corner and lies along the top, its tip on the button
            const double r = 0.0099;
            var k = v(0.039, 0.036, 0.002);
            var p1 = v(0.03, top + 0.007, -0.004);
            var p2 = v(0.008, top + 0.0105, -0.006);
            var tip = v(-0.02, top + 0.0098, -0.002);
            palm.Add(bone(v(W.x - 0.004, W.y + 0.02, W.z - 0.004), v(k.x - 0.002, k.y - 0.002, k.z + 0.002), 0.015, 0.0112));
            digits.Add(new List<Bone> { ball(k, r + 0.0022), bone(k, p1, r, r * 0.97), bone(p1, p2, r * 0.97, r * 0.92), bone(p2, tip, r * 0.92, r * 0.84) });
        }

        // the thumb comes off the heel of the hand and lies flat across the back, pointing up and in
        var t0 = v(0.034, -0.014, back - 0.004);
        var t1 = v(0.012, 0.004, back);
        var t2 = v(-0.014, 0.016, back - 0.001);
        palm.Add(bone(v(W.x - 0.006, W.y + 0.006, W.z), t0, 0.0195, 0.0148));
        // the pad on the little finger's side of the palm
        palm.Add(bone(W, v(0.043, -0.04, 0.008), 0.018, 0.016));
        var thumb = new List<Bone> { ball(t0, 0.0138), bone(t0, t1, 0.0128, 0.0114), bone(t1, t2, 0.0114, 0.0098) };

        var box = boundsOf(palm.Concat(thumb).Concat(digits.SelectMany(d => d)), arm, cutArm);
        return new THREE.Mesh(solidSurface((x, y, z) => handShape(digits, palm, thumb, arm, cutArm, x, y, z), box.min, box.max, 0.004, crease,
            (x, y, z) => handShape(digits, palm, thumb, arm, cutArm, x, y, z, 0)), mat);
    }

    /// <summary>
    /// A right hand closed around a rod of radius `r`, as one solid surface with the start of the forearm grown out of it. In its own space
    /// the rod runs along x with the thumb toward +x, the back of the hand faces +y and the fingers reach toward +z from the wrist, then
    /// curl around the rod and back. `toElbow` is the unit direction the forearm leaves in. With `slant` the hand instead takes a handle that
    /// runs on from the arm, with the wrist that far back along it and the thumb lying along the handle toward +x. With `cutArm` the hand
    /// ends in a flat cut for a fixed arm to carry on from (see ARM_CUT); without, in a short rounded stub that an arm may swing about.
    /// `crease` shades its folds (see <see cref="solidSurface"/>).
    /// </summary>
    public static THREE.Mesh buildFist(double r, THREE.Vector3 toElbow, THREE.Material mat, double slant = 0, bool cutArm = false, THREE.Color crease = null)
    {
        double R = gripRadius(r);
        // what the fingers close on: nothing thinner than a pencil, or they would pass through one another
        double rod = Math.Max(r, 0.012);
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        var wrist = wristAt(r, slant);
        var arm = armFrom(wrist, toElbow, cutArm);
        var palm = new List<Bone>();
        var digits = new List<List<Bone>>();
        List<Bone> thumb;

        if (slant > 0)
        {
            // a handle in line with the arm: a flat back of the hand running forward along it, the knuckles to the outside, the fingers
            // curling under, the web of the thumb over the top and the thumb lying along the handle
            for (int i = 0; i < FINGERS.Length; i++)
            {
                var f = FINGERS[i];
                var k = v(f.x * 0.95 + 0.008 - KNUCKLE_BACK[i] * 0.6, R * 0.8 + 0.008 + KNUCKLE_UP[i], R * 0.62 + KNUCKLE_UP[i] * 0.5);
                palm.Add(bone(v(wrist.x + f.x * 0.2, wrist.y + 0.004, wrist.z - f.x * 0.4), v(k.x - 0.004, k.y - 0.002, k.z - 0.001), 0.0135, 0.0112));
                digits.Add(curled(f, k, rod + f.rad - 0.0006, 3.0, 0.008));
            }
            // the thumb rests on the handle, on the side away from the knuckles, pointing along it
            var t0 = v(0.004, R * 0.3, -(R + 0.002));
            var t1 = v(0.038, R * 0.34, -(R + 0.002));
            var t2 = v(0.068, R * 0.16, -(R - 0.001));
            palm.Add(bone(v(wrist.x, wrist.y, wrist.z - 0.01), t0, 0.019, 0.0148));
            palm.Add(bone(wrist, v(-0.045, -R * 0.7, R * 0.35), 0.017, 0.014));
            thumb = new List<Bone> { ball(t0, 0.0136), bone(t0, t1, 0.0126, 0.0112), bone(t1, t2, 0.0112, 0.0097) };
        }
        else
        {
            // a rod across the hand: the bones of the back of the hand, each running to its knuckle, and the two pads of the palm
            for (int i = 0; i < FINGERS.Length; i++)
            {
                var f = FINGERS[i];
                var k = v(f.x, R + 0.0125 + KNUCKLE_UP[i], 0.02 - KNUCKLE_BACK[i]);
                palm.Add(bone(v(wrist.x + f.x * 0.6, wrist.y, wrist.z), v(k.x, k.y - 0.002, k.z - 0.004), 0.0148, 0.0112));
                digits.Add(curled(f, k, rod + f.rad - 0.0006, 3.2, 0));
            }
            // the thumb grows from the heel of the hand and closes the other way, under the rod, beside the first finger
            double tR = rod + 0.0108;
            double sweep = Math.Min(2.0, 0.06 / tR);
            const double from = 4.45;
            var t0 = around(0.038, tR + 0.007, from);
            var t1 = around(0.0495, tR / Math.Cos(Math.Min(1.0, sweep * 0.275)), from - sweep * 0.55);
            var t2 = around(0.048, tR - 0.0005, from - sweep);
            palm.Add(bone(v(wrist.x + 0.014, wrist.y - 0.004, wrist.z + 0.004), t0, 0.0195, 0.015));
            palm.Add(bone(v(wrist.x - 0.014, wrist.y, wrist.z), v(-0.03, -R * 0.35, -(R + 0.012)), 0.018, 0.016));
            thumb = new List<Bone> { ball(t0, 0.0136), bone(t0, t1, 0.0126, 0.0112), bone(t1, t2, 0.0112, 0.0097) };
        }

        var box = boundsOf(palm.Concat(thumb).Concat(digits.SelectMany(d => d)), arm, cutArm);
        return new THREE.Mesh(solidSurface((x, y, z) => handShape(digits, palm, thumb, arm, cutArm, x, y, z), box.min, box.max, 0.004, crease,
            (x, y, z) => handShape(digits, palm, thumb, arm, cutArm, x, y, z, 0)), mat);
    }

    /// <summary>The way the forearm of <see cref="buildOpen"/> runs back from the wrist, in the hand's own space: back and up a little.</summary>
    public static readonly THREE.Vector3 openArmDir = new THREE.Vector3(0, 0.42, 1).normalize();

    /// <summary>
    /// A relaxed open right hand, palm down, the way it lies on a dog's head: the fingers reach forward (toward -z) and droop a
    /// little at the tips, the thumb lies out to the left (-x), the back of the hand faces +y and the wrist is at the origin.
    /// The forearm grows out of the wrist as part of the same smooth surface, `armLen` long, running back along
    /// <see cref="openArmDir"/> and filling out toward the elbow (a short stub by default). `crease` shades its folds.
    /// </summary>
    public static THREE.Mesh buildOpen(THREE.Material mat, double armLen = 0.09, THREE.Color crease = null)
    {
        THREE.Vector3 v(double x, double y, double z) => new THREE.Vector3(x, y, z);
        var A = openArmDir;
        var palm = new List<Bone>();
        // a long arm is the same turned shape every other arm has, slim at the wrist and filling out behind it, in one
        // piece to a rounded end (it was two bones end to end, which stood out as a ring where they met)
        bool longArm = armLen > 0.1;
        var arm = new Arm { ex = A.x, ey = A.y, ez = A.z, end = armLen };
        if (!longArm) palm.Add(bone(v(0, 0, 0), v(0, 0.004, armLen), 0.026, 0.03));
        // the bones across the back of the hand, fanning out from the wrist to the knuckles, and the soft pad of the palm
        double[] xs = { -0.0275, -0.0085, 0.0105, 0.0285 };
        double[] len = { 0.074, 0.082, 0.077, 0.061 };
        double[] rad = { 0.0096, 0.0101, 0.0096, 0.0087 };
        var digits = new List<List<Bone>>();
        for (int i = 0; i < xs.Length; i++)
        {
            double fx = xs[i], L = len[i], r = rad[i];
            var k = v(fx, 0.004, -0.074 + Math.Abs(fx) * 0.25);
            palm.Add(bone(v(fx * 0.45, 0.002, -0.008), v(k.x, k.y - 0.002, k.z + 0.004), 0.0152, 0.0114));
            // spread a little, each joint bending a little more over whatever is under the hand
            double spread = fx * 0.42;
            var p1 = k.clone().add(v(spread * 0.4, -0.004, -L * 0.45));
            var p2 = p1.clone().add(v(spread * 0.3, -0.011, -L * 0.3));
            var tip = p2.clone().add(v(spread * 0.3, -0.013, -L * 0.21));
            digits.Add(new List<Bone> { ball(k, r + 0.0022), bone(k, p1, r, r * 0.97), bone(p1, p2, r * 0.97, r * 0.92), bone(p2, tip, r * 0.92, r * 0.84) });
        }
        palm.Add(bone(v(-0.012, -0.009, -0.018), v(0.012, -0.009, -0.056), 0.02, 0.017));
        // the thumb: from the heel of the hand out to the left and forward, lying a little lower than the fingers
        var t0 = v(-0.026, -0.007, -0.022);
        var t1 = v(-0.049, -0.012, -0.042);
        var t2 = v(-0.062, -0.017, -0.064);
        palm.Add(bone(v(-0.006, -0.004, 0.004), t0, 0.0195, 0.0148));
        var thumb = new List<Bone> { ball(t0, 0.0136), bone(t0, t1, 0.0126, 0.0112), bone(t1, t2, 0.0112, 0.0097) };

        double shape(double x, double y, double z, double press)
        {
            double body = merged(palm, IN_PALM, x, y, z);
            if (longArm) body = blendShapes(body, toArm(arm, x, y, z), WRIST_FILL);
            return joinHand(body, digits, thumb, x, y, z, press);
        }
        double dist(double x, double y, double z) => shape(x, y, z, PRESS);

        var box = new THREE.Box3();
        foreach (var s in palm.Concat(thumb).Concat(digits.SelectMany(d => d)))
        {
            box.expandByPoint(v(s.ax, s.ay, s.az));
            box.expandByPoint(v(s.bx, s.by, s.bz));
        }
        if (longArm) box.expandByPoint(A.clone().multiplyScalar(armLen + 0.012));
        box.expandByScalar(0.04);
        return new THREE.Mesh(solidSurface(dist, box.min, box.max, longArm ? 0.005 : 0.004, crease, (x, y, z) => shape(x, y, z, 0)), mat);
    }
}
