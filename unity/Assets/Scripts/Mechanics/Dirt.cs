using System;
using System.Collections.Generic;
using static Craft;

/// <summary>
/// Sand on a find. In the hole it was dug from, a find lies caked: sand over most of it, still wet where it is thick
/// and dried pale where it thins, with the find's own colour showing through here and there. In the cleaning close-up
/// the same sand is a crust with pebbles and chips of shell bedded in it, which the brush takes off.
/// </summary>
internal static class Dirt
{
    // packed sand: as it mostly is, where it is still damp, and the dry grains on top (linear colour)
    private static readonly THREE.Color SAND = new THREE.Color(0x9c825b), DAMP = new THREE.Color(0x7b5635), DRY = new THREE.Color(0xbba57c);
    // and sand straight out of the ground, wet through. Under the beach's sun the game shows a colour far paler than it
    // is stored (a stored 0.14 of full comes out near 0.37, and 0.33 near 0.68), so this one is stored dark to be seen as
    // a mid brown: paler and greyer than the floor of the hole, or a find would be lost against it.
    private static readonly THREE.Color FRESH = new THREE.Color(0x816148);

    private static readonly THREE.MeshStandardMaterial CAKED = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.95, metalness = 0 };
    private static readonly THREE.MeshStandardMaterial CAKED_BOTH = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.95, metalness = 0, side = THREE.Side.DoubleSide };

    /// <summary>The colour of packed sand at a place: damp in patches, with paler dry grains over it.</summary>
    private static void sand(double x, double y, double z, int seed, out double r, out double g, out double b, bool fine = true)
    {
        // a part made of a few large faces cannot carry fine grain: it would show as streaks from corner to corner
        double grain = fine ? noise(x * 5.1, y * 5.1, z * 5.1, seed + 3) : 0.5;
        double damp = smooth(0.36, 0.7, noise(x, y, z, seed) * 0.8 + grain * 0.2) * 0.85;
        double dry = fine ? smooth(0.52, 0.86, grain) * 0.6 * (1 - damp * 0.6) : 0;
        r = SAND.r + (DAMP.r - SAND.r) * damp; g = SAND.g + (DAMP.g - SAND.g) * damp; b = SAND.b + (DAMP.b - SAND.b) * damp;
        r += (DRY.r - r) * dry; g += (DRY.g - g) * dry; b += (DRY.b - b) * dry;
    }

    // a find lies in its hole with its middle a little above the floor (LootSpawner): between these heights, measured
    // from its middle, it is bedded in
    private const double BED_TOP = 0.025, BED_FLOOR = -0.045;
    // how much of a find's surface is wet sand, and how much shows through; how soft the edge of a patch is; the fewest
    // points a part must have to carry fine blotches
    private const double WET_SHARE = 0.46, BARE_SHARE = 0.24, EDGE = 0.05;
    private const int BINS = 64;
    /// <summary>how many points a part needs to carry fine blotches (fewer: broad ones only)</summary>
    public const int FINE = 500;
    /// <summary>the name of a part cut from a larger whole (a chest's lid) that takes fine blotches as the whole would, however few its points</summary>
    public const string FINE_GRAIN = "fine-grained under sand";
    /// <summary>the name of a part that never lay in the sand (the inside of a chest's lid), which caking leaves as it is</summary>
    public const string KEEP_CLEAN = "clean under sand";

    private static THREE.Color colourOf(THREE.Material m)
    {
        switch (m)
        {
            case THREE.MeshStandardMaterial s: return s.color;
            case THREE.MeshBasicMaterial b: return b.color;
            case THREE.MeshLambertMaterial l: return l.color;
            default: return new THREE.Color(0xffffff);
        }
    }

    // ---------------------------------------------------------------- lying in the hole

    /// <summary>
    /// Turns a clean find into the caked one that lies in its hole. The find keeps its shape; each point of it is given
    /// the colour of the sand on it. Where the sand is thick it is fresh from the ground and wet; where it thins it has
    /// dried pale; and where it has come away the find's own colour shows (least on the faces that look up, where sand
    /// settles, and not at all low down, where the find is still bedded in the floor of the hole).
    /// </summary>
    public static THREE.Group cake(THREE.Group item)
    {
        item.updateMatrixWorld(true);
        var size = new THREE.Box3().setFromObject(item).getSize(new THREE.Vector3());
        double span = Math.Max(size.x, Math.Max(size.y, Math.Max(size.z, 0.01)));
        // the patches are the same share of a find whatever its size, and no two finds have quite the same ones
        double scale = 3.4 / span;
        int seed = (int)(size.x * 911 + size.y * 577 + size.z * 331);
        var parts = new List<THREE.Mesh>();
        item.traverse(o => { if (o is THREE.Mesh m) parts.Add(m); });
        var seen = new HashSet<THREE.BufferGeometry>();
        var meshes = new List<THREE.Mesh>();
        foreach (var m in parts)
        {
            if (m.name == KEEP_CLEAN) continue;
            var mat = m.material;
            var g = m.geometry;
            if (mat == null || !mat.visible || g == null || g.attributes.position == null) continue;
            // the glass over a dial: left off, so that what the sand has caked is the dial with its marks
            if (mat.transparent && mat.opacity < 0.4)
            {
                m.visible = false;
                continue;
            }
            // a geometry two parts share gets its colours once for each of them
            if (!seen.Add(g)) { g = g.clone(); m.geometry = g; seen.Add(g); }
            if (!g.hasAttribute("normal")) g.computeVertexNormals();
            meshes.Add(m);
        }

        // how thin the sand lies at every point of the find: blotches, finer ones over broad ones. A part made of a few
        // large faces cannot carry fine ones: they would show as streaks from corner to corner.
        var thin = new double[meshes.Count][];
        var share = new double[BINS];
        double whole = 0;
        for (int k = 0; k < meshes.Count; k++)
        {
            var m = meshes[k];
            var pos = m.geometry.attributes.position;
            var e = m.matrixWorld.elements;
            int n = pos.count;
            bool fine = n >= FINE || m.name == FINE_GRAIN;
            var world = new double[n * 3];
            var t = thin[k] = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i);
                double sx = world[i * 3] = (e[0] * x + e[4] * y + e[8] * z + e[12]) * scale;
                double sy = world[i * 3 + 1] = (e[1] * x + e[5] * y + e[9] * z + e[13]) * scale;
                double sz = world[i * 3 + 2] = (e[2] * x + e[6] * y + e[10] * z + e[14]) * scale;
                t[i] = fine
                    ? noise(sx * 1.3 + 5.1, sy * 1.3 - 2.3, sz * 1.3 + 8.7, seed + 40) * 0.72 + noise(sx * 4.1, sy * 4.1, sz * 4.1, seed + 41) * 0.28
                    : noise(sx * 0.7 + 5.1, sy * 0.7 - 2.3, sz * 0.7 + 8.7, seed + 40);
            }
            // how much of what is seen of the find is how thin: every face counts by its size, one that looks up (the
            // find is looked down on) for more than one that looks sideways, and one that looks down or lies under the
            // floor of the hole for nothing
            var index = m.geometry.index?.array;
            int corners = index != null ? index.Length : n;
            bool both = m.material.side == THREE.Side.DoubleSide;
            double floor = BED_FLOOR * scale;
            for (int c = 0; c + 2 < corners; c += 3)
            {
                int i0 = index != null ? (int)index[c] : c, i1 = index != null ? (int)index[c + 1] : c + 1, i2 = index != null ? (int)index[c + 2] : c + 2;
                if (world[i0 * 3 + 1] + world[i1 * 3 + 1] + world[i2 * 3 + 1] < floor * 3) continue;
                double ax = world[i1 * 3] - world[i0 * 3], ay = world[i1 * 3 + 1] - world[i0 * 3 + 1], az = world[i1 * 3 + 2] - world[i0 * 3 + 2];
                double bx = world[i2 * 3] - world[i0 * 3], by = world[i2 * 3 + 1] - world[i0 * 3 + 1], bz = world[i2 * 3 + 2] - world[i0 * 3 + 2];
                double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
                double area = Math.Sqrt(cx * cx + cy * cy + cz * cz);
                if (area < 1e-12) continue;
                double looksUp = (both ? Math.Abs(cy) : cy) / area;
                if (looksUp < -0.2) continue;
                double counts = area * (0.25 + 0.75 * Math.Max(0, looksUp));
                share[Math.Max(0, Math.Min(BINS - 1, (int)((t[i0] + t[i1] + t[i2]) / 3 * BINS)))] += counts;
                whole += counts;
            }
        }
        // the same share of every find is wet sand, and the same share shows through, wherever its blotches happen to fall
        double level(double part)
        {
            double sum = 0;
            for (int b = 0; b < BINS; b++)
            {
                if (sum + share[b] >= part * whole) return (b + (share[b] > 0 ? (part * whole - sum) / share[b] : 0.5)) / BINS;
                sum += share[b];
            }
            return 1;
        }
        double wetBelow = whole > 0 ? level(WET_SHARE) : 0.46, bareAbove = whole > 0 ? level(1 - BARE_SHARE) : 0.59;

        for (int k = 0; k < meshes.Count; k++)
        {
            var m = meshes[k];
            var mat = m.material;
            var g = m.geometry;
            var pos = g.attributes.position;
            var nrm = g.attributes.normal;
            var own = mat.vertexColors ? g.attributes.color : null;
            var tint = colourOf(mat);
            int n = pos.count;
            bool fine = n >= FINE || m.name == FINE_GRAIN;
            // what shows through clear glass is the sand inside it; a part of a few large faces is never as bare as a fine one
            double least = mat.transparent && mat.opacity < 0.8 ? 0.85 : fine ? 0.3 : 0.52;
            var e = m.matrixWorld.elements;
            var ne = new THREE.Matrix3().getNormalMatrix(m.matrixWorld).elements;
            var col = new float[n * 3];
            for (int i = 0; i < n; i++)
            {
                double x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i);
                double wx = e[0] * x + e[4] * y + e[8] * z + e[12], wy = e[1] * x + e[5] * y + e[9] * z + e[13], wz = e[2] * x + e[6] * y + e[10] * z + e[14];
                double a = nrm.getX(i), b = nrm.getY(i), c = nrm.getZ(i);
                double ny = ne[1] * a + ne[4] * b + ne[7] * c, nl = Math.Sqrt(sq(ne[0] * a + ne[3] * b + ne[6] * c) + ny * ny + sq(ne[2] * a + ne[5] * b + ne[8] * c));
                double up = nl > 1e-9 ? Math.Max(0, ny / nl) : 0;
                double t = thin[k][i];
                // the sand has come away where it was thinnest, a little less readily from what looks up, where it settles
                double bare = smooth(bareAbove - EDGE, bareAbove + EDGE, t - 0.03 * up);
                double bedded = smooth(BED_TOP, BED_FLOOR, wy);
                double sandy = Math.Max(Math.Max(least, bedded), 1 - bare);
                // thick sand is wet from the ground; it has dried pale where it thins, round the places it has left
                double wet = Math.Max(bedded, smooth(wetBelow + 2 * EDGE, wetBelow, t)) * 0.94;
                sand(wx * scale * 1.2, wy * scale * 1.2, wz * scale * 1.2, seed, out double r, out double gg, out double bb, fine);
                r += (FRESH.r - r) * wet; gg += (FRESH.g - gg) * wet; bb += (FRESH.b - bb) * wet;
                double pr = tint.r, pg = tint.g, pb = tint.b;
                if (own != null) { pr *= own.getX(i); pg *= own.getY(i); pb *= own.getZ(i); }
                // what shows through is dulled by the dust still on it
                const double dull = 0.82;
                col[i * 3] = (float)(pr * dull * (1 - sandy) + r * sandy);
                col[i * 3 + 1] = (float)(pg * dull * (1 - sandy) + gg * sandy);
                col[i * 3 + 2] = (float)(pb * dull * (1 - sandy) + bb * sandy);
            }
            g.setAttribute("color", new THREE.BufferAttribute(col, 3));
            m.material = mat.side == THREE.Side.DoubleSide ? CAKED_BOTH : CAKED;
            m.castShadow = true;
            m.receiveShadow = true;
        }
        return item;
    }

    // ---------------------------------------------------------------- the crust that is brushed off

    /// <summary>
    /// How much further out (or in) the crust stands at a place, as a share of its thickness: clods and hollows. `pole`
    /// is how far the place is from the two poles of the ball the crust is made from (0 at a pole, 1 at its waist): its
    /// net of points runs together there and cannot carry the small ones.
    /// </summary>
    public static double lumps(double x, double y, double z, double pole, int seed)
    {
        double big = noise(x * 1.7 + 3.3, y * 1.7 - 1.1, z * 1.7 + 7.9, seed);
        double fine = noise(x * 4.6, y * 4.6, z * 4.6, seed + 9);
        return 0.42 * smooth(0.5, 0.92, big) + 0.22 * (fine - 0.5) * smooth(0.03, 0.22, pole) - 0.1 * smooth(0.5, 0.12, big);
    }

    // a pebble starts as a solid of twenty faces
    private static readonly double[][] ICO = icosahedron();
    private static readonly int[][] ICO_FACES =
    {
        new[] { 0, 11, 5 }, new[] { 0, 5, 1 }, new[] { 0, 1, 7 }, new[] { 0, 7, 10 }, new[] { 0, 10, 11 }, new[] { 1, 5, 9 }, new[] { 5, 11, 4 },
        new[] { 11, 10, 2 }, new[] { 10, 7, 6 }, new[] { 7, 1, 8 }, new[] { 3, 9, 4 }, new[] { 3, 4, 2 }, new[] { 3, 2, 6 }, new[] { 3, 6, 8 },
        new[] { 3, 8, 9 }, new[] { 4, 9, 5 }, new[] { 2, 4, 11 }, new[] { 6, 2, 10 }, new[] { 8, 6, 7 }, new[] { 9, 8, 1 },
    };

    private static double[][] icosahedron()
    {
        double t = (1 + Math.Sqrt(5)) / 2, l = Math.Sqrt(1 + t * t);
        var v = new[]
        {
            new[] { -1, t, 0 }, new[] { 1, t, 0 }, new[] { -1, -t, 0 }, new[] { 1, -t, 0 }, new[] { 0, -1, t }, new[] { 0, 1, t },
            new[] { 0, -1, -t }, new[] { 0, 1, -t }, new[] { t, 0, -1 }, new[] { t, 0, 1 }, new[] { -t, 0, -1 }, new[] { -t, 0, 1 },
        };
        foreach (var p in v) { p[0] /= l; p[1] /= l; p[2] /= l; }
        return v;
    }

    // what lies bedded in the sand: pale and grey pebbles, a tan one, now and then a dark one, and chips of shell
    private static readonly int[] STONES = { 0xa39d92, 0x8b857b, 0xb39b78, 0x9d9284, 0x6f6960 };
    private static readonly int[] SHELLS = { 0xe9dfcf, 0xe6cfc0, 0xd8d2c4 };

    /// <summary>
    /// The crust as it is drawn, from the ball of sand already shaped round the find (`seg` squares each way, as a
    /// SphereGeometry is laid out): every point gets the colour of the sand there, darker in the hollows, and pebbles and
    /// chips of shell are bedded in it. Each of those takes the one place on the brushing canvas of the point it sits on,
    /// so that it goes, whole, when the brush reaches it.
    /// </summary>
    public static THREE.BufferGeometry crust(THREE.BufferGeometry ball, int seg, THREE.Vector3 centre, double thick, int seed)
    {
        int cols = seg + 1, rows = seg + 1, n = rows * cols;
        var bp = ball.attributes.position;
        var bn = ball.attributes.normal;
        var bu = ball.attributes.uv;
        var index = ball.index.array;
        var pos = new List<float>(n * 3 + 2400);
        var nrm = new List<float>(n * 3 + 2400);
        var uv = new List<float>(n * 2 + 1600);
        var col = new List<float>(n * 3 + 2400);
        var idx = new List<int>(index.Length + 900);
        var far = new double[n];
        for (int i = 0; i < n; i++) far[i] = Math.Sqrt(sq(bp.getX(i) - centre.x) + sq(bp.getY(i) - centre.y) + sq(bp.getZ(i) - centre.z));
        int at(int row, int c) => Math.Max(0, Math.Min(rows - 1, row)) * cols + ((c % seg) + seg) % seg;
        for (int i = 0; i < n; i++)
        {
            int row = i / cols, c = i % cols;
            double x = bp.getX(i), y = bp.getY(i), z = bp.getZ(i);
            // a hollow is darker (damp, and in its own shade), a clod a little paler
            double around = (far[at(row - 1, c)] + far[at(row + 1, c)] + far[at(row, c - 1)] + far[at(row, c + 1)]) / 4;
            double hollow = Math.Max(-1, Math.Min(1, (around - far[at(row, c)]) / (thick * 0.2))) * smooth(0.03, 0.22, Math.Sin(Math.PI * row / (rows - 1)));
            sand(x * 1.25, y * 1.25, z * 1.25, seed, out double r, out double g, out double b);
            double shade = 1 - 0.36 * Math.Max(0, hollow) + 0.1 * Math.Max(0, -hollow);
            pos.Add((float)x); pos.Add((float)y); pos.Add((float)z);
            nrm.Add((float)bn.getX(i)); nrm.Add((float)bn.getY(i)); nrm.Add((float)bn.getZ(i));
            uv.Add((float)bu.getX(i)); uv.Add((float)bu.getY(i));
            col.Add((float)(r * shade)); col.Add((float)(g * shade)); col.Add((float)(b * shade));
        }
        for (int i = 0; i < index.Length; i++) idx.Add((int)index[i]);

        // the bits bedded in it
        int count = 16 + (int)(noise(seed * 0.37, 1.5, 0.5, 7) * 7);
        var q = new THREE.Quaternion();
        var spin = new THREE.Quaternion();
        var up = V(0, 1, 0);
        var p0 = new THREE.Vector3();
        var corner = new THREE.Vector3[3];
        for (int k = 0; k < count; k++)
        {
            double h1 = noise(k * 5.3 + 0.7, seed * 0.11, 0.5, 11), h2 = noise(k * 3.1 + 9.2, seed * 0.13, 2.5, 12), h3 = noise(k * 7.7, 4.5, seed * 0.07, 13);
            int row = 9 + (int)(h1 * (rows - 18)), c = (int)(h2 * seg * 3) % seg, i = row * cols + c;
            var n0 = V(bn.getX(i), bn.getY(i), bn.getZ(i));
            if (n0.lengthSq() < 1e-9) continue;
            n0.normalize();
            bool shell = h3 > 0.62;
            double size = thick * (shell ? 0.45 + 0.3 * h1 : 0.26 + 0.4 * h2 * h2);
            // a pebble is a rounded lump, half sunk; a chip of shell is thin and lies nearly flat
            double sx = size * (shell ? 1.0 : 0.85 + 0.4 * h3), sy = size * (shell ? 0.2 : 0.6), sz = size * (shell ? 0.72 : 0.8 + 0.3 * h1);
            q.setFromUnitVectors(up, n0);
            spin.setFromAxisAngle(up, h2 * TAU * 3);
            q.multiply(spin);
            if (shell) q.multiply(spin.setFromAxisAngle(V(1, 0, 0), (h1 - 0.5) * 0.7));
            p0.set(bp.getX(i), bp.getY(i), bp.getZ(i)).addScaledVector(n0, shell ? sy * 0.5 : -sy * 0.15);
            var tone = new THREE.Color(shell ? SHELLS[(int)(h2 * 9) % SHELLS.Length] : STONES[(int)(h1 * 23) % STONES.Length]);
            float u = (float)bu.getX(i), v = (float)bu.getY(i);
            foreach (var f in ICO_FACES)
            {
                for (int j = 0; j < 3; j++)
                {
                    var s = ICO[f[j]];
                    // no pebble is quite regular
                    double lump = 0.78 + 0.4 * noise(f[j] * 2.3 + k * 4.1, 0.5, 0.5, seed + 21);
                    corner[j] = V(s[0] * sx * lump, s[1] * sy * lump, s[2] * sz * lump).applyQuaternion(q).add(p0);
                }
                var facing = new THREE.Vector3().crossVectors(corner[1].clone().sub(corner[0]), corner[2].clone().sub(corner[0]));
                if (facing.lengthSq() < 1e-16) continue;
                facing.normalize();
                // turned to face away from the pebble's middle
                if (facing.dot(corner[0].clone().add(corner[1]).add(corner[2]).multiplyScalar(1.0 / 3).sub(p0)) < 0)
                {
                    facing.negate();
                    var swap = corner[1]; corner[1] = corner[2]; corner[2] = swap;
                }
                // every face a little lighter or darker than the next, as a broken stone's are
                double light = 0.82 + 0.3 * noise(f[0] * 1.9 + k, f[1] * 0.7, f[2] * 1.3, seed + 22);
                int first = pos.Count / 3;
                for (int j = 0; j < 3; j++)
                {
                    pos.Add((float)corner[j].x); pos.Add((float)corner[j].y); pos.Add((float)corner[j].z);
                    nrm.Add((float)facing.x); nrm.Add((float)facing.y); nrm.Add((float)facing.z);
                    uv.Add(u); uv.Add(v);
                    col.Add((float)(tone.r * light)); col.Add((float)(tone.g * light)); col.Add((float)(tone.b * light));
                }
                idx.Add(first); idx.Add(first + 1); idx.Add(first + 2);
            }
        }
        var drawn = new THREE.BufferGeometry();
        drawn.setAttribute("position", new THREE.BufferAttribute(pos.ToArray(), 3));
        drawn.setAttribute("normal", new THREE.BufferAttribute(nrm.ToArray(), 3));
        drawn.setAttribute("uv", new THREE.BufferAttribute(uv.ToArray(), 2));
        drawn.setAttribute("color", new THREE.BufferAttribute(col.ToArray(), 3));
        drawn.setIndex(idx);
        drawn.computeBoundingSphere();
        drawn.computeBoundingBox();
        return drawn;
    }
}
