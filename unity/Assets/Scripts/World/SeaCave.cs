using System;
using System.Collections.Generic;
using System.Linq;

// Port of src/world/SeaCave.ts

/// <summary>The cave behind the great door: open to the sea at the far end, with the bones of something very large lying around a heap of gold.</summary>
public class SeaCave
{
    /// <summary>The floor of the cave, below the floor of the stone room.</summary>
    public const double CAVE_Y = -2.4;
    /// <summary>where the walkable sand is: an ellipse around this point</summary>
    private static readonly (double x, double z, double rx, double rz) CAVE = (23.5, 0.5, 11, 9);
    /// <summary>where the rock wall stands, at the foot of the stair</summary>
    private const double PORTAL_X = 13.25;
    /// <summary>the edge of the sea</summary>
    private const double WATER_X = 30.5;
    private const double WATER_Y = CAVE_Y - 0.5;
    /// <summary>the heap of gold</summary>
    private static readonly (double x, double z, double r) HOARD = (25, 1.5, 3.6);
    /// <summary>How much the gold is worth. It buys everything in the camper, luxuries included, whenever the player gets here.</summary>
    public const int HOARD_VALUE = 30000;
    /// <summary>the two sea chests: where each stands and how it is turned; each is this long, deep and high, of boards this thick</summary>
    private static readonly (double x, double z, double rot)[] CHESTS = { (27.6, 5.0, -0.5), (21.5, 5.6, 0.7) };
    private const double CHEST_L = 1.3, CHEST_D = 0.8, CHEST_H = 0.62, CHEST_T = 0.06;
    /// <summary>the stack of gold bars, at the foot of the heap</summary>
    private static readonly (double x, double z, double rot) BARS = (HOARD.x - 3.9, HOARD.z - 1.1, 0.5);

    private const int BONE = 0xe6dcc4;

    public class Solid { public double x, z, r; }

    private static Func<double> rng(double seed)
    {
        double s = seed;
        return () =>
        {
            s = (s * 1664525 + 1013904223) % 4294967296;
            return s / 4294967296;
        };
    }

    private static double sq(double v) => v * v;

    /// <summary>0 below 0, 1 above 1, and an easy curve between.</summary>
    private static double smooth(double k)
    {
        k = Math.Min(1, Math.Max(0, k));
        return k * k * (3 - 2 * k);
    }

