using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The tools the finds are modelled with (see Finds). A find is a handful of pieces, each given its colours point by point
/// (rust in blotches, tarnish where a thumb never reached, grain along a plank) and then joined, so that a whole find is
/// drawn as one mesh for each kind of stuff it is made of.
/// </summary>
internal static class Craft
{
    public const double TAU = Math.PI * 2;

    public static THREE.Vector3 V(double x, double y, double z) => new THREE.Vector3(x, y, z);
    public static double clamp01(double t) => t < 0 ? 0 : t > 1 ? 1 : t;
    public static double lerp(double a, double b, double t) => a + (b - a) * t;
    public static double sq(double v) => v * v;

    public static double smooth(double a, double b, double x)
    {
        double t = clamp01((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    /// <summary>A bump of height 1 at `at`, `wide` across.</summary>
    public static double bump(double x, double at, double wide) => Math.Exp(-(x - at) * (x - at) / (wide * wide));

    // ---------------------------------------------------------------- blotches

    private static double hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffffff) / (double)0x1000000;
        }
    }

    /// <summary>Soft blotches between 0 and 1, the same at the same place every time.</summary>
    public static double noise(double x, double y, double z, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
        double fx = x - xi, fy = y - yi, fz = z - zi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        fz = fz * fz * (3 - 2 * fz);
        double c(int i, int j, int k) => hash(xi + i, yi + j, zi + k, seed);
        double a = lerp(lerp(c(0, 0, 0), c(1, 0, 0), fx), lerp(c(0, 1, 0), c(1, 1, 0), fx), fy);
        double b = lerp(lerp(c(0, 0, 1), c(1, 0, 1), fx), lerp(c(0, 1, 1), c(1, 1, 1), fx), fy);
        return lerp(a, b, fz);
    }

    public static double noise(THREE.Vector3 p, double scale, int seed) => noise(p.x * scale, p.y * scale, p.z * scale, seed);

    /// <summary>Blotches of two sizes together.</summary>
    public static double blotch(THREE.Vector3 p, double scale, int seed) => noise(p, scale, seed) * 0.65 + noise(p, scale * 2.7, seed + 17) * 0.35;

    // ---------------------------------------------------------------- colours

    public static THREE.Color mix(int a, int b, double t) => new THREE.Color(a).lerp(new THREE.Color(b), clamp01(t));
    public static THREE.Color mix(THREE.Color a, int b, double t) => a.clone().lerp(new THREE.Color(b), clamp01(t));

    /// <summary>Rusted iron: orange-brown, darker in blotches, with brighter scabs.</summary>
    public static THREE.Color rust(THREE.Vector3 p, int seed, double scale = 9)
    {
        var c = mix(0x7a401d, 0x3d1d0d, smooth(0.3, 0.72, blotch(p, scale, seed)));
        return c.lerp(new THREE.Color(0xb0652a), smooth(0.6, 0.88, noise(p, scale * 3.3, seed + 5)) * 0.8);
    }

    /// <summary>
    /// Polished metal gone dull: `bright` where it is handled, `dull` in blotches and wherever `low` (0..1) says a place is
    /// out of reach of a thumb.
    /// </summary>
    public static THREE.Color tarnish(int bright, int dull, THREE.Vector3 p, int seed, double low = 0, double scale = 7, double much = 0.55)
    {
        return mix(bright, dull, smooth(0.42, 0.82, blotch(p, scale, seed)) * much + low);
    }

    // ---------------------------------------------------------------- pieces

    /// <summary>Makes a piece ready to be joined with others: numbered corners, normals, and nothing else besides.</summary>
    public static THREE.BufferGeometry ready(THREE.BufferGeometry g)
    {
        foreach (var name in g.attributes.Keys.ToList())
            if (name != "position" && name != "normal" && name != "color") g.deleteAttribute(name);
        if (g.index == null)
        {
            var idx = new int[g.attributes.position.count];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            g.setIndex(idx);
        }
        if (!g.hasAttribute("normal")) g.computeVertexNormals();
        return g;
    }

