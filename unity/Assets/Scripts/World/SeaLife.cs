using System;
using System.Collections.Generic;
using System.Linq;
using static Beach;

// Port of src/world/SeaLife.ts

public class Wanderer
{
    public double x, z, heading, speed, phase;
}

public class Shark : Wanderer
{
    public THREE.Group root;
    public THREE.Mesh body;
    /// <summary>untouched vertex positions, which the swimming wave is applied to</summary>
    public float[] rest;
    public THREE.Group caudal;
    public THREE.Mesh hit;
    public bool alive;
    public double respawn;
    public double wake;
    /// <summary>0 while cruising; 0..1 through a leap out of the water</summary>
    public double breach;
    public THREE.Vector2 breachFrom;
    /// <summary>how far its nose is tipped up and how far it is rolled, eased so a leap never jumps from one pose to the next</summary>
    public double pitchNow, rollNow;
    public double baseSpeed;
}

/// <summary>Sharks cutting through the water and schools of fish, some of which leap out of the sea.</summary>
public class SeaLife
{
    private static double rand(double a, double b) => a + JS.Random() * (b - a);

    private const double SHARK_LEN = 4.4;

    // a shark's leap: how long it lasts, how fast it travels, how far below the surface it starts and how high it climbs
    private const double BREACH_SECONDS = 2.4;
    private const double BREACH_SPEED = 6.5;
    private const double BREACH_DEPTH = 1.8;
    private const double BREACH_PEAK = 2.7;
    /// <summary>the point in the leap, as a fraction of it, where the nose breaks the surface</summary>
    private static readonly double BREACH_OUT = (1 - Math.Sqrt(1 - BREACH_DEPTH / (BREACH_PEAK + BREACH_DEPTH))) / 2;
    /// <summary>
    /// A leap is three parts: a dive down to where it gathers speed, the arc out of the water and back in, and a long glide
    /// back up to cruise at the surface. Before, the arc was all there was, and the shark jumped from the surface to the
    /// bottom of it, and back, in a single frame.
    /// </summary>
    private const double BREACH_DIVE = 1.0, BREACH_RISE = 1.8;
    private const double BREACH_TOTAL = BREACH_DIVE + BREACH_SECONDS + BREACH_RISE;

    /// <summary>How high a leaping shark is (0 is cruising at the surface) at a time in seconds from the start of its leap.</summary>
    private static double leapHeight(double tau)
    {
        if (tau <= 0) return 0;
        if (tau < BREACH_DIVE) return -BREACH_DEPTH * smoothstep(0, BREACH_DIVE, tau);
        double a = tau - BREACH_DIVE;
        if (a < BREACH_SECONDS)
        {
            double u = a / BREACH_SECONDS;
            return -BREACH_DEPTH + 4 * (BREACH_PEAK + BREACH_DEPTH) * u * (1 - u);
        }
        return -BREACH_DEPTH * (1 - smoothstep(BREACH_DIVE + BREACH_SECONDS, BREACH_TOTAL, tau));
    }