    private static double hash3(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)z * 1274126177u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xffff) / 32767.5 - 1;
        }
    }

    /// <summary>Smooth lumps in space, -1..1: what the rock's shape and its beds of colour are made from.</summary>
    private static double noise3(double x, double y, double z)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
        double fx = x - xi, fy = y - yi, fz = z - zi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        fz = fz * fz * (3 - 2 * fz);
        double at(int i, int j, int k) => hash3(xi + i, yi + j, zi + k);
        double a = at(0, 0, 0) + (at(1, 0, 0) - at(0, 0, 0)) * fx;
        double b = at(0, 1, 0) + (at(1, 1, 0) - at(0, 1, 0)) * fx;
        double c = at(0, 0, 1) + (at(1, 0, 1) - at(0, 0, 1)) * fx;
        double d = at(0, 1, 1) + (at(1, 1, 1) - at(0, 1, 1)) * fx;
        double ab = a + (b - a) * fy, cd = c + (d - c) * fy;
        return ab + (cd - ab) * fz;
    }

    /// <summary>
    /// Many small solids gathered into one mesh, each in its own colour: a heap of coins is one mesh, not thousands of them.
    /// </summary>
    public class Soup
    {
        private readonly List<float> pos = new List<float>(), nor = new List<float>(), col = new List<float>();
        private readonly List<int> idx = new List<int>();
        private readonly THREE.Vector3 p = new THREE.Vector3(), q = new THREE.Vector3();
        private readonly THREE.Matrix3 nm = new THREE.Matrix3();
        private readonly THREE.Color o = new THREE.Color();

        public bool empty => idx.Count == 0;

        /// <summary>
        /// Adds a copy of a shape, placed by `m` and painted `c`. `paint` may change the colour corner by corner: it is given
        /// the corner's place in the shape itself, before it is moved.
        /// </summary>
        public void add(THREE.BufferGeometry g, THREE.Matrix4 m, THREE.Color c, Action<THREE.Vector3, THREE.Color> paint = null)
        {
            var gp = g.attributes.position;
            var gn = g.attributes.normal;
            int start = pos.Count / 3;
            nm.getNormalMatrix(m);
            for (int i = 0; i < gp.count; i++)
            {
                p.set(gp.array[i * 3], gp.array[i * 3 + 1], gp.array[i * 3 + 2]);
                o.copy(c);
                paint?.Invoke(p, o);
                p.applyMatrix4(m);
                pos.Add((float)p.x);
                pos.Add((float)p.y);
                pos.Add((float)p.z);
                if (gn != null) q.set(gn.array[i * 3], gn.array[i * 3 + 1], gn.array[i * 3 + 2]).applyNormalMatrix(nm);
                else q.set(0, 1, 0);
                nor.Add((float)q.x);
                nor.Add((float)q.y);
                nor.Add((float)q.z);
                col.Add((float)o.r);
                col.Add((float)o.g);
                col.Add((float)o.b);
            }
            if (g.index != null) for (int i = 0; i < g.index.count; i++) idx.Add((int)g.index.array[i] + start);
            else for (int i = 0; i < gp.count; i++) idx.Add(start + i);
        }

        /// <summary>All of it, as one shape with a colour at every corner.</summary>
        public THREE.BufferGeometry geometry()
        {
            var g = new THREE.BufferGeometry();
            g.setAttribute("position", new THREE.BufferAttribute(pos.ToArray(), 3));
            g.setAttribute("normal", new THREE.BufferAttribute(nor.ToArray(), 3));
            g.setAttribute("color", new THREE.BufferAttribute(col.ToArray(), 3));
            g.setIndex(idx);
            return g;
        }
    }

    /// <summary>A shape turned on a lathe: the outline is given as radius, height, radius, height... from its foot upward.</summary>
    public static THREE.BufferGeometry turned(int sides, params double[] outline)
    {
        var pts = new List<THREE.Vector2>();
        for (int i = 0; i + 1 < outline.Length; i += 2) pts.Add(new THREE.Vector2(outline[i], outline[i + 1]));
        return new THREE.LatheGeometry(pts, sides);
    }

    /// <summary>Coins lying thick on each other, for the body of the heap under the loose ones. The ones painted last lie on top, in the light, so it serves as its own bump map.</summary>
    private static THREE.CanvasTexture coinTexture()
    {
        const int size = 512;
        var cv = new TexturePainter(size, size);
        var c = cv.getContext("2d");
        var rand = rng(53);
        c.fillStyle = "#4b3a12";
        c.fillRect(0, 0, size, size);
        const int N = 1700;
        for (int i = 0; i < N; i++)
        {
            double x = rand() * size;
            double y = rand() * size;
            double r = 12 + rand() * 6;
            double tilt = 0.5 + rand() * 0.5;
            double rot = rand() * 3.14;
            // the same gold as the loose coins, dimmer the deeper it lies
            double g = (165 + rand() * 60) * (0.55 + 0.45 * i / N);
            string rim = $"rgb({JS.Str(JS.Round(g * 0.72))},{JS.Str(JS.Round(g * 0.55))},{JS.Str(JS.Round(g * 0.17))})";
            string face = $"rgb({JS.Str(JS.Round(g))},{JS.Str(JS.Round(g * 0.79))},{JS.Str(JS.Round(g * 0.27))})";
            // a coin near an edge is painted again on the far side, so the texture tiles
            for (int ox = -1; ox <= 1; ox++)
            for (int oy = -1; oy <= 1; oy++)
            {
                double px = x + ox * size, py = y + oy * size;
                if (px < -r - 4 || px > size + r + 4 || py < -r - 4 || py > size + r + 4) continue;
                // its shadow on the coins under it, its rim, and its face, a shade lighter and a hair up into the light
                c.fillStyle = "rgba(40,28,4,0.45)";
                c.beginPath();
                c.ellipse(px + 2, py + 3, r, r * tilt, rot, 0, Math.PI * 2);
                c.fill();
                c.fillStyle = rim;
                c.beginPath();
                c.ellipse(px, py, r, r * tilt, rot, 0, Math.PI * 2);
                c.fill();
                c.fillStyle = face;
                c.beginPath();
                c.ellipse(px - 0.7, py - 1.1, r - 1.9, (r - 1.9) * tilt, rot, 0, Math.PI * 2);
                c.fill();
            }
        }
        var t = new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace, anisotropy = 4 };
        t.wrapS = t.wrapT = THREE.Wrapping.RepeatWrapping;
        return t;
    }

    /// <summary>A glint: a small bright heart with four thin rays.</summary>
    private static THREE.CanvasTexture glintTexture()
    {
        const int size = 64;
        var cv = new TexturePainter(size, size);
        var c = cv.getContext("2d");
        var g = c.createRadialGradient(32, 32, 0, 32, 32, 30);
        g.addColorStop(0, "rgba(255,255,255,1)");
        g.addColorStop(0.1, "rgba(255,255,255,0.8)");
        g.addColorStop(0.35, "rgba(255,255,255,0.1)");
        g.addColorStop(1, "rgba(255,255,255,0)");
        c.fillStyle = g;
        c.fillRect(0, 0, size, size);
        c.fillStyle = "rgba(255,255,255,0.9)";
        c.beginPath();
        c.moveTo(32, 1);
        c.lineTo(33.6, 32);
        c.lineTo(32, 63);
        c.lineTo(30.4, 32);
        c.closePath();
        c.fill();
        c.beginPath();
        c.moveTo(1, 32);
        c.lineTo(32, 30.4);
        c.lineTo(63, 32);
        c.lineTo(32, 33.6);
        c.closePath();
        c.fill();
        return new THREE.CanvasTexture(cv) { colorSpace = THREE.ColorSpace.SRGBColorSpace };
    }

    /// <summary>Distance to a capsule that tapers from `ra` to `rb`.</summary>
    private static double capsule(double px, double py, double pz, double ax, double ay, double az, double bx, double by, double bz, double ra, double rb)
    {
        double dx = bx - ax, dy = by - ay, dz = bz - az;
        double qx = px - ax, qy = py - ay, qz = pz - az;
        double t = Math.Min(1, Math.Max(0, (qx * dx + qy * dy + qz * dz) / (dx * dx + dy * dy + dz * dz)));
        double rx = qx - dx * t, ry = qy - dy * t, rz = qz - dz * t;
        return Math.Sqrt(rx * rx + ry * ry + rz * rz) - (ra + (rb - ra) * t);
    }

    private class SkullGeo { public THREE.BufferGeometry head, jaw, upper, lower; }

    private static SkullGeo skullGeo;

    /// <summary>The sculpted parts of the skull, made once and shared by the cave and the trophy at camp.</summary>
    private static readonly object skullLock = new object();

    private static SkullGeo skullParts()
    {
        // the camp's trophy and the cave share it, and the world's pieces are made on several threads at once (Prebuilt)
        lock (skullLock) return skullGeo ??= makeSkullParts();
    }

    private static SkullGeo makeSkullParts()
    {
        THREE.Vector3 V(double x, double y, double z) => new THREE.Vector3(x, y, z);
        double head(double x, double yy, double z)
        {
            // the skull is the same on both sides, and it faces -z
            double px = Math.Abs(x);
            double d = capsule(px, yy, z, 0, 0.55, 0.9, 0, 0.6, 0.4, 0.62, 0.55);
            d = Hand.blendShapes(d, capsule(px, yy, z, 0, 0.35, 0.2, 0, 0.2, -1.5, 0.42, 0.2), 0.25);
            d = Hand.blendShapes(d, capsule(px, yy, z, 0.36, 0.78, 0.4, 0.3, 0.66, -0.25, 0.2, 0.13), 0.14);
            d = Hand.blendShapes(d, capsule(px, yy, z, 0.52, 0.2, 0.6, 0.24, 0.12, -0.7, 0.17, 0.1), 0.16);
            // the horns sweep back from the brow
            d = Hand.blendShapes(d, capsule(px, yy, z, 0.42, 0.9, 0.55, 0.72, 1.2, 1.25, 0.13, 0.08), 0.1);
            d = Hand.blendShapes(d, capsule(px, yy, z, 0.72, 1.2, 1.25, 0.72, 1.12, 1.95, 0.08, 0.015), 0.04);
            // the sockets, the nostrils and the hollow behind the eye
            d = -Hand.blendShapes(-d, Math.Sqrt(sq(px - 0.46) + sq(yy - 0.6) + sq(z - 0.02)) - 0.27, 0.05);
            d = -Hand.blendShapes(-d, Math.Sqrt(sq(px - 0.13) + sq(yy - 0.42) + sq(z + 1.4)) - 0.08, 0.05);
            d = -Hand.blendShapes(-d, Math.Sqrt(sq(px - 0.66) + sq(yy - 0.4) + sq(z - 0.92)) - 0.22, 0.05);
            return d;
        }
        double jaw(double x, double yy, double z)
        {
            double px = Math.Abs(x);
            double d = capsule(px, yy, z, 0.52, -0.1, 0.95, 0.14, -0.2, -1.32, 0.13, 0.09);
            d = Hand.blendShapes(d, capsule(px, yy, z, 0.52, -0.1, 0.95, 0.58, 0.22, 1.05, 0.12, 0.09), 0.1);
            d = Hand.blendShapes(d, capsule(px, yy, z, 0, -0.2, -1.35, 0.14, -0.2, -1.32, 0.09, 0.09), 0.1);
            return d;
        }
        var headGeo = Hand.solidSurface(head, V(-1.1, -0.4, -1.9), V(1.1, 1.5, 2.1), 0.045);
        var jawGeo = Hand.solidSurface(jaw, V(-0.85, -0.5, -1.6), V(0.85, 0.45, 1.25), 0.045);
        THREE.BufferGeometry tooth(double x, double y, double z, double len, double r, bool down, double lean)
        {
            var t = new THREE.ConeGeometry(r, len, 7);
            t.translate(0, len / 2 - 0.04, 0); // the root sits just inside the bone
            t.rotateZ(lean);
            if (down) t.rotateX(Math.PI);
            t.translate(x, y, z);
            return t;
        }
        var upper = new List<THREE.BufferGeometry>();
        var lower = new List<THREE.BufferGeometry>();
        foreach (var s in new[] { -1, 1 })
        {
            for (int i = 0; i < 10; i++)
            {
                double u = i / 9.0;
                // along the underside of the snout, from the tip back to the cheek
                double z = -1.5 + u * 1.55;
                double t = (0.2 - z) / 1.7;
                double axisY = 0.35 - 0.15 * t;
                double r = 0.42 - 0.22 * t;
                double big = i == 2 ? 1.5 : 1;
                upper.Add(tooth(s * r * 0.72, axisY - r * 0.62, z, (0.2 + 0.06 * (1 - u)) * big, 0.042 * big, true, s * 0.12));
                // along the top of the lower jaw
                double jz = -1.3 + u * 1.5;
                double k = (0.95 - jz) / 2.27;
                lower.Add(tooth(s * (0.52 - 0.38 * k), -0.1 - 0.1 * k + (0.13 - 0.04 * k) * 0.7, jz, (0.16 + 0.05 * (1 - u)) * big, 0.036 * big, false, -s * 0.1));
            }
        }
        skullGeo = new SkullGeo
        {
            head = headGeo, jaw = jawGeo,
            upper = THREE.BufferGeometryUtils.mergeGeometries(upper), lower = THREE.BufferGeometryUtils.mergeGeometries(lower),
        };
        return skullGeo;
    }

    /// <summary>The great skull, with its horns and teeth. It is about four metres long at scale 1, and faces -z.</summary>
    public static THREE.Group buildMonsterSkull()
    {
        var parts = skullParts();
        var g = new THREE.Group();
        var bone = new THREE.MeshStandardMaterial { color = BONE, roughness = 0.85 };
        var enamel = new THREE.MeshStandardMaterial { color = 0xf4eedd, roughness = 0.5 };
        var head = new THREE.Mesh(parts.head, bone);
        var upper = new THREE.Mesh(parts.upper, enamel);
        head.castShadow = true;
        head.receiveShadow = true;
        g.add(head, upper);
        // the lower jaw hangs open from a hinge at the back of the skull, and its teeth go with it
        var hinge = new THREE.Group();
        hinge.position.set(0, -0.1, 0.95);
        hinge.rotation.x = -0.2;
        var jaw = new THREE.Mesh(parts.jaw, bone);
        var lower = new THREE.Mesh(parts.lower, enamel);
        jaw.position.set(0, 0.1, -0.95);
        lower.position.copy(jaw.position);
        jaw.castShadow = true;
        jaw.receiveShadow = true;
        hinge.add(jaw, lower);
        g.add(hinge);
        // the dark inside the sockets
        var dark = new THREE.MeshBasicMaterial { color = 0x14100c };
        foreach (var s in new[] { -1, 1 })
        {
            var socket = new THREE.Mesh(new THREE.SphereGeometry(0.2, 12, 8), dark);
            socket.position.set(s * 0.34, 0.6, 0.06);
            g.add(socket);
        }
        return g;
    }

    /// <summary>How high the sand is at a point: it heaps up here and there, then runs down into the sea.</summary>
    private static double sandAt(double x, double z) =>
        CAVE_Y + 0.12 * Math.Sin(x * 0.7 + z * 0.3) + 0.09 * Math.Sin(z * 0.9 - x * 0.2) - Math.Max(0, x - WATER_X + 2) * 0.3;

    /// <summary>
    /// The ground as it is drawn. Where anyone can walk it is the sand (<see cref="sandAt"/>); past the water's edge the bed
    /// runs on as a shallow shelf across the pool inside the cave, so the sea lies clear and pale over it, and falls away
    /// beyond the mouth.
    /// </summary>
    private static double bedAt(double x, double z) =>
        x <= WATER_X ? sandAt(x, z) : sandAt(WATER_X, z) - (x - WATER_X) * 0.07 - sq(Math.Max(0, x - 37)) * 0.05;

    /// <summary>The gold has slumped into several overlapping piles, the way loose coins do, rather than one smooth dome.</summary>
    private static readonly (double x, double z, double a, double w)[] PILES =
    {
        (0, 0, 1.45, 2.3),
        (-1.7, 1.1, 0.95, 1.5),
        (1.6, -1.1, 0.9, 1.5),
        (0.8, 2, 0.6, 1.2),
        (-1, -1.9, 0.55, 1.2),
    };

    /// <summary>How high the heap stands at a point, measured from the middle of the heap.</summary>
    private static double heapHeight(double dx, double dz)
    {
        double h = 0;
        foreach (var (x, z, a, w) in PILES) h += a * Math.Exp(-(sq(dx - x) + sq(dz - z)) / (w * w));
        return h + 0.035 * Math.Sin(dx * 5.3 + dz * 2.1) * Math.Min(1, h * 2);
    }

    /// <summary>The top of what lies at a point of the floor while the hoard is there: the sand, and the gold on it.</summary>
    private static double goldTop(double x, double z) => sandAt(x, z) + heapHeight(x - HOARD.x, z - HOARD.z);

    /// <summary>How far the rock stands in or out in a direction from the middle of the dome: big lumps, with smaller ones on them.</summary>
    private static double lumps(double x, double y, double z) =>
        Math.Max(-0.1, 0.17 * noise3(x * 2.3 + 11, y * 2.3 + 5, z * 2.3 + 7) + 0.09 * noise3(x * 5.1 + 3, y * 5.1 + 17, z * 5.1 + 29) + 0.04 * noise3(x * 11.7 + 41, y * 11.7 + 13, z * 11.7 + 2)
            + 0.014 * noise3(x * 27 + 8, y * 27 + 3, z * 27 + 19) + 0.01 * Math.Sin(y * 46 + 3 * noise3(x * 3 + 2, y * 3 + 9, z * 3 + 5)));

    /// <summary>Where the rock stands in a direction (a point of the unit ball) from the middle of the dome.</summary>
    private static THREE.Vector3 rockAt(double x, double y, double z)
    {
        double bump = 1 + lumps(x, y, z);
        double wy = CAVE_Y - 0.6 + y * 8 * bump, wz = 0.5 + z * 12 * bump;
        // the west end is cut back to a wall, so the stair from the door comes out at its foot: flat round the doorway and
        // the torches beside it, and rough rock again further along it and higher up
        double away = Math.Max(Math.Abs(wz - 0.5) - 4.3, wy - CAVE_Y - 3.9);
        double wall = PORTAL_X + 0.12 * Math.Sin(z * 9 + y * 7) + 0.75 * smooth(away / 2.5) * (0.5 + 0.5 * noise3(wz * 0.55 + 3, wy * 0.55 + 11, 7));
        return new THREE.Vector3(Math.Max(25 + x * 14.5 * bump, wall), wy, wz);
    }

    /// <summary>True in the directions where the dome is broken open to the sea: a wide, low arch with a ragged edge.</summary>
    private static bool mouth(double x, double y, double z) =>
        x > 0.3 && sq(z / 0.6) + sq(y / 0.64) < 1 + 0.18 * noise3(z * 4 + 9, y * 4 + 2, 5);

    /// <summary>True where someone can stand, or within `grow` of it.</summary>
    private static bool walked(double x, double z, double grow) =>
        x < WATER_X + grow && sq((x - CAVE.x) / (CAVE.rx + grow)) + sq((z - CAVE.z) / (CAVE.rz + grow)) < 1;

    /// <summary>True inside a chest or the stack of bars (or within `grow` of them), where nothing loose can lie.</summary>
    private static bool taken(double x, double z, double grow = 0.02)
    {
        bool inside(double cx, double cz, double rot, double halfL, double halfD)
        {
            double dx = x - cx, dz = z - cz;
            double c = Math.Cos(rot), s = Math.Sin(rot);
            return Math.Abs(dx * c - dz * s) < halfL + grow && Math.Abs(dx * s + dz * c) < halfD + grow;
        }
        foreach (var (cx, cz, rot) in CHESTS) if (inside(cx, cz, rot, CHEST_L / 2, CHEST_D / 2)) return true;
        return inside(BARS.x, BARS.z, BARS.rot, 0.7, 0.52);
    }

    private static readonly THREE.Vector3 UP = new THREE.Vector3(0, 1, 0);

    /// <summary>
    /// Lays `d` on a surface at a point: flat against the slope there, turned any way round, and tipped by up to `tip`.
    /// Returns its matrix.
    /// </summary>
    private static THREE.Matrix4 lay(THREE.Object3D d, Func<double, double, double> top, double x, double z, double lift, double tip, Func<double> rnd, double size = 1)
    {
        const double e = 0.06;
        var n = new THREE.Vector3(top(x - e, z) - top(x + e, z), 2 * e, top(x, z - e) - top(x, z + e)).normalize();
        d.position.set(x, top(x, z) + lift, z);
        d.quaternion.setFromUnitVectors(UP, n);
        d.rotateY(rnd() * 6.28);
        d.rotateX((rnd() - 0.5) * tip);
        d.scale.setScalar(size);
        d.updateMatrix();
        return d.matrix;
    }

    /// <summary>Stands `d` at a place, turned and scaled as given. Returns its matrix.</summary>
    private static THREE.Matrix4 stand(THREE.Object3D d, double x, double y, double z, double rx = 0, double ry = 0, double rz = 0, double sx = 1, double sy = 1, double sz = 1)
    {
        d.position.set(x, y, z);
        d.rotation.set(rx, ry, rz);
        d.scale.set(sx, sy, sz);
        d.updateMatrix();
        return d.matrix;
    }

    private static readonly THREE.Color GOLD_BRIGHT = new THREE.Color(0xf6c94f), GOLD_DEEP = new THREE.Color(0xc98a1c), SILVER = new THREE.Color(0xd5dade);

    /// <summary>One coin's colour: most are gold, bright or deep, and a few are silver.</summary>
    private static THREE.Color coinTint(THREE.Color o, Func<double> rnd)
    {
        double k = rnd(), v = 0.86 + 0.14 * rnd();
        if (rnd() < 0.03) return o.copy(SILVER).multiplyScalar(v);
        return o.copy(GOLD_BRIGHT).lerp(GOLD_DEEP, k * k).multiplyScalar(v);
    }

    /// <summary>A coin: a thin many-sided disc. Its corners are shared, as the gold's material shades each face flat by itself.</summary>
    private static THREE.BufferGeometry coinShape(double r, double thick, int sides)
    {
        var pos = new float[sides * 2 * 3];
        var nor = new float[sides * 2 * 3];
        for (int i = 0; i < sides; i++)
        {
            double a = (double)i / sides * Math.PI * 2;
            for (int k = 0; k < 2; k++)
            {
                int o = (k * sides + i) * 3;
                pos[o] = (float)(Math.Cos(a) * r);
                pos[o + 1] = (float)(k == 0 ? thick / 2 : -thick / 2);
                pos[o + 2] = (float)(Math.Sin(a) * r);
                nor[o + 1] = k == 0 ? 1 : -1;
            }
        }
        var idx = new List<int>();
        for (int i = 1; i < sides - 1; i++)
        {
            idx.Add(0); idx.Add(i + 1); idx.Add(i);
            idx.Add(sides); idx.Add(sides + i); idx.Add(sides + i + 1);
        }
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            idx.Add(i); idx.Add(j); idx.Add(sides + i);
            idx.Add(j); idx.Add(sides + j); idx.Add(sides + i);
        }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.BufferAttribute(pos, 3));
        g.setAttribute("normal", new THREE.BufferAttribute(nor, 3));
        g.setIndex(idx);
        return g;
    }

    /// <summary>A cut stone, one across: a flat table over a slanting crown, and a point below.</summary>
    private static THREE.BufferGeometry gemShape() => turned(8, 0, -0.9, 1, 0, 1, 0.1, 0.52, 0.5, 0, 0.5);

    /// <summary>A bar of gold as it comes from the mould: narrower on top than underneath.</summary>
    private static THREE.BufferGeometry ingotShape()
    {
        var g = new THREE.BoxGeometry(0.4, 0.105, 0.17);
        var p = g.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            if (p.getY(i) < 0) continue;
            p.setX(i, p.getX(i) * 0.86);
            p.setZ(i, p.getZ(i) * 0.72);
        }
        g.computeVertexNormals();
        return g;
    }

    /// <summary>A boulder: a lumpy ball, flatter than it is wide. Each seed gives another.</summary>
    private static THREE.BufferGeometry boulder(double seed)
    {
        var g = new THREE.IcosahedronGeometry(1, 1);
        var p = g.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            // a corner is shared by several faces: rounded, so each of them puts it in the same place
            double x = Math.Round(p.getX(i) * 1e4) / 1e4, y = Math.Round(p.getY(i) * 1e4) / 1e4, z = Math.Round(p.getZ(i) * 1e4) / 1e4;
            double r = 1 + 0.3 * noise3(x * 1.6 + seed, y * 1.6 + seed * 0.7, z * 1.6 - seed) + 0.12 * noise3(x * 3.9 - seed, y * 3.9 + 5, z * 3.9 + seed * 1.3);
            p.setXYZ(i, x * r, y * r * 0.72, z * r);
            // its faces are shaded flat by the material; the corners carry the way out, so its shadow has no cracks (see buildRock)
            g.attributes.normal.setXYZ(i, x, y, z);
        }
        return g;
    }

    /// <summary>What the cave's small things are gathered into while it is built: one mesh for each kind of stuff.</summary>
    private class Stuff
    {
        /// <summary>the hoard, which goes when the gold is taken</summary>
        public readonly Soup coins = new Soup(), plate = new Soup(), gems = new Soup(), pearls = new Soup();
        /// <summary>what is left lying on the sand afterwards</summary>
        public readonly Soup leftCoins = new Soup(), leftGems = new Soup();
        /// <summary>what stays whatever happens: the chests, and the loose rock</summary>
        public readonly Soup wood = new Soup(), iron = new Soup(), rock = new Soup();
        public readonly THREE.Object3D d = new THREE.Object3D();
        public readonly THREE.Color tint = new THREE.Color();
        public readonly THREE.Matrix4 m = new THREE.Matrix4();
        /// <summary>the painted coins of the heap's body, which the chests are filled with too</summary>
        public THREE.MeshStandardMaterial piled;
    }

    private class Glint
    {
        public THREE.Sprite sprite;
        public double speed, phase, size;
    }

    public readonly THREE.Group group = new THREE.Group();
    public readonly List<Solid> colliders = new List<Solid>();
    /// <summary>the gold and everything that goes with it when it is taken</summary>
    private readonly THREE.Group hoard = new THREE.Group();
    /// <summary>what is left once it has been carried off</summary>
    private readonly THREE.Group leavings = new THREE.Group();
    /// <summary>the church bell, half sunk in the gold; it settles onto the sand once the gold is taken</summary>
    private THREE.Mesh bell;
    private readonly THREE.PointLight daylight;
    /// <summary>lights that can go off when the player is back in the stone room</summary>
    public readonly List<THREE.PointLight> lights = new List<THREE.PointLight>();
    private readonly List<(THREE.Sprite sprite, double speed)> clouds = new List<(THREE.Sprite, double)>();
    private readonly List<Glint> glints = new List<Glint>();
    private THREE.Object3D shark;

    /// <summary>
    /// What of the cave moves or changes once built, for the cellar to keep its GameObjects in line (unity/UI_PLAN.md B1):
    /// the drifting clouds, the shark out in the bay, the hoard (or what is left of it), its glints and its bell, and the lights.
    /// </summary>
    internal IEnumerable<THREE.Object3D> Moving()
    {
        foreach (var (sprite, _) in clouds) yield return sprite;
        if (shark != null) yield return shark;
        yield return hoard;
        yield return leavings;
        foreach (var g in glints) yield return g.sprite;
        if (bell != null) yield return bell;
        foreach (var l in lights) yield return l;
    }

    public SeaCave()
    {
        var st = new Stuff();
        buildRock();
        buildSand();
        buildBones();
        buildHoard(st);
        buildChests(st);
        buildLeavings(st);
        buildRubble(st);
        buildBell();
        buildGlints();
        // -- each kind of stuff is one mesh
        // gold shows its colour in what it mirrors, so the coins and the plate are nearly all metal; the little light of
        // their own keeps the ones turned away from every lamp from going black
        var coinMat = new THREE.MeshStandardMaterial { vertexColors = true, flatShading = true, roughness = 0.3, metalness = 0.8, emissive = 0x2c1c03, emissiveIntensity = 0.5 };
        var plateMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.28, metalness = 0.85, emissive = 0x2c1c03, emissiveIntensity = 0.4 };
        var gemMat = new THREE.MeshStandardMaterial { vertexColors = true, flatShading = true, roughness = 0.08, metalness = 0.3 };
        var pearlMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.25, metalness = 0.15 };
        var woodMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.85 };
        var ironMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.5, metalness = 0.65 };
        var stoneMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.95, flatShading = true };
        void mesh(Soup s, THREE.Material m, THREE.Object3D into, bool cast)
        {
            if (s.empty) return;
            into.add(new THREE.Mesh(s.geometry(), m) { castShadow = cast, receiveShadow = true });
        }
        mesh(st.coins, coinMat, hoard, false);
        mesh(st.plate, plateMat, hoard, true);
        mesh(st.gems, gemMat, hoard, false);
        mesh(st.pearls, pearlMat, hoard, false);
        mesh(st.leftCoins, coinMat, leavings, false);
        mesh(st.leftGems, gemMat, leavings, false);
        mesh(st.wood, woodMat, group, true);
        mesh(st.iron, ironMat, group, true);
        mesh(st.rock, stoneMat, group, true);
        leavings.visible = false;
        group.add(hoard, leavings);
        colliders.Add(new Solid { x = HOARD.x, z = HOARD.z, r = HOARD.r * 0.72 });
        colliders.Add(new Solid { x = BARS.x, z = BARS.z, r = 1 });
        foreach (var (x, z, _) in CHESTS) colliders.Add(new Solid { x = x, z = z, r = 1 });
        // warm light on the gold, cold daylight from the sea
        var warm = new THREE.PointLight(0xffc268, 26, 16, 2);
        warm.position.set(HOARD.x - 3, CAVE_Y + 3.2, HOARD.z);
        daylight = new THREE.PointLight(0x8fd8ff, 40, 34, 2);
        daylight.position.set(31, CAVE_Y + 2.6, 0.5);
        group.add(warm, daylight);
        lights.Add(warm);
        lights.Add(daylight);
    }

    /// <summary>
    /// A rough dome of rock with its far end broken open to the sea: plain faces, each a shade of its own, in beds of
    /// lighter and darker stone.
    /// </summary>
    private void buildRock()
    {
        // fine enough that the rock reads as worn stone, rounded by the sea, and not as flat facets
        var ball = new THREE.IcosahedronGeometry(1, 36).attributes.position;
        var pos = new List<float>();
        var col = new List<float>();
        var nor = new List<float>();
        var dark = new THREE.Color(0x6e4a2e);
        var light = new THREE.Color(0xb08052);
        var ochre = new THREE.Color(0xc8985a);
        var sandy = new THREE.Color(0xb7a07c);
        var wet = new THREE.Color(0x4a3624);
        // a corner is shared by several faces: worked out once, so each of them has it in the same place, facing the same
        // way and of the same colour (the rock is shaded smooth, its beds of colour running through it unbroken)
        var made = new Dictionary<(int, int, int), (THREE.Vector3 at, THREE.Vector3 n, THREE.Color c)>();
        (THREE.Vector3 at, THREE.Vector3 n, THREE.Color c) cornerAt(double x, double y, double z)
        {
            var key = ((int)Math.Round(x * 1e5), (int)Math.Round(y * 1e5), (int)Math.Round(z * 1e5));
            if (made.TryGetValue(key, out var have)) return have;
            var at = rockAt(x, y, z);
            // the way the rock faces here, out of the cave: from its slope a little to either side
            var d = new THREE.Vector3(x, y, z);
            var t1 = (Math.Abs(y) < 0.9 ? new THREE.Vector3(0, 1, 0) : new THREE.Vector3(1, 0, 0)).cross(d).normalize();
            var t2 = d.clone().cross(t1).normalize();
            const double E = 0.012;
            THREE.Vector3 off(THREE.Vector3 t, double k)
            {
                var q = d.clone().addScaledVector(t, k).normalize();
                return rockAt(q.x, q.y, q.z);
            }
            var n = off(t1, E).sub(off(t1, -E)).cross(off(t2, E).sub(off(t2, -E))).normalize();
            if (n.dot(d) < 0) n.negate();
            double up = at.y - CAVE_Y;
            // beds of lighter and darker stone, lying nearly level and wandering a little
            double bed = up * 0.9 + 0.35 * noise3(x * 2.1 + 1, y * 2.1 + 8, z * 2.1 + 4);
            var shade = new THREE.Color().copy(dark).lerp(light, 0.5 + 0.5 * Math.Sin(bed * 3.4));
            shade.lerp(ochre, 0.55 * smooth((Math.Sin(bed * 0.9 + 2) - 0.6) / 0.25));
            // mottled, as weathered stone is, and darker back in its hollows
            shade.multiplyScalar(0.94 + 0.07 * noise3(x * 23 + 5, y * 23 + 1, z * 23 + 9) + 0.04 * noise3(x * 47 + 2, y * 47 + 31, z * 47 + 6));
            shade.multiplyScalar(1 - 0.18 * smooth((lumps(x, y, z) - 0.02) / 0.2));
            // dusted with sand at its foot, dark and wet where the sea reaches it, and dimmer up under the roof
            shade.lerp(sandy, 0.4 * (1 - smooth(up / 0.9)) * (1 - smooth((at.x - 28) / 3)));
            shade.lerp(wet, 0.7 * smooth((at.x - 28.5) / 3) * (1 - smooth((up + 0.2) / 1.5)));
            shade.multiplyScalar(1 - 0.2 * smooth((up - 2) / 5));
            return made[key] = (at, n, shade);
        }
        var corner = new (THREE.Vector3 at, THREE.Vector3 n, THREE.Color c)[3];
        for (int f = 0; f < ball.count / 3; f++)
        {
            double cy = 0;
            bool open = true;
            for (int k = 0; k < 3; k++)
            {
                int i = f * 3 + k;
                double x = Math.Round(ball.getX(i) * 1e5) / 1e5, y = Math.Round(ball.getY(i) * 1e5) / 1e5, z = Math.Round(ball.getZ(i) * 1e5) / 1e5;
                cy += y / 3;
                open &= mouth(x, y, z);
                corner[k] = cornerAt(x, y, z);
            }
            // the dome ends a little under the sand, and its far end is broken open to the sea
            if (cy < -0.2 || open) continue;
            for (int k = 0; k < 3; k++)
            {
                pos.Add((float)corner[k].at.x);
                pos.Add((float)corner[k].at.y);
                pos.Add((float)corner[k].at.z);
                col.Add((float)corner[k].c.r);
                col.Add((float)corner[k].c.g);
                col.Add((float)corner[k].c.b);
                nor.Add((float)corner[k].n.x);
                nor.Add((float)corner[k].n.y);
                nor.Add((float)corner[k].n.z);
            }
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pos.ToArray(), 3));
        geo.setAttribute("color", new THREE.BufferAttribute(col.ToArray(), 3));
        // the corners face out of the cave, the same for all the faces that meet at one: a shadow is drawn with each corner
        // pushed along that, and corners pushed apart would let lines of sunlight in along every edge
        geo.setAttribute("normal", new THREE.BufferAttribute(nor.ToArray(), 3));
        var rockMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.95, side = THREE.Side.BackSide };
        // the doorway: the rock simply is not there inside the opening of the stair (the discard lives in the Cozy/CaveRock shader)
        rockMat.customShader = "Cozy/CaveRock";
        var rock = new THREE.Mesh(geo, rockMat);
        // it keeps the sun off the cave: the day comes in at the mouth, and the low sun of the evening reaches the gold
        rock.castShadow = true;
        rock.receiveShadow = true;
        group.add(rock);
    }

    private void buildSand()
    {
        var geo = new THREE.PlaneGeometry(31, 30, 62, 60);
        geo.rotateX(-Math.PI / 2);
        geo.translate(13 + 31 / 2.0, 0, 0.5);
        var pos = geo.attributes.position;
        var col = new float[pos.count * 3];
        var dry = new THREE.Color(0xc9b08a);
        var damp = new THREE.Color(0x9a8362);
        var tone = new THREE.Color();
        for (int i = 0; i < pos.count; i++)
        {
            double x = pos.getX(i), z = pos.getZ(i), y = bedAt(x, z);
            pos.setY(i, y);
            // dark and wet where the sea washes it, and under the water
            tone.copy(dry).lerp(damp, 1 - smooth((y - WATER_Y - 0.03) / 0.3)).multiplyScalar(0.97 + 0.05 * noise3(x * 0.8, 3, z * 0.8));
            col[i * 3] = (float)tone.r;
            col[i * 3 + 1] = (float)tone.g;
            col[i * 3 + 2] = (float)tone.b;
        }
        geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
        geo.computeVertexNormals();
        var sand = new THREE.Mesh(geo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 1 });
        sand.receiveShadow = true;
        group.add(sand);
    }

    /// <summary>
    /// The grid of the sea beyond the mouth: fine where the water meets the cave's sand, coarser and coarser out to the
    /// horizon. Each point knows how deep the water under it is (aDepth), so the sea is clear and pale over the sand at
    /// its edge, lies still there, and washes it with foam (Cozy/Ocean).
    /// </summary>
    public static THREE.BufferGeometry seaGrid()
    {
        var xs = new List<double>();
        var zs = new List<double>();
        for (int i = 0; i <= 36; i++) xs.Add(28 + i * 0.5);
        for (double step = 0.7, x = 46.7; ; step *= 1.3, x += step)
        {
            xs.Add(Math.Min(x, 740));
            if (x >= 740) break;
        }
        for (int i = 0; i <= 72; i++) zs.Add(-17.5 + i * 0.5);
        for (double step = 0.7, o = 18.7; ; step *= 1.3, o += step)
        {
            double far = Math.Min(o, 460);
            zs.Insert(0, 0.5 - far);
            zs.Add(0.5 + far);
            if (o >= 460) break;
        }
        int nx = xs.Count, nz = zs.Count;
        var pos = new float[nx * nz * 3];
        var nor = new float[nx * nz * 3];
        var depth = new float[nx * nz];
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
        {
            int k = j * nx + i;
            pos[k * 3] = (float)xs[i];
            pos[k * 3 + 2] = (float)zs[j];
            nor[k * 3 + 1] = 1;
            depth[k] = (float)Math.Min(30, Math.Max(-1, WATER_Y - bedAt(xs[i], zs[j])));
        }
        var idx = new List<int>();
        for (int j = 0; j < nz - 1; j++)
        for (int i = 0; i < nx - 1; i++)
        {
            int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1;
            idx.Add(a); idx.Add(c); idx.Add(b);
            idx.Add(b); idx.Add(c); idx.Add(d);
        }
        var geo = new THREE.BufferGeometry();
        geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
        geo.setAttribute("normal", new THREE.BufferAttribute(nor, 3));
        geo.setAttribute("aDepth", new THREE.BufferAttribute(depth, 1));
        geo.setIndex(idx);
        return geo;
    }

    /// <summary>The real sea, seen through the mouth of the cave: a sheet of it laid over <see cref="seaGrid"/>.</summary>
    public void addSea(THREE.Mesh sheet)
    {
        sheet.position.set(0, WATER_Y, 0);
        group.add(sheet);
    }

    /// <summary>The sky's own clouds, drifting low enough over the water to be seen from in here.</summary>
    public void addClouds(IList<THREE.SpriteMaterial> mats)
    {
        var rand = rng(29);
        for (int i = 0; i < 9; i++)
        {
            var sprite = new THREE.Sprite(mats[i % mats.Count]);
            sprite.scale.set(55 + rand() * 60, 16 + rand() * 12, 1);
            sprite.position.set(120 + rand() * 170, 24 + rand() * 40, -130 + rand() * 260);
            group.add(sprite);
            clouds.Add((sprite, 0.8 + rand() * 1.2));
        }
    }

    /// <summary>One shark, cruising to and fro beyond the mouth of the cave.</summary>
    public void addShark(THREE.Object3D model)
    {
        // a copy of just its shape: the original is tied to the game's targets, and this one is only for looking at
        THREE.Object3D copy(THREE.Object3D o)
        {
            THREE.Object3D c = o is THREE.Mesh m ? (m.materials != null ? new THREE.Mesh(m.geometry, m.materials) : new THREE.Mesh(m.geometry, m.material)) : new THREE.Group();
            c.position.copy(o.position);
            c.quaternion.copy(o.quaternion);
            c.scale.copy(o.scale);
            foreach (var k in o.children.ToList()) c.add(copy(k));
            return c;
        }
        shark = copy(model);
        group.add(shark);
    }

    /// <summary>The skeleton lies in a long curve around the back of the cave, its ribs standing up out of the sand.</summary>
    private void buildBones()
    {
        var spine = new THREE.CatmullRomCurve3(new[]
        {
            new THREE.Vector3(17.3, CAVE_Y + 1.1, -4.3),
            new THREE.Vector3(19.5, CAVE_Y + 2.1, -5.8),
            new THREE.Vector3(22.5, CAVE_Y + 2.7, -6.3),
            new THREE.Vector3(25.5, CAVE_Y + 2.5, -5.9),
            new THREE.Vector3(28, CAVE_Y + 1.6, -4.6),
            new THREE.Vector3(29.4, CAVE_Y + 0.7, -2.4),
            new THREE.Vector3(29, CAVE_Y + 0.25, -0.2),
        });
        var parts = new List<THREE.BufferGeometry>();
        var up = new THREE.Vector3(0, 1, 0);
        // past the last rib nothing holds the backbone up: the tail has slumped, and lies along the sand
        THREE.Vector3 spineAt(double u)
        {
            u = Math.Min(1, Math.Max(0, u));
            var at = spine.getPointAt(u);
            double rest = sandAt(at.x, at.z) + 0.3 * (1 - u * 0.78);
            at.y += (Math.Min(at.y, rest) - at.y) * smooth((u - 0.7) / 0.2);
            return at;
        }
        // the backbone, knob by knob on its cord, getting smaller toward the tail
        const int knobs = 46;
        THREE.Vector3 last = null;
        for (int i = 0; i <= knobs; i++)
        {
            double u = (double)i / knobs;
            var at = spineAt(u);
            var dir = spineAt(u + 0.004).sub(spineAt(u - 0.004)).normalize();
            double r = 0.34 * (1 - u * 0.78);
            var knob = new THREE.CylinderGeometry(r, r * 0.92, 0.3 - u * 0.12, 10);
            knob.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(up, dir));
            knob.translate(at.x, at.y, at.z);
            parts.Add(knob);
            if (last != null)
            {
                var gap = at.clone().sub(last);
                var cord = new THREE.CylinderGeometry(r * 0.5, r * 0.52, gap.length(), 7);
                cord.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(up, gap.clone().normalize()));
                cord.translate((at.x + last.x) / 2, (at.y + last.y) / 2, (at.z + last.z) / 2);
                parts.Add(cord);
            }
            last = at;
            if (u < 0.72)
            {
                var spike = new THREE.ConeGeometry(0.1 * (1 - u * 0.6), 0.75 * (1 - u * 0.6), 6);
                spike.translate(at.x, at.y + 0.42 * (1 - u * 0.5), at.z);
                parts.Add(spike);
            }
        }
        // the ribs arch out and down on both sides, longest in the middle
        for (int i = 0; i < 13; i++)
        {
            double u = 0.1 + i / 12.0 * 0.58;
            var at = spine.getPointAt(u);
            var dir = spine.getTangentAt(u);
            var side = new THREE.Vector3().crossVectors(dir, up).normalize();
            double size = (1.4 + 1.5 * Math.Sin(i / 12.0 * Math.PI)) * 1.05;
            foreach (var s in new[] { -1, 1 })
            {
                var pts = new[] { 0, 0.3, 0.6, 0.85, 1 }.Select(k =>
                {
                    double o = Math.Sin(k * Math.PI * 0.62) * size * 1.2;
                    double y = Math.Max(sandAt(at.x, at.z) - 0.1, at.y + Math.Sin(k * 1.4) * size * 0.2 - k * k * (at.y - CAVE_Y + 0.3));
                    return at.clone().addScaledVector(side, s * o).setY(y);
                }).ToList();
                parts.Add(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts), 14, 0.1 - i * 0.002, 7));
            }
            colliders.Add(new Solid { x = at.x, z = at.z, r = 2.1 });
        }
        var merged = THREE.BufferGeometryUtils.mergeGeometries(parts.Select(p => p.index != null ? p.toNonIndexed() : p).Select(p =>
        {
            p.deleteAttribute("uv");
            return p;
        }).ToList());
        // weathered pale above, stained by the sand they stand in
        var at0 = merged.attributes.position;
        var col = new float[at0.count * 3];
        var pale = new THREE.Color(BONE);
        var stained = new THREE.Color(0xae9a76);
        var tone = new THREE.Color();
        for (int i = 0; i < at0.count; i++)
        {
            tone.copy(stained).lerp(pale, smooth((at0.getY(i) - sandAt(at0.getX(i), at0.getZ(i))) / 1.3));
            col[i * 3] = (float)tone.r;
            col[i * 3 + 1] = (float)tone.g;
            col[i * 3 + 2] = (float)tone.b;
        }
        merged.setAttribute("color", new THREE.BufferAttribute(col, 3));
        var bones = new THREE.Mesh(merged, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.85 });
        bones.castShadow = true;
        bones.receiveShadow = true;
        group.add(bones);
        // the skull rests on the sand at the end of the neck, jaw open toward whoever comes in
        var skull = buildMonsterSkull();
        skull.scale.setScalar(1.25);
        skull.position.set(15.9, CAVE_Y + 0.72, -2.9);
        skull.rotation.set(0, Math.PI * 0.72, 0.12);
        group.add(skull);
        colliders.Add(new Solid { x = 15.9, z = -2.9, r = 2.2 });
    }

    /// <summary>
    /// The hoard: a mound of piled coins with thousands of loose ones lying close over it, cut stones and strings of
    /// pearls among them, cups, dishes and candlesticks half sunk in it, a crown, and the town's bars stacked at its foot.
    /// </summary>
    private void buildHoard(Stuff st)
    {
        var rand = rng(41);
        Func<double, double, double> top = goldTop;
        // -- the body of the heap: coins painted thick on a mound, under the loose ones
        var body = new THREE.PlaneGeometry(12, 12, 90, 90);
        body.rotateX(-Math.PI / 2);
        body.translate(HOARD.x, 0, HOARD.z);
        var pos = body.attributes.position;
        for (int i = 0; i < pos.count; i++)
        {
            double x = pos.getX(i), z = pos.getZ(i);
            double h = heapHeight(x - HOARD.x, z - HOARD.z);
            pos.setY(i, sandAt(x, z) + (h < 0.03 ? -0.3 : h));
        }
        body.computeVertexNormals();
        var uv = body.attributes.uv;
        for (int i = 0; i < uv.count; i++) uv.setXY(i, uv.getX(i) * 7, uv.getY(i) * 7);
        var piled = coinTexture();
        st.piled = new THREE.MeshStandardMaterial { map = piled, roughness = 0.45, metalness = 0.65, emissive = 0x2a1b04, emissiveIntensity = 0.45 };
        hoard.add(new THREE.Mesh(body, st.piled) { castShadow = true, receiveShadow = true });

        // -- the loose coins: a layer lying close over the whole heap, thinning to nothing on the sand around it...
        var coin = coinShape(0.055, 0.011, 9);
        const double S = 0.092;
        for (double gx = -5.3; gx <= 5.3; gx += S)
        for (double gz = -5.3; gz <= 5.3; gz += S)
        {
            double dx = gx + (rand() - 0.5) * S * 0.9, dz = gz + (rand() - 0.5) * S * 0.9;
            double h = heapHeight(dx, dz);
            double keep = h > 0.07 ? 1 : h > 0.02 ? 0.55 : 0.1 * Math.Max(0, 1 - JS.Hypot(dx, dz) / 5.4);
            if (rand() > keep || taken(HOARD.x + dx, HOARD.z + dz)) continue;
            var m = lay(st.d, top, HOARD.x + dx, HOARD.z + dz, 0.008 + rand() * 0.012, h < 0.05 ? 0.2 : 0.55, rand);
            st.coins.add(coin, m, coinTint(st.tint, rand));
        }
        // ...a jumble thrown anyhow on top of those...
        for (int i = 0; i < 1500; i++)
        {
            double ang = rand() * Math.PI * 2, r = Math.Sqrt(rand()) * 3.7;
            double dx = Math.Cos(ang) * r, dz = Math.Sin(ang) * r;
            if (heapHeight(dx, dz) < 0.2) continue;
            var m = lay(st.d, top, HOARD.x + dx, HOARD.z + dz, 0.022 + rand() * 0.03, 1.5, rand);
            st.coins.add(coin, m, coinTint(st.tint, rand));
        }
        // ...and a few counted out into stacks on the sand, by whoever last sat here
        foreach (var (deg, r) in new[] { (20.0, 4.7), (84.0, 4.5), (108.0, 4.9), (158.0, 4.6), (226.0, 4.4), (252.0, 4.8), (291.0, 4.5), (322.0, 4.9), (346.0, 4.5) })
        {
            double x = HOARD.x + Math.Cos(deg * Math.PI / 180) * r, z = HOARD.z + Math.Sin(deg * Math.PI / 180) * r;
            if (taken(x, z, 0.15)) continue;
            int n = 5 + (int)(rand() * 11);
            double y = goldTop(x, z) + 0.008;
            for (int k = 0; k < n; k++)
            {
                double ox = (rand() - 0.5) * 0.008, oz = (rand() - 0.5) * 0.008;
                var m = stand(st.d, x + ox, y + k * 0.0115, z + oz, (rand() - 0.5) * 0.04, rand() * 6.28, (rand() - 0.5) * 0.04);
                st.coins.add(coin, m, coinTint(st.tint, rand));
            }
        }

        // -- cut stones among the coins, lighter on the table than down the point
        var gem = gemShape();
        var hues = new[] { 0xd0213f, 0x1fa565, 0x2f6fe0, 0x8a4fd0, 0xf0a52a, 0xe6f1f5 };
        Action<THREE.Vector3, THREE.Color> facet = (p, o) => o.multiplyScalar(0.62 + 0.5 * (p.y + 0.9) / 1.4);
        for (int i = 0; i < 120; i++)
        {
            double ang = rand() * Math.PI * 2, r = Math.Sqrt(rand()) * 3.5;
            double size = 0.03 + rand() * 0.026;
            var m = lay(st.d, top, HOARD.x + Math.Cos(ang) * r, HOARD.z + Math.Sin(ang) * r, size * 0.5, 1.3, rand, size);
            st.gems.add(gem, m, st.tint.set(hues[i % hues.Length]), facet);
        }

        // -- strings of pearls, lying where they slid
        var pearl = new THREE.SphereGeometry(0.015, 7, 5);
        var cream = new THREE.Color(0xf4eee2);
        for (int s = 0; s < 7; s++)
        {
            double ang = rand() * Math.PI * 2, r = 0.5 + rand() * 2.4;
            double x = HOARD.x + Math.Cos(ang) * r, z = HOARD.z + Math.Sin(ang) * r;
            double dir = rand() * Math.PI * 2, turn = (rand() - 0.5) * 0.5;
            for (int k = 0; k < 36; k++)
            {
                st.pearls.add(pearl, stand(st.d, x, goldTop(x, z) + 0.026, z), st.tint.copy(cream).multiplyScalar(0.9 + 0.1 * rand()));
                dir += turn * 0.2 + (rand() - 0.5) * 0.45;
                x += Math.Cos(dir) * 0.031;
                z += Math.Sin(dir) * 0.031;
            }
        }

        // -- the plate: each piece turned on a lathe, its outline running up the outside and back down the inside
        var chalice = turned(12, 0, 0, 0.075, 0, 0.08, 0.008, 0.06, 0.02, 0.022, 0.035, 0.016, 0.09, 0.03, 0.105, 0.016, 0.12, 0.016, 0.15, 0.05, 0.175, 0.078, 0.22, 0.085, 0.27,
            0.078, 0.27, 0.07, 0.225, 0.045, 0.185, 0, 0.175);
        var dish = turned(14, 0, 0, 0.07, 0, 0.1, 0.012, 0.19, 0.03, 0.2, 0.036, 0.19, 0.04, 0.1, 0.022, 0, 0.016);
        var candlestick = turned(10, 0, 0, 0.085, 0, 0.09, 0.012, 0.06, 0.03, 0.03, 0.05, 0.02, 0.1, 0.035, 0.12, 0.02, 0.14, 0.018, 0.28, 0.032, 0.3, 0.02, 0.32, 0.02, 0.345,
            0.06, 0.36, 0.062, 0.372, 0.028, 0.38, 0.028, 0.42, 0.02, 0.42, 0.02, 0.39, 0, 0.39);
        // the urn has a handle at each shoulder, and the crown a ring of points
        var whole = new THREE.Color(0xffffff);
        var none = new THREE.Matrix4();
        var urnParts = new Soup();
        urnParts.add(turned(12, 0, 0, 0.06, 0, 0.065, 0.015, 0.045, 0.035, 0.07, 0.07, 0.115, 0.14, 0.125, 0.2, 0.1, 0.26, 0.055, 0.3, 0.05, 0.33, 0.075, 0.36,
            0.065, 0.36, 0.042, 0.33, 0.046, 0.3, 0, 0.29), none, whole);
        foreach (var s in new[] { -1, 1 })
            urnParts.add(new THREE.TorusGeometry(0.045, 0.011, 6, 10, Math.PI), stand(st.d, s * 0.082, 0.275, 0, 0, 0, -s * Math.PI / 2), whole);
        var urn = urnParts.geometry();
        var crownParts = new Soup();
        crownParts.add(turned(16, 0.086, 0, 0.094, 0, 0.094, 0.055, 0.086, 0.055, 0.086, 0), none, whole);
        for (int i = 0; i < 8; i++)
        {
            double a = i / 8.0 * Math.PI * 2;
            crownParts.add(new THREE.ConeGeometry(0.017, 0.075, 4), stand(st.d, Math.Cos(a) * 0.09, 0.09, Math.Sin(a) * 0.09, 0, -a, 0), whole);
            if (i % 2 == 0) crownParts.add(new THREE.SphereGeometry(0.011, 6, 4), stand(st.d, Math.Cos(a) * 0.09, 0.134, Math.Sin(a) * 0.09), whole);
        }
        var crown = crownParts.geometry();
        var kinds = new[] { chalice, dish, chalice, candlestick, urn, chalice, dish, candlestick };
        var metals = new[] { 0xf2c245, 0xe9ae3a, 0xf2c245, 0xcfd6dc, 0xeab640 };
        for (int i = 0; i < 26; i++)
        {
            double ang = rand() * Math.PI * 2, r = 0.5 + rand() * 2.9;
            var kind = kinds[i % kinds.Length];
            // a dish lies as it fell; the tall things stand, lean or lie on their sides, sunk a little way in
            double tip = kind == dish ? 0.5 : rand() < 0.4 ? 0.5 : 3.1;
            var m = lay(st.d, top, HOARD.x + Math.Cos(ang) * r, HOARD.z + Math.Sin(ang) * r, kind == dish ? 0.005 : -0.03, tip, rand);
            st.plate.add(kind, m, st.tint.set(metals[i % metals.Length]).multiplyScalar(0.88 + 0.12 * rand()));
        }
        // the crown lies near the top, tipped toward the door, with four stones round its band
        {
            var m = lay(st.d, top, HOARD.x - 0.75, HOARD.z - 0.2, 0.012, 0.35, rand).clone();
            st.plate.add(crown, m, st.tint.set(0xf2c245));
            for (int i = 0; i < 4; i++)
            {
                double a = (i + 0.5) / 4.0 * Math.PI * 2;
                st.d.position.set(Math.Cos(a) * 0.096, 0.0275, Math.Sin(a) * 0.096);
                st.d.quaternion.setFromUnitVectors(UP, new THREE.Vector3(Math.Cos(a), 0, Math.Sin(a)));
                st.d.scale.setScalar(0.017);
                st.d.updateMatrix();
                st.gems.add(gem, st.m.multiplyMatrices(m, st.d.matrix), st.tint.set(hues[i % 3]), facet);
            }
        }

        // -- the town's forty bars, stacked as they were carried in, with a few slid off the pile
        var ingot = ingotShape();
        double floor = goldTop(BARS.x, BARS.z) - 0.02;
        double bc = Math.Cos(BARS.rot), bs = Math.Sin(BARS.rot);
        void bar(double lx, double ly, double lz, double yaw, double roll)
        {
            var m = stand(st.d, BARS.x + lx * bc + lz * bs, floor + ly, BARS.z - lx * bs + lz * bc, 0, BARS.rot + yaw, roll);
            st.plate.add(ingot, m, st.tint.copy(GOLD_BRIGHT).lerp(GOLD_DEEP, 0.2 + 0.35 * rand()));
        }
        for (int layer = 0; layer < 3; layer++)
        {
            int rows = 5 - layer;
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < rows; j++)
            {
                double lx = (i - 1) * 0.43 + (rand() - 0.5) * 0.02, lz = (j - (rows - 1) / 2.0) * 0.19 + (rand() - 0.5) * 0.012;
                bar(lx, 0.052 + layer * 0.107, lz, (rand() - 0.5) * 0.06, 0);
            }
        }
        bar(0.98, 0.052, 0.34, 0.9, 0);
        bar(-0.22, 0.052, 0.78, 1.3, 0);
        bar(1.02, 0.075, -0.38, -0.4, 0.42);
        bar(0.42, 0.052, -0.8, 0.2, 0);
    }

    /// <summary>
    /// Two sea chests thrown open: boxes of planks bound in iron, each with a vaulted lid of staves standing back on its
    /// hinge, and heaped to the top with coins while the hoard is there.
    /// </summary>
    private void buildChests(Stuff st)
    {
        var rand = rng(63);
        const double L = CHEST_L, D = CHEST_D, H = CHEST_H, T = CHEST_T;
        var unit = new THREE.BoxGeometry(1, 1, 1);
        var plank = new THREE.Color(0x6a4326);
        var inner = new THREE.Color(0x2b1b10);
        var black = new THREE.Color(0x3b3733);
        var stud = new THREE.Color(0x5e5850);
        var keyhole = new THREE.Color(0x0c0a08);
        var coin = coinShape(0.055, 0.011, 9);
        var gem = gemShape();
        var rivet = new THREE.SphereGeometry(0.015, 6, 4);
        var ring = new THREE.TorusGeometry(0.065, 0.011, 6, 12);
        var frame = new THREE.Object3D();
        var lid = new THREE.Object3D();
        var at = new THREE.Matrix4();
        var lidAt = new THREE.Matrix4();
        // a piece of the lid: an outline in the lid's end view (across from the hinge, and up), `wide` long, centred on `x`
        THREE.BufferGeometry lidPiece(List<THREE.Vector2> outline, double wide, double x)
        {
            var geo = new THREE.ExtrudeGeometry(new THREE.Shape(outline), new THREE.ExtrudeGeometryOptions { depth = wide, bevelEnabled = false });
            geo.rotateY(-Math.PI / 2);
            geo.translate(x + wide / 2, 0, 0);
            return geo;
        }
        // the part of the lid's arch between two angles, as thick as from `grow` to `grow - thick`
        List<THREE.Vector2> arc(double a0, double a1, double grow, double thick, int steps)
        {
            var o = new List<THREE.Vector2>();
            for (int i = 0; i <= steps; i++)
            {
                double a = a0 + (a1 - a0) * i / steps;
                o.Add(new THREE.Vector2(D / 2 + (D / 2 + grow) * Math.Cos(a), (0.3 + grow) * Math.Sin(a)));
            }
            for (int i = steps; i >= 0; i--)
            {
                double a = a0 + (a1 - a0) * i / steps;
                o.Add(new THREE.Vector2(D / 2 + (D / 2 + grow - thick) * Math.Cos(a), (0.3 + grow - thick) * Math.Sin(a)));
            }
            return o;
        }
        foreach (var (cx, cz, rot) in CHESTS)
        {
            frame.position.set(cx, sandAt(cx, cz), cz);
            frame.rotation.set(0, rot, 0);
            frame.updateMatrix();
            at.copy(frame.matrix);
            void box(Soup into, THREE.Matrix4 inFrame, THREE.Color c, double w, double h, double d, double px, double py, double pz) =>
                into.add(unit, st.m.multiplyMatrices(inFrame, stand(st.d, px, py, pz, 0, 0, 0, w, h, d)), c);
            THREE.Color wood() => st.tint.copy(plank).multiplyScalar(0.8 + 0.34 * rand());
            THREE.Color ironTone() => st.tint.copy(black).multiplyScalar(0.9 + 0.2 * rand());
            // the box: a bottom, and four planks to each side with the dark of the inside showing between them
            box(st.wood, at, wood(), L - T * 2, T, D - T * 2, 0, T / 2, 0);
            double ph = H / 4;
            foreach (var s in new[] { -1, 1 })
            {
                for (int i = 0; i < 4; i++)
                {
                    box(st.wood, at, wood(), L, ph - 0.008, T, 0, ph * (i + 0.5), s * (D - T) / 2);
                    box(st.wood, at, wood(), T, ph - 0.008, D - T * 2, s * (L - T) / 2, ph * (i + 0.5), 0);
                }
                box(st.wood, at, inner, L - T * 2, H - 0.01, 0.008, 0, H / 2, s * (D / 2 - T - 0.004));
                box(st.wood, at, inner, 0.008, H - 0.01, D - T * 2, s * (L / 2 - T - 0.004), H / 2, 0);
                // two iron straps round it, studded, and an iron at each corner
                foreach (var bx in new[] { -0.42, 0.42 })
                {
                    box(st.iron, at, ironTone(), 0.09, H + 0.004, 0.012, bx, H / 2, s * (D / 2 + 0.006));
                    foreach (var by in new[] { 0.1, 0.31, 0.52 })
                        st.iron.add(rivet, st.m.multiplyMatrices(at, stand(st.d, bx, by, s * (D / 2 + 0.013), 0, 0, 0, 1, 1, 0.5)), stud);
                }
                foreach (var e in new[] { -1, 1 })
                {
                    box(st.iron, at, ironTone(), 0.07, H, 0.012, e * (L / 2 - 0.035), H / 2, s * (D / 2 + 0.006));
                    box(st.iron, at, ironTone(), 0.012, H, 0.07, e * (L / 2 + 0.006), H / 2, s * (D / 2 - 0.035));
                }
                // a ring to carry it by at each end, on its plate
                box(st.iron, at, ironTone(), 0.014, 0.05, 0.16, s * (L / 2 + 0.007), H * 0.55 + 0.065, 0);
                st.iron.add(ring, st.m.multiplyMatrices(at, stand(st.d, s * (L / 2 + 0.02), H * 0.55, 0, 0, Math.PI / 2, 0)), stud);
            }
            // the lock, on the front
            box(st.iron, at, ironTone(), 0.17, 0.2, 0.018, 0, H - 0.13, D / 2 + 0.009);
            box(st.iron, at, keyhole, 0.022, 0.05, 0.004, 0, H - 0.14, D / 2 + 0.019);

            // the lid stands back on its hinge: five staves over two end boards, with the straps carried on over it
            lid.position.set(0, H, -D / 2);
            lid.rotation.set(-1.95, 0, 0);
            lid.updateMatrix();
            lidAt.multiplyMatrices(at, lid.matrix);
            for (int k = 0; k < 5; k++)
                st.wood.add(lidPiece(arc(Math.PI * k / 5 + 0.012, Math.PI * (k + 1) / 5 - 0.012, 0, T * 0.8, 3), L - T * 2, 0), lidAt, wood());
            foreach (var s in new[] { -1, 1 })
            {
                st.wood.add(lidPiece(arc(0, Math.PI, 0, 0.3, 10), T, s * (L - T) / 2), lidAt, wood());
                st.iron.add(lidPiece(arc(0, Math.PI, 0.014, 0.012, 10), 0.09, s * 0.42), lidAt, ironTone());
            }
            // the hasp hangs from its front edge
            box(st.iron, lidAt, ironTone(), 0.07, 0.16, 0.012, 0, -0.07, D + 0.006);

            // full to the top: painted coins heaped in it, and loose ones on those
            double hx = (L - T * 2) / 2, hz = (D - T * 2) / 2;
            double fillTop(double lx, double lz) => H - 0.11 + 0.17 * (1 - sq(lx / hx)) * (1 - sq(lz / hz)) + 0.012 * Math.Sin(lx * 31 + lz * 17);
            var fill = new THREE.PlaneGeometry(hx * 2, hz * 2, 14, 9);
            fill.rotateX(-Math.PI / 2);
            var fp = fill.attributes.position;
            for (int i = 0; i < fp.count; i++) fp.setY(i, fillTop(fp.getX(i), fp.getZ(i)));
            fill.computeVertexNormals();
            var fuv = fill.attributes.uv;
            for (int i = 0; i < fuv.count; i++) fuv.setXY(i, fuv.getX(i) * hx * 2 * 7 / 12, fuv.getY(i) * hz * 2 * 7 / 12);
            fill.applyMatrix4(at);
            hoard.add(new THREE.Mesh(fill, st.piled) { receiveShadow = true });
            Func<double, double, double> onFill = fillTop;
            for (int i = 0; i < 150; i++)
            {
                double lx = (rand() * 2 - 1) * hx * 0.93, lz = (rand() * 2 - 1) * hz * 0.9;
                var m = lay(st.d, onFill, lx, lz, 0.008 + rand() * 0.014, 0.7, rand);
                st.coins.add(coin, st.m.multiplyMatrices(at, m), coinTint(st.tint, rand));
            }
            var hues = new[] { 0xd0213f, 0x2f6fe0, 0x1fa565, 0xe6f1f5 };
            for (int i = 0; i < 7; i++)
            {
                double lx = (rand() * 2 - 1) * hx * 0.8, lz = (rand() * 2 - 1) * hz * 0.8;
                double size = 0.03 + rand() * 0.02;
                var m = lay(st.d, onFill, lx, lz, 0.02 + size * 0.5, 1.2, rand, size);
                st.gems.add(gem, st.m.multiplyMatrices(at, m), st.tint.set(hues[i % hues.Length]), (p, o) => o.multiplyScalar(0.62 + 0.5 * (p.y + 0.9) / 1.4));
            }
            // and some spilt on the sand in front of it
            Func<double, double, double> onGold = goldTop;
            for (int i = 0; i < 46; i++)
            {
                double lx = (rand() * 2 - 1) * 0.7, lz = D / 2 + 0.06 + rand() * rand() * 0.75;
                double x = cx + lx * Math.Cos(rot) + lz * Math.Sin(rot), z = cz - lx * Math.Sin(rot) + lz * Math.Cos(rot);
                var m = lay(st.d, onGold, x, z, 0.006 + rand() * 0.008, 0.25, rand);
                st.coins.add(coin, m, coinTint(st.tint, rand));
            }
        }
    }

    /// <summary>
    /// What is left once the gold has been carried off: coins trodden into the sand where the heap lay, a stone or two
    /// nobody saw, and a cup on its side.
    /// </summary>
    private void buildLeavings(Stuff st)
    {
        var rand = rng(97);
        var coin = coinShape(0.055, 0.011, 9);
        Func<double, double, double> sand = sandAt;
        for (int i = 0; i < 2600; i++)
        {
            double ang = rand() * Math.PI * 2, r = Math.Sqrt(rand()) * 4.8;
            double dx = Math.Cos(ang) * r, dz = Math.Sin(ang) * r;
            // most of them where the gold lay deepest
            if (rand() > 0.1 + 0.5 * Math.Min(1, heapHeight(dx, dz)) || taken(HOARD.x + dx, HOARD.z + dz)) continue;
            var m = lay(st.d, sand, HOARD.x + dx, HOARD.z + dz, 0.001 + rand() * 0.006, 0.3, rand);
            st.leftCoins.add(coin, m, coinTint(st.tint, rand));
        }
        var gem = gemShape();
        var hues = new[] { 0xd0213f, 0x2f6fe0, 0x1fa565, 0xe6f1f5 };
        for (int i = 0; i < 9; i++)
        {
            double ang = rand() * Math.PI * 2, r = Math.Sqrt(rand()) * 3.2;
            double size = 0.03 + rand() * 0.02;
            var m = lay(st.d, sand, HOARD.x + Math.Cos(ang) * r, HOARD.z + Math.Sin(ang) * r, size * 0.35, 1.3, rand, size);
            st.leftGems.add(gem, m, st.tint.set(hues[i % hues.Length]), (p, o) => o.multiplyScalar(0.62 + 0.5 * (p.y + 0.9) / 1.4));
        }
    }

    /// <summary>
    /// The loose rock: boulders and stalagmites along the foot of the walls, out of anyone's way, stalactites under the
    /// roof, rocks standing in the shallows at the sides of the mouth, and two stacks out in the bay.
    /// </summary>
    private void buildRubble(Stuff st)
    {
        var rand = rng(7);
        var dark = new THREE.Color(0x694830);
        var light = new THREE.Color(0xa87a50);
        var wet = new THREE.Color(0x4a3624);
        THREE.Color stone(double x) => st.tint.copy(dark).lerp(light, rand()).multiplyScalar(0.86 + 0.2 * rand()).lerp(wet, 0.55 * smooth((x - 29.5) / 2.5));
        // lighter on top, where the dust settles and the light falls
        Action<THREE.Vector3, THREE.Color> topLit = (p, o) => o.multiplyScalar(0.8 + 0.28 * Math.Max(-0.7, Math.Min(0.7, p.y)));
        var spire = new THREE.ConeGeometry(1, 1, 6, 2);
        spire.translate(0, 0.5, 0);
        // -- along the foot of the walls
        double c0 = Math.Sqrt(1 - sq(0.075));
        for (int i = 0; i < 84; i++)
        {
            double a = (i + rand() * 0.8) / 84 * Math.PI * 2;
            double ux = Math.Cos(a) * c0, uz = Math.Sin(a) * c0;
            var wall = rockAt(ux, 0.075, uz);
            double size = 0.28 + rand() * rand() * 1.0;
            double back = 0.1 + rand() * 1.5;
            double tx = CAVE.x - wall.x, tz = CAVE.z - wall.z, tl = JS.Hypot(tx, tz);
            double x = wall.x + tx / tl * back, z = wall.z + tz / tl * back;
            bool spike = rand() < 0.22;
            double turn = rand() * 6.28, wide = 0.8 + rand() * 0.5, deep = 0.8 + rand() * 0.5;
            // nothing where anyone walks, at the foot of the stair, or out in the middle of the mouth
            if (walked(x, z, size * 1.3 + 0.25) || (x < 15.8 && Math.Abs(z - 0.5) < 4.4) || (mouth(ux, 0.075, uz) && Math.Abs(z - 0.5) < 4)) continue;
            // in the water a rock stands on the sea bed, or half out of the sea when it is deeper than the rock is tall
            double ground = Math.Max(bedAt(x, z), WATER_Y - size * 0.45);
            if (spike && x < 30)
            {
                double h = 0.5 + rand() * 1.3;
                st.rock.add(spire, stand(st.d, x, ground - 0.1, z, (rand() - 0.5) * 0.16, turn, (rand() - 0.5) * 0.16, 0.16 + h * 0.14, h, 0.16 + h * 0.14), stone(x), topLit);
            }
            else st.rock.add(boulder(i * 3.7 + 1), stand(st.d, x, ground + size * 0.18, z, 0, turn, 0, size * wide, size, size * deep), stone(x), topLit);
        }
        // -- under the roof
        spire.rotateX(Math.PI);
        for (int i = 0; i < 90; i++)
        {
            // a direction up into the roof
            double a = rand() * Math.PI * 2, uy = 0.42 + rand() * 0.56;
            double c = Math.Sqrt(1 - uy * uy);
            double len = 0.3 + rand() * rand() * 1.9, lean = (rand() - 0.5) * 0.2, lean2 = (rand() - 0.5) * 0.2, turn = rand() * 6.28;
            if (mouth(Math.Cos(a) * c, uy - 0.08, Math.Sin(a) * c)) continue;
            var root = rockAt(Math.Cos(a) * c, uy, Math.Sin(a) * c);
            // none hangs low enough to walk into, and none over the doorway and its torches
            len = Math.Min(len, root.y - (CAVE_Y + 2.7));
            if (len < 0.25 || (root.x < PORTAL_X + 2.2 && Math.Abs(root.z - 0.5) < 5.2)) continue;
            st.rock.add(spire, stand(st.d, root.x, root.y + 0.3, root.z, lean, turn, lean2, 0.1 + len * 0.13, len + 0.3, 0.1 + len * 0.13), stone(root.x), (p, o) => o.multiplyScalar(0.72 + 0.3 * (1 + p.y)));
        }
        // -- out in the bay, clear of where the shark swims
        foreach (var (x, z, size, tall) in new[] { (45.5, 15.0, 2.7, 1.5), (43.0, -9.0, 1.4, 1.0), (47.5, -13.5, 2.1, 1.9) })
            st.rock.add(boulder(x), stand(st.d, x, WATER_Y + size * 0.1 * tall, z, 0, x, 0, size, size * tall, size * 0.9), st.tint.copy(dark).lerp(wet, 0.45), topLit);
    }

    /// <summary>The town's old church bell, half sunk in the gold: green where the sea air has been at it.</summary>
    private void buildBell()
    {
        var parts = new Soup();
        var none = new THREE.Matrix4();
        var bronze = new THREE.Color(0xa67b3c);
        var green = new THREE.Color(0x4d7868);
        Action<THREE.Vector3, THREE.Color> weathered = (p, o) => o.lerp(green, Math.Min(0.7, 0.5 * smooth((0.42 - p.y) / 0.4) + 0.2 * Math.Max(0, noise3(p.x * 6, p.y * 6, p.z * 6))));
        Action<THREE.Vector3, THREE.Color> flecked = (p, o) => o.lerp(green, 0.25 * Math.Max(0, noise3(p.x * 14, p.y * 14, p.z * 14)));
        // down the inside to the lip, and up the outside to the crown
        parts.add(turned(24, 0, 1.02, 0.2, 0.96, 0.25, 0.8, 0.28, 0.56, 0.33, 0.34, 0.45, 0.14, 0.54, 0.0, 0.6, -0.02, 0.62, 0.0, 0.58, 0.03, 0.47, 0.13, 0.37, 0.32, 0.32, 0.55,
            0.29, 0.8, 0.24, 0.98, 0.16, 1.08, 0.1, 1.12, 0, 1.12), none, bronze, weathered);
        // the loops it hung by
        var d = new THREE.Object3D();
        foreach (var turn in new[] { 0, Math.PI / 2 })
            parts.add(new THREE.TorusGeometry(0.09, 0.03, 6, 10, Math.PI), stand(d, 0, 1.11, 0, 0, turn, 0), bronze, flecked);
        var b = new THREE.Mesh(parts.geometry(), new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.45, metalness = 0.75, side = THREE.Side.DoubleSide });
        b.rotation.set(0.5, 0, -0.42);
        b.castShadow = true;
        b.receiveShadow = true;
        group.add(b);
        bell = b;
        settleBell(1);
    }

    /// <summary>Sits the bell on the heap, of which `squash` is left: 1 for all of it, 0 for bare sand.</summary>
    private void settleBell(double squash)
    {
        double x = HOARD.x + 1.9;
        double z = HOARD.z + 1.4;
        bell.position.set(x, sandAt(x, z) + heapHeight(1.9, 1.4) * squash - 0.15, z);
    }

    /// <summary>Glints on the gold: now one coin catches the light, now another.</summary>
    private void buildGlints()
    {
        var mat = new THREE.SpriteMaterial { map = glintTexture(), color = 0xfff1c2, blending = THREE.Blending.AdditiveBlending, depthWrite = false, fog = false, transparent = true, toneMapped = false };
        var rand = rng(5);
        for (int i = 0; i < 22; i++)
        {
            bool after = i >= 16;
            double ang = rand() * Math.PI * 2, r = Math.Sqrt(rand()) * (after ? 3.6 : 3.1);
            double x = HOARD.x + Math.Cos(ang) * r, z = HOARD.z + Math.Sin(ang) * r;
            var sprite = new THREE.Sprite(mat);
            sprite.position.set(x, (after ? sandAt(x, z) : goldTop(x, z)) + 0.07, z);
            sprite.scale.set(0, 0, 1);
            (after ? leavings : hoard).add(sprite);
            glints.Add(new Glint { sprite = sprite, speed = 0.7 + rand() * 0.9, phase = rand() * 6.28, size = 0.16 + rand() * 0.16 });
        }
    }

    /// <summary>The height of the sand under a point.</summary>
    public double floorAt(double x, double z) => sandAt(x, z);

    /// <summary>Keeps a walker on the sand of the cave.</summary>
    public (double x, double z) clamp(double x, double z)
    {
        double nx = (x - CAVE.x) / CAVE.rx;
        double nz = (z - CAVE.z) / CAVE.rz;
        double d = JS.Hypot(nx, nz);
        double k = d > 1 ? 1 / d : 1;
        return (Math.Min(WATER_X, CAVE.x + nx * k * CAVE.rx), CAVE.z + nz * k * CAVE.rz);
    }

    /// <summary>True when close enough to reach the gold.</summary>
    public bool nearGold(double x, double z) => JS.Hypot(x - HOARD.x, z - HOARD.z) < HOARD.r + 1.5;

    /// <summary>
    /// Once it has been taken only a thin scattering is left, so the cave stays a place worth visiting: the heap, the
    /// bars and what filled the chests are gone, and the bell stands on the sand.
    /// </summary>
    public void setTaken(bool on)
    {
        hoard.visible = !on;
        leavings.visible = on;
        // the bell is not part of the heap, so it is lowered with it rather than left hanging where the gold used to be
        settleBell(on ? 0 : 1);
    }

    /// <summary>How much daylight comes in from the sea: 0 at night .. 1 by day.</summary>
    public void setDaylight(double k) => daylight.intensity = 3 + 37 * k;

    public void update(double t, double dt = 0)
    {
        foreach (var c in clouds)
        {
            c.sprite.position.z += c.speed * dt;
            if (c.sprite.position.z > 150) c.sprite.position.z = -150;
        }
        if (shark != null)
        {
            // a long lazy oval out in the bay; the fin shows above the water and the rest stays under it
            double a = t * 0.13;
            double x = 66 + Math.Cos(a) * 16;
            double z = 0.5 + Math.Sin(a) * 26;
            shark.position.set(x, WATER_Y - 0.24, z);
            shark.rotation.set(0, Math.Atan2(Math.Sin(a) * 16, -Math.Cos(a) * 26), 0);
        }
        foreach (var g in glints)
        {
            // each flares for a moment and is gone for a while
            double k = Math.Pow(Math.Max(0, Math.Sin(t * g.speed + g.phase)), 12) * g.size;
            g.sprite.scale.set(k, k, 1);
        }
    }

    /// <summary>The stone-framed iron grate on the beach, over the shaft that lights the great door.</summary>
    public static THREE.Group buildGrate()
    {
        var g = new THREE.Group();
        var stone = new THREE.MeshStandardMaterial { color = 0x9a9184, roughness = 0.95 };
        var iron = new THREE.MeshStandardMaterial { color = 0x33302c, roughness = 0.55, metalness = 0.6 };
        var dark = new THREE.MeshBasicMaterial { color = 0x0a0806 };
        const double W = 1.7, D = 1.3, rim = 0.32;
        void block(double w, double d, double x, double z)
        {
            var m = new THREE.Mesh(new THREE.BoxGeometry(w, 0.42, d), stone);
            m.position.set(x, 0.03, z);
            m.castShadow = true;
            m.receiveShadow = true;
            g.add(m);
        }
        block(W + rim * 2, rim, 0, -(D + rim) / 2);
        block(W + rim * 2, rim, 0, (D + rim) / 2);
        block(rim, D, -(W + rim) / 2, 0);
        block(rim, D, (W + rim) / 2, 0);
        // the dark of the shaft below
        var pit = new THREE.Mesh(new THREE.PlaneGeometry(W, D), dark);
        pit.rotation.x = -Math.PI / 2;
        pit.position.y = -0.02;
        g.add(pit);
        for (int i = 1; i < 5; i++)
        {
            var bar = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.07, D + 0.1), iron);
            bar.position.set(-W / 2 + W * i / 5, 0.17, 0);
            bar.castShadow = true;
            g.add(bar);
        }
        for (int i = 1; i < 4; i++)
        {
            var bar = new THREE.Mesh(new THREE.BoxGeometry(W + 0.1, 0.07, 0.06), iron);
            bar.position.set(0, 0.2, -D / 2 + D * i / 4);
            bar.castShadow = true;
            g.add(bar);
        }
        return g;
    }
}
