using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

/// <summary>
/// The island's small things (Island.cs builds the island itself), added once its landmarks stand: tufts of grass and
/// clumps of flowers that sway like the beach grass; on the green island moss and vines on the old stones, and a broken
/// yard with a rag of sail on the wreck and planks washed up beside it; on Lagoon Cay beach grass, morning glory and
/// bleached driftwood; on Ember Rock dry grass, and vents in the cone that breathe steam and glow like embers after dark.
/// All of it is low-poly and flat-coloured like the rest of the world, keeps clear of the finds lying in the open, the
/// landmarks and everything solid, and none of it can be bumped into.
/// </summary>
public partial class Island
{
    /// <summary>the clock the grass and flowers sway by (the beach grass's own shader, Cozy/Grass)</summary>
    private readonly THREE.Uniform swayTime = new THREE.Uniform(0.0);

    private class Vent
    {
        public double x, y, z, phase;
        public THREE.Sprite[] puffs;
        public THREE.SpriteMaterial[] puffMats;
        public THREE.Sprite glow;
    }

    /// <summary>Ember Rock's steaming vents (none on the other islands)</summary>
    private readonly List<Vent> vents = new List<Vent>();
    /// <summary>the glowing cracks in the vents: dull red by day, ember orange at night</summary>
    private THREE.MeshBasicMaterial emberMat;
    private THREE.SpriteMaterial ventGlowMat;
    private static THREE.CanvasTexture puffTex;

    /// <summary>What of the dressing moves or switches, for the island to keep its GameObjects in line: the vents' steam and glow.</summary>
    private IEnumerable<THREE.Object3D> dressingMoving()
    {
        foreach (var v in vents)
        {
            foreach (var p in v.puffs) yield return p;
            if (v.glow != null) yield return v.glow;
        }
    }

    /// <summary>Where the wreck lies on the green island (for the smoke test).</summary>
    internal (double x, double z) wreckAt => wreck;

    /// <summary>How the first vent's steam stands (for the smoke test): each puff's place, size, opacity and its GameObject.</summary>
    internal string ventDebug()
    {
        if (vents.Count == 0) return "no vents";
        var sb = new System.Text.StringBuilder();
        foreach (var p in vents[0].puffs)
        {
            var t = live?[p];
            var r = t != null ? t.GetComponent<UnityEngine.Renderer>() : null;
            sb.Append($"puff {(p.visible ? "on" : "off")} at {p.position.x:0.0},{p.position.y:0.0},{p.position.z:0.0} size {p.scale.x:0.0} opacity {((THREE.SpriteMaterial)p.material).opacity:0.00}, object {(t == null ? "none" : (t.gameObject.activeInHierarchy ? "active" : "inactive") + (r == null ? " no renderer" : r.enabled ? " drawn" : " hidden"))}; ");
        }
        return sb.ToString();
    }

    /// <summary>Where vent i of Ember Rock is (for the smoke test), or null.</summary>
    internal (double x, double y, double z)? ventAt(int i) => i < vents.Count ? (vents[i].x, vents[i].y, vents[i].z) : ((double, double, double)?)null;

    /// <summary>Dresses the island after its landmarks are built and before its haze is set up, so all of it is hazed too.</summary>
    private void dress()
    {
        var finds = findSpots();
        if (kind == 0) dressGreen(finds);
        else if (kind == 1) dressLagoon(finds);
        else dressEmber(finds);
    }

    // ---------------------------------------------------------------- planting

    private THREE.MeshLambertMaterial swayMaterial(int glow)
    {
        var m = new THREE.MeshLambertMaterial { vertexColors = true, emissive = glow };
        m.customShader = "Cozy/Grass";
        m.customUniforms["uTime"] = swayTime;
        return m;
    }

    /// <summary>Whether a small plant may grow at (x, z): not on or by a find, a landmark, a trunk or a rock, and not too steep.</summary>
    private bool plantable(double x, double z, List<FindSpot> finds, double maxSlope)
    {
        if (slopeAt(x, z) > maxSlope) return false;
        if (JS.Hypot(x - ruins.x, z - ruins.z) < clearR) return false;
        if (scopeSpot.HasValue && JS.Hypot(x - scopeSpot.Value.x, z - scopeSpot.Value.z) < 2.4) return false;
        foreach (var c in colliders) if (JS.Hypot(c.x - x, c.z - z) < c.r + 0.3) return false;
        foreach (var f in finds) if (JS.Hypot(f.x - x, f.z - z) < 1.5) return false;
        return true;
    }