    private static double smoothstep(double a, double b, double x)
    {
        double t = Math.Min(1, Math.Max(0, (x - a) / (b - a)));
        return t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Keeps a swimmer out of the islands: near one it turns away from the middle, and if it has got onto the shallows anyway
    /// it is set back out at the edge. The lagoon counts as solid: nothing big swims in through its gap.
    /// </summary>
    private static void avoidIslands(Wanderer w, double dt)
    {
        foreach (var isl in ISLANDS)
        {
            double dx = w.x - isl.x, dz = w.z - isl.z, d = JS.Hypot(dx, dz);
            double keep = isl.R * 1.3 + 6, wall = isl.R * 1.25;
            if (d > keep + 25) continue;
            if (d < keep + 25 && d > 1e-6)
            {
                // the closer it is, the harder it turns: heading for (dx, dz) is atan2(-dx, -dz)
                double away = Math.Atan2(-dx, -dz);
                double turn = Math.Atan2(Math.Sin(away - w.heading), Math.Cos(away - w.heading));
                double k = Math.Min(1, (keep + 25 - d) / 25);
                w.heading += turn * Math.Min(1, dt * 3 * k);
            }
            if (d < wall && d > 1e-6)
            {
                w.x = isl.x + dx / d * wall;
                w.z = isl.z + dz / d * wall;
            }
        }
    }

    /// <summary>Mid-leap there is no steering, but a leaping shark is still never let onto an island.</summary>
    private static void avoidIslandsHard(Wanderer w)
    {
        foreach (var isl in ISLANDS)
        {
            double dx = w.x - isl.x, dz = w.z - isl.z, d = JS.Hypot(dx, dz), wall = isl.R * 1.25;
            if (d < wall && d > 1e-6)
            {
                w.x = isl.x + dx / d * wall;
                w.z = isl.z + dz / d * wall;
            }
        }
    }

    /// <summary>A spot in the open water for a swimmer to start at, clear of the islands.</summary>
    private static (double x, double z) openWater(double zMin, double zMax)
    {
        for (int i = 0; i < 40; i++)
        {
            double z = rand(zMin, zMax), xm = seaHalfWidth(z), x = rand(-xm, xm);
            if (ISLANDS.All(isl => JS.Hypot(x - isl.x, z - isl.z) > isl.R * 1.4 + 8)) return (x, z);
        }
        return (0, zMin);
    }

    // swimming area: out beyond the surf, in front of the beach
    private static readonly double X_MAX = SEA.x;
    private const double Z_MIN = SHORE_Z + 10;
    private static readonly double Z_MAX = SEA.z;

    private class School : Wanderer
    {
        public class Fish
        {
            public double ox, oz, ph, size;
            /// <summary>where its vertices are in the school's mesh</summary>
            public int first, count;
            public THREE.Mesh hit;
            public bool alive;
            public double respawn;
        }

        public List<Fish> fish;
        /// <summary>which kind of fish it is a school of</summary>
        public int kind;
        /// <summary>the school's object (its mesh and the fish's hit spheres), and the fish's data on the mesh's vertices</summary>
        public THREE.Group root;
        public THREE.BufferAttribute fishAttr;
        /// <summary>the school's one mesh (every fish of it), whose fish data changes when one is caught or comes back</summary>
        public THREE.Mesh mesh;

        /// <summary>Shows or hides one fish (a caught fish is drawn at size 0 until it comes back).</summary>
        public void show(Fish f, bool on)
        {
            var a = fishAttr.array;
            float s = on ? (float)f.size : 0f;
            for (int v = f.first; v < f.first + f.count; v++) a[v * 4 + 3] = s;
            fishAttr.needsUpdate = true;
        }
    }

    private class Jumper
    {
        public THREE.Group mesh;
        public bool active;
        public double t, sx, sz, dx, dz, yaw;
    }

    public readonly THREE.Group group = new THREE.Group();
    public readonly List<Shark> sharks = new List<Shark>();
    private readonly List<School> schools = new List<School>();
    private readonly List<Jumper> jumpers = new List<Jumper>();
    private readonly ParticleSystem splashes = new ParticleSystem(260, 0.14, 7, false);
    private readonly ParticleSystem wakeParticles = new ParticleSystem(300, 0.13, 0, false);
    private double jumpTimer = 3;
    private readonly THREE.Color white = new THREE.Color(0xeaf7ff);
    /// <summary>the shark's body with its fins grown on (they bend with it as it swims), and its tail fin</summary>
    private readonly THREE.BufferGeometry[] sharkBodies;
    private readonly THREE.BufferGeometry[] caudals;
    /// <summary>the shark's half width and half height along it, 0 at the nose and 1 at the tail</summary>
    private readonly Func<double, double> sharkW, sharkH;
    /// <summary>the fish of the open sea: the same kinds as bite at the pier, a body and a tail that wags for each</summary>
    private readonly List<(THREE.BufferGeometry body, THREE.BufferGeometry tail)> fishKinds = new List<(THREE.BufferGeometry, THREE.BufferGeometry)>();
    /// <summary>the same kinds in full detail, for the fish that leap</summary>
    private readonly List<(THREE.BufferGeometry body, THREE.BufferGeometry tail)> leapKinds = new List<(THREE.BufferGeometry, THREE.BufferGeometry)>();
    private readonly THREE.MeshStandardMaterial fishMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.38, metalness = 0.18, side = THREE.Side.DoubleSide };
    /// <summary>the schools' material: the same look, swimming in its shader by this clock</summary>
    private readonly THREE.MeshStandardMaterial schoolMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.38, metalness = 0.18, side = THREE.Side.DoubleSide, customShader = "Cozy/FishSchool" };
    private readonly THREE.Uniform schoolTime = new THREE.Uniform(0.0);
    private double breachTimer = 40;

    public SeaLife()
    {
        sharkW = SeaModels.profile(new[]
        {
            (0.0, 0.0), (0.015, 0.09), (0.05, 0.18), (0.1, 0.26), (0.2, 0.37), (0.34, 0.46), (0.46, 0.46), (0.6, 0.37),
            (0.72, 0.26), (0.82, 0.165), (0.9, 0.11), (0.95, 0.095), (1.0, 0.09),
        });
        sharkH = SeaModels.profile(new[]
        {
            (0.0, 0.0), (0.015, 0.075), (0.05, 0.15), (0.1, 0.225), (0.2, 0.33), (0.34, 0.425), (0.46, 0.435), (0.6, 0.365),
            (0.72, 0.265), (0.82, 0.17), (0.9, 0.105), (0.95, 0.078), (1.0, 0.068),
        });
        schoolMat.customUniforms["uTime"] = schoolTime;
        sharkBodies = SHARK_LOOKS.Select(buildSharkBody).ToArray();
        caudals = SHARK_LOOKS.Select(buildCaudal).ToArray();
        foreach (var k in Catches.ROD)
        {
            // the schools' fish are many and small on the screen: the plainer model; the one that leaps is seen close: the full one
            var plain = Underwater.fishModel(k.top, k.belly, k.accent, k.pattern, k.shape, false);
            fishKinds.Add((richer(plain.body, true), richer(plain.tail, true)));
            var full = Underwater.fishModel(k.top, k.belly, k.accent, k.pattern, k.shape, true);
            leapKinds.Add((richer(full.body), richer(full.tail)));
        }
        // a bigger sea, so a few more of everything
        // the sea is wide: enough of them that some are always in sight
        for (int i = 0; i < 4; i++) sharks.Add(makeShark(i));
        for (int i = 0; i < 22; i++) schools.Add(makeSchool());
        // one fish ready to leap for every kind, so the one that leaps from a school is one of its own
        for (int i = 0; i < fishKinds.Count; i++) jumpers.Add(makeJumper(i));
        group.add(splashes.points, wakeParticles.points);
    }

    /// <summary>
    /// What a shark looks like. The four of the sea are four kinds, all on the one body: its colours (the spine, the back,
    /// the flank, the belly), what is drawn on it, how dark its fin tips are and from how far up the fin, and its build
    /// (how wide, deep and long it is against the plain body, and its size).
    /// </summary>
    private class SharkLook
    {
        public int spine, top, flank, belly, tip;
        /// <summary>'ragged' (a torn line between back and belly), 'bars' (dark bars down the flanks), 'band' (a pale wedge along the flank), 'clean'</summary>
        public string pattern;
        public double tipFrom, tipMix, wide, deep, longer, size;
    }

    private static readonly SharkLook[] SHARK_LOOKS =
    {
        // the great white: slate above, white below, heavy
        new SharkLook { spine = 0x2f3c48, top = 0x526475, flank = 0x7f8f9c, belly = 0xf2f5f5, tip = 0x27323b, pattern = "ragged", tipFrom = 0.45, tipMix = 0.75, wide = 1.06, deep = 1.04, longer = 1, size = 1.36 },
        // the tiger shark: olive grey with dark bars, broad
        new SharkLook { spine = 0x3c4438, top = 0x66705c, flank = 0x969a80, belly = 0xf0ecdc, tip = 0x353c32, pattern = "bars", tipFrom = 0.5, tipMix = 0.55, wide = 1.12, deep = 1.0, longer = 1.02, size = 1.3 },
        // the blacktip: bronze, with a pale wedge along the flank and black tips to its fins; the smallest
        new SharkLook { spine = 0x5f5342, top = 0x8a7b64, flank = 0xb0a188, belly = 0xf6f1e6, tip = 0x121416, pattern = "band", tipFrom = 0.6, tipMix = 1, wide = 0.94, deep = 0.96, longer = 1, size = 1.02 },
        // the blue shark: deep blue above, bright white below, long and slim
        new SharkLook { spine = 0x162a58, top = 0x2a4c90, flank = 0x4f7cc0, belly = 0xf5f8fa, tip = 0x142450, pattern = "clean", tipFrom = 0.5, tipMix = 0.6, wide = 0.84, deep = 0.88, longer = 1.1, size = 1.2 },
    };

    /// <summary>z along the shark at a point along it, 0 at the nose and 1 at the tail</summary>
    private static double zAlong(double u) => -SHARK_LEN / 2 + u * SHARK_LEN;

    /// <summary>
    /// The shark's body: a torpedo with a rounded snout, a deep chest and a slim tail stalk, and the fins that stand on it (the tall
    /// first dorsal, the second dorsal, the long pectorals, the pelvics and the anal fin) all part of one shape, in the
    /// colours of its kind.
    /// </summary>
    private THREE.BufferGeometry buildSharkBody(SharkLook look)
    {
        var parts = new List<THREE.BufferGeometry> { sharkSkin(SeaModels.body(SHARK_LEN, sharkW, sharkH), look) };
        // the tall, swept first dorsal, standing on the back over the middle of the body
        var dorsal = SeaModels.fin(1.0, zAlong(0.35), zAlong(0.52), zAlong(0.6), 0.1, 1.5, 0.45);
        finSkin(dorsal, 1.0, look);
        dorsal.translate(0, sharkH(0.43) * 0.96, 0);
        parts.Add(dorsal);
        // the small second dorsal and the anal fin under it, near the tail
        var dorsal2 = SeaModels.fin(0.2, zAlong(0.735), zAlong(0.79), zAlong(0.81), 0.05, 1.3, 0.5);
        finSkin(dorsal2, 0.2, look);
        dorsal2.translate(0, sharkH(0.76) * 0.95, 0);
        parts.Add(dorsal2);
        var anal = SeaModels.fin(0.17, zAlong(0.77), zAlong(0.82), zAlong(0.835), 0.045, 1.3, 0.5);
        finSkin(anal, 0.17, look, 0, true);
        anal.rotateZ(Math.PI);
        anal.translate(0, -sharkH(0.795) * 0.8, 0);
        parts.Add(anal);
        foreach (var side in new[] { -1, 1 })
        {
            // the long pectorals: low on the flanks behind the gills, reaching out, down and back
            var pec = SeaModels.fin(0.95, zAlong(0.235), zAlong(0.34), zAlong(0.46), 0.085, 1.35, 0.5);
            finSkin(pec, 0.95, look, side);
            pec.rotateZ(-side * (Math.PI / 2 + 0.42));
            pec.translate(side * sharkW(0.28) * 0.72, -sharkH(0.28) * 0.5, 0);
            parts.Add(pec);
            // five gill slits behind the head, short and high on the flank; they are part of the body, so they bend with it
            // as it swims and are never swallowed by it
            for (int i = 0; i < 5; i++)
            {
                double ug = 0.255 + i * 0.026;
                var slit = new THREE.BoxGeometry(0.02, sharkH(ug) * 0.4, 0.016);
                slit.rotateZ(side * (-0.18 + 0.02 * i));
                slit.translate(side * (sharkW(ug) * 0.985 + 0.002), sharkH(ug) * 0.12, zAlong(ug));
                parts.Add(SeaModels.paint(slit, 0x14181c));
            }
            // the small pelvic fins under the belly
            var pel = SeaModels.fin(0.26, zAlong(0.6), zAlong(0.66), zAlong(0.7), 0.045, 1.3, 0.5);
            finSkin(pel, 0.26, look, 0, true);
            pel.rotateZ(-side * (Math.PI / 2 + 0.75));
            pel.translate(side * sharkW(0.63) * 0.45, -sharkH(0.63) * 0.62, 0);
            parts.Add(pel);
        }
        var g = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        g.computeVertexNormals();
        return g;
    }

    /// <summary>The tail fin, in its own space at the end of the tail stalk: a tall, swept upper lobe and a shorter lower one, like a crescent.</summary>
    private THREE.BufferGeometry buildCaudal(SharkLook look)
    {
        var upper = finSkin(SeaModels.fin(1.15, -0.32, 0.02, 0.82, 0.07, 1.2, 0.5), 1.15, look);
        var lower = finSkin(SeaModels.fin(0.68, -0.24, 0.02, 0.5, 0.06, 1.2, 0.5), 0.68, look);
        lower.rotateZ(Math.PI);
        return THREE.BufferGeometryUtils.mergeGeometries(new List<THREE.BufferGeometry> { upper, lower }, false);
    }

    /// <summary>
    /// The colours of a shark's body: darkest along the spine, its back colour over the shoulders, a lighter flank, and the
    /// pale belly below a line along the flank (torn for the great white, crisp for the others); then what its kind wears,
    /// the tiger's bars or the blacktip's pale wedge. A dark snout tip and faint dapples on the back for all of them.
    /// </summary>
    private static THREE.BufferGeometry sharkSkin(THREE.BufferGeometry g, SharkLook look)
    {
        g.computeVertexNormals();
        var pos = g.attributes.position;
        var nrm = g.attributes.normal;
        int n = pos.count;
        var col = new float[n * 3];
        THREE.Color spine = new THREE.Color(look.spine), top = new THREE.Color(look.top), flank = new THREE.Color(look.flank), belly = new THREE.Color(look.belly), c = new THREE.Color();
        var bars = spine.clone().multiplyScalar(0.7);
        for (int i = 0; i < n; i++)
        {
            double x = pos.getX(i), z = pos.getZ(i), ny = nrm.getY(i), u = (z + SHARK_LEN / 2) / SHARK_LEN;
            bool ragged = look.pattern == "ragged";
            double line = -0.1 + (ragged ? 0.07 * Math.Sin(z * 5.3) + 0.035 * Math.Sin(z * 13.1 + 1) : 0.015 * Math.Sin(z * 6));
            double edge = ragged ? 0.1 : 0.07;
            c.copy(belly).lerp(flank, SeaModels.smooth(line - edge, line + edge, ny));
            c.lerp(top, SeaModels.smooth(0.1, 0.55, ny));
            c.lerp(spine, 0.75 * SeaModels.smooth(0.62, 1, ny));
            if (look.pattern == "bars")
            {
                // dark bars down the flanks, strongest behind the gills, fading toward the tail and the belly
                double bar = SeaModels.smooth(-0.25, 0.45, Math.Sin(u * 62 + ny * 0.9));
                double where = SeaModels.smooth(line, line + 0.2, ny) * SeaModels.smooth(0.17, 0.26, u) * (1 - SeaModels.smooth(0.78, 0.97, u));
                c.lerp(bars, 0.85 * bar * where);
            }
            else if (look.pattern == "band")
            {
                // the pale wedge that runs back along the flank from behind the pectorals
                double where = SeaModels.smooth(0.4, 0.52, u) * (1 - SeaModels.smooth(0.78, 0.9, u));
                c.lerp(belly, 0.7 * where * SeaModels.smooth(line + 0.02, line + 0.12, ny) * (1 - SeaModels.smooth(line + 0.22, line + 0.36, ny)));
            }
            // light through the water, in faint patches on the back; and a darker tip to the snout
            if (ny > 0.2) c.multiplyScalar(1 + 0.07 * Math.Sin(z * 4.1 + x * 9) * Math.Sin(z * 9.3 - x * 14 + 2));
            c.lerp(spine, 0.5 * SeaModels.smooth(0.03, 0.0, u) * SeaModels.smooth(-0.3, 0.2, ny));
            col[i * 3] = (float)c.r;
            col[i * 3 + 1] = (float)c.g;
            col[i * 3 + 2] = (float)c.b;
        }
        g.setAttribute("color", new THREE.BufferAttribute(col, 3));
        return g;
    }

    /// <summary>
    /// The colours of a fin, given while it still stands in its own space (reaching up to `span`): its kind's back colour,
    /// darkening to its tip, with a thin pale edge along the back of it. `underSide` (-1 or 1) names the face that ends up
    /// underneath, which is pale (the pectorals); `low` is for the fins under the body, which are the flank's colour.
    /// </summary>
    private static THREE.BufferGeometry finSkin(THREE.BufferGeometry g, double span, SharkLook look, int underSide = 0, bool low = false)
    {
        var pos = g.attributes.position;
        var nrm = g.attributes.normal;
        int n = pos.count;
        var col = new float[n * 3];
        THREE.Color top = new THREE.Color(low ? look.flank : look.top), pale = new THREE.Color(look.belly), tip = new THREE.Color(look.tip), c = new THREE.Color();
        // the fin's own points go round each station: the trailing edge is half way round (see SeaModels.fin)
        const int RING = 20, TRAIL = 10;
        for (int i = 0; i < n; i++)
        {
            double sAlong = pos.getY(i) / span;
            c.copy(top);
            if (underSide != 0) c.lerp(pale, 0.85 * SeaModels.smooth(-0.2, 0.5, nrm.getX(i) * underSide));
            if (n % RING == 0 && Math.Abs(i % RING - TRAIL) <= 1 && sAlong > 0.1) c.lerp(pale, 0.35 * (1 - SeaModels.smooth(look.tipFrom - 0.1, look.tipFrom + 0.1, sAlong)));
            c.lerp(tip, look.tipMix * SeaModels.smooth(look.tipFrom, Math.Min(1, look.tipFrom + (look.tipMix >= 1 ? 0.16 : 0.5)), sAlong));
            col[i * 3] = (float)c.r;
            col[i * 3 + 1] = (float)c.g;
            col[i * 3 + 2] = (float)c.b;
        }
        g.setAttribute("color", new THREE.BufferAttribute(col, 3));
        return g;
    }

    /// <summary>
    /// The fish of the open sea are seen from above in full sun, which bleaches them: this gives a fish's colours more
    /// depth (stronger, and a little darker), so a school reads as blue, green or gold from the pier and the boat.
    /// </summary>
    private static THREE.BufferGeometry richer(THREE.BufferGeometry g, bool darkBack = false)
    {
        var col = g.attributes.color;
        var nrm = g.attributes.normal;
        for (int i = 0; i < col.count; i++)
        {
            double r = col.getX(i), gr = col.getY(i), b = col.getZ(i), l = 0.3 * r + 0.59 * gr + 0.11 * b;
            double k = 0.9 - 0.14 * l;
            // a school is seen through a skin of water, which pales it: its fish are darker along the back, as fish are from above
            if (darkBack) k *= 1 - 0.38 * SeaModels.smooth(0.15, 0.85, nrm.getY(i));
            col.setXYZ(i, Math.Max(0, Math.Min(1, (l + (r - l) * 1.5) * k)), Math.Max(0, Math.Min(1, (l + (gr - l) * 1.5) * k)), Math.Max(0, Math.Min(1, (l + (b - l) * 1.5) * k)));
        }
        return g;
    }

    /// <summary>Half the body's width and height (in model units) at a point along it, 0 at the nose and 1 at the tail.</summary>
    private (double w, double h) halfSize(double u) => (sharkW(u), sharkH(u));

    private Shark makeShark(int kind)
    {
        var look = SHARK_LOOKS[kind % SHARK_LOOKS.Length];
        var root = new THREE.Group();
        var bodyMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.42, metalness = 0.05 };
        // the body bends with the swimming wave in its shader (Cozy/SharkBody), so every shark shares one mesh and only two
        // numbers change each frame; the tail fin, eyes and teeth keep the plain material
        var bendMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.42, metalness = 0.05, customShader = "Cozy/SharkBody" };
        bendMat.customUniforms["uWave"] = new THREE.Uniform(0.0);
        bendMat.customUniforms["uAmp"] = new THREE.Uniform(0.0);
        bendMat.customUniforms["uLen"] = new THREE.Uniform(SHARK_LEN);
        var body = new THREE.Mesh(sharkBodies[kind % SHARK_LOOKS.Length], bendMat);
        body.castShadow = true;
        float[] rest = null;

        var caudal = new THREE.Group();
        var lobe = new THREE.Mesh(caudals[kind % SHARK_LOOKS.Length], bodyMat);
        lobe.castShadow = true;
        caudal.add(lobe);
        caudal.position.set(0, 0.0, SHARK_LEN / 2 - 0.1);

        var dark = new THREE.MeshStandardMaterial { color = 0x14181c, roughness = 0.3 };
        var glossy = new THREE.MeshStandardMaterial { color = 0x07090b, roughness = 0.08, metalness = 0.4 };
        var whiteMat = new THREE.MeshStandardMaterial { color = 0xf5f3ec, roughness = 0.35 };
        var gum = new THREE.MeshStandardMaterial { color = 0x4a1418, roughness = 0.6 };
        var glintMat = new THREE.MeshBasicMaterial { color = 0xffffff };
        double zAt(double u) => -SHARK_LEN / 2 + u * SHARK_LEN;
        foreach (var side in new[] { -1, 1 })
        {
            // an eye sitting on the side of the head: a dark socket, a glossy black eye and a speck of light
            const double ue = 0.115;
            var hs = halfSize(ue);
            const double ey = 0.07;
            double ex = hs.w * Math.Sqrt(Math.Max(0.05, 1 - Math.Pow(ey / hs.h, 2)));
            var socket = new THREE.Mesh(new THREE.SphereGeometry(0.075, 12, 8), dark);
            socket.scale.set(0.55, 0.95, 1.1);
            socket.position.set(side * (ex - 0.005), ey, zAt(ue));
            var eye = new THREE.Mesh(new THREE.SphereGeometry(0.06, 14, 10), glossy);
            eye.position.set(side * (ex + 0.012), ey, zAt(ue) - 0.005);
            var glint = new THREE.Mesh(new THREE.SphereGeometry(0.014, 6, 5), glintMat);
            glint.position.set(side * (ex + 0.05), ey + 0.028, zAt(ue) - 0.03);
            root.add(socket, eye, glint);
            // a nostril pit on the snout
            var nostril = new THREE.Mesh(new THREE.SphereGeometry(0.018, 6, 5), dark);
            const double un = 0.045;
            var hn = halfSize(un);
            nostril.position.set(side * hn.w * 0.8, 0.03, zAt(un));
            root.add(nostril);
        }
        // the mouth: a wide open grin on the underside of the snout, a dark gape with a row of teeth along each jaw
        double jaw = -sharkH(0.08) * 0.84 + 0.005;
        var gape = new THREE.Mesh(new THREE.CircleGeometry(0.2, 20, 0, Math.PI), gum);
        gape.rotation.x = Math.PI / 2;
        gape.rotation.z = Math.PI;
        gape.scale.set(1, 1.35, 1);
        gape.position.set(0, jaw, -1.86);
        root.add(gape);
        void teeth(int rows, double y, double len)
        {
            for (int i = 0; i < 15; i++)
            {
                double th = -1.15 + i / 14.0 * 2.3;
                var t = new THREE.Mesh(new THREE.ConeGeometry(0.014, len, 5), whiteMat);
                double x = Math.Sin(th) * 0.21;
                double z = -1.86 + (1 - Math.Cos(th)) * 0.32 - 0.06 + rows * 0.015;
                t.position.set(x, y + (rows == 1 ? -len / 2 : len / 2), z);
                if (rows == 1) t.rotation.x = Math.PI;
                t.rotation.z = -Math.Sin(th) * 0.35;
                root.add(t);
            }
        }
        teeth(1, jaw + 0.005, 0.07);
        teeth(-1, jaw - 0.02, 0.045);

        var hit = new THREE.Mesh(new THREE.SphereGeometry(1, 8, 6), new THREE.MeshBasicMaterial { visible = false });
        hit.position.set(0, 0.4, 0);
        hit.userData["hitRadius"] = 2.2;
        root.add(body, caudal, hit);
        // the eyes, nostrils, gape and 30 teeth never move against the body: one mesh per material instead of about 36 draws
        Merge.mergeStatic(root, new HashSet<THREE.Object3D> { body, caudal, hit });
        root.scale.set(look.size * look.wide, look.size * look.deep, look.size * look.longer);
        group.add(root);
        var s = new Shark
        {
            root = root, body = body, rest = rest, caudal = caudal, hit = hit, alive = true, respawn = 0, wake = 0, breach = 0,
            breachFrom = new THREE.Vector2(), baseSpeed = 3,
            heading = JS.Random() * 6.28, speed = rand(2.4, 3.6), phase = JS.Random() * 6,
        };
        (s.x, s.z) = openWater(Z_MIN + 10, Z_MAX);
        s.baseSpeed = s.speed;
        hit.userData["shark"] = s;
        return s;
    }

    /// <summary>
    /// A fish of the open sea, nose toward -z as the schools swim. The model is the underwater fish (fins, eyes and markings), in
    /// the colours of one of the kinds that bite at the pier.
    /// </summary>
    private (THREE.Group mesh, THREE.Mesh tail) makeFish(int kind, double size)
    {
        var (bodyGeo, tailGeo) = leapKinds[kind % leapKinds.Count];
        var g = new THREE.Group();
        var model = new THREE.Group();
        model.rotation.y = Math.PI;
        model.add(new THREE.Mesh(bodyGeo, fishMat));
        var tail = new THREE.Mesh(tailGeo, fishMat);
        tail.position.z = -0.42;
        model.add(tail);
        model.scale.setScalar(size);
        g.add(model);
        return (g, tail);
    }

    private School makeSchool()
    {
        // one kind of fish to a school: half of them the common ones, the rest any of the others
        int kind = JS.Random() < 0.5 ? (int)Math.Floor(JS.Random() * 2) : 2 + (int)Math.Floor(JS.Random() * (fishKinds.Count - 2));
        var fish = new List<School.Fish>();
        // small schools and big ones
        int n = 10 + (int)Math.Floor(JS.Random() * JS.Random() * 16);
        // a school holds together: its fish are spread evenly over a long oval that points the way it swims, close enough
        // to read as one body of fish, and all much of a size
        double span = Math.Sqrt(n / 20.0), big = rand(0.6, 0.8);
        // the whole school is one mesh that swims in its shader (Cozy/FishSchool); each fish's place, phase and size ride along
        // on its vertices. Only the school's own object moves on the CPU.
        var (bodyGeo, tailGeo) = fishKinds[kind % fishKinds.Count];
        var root = new THREE.Group();
        var parts = new List<THREE.BufferGeometry>();
        int at = 0;
        for (int i = 0; i < n; i++)
        {
            double size = big * rand(0.85, 1.1);
            double turn = i * 2.39996, reach = Math.Sqrt((i + 0.5) / n);
            var f = new School.Fish
            {
                ox = Math.Cos(turn) * reach * 1.2 * span + rand(-0.1, 0.1), oz = Math.Sin(turn) * reach * 2.3 * span + rand(-0.12, 0.12),
                ph = JS.Random() * 6, size = size, alive = true, respawn = 0,
            };
            foreach (var (geo, isTail) in new[] { (bodyGeo, 0f), (tailGeo, 1f) })
            {
                var g = geo.clone();
                int vc = g.attributes.position.count;
                var fa = new float[vc * 4];
                var ka = new float[vc];
                for (int v = 0; v < vc; v++)
                {
                    fa[v * 4] = (float)f.ox; fa[v * 4 + 1] = (float)f.oz; fa[v * 4 + 2] = (float)f.ph; fa[v * 4 + 3] = (float)size;
                    ka[v] = isTail;
                }
                g.setAttribute("aFish", new THREE.BufferAttribute(fa, 4));
                g.setAttribute("aKind", new THREE.BufferAttribute(ka, 1));
                parts.Add(g);
            }
            f.first = at;
            f.count = bodyGeo.attributes.position.count + tailGeo.attributes.position.count;
            at += f.count;
            // the hit sphere sits at the fish's place in the school (it no longer follows its small drift about it); it is
            // never drawn, and the raycasts that use it do not care whether it is shown
            var hit = new THREE.Mesh(new THREE.SphereGeometry(1, 6, 4), new THREE.MeshBasicMaterial { visible = false }) { visible = false };
            hit.scale.setScalar(0.28);
            hit.position.set(f.ox, 0.02, f.oz);
            hit.userData["hitRadius"] = 0.55;
            root.add(hit);
            f.hit = hit;
            hit.userData["fish"] = f;
            fish.Add(f);
        }
        var merged = THREE.BufferGeometryUtils.mergeGeometries(parts, false);
        var mesh = new THREE.Mesh(merged, schoolMat) { frustumCulled = false };
        root.add(mesh);
        group.add(root);
        var school = new School
        {
            heading = JS.Random() * 6.28, speed = rand(1.2, 2.2), phase = JS.Random() * 6, fish = fish, kind = kind % fishKinds.Count,
            root = root, fishAttr = merged.attributes["aFish"], mesh = mesh,
        };
        var (sx0, sz0) = openWater(SHORE_Z + 6, Z_MAX - 20);
        school.x = sx0;
        school.z = sz0;
        return school;
    }

    private Jumper makeJumper(int i)
    {
        var (g, _) = makeFish(i, 1.05);
        g.visible = false;
        group.add(g);
        return new Jumper { mesh = g, active = false, t = 0, sx = 0, sz = 0, dx = 0, dz = 0, yaw = 0 };
    }

    /// <summary>Gently wandering steering that also turns the swimmer back from the edges of its patch.</summary>
    private void steer(Wanderer w, double dt, double t, double turnRate)
    {
        w.heading += Math.Sin(t * 0.35 + w.phase) * turnRate * dt;
        double tx = 0;
        double tz = 0;
        // the sea is narrower close to the land
        double xMax = seaHalfWidth(w.z);
        if (w.x > xMax) tx = -1;
        else if (w.x < -xMax) tx = 1;
        if (w.z > Z_MAX) tz = -1;
        else if (w.z < Z_MIN) tz = 1;
        if (tx != 0 || tz != 0)
        {
            double want = Math.Atan2(-tx, -tz);
            double d = want - w.heading;
            d = Math.Atan2(Math.Sin(d), Math.Cos(d));
            w.heading += d * Math.Min(1, dt * 1.4);
        }
        avoidIslands(w, dt);
        w.x += -Math.Sin(w.heading) * w.speed * dt;
        w.z += -Math.Cos(w.heading) * w.speed * dt;
    }

    public void splash(THREE.Vector3 at, int count = 22)
    {
        splashes.burst(at, count, 1.6, 4.2, 1.1, white);
    }

    /// <summary>
    /// For the -autoshot-sealife test: holds the first shark at the top of a leap, the second cruising and a fish in the air, all at
    /// fixed spots, so they can be photographed. Null in the game.
    /// </summary>
    internal (double x, double z)? smokeHold;
    /// <summary>which of the sharks is the one held at the top of its leap</summary>
    internal int smokeLeaper;

    /// <summary>For the -autoshot-leap test: shark 0 at a spot, heading this way, and either leaping now or just swimming.</summary>
    internal void smokeShark(double x, double z, double heading, bool leap)
    {
        var s = sharks[0];
        s.alive = true;
        s.root.visible = true;
        s.x = x;
        s.z = z;
        s.heading = heading;
        s.breach = leap ? 0.0001 : 0;
        breachTimer = 1e9;
    }

    /// <summary>For the -autoshot-leap test: where shark 0 is, how high, and how it is tipped.</summary>
    internal (double x, double z, double y, double pitch, double roll) smokeSharkPose()
    {
        var s = sharks[0];
        return (s.x, s.z, s.root.position.y, s.root.rotation.x, s.root.rotation.z);
    }

    /// <summary>`level` is the current surface height; onSplash(distance) lets the sound be placed.</summary>
    /// <summary>
    /// The sea's life above the reef (sharks, schools, the fish that leap at the pier), realised once under World.Land. At draw
    /// time only what moves is brought in line (unity/UI_PLAN.md B1): each shark and its tail, each school, each leaping fish,
    /// the shader values (the sharks' swimming wave, the schools' clock) and a school's fish data when one is caught or comes
    /// back. Nothing else is compared, as the whole-tree copy (LiveTree, now removed) did. The splashes and wakes stay particle pools.
    /// </summary>
    private Realized live;

    /// <summary>The sea creatures' GameObjects under the world root, once placed.</summary>
    public UnityEngine.Transform Root => live?.root;

    private readonly List<(THREE.Object3D o, UnityEngine.Transform t)> moving = new List<(THREE.Object3D, UnityEngine.Transform)>();
    private readonly List<THREE.Material> shaded = new List<THREE.Material>();
    private readonly List<(THREE.BufferGeometry g, UnityEngine.Mesh mesh, int version)> refilled = new List<(THREE.BufferGeometry, UnityEngine.Mesh, int)>();


    /// <summary>the particle pools' own group in the scene, shown with the sea life (the pools keep their own visibility)</summary>
    private readonly THREE.Group loose = new THREE.Group();

    /// <summary>Puts the sea life into the world as native objects.</summary>
    public void Place(THREE.Scene scene)
    {
        group.remove(splashes.points, wakeParticles.points);
        loose.add(splashes.points, wakeParticles.points);
        Tracked.PlaceAll(loose, World.Land);
        live = Realizer.Realize(group, World.Land, World.Layer);
        moving.Add((group, live.root));
        foreach (var s in sharks)
        {
            moving.Add((s.root, live[s.root]));
            moving.Add((s.caudal, live[s.caudal]));
            if (!shaded.Contains(s.body.material)) shaded.Add(s.body.material);
        }
        foreach (var sc in schools)
        {
            moving.Add((sc.root, live[sc.root]));
            var mf = live[sc.mesh]?.GetComponent<UnityEngine.MeshFilter>();
            if (mf != null && mf.sharedMesh != null) refilled.Add((sc.mesh.geometry, mf.sharedMesh, sc.mesh.geometry.ContentVersion()));
        }
        foreach (var j in jumpers) moving.Add((j.mesh, live[j.mesh]));
        shaded.Add(schoolMat);
        NativeFrame.BeforeDraw += () =>
        {
            Sync();
            // under World.Land, which the dive switches off: the pools go with it
            loose.visible = group.visible && World.Land.gameObject.activeSelf;
        };
    }

    /// <summary>Brings what moves in line with the creatures, before the frame is drawn.</summary>
    private void Sync()
    {
        if (live == null) return;
        // hidden (or under the land while it is switched off): nothing shows, so nothing is done; all of it is posed again
        // the first frame it shows
        if (!group.visible)
        {
            if (live.root.gameObject.activeSelf) live.root.gameObject.SetActive(false);

            return;
        }
        if (live.root.parent != null && !live.root.parent.gameObject.activeInHierarchy) return;
        foreach (var (o, t) in moving)
        {
            if (t == null) continue;
            if (t.gameObject.activeSelf != o.visible) t.gameObject.SetActive(o.visible);
            if (o.visible) Realizer.Pose(o, t);
        }

        foreach (var m in shaded) MaterialKit.PushOnce(m, MaterialKit.On.Mesh);
        for (int i = 0; i < refilled.Count; i++)
        {
            var (g, mesh, v) = refilled[i];
            int now = g.ContentVersion();
            if (now == v) continue;
            MeshKit.Refill(mesh, g, false);
            refilled[i] = (g, mesh, now);
        }
    }

    // scratch vectors for the splashes and wakes: the particle pools copy the numbers out of them
    private readonly THREE.Vector3 fx1 = new THREE.Vector3(), fx2 = new THREE.Vector3();

    public void update(double dt, double t, double level, double px, double pz, Action<double> onSplash)
    {
        if (smokeHold != null)
        {
            breachTimer = 1e9;
            jumpTimer = 1e9;
            var (hx, hz) = smokeHold.Value;
            // one shark at the top of its leap; the others cruise in a row beyond it
            int row = 0;
            for (int i = 0; i < sharks.Count; i++)
            {
                var sh = sharks[i];
                bool leaper = i == smokeLeaper;
                sh.alive = true;
                sh.root.visible = true;
                sh.heading = Math.PI / 2;
                sh.x = hx + (leaper ? 0 : 3);
                sh.z = hz + (leaper ? 0 : 7 + 6 * row++);
                sh.breach = leaper ? (BREACH_DIVE + BREACH_SECONDS * 0.5) / BREACH_TOTAL : 0;
                sh.breachFrom.set(sh.x, sh.z);
            }
            var j0 = jumpers[0];
            j0.active = true;
            j0.mesh.visible = true;
            j0.t = 0.42;
            j0.sx = hx - 2.2;
            j0.sz = hz - 2.5;
            j0.yaw = Math.PI / 2;
            j0.dx = 0;
            j0.dz = 0;
            // three schools by the pier: one in front of it and one to each side
            var places = new (double x, double z)[] { (-1, -4.5), (-7, -1.5), (5.5, -2.5) };
            for (int i = 0; i < places.Length && i < schools.Count; i++)
            {
                var sc0 = schools[i];
                sc0.x = hx + places[i].x;
                sc0.z = hz + places[i].z;
                sc0.heading = Math.PI / 2;
                sc0.speed = 0;
            }
            dt = 0.0001;
        }
        // now and then one of the sharks launches itself out of the water
        breachTimer -= dt;
        if (breachTimer <= 0)
        {
            breachTimer = rand(35, 80);
            var ready = sharks.Where(x => x.alive && x.breach == 0).ToList();
            var pick = ready.Count > 0 ? ready[(int)Math.Floor(JS.Random() * ready.Count)] : null;
            if (pick != null)
            {
                pick.breach = 0.0001;
                pick.breachFrom.set(pick.x, pick.z);
                // always out to sea, never at the beach or off the edge of the water
                if (pick.z < Z_MIN + 22) pick.heading = Math.PI + (JS.Random() - 0.5) * 0.6;
                else if (Math.Abs(pick.x) > X_MAX - 18) pick.heading = Math.Atan2(pick.x, 0) + Math.PI * 0.5;
                // the whole leap covers about thirty metres: none of it may end on an island's shore
                foreach (var isl in ISLANDS)
                {
                    double ex = pick.x - Math.Sin(pick.heading) * 30, ez = pick.z - Math.Cos(pick.heading) * 30;
                    if (JS.Hypot(ex - isl.x, ez - isl.z) < isl.R * 1.4 + 10) pick.heading = Math.Atan2(-(pick.x - isl.x), -(pick.z - isl.z));
                }
                splash(new THREE.Vector3(pick.x, level, pick.z), 45);
                onSplash(JS.Hypot(pick.x - px, pick.z - pz) * 0.5);
            }
        }

        foreach (var s in sharks)
        {
            bool leapDone = false;
            if (!s.alive)
            {
                s.respawn -= dt;
                if (s.respawn <= 0)
                {
                    s.alive = true;
                    s.root.visible = true;
                    (s.x, s.z) = openWater(Z_MIN + 10, Z_MAX);
                }
                continue;
            }
            bool leaping = s.breach > 0;
            double height = 0;
            double pitch = 0;
            double rollWant = 0;
            if (leaping)
            {
                // a real leap: it dives to gather speed, comes up from below the surface at a slant, arcs over, goes back in
                // headfirst, and glides back up to the surface. Every part runs into the next, so it never jumps
                double prev = s.breach;
                if (smokeHold == null) s.breach += dt / BREACH_TOTAL;
                double tau = Math.Min(1, s.breach) * BREACH_TOTAL, tauPrev = prev * BREACH_TOTAL;
                double arcEnd = BREACH_DIVE + BREACH_SECONDS;
                // it speeds up into the leap and eases off again after it
                double v = tau < BREACH_DIVE ? s.speed + (BREACH_SPEED - s.speed) * smoothstep(0, BREACH_DIVE, tau)
                    : tau < arcEnd ? BREACH_SPEED
                    : BREACH_SPEED + (s.speed - BREACH_SPEED) * smoothstep(arcEnd, BREACH_TOTAL, tau);
                s.x += -Math.Sin(s.heading) * v * dt;
                s.z += -Math.Cos(s.heading) * v * dt;
                height = leapHeight(tau);
                const double e = 0.03;
                pitch = Math.Atan((leapHeight(tau + e) - leapHeight(tau - e)) / (2 * e * Math.Max(1, v)));
                // the slow half-roll over the top, eased in on the dive and out on the glide back up
                rollWant = tau < BREACH_DIVE ? -0.75 * smoothstep(0, BREACH_DIVE, tau)
                    : tau < arcEnd ? ((tau - BREACH_DIVE) / BREACH_SECONDS - 0.5) * 1.5
                    : 0.75 * (1 - smoothstep(arcEnd, BREACH_TOTAL, tau));
                var at = fx1.set(s.x - Math.Sin(s.heading) * 1.8, level, s.z - Math.Cos(s.heading) * 1.8);
                double outAt = BREACH_DIVE + BREACH_OUT * BREACH_SECONDS, inAt = BREACH_DIVE + (1 - BREACH_OUT) * BREACH_SECONDS;
                if (tauPrev < outAt && tau >= outAt)
                {
                    splash(at, 60);
                    onSplash(JS.Hypot(s.x - px, s.z - pz) * 0.5);
                }
                if (tauPrev < inAt && tau >= inAt)
                {
                    splash(at, 70);
                    onSplash(JS.Hypot(s.x - px, s.z - pz) * 0.5);
                }
                // spray drips off it while it is in the air
                if (height > 0.2 && JS.Random() < dt * 14) splashes.burst(fx2.set(s.x, level + height, s.z), 4, 0.6, 0.5, 0.7, white);
                if (s.breach >= 1)
                {
                    s.breach = 0;
                    leapDone = true;
                }
                avoidIslandsHard(s);
            }
            else
            {
                steer(s, dt, t, 0.55);
            }
            s.root.position.set(s.x, level - 0.22 + height, s.z);
            // nose up as it leaves the water, level at the top, nose down as it returns, with a slow half-roll over the top. The
            // pose is eased toward where it should be, so the turns at the bottom of the dive and of the glide are smooth too
            double pitchWant = leaping ? pitch : Math.Sin(t * 1.1 + s.phase) * 0.02;
            double ease = smokeHold != null ? 1 : Math.Min(1, dt * 10);
            s.pitchNow += (pitchWant - s.pitchNow) * ease;
            s.rollNow += (rollWant - s.rollNow) * ease;
            s.root.rotation.set(s.pitchNow, s.heading, s.rollNow, "YXZ");

            // swimming: a wave runs down the body, strongest at the tail (bent in the shader, see Cozy/SharkBody)
            double amp = leaping ? 0.28 : 0.12;
            double w = t * (leaping ? 7 : 3.6) + s.phase;
            var bend = s.body.material.customUniforms;
            bend["uWave"].f = w;
            bend["uAmp"].f = amp;
            double tailOff = Math.Sin(w - 3.4) * amp;
            s.caudal.position.x = tailOff;
            s.caudal.rotation.y = Math.Cos(w - 3.4) * amp * 1.6;

            // bow wave and a foamy wake behind the fin
            s.wake -= dt;
            if (s.wake <= 0 && !leaping)
            {
                s.wake = 0.06;
                double fx = -Math.Sin(s.heading);
                double fz = -Math.Cos(s.heading);
                double rx = Math.Cos(s.heading);
                double rz = -Math.Sin(s.heading);
                // (kept vectors: emit copies the numbers, and this runs for every shark many times a second)
                for (int side = -1; side <= 1; side += 2)
                {
                    var v = fx1.set(rx * side * 0.35, 0.05, rz * side * 0.35);
                    wakeParticles.emit(fx2.set(s.x - fx * 2.2 + rx * side * 0.3, level + 0.04, s.z - fz * 2.2 + rz * side * 0.3), v, 1.4, white);
                    wakeParticles.emit(fx2.set(s.x + fx * 2.3 + rx * side * 0.25, level + 0.05, s.z + fz * 2.3 + rz * side * 0.25), v.multiplyScalar(1.8), 0.8, white);
                }
            }
        }

        // each fish wags, turns, drifts and bobs in the shader (Cozy/FishSchool); only the school itself moves here
        schoolTime.f = t;
        foreach (var sc in schools)
        {
            steer(sc, dt, t, 0.9);
            foreach (var f in sc.fish)
            {
                if (f.alive) continue;
                f.respawn -= dt;
                if (f.respawn <= 0)
                {
                    f.alive = true;
                    sc.show(f, true);
                }
            }
            // a school far across the water is not drawn
            bool far = JS.Hypot(sc.x - px, sc.z - pz) > 130;
            sc.root.visible = !far;
            if (far) continue;
            sc.root.position.set(sc.x, level, sc.z);
            sc.root.rotation.y = sc.heading;
        }

        // now and then a fish leaps clear of the water
        jumpTimer -= dt;
        if (jumpTimer <= 0)
        {
            jumpTimer = rand(2.5, 6);
            var school = schools.Count > 0 ? schools[(int)Math.Floor(JS.Random() * schools.Count)] : null;
            // the fish that leaps is one of the school's own kind
            var free = school != null && !jumpers[school.kind].active ? jumpers[school.kind] : null;
            if (free != null && school != null)
            {
                free.active = true;
                free.t = 0;
                free.sx = school.x + rand(-1, 1);
                free.sz = school.z + rand(-1, 1);
                free.yaw = school.heading + rand(-0.5, 0.5);
                free.dx = -Math.Sin(free.yaw) * 3;
                free.dz = -Math.Cos(free.yaw) * 3;
                free.mesh.visible = true;
                splash(new THREE.Vector3(free.sx, level, free.sz), 10);
                onSplash(JS.Hypot(free.sx - px, free.sz - pz));
            }
        }
        foreach (var j in jumpers)
        {
            if (!j.active) continue;
            if (smokeHold == null) j.t += dt / 0.95;
            double u = j.t;
            if (u >= 1)
            {
                j.active = false;
                j.mesh.visible = false;
                double x = j.sx + j.dx;
                double z = j.sz + j.dz;
                splash(new THREE.Vector3(x, level, z), 12);
                onSplash(JS.Hypot(x - px, z - pz));
                continue;
            }
            double y = level + 4 * 1.3 * u * (1 - u);
            j.mesh.position.set(j.sx + j.dx * u, y, j.sz + j.dz * u);
            // nose up on the way out, down on the way back in, with a little twist
            j.mesh.rotation.set((0.5 - u) * 1.8, j.yaw, u * 9, "YXZ");
        }

        splashes.update(dt);
        wakeParticles.update(dt);
    }
}