    /// <summary>Gives a piece its colours, point by point, from where the point is and which way the surface faces there.</summary>
    public static THREE.BufferGeometry paint(THREE.BufferGeometry g, Func<THREE.Vector3, THREE.Vector3, THREE.Color> f)
    {
        ready(g);
        var pos = g.attributes.position;
        var nrm = g.attributes.normal;
        var col = new float[pos.count * 3];
        var p = new THREE.Vector3();
        var n = new THREE.Vector3();
        for (int i = 0; i < pos.count; i++)
        {
            p.set(pos.getX(i), pos.getY(i), pos.getZ(i));
            n.set(nrm.getX(i), nrm.getY(i), nrm.getZ(i));
            var c = f(p, n);
            col[i * 3] = (float)c.r; col[i * 3 + 1] = (float)c.g; col[i * 3 + 2] = (float)c.b;
        }
        g.setAttribute("color", new THREE.BufferAttribute(col, 3));
        return g;
    }

    /// <summary>The same, for a painter that wants to know which point it is at (a sheet's points come row by row).</summary>
    public static THREE.BufferGeometry paintEach(THREE.BufferGeometry g, Func<int, THREE.Vector3, THREE.Vector3, THREE.Color> f)
    {
        int i = 0;
        return paint(g, (p, n) => f(i++, p, n));
    }

    public static THREE.BufferGeometry paint(THREE.BufferGeometry g, int color)
    {
        var c = new THREE.Color(color);
        return paint(g, (p, n) => c);
    }

    /// <summary>Joins painted pieces into one.</summary>
    public static THREE.BufferGeometry join(IEnumerable<THREE.BufferGeometry> pieces)
    {
        var list = pieces.ToList();
        foreach (var g in list)
            if (!g.hasAttribute("color")) paint(g, 0xffffff);
        return THREE.BufferGeometryUtils.mergeGeometries(list) ?? throw new InvalidOperationException("the pieces of a find do not match");
    }

    /// <summary>A mesh of painted pieces, all of one stuff.</summary>
    public static THREE.Mesh mesh(THREE.Object3D into, IEnumerable<THREE.BufferGeometry> pieces, THREE.Material m)
    {
        var mesh = new THREE.Mesh(join(pieces), m);
        mesh.castShadow = true;
        into.add(mesh);
        return mesh;
    }

    public static THREE.MeshStandardMaterial stuff(double rough, double metal, bool bothSides = false)
    {
        var m = new THREE.MeshStandardMaterial { vertexColors = true, roughness = rough, metalness = metal };
        if (bothSides) m.side = THREE.Side.DoubleSide;
        return m;
    }

    /// <summary>Moves every point of a piece, then gives it new normals.</summary>
    public static THREE.BufferGeometry bend(THREE.BufferGeometry g, Func<THREE.Vector3, THREE.Vector3> f)
    {
        var pos = g.attributes.position;
        var p = new THREE.Vector3();
        for (int i = 0; i < pos.count; i++)
        {
            var q = f(p.set(pos.getX(i), pos.getY(i), pos.getZ(i)));
            pos.setXYZ(i, q.x, q.y, q.z);
        }
        g.computeVertexNormals();
        return g;
    }

    /// <summary>Turns a closed piece's triangles to face away from a point inside it.</summary>
    public static THREE.BufferGeometry outward(THREE.BufferGeometry g, THREE.Vector3 inside)
    {
        ready(g);
        var pos = g.attributes.position;
        var index = g.index.array;
        double sum = 0;
        for (int t = 0; t + 2 < index.Length; t += 3)
        {
            int a = (int)index[t], b = (int)index[t + 1], c = (int)index[t + 2];
            double ax = pos.getX(a), ay = pos.getY(a), az = pos.getZ(a);
            double ux = pos.getX(b) - ax, uy = pos.getY(b) - ay, uz = pos.getZ(b) - az;
            double vx = pos.getX(c) - ax, vy = pos.getY(c) - ay, vz = pos.getZ(c) - az;
            double gx = uy * vz - uz * vy, gy = uz * vx - ux * vz, gz = ux * vy - uy * vx;
            double mx = ax + (ux + vx) / 3 - inside.x, my = ay + (uy + vy) / 3 - inside.y, mz = az + (uz + vz) / 3 - inside.z;
            sum += gx * mx + gy * my + gz * mz;
        }
        if (sum >= 0) return g;
        var turned = new int[index.Length];
        for (int t = 0; t + 2 < index.Length; t += 3)
        {
            turned[t] = (int)index[t]; turned[t + 1] = (int)index[t + 2]; turned[t + 2] = (int)index[t + 1];
        }
        g.setIndex(turned);
        g.computeVertexNormals();
        return g;
    }