    /// <summary>
    /// Loose clumps of small plants where `where` (0..1) says they grow: up to `clumps` clumps of `min`..`max` plants each,
    /// `spread` metres round, as (x, z, size, turn).
    /// </summary>
    private List<(double x, double z, double s, double a)> sow(Func<double> r, Func<double, double, double> where, int clumps, int min, int max,
        double spread, double size, List<FindSpot> finds, double maxSlope)
    {
        var o = new List<(double, double, double, double)>();
        for (int c = 0, tries = 0; c < clumps && tries < clumps * 60; tries++)
        {
            double a = r() * Math.PI * 2, d = Math.Sqrt(r()) * spec.R * 1.05;
            double cx = spec.x + Math.Cos(a) * d, cz = spec.z + Math.Sin(a) * d;
            if (where(cx, cz) < 0.5 || !plantable(cx, cz, finds, maxSlope)) continue;
            c++;
            int n = min + (int)Math.Floor(r() * (max - min + 1));
            for (int i = 0; i < n; i++)
            {
                double aa = r() * Math.PI * 2, dd = Math.Sqrt(r()) * spread;
                double x = cx + Math.Cos(aa) * dd, z = cz + Math.Sin(aa) * dd;
                if (where(x, z) < 0.35 || !plantable(x, z, finds, maxSlope)) continue;
                o.Add((x, z, size * (0.75 + r() * 0.6), r() * Math.PI * 2));
            }
        }
        return o;
    }

    /// <summary>Puts one plant shape down at every spot given, as one instanced mesh that sways in the wind.</summary>
    private void plant(THREE.BufferGeometry geo, THREE.Material mat, List<(double x, double z, double s, double a)> at, Func<double> r, double sink = 0.04)
    {
        if (at.Count == 0) return;
        var im = new THREE.InstancedMesh(geo, mat, at.Count);
        var m = new THREE.Matrix4();
        var q = new THREE.Quaternion();
        var up = new THREE.Vector3(0, 1, 0);
        for (int i = 0; i < at.Count; i++)
        {
            var (x, z, s, a) = at[i];
            q.setFromAxisAngle(up, a);
            m.compose(new THREE.Vector3(x, baseHeight(x, z) - sink, z), q, new THREE.Vector3(s, s * (0.85 + r() * 0.35), s));
            im.setMatrixAt(i, m);
        }
        im.castShadow = false;
        im.receiveShadow = true;
        group.add(im);
    }

    /// <summary>
    /// A small clump of flowers among low leaves, as one swaying plant: each flower a five-pointed star of petals round a
    /// bright eye on a short stalk. As in the grass, every face is two-sided with its normal straight up, so the clump is lit
    /// like the ground it grows from.
    /// </summary>
    private static THREE.BufferGeometry flowerClump(int[] petals, int eye, int leaf, double seed)
    {
        var r = rng(seed);
        var pos = new List<double>();
        var col = new List<double>();
        var nrm = new List<double>();
        var leafC = new THREE.Color(leaf);
        var leafTip = new THREE.Color(leaf).lerp(new THREE.Color(0xd8e08a), 0.3);
        var eyeC = new THREE.Color(eye);
        void tri((double x, double y, double z, THREE.Color c) p, (double x, double y, double z, THREE.Color c) q, (double x, double y, double z, THREE.Color c) s)
        {
            foreach (var v in new[] { p, q, s, p, s, q })
            {
                pos.Add(v.x); pos.Add(v.y); pos.Add(v.z);
                col.Add(v.c.r); col.Add(v.c.g); col.Add(v.c.b);
                nrm.Add(0); nrm.Add(1); nrm.Add(0);
            }
        }
        // the leaves, low and spread out round the stalks
        for (int i = 0; i < 6; i++)
        {
            double a = i / 6.0 * Math.PI * 2 + r() * 0.5, len = 0.15 + r() * 0.08, w = 0.045;
            double ca = Math.Cos(a), sa = Math.Sin(a);
            var root = (0.0, 0.01, 0.0, leafC);
            var left = (ca * len * 0.45 - sa * w, 0.05, sa * len * 0.45 + ca * w, leafC);
            var right = (ca * len * 0.45 + sa * w, 0.05, sa * len * 0.45 - ca * w, leafC);
            var tip = (ca * len, 0.08 + r() * 0.04, sa * len, leafTip);
            tri(root, left, tip);
            tri(root, tip, right);
        }
        int count = 3 + (int)Math.Floor(r() * 2);
        for (int k = 0; k < count; k++)
        {
            var pc = new THREE.Color(petals[k % petals.Length]);
            double fa = r() * Math.PI * 2, fd = 0.03 + r() * 0.1;
            double fx = Math.Cos(fa) * fd, fz = Math.Sin(fa) * fd, h = 0.13 + r() * 0.13;
            // the stalk
            tri((fx - 0.008, 0, fz, leafC), (fx + 0.008, 0, fz, leafC), (fx, h, fz, leafC));
            // the petals: a star, its points a little raised so the flower is a shallow cup
            double pr = 0.07 * (0.85 + r() * 0.3), turn = r() * Math.PI;
            var rim = new (double x, double y, double z, THREE.Color c)[10];
            for (int i = 0; i < 10; i++)
            {
                double a = turn + i / 10.0 * Math.PI * 2;
                bool point = i % 2 == 0;
                double rr = point ? pr : pr * 0.42;
                rim[i] = (fx + Math.Cos(a) * rr, h + (point ? 0.022 : 0.004), fz + Math.Sin(a) * rr, pc);
            }
            var mid = (fx, h, fz, pc);
            for (int i = 0; i < 10; i++) tri(mid, rim[i], rim[(i + 1) % 10]);
            // the eye
            var eyeMid = (fx, h + 0.012, fz, eyeC);
            for (int i = 0; i < 5; i++)
            {
                double a0 = i / 5.0 * Math.PI * 2, a1 = (i + 1) / 5.0 * Math.PI * 2;
                tri(eyeMid, (fx + Math.Cos(a0) * 0.017, h + 0.01, fz + Math.Sin(a0) * 0.017, eyeC), (fx + Math.Cos(a1) * 0.017, h + 0.01, fz + Math.Sin(a1) * 0.017, eyeC));
            }
        }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        g.setAttribute("normal", new THREE.Float32BufferAttribute(nrm, 3));
        return g;
    }

