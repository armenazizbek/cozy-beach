using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The aquarium at camp: a glass tank with a lit hood on a wooden cabinet. What stands in it is bought for the tank, piece
/// by piece at the camp's Aquarium page (unity/AQUARIUM_DECOR_PLAN.md): sand banked up to a painted sea at the back, plants,
/// rocks, driftwood, coral and a bubbler are catalog pieces, each in its own group, hidden until bought; a new game starts
/// with the bare cabinet, glass, water and dark floor. A small one of every kind of sea creature caught alive lives in it:
/// the fish swim round, the animals of the sea floor go about their business on the sand. Its group is in the camp's own space.
/// </summary>
public class Aquarium
{
    /// <summary>where it stands in the camp, and which way its front faces (toward the fire)</summary>
    public static readonly (double x, double z, double rot) AT = (8.3, 2.3, -1.83);

    /// <summary>the inside of the tank: width, height, depth, and the height of its floor above the ground</summary>
    private const double W = 1.8, H = 0.72, D = 0.5, BASE = 0.8;
    private const double SAND = 0.07;

    public readonly THREE.Group group = new THREE.Group { name = "Aquarium" };
    private readonly THREE.Group life = new THREE.Group();
    private readonly Underwater sea;

    private class Swimmer
    {
        public THREE.Group root;
        public THREE.Mesh tail;
        /// <summary>the middle of its loop, and how far the loop reaches along and across the tank</summary>
        public double y, ax, az, speed, phase;
    }

    private class Dweller
    {
        public Animal animal;
        public THREE.Group wrap;
        public double scale;
        /// <summary>where in the tank it stays, and how far it drifts about that spot</summary>
        public THREE.Vector3 home;
        public double drift, phase;
        /// <summary>how far above the floor its spot is; NaN for the animals that keep their height in the water</summary>
        public double homeOff;
    }

    private readonly Dictionary<string, Swimmer> swimmers = new Dictionary<string, Swimmer>();
    private readonly Dictionary<string, Dweller> dwellers = new Dictionary<string, Dweller>();

    /// <summary>One group per catalog piece of the tank (id -> group), each hidden until it is bought.</summary>
    private readonly Dictionary<string, THREE.Group> decorGroups = new Dictionary<string, THREE.Group>();
    /// <summary>Whether the sand bed and the air pump are in the tank now: the floor height follows the sand, and the bubbles only rise with the pump.</summary>
    private bool sandOn, pumpOn;

    /// <summary>The height things stand on: the sand with the sand bed, the dark floor plate without it, so a crab in a
    /// bare tank walks on the glass and does not float (unity/AQUARIUM_DECOR_PLAN.md 3 B).</summary>
    private double floorY => BASE + (sandOn ? SAND : 0);

    /// <summary>
    /// What of the tank moves or shows, for the camp to keep its GameObjects in line (unity/UI_PLAN.md B1): each fish and its
    /// tail, each creature's wrapper and the creature's own parts. A catch added later makes the camp rebuild, and it asks
    /// again.
    /// </summary>
    internal IEnumerable<THREE.Object3D> Moving()
    {
        foreach (var f in swimmers.Values)
        {
            yield return f.root;
            yield return f.tail;
        }
        foreach (var b in bubbles) yield return b;
        foreach (var b in chestBubbles) yield return b;
        if (chestLid != null) yield return chestLid;
        foreach (var d in dwellers.Values)
        {
            yield return d.wrap;
            var parts = new List<THREE.Object3D>();
            d.animal.root.traverse(o => parts.Add(o));
            foreach (var o in parts) yield return o;
        }
        // the catalog pieces switch on and off with what has been bought for the tank
        foreach (var g in decorGroups.Values) yield return g;
    }
    /// <summary>far above everything, so nothing in the tank thinks a diver is near and flees</summary>
    private readonly THREE.Vector3 nobody = new THREE.Vector3(0, 1e6, 0);

