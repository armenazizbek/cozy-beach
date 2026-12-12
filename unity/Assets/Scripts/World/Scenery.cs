using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/Scenery.ts

public class Scenery
{
    private class Nut
    {
        /// <summary>the coconut as built (a description), realised once; from then on its GameObject is posed directly</summary>
        public THREE.Mesh mesh;
        public UnityEngine.Transform t;
        /// <summary>how big it is (it swells out on a palm that has just grown up), and whether it is drawn</summary>
        public double size = 1;
        public bool shown = true;
        public THREE.Group crown;
        /// <summary>where it hangs in its palm's coconut group</summary>
        public THREE.Vector3 home;
        /// <summary>seconds until it comes out on the tree (on a palm still growing, until it is grown)</summary>
        public double regrow;
        /// <summary>0..1 how far it has swollen out on the tree</summary>
        public double growT;
    }

    private class Palm
    {
        public THREE.Group group;
        /// <summary>what sways: the crown's group, or for a palm out across the land its one crown mesh</summary>
        public THREE.Object3D crown;
        public double phase, x, z;
        /// <summary>the small parts that only matter up close: the rings on the trunk, and the coconuts</summary>
        public THREE.Mesh rings;
        public THREE.Group nuts;
        /// <summary>half the fronds, kept at every distance</summary>
        public THREE.Mesh crownA;
        /// <summary>the other half, which shrink away far off</summary>
        public THREE.Mesh crownB;
        /// <summary>the coconut group's and the far-off fronds' GameObjects (unity/UI_PLAN.md B1)</summary>
        public UnityEngine.Transform nutsT, crownBT;
        /// <summary>0 = every part, 1 = no rings or coconuts, 2 = and half the fronds</summary>
        public int lod;
        /// <summary>0..1 how much of the small detail is showing</summary>
        public double k, kf;
        /// <summary>its own coconuts (a beach palm's)</summary>
        public List<Nut> own;
    }

    public class Trunk
    {
        public double x, z;
    }

    /// <summary>How far a palm is before it is drawn with fewer parts. Well beyond the reach of the sun's shadow, so shadows are unchanged.</summary>
    private const double LOD_MID = 42;
    private const double LOD_FAR = 90;

    public readonly THREE.Group group = new THREE.Group();
    /// <summary>trunk footprints, for simple collision</summary>
    public readonly List<Trunk> trunks = new List<Trunk>();
    private readonly List<Palm> palms = new List<Palm>();
    private readonly List<Nut> nuts = new List<Nut>();
    /// <summary>
    /// A mountain of the range round the beach. It is drawn far off in the colour of the haze, and lit as rock when the player
    /// comes close to it; it is also where the land ends, so `rGround` is how wide it is where it meets the ground.
    /// </summary>
    public class Mountain
    {
        public double x, z, rGround;
        /// <summary>the cone itself: its radius at its foot, how tall it is, and where its foot is</summary>
        public double radius, height, footY;
        public int row;
        public THREE.MeshStandardMaterial mat;
        public double lastNear = -1;
        public THREE.Color lastHaze = new THREE.Color(-1, -1, -1);
    }

    /// <summary>every mountain of the range; the land is everything inside it</summary>
    public readonly List<Mountain> mountains = new List<Mountain>();
    private static List<Mountain> range = new List<Mountain>();
    /// <summary>the haze colour of each row of the range, eased toward the sky's</summary>
    private readonly THREE.Color[] rowHaze = { new THREE.Color(0x6f8fa6), new THREE.Color(0x6f8fa6) };
    private static readonly double[] ROW_HAZE = { 0.55, 0.35 };
    private static readonly THREE.Color WHITE = new THREE.Color(0xffffff);
    private readonly THREE.Color mixed = new THREE.Color();

    /// <summary>No one walks further than this from the middle of the beach, between the mountains or past them.</summary>
    public const double LAND_R = 215;

    /// <summary>True where a point is on the land, at least `margin` clear of the mountains and the far edge of it.</summary>
    public static bool onLand(double x, double z, double margin = 0)
    {
        if (JS.Hypot(x, z) > LAND_R - margin) return false;
        foreach (var m in range) if (JS.Hypot(x - m.x, z - m.z) < m.rGround + 2 + margin) return false;
        return true;
    }