    /// <summary>
    /// A sheet of points from f(u, v), with u and v each from 0 to 1: `nu` squares one way and `nv` the other. With `round`
    /// the sheet closes on itself in u (a tube, a ring), and with `roundV` in v as well (the hoop of a ring); `keep` says
    /// which of its squares there are (all of them, if not given).
    /// </summary>
    public static THREE.BufferGeometry sheet(int nu, int nv, Func<double, double, THREE.Vector3> f, bool round = false, bool flip = false, Func<int, int, bool> keep = null, bool roundV = false)
    {
        int cols = round ? nu : nu + 1, rows = roundV ? nv : nv + 1;
        var pos = new double[cols * rows * 3];
        for (int j = 0; j < rows; j++)
        for (int i = 0; i < cols; i++)
        {
            var p = f((double)i / nu, (double)j / nv);
            int k = (j * cols + i) * 3;
            pos[k] = p.x; pos[k + 1] = p.y; pos[k + 2] = p.z;
        }
        var idx = new List<int>(nu * nv * 6);
        for (int j = 0; j < nv; j++)
        for (int i = 0; i < nu; i++)
        {
            if (keep != null && !keep(i, j)) continue;
            int k = (j + 1) % rows;
            int a = j * cols + i, b = j * cols + (i + 1) % cols, c = k * cols + (i + 1) % cols, d = k * cols + i;
            if (flip) idx.AddRange(new[] { a, c, b, a, d, c });
            else idx.AddRange(new[] { a, b, c, a, c, d });
        }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.BufferAttribute(pos, 3));
        g.setIndex(idx);
        g.computeVertexNormals();
        return g;
    }

    /// <summary>
    /// Something turned on a lathe about the y axis: `profile` is its outline, each point a distance from the axis and a
    /// height. Two points at one place make a sharp edge there.
    /// </summary>
    public static THREE.BufferGeometry turned(IList<double[]> profile, int sides = 24)
    {
        int m = profile.Count;
        double lo = profile.Min(p => p[1]), hi = profile.Max(p => p[1]);
        var g = sheet(sides, m - 1, (u, v) =>
        {
            var p = profile[(int)Math.Round(v * (m - 1))];
            double a = u * TAU;
            return V(p[0] * Math.Cos(a), p[1], -p[0] * Math.Sin(a));
        }, true);
        return outward(g, V(0, (lo + hi) / 2, 0));
    }

    /// <summary>
    /// A rod along a line of points, closed at both ends. `radius` gives its thickness from how far along it is (0..1) and
    /// the angle round it; `up` is a direction the rod never runs along (it keeps the rod from twisting).
    /// </summary>
    public static THREE.BufferGeometry rod(IList<THREE.Vector3> pts, Func<double, double, double> radius, int sides = 8, THREE.Vector3 up = null)
    {
        int n = pts.Count;
        up ??= V(0, 1, 0);
        var side = new THREE.Vector3[n];
        var over = new THREE.Vector3[n];
        for (int k = 0; k < n; k++)
        {
            var t = pts[Math.Min(n - 1, k + 1)].clone().sub(pts[Math.Max(0, k - 1)]).normalize();
            var s = new THREE.Vector3().crossVectors(up, t);
            if (s.lengthSq() < 1e-6) s.crossVectors(V(1, 0, 0), t);
            side[k] = s.normalize();
            over[k] = new THREE.Vector3().crossVectors(t, side[k]).normalize();
        }
        var mid = new THREE.Vector3();
        foreach (var p in pts) mid.add(p);
        mid.multiplyScalar(1.0 / n);
        var g = sheet(sides, n + 1, (u, v) =>
        {
            int j = (int)Math.Round(v * (n + 1));
            if (j == 0) return pts[0].clone();
            if (j == n + 1) return pts[n - 1].clone();
            int k = j - 1;
            double a = u * TAU, r = radius(n == 1 ? 0 : (double)k / (n - 1), a);
            return pts[k].clone().addScaledVector(side[k], Math.Cos(a) * r).addScaledVector(over[k], Math.Sin(a) * r);
        }, true);
        // a rod has no one middle to face away from (a hook, a link of chain): it is turned by one square of its own skin,
        // which must face away from the line it was drawn along
        int k0 = Math.Max(0, Math.Min(n - 2, (n - 1) / 2));
        var pos = g.attributes.position;
        THREE.Vector3 at(int i, int j) => V(pos.getX(j * sides + i), pos.getY(j * sides + i), pos.getZ(j * sides + i));
        THREE.Vector3 a0 = at(0, k0 + 1), b0 = at(1, k0 + 1), c0 = at(1, k0 + 2);
        var facing = new THREE.Vector3().crossVectors(b0.sub(a0), c0.sub(a0));
        return facing.dot(a0.clone().sub(pts[k0])) < 0 ? flipped(g) : g;
    }

    public static THREE.BufferGeometry rod(IList<THREE.Vector3> pts, double radius, int sides = 8, THREE.Vector3 up = null) => rod(pts, (t, a) => radius, sides, up);

    /// <summary>The same piece with every triangle facing the other way.</summary>
    public static THREE.BufferGeometry flipped(THREE.BufferGeometry g)
    {
        ready(g);
        var index = g.index.array;
        var turned = new int[index.Length];
        for (int t = 0; t + 2 < index.Length; t += 3)
        {
            turned[t] = (int)index[t]; turned[t + 1] = (int)index[t + 2]; turned[t + 2] = (int)index[t + 1];
        }
        g.setIndex(turned);
        g.computeVertexNormals();
        return g;
    }

    /// <summary>A smooth line through some points, as `n` stretches.</summary>
    public static List<THREE.Vector3> curve(IList<THREE.Vector3> through, int n, bool closed = false) =>
        new THREE.CatmullRomCurve3(through.ToList(), closed, "centripetal").getPoints(n);

    /// <summary>A box from one corner to the opposite one, with `cuts` squares along its x.</summary>
    public static THREE.BufferGeometry slab(double x0, double y0, double z0, double x1, double y1, double z1, int cuts = 1)
    {
        var b = new THREE.BoxGeometry(Math.Abs(x1 - x0), Math.Abs(y1 - y0), Math.Abs(z1 - z0), cuts, 1, 1);
        b.translate((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2);
        return b;
    }

    /// <summary>A low round stud (a rivet's head, a screw) standing on a surface that faces `out`.</summary>
    public static THREE.BufferGeometry stud(double x, double y, double z, double r, THREE.Vector3 outTo, double flat = 0.55)
    {
        var s = new THREE.SphereGeometry(r, 7, 5);
        s.scale(1, flat, 1);
        s.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(V(0, 1, 0), outTo.clone().normalize()));
        s.translate(x, y, z);
        return s;
    }

    /// <summary>A ring lying flat (round the y axis), `tube` thick.</summary>
    public static THREE.BufferGeometry hoop(double r, double tube, int around = 28, int sides = 8)
    {
        var t = new THREE.TorusGeometry(r, tube, sides, around);
        t.rotateX(Math.PI / 2);
        return t;
    }

    /// <summary>
    /// A flat piece cut from a closed outline with optional holes, its edges rounded (square with no bevel: far fewer
    /// faces, for a sheet too thin for its edge to show). It lies in the x-z plane.
    /// </summary>
    public static THREE.BufferGeometry plate(IList<double[]> outline, IList<List<double[]>> holes, double depth, double bevel = 0.012)
    {
        var sh = new THREE.Shape(outline.Select(p => new THREE.Vector2(p[0], p[1])).ToList());
        if (holes != null)
            foreach (var h in holes) sh.holes.Add(new THREE.Path(h.Select(p => new THREE.Vector2(p[0], p[1])).ToList()));
        var g = new THREE.ExtrudeGeometry(sh, new THREE.ExtrudeGeometryOptions { depth = depth, bevelEnabled = bevel > 0, bevelSize = bevel, bevelThickness = bevel, bevelSegments = 2, curveSegments = 16 });
        g.rotateX(-Math.PI / 2);
        g.translate(0, -depth / 2, 0);
        return g;
    }

    /// <summary>Points on an ellipse, for outlines and holes.</summary>
    public static List<double[]> ellipse(double cx, double cy, double rx, double ry, double from = 0, double to = TAU, int n = 28) =>
        Enumerable.Range(0, n + 1).Select(i =>
        {
            double a = from + (to - from) * i / n;
            return new[] { cx + Math.Cos(a) * rx, cy + Math.Sin(a) * ry };
        }).ToList();

    // ---------------------------------------------------------------- flat faces

    /// <summary>Flat faces, each of one colour, gathered into one piece: a cut stone, a hexagon head, a plank.</summary>
    internal sealed class Faces
    {
        private readonly List<float> pos = new List<float>(), nrm = new List<float>(), col = new List<float>();
        private readonly List<int> idx = new List<int>();

        /// <summary>A flat face of three or more corners, facing away from `inside`.</summary>
        public void add(THREE.Vector3 inside, THREE.Color c, params THREE.Vector3[] p)
        {
            var g = new THREE.Vector3().crossVectors(p[1].clone().sub(p[0]), p[2].clone().sub(p[0]));
            if (g.lengthSq() < 1e-20) return;
            g.normalize();
            var mid = new THREE.Vector3();
            foreach (var q in p) mid.add(q);
            mid.multiplyScalar(1.0 / p.Length);
            bool turn = g.dot(mid.sub(inside)) < 0;
            if (turn) g.negate();
            int first = pos.Count / 3;
            foreach (var q in p)
            {
                pos.Add((float)q.x); pos.Add((float)q.y); pos.Add((float)q.z);
                nrm.Add((float)g.x); nrm.Add((float)g.y); nrm.Add((float)g.z);
                col.Add((float)c.r); col.Add((float)c.g); col.Add((float)c.b);
            }
            for (int i = 1; i + 1 < p.Length; i++)
            {
                idx.Add(first);
                if (turn) { idx.Add(first + i + 1); idx.Add(first + i); }
                else { idx.Add(first + i); idx.Add(first + i + 1); }
            }
        }

        public THREE.BufferGeometry geometry()
        {
            var g = new THREE.BufferGeometry();
            g.setAttribute("position", new THREE.BufferAttribute(pos.ToArray(), 3));
            g.setAttribute("normal", new THREE.BufferAttribute(nrm.ToArray(), 3));
            g.setAttribute("color", new THREE.BufferAttribute(col.ToArray(), 3));
            g.setIndex(idx);
            return g;
        }
    }

    /// <summary>
    /// A bar with flat sides and `sides` of them (a hexagon head, a nut), standing on y from `y0` to `y1`, its corners
    /// `r` from the middle; the rim of its top face is cut back by `chamfer`.
    /// </summary>
    public static THREE.BufferGeometry prism(int sides, double r, double y0, double y1, double chamfer, Func<int, THREE.Color> color)
    {
        var f = new Faces();
        var inside = V(0, (y0 + y1) / 2, 0);
        THREE.Vector3 at(int i, double rr, double y) => V(Math.Cos(i * TAU / sides) * rr, y, -Math.Sin(i * TAU / sides) * rr);
        var top = new THREE.Vector3[sides];
        var bottom = new THREE.Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            top[i] = at(i, r - chamfer, y1);
            bottom[i] = at(i, r, y0);
            f.add(inside, color(i), at(i, r, y0), at(i + 1, r, y0), at(i + 1, r, y1 - chamfer), at(i, r, y1 - chamfer));
            if (chamfer > 0) f.add(inside, color(i + sides), at(i, r, y1 - chamfer), at(i + 1, r, y1 - chamfer), at(i + 1, r - chamfer, y1), at(i, r - chamfer, y1));
        }
        f.add(inside, color(-1), top);
        f.add(inside, color(-2), bottom);
        return f.geometry();
    }

    /// <summary>
    /// A cut stone standing on y: a flat table on top, a crown sloping down to the girdle (at y = 0, `r` across) and a
    /// pavilion below it running to a point. Every face is flat and a little lighter or darker than the next, as a cut
    /// stone's are.
    /// </summary>
    public static THREE.BufferGeometry gem(double r, double table, double crown, double pavilion, int sides, int color, int light, int seed)
    {
        var f = new Faces();
        var inside = V(0, -pavilion * 0.2, 0);
        THREE.Color tone(int i, double lift)
        {
            double k = hash(i, 7, 3, seed);
            return mix(color, light, clamp01(lift + (k - 0.5) * 0.3));
        }
        THREE.Vector3 up(int i) => V(Math.Cos(i * TAU / sides) * r * table, crown, -Math.Sin(i * TAU / sides) * r * table);
        THREE.Vector3 rim(int i) => V(Math.Cos((i + 0.5) * TAU / sides) * r, 0, -Math.Sin((i + 0.5) * TAU / sides) * r);
        var tip = V(0, -pavilion, 0);
        f.add(inside, mix(color, light, 0.7), Enumerable.Range(0, sides).Select(up).ToArray());
        for (int i = 0; i < sides; i++)
        {
            f.add(inside, tone(i, 0.38), up(i), rim(i), up(i + 1));
            f.add(inside, tone(i + 40, 0.15), rim(i), rim(i + 1), up(i + 1));
            f.add(inside, tone(i + 80, 0.05), rim(i), tip, rim(i + 1));
        }
        return f.geometry();
    }
}