    private static THREE.Mesh box(double w, double h, double d, THREE.Material mat, double x, double y, double z)
    {
        var m = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat);
        m.position.set(x, y, z);
        m.castShadow = true;
        m.receiveShadow = true;
        return m;
    }

    /// <summary>a small fixed sequence of numbers in 0..1, so the tank comes out the same every time</summary>
    private static double hash(int n)
    {
        double v = Math.Sin(n * 12.9898 + 4.1414) * 43758.5453;
        return v - Math.Floor(v);
    }

    /// <summary>
    /// One blade of water plant: a strip that narrows to its tip and bends over as it rises, darker at the foot. Built
    /// standing on (0, 0, 0), bending toward +x.
    /// </summary>
    private static THREE.BufferGeometry blade(double h, double w, double bend, int segs, THREE.Color foot, THREE.Color tip)
    {
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var c = new THREE.Color();
        for (int i = 0; i <= segs; i++)
        {
            double t = (double)i / segs;
            double half = w / 2 * (1 - t * 0.8);
            double x = bend * t * t, y = h * t - Math.Abs(bend) * t * t * 0.3;
            double z = Math.Sin(t * 2.4) * w * 0.4;
            pos.AddRange(new[] { x - half, y, z, x + half, y, z });
            c.copy(foot).lerp(tip, t);
            col.AddRange(new[] { (double)c.r, c.g, c.b, c.r, c.g, c.b });
            if (i > 0)
            {
                int a = (i - 1) * 2;
                idx.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
            }
        }
        var g = new THREE.BufferGeometry();
        g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        g.setIndex(idx);
        g.computeVertexNormals();
        return g;
    }

    /// <summary>A thin tube between two points (the air line, masts), built along +y and turned to reach.</summary>
    private static THREE.Mesh tube(double ax, double ay, double az, double bx, double by, double bz, double r, THREE.Material mat)
    {
        double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay) + (bz - az) * (bz - az));
        var m = new THREE.Mesh(new THREE.CylinderGeometry(r, r, len, 5), mat);
        m.position.set((ax + bx) / 2, (ay + by) / 2, (az + bz) / 2);
        m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), new THREE.Vector3(bx - ax, by - ay, bz - az).normalize());
        m.castShadow = true;
        m.receiveShadow = true;
        return m;
    }

    /// <summary>A flat panel coloured from `bottom` to `top` (the painted sea on the back glass).</summary>
    private static THREE.BufferGeometry gradient(double w, double h, THREE.Color bottom, THREE.Color top)
    {
        var g = new THREE.PlaneGeometry(w, h, 1, 4);
        var p = g.getAttribute("position");
        var col = new List<double>();
        var c = new THREE.Color();
        for (int i = 0; i < p.count; i++)
        {
            double t = (p.getY(i) + h / 2) / h;
            c.copy(bottom).lerp(top, t * t);
            col.AddRange(new[] { (double)c.r, c.g, c.b });
        }
        g.setAttribute("color", new THREE.Float32BufferAttribute(col, 3));
        return g;
    }

    /// <summary>the bubbles rising from the stone in the back corner</summary>
    private readonly List<THREE.Mesh> bubbles = new List<THREE.Mesh>();
    private static readonly (double x, double z) BUBBLER = (-0.66, -0.15);

    /// <summary>the treasure chest's lid, kept out of the weld so it can lift, and the bubbles its burst lets out.
    /// They only move with the Air Pump bought (unity/AQUARIUM_DECOR_PLAN.md 2).</summary>
    private THREE.Group chestLid;
    private readonly List<THREE.Mesh> chestBubbles = new List<THREE.Mesh>();

    public Aquarium(Underwater sea)
    {
        this.sea = sea;
        var wood = new THREE.MeshStandardMaterial { color = 0x7a5433, roughness = 0.85 };
        var darkWood = new THREE.MeshStandardMaterial { color = 0x4a3020, roughness = 0.9 };
        var brass = new THREE.MeshStandardMaterial { color = 0xc9a25a, roughness = 0.35, metalness = 0.8 };
        var trim = new THREE.MeshStandardMaterial { color = 0x23292e, roughness = 0.45, metalness = 0.3 };
        var lamp = new THREE.MeshStandardMaterial { color = 0xfff6dc, emissive = 0xfff1cc, emissiveIntensity = 1.2, roughness = 0.5 };
        var sandMat = new THREE.MeshStandardMaterial { color = 0xe9d3a6, roughness = 1 };
        var bank = new THREE.MeshStandardMaterial { color = 0xdcc290, roughness = 1, flatShading = true };
        var rock = new THREE.MeshStandardMaterial { color = 0x737b80, roughness = 0.95, flatShading = true };
        var rockDark = new THREE.MeshStandardMaterial { color = 0x565e63, roughness = 0.95, flatShading = true };
        var drift = new THREE.MeshStandardMaterial { color = 0x8a6a4c, roughness = 0.95, flatShading = true };
        var plantMat = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.75, side = THREE.Side.DoubleSide };
        var moss = new THREE.MeshStandardMaterial { color = 0x3f8f43, roughness = 1, flatShading = true };
        var coralPink = new THREE.MeshStandardMaterial { color = 0xf07c8c, roughness = 0.7 };
        var coralOrange = new THREE.MeshStandardMaterial { color = 0xf2a45a, roughness = 0.8, flatShading = true };
        var shell = new THREE.MeshStandardMaterial { color = 0xf4e6d4, roughness = 0.6 };
        var shellPink = new THREE.MeshStandardMaterial { color = 0xf0c0b0, roughness = 0.6 };
        var backdrop = new THREE.MeshBasicMaterial { vertexColors = true };
        var pebbleMats = new[]
        {
            new THREE.MeshStandardMaterial { color = 0xb8aa96, roughness = 0.9, flatShading = true },
            new THREE.MeshStandardMaterial { color = 0x8d8479, roughness = 0.9, flatShading = true },
            new THREE.MeshStandardMaterial { color = 0xd8cbb4, roughness = 0.9, flatShading = true },
        };
        var water = new THREE.MeshStandardMaterial { color = 0x4fb6d4, roughness = 0.1, transparent = true, opacity = 0.16, depthWrite = false };
        var surface = new THREE.MeshStandardMaterial { color = 0xbff0fa, roughness = 0.05, transparent = true, opacity = 0.45, depthWrite = false, side = THREE.Side.DoubleSide };
        var glass = new THREE.MeshStandardMaterial { color = 0xe2f6f8, roughness = 0.05, metalness = 0.1, transparent = true, opacity = 0.1, depthWrite = false };
        var glassEdge = new THREE.MeshStandardMaterial { color = 0x8fcfc4, roughness = 0.1, transparent = true, opacity = 0.55, depthWrite = false };
        var bubbleMat = new THREE.MeshStandardMaterial { color = 0xeafcff, roughness = 0.05, transparent = true, opacity = 0.55, depthWrite = false };

        var still = new THREE.Group();
        // ---- the catalog pieces: each is built into its own group, welded on its own and hidden until bought
        // (unity/AQUARIUM_DECOR_PLAN.md 3 B). The geometry, the materials, the positions and the hash() seeds are the
        // old tank's own, so a fully bought tank looks exactly as the furnished tank always did.
        void addDecor(string id, Action<THREE.Group> build, HashSet<THREE.Object3D> keep = null)
        {
            var g = new THREE.Group { name = "TankDecor-" + id, visible = false };
            build(g);
            Merge.mergeStatic(g, keep);
            decorGroups[id] = g;
            group.add(g);
        }
        // ---- the stand: a cabinet with two doors under a thick top
        const double front = D / 2 + 0.04;
        double bodyH = BASE - 0.16, bodyY = 0.08 + (BASE - 0.16) / 2;
        still.add(box(W + 0.18, 0.06, D + 0.16, wood, 0, BASE - 0.05, 0));
        still.add(box(W + 0.1, bodyH, D + 0.08, darkWood, 0, bodyY, 0));
        still.add(box(W + 0.14, 0.08, D + 0.12, wood, 0, 0.04, 0));
        foreach (var sx in new[] { -1, 1 })
        {
            // the doors, framed, and their brass knobs
            double dx = sx * (W + 0.1) / 4;
            still.add(box((W + 0.1) / 2 - 0.05, bodyH - 0.08, 0.02, wood, dx, bodyY, front + 0.01));
            still.add(box((W + 0.1) / 2 - 0.15, bodyH - 0.2, 0.012, darkWood, dx, bodyY, front + 0.022));
            var knob = new THREE.Mesh(new THREE.SphereGeometry(0.018, 10, 8), brass);
            knob.position.set(sx * 0.07, bodyY + 0.05, front + 0.035);
            still.add(knob);
        }
        // ---- the tank: slim black rims at the foot and the top, a hood with its lamp on top
        const double f = 0.022;
        foreach (var y in new[] { BASE + f / 2 - 0.02, BASE + H - f / 2 })
        {
            foreach (var sz in new[] { -1, 1 }) still.add(box(W + f * 2, f, f, trim, 0, y, sz * (D / 2 + f / 2)));
            foreach (var sx in new[] { -1, 1 }) still.add(box(f, f, D + f * 2, trim, sx * (W / 2 + f / 2), y, 0));
        }
        still.add(box(W + 0.05, 0.04, D + 0.05, trim, 0, BASE + H + 0.02, 0));
        var lampBar = box(W - 0.2, 0.012, 0.05, lamp, 0, BASE + H - 0.004, 0.02);
        lampBar.castShadow = false;
        still.add(lampBar);
        still.add(box(W, 0.02, D, trim, 0, BASE - 0.01, 0));
        Merge.mergeStatic(still);
        group.add(still);
        // ---- the painted sea on the back glass: deep blue at the sand, light toward the top (the Ocean Backdrop piece)
        addDecor("backdrop", g =>
        {
            var back = new THREE.Mesh(gradient(W - 0.004, H - 0.02, new THREE.Color(0x0e4f6e), new THREE.Color(0x58b9d6)), backdrop);
            back.position.set(0, BASE + H / 2 - 0.01, -D / 2 + 0.004);
            g.add(back);
            // and on the end walls, seen from inside only: from the front the whole tank is sea, from the side one sees in
            foreach (var sx in new[] { -1, 1 })
            {
                var end = new THREE.Mesh(gradient(D - 0.004, H - 0.02, new THREE.Color(0x0e4f6e), new THREE.Color(0x58b9d6)), backdrop);
                end.position.set(sx * (W / 2 - 0.004), BASE + H / 2 - 0.01, 0);
                end.rotation.y = -sx * Math.PI / 2;
                g.add(end);
            }
        });
        // ---- the sand: a flat floor that banks up toward the back, and pebbles on it (the Sand Bed piece)
        addDecor("sand", g =>
        {
            g.add(box(W, SAND, D, sandMat, 0, BASE + SAND / 2, 0));
            // only the front quarter of a dome (phi 0..PI keeps z >= 0): its flat back stands against the back glass, so
            // none of the bank pokes out behind the tank
            var slope = new THREE.Mesh(new THREE.SphereGeometry(1, 18, 6, 0, Math.PI, 0, Math.PI / 2), bank);
            slope.scale.set(W / 2 - 0.02, 0.1, D * 0.48);
            slope.position.set(0, BASE + SAND - 0.03, -D / 2 + 0.006);
            slope.receiveShadow = true;
            g.add(slope);
            // the bank's flat back, facing the back glass: seen from behind the tank it would otherwise be open and hollow.
            // A half disc with 12 segments meets the dome's 6+6 rows on its cut edge exactly.
            var bankBack = new THREE.Mesh(new THREE.CircleGeometry(1, 12, 0, Math.PI), bank);
            bankBack.scale.set(W / 2 - 0.02, 0.1, 1);
            bankBack.rotation.y = Math.PI;
            bankBack.position.copy(slope.position);
            bankBack.receiveShadow = true;
            g.add(bankBack);
            for (int i = 0; i < 46; i++)
            {
                double px = (hash(i) - 0.5) * (W - 0.08), pz = (hash(i + 100) - 0.5) * (D - 0.06);
                double r = 0.008 + hash(i + 200) * 0.012;
                var pebble = new THREE.Mesh(new THREE.DodecahedronGeometry(r, 0), pebbleMats[i % 3]);
                double rise = pz < 0 ? 0.07 * Math.Max(0, 1 - Math.Pow(px / (W / 2), 2)) * Math.Max(0, -pz / (D / 2)) : 0;
                pebble.position.set(px, BASE + SAND + rise + r * 0.3, pz);
                pebble.rotation.set(i, i * 0.7, i * 1.3);
                pebble.scale.y = 0.6;
                g.add(pebble);
            }
        });
        // ---- rocks: a pile at the back right (the octopus's corner), and the bubbler's stone at the back left, which
        // the Air Pump piece brings to life
        void stone(THREE.Group g, double x, double y, double z, double r, double sy, THREE.Material mat, int seed)
        {
            var m = new THREE.Mesh(new THREE.DodecahedronGeometry(r, 1), mat);
            m.position.set(x, BASE + SAND + y, z);
            m.rotation.set(seed * 0.9, seed * 2.1, seed * 0.4);
            m.scale.set(1.1, sy, 0.9);
            m.castShadow = true;
            m.receiveShadow = true;
            g.add(m);
        }
        addDecor("pump", g =>
        {
            stone(g, BUBBLER.x, 0.02, BUBBLER.z, 0.05, 0.6, rockDark, 5);
            // the pump itself: a small box on the cabinet top behind the tank, and a thin air line from its nozzle up the
            // outside of the back glass, in under the top rim and down the inside of the glass to the stone
            g.add(box(0.12, 0.07, 0.055, trim, 0.55, BASE - 0.02 + 0.035, -0.3));
            g.add(tube(0.55, BASE + 0.05, -0.3, 0.55, BASE + 0.075, -0.3, 0.006, brass));
            double rimY = BASE + H - 0.011;
            g.add(tube(0.55, BASE + 0.075, -0.3, 0.55, rimY, -0.3, 0.0035, trim));
            g.add(tube(0.55, rimY, -0.3, 0.55, rimY, -D / 2 + 0.014, 0.0035, trim));
            foreach (var bendZ in new[] { -0.3, -D / 2 + 0.014 })
            {
                var bend = new THREE.Mesh(new THREE.SphereGeometry(0.005, 6, 5), trim);
                bend.position.set(0.55, rimY, bendZ);
                g.add(bend);
            }
            g.add(tube(0.55, rimY, -D / 2 + 0.014, 0.55, BASE + SAND + 0.045, -D / 2 + 0.014, 0.0035, trim));
            g.add(tube(0.55, BASE + SAND + 0.045, -D / 2 + 0.014, BUBBLER.x, BASE + SAND + 0.035, -D / 2 + 0.014, 0.0035, trim));
            var elbow = new THREE.Mesh(new THREE.SphereGeometry(0.005, 6, 5), trim);
            elbow.position.set(0.55, BASE + SAND + 0.045, -D / 2 + 0.014);
            g.add(elbow);
        });
        addDecor("rocks", g =>
        {
            stone(g, 0.66, 0.06, -0.12, 0.12, 0.75, rock, 1);
            stone(g, 0.5, 0.04, -0.15, 0.08, 0.7, rockDark, 2);
            stone(g, 0.78, 0.04, 0.02, 0.07, 0.6, rockDark, 3);
            stone(g, 0.6, 0.15, -0.14, 0.06, 0.8, rock, 4);
            stone(g, -0.3, 0.02, 0.14, 0.035, 0.6, rock, 6);
        });
        // ---- a piece of driftwood leaning up from the middle of the back
        void branch(THREE.Group g, double x0, double y0, double z0, double len, double r, double lean)
        {
            // stands at (x0, y0, z0) and leans `lean` radians toward +x (negative: toward -x)
            var m = new THREE.Mesh(new THREE.CylinderGeometry(r * 0.6, r, len, 7), drift);
            m.position.set(x0 + Math.Sin(lean) * len / 2, BASE + SAND + y0 + Math.Cos(lean) * len / 2, z0);
            m.rotation.set(0.12, 0, -lean);
            m.castShadow = true;
            g.add(m);
        }
        addDecor("driftwood", g =>
        {
            // one log lying low and rising to the right, a fork growing up from its middle and a short stub at its foot
            branch(g, -0.27, 0.0, -0.16, 0.5, 0.028, 1.2);
            branch(g, -0.03, 0.085, -0.155, 0.22, 0.016, 0.35);
            branch(g, -0.26, 0.01, -0.16, 0.1, 0.018, -0.75);
        });
        // ---- plants: tall ribbons in the back corners and along the back, small tufts in front, moss balls
        var footGreen = new THREE.Color(0x1f5f36);
        void clump(THREE.Group g, double x, double z, int n, double h, double w, THREE.Color tip, int seed)
        {
            for (int i = 0; i < n; i++)
            {
                double k = hash(seed * 31 + i);
                double hh = h * (0.65 + 0.35 * k);
                var m = new THREE.Mesh(blade(hh, w, (hash(seed * 17 + i) - 0.5) * hh * 0.7, 7, footGreen, tip), plantMat);
                double a = i * 2.4 + seed;
                m.position.set(x + Math.Cos(a) * 0.025 * (i % 3), BASE + SAND - 0.005, z + Math.Sin(a) * 0.02 * (i % 3));
                m.rotation.y = a;
                m.castShadow = false;
                g.add(m);
            }
        }
        var tall = new THREE.Color(0x6cc46a);
        var teal = new THREE.Color(0x4fb59a);
        var lime = new THREE.Color(0xa4d65e);
        addDecor("tallgrass", g =>
        {
            clump(g, -0.8, -0.12, 7, 0.6, 0.03, tall, 1);
            clump(g, -0.58, -0.19, 5, 0.42, 0.028, teal, 2);
            clump(g, 0.83, -0.18, 6, 0.55, 0.03, tall, 3);
            clump(g, 0.3, -0.19, 5, 0.38, 0.026, teal, 4);
            clump(g, -0.28, -0.2, 4, 0.3, 0.024, tall, 5);
        });
        addDecor("carpet", g =>
        {
            clump(g, -0.55, 0.14, 6, 0.08, 0.018, lime, 6);
            clump(g, 0.12, 0.17, 5, 0.07, 0.018, lime, 7);
            clump(g, 0.52, 0.16, 6, 0.09, 0.018, lime, 8);
            clump(g, -0.05, 0.12, 4, 0.06, 0.016, lime, 9);
            foreach (var (mx, mz, mr) in new[] { (-0.42, 0.1, 0.035), (-0.37, 0.15, 0.025), (0.35, 0.1, 0.03) })
            {
                var ball = new THREE.Mesh(new THREE.IcosahedronGeometry(mr, 1), moss);
                ball.position.set(mx, BASE + SAND + mr * 0.85, mz);
                g.add(ball);
            }
        });
        // ---- corals: a branching pink one and a round orange one by the rocks
        void twig(THREE.Group g, double x, double y, double z, double len, double r, double lean, double turn, int depth)
        {
            // grows from (x, y, z), `lean` radians off upright, toward the compass direction `turn`
            double dx = Math.Sin(lean) * Math.Cos(turn) * len, dy = Math.Cos(lean) * len, dz = Math.Sin(lean) * Math.Sin(turn) * len;
            var m = new THREE.Mesh(new THREE.CylinderGeometry(r * 0.75, r, len, 6), coralPink);
            m.position.set(x + dx / 2, y + dy / 2, z + dz / 2);
            m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), new THREE.Vector3(dx, dy, dz).normalize());
            g.add(m);
            if (depth == 0)
            {
                var tipBall = new THREE.Mesh(new THREE.SphereGeometry(r * 0.9, 6, 5), coralPink);
                tipBall.position.set(x + dx, y + dy, z + dz);
                g.add(tipBall);
                return;
            }
            twig(g, x + dx, y + dy, z + dz, len * 0.72, r * 0.75, lean + 0.45, turn + 0.9, depth - 1);
            twig(g, x + dx, y + dy, z + dz, len * 0.72, r * 0.75, lean + 0.4, turn + 3.6, depth - 1);
        }
        addDecor("coral", g =>
        {
            twig(g, 0.2, BASE + SAND, -0.02, 0.07, 0.016, 0.1, 0.0, 2);
            twig(g, 0.24, BASE + SAND, 0.03, 0.05, 0.013, 0.3, 2.0, 1);
            var brain = new THREE.Mesh(new THREE.IcosahedronGeometry(0.055, 1), coralOrange);
            brain.position.set(0.42, BASE + SAND + 0.025, 0.02);
            brain.scale.y = 0.6;
            g.add(brain);
        });
        // ---- shells on the sand at the front
        addDecor("shells", g =>
        {
            var conch = new THREE.Mesh(new THREE.ConeGeometry(0.018, 0.05, 7), shell);
            conch.position.set(-0.12, BASE + SAND + 0.014, 0.17);
            conch.rotation.set(0, 0.6, Math.PI / 2.3);
            g.add(conch);
            var clam = new THREE.Mesh(new THREE.SphereGeometry(0.024, 10, 5, 0, Math.PI * 2, 0, Math.PI / 2), shellPink);
            clam.position.set(0.66, BASE + SAND, 0.16);
            clam.scale.set(1, 0.45, 0.85);
            g.add(clam);
        });
        // ---- the Diver's Helmet: an old brass helmet half sunk in the sand, front centre-right, clear of the crab's
        // loop, the snake's run and the carpet plants (unity/AQUARIUM_DECOR_PLAN.md 2)
        addDecor("helmet", g =>
        {
            const double x = 0.2, z = 0.115;
            var dome = new THREE.Mesh(new THREE.SphereGeometry(0.05, 10, 8), brass);
            dome.position.set(x, BASE + SAND + 0.03, z);
            dome.castShadow = true;
            g.add(dome);
            var neck = new THREE.Mesh(new THREE.CylinderGeometry(0.046, 0.052, 0.035, 10), brass);
            neck.position.set(x, BASE + SAND + 0.008, z);
            neck.castShadow = true;
            g.add(neck);
            // the dark round faceplate in its brass ring, with a ring of bolts, facing the front glass
            var ring = new THREE.Mesh(new THREE.TorusGeometry(0.026, 0.006, 6, 12), brass);
            ring.position.set(x, BASE + SAND + 0.045, z + 0.05);
            g.add(ring);
            var plate = new THREE.Mesh(new THREE.CylinderGeometry(0.021, 0.021, 0.012, 10), trim);
            plate.rotation.x = Math.PI / 2;
            plate.position.set(x, BASE + SAND + 0.045, z + 0.048);
            g.add(plate);
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI / 3 + 0.26;
                var bolt = new THREE.Mesh(new THREE.SphereGeometry(0.0035, 5, 4), brass);
                bolt.position.set(x + Math.Cos(a) * 0.026, BASE + SAND + 0.045 + Math.Sin(a) * 0.026, z + 0.055);
                g.add(bolt);
            }
            // the little exhaust at the top
            g.add(tube(x, BASE + SAND + 0.075, z, x, BASE + SAND + 0.1, z, 0.007, brass));
            var cap = new THREE.Mesh(new THREE.SphereGeometry(0.009, 6, 5), brass);
            cap.position.set(x, BASE + SAND + 0.1, z);
            g.add(cap);
        });
        // ---- the Treasure Chest: a small wooden chest with brass bands, front left of centre, clear of the crab's
        // loop; with the Air Pump bought its lid lifts now and then and lets out a burst of bubbles (see update)
        var chestLidGroup = new THREE.Group { name = "TankDecor-chest-lid" };
        chestLidGroup.position.set(-0.1, BASE + SAND + 0.045, 0.1 - 0.0425);
        chestLid = chestLidGroup;
        {
            // the lid, hinged along its back edge: the box and its bands ride the hinge when it lifts
            var lidBox = new THREE.Mesh(new THREE.BoxGeometry(0.13, 0.03, 0.085), wood);
            lidBox.position.set(0, 0.015, 0.0425);
            lidBox.castShadow = true;
            chestLidGroup.add(lidBox);
            foreach (var bx in new[] { -0.04, 0.04 })
            {
                var band = new THREE.Mesh(new THREE.BoxGeometry(0.014, 0.032, 0.087), brass);
                band.position.set(bx, 0.015, 0.0425);
                chestLidGroup.add(band);
            }
        }
        addDecor("chest", g =>
        {
            const double x = -0.1, z = 0.1;
            // the box itself, sunk a little into the sand, its brass bands and its lock on the front
            g.add(box(0.13, 0.055, 0.085, wood, x, BASE + SAND + 0.0175, z));
            foreach (var bx in new[] { -0.04, 0.04 })
                g.add(box(0.014, 0.057, 0.087, brass, x + bx, BASE + SAND + 0.0175, z));
            g.add(box(0.02, 0.025, 0.012, brass, x, BASE + SAND + 0.03, z + 0.045));
            g.add(chestLidGroup);
        }, new HashSet<THREE.Object3D> { chestLidGroup });
        // ---- the Little Wreck: a small broken sailing ship lying tilted in the sand along the back middle, under the
        // driftwood's tip and clear of the rock pile (unity/AQUARIUM_DECOR_PLAN.md 2)
        addDecor("wreck", g =>
        {
            // everything is laid out around the hull's middle and then rolled and sunk as one
            var w = new THREE.Group();
            w.position.set(0.19, BASE + SAND + 0.018, -0.155);
            w.rotation.set(0.28, 0.12, -0.05);
            w.add(box(0.24, 0.05, 0.075, drift, 0, 0, 0));
            foreach (var sz in new[] { -1, 1 })
                w.add(box(0.24, 0.012, 0.012, drift, 0, 0.03, sz * 0.032));
            // the stern castle, the snapped mast with its broken yardarm and the bowsprit gone into the sand
            w.add(box(0.055, 0.05, 0.055, darkWood, 0.09, 0.045, 0));
            w.add(tube(-0.02, 0.02, 0, -0.02, 0.12, 0.012, 0.008, drift));
            w.add(tube(-0.02, 0.11, 0.011, 0.03, 0.09, 0.03, 0.004, darkWood));
            w.add(tube(-0.12, 0.03, 0, -0.17, 0.005, 0.03, 0.006, drift));
            g.add(w);
        });

        // ---- the bubbler's bubbles, rising and starting again at the stone (they move: see update)
        for (int i = 0; i < 9; i++)
        {
            var b = new THREE.Mesh(new THREE.SphereGeometry(0.007 + (i % 3) * 0.003, 8, 6), bubbleMat);
            b.renderOrder = 1;
            bubbles.Add(b);
            life.add(b);
        }
        // ---- the chest's bubble burst: a few more that only show while its lid is up (they move: see update)
        for (int i = 0; i < 6; i++)
        {
            var b = new THREE.Mesh(new THREE.SphereGeometry(0.004 + (i % 3) * 0.002, 6, 5), bubbleMat);
            b.renderOrder = 1;
            b.visible = false;
            chestBubbles.Add(b);
            life.add(b);
        }
        // ---- the water (drawn after everything in it, so the life inside shows through), its surface and the glass
        var waterBox = new THREE.Mesh(new THREE.BoxGeometry(W, H - 0.06, D), water);
        waterBox.position.set(0, BASE + (H - 0.06) / 2, 0);
        waterBox.renderOrder = 2;
        var top = new THREE.Mesh(new THREE.PlaneGeometry(W, D), surface);
        top.rotation.x = -Math.PI / 2;
        top.position.set(0, BASE + H - 0.06, 0);
        top.renderOrder = 2;
        var line = new THREE.Mesh(new THREE.BoxGeometry(W, 0.006, 0.004), surface);
        line.position.set(0, BASE + H - 0.06, D / 2 - 0.004);
        line.renderOrder = 2;
        var panes = new THREE.Group();
        const double g = 0.006;
        foreach (var sz in new[] { -1, 1 }) panes.add(box(W + g * 2, H, g, glass, 0, BASE + H / 2, sz * (D / 2 + g / 2)));
        foreach (var sx in new[] { -1, 1 }) panes.add(box(g, H, D, glass, sx * (W / 2 + g / 2), BASE + H / 2, 0));
        // the green of thick glass seen edge on, at the four upright corners
        foreach (var sx in new[] { -1, 1 })
            foreach (var sz in new[] { -1, 1 })
                panes.add(box(g * 1.6, H - f * 2, g * 1.6, glassEdge, sx * (W / 2 + g / 2), BASE + H / 2, sz * (D / 2 + g / 2)));
        panes.traverse(o => { if (o is THREE.Mesh m) { m.castShadow = false; m.receiveShadow = false; m.renderOrder = 3; } });
        group.add(life, waterBox, top, line, panes);
        group.position.set(AT.x, 0, AT.z);
        group.rotation.y = AT.rot;
    }

    /// <summary>Makes sure a small one of each of these species is in the tank (and nothing else).</summary>
    public void setCaught(ICollection<string> ids)
    {
        foreach (var kv in swimmers) kv.Value.root.visible = ids.Contains(kv.Key);
        foreach (var kv in dwellers) kv.Value.wrap.visible = ids.Contains(kv.Key);
        foreach (var id in ids)
        {
            if (swimmers.ContainsKey(id) || dwellers.ContainsKey(id) || !Catches.BY_ID.TryGetValue(id, out var s)) continue;
            if (s.kind == "fish") addSwimmer(s);
            else addDweller(s);
        }
    }

    private void addSwimmer(SeaSpecies s)
    {
        int n = Array.IndexOf(Catches.ALL, s);
        var (root, tail) = sea.makeFish(s);
        root.scale.setScalar(0.17 + (n % 3) * 0.02);
        root.traverse(o => { if (o is THREE.Mesh m) m.castShadow = false; });
        life.add(root);
        // each fish has a lane of its own: its height, how wide its loop is, and where on the loop it starts
        int lanes = Catches.ROD.Length + Catches.REEF.Length + 1;
        double k = (n % lanes + 0.5) / lanes;
        swimmers[s.id] = new Swimmer
        {
            root = root, tail = tail,
            y = BASE + SAND + 0.14 + ((n * 7) % lanes + 0.5) / lanes * (H - SAND - 0.3),
            ax = W / 2 - 0.22 - (n % 3) * 0.07, az = D / 2 - 0.12 - (n % 2) * 0.03,
            speed = 0.32 + k * 0.3, phase = n * 2.4,
        };
    }

    private void addDweller(SeaSpecies s)
    {
        var a = sea.creatures.spawnDetached(s.kind);
        if (a == null) return;
        // the size each kind is shown at, where it lives in the tank and how far it wanders from there; the animals of
        // the sea floor stand on the sand bed, or on the dark floor plate in a bare tank (homeOff is their height above it)
        double floor = floorY;
        var (scale, home, drift, homeOff) = s.kind switch
        {
            "crab" => (0.3, new THREE.Vector3(-0.3, floor, 0.12), 0.22, 0.0),
            "octopus" => (0.15, new THREE.Vector3(0.62, floor, 0.04), 0.06, 0.0),
            "seahorse" => (0.36, new THREE.Vector3(-0.72, floor + 0.2, 0.02), 0.05, 0.2),
            "snake" => (0.2, new THREE.Vector3(0.12, floor + 0.1, -0.06), 0.14, 0.1),
            _ => (0.17, new THREE.Vector3(0, BASE + H * 0.74, 0), 0.45, double.NaN),
        };
        var wrap = new THREE.Group();
        wrap.scale.setScalar(scale);
        a.root.traverse(o => { if (o is THREE.Mesh m) m.castShadow = false; });
        wrap.add(a.root);
        life.add(wrap);
        dwellers[s.id] = new Dweller { animal = a, wrap = wrap, scale = scale, home = home, drift = drift, homeOff = homeOff, phase = dwellers.Count * 1.7 };
    }

    private readonly THREE.Box3 bounds = new THREE.Box3();
    private readonly THREE.Vector3 lo = new THREE.Vector3(), hi = new THREE.Vector3();

    /// <summary>
    /// Nudges something back inside the glass if any part of it, a tentacle, a tail or the length of a snake, has strayed past a wall,
    /// the sand or the water's top. `o` is measured with the tank turned square to the world, so the box is the tank's own.
    /// </summary>
    private void keepInside(THREE.Object3D o)
    {
        bounds.setFromObject(o, true);
        if (bounds.isEmpty()) return;
        lo.copy(bounds.min);
        hi.copy(bounds.max);
        group.worldToLocal(lo);
        group.worldToLocal(hi);
        const double m = 0.02;
        // the bottom limit is the sand when the sand bed is in, the dark floor plate without it
        double x0 = -W / 2 + m, x1 = W / 2 - m, y0 = BASE + (sandOn ? SAND * 0.5 : 0), y1 = BASE + H - 0.07, z0 = -D / 2 + m, z1 = D / 2 - m;
        double fix(double a, double b, double lowEdge, double highEdge)
        {
            // too big to fit: stay in the middle
            if (b - a > highEdge - lowEdge) return (lowEdge + highEdge) / 2 - (a + b) / 2;
            if (a < lowEdge) return lowEdge - a;
            if (b > highEdge) return highEdge - b;
            return 0;
        }
        o.position.x += fix(lo.x, hi.x, x0, x1);
        o.position.y += fix(lo.y, hi.y, y0, y1);
        o.position.z += fix(lo.z, hi.z, z0, z1);
    }

    /// <summary>When the treasure chest's next lift begins, on the same schedule the lid is posed with (for the test's shot).</summary>
    public double nextChestLift(double t)
    {
        double start = 6;
        int i = 0;
        while (t >= start)
        {
            double len = 15 + hash(i * 7 + 3) * 10;
            // a lift already under way is skipped once it is past its rise, so the shot always catches one from the start
            if (t - start < 0.9) return start;
            start += len;
            i++;
        }
        return start;
    }

    /// <summary>
    /// How far the treasure chest's lid is open at time t: 0 shut, up to 1 open. It lifts for a couple of seconds every
    /// 15 to 25 s, worked out from the clock alone (the same sums every time) so the same moment always looks the same.
    /// </summary>
    private double chestLiftAt(double t)
    {
        double start = 6;
        int i = 0;
        while (t >= start)
        {
            double len = 15 + hash(i * 7 + 3) * 10;
            double u = t - start;
            if (u < 2.4)
            {
                // up over the first second, held, then down over the last, smoothed
                double k = u < 1 ? u : u < 1.7 ? 1 : (2.4 - u) / 0.7;
                return k * k * (3 - 2 * k);
            }
            start += len;
            i++;
        }
        return 0;
    }

    /// <summary>Shows the pieces bought for the tank and hides the rest. The floor height follows the sand bed and the
    /// bubbles only rise with the pump, so the sea floor animals' places are worked out again here.</summary>
    public void setDecor(ICollection<string> owned)
    {
        sandOn = owned != null && owned.Contains("sand");
        pumpOn = owned != null && owned.Contains("pump");
        foreach (var kv in decorGroups) kv.Value.visible = owned != null && owned.Contains(kv.Key);
        foreach (var b in bubbles) b.visible = pumpOn;
        double floor = floorY;
        foreach (var d in dwellers.Values) if (!double.IsNaN(d.homeOff)) d.home.y = floor + d.homeOff;
    }

    /// <summary>Only worth doing while someone is near enough to see it.</summary>
    public void update(double dt, double t)
    {
        // the bubbles: each rises from the stone to the surface, wobbling a little, and starts again; only with the pump
        if (pumpOn)
            for (int i = 0; i < bubbles.Count; i++)
            {
                double rise = H - SAND - 0.12;
                double k = (t * 0.22 + i / (double)bubbles.Count) % 1;
                bubbles[i].position.set(BUBBLER.x + Math.Sin(t * 5 + i * 1.7) * 0.008 * k, BASE + SAND + 0.05 + k * rise, BUBBLER.z + Math.Cos(t * 4 + i) * 0.006 * k);
            }
        foreach (var f in swimmers.Values)
        {
            if (!f.root.visible) continue;
            double u = t * f.speed + f.phase;
            double x = Math.Cos(u) * f.ax, z = Math.Sin(u) * f.az;
            f.root.position.set(x, f.y + Math.Sin(u * 1.7 + f.phase) * 0.03, z);
            // the nose (+z of the model) points along the loop
            f.root.rotation.y = Math.Atan2(-Math.Sin(u) * f.ax, Math.Cos(u) * f.az);
            f.tail.rotation.y = Math.Sin(t * 7 + f.phase) * 0.5;
        }
        // the treasure chest's lid: with the pump running it lifts every 15 to 25 s and lets out a burst of bubbles
        if (chestLid != null && pumpOn && decorGroups.TryGetValue("chest", out var chestG) && chestG.visible)
        {
            double lift = chestLiftAt(t);
            chestLid.rotation.x = -lift * 1.1;
            for (int i = 0; i < chestBubbles.Count; i++)
            {
                var b = chestBubbles[i];
                b.visible = lift > 0.15;
                if (!b.visible) continue;
                double k = (t * 0.45 + i / (double)chestBubbles.Count) % 1;
                b.position.set(-0.1 + Math.Sin(t * 4 + i * 2.1) * 0.012 * k, BASE + SAND + 0.08 + k * 0.3, 0.1 + Math.Cos(t * 3.4 + i) * 0.01 * k);
            }
        }
        else
        {
            if (chestLid != null) chestLid.rotation.x = 0;
            foreach (var b in chestBubbles) b.visible = false;
        }
        foreach (var d in dwellers.Values)
        {
            if (!d.wrap.visible) continue;
            var a = d.animal;
            // the animal lives on in its own patch of sea floor, far away; the wrapper carries that spot to its place in the tank
            a.tick(dt, t, nobody);
            double u = t * 0.11 + d.phase;
            double hx = d.home.x + Math.Cos(u) * d.drift, hz = d.home.z + Math.Sin(u * 1.3) * Math.Min(d.drift, D / 2 - 0.14);
            d.wrap.position.set(hx - a.x * d.scale, d.home.y - a.y * d.scale, hz - a.z * d.scale);
        }
        // however far a body reaches, none of it leaves the tank
        double turned = group.rotation.y;
        group.rotation.y = 0;
        group.updateMatrixWorld(true);
        foreach (var f in swimmers.Values) if (f.root.visible) keepInside(f.root);
        foreach (var d in dwellers.Values) if (d.wrap.visible) keepInside(d.wrap);
        group.rotation.y = turned;
        group.updateMatrixWorld(true);
    }
}