    /// <summary>Shapes put into place and piled by material; each pile becomes one mesh (<see cref="mergePiles"/>).</summary>
    private static void pile(Dictionary<THREE.Material, List<THREE.BufferGeometry>> piles, THREE.BufferGeometry geo, THREE.Material mat)
    {
        if (geo.attributes.ContainsKey("uv")) geo.deleteAttribute("uv");
        if (geo.index != null) geo = geo.toNonIndexed();
        if (!piles.TryGetValue(mat, out var list)) piles[mat] = list = new List<THREE.BufferGeometry>();
        list.Add(geo);
    }

    private void mergePiles(Dictionary<THREE.Material, List<THREE.BufferGeometry>> piles, bool shadows)
    {
        foreach (var kv in piles)
        {
            var merged = THREE.BufferGeometryUtils.mergeGeometries(kv.Value);
            if (merged == null)
            {
                UnityEngine.Debug.LogWarning("Island dressing: could not merge one material's parts; drawing them one by one");
                foreach (var one in kv.Value) group.add(new THREE.Mesh(one, kv.Key) { castShadow = shadows, receiveShadow = true });
                continue;
            }
            merged.computeBoundingSphere();
            group.add(new THREE.Mesh(merged, kv.Key) { castShadow = shadows, receiveShadow = true });
        }
    }

    /// <summary>A length of driftwood lying on the ground from (x0, z0) to (x1, z1), bent a little, with a branch stub.</summary>
    private void driftwood(Dictionary<THREE.Material, List<THREE.BufferGeometry>> piles, THREE.Material mat, Func<double> r, double x0, double z0, double x1, double z1, double rad)
    {
        var a = new THREE.Vector3(x0, baseHeight(x0, z0) + rad * 0.55, z0);
        var b = new THREE.Vector3(x1, baseHeight(x1, z1) + rad * 0.45, z1);
        var mid = a.clone().lerp(b, 0.5);
        mid.x += (r() - 0.5) * 0.4;
        mid.z += (r() - 0.5) * 0.4;
        mid.y = Math.Max(mid.y, baseHeight(mid.x, mid.z) + rad * 0.5);
        var curve = new THREE.QuadraticBezierCurve3(a, mid, b);
        pile(piles, jitter(new THREE.TubeGeometry(curve, 8, rad, 7), rad * 0.25, r), mat);
        pile(piles, new THREE.SphereGeometry(rad, 7, 5).translate(a.x, a.y, a.z), mat);
        pile(piles, new THREE.SphereGeometry(rad * 0.9, 7, 5).translate(b.x, b.y, b.z), mat);
        // a broken branch reaching up and out from part way along
        var p0 = curve.getPoint(0.35 + r() * 0.3);
        double ba = r() * Math.PI * 2;
        var p1 = new THREE.Vector3(p0.x + Math.Cos(ba) * 0.45, p0.y + 0.25, p0.z + Math.Sin(ba) * 0.45);
        pile(piles, new THREE.TubeGeometry(new THREE.QuadraticBezierCurve3(p0, p0.clone().lerp(p1, 0.5).add(new THREE.Vector3(0, 0.06, 0)), p1), 4, rad * 0.4, 5), mat);
    }

    // ---------------------------------------------------------------- the green island