    /// <summary>Moves a point back onto the land: out of the foot of any mountain, and inside the far edge.</summary>
    public void keepOnLand(ref double x, ref double z, double extra = 0)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            double r = JS.Hypot(x, z), lim = LAND_R - extra;
            if (r > lim)
            {
                x *= lim / r;
                z *= lim / r;
            }
            foreach (var m in mountains)
            {
                double dx = x - m.x, dz = z - m.z, d = JS.Hypot(dx, dz), min = m.rGround + 2 + extra;
                if (d >= min || d < 1e-6) continue;
                x = m.x + dx / d * min;
                z = m.z + dz / d * min;
            }
        }
    }
    private readonly THREE.Color tmp = new THREE.Color();
    /// <summary>false until the rows' haze has been set once</summary>
    private bool hazeSet;
    /// <summary>the clock the fronds sway by, in their shader</summary>
    private readonly THREE.Uniform swayTime = new THREE.Uniform(0.0);
    private THREE.MeshStandardMaterial frondMatRef;

    /// <summary>
    /// Realised once under World.Land. What changes is moved on the GameObjects directly (unity/UI_PLAN.md B1): the coconuts
    /// (which swell out on a palm that has just grown up), each palm's coconut group and far-off half of its fronds; the
    /// mountains' haze colours and the fronds' sway clock are pushed as they change.
    /// </summary>
    private UnityEngine.Transform root;
    private bool placed;

    /// <summary>The scenery's GameObjects under the world root, once placed.</summary>
    public UnityEngine.Transform Root => root;

    /// <summary>Puts the scenery into the world as native objects.</summary>
    public void Place()
    {
        var live = Realizer.Realize(group, World.Land, World.Layer);
        root = live.root;
        foreach (var n in nuts)
        {
            n.t = live[n.mesh];
        }
        foreach (var p in palms)
        {
            if (p.nuts == null) continue;
            p.nutsT = live[p.nuts];
            p.crownBT = live[p.crownB];
        }
        // palms grown before the scenery was placed (from a save): sized for how far they had grown, coconuts as they were
        grownRootT = live[grownGroup];
        foreach (var gp in grown.Values)
        {
            gp.t = live[gp.palm.group];
            gp.t.localScale = UnityEngine.Vector3.one * (float)grownScale(gp.growth);
            foreach (var n in gp.palm.own) PoseNut(n);
        }
        placed = true;
    }

    /// <summary>Sets a coconut's GameObject from its numbers, on its palm. Hidden, it is left as it was.</summary>
    private static void PoseNut(Nut n)
    {
        if (n.t == null) return;
        if (n.t.gameObject.activeSelf != n.shown) n.t.gameObject.SetActive(n.shown);
        if (!n.shown) return;
        n.t.localPosition = GameSpace.V(n.home.x, n.home.y, n.home.z);
        n.t.localScale = UnityEngine.Vector3.one * (float)n.size;
    }

    public Scenery()
    {
        // the mountains first: the palms out across the land keep clear of them
        buildMountains();
        buildPalms();
        gatherStill();
        // the palms that come up on the beach as the days go by (addGrown), each its own static group under this one
        group.add(grownGroup);
    }

    // ------------------------------------------------------------ palms that grow

    /// <summary>A palm that came up on the beach during the game: it grows from a sapling and only bears coconuts once mature.</summary>
    private class GrownPalm
    {
        public Palm palm;
        /// <summary>its own GameObject, scaled as it grows</summary>
        public UnityEngine.Transform t;
        /// <summary>0 a sapling, 1 fully grown</summary>
        public double growth = -1;
        public bool mature, solid;
    }

    private readonly THREE.Group grownGroup = new THREE.Group { name = "grown palms", syncStatic = true };
    private UnityEngine.Transform grownRootT;
    private readonly Dictionary<int, GrownPalm> grown = new Dictionary<int, GrownPalm>();
    /// <summary>how big a palm is for how far it has grown: a knee-high sapling at 0, full size at 1</summary>
    private static double grownScale(double g)
    {
        double e = Math.Max(0, Math.Min(1, g));
        e = e * e * (3 - 2 * e);
        return 0.12 + 0.88 * e;
    }

    /// <summary>
    /// A palm that came up on the beach: the same tree as the beach's own (its shape from `seed`), standing at (x, z), grown
    /// `growth` of the way (0..1). Its coconuts stay off it until it is fully grown; its trunk is solid once it is waist high.
    /// </summary>
    public void addGrown(int id, double x, double z, int seed, double growth)
    {
        if (grown.ContainsKey(id)) return;
        var palm = makeBeachPalm(x, z, Stones.rng(seed));
        grownGroup.add(palm.group);
        palms.Add(palm);
        // no coconuts yet: they come out on the tree when it is grown (setGrowth). One already grown keeps them.
        foreach (var n in palm.own)
        {
            if (growth >= 1) break;
            n.shown = false;
            n.regrow = double.PositiveInfinity;
            n.size = 0.01;
        }
        var gp = new GrownPalm { palm = palm };
        grown[id] = gp;
        if (placed) realizeGrown(gp);
        setGrowth(id, growth);
    }

    /// <summary>Puts a palm added after the scenery was placed into the world, with its coconuts.</summary>
    private void realizeGrown(GrownPalm gp)
    {
        var live = Realizer.Realize(gp.palm.group, grownRootT, World.Layer);
        gp.t = live.root;
        foreach (var n in gp.palm.own)
        {
            n.t = live[n.mesh];
            PoseNut(n);
        }
        gp.palm.nutsT = live[gp.palm.nuts];
        gp.palm.crownBT = live[gp.palm.crownB];
        // start the distance detail afresh, so the coconut group and the far fronds get set for where the camera is
        gp.palm.k = gp.palm.kf = -1;
    }

    /// <summary>How far grown palm `id` is (0..1): its size, whether its trunk stops the player, and its coconuts once mature.</summary>
    public void setGrowth(int id, double growth)
    {
        if (!grown.TryGetValue(id, out var gp)) return;
        growth = Math.Max(0, Math.Min(1, growth));
        if (Math.Abs(growth - gp.growth) < 1e-4 && gp.t != null) return;
        gp.growth = growth;
        if (gp.t != null) gp.t.localScale = UnityEngine.Vector3.one * (float)grownScale(growth);
        if (!gp.solid && growth >= 0.4)
        {
            gp.solid = true;
            trunks.Add(new Trunk { x = gp.palm.x, z = gp.palm.z });
        }
        if (!gp.mature && growth >= 1)
        {
            // grown: the coconuts swell out on it
            gp.mature = true;
            foreach (var n in gp.palm.own) n.regrow = 0;
        }
    }

    /// <summary>For the tests: how many grown palms there are, how many are mature, and how many coconuts hang on them.</summary>
    public string describeGrown()
    {
        int mature = grown.Values.Count(g => g.mature);
        int hanging = grown.Values.Sum(g => g.palm.own.Count(n => n.shown));
        return $"{grown.Count} grown palm(s), {mature} mature, {hanging} coconut(s) on them";
    }

    /// <summary>Where grown palm `id` stands and how far it has grown, or null.</summary>
    public (double x, double z, double growth)? grownAt(int id) =>
        grown.TryGetValue(id, out var gp) ? (gp.palm.x, gp.palm.z, gp.growth) : ((double, double, double)?)null;

    /// <summary>For the tests: how high grown palm `id`'s crown will stand above its foot once it is fully grown, or 0.</summary>
    public double grownCrownHeight(int id) => grown.TryGetValue(id, out var gp) ? gp.palm.crown.position.y : 0;

    /// <summary>
    /// The scene copy walks every object every frame unless it sits in a static group (Object3D.syncStatic). The mountains,
    /// the palms out across the land (their crowns sway in the shader) and their shared trunk mesh never move: they go into
    /// one such group. The beach's own palms go into another; each palm is a static group itself, and the distance detail
    /// that changes one touch()es it, which marks this group too, so only that frame walks the palms again.
    /// Nothing moves in the world: both groups sit where the scenery's own group is.
    /// </summary>
    private void gatherStill()
    {
        var still = new THREE.Group { name = "scenery still", syncStatic = true };
        var beachPalms = new THREE.Group { name = "beach palms", syncStatic = true };
        foreach (var c in group.children.ToList())
        {
            if (palms.Any(p => p.group == c)) beachPalms.add(c);
            else still.add(c);
        }
        group.add(still, beachPalms);
    }

    // ------------------------------------------------------------ palms

    private THREE.BufferGeometry frondGeometry()
    {
        var geo = new THREE.PlaneGeometry(0.7, 3.4, 3, 10);
        var p = geo.attributes.position;
        for (int i = 0; i < p.count; i++)
        {
            double x = p.getX(i);
            double t = (p.getY(i) + 1.7) / 3.4; // 0 at the base, 1 at the tip
            double taper = Math.Sin(Math.PI * Math.Min(1, t * 1.05 + 0.02)) * 0.85 + 0.15;
            p.setX(i, x * taper);
            // droop and a slight fold, both towards +z: the frond is tilted up out of the crown by turning +y towards +z,
            // so +z is downwards there and the tip arches over and hangs, the leaflets falling either side of the midrib
            p.setZ(i, t * t * 1.7 + Math.Abs(x) * 0.25);
            p.setY(i, p.getY(i) + 1.7);
        }
        geo.computeVertexNormals();
        return geo;
    }

    /// <summary>No palm within this many metres of the pier's middle line, from this far up the beach out to its end.</summary>
    private const double PIER_CLEAR_HALF = 4.5, PIER_CLEAR_RUN = 14;

    private void buildPalms()
    {
        var rand = Stones.rng(7);
        var frondGeo = frondGeometry();
        var frondCols = new[] { 0x3f8f3a, 0x4d9d41, 0x35802f }.Select(c => new THREE.Color(c)).ToArray();
        // the crowns sway in the shader (Cozy/PalmSway), so no palm's crown has to be turned on the CPU each frame
        var frondMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.85, side = THREE.Side.DoubleSide, customShader = "Cozy/PalmSway" };
        frondMat.customUniforms["uTime"] = swayTime;
        frondMatRef = frondMat;
        var trunkMat = new THREE.MeshStandardMaterial { color = 0x8a6a46, roughness = 1 };
        var nutMat = new THREE.MeshStandardMaterial { color = 0x5a3a1e, roughness = 0.7 };
        palmKit = (frondGeo, frondCols, frondMat, trunkMat, nutMat);

        var spots = new List<(double x, double z)>();
        // lining both sides of the beach
        for (int i = 0; i < 20; i++) spots.Add((-(64 + rand() * 12), -66 + rand() * 106));
        for (int i = 0; i < 20; i++) spots.Add((64 + rand() * 12, -66 + rand() * 106));
        // inland behind the camp
        for (int i = 0; i < 20; i++) spots.Add(((rand() - 0.5) * 130, -(66 + rand() * 10)));
        // scattered across the open beach
        for (int i = 0; i < 46; i++) spots.Add(((rand() - 0.5) * 128, -44 + rand() * 72));
        // leaning toward the water
        for (int i = 0; i < 18; i++) spots.Add(((rand() - 0.5) * 130, 34 + rand() * 3));
        // and out across the rest of the land, in groves, from the shore back to the mountains. These come from a sequence of
        // their own, after all the others, so every palm on the middle of the beach stays where it always stood
        var grove = Stones.rng(77);
        var more = new List<(double x, double z)>();
        bool free(double x, double z) =>
            !(Math.Abs(x) < 76 && z > -78) && z < 33 && onLand(x, z, 5) && baseHeight(x, z) > WATER_LEVEL + 0.4 &&
            JS.Hypot(x - OldHouse.X, z - OldHouse.Z) > 9 && !CoveNets.inEntrance(x, z) &&
            spots.All(p => JS.Hypot(p.x - x, p.z - z) > 3.5) && more.All(p => JS.Hypot(p.x - x, p.z - z) > 3.5);
        for (int g = 0, tries = 0; g < 40 && tries < 4000; tries++)
        {
            double a = grove() * Math.PI * 2, d = 75 + grove() * 135;
            double gx = Math.Sin(a) * d, gz = -Math.Abs(Math.Cos(a)) * d + 32;
            if (!free(gx, gz)) continue;
            more.Add((gx, gz));
            int n = 1 + (int)Math.Floor(grove() * 5);
            for (int i = 0; i < n * 4 && n > 0; i++)
            {
                double aa = grove() * Math.PI * 2, dd = 3.5 + grove() * 5;
                double px = gx + Math.Cos(aa) * dd, pz = gz + Math.Sin(aa) * dd;
                if (!free(px, pz)) continue;
                more.Add((px, pz));
                n--;
            }
            g++;
        }
        // the volleyball court past the nets at the east end stays open sand: a palm that would stand on it (or right beside
        // it) moves to just outside, so every other palm, and the shape of each, stays as it was
        for (int i = 0; i < more.Count; i++) more[i] = Volleyball.clearOfCourt(more[i].x, more[i].z);
        // and so does the archery range beyond it
        for (int i = 0; i < more.Count; i++) more[i] = Archery.clearOfRange(more[i].x, more[i].z);
        // and the crab track inland of the court
        for (int i = 0; i < more.Count; i++) more[i] = CrabRace.clearOfTrack(more[i].x, more[i].z);
        int innerCount = spots.Count;
        outerTrunks.Clear();
        spots.AddRange(more);
        int index = -1;

        foreach (var (spotX, spotZ) in spots)
        {
            index++;
            if (index >= innerCount)
            {
                // out across the land, a palm is two meshes, not a dozen: the frame rate stays where it was with a hundred more
                buildOuterPalm(spotX, spotZ, rand, frondGeo, frondCols, frondMat, trunkMat);
                continue;
            }
            if (JS.Hypot(spotX, spotZ - CAMP_Z) < 15) continue; // keep the camp clear
            // keep the pier and the walk down to it clear: a palm there is moved aside, not dropped, so every other palm
            // keeps the shape it always had
            double x = spotX, z = spotZ;
            if (z > Pier.Z0 - PIER_CLEAR_RUN && Math.Abs(x - Pier.X) < PIER_CLEAR_HALF)
                x = Pier.X + (x < Pier.X ? -PIER_CLEAR_HALF : PIER_CLEAR_HALF);
            // and the ways in through the cove's nets: a palm in front of a gap is moved along the net past its post
            (x, z) = CoveNets.clearOfEntrances(x, z);
            var palm = makeBeachPalm(x, z, rand);
            group.add(palm.group);
            palms.Add(palm);
            trunks.Add(new Trunk { x = x, z = z });
        }
        if (outerTrunks.Count > 0)
        {
            var all = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(outerTrunks), trunkMat);
            all.castShadow = true;
            all.receiveShadow = true;
            group.add(all);
        }
    }

    /// <summary>the shared pieces every beach palm is made of: the frond shape and colours, and the frond, trunk and coconut materials</summary>
    private (THREE.BufferGeometry frondGeo, THREE.Color[] frondCols, THREE.Material frondMat, THREE.Material trunkMat, THREE.Material nutMat) palmKit;

    /// <summary>
    /// One palm of the beach, standing at (x, z): a leaning trunk with its rings, a crown of fronds in two halves (the far-off
    /// detail drops one) and a few coconuts that can be shot down. Every number comes from `rand`, in the order it always has,
    /// so the beach's palms stay as they were.
    /// </summary>
    private Palm makeBeachPalm(double x, double z, Func<double> rand)
    {
        var (frondGeo, frondCols, frondMat, trunkMat, nutMat) = palmKit;
        var own = new List<Nut>();
        var g = new THREE.Group();
        double h = 5.5 + rand() * 3;
        double lean = (rand() - 0.5) * 2.2;
        double leanDir = rand() * Math.PI * 2;
        var curve = new THREE.QuadraticBezierCurve3(
            new THREE.Vector3(0, 0, 0),
            new THREE.Vector3(Math.Cos(leanDir) * lean * 0.2, h * 0.55, Math.Sin(leanDir) * lean * 0.2),
            new THREE.Vector3(Math.Cos(leanDir) * lean, h, Math.Sin(leanDir) * lean));
        // the trunk reaches well down into the sand, so even the deepest hole never uncovers its foot
        var rootGeo = new THREE.CylinderGeometry(0.2, 0.22, 2, 8);
        rootGeo.translate(0, -1, 0);
        // rings along the trunk (and down the buried foot, in case someone digs beside the tree)
        var ringGeos = new List<THREE.BufferGeometry>();
        for (int i = -3; i < 12; i++)
        {
            var pt = i > 0 ? curve.getPoint(i / 12.0) : new THREE.Vector3(0, i / 12.0 * h, 0);
            var ring = new THREE.TorusGeometry(0.21 - Math.Max(0, i) * 0.004, 0.03, 5, 10);
            ring.rotateX(Math.PI / 2);
            ring.translate(pt.x, pt.y, pt.z);
            ringGeos.Add(ring);
        }
        // the rings are part of the trunk's own mesh: one draw (and one shadow draw) per palm instead of two
        var parts = new List<THREE.BufferGeometry> { rootGeo, new THREE.TubeGeometry(curve, 14, 0.2, 8) };
        parts.AddRange(ringGeos);
        var trunk = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(parts), trunkMat);
        trunk.castShadow = true;
        trunk.receiveShadow = true;
        g.add(trunk);
        var crown = new THREE.Group();
        crown.position.copy(curve.getPoint(1));
        var halves = new[] { new List<THREE.BufferGeometry>(), new List<THREE.BufferGeometry>() };
        var nutGroup = new THREE.Group();
        crown.add(nutGroup);
        const int fronds = 9;
        for (int i = 0; i < fronds; i++)
        {
            var f = new THREE.Object3D();
            f.rotation.order = "YXZ";
            f.rotation.y = (double)i / fronds * Math.PI * 2 + rand() * 0.3;
            f.rotation.x = Math.PI / 2 - (0.35 + rand() * 0.4);
            f.scale.setScalar(0.9 + rand() * 0.35);
            f.updateMatrix();
            var shade = frondCols[i % 3];
            var geo = frondGeo.clone().applyMatrix4(f.matrix);
            var tintArr = new float[geo.attributes.position.count * 3];
            for (int k = 0; k < tintArr.Length; k += 3) { tintArr[k] = (float)shade.r; tintArr[k + 1] = (float)shade.g; tintArr[k + 2] = (float)shade.b; }
            geo.setAttribute("color", new THREE.BufferAttribute(tintArr, 3));
            halves[i % 2].Add(geo);
        }
        var crownA = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(halves[0]), frondMat);
        var crownB = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(halves[1]), frondMat);
        crownA.castShadow = crownB.castShadow = true;
        crown.add(crownA, crownB);
        int nutCount = 3 + (int)Math.Floor(rand() * 3);
        for (int i = 0; i < nutCount; i++)
        {
            var nut = new THREE.Mesh(new THREE.SphereGeometry(0.17, 10, 8), nutMat);
            double a = (double)i / nutCount * Math.PI * 2 + rand();
            nut.position.set(Math.Cos(a) * 0.22, -0.28 - rand() * 0.1, Math.Sin(a) * 0.22);
            nut.castShadow = true;
            nutGroup.add(nut);
            var made = new Nut { mesh = nut, crown = crown, home = nut.position.clone(), regrow = 0, growT = 1 };
            nuts.Add(made);
            own.Add(made);
        }
        g.add(crown);
        g.position.set(x, baseHeight(x, z) - 0.1, z);
        g.rotation.y = rand() * Math.PI * 2;
        // nothing in a palm moves by itself (the crown sways in its shader): the scene copy skips it until the distance
        // detail or a coconut changes something, which touch()es it
        g.syncStatic = true;
        return new Palm { group = g, crown = crown, phase = rand() * 6, x = x, z = z, rings = null, nuts = nutGroup, crownA = crownA, crownB = crownB, lod = 0, k = 1, kf = 1, own = own };
    }

    // ------------------------------------------------------------ mountains

    /// <summary>colours up a mountain: forest low down, rock above it, paler stone at the top</summary>
    private static readonly THREE.Color FOREST = new THREE.Color(0x66705f), ROCKY = new THREE.Color(0x8a867e), STONE = new THREE.Color(0xa8a59e);

    /// <summary>
    /// A mountain: a cone worked over into something rougher, still faceted. Its top stands off to one side, ridges run down
    /// its flanks and a shoulder swells out on one side, all from a few waves of its own, so no two are alike. Every point
    /// moves by where it is (not by which corner of the cone it is), so the cone's seam, where two corners share a place,
    /// never opens. Coloured by height: forest on the lower slopes, rock above, paler stone on the top.
    /// </summary>
    private THREE.Mesh peak(double radius, double height, Func<double> rand, THREE.Material mat)
    {
        var geo = new THREE.ConeGeometry(radius, height, 14, 7);
        var p = geo.attributes.position;
        // this mountain's own waves
        double p1 = rand() * 6.3, p2 = rand() * 6.3, p3 = rand() * 6.3, p4 = rand() * 6.3;
        double k1 = 2 + rand() * 2, k2 = 3 + rand() * 3;
        double topA = rand() * Math.PI * 2, topOff = 0.1 + rand() * 0.25;
        double shA = rand() * Math.PI * 2, shoulder = 0.15 + rand() * 0.25;
        var col = new float[p.count * 3];
        var c = new THREE.Color();
        for (int i = 0; i < p.count; i++)
        {
            double x = p.getX(i), y = p.getY(i), z = p.getZ(i);
            // 0 at the top .. 1 at the foot
            double t = (height / 2 - y) / height;
            double nx = x / radius, nz = z / radius;
            if (t > 0.001)
            {
                double ang = Math.Atan2(nz, nx);
                // ridges and gullies down the flanks, and a broad shoulder on one side
                double ridge = 0.12 * Math.Sin(ang * 5 + p1 + t * 2.5) + 0.07 * Math.Sin(ang * 9 + p2);
                double sh = shoulder * Math.Max(0, Math.Cos(ang - shA)) * Math.Sin(Math.PI * Math.Min(1, t * 1.4));
                double wide = 1 + (ridge + sh) * Math.Min(1, t * 2.2);
                x *= wide;
                z *= wide;
                // bumps up and down, not on the very foot (it stays under the ground)
                if (t < 0.99) y += height * 0.05 * Math.Sin(nx * k1 + p3) * Math.Cos(nz * k2 + p4) * Math.Sin(Math.PI * t);
            }
            // the top off to one side, the slopes leaning after it (the foot is stored as a float, so t can come out a hair
            // over 1 there, and a negative number to the power 1.6 is NaN)
            double lean = Math.Pow(Math.Max(0, 1 - t), 1.6) * topOff * radius;
            x += Math.Cos(topA) * lean;
            z += Math.Sin(topA) * lean;
            p.setX(i, x); p.setY(i, y); p.setZ(i, z);
            double up = 1 - t;
            if (up < 0.4) c.copy(FOREST).lerp(ROCKY, smooth(0.25, 0.42, up));
            else c.copy(ROCKY).lerp(STONE, smooth(0.62, 0.9, up));
            col[i * 3] = (float)c.r; col[i * 3 + 1] = (float)c.g; col[i * 3 + 2] = (float)c.b;
        }
        geo.setAttribute("color", new THREE.BufferAttribute(col, 3));
        geo.computeVertexNormals();
        return new THREE.Mesh(geo, mat);
    }

    private void buildMountains()
    {
        var rand = Stones.rng(21);
        var rows = new[] { (dist: 265.0, haze: 0.55, size: 1.0), (dist: 235.0, haze: 0.35, size: 0.8) };
        range = mountains;
        for (int ri = 0; ri < rows.Length; ri++)
        {
            var row = rows[ri];
            // a range behind the dunes, curving round to both sides (none out over the sea)
            for (int a = -95; a <= 95; a += 9)
            {
                double ang = a * Math.PI / 180;
                double r = row.dist + rand() * 20;
                double x = Math.Sin(ang) * r, z = -Math.Cos(ang) * r;
                double radius = (45 + rand() * 45) * row.size;
                double height = (45 + rand() * 70) * row.size * (Math.Abs(a) > 70 ? 0.6 : 1);
                // each mountain has its own material: far off it is the haze's colour, and up close it is lit rock
                var mat = new THREE.MeshStandardMaterial { color = 0x000000, emissive = 0x6f8fa6, roughness = 1, metalness = 0, flatShading = true, fog = false, vertexColors = true };
                var m = peak(radius, height, rand, mat);
                m.position.set(x, height / 2 - 6, z);
                m.rotation.y = rand() * 6;
                group.add(m);
                // how wide it is where it meets the ground (its ridges reach out a fifth further at most)
                double g = baseHeight(x, z);
                double rg = Math.Max(0, radius * (1 - (g + 6) / height) * 1.22);
                mountains.Add(new Mountain { x = x, z = z, rGround = rg, radius = radius, height = height, footY = -6, row = ri, mat = mat });
            }
        }
    }

    /// <summary>
    /// One of the palms out across the land: the same tree, but its trunk and rings are one mesh and its fronds and coconuts
    /// another, which still sways. Its coconuts cannot be shot down.
    /// </summary>
    /// <summary>the trunks of all the palms out across the land, gathered into one mesh once they are all placed</summary>
    private readonly List<THREE.BufferGeometry> outerTrunks = new List<THREE.BufferGeometry>();

    private void buildOuterPalm(double x, double z, Func<double> rand, THREE.BufferGeometry frondGeo, THREE.Color[] frondCols, THREE.Material frondMat, THREE.Material trunkMat)
    {
        double h = 5.5 + rand() * 3;
        double lean = (rand() - 0.5) * 2.2;
        double leanDir = rand() * Math.PI * 2;
        var curve = new THREE.QuadraticBezierCurve3(
            new THREE.Vector3(0, 0, 0),
            new THREE.Vector3(Math.Cos(leanDir) * lean * 0.2, h * 0.55, Math.Sin(leanDir) * lean * 0.2),
            new THREE.Vector3(Math.Cos(leanDir) * lean, h, Math.Sin(leanDir) * lean));
        var woody = new List<THREE.BufferGeometry> { new THREE.TubeGeometry(curve, 10, 0.2, 7) };
        var foot = new THREE.CylinderGeometry(0.2, 0.22, 1, 7);
        foot.translate(0, -0.5, 0);
        woody.Add(foot);
        for (int i = 1; i < 12; i++)
        {
            var pt = curve.getPoint(i / 12.0);
            var ring = new THREE.TorusGeometry(0.21 - i * 0.004, 0.03, 4, 8);
            ring.rotateX(Math.PI / 2);
            ring.translate(pt.x, pt.y, pt.z);
            woody.Add(ring);
        }
        double baseY = baseHeight(x, z) - 0.1;
        double yaw = 0;
        foreach (var w in woody) w.deleteAttribute("uv");
        var leaves = new List<THREE.BufferGeometry>();
        const int fronds = 9;
        for (int i = 0; i < fronds; i++)
        {
            var f = new THREE.Object3D();
            f.rotation.order = "YXZ";
            f.rotation.y = (double)i / fronds * Math.PI * 2 + rand() * 0.3;
            f.rotation.x = Math.PI / 2 - (0.35 + rand() * 0.4);
            f.scale.setScalar(0.9 + rand() * 0.35);
            f.updateMatrix();
            var geo = frondGeo.clone().applyMatrix4(f.matrix);
            geo.deleteAttribute("uv");
            leaves.Add(Ecology.paint(geo, frondCols[i % 3].getHex()));
        }
        int nutCount = 3 + (int)Math.Floor(rand() * 3);
        for (int i = 0; i < nutCount; i++)
        {
            var nut = new THREE.SphereGeometry(0.17, 8, 6);
            double a = (double)i / nutCount * Math.PI * 2 + rand();
            nut.translate(Math.Cos(a) * 0.22, -0.28 - rand() * 0.1, Math.Sin(a) * 0.22);
            leaves.Add(Ecology.paint(nut, 0x5a3a1e));
        }
        yaw = rand() * Math.PI * 2;
        // the trunk goes into the one shared mesh, already turned and standing where it belongs
        var trunkGeo = THREE.BufferGeometryUtils.mergeGeometries(woody);
        trunkGeo.rotateY(yaw);
        trunkGeo.translate(x, baseY, z);
        outerTrunks.Add(trunkGeo);
        // the crown is a mesh of its own, so it can sway: turned the same way as the trunk, at the top of it
        var top = curve.getPoint(1);
        double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
        var crown = new THREE.Mesh(THREE.BufferGeometryUtils.mergeGeometries(leaves), frondMat);
        crown.castShadow = true;
        crown.rotation.order = "YXZ";
        crown.rotation.y = yaw;
        crown.position.set(x + top.x * cy + top.z * sy, baseY + top.y, z - top.x * sy + top.z * cy);
        group.add(crown);
        palms.Add(new Palm { group = null, crown = crown, phase = rand() * 6, x = x, z = z, rings = null, lod = 0, k = 1, kf = 1 });
        trunks.Add(new Trunk { x = x, z = z });
    }

    /// <summary>Coconuts on a palm that has just grown up come out on the tree and swell out gently.</summary>
    private void updateNuts(double dt)
    {
        foreach (var n in nuts)
        {
            if (n.shown)
            {
                if (n.growT < 1)
                {
                    n.growT = Math.Min(1, n.growT + dt / 2);
                    double e = n.growT * n.growT * (3 - 2 * n.growT);
                    n.size = Math.Max(0.01, e);
                    PoseNut(n);
                }
                continue;
            }
            n.regrow -= dt;
            if (n.regrow > 0) continue;
            n.shown = true;
            n.growT = 0;
            n.size = 0.01;
            PoseNut(n);
        }
    }

    /// <param name="hills">the far mountains' colour at this hour (Sky.hills); each row is hazed from it toward the fog</param>
    public void update(double t, THREE.Color fog, THREE.Color hills, double dt = 0, double camX = 0, double camZ = 0)
    {
        updateNuts(dt);
        for (int r = 0; r < rowHaze.Length; r++)
        {
            tmp.copy(hills).lerp(fog, ROW_HAZE[r] * 0.22);
            // eased, so a change of light is not a jump; the first time (a game starting or loading) it is taken as it is
            if (hazeSet) rowHaze[r].lerp(tmp, 0.04);
            else rowHaze[r].copy(tmp);
        }
        hazeSet = true;
        foreach (var m in mountains)
        {
            // far off, a flat shape in the colour of the haze, as it always was; within a hundred metres or so it comes up as
            // rock, lit by the sun like the ground the player stands on
            double edge = JS.Hypot(camX - m.x, camZ - m.z) - m.rGround;
            double near = smooth(130, 25, edge);
            var haze = rowHaze[m.row];
            if (Math.Abs(near - m.lastNear) < 0.003 && Math.Abs(haze.r - m.lastHaze.r) + Math.Abs(haze.g - m.lastHaze.g) + Math.Abs(haze.b - m.lastHaze.b) < 0.003) continue;
            m.lastNear = near;
            m.lastHaze.copy(haze);
            // far off it is mostly haze, but the sun still lights its faces a little, so it reads as a shape and not a
            // cut-out; close up it is lit by its own colours (forest, rock, stone)
            double own = 0.35 + 0.65 * near;
            m.mat.color.copy(haze).lerp(WHITE, 0.5).multiplyScalar(0.8).lerp(WHITE, own);
            m.mat.emissive.copy(haze).multiplyScalar(0.55 * (1 - own));
            if (placed) MaterialKit.Push(m.mat);
        }
        // every crown sways in its shader by this clock (Cozy/PalmSway)
        swayTime.f = t;
        if (placed && frondMatRef != null) MaterialKit.Push(frondMatRef);
        foreach (var p in palms)
        {
            // a palm out across the land has no parts to drop
            if (p.nuts == null) continue;
            // fewer parts the further away it is, with a few metres of give so it does not flicker at the edge
            double d = JS.Hypot(p.x - camX, p.z - camZ);
            int want = d > LOD_FAR + (p.lod == 2 ? -4 : 4) ? 2 : d > LOD_MID + (p.lod >= 1 ? -4 : 4) ? 1 : 0;
            p.lod = want;
            // ease toward the wanted amount of detail, so parts grow in and shrink away instead of popping
            double wantK = want == 0 ? 1 : 0;
            double wantF = want < 2 ? 1 : 0;
            if (p.k != wantK || p.kf != wantF)
            {
                double a = dt > 0 && p.k >= 0 ? Math.Min(1, dt * 4) : 1;
                p.k += (wantK - p.k) * a;
                p.kf += (wantF - p.kf) * a;
                if (Math.Abs(wantK - p.k) < 0.01) p.k = wantK;
                if (Math.Abs(wantF - p.kf) < 0.01) p.kf = wantF;
                double k = Math.Max(p.k, 0.001);
                if (p.nutsT != null)
                {
                    bool nutsOn = p.k > 0.01, frondsOn = p.kf > 0.01;
                    if (p.nutsT.gameObject.activeSelf != nutsOn) p.nutsT.gameObject.SetActive(nutsOn);
                    if (nutsOn) p.nutsT.localScale = UnityEngine.Vector3.one * (float)k;
                    if (p.crownBT.gameObject.activeSelf != frondsOn) p.crownBT.gameObject.SetActive(frondsOn);
                    if (frondsOn) p.crownBT.localScale = UnityEngine.Vector3.one * (float)Math.Max(p.kf, 0.001);
                }
            }
        }
    }
}