    private void dressGreen(List<FindSpot> finds)
    {
        var r = rng(8081);
        // grass grows where the ground is painted green (Island.buildTerrain), not on the bare rock of the summit and the cliff
        double grassy(double x, double z)
        {
            double h = baseHeight(x, z);
            if (h < WATER_LEVEL + 0.3) return 0;
            double edge = 0.55 + (patches(x, z, 7) - 0.5) * 0.7;
            double slope = slopeAt(x, z);
            double bare = Math.Max(smooth(0.3, 0.45, slope), smooth(3.3, 3.65, h) * smooth(0.35, 0.6, patches(x, z, 9)));
            return smooth(edge + 0.05, edge + 0.3, h) * (1 - bare);
        }
        plant(Grass.tuftGeometry(0x4e8a30, 0x9cc75a), swayMaterial(0x24401a), sow(r, grassy, 30, 3, 6, 1.0, 1.1, finds, 0.3), r);
        plant(Grass.tuftGeometry(0x3f7a2c, 0x7fb04a), swayMaterial(0x203a16), sow(r, grassy, 26, 3, 6, 1.0, 1.25, finds, 0.3), r);
        var bloom = swayMaterial(0x1c1c1c);
        plant(flowerClump(new[] { 0xe0483c, 0xef8fb0, 0xe0483c }, 0xf6d465, 0x3f7f32, 11), bloom, sow(r, grassy, 16, 1, 3, 0.7, 1.4, finds, 0.3), r, 0.02);
        plant(flowerClump(new[] { 0xf4cf4f, 0xf6f1e4, 0xf4cf4f }, 0xe58a2e, 0x3f7f32, 23), bloom, sow(r, grassy, 14, 1, 3, 0.7, 1.4, finds, 0.3), r, 0.02);
        dressRuins(r);
        dressWreck(r, finds);
    }

    /// <summary>Moss on the lintels and the altar, vines hanging from the lintels, and fallen chips of stone at the pillars' feet.</summary>
    private void dressRuins(Func<double> r)
    {
        var piles = new Dictionary<THREE.Material, List<THREE.BufferGeometry>>();
        var moss = new THREE.MeshStandardMaterial { color = 0x5c8a3c, roughness = 1, flatShading = true };
        var vine = new THREE.MeshStandardMaterial { color = 0x3d6b2c, roughness = 1 };
        var leaf = new THREE.MeshStandardMaterial { color = 0x5a9640, roughness = 1, flatShading = true, side = THREE.Side.DoubleSide };
        var stone = new THREE.MeshStandardMaterial { color = 0x9a948a, roughness = 0.95, flatShading = true };
        double cx = ruins.x, cz = ruins.z, bse = baseHeight(cx, cz);
        const int N = 6;
        var heights = new[] { 2.8, 2.8, 1.7, 2.6, 2.6, 1.3 };
        (double x, double z) pillar(int i)
        {
            double a = (double)i / N * Math.PI * 2 + 0.4;
            return (Math.Cos(a) * 3.5, Math.Sin(a) * 3.5);
        }
        foreach (var (i, j) in new[] { (0, 1), (3, 4) })
        {
            var (x1, z1) = pillar(i);
            var (x2, z2) = pillar(j);
            double len = JS.Hypot(x2 - x1, z2 - z1) + 0.6;
            double dx = (x2 - x1) / (len - 0.6), dz = (z2 - z1) / (len - 0.6);
            double nx = -dz, nz = dx;
            double mx = cx + (x1 + x2) / 2, mz = cz + (z1 + z2) / 2;
            double top = bse + heights[i] + 0.54;
            double yaw = -Math.Atan2(dz, dx);
            // moss in a couple of patches along the top, spilling a little over its edges
            for (int k = 0; k < 2; k++)
            {
                double along = (k - 0.5) * len * 0.42 + (r() - 0.5) * 0.3, w = len * (0.22 + r() * 0.16);
                var slab = jitter(new THREE.BoxGeometry(w, 0.07, 0.74), 0.03, r);
                slab.rotateY(yaw);
                slab.translate(mx + dx * along, top + 0.02, mz + dz * along);
                pile(piles, slab, moss);
            }
            // vines over both faces, hanging down from the top
            foreach (var side in new[] { -1, 1 })
            {
                int count = 2 + (int)Math.Floor(r() * 2);
                for (int k = 0; k < count; k++)
                {
                    double along = (r() - 0.5) * len * 0.8, hang = 0.5 + r() * 0.85;
                    double bx = mx + dx * along, bz = mz + dz * along;
                    var p0 = new THREE.Vector3(bx + nx * side * 0.3, top + 0.03, bz + nz * side * 0.3);
                    var p1 = new THREE.Vector3(bx + nx * side * 0.39 + dx * (r() - 0.5) * 0.2, top - 0.12, bz + nz * side * 0.39 + dz * (r() - 0.5) * 0.2);
                    var p2 = new THREE.Vector3(bx + nx * side * 0.4 + dx * (r() - 0.5) * 0.3, top - hang, bz + nz * side * 0.4 + dz * (r() - 0.5) * 0.3);
                    var curve = new THREE.QuadraticBezierCurve3(p0, p1, p2);
                    pile(piles, new THREE.TubeGeometry(curve, 6, 0.016, 4), vine);
                    int leaves = (int)Math.Round(hang / 0.13);
                    for (int l = 1; l <= leaves; l++)
                    {
                        var p = curve.getPoint(Math.Min(1, (double)l / leaves));
                        var lf = new THREE.OctahedronGeometry(0.06, 0);
                        lf.scale(1, 0.35, 0.7);
                        lf.rotateZ((r() - 0.5) * 1.2);
                        lf.rotateY(r() * Math.PI * 2);
                        lf.translate(p.x + nx * side * 0.04, p.y, p.z + nz * side * 0.04);
                        pile(piles, lf, leaf);
                    }
                }
            }
        }
        // a cushion of moss on a corner of the altar's top
        {
            var cushion = jitter(new THREE.BoxGeometry(0.7, 0.06, 0.5), 0.03, r);
            cushion.translate(cx - 0.45, bse + 0.84, cz + 0.3);
            pile(piles, cushion, moss);
        }
        // chips of stone fallen at the pillars' feet, and moss creeping up their bases
        for (int i = 0; i < N; i++)
        {
            var (px, pz) = pillar(i);
            for (int k = 0; k < 2; k++)
            {
                double a = r() * Math.PI * 2, d = 0.6 + r() * 0.35;
                double sx = cx + px + Math.Cos(a) * d, sz = cz + pz + Math.Sin(a) * d;
                double s = 0.1 + r() * 0.1;
                var chip = jitter(new THREE.IcosahedronGeometry(s, 0), s * 0.3, r);
                chip.scale(1.2, 0.7, 1);
                chip.translate(sx, baseHeight(sx, sz) + s * 0.3, sz);
                pile(piles, chip, stone);
            }
            double ma = r() * Math.PI * 2;
            var foot = jitter(new THREE.CylinderGeometry(0.5, 0.56, 0.16, 7, 1, false, ma, Math.PI * (0.7 + r() * 0.5)), 0.03, r);
            foot.translate(cx + px, baseHeight(cx + px, cz + pz) + 0.06, cz + pz);
            pile(piles, foot, moss);
        }
        mergePiles(piles, true);
    }

    /// <summary>On the wreck: a broken yard across its mast with a rag of old sail hanging from it, and planks washed up beside it.</summary>
    private void dressWreck(Func<double> r, List<FindSpot> finds)
    {
        var wood = new THREE.MeshStandardMaterial { color = 0x7b5a3a, roughness = 0.95 };
        var grey = new THREE.MeshStandardMaterial { color = 0x8c7d68, roughness = 0.95 };
        var canvas = new THREE.MeshStandardMaterial { color = 0xd6c9a8, roughness = 1, side = THREE.Side.DoubleSide };
        // in the wreck's own space (Island.buildWreck): the mast leans toward -x from its foot at (-0.3, 1.5)
        var g = new THREE.Group();
        g.position.set(wreck.x, baseHeight(wreck.x, wreck.z) - 0.15, wreck.z);
        g.rotation.y = wreckYaw;
        g.rotation.z = 0.12;
        const double yardY = 2.25;
        double mastX = -0.3 - Math.Tan(0.35) * (yardY - 1.5);
        var yard = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.045, 1.25, 7), grey);
        yard.position.set(mastX + 0.05, yardY, 0.1);
        yard.rotation.set(Math.PI / 2 + 0.28, 0, 0);
        yard.castShadow = true;
        g.add(yard);
        // the sail: what is left of it hangs from the yard, torn ragged along its foot and gone at one corner
        var sail = new THREE.PlaneGeometry(1.0, 0.95, 6, 5);
        var sp = sail.attributes.position;
        for (int i = 0; i < sp.count; i++)
        {
            double u = sp.getX(i) / 1.0 + 0.5, v = 0.5 - sp.getY(i) / 0.95;   // u across, v down from the yard
            double drop = v * (0.95 - 0.35 * u) + (v > 0.95 ? Math.Sin(u * 23) * 0.06 : 0);
            double across = (u - 0.5) * 1.0;
            sp.setXYZ(i, Math.Sin(v * 2.3 + u * 1.5) * 0.06, -drop - (across) * 0.28, across);
        }
        sail.computeVertexNormals();
        var rag = new THREE.Mesh(sail, canvas);
        rag.position.set(mastX + 0.09, yardY - 0.02, 0.1);
        rag.castShadow = true;
        g.add(rag);
        group.add(g);
        // planks washed up on the sand round it
        var piles = new Dictionary<THREE.Material, List<THREE.BufferGeometry>>();
        for (int k = 0, tries = 0; k < 3 && tries < 40; tries++)
        {
            double a = r() * Math.PI * 2, d = 1.9 + r() * 1.2;
            double x = wreck.x + Math.Cos(a) * d, z = wreck.z + Math.Sin(a) * d;
            if (baseHeight(x, z) < WATER_LEVEL + 0.05 || finds.Any(f => JS.Hypot(f.x - x, f.z - z) < 1.5)) continue;
            k++;
            var plank = new THREE.BoxGeometry(1.1 + r() * 0.5, 0.05, 0.15 + r() * 0.05);
            plank.rotateZ((r() - 0.5) * 0.08);
            plank.rotateY(r() * Math.PI);
            plank.translate(x, baseHeight(x, z) + 0.01, z);
            pile(piles, plank, k % 2 == 0 ? grey : wood);
        }
        mergePiles(piles, true);
    }

    // ---------------------------------------------------------------- Lagoon Cay

    private void dressLagoon(List<FindSpot> finds)
    {
        var r = rng(9092);
        // the beach grass along the top of the ring, where Island.buildTerrain paints it, and a little down its sides
        double crest(double x, double z)
        {
            double h = baseHeight(x, z);
            if (h < 0.55) return 0;
            double edge = 1.45 + (patches(x, z, 7) - 0.5) * 0.9;
            return smooth(edge - 0.45, edge + 0.1, h) * smooth(0.22, 0.5, patches(x, z, 5));
        }
        // the same grass as the main beach's dunes, so the cay looks like the shore you sailed from
        plant(Grass.tuftGeometry(), swayMaterial(0x3d4a1c), sow(r, crest, 34, 3, 7, 1.1, 1.1, finds, 0.3), r);
        plant(Grass.tuftGeometry(0x85a04a, 0xc9d27e), swayMaterial(0x34401a), sow(r, crest, 18, 2, 5, 0.9, 1.0, finds, 0.3), r);
        // morning glory: pink and white flowers that creep over the dune sand
        double sand(double x, double z)
        {
            double h = baseHeight(x, z);
            return smooth(0.7, 1.1, h) * (1 - 0.6 * crest(x, z)) * smooth(0.35, 0.6, patches(x, z, 13));
        }
        plant(flowerClump(new[] { 0xc86fb0, 0xe9b4d8, 0xc86fb0 }, 0xf6e7a0, 0x4f8a3a, 37), swayMaterial(0x1c1c1c), sow(r, sand, 16, 1, 3, 0.8, 1.35, finds, 0.3), r, 0.02);
        // bleached driftwood washed up along the lagoon's shore
        var piles = new Dictionary<THREE.Material, List<THREE.BufferGeometry>>();
        var bleached = new THREE.MeshStandardMaterial { color = 0xb9ad97, roughness = 1 };
        for (int k = 0, tries = 0; k < 4 && tries < 400; tries++)
        {
            double a = r() * Math.PI * 2, d = spec.R * (0.4 + r() * 0.55);
            double x = spec.x + Math.Cos(a) * d, z = spec.z + Math.Sin(a) * d;
            double h = baseHeight(x, z);
            if (h < 0.15 || h > 0.6 || !plantable(x, z, finds, 0.25)) continue;
            double ta = a + Math.PI / 2 + (r() - 0.5) * 0.8, len = 1.4 + r() * 0.9;
            double x1 = x + Math.Cos(ta) * len, z1 = z + Math.Sin(ta) * len;
            if (baseHeight(x1, z1) < 0.1 || !plantable(x1, z1, finds, 0.3)) continue;
            k++;
            driftwood(piles, bleached, r, x, z, x1, z1, 0.08 + r() * 0.05);
        }
        mergePiles(piles, true);
    }

    // ---------------------------------------------------------------- Ember Rock

    private void dressEmber(List<FindSpot> finds)
    {
        var r = rng(7073);
        // dry grass where the scrub clings to the lower cone (Island.buildTerrain)
        double scrub(double x, double z)
        {
            double h = baseHeight(x, z);
            return smooth(1.1, 1.8, h) * (1 - smooth(3.8, 5.4, h)) * smooth(0.42, 0.62, patches(x, z, 5));
        }
        plant(Grass.tuftGeometry(0x66733a, 0xc2bf72), swayMaterial(0x2a2e14), sow(r, scrub, 22, 3, 6, 0.9, 0.95, finds, 0.32), r);
        plant(flowerClump(new[] { 0xe7c34a, 0xe58a3a }, 0x8a3a1a, 0x5d7436, 53), swayMaterial(0x1c1c1c), sow(r, scrub, 7, 1, 2, 0.6, 1.0, finds, 0.32), r, 0.02);
        // the vents, up on the cone: a ring of black stones round a crack, crusted yellow with sulphur
        var piles = new Dictionary<THREE.Material, List<THREE.BufferGeometry>>();
        var basalt = new[] { 0x2c2a28, 0x3b3835 }.Select(c => new THREE.MeshStandardMaterial { color = c, roughness = 0.95, flatShading = true }).ToArray();
        var sulphur = new THREE.MeshStandardMaterial { color = 0x9c8f52, roughness = 1, flatShading = true };
        var throat = new THREE.MeshStandardMaterial { color = 0x161412, roughness = 1 };
        double[] angles = { 0.4, 2.5, 4.4 };
        foreach (var a0 in angles)
        {
            (double x, double z)? at = null;
            for (int tries = 0; tries < 60 && at == null; tries++)
            {
                double a = a0 + (r() - 0.5) * 0.8, d = spec.R * (0.27 + r() * 0.13);
                double x = spec.x + Math.Cos(a) * d, z = spec.z + Math.Sin(a) * d;
                double h = baseHeight(x, z);
                if (h < 3.0 || h > 7.2 || JS.Hypot(x - cairn.x, z - cairn.z) < 2.5 || !plantable(x, z, finds, 0.4)) continue;
                at = (x, z);
            }
            if (at == null) continue;
            var (vx, vz) = at.Value;
            var n = groundNormal(vx, vz);
            var q = new THREE.Quaternion().setFromUnitVectors(new THREE.Vector3(0, 1, 0), n);
            double vy = baseHeight(vx, vz);
            double yaw = r() * Math.PI;
            // a flat shape lying on the slope, a little above it
            THREE.BufferGeometry onSlope(THREE.BufferGeometry geo, double lift)
            {
                geo.rotateY(yaw);
                geo.applyQuaternion(q);
                geo.translate(vx + n.x * lift, vy + n.y * lift, vz + n.z * lift);
                return geo;
            }
            pile(piles, onSlope(blob(0.62, 0.44, 0.14, r), 0.025), sulphur);
            pile(piles, onSlope(blob(0.34, 0.15, 0.25, r), 0.04), throat);
            for (int k = 0; k < 7; k++)
            {
                double a = k / 7.0 * Math.PI * 2 + r() * 0.4, d = 0.5 + r() * 0.15, s = 0.12 + r() * 0.1;
                double sx = vx + Math.Cos(a) * d, sz = vz + Math.Sin(a) * d;
                var stone = jitter(new THREE.IcosahedronGeometry(s, 0), s * 0.3, r);
                stone.scale(1, 0.75, 1);
                stone.translate(sx, baseHeight(sx, sz) + s * 0.25, sz);
                pile(piles, stone, basalt[k % 2]);
            }
            vents.Add(new Vent { x = vx, y = vy, z = vz, phase = r() });
            ventShapes.Add(onSlope(blob(0.26, 0.09, 0.3, r), 0.05));
        }
        mergePiles(piles, false);
    }

    /// <summary>the glowing cracks of the vents, kept until the glow is made after the haze (<see cref="dressGlow"/>)</summary>
    private readonly List<THREE.BufferGeometry> ventShapes = new List<THREE.BufferGeometry>();

    /// <summary>A flat, ragged oval lying in the x-z plane: `rx` by `rz` metres, its edge jittered by `rough` of its size.</summary>
    private static THREE.BufferGeometry blob(double rx, double rz, double rough, Func<double> r)
    {
        const int SEG = 12;
        var pos = new List<double> { 0, 0, 0 };
        var idx = new List<int>();
        for (int i = 0; i < SEG; i++)
        {
            double a = i / (double)SEG * Math.PI * 2, k = 1 + (r() - 0.5) * 2 * rough;
            pos.Add(Math.Cos(a) * rx * k); pos.Add(0); pos.Add(Math.Sin(a) * rz * k);
        }
        for (int i = 0; i < SEG; i++) idx.AddRange(new[] { 0, 1 + (i + 1) % SEG, 1 + i });
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setIndex(idx);
        g.computeVertexNormals();
        return g;
    }

    /// <summary>Which way is up from the ground at (x, z).</summary>
    private static THREE.Vector3 groundNormal(double x, double z)
    {
        const double e = 0.5;
        double nx = baseHeight(x - e, z) - baseHeight(x + e, z);
        double nz = baseHeight(x, z - e) - baseHeight(x, z + e);
        return new THREE.Vector3(nx, 2 * e, nz).normalize();
    }

    /// <summary>
    /// The vents' own light, made after the island's haze so the distance never greys it: the cracks, a soft warm glow over
    /// each that shows after dark, and the puffs of steam that rise from them.
    /// </summary>
    private void dressGlow()
    {
        if (vents.Count == 0) return;
        emberMat = new THREE.MeshBasicMaterial { color = 0x2a0f08, fog = false, toneMapped = false };
        var cracks = THREE.BufferGeometryUtils.mergeGeometries(ventShapes.Select(g => g.index != null ? g.toNonIndexed() : g).ToList());
        if (cracks != null) group.add(new THREE.Mesh(cracks, emberMat));
        ventShapes.Clear();
        ventGlowMat = new THREE.SpriteMaterial { map = Lighthouse.glowTexture(), color = 0xff7a30, blending = THREE.Blending.AdditiveBlending, depthWrite = false, fog = false, transparent = true, toneMapped = false, opacity = 0 };
        puffTex ??= makePuffTexture();
        foreach (var v in vents)
        {
            v.glow = new THREE.Sprite(ventGlowMat);
            v.glow.position.set(v.x, v.y + 0.35, v.z);
            v.glow.scale.setScalar(2.4);
            v.glow.visible = false;
            // drawn after the sea (which follows the eye, so it would otherwise be sorted last and paint over them)
            v.glow.renderOrder = 5;
            group.add(v.glow);
            v.puffs = new THREE.Sprite[3];
            v.puffMats = new THREE.SpriteMaterial[3];
            for (int k = 0; k < 3; k++)
            {
                v.puffMats[k] = new THREE.SpriteMaterial { map = puffTex, color = 0xeeeae2, depthWrite = false, fog = false, transparent = true, opacity = 0 };
                v.puffs[k] = new THREE.Sprite(v.puffMats[k]);
                v.puffs[k].position.set(v.x, v.y, v.z);
                v.puffs[k].visible = false;
                v.puffs[k].renderOrder = 5;
                group.add(v.puffs[k]);
            }
        }
    }

    /// <summary>A soft round puff, densest in the middle and gone at its edge.</summary>
    private static THREE.CanvasTexture makePuffTexture()
    {
        const int N = 64;
        var c = new TexturePainter(N, N);
        var g = c.getContext("2d");
        var img = g.createImageData(N, N);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                double dx = x + 0.5 - N / 2.0, dy = y + 0.5 - N / 2.0, d = Math.Sqrt(dx * dx + dy * dy) / (N / 2.0);
                double a = d >= 1 ? 0 : Math.Exp(-d * d * 3.4) * (1 - d * d);
                int i = (y * N + x) * 4;
                img.data[i] = img.data[i + 1] = img.data[i + 2] = 255;
                img.data[i + 3] = (byte)Math.Round(255 * Math.Min(1, Math.Max(0, a)));
            }
        g.putImageData(img, 0, 0);
        return new THREE.CanvasTexture(c);
    }

    /// <summary>Each frame: the grass sways, and on Ember Rock the steam rises and the cracks glow as the dark comes on.</summary>
    private void updateDressing(double t, double dt, double night, double camX, double camZ)
    {
        swayTime.f = t;
        if (vents.Count == 0 || emberMat == null) return;
        // a dark red crack by day, ember orange after dark, breathing slowly
        double breathe = 0.85 + 0.15 * Math.Sin(t * 1.3);
        double k = night * breathe;
        emberMat.color.setRGB(0.17 + 0.83 * k, 0.06 + 0.36 * k, 0.03 + 0.09 * k);
        ventGlowMat.opacity = 0.75 * night * breathe;
        bool near = JS.Hypot(camX - spec.x, camZ - spec.z) < 260;
        foreach (var v in vents)
        {
            v.glow.visible = near && night > 0.02;
            for (int i = 0; i < v.puffs.Length; i++)
            {
                var p = v.puffs[i];
                p.visible = near;
                if (!near) continue;
                // each puff rises, swells and drifts off with the wind, fading in at the vent and out above it
                double u = ((t * 0.2 + v.phase + i / 3.0) % 1 + 1) % 1;
                p.position.set(v.x + u * 0.9, v.y + 0.2 + u * 2.8, v.z + u * 0.5);
                p.scale.setScalar(0.5 + u * 2.0);
                v.puffMats[i].opacity = 0.36 * Math.Pow(Math.Sin(Math.PI * u), 1.4);
                // dim after dark (the sprite has no light of its own), and lit warm from below by the vent
                double lum = 1 - 0.72 * night, warm = night * (1 - u) * 0.6;
                v.puffMats[i].color.setRGB(0.93 * lum + 0.55 * warm, 0.92 * lum + 0.2 * warm, 0.89 * lum + 0.05 * warm);
            }
        }
    }
}
