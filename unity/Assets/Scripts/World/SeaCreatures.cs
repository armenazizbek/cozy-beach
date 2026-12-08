using System;
using System.Collections.Generic;
using System.Linq;
using static Underwater;

// Port of src/world/SeaCreatures.ts

/// <summary>A swimmer or crawler the net can scoop up.</summary>
public class Animal
{
    /// <summary>'octopus' | 'seahorse' | 'snake' | 'crab' | 'turtle'</summary>
    public string kind;
    /// <summary>the places on the body the net aims for, in world space</summary>
    public List<THREE.Vector3> pts;
    public bool alive;
    public double respawn;
    /// <summary>seconds a catch stays gone</summary>
    public double gone;
    public THREE.Object3D root;
    public double x;
    public double y;
    public double z;
    public double heading;
    /// <summary>moves and animates it</summary>
    public Action<double, double, THREE.Vector3> tick;
    /// <summary>puts it somewhere new in the water</summary>
    public Action place;
}

/// <summary>Octopuses, seahorses, sea snakes and crabs living on the sea floor.</summary>
public class SeaCreatures
{
    private static double rnd(double a, double b) => a + JS.Random() * (b - a);

    /// <summary>Paints a whole piece one colour, so differently coloured pieces can be merged into a single mesh.</summary>
    private static THREE.BufferGeometry solid(THREE.BufferGeometry g, int color)
    {
        g.deleteAttribute("uv");
        var c = new THREE.Color(color);
        int n = g.attributes.position.count;
        var col = new float[n * 3];
        for (int i = 0; i < n; i++)
        {
            col[i * 3] = (float)c.r;
            col[i * 3 + 1] = (float)c.g;
            col[i * 3 + 2] = (float)c.b;
        }
        g.setAttribute("color", new THREE.BufferAttribute(col, 3));
        return g;
    }

    private static readonly THREE.MeshStandardMaterial vcol = new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.6, side = THREE.Side.DoubleSide };

    public readonly THREE.Group group = new THREE.Group();
    public readonly List<Animal> animals = new List<Animal>();

    /// <summary>
    /// What of the creatures moves, for the world under the sea to keep their GameObjects in line (unity/UI_PLAN.md B1). An
    /// animal's tick only ever turns, moves and scales the parts of its own tree (its body, fins, segments, flippers), and
    /// none are added later, so its moving parts are its own tree, collected once.
    /// </summary>
    internal IEnumerable<THREE.Object3D> Moving()
    {
        foreach (var a in animals)
        {
            if (a.root == null) continue;
            var parts = new List<THREE.Object3D>();
            a.root.traverse(o => parts.Add(o));
            foreach (var o in parts) yield return o;
        }
    }
    private readonly Func<double, double, double> floor;

    public SeaCreatures(Func<double, double, double> floor)
    {
        this.floor = floor;
        for (int i = 0; i < 3; i++) animals.Add(octopus());
        for (int i = 0; i < 8; i++) animals.Add(seahorse());
        for (int i = 0; i < 4; i++) animals.Add(snake());
        for (int i = 0; i < 14; i++) animals.Add(crab());
        for (int i = 0; i < 3; i++) animals.Add(turtle());
        foreach (var a in animals)
        {
            a.place();
            group.add(a.root);
        }
    }

    public void update(double dt, double t, THREE.Vector3 cam)
    {
        foreach (var a in animals)
        {
            if (!a.alive)
            {
                a.respawn -= dt;
                if (a.respawn <= 0)
                {
                    a.alive = true;
                    a.root.visible = true;
                    a.place();
                }
                continue;
            }
            if (smokeHeld != null && smokeHeld.Value.a == a)
            {
                // kept where the test wants it: it goes through its motions, and is set back every frame
                var h = smokeHeld.Value;
                a.x = h.x;
                a.y = h.y;
                a.z = h.z;
                a.heading = h.heading;
                a.tick(dt, t, h.flee ? cam : smokeNobody);
                continue;
            }
            a.tick(dt, t, cam);
        }
    }

    private (Animal a, double x, double y, double z, double heading, bool flee)? smokeHeld;
    private readonly THREE.Vector3 smokeNobody = new THREE.Vector3(0, 1e6, 0);

    /// <summary>
    /// For the -autoshot-creatures test: keeps one animal of a kind at a spot, heading a way, so it can be photographed
    /// (`flee`: as it looks while it gets away from the diver). A null kind lets it go again.
    /// </summary>
    internal bool smokeHold(string kind, double x = 0, double y = 0, double z = 0, double heading = 0, bool flee = false)
    {
        // the one held before goes back to somewhere of its own, out of the next picture
        if (smokeHeld != null) smokeHeld.Value.a.place();
        smokeHeld = null;
        var a = kind == null ? null : animals.FirstOrDefault(o => o.kind == kind && o.alive);
        if (a == null) return false;
        smokeHeld = (a, x, y, z, heading, flee);
        return true;
    }

    /// <summary>
    /// One more animal of a kind that is not part of the sea: nothing here moves or draws it. Whoever asks for it adds its
    /// `root` somewhere and calls its `tick` (the aquarium keeps a small one of each kind caught).
    /// </summary>
    public Animal spawnDetached(string kind)
    {
        Animal a = kind == "octopus" ? octopus() : kind == "seahorse" ? seahorse() : kind == "snake" ? snake() : kind == "turtle" ? turtle() : kind == "crab" ? crab() : null;
        a?.place();
        return a;
    }

    /// <summary>Called when the net takes one: it is gone for a while.</summary>
    public void catchAnimal(Animal a)
    {
        a.alive = false;
        a.root.visible = false;
        a.respawn = a.gone * (0.8 + JS.Random() * 0.5);
    }

    private void spot(Animal a, double[] lift)
    {
        a.x = UW.x + (JS.Random() - 0.5) * UW.half * 1.6;
        a.z = UW.z + (JS.Random() - 0.3) * UW.half * 1.4;
        double f = floor(a.x, a.z);
        a.y = f + rnd(lift[0], lift[1]);
        a.heading = JS.Random() * Math.PI * 2;
    }

    /// <summary>Turns the animal back in when it nears the edge of the water.</summary>
    private void keepIn(Animal a, double dt)
    {
        double lx = a.x - UW.x;
        double lz = a.z - UW.z;
        if (Math.Abs(lx) > UW.half - 5 || Math.Abs(lz) > UW.half - 5)
        {
            double d = Math.Atan2(-lx, -lz) - a.heading;
            d = Math.Atan2(Math.Sin(d), Math.Cos(d));
            a.heading += d * Math.Min(1, dt * 2.5);
        }
    }

    /// <summary>Swings the heading away from the diver when they are close. Returns true while it is fleeing.</summary>
    private bool flee(Animal a, THREE.Vector3 cam, double dt, double near)
    {
        double dx = cam.x - a.x;
        double dz = cam.z - a.z;
        if (JS.Hypot(dx, dz, cam.y - a.y) > near) return false;
        double d = Math.Atan2(-dx, -dz) - a.heading;
        d = Math.Atan2(Math.Sin(d), Math.Cos(d));
        a.heading += d * Math.Min(1, dt * 5);
        return true;
    }

    // ---------------------------------------------------------------- shared

    private static readonly THREE.Vector3 Y_AXIS = new THREE.Vector3(0, 1, 0);
    private static readonly object buildLock = new object();

    /// <summary>a fixed number in 0..1 for a pair of whole numbers, for freckles and blotches that come out the same every time</summary>
    private static double hash(int a, int b)
    {
        double v = Math.Sin(a * 127.1 + b * 311.7) * 43758.5453;
        return v - Math.Floor(v);
    }

    /// <summary>A piece painted one colour that rides on one bone.</summary>
    private static THREE.BufferGeometry on(THREE.BufferGeometry g, int color, int bone) => SeaModels.rigid(solid(g, color), bone);

    /// <summary>A small cone turned to point along `dir`, the middle of its base at `foot`.</summary>
    private static THREE.BufferGeometry spike(double r, double h, THREE.Vector3 foot, THREE.Vector3 dir)
    {
        var g = new THREE.ConeGeometry(r, h, 5);
        g.translate(0, h / 2, 0);
        g.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(Y_AXIS, dir.clone().normalize()));
        g.translate(foot.x, foot.y, foot.z);
        return g;
    }

    /// <summary>A skinned shape and its bones in a group of their own; `top` is the bone that carries all the others.</summary>
    private static THREE.Group skinned(THREE.BufferGeometry geo, THREE.Bone[] bones, THREE.Bone top)
    {
        var g = new THREE.Group();
        var skin = new THREE.SkinnedMesh(geo, vcol) { frustumCulled = false };
        g.add(top, skin);
        g.updateMatrixWorld(true);
        skin.bind(new THREE.Skeleton(bones));
        return g;
    }

    /// <summary>A point given in an animal's own space (turned by its heading), in the world.</summary>
    private static void toWorld(Animal a, double lx, double ly, double lz, THREE.Vector3 into)
    {
        double c = Math.Cos(a.heading), s = Math.Sin(a.heading);
        into.set(a.x + lx * c + lz * s, a.y + ly, a.z - lx * s + lz * c);
    }

    // ---------------------------------------------------------------- octopus
    //
    // One skinned shape over 42 bones: the crown the arms grow from (0), the mantle (1), which swells as it breathes, and
    // five bones down each of the eight arms (2..41), so an arm bends all along its length. It faces +z.

    private const int ARMS = 8, ARM_BONES = 5, OCTO_CROWN = 0, OCTO_MANTLE = 1;
    private static int armBone(int arm, int k) => 2 + arm * ARM_BONES + k;
    private static double armAngle(int arm) => arm / (double)ARMS * Math.PI * 2 + 0.2;
    private static double armLength(int arm) => 0.76 + 0.2 * hash(arm, 7);
    private static THREE.Vector3 armRoot(int arm) => new THREE.Vector3(Math.Sin(armAngle(arm)) * 0.15, 0.2, Math.Cos(armAngle(arm)) * 0.15 + 0.03);

    /// <summary>An arm at rest in its own space, reaching along +z: it droops to the sand and curls up at its tip.</summary>
    private static THREE.CatmullRomCurve3 armCurve(double len) => new THREE.CatmullRomCurve3(new (double y, double z)[]
    {
        (0, 0), (-0.07, 0.2), (-0.15, 0.48), (-0.17, 0.76), (-0.13, 0.98), (-0.04, 1.1), (0.05, 1.1), (0.1, 1.03),
    }.Select(p => new THREE.Vector3(0, p.y * len, p.z * len)).ToList());

    /// <summary>how far each joint of an arm turns to lay the arm out straight (the same for every arm: they differ only in length)</summary>
    private static readonly double[] ARM_STRAIGHT = armStraight();

    private static double[] armStraight()
    {
        var c = armCurve(1);
        var turn = new double[ARM_BONES];
        double last = 0;
        for (int k = 0; k < ARM_BONES; k++)
        {
            var p = c.getPoint((double)k / ARM_BONES);
            var q = c.getPoint((double)(k + 1) / ARM_BONES);
            double th = Math.Atan2(q.y - p.y, q.z - p.z);
            turn[k] = th - last;
            last = th;
        }
        return turn;
    }

    private static THREE.BufferGeometry octoGeo;

    private static THREE.BufferGeometry octopusGeometry()
    {
        var skin = new THREE.Color(0xcf5a3c);
        var dark = new THREE.Color(0x8f3424);
        var pale = new THREE.Color(0xf2bea6);
        var freckle = new THREE.Color(0xf8d2b8);
        var parts = new List<THREE.BufferGeometry>();

        // the mantle and the head: one sack, from the tip of the mantle (up and back) down through the head to the crown
        // of the arms; darker and blotched on top, pale underneath, freckled all over
        const int RINGS = 26, AROUND = 20;
        var path = new THREE.CatmullRomCurve3(new (double y, double z)[]
        {
            (1.02, -0.46), (0.9, -0.36), (0.72, -0.2), (0.54, -0.06), (0.42, 0.02), (0.3, 0.05), (0.2, 0.05), (0.12, 0.04),
        }.Select(p => new THREE.Vector3(0, p.y, p.z)).ToList()).getPoints(RINGS);
        var R = SeaModels.profile(new[] { (0.0, 0.0), (0.05, 0.13), (0.14, 0.22), (0.29, 0.29), (0.43, 0.27), (0.57, 0.215), (0.71, 0.21), (0.86, 0.2), (1.0, 0.1) });
        parts.Add(SeaModels.loft(path, new THREE.Vector3(1, 0, 0), AROUND,
            (t, phi) => (Math.Cos(phi) * R(t) * 1.05, Math.Sin(phi) * R(t) * 0.95),
            (t, phi, c) =>
            {
                int i = (int)Math.Round(t * RINGS), j = (int)Math.Round(phi / (Math.PI * 2) * AROUND);
                double top = Math.Max(SeaModels.smooth(-0.95, -0.25, -Math.Sin(phi)), SeaModels.smooth(0.4, 0.6, t));
                c.copy(pale).lerp(skin, top);
                c.lerp(dark, 0.5 * top * (hash(i / 2, j / 2) > 0.5 ? 1 : 0.2));
                if (hash(i, j) > 0.88) c.lerp(freckle, 0.6);
            },
            SeaModels.owners(new[] { 0.6 }, new[] { OCTO_MANTLE, OCTO_CROWN })));

        foreach (var sx in new[] { -1, 1 })
        {
            // an eye on a bulge at each side of the head: gold, with a level slit of a pupil under a heavy lid
            var d = new THREE.Vector3(sx * 0.72, 0.15, 0.68).normalize();
            var e = new THREE.Vector3(sx * 0.15, 0.335, 0.13);
            var bump = new THREE.SphereGeometry(0.085, 10, 7);
            bump.translate(e.x, e.y, e.z);
            parts.Add(on(bump, 0xb84a30, OCTO_CROWN));
            var ball = new THREE.SphereGeometry(0.058, 10, 7);
            ball.translate(e.x + d.x * 0.045, e.y + d.y * 0.045, e.z + d.z * 0.045);
            parts.Add(on(ball, 0xe9b23a, OCTO_CROWN));
            var pupil = new THREE.BoxGeometry(0.056, 0.015, 0.02);
            pupil.rotateY(Math.Atan2(d.x, d.z));
            pupil.translate(e.x + d.x * 0.097, e.y + d.y * 0.097, e.z + d.z * 0.097);
            parts.Add(on(pupil, 0x1a1210, OCTO_CROWN));
            var lid = new THREE.SphereGeometry(0.064, 10, 4, 0, Math.PI * 2, 0, Math.PI * 0.42);
            lid.translate(e.x + d.x * 0.045, e.y + d.y * 0.045, e.z + d.z * 0.045);
            parts.Add(on(lid, 0xa8432e, OCTO_CROWN));
        }
        // the siphon, a short tube at one side under the eye
        var siphon = new THREE.CylinderGeometry(0.03, 0.045, 0.16, 8);
        siphon.rotateZ(-Math.PI / 2);
        siphon.rotateY(-0.5);
        siphon.translate(0.2, 0.26, 0.1);
        parts.Add(on(siphon, 0xa8432e, OCTO_CROWN));
        // the web between the arms where they leave the head
        var web = new THREE.SphereGeometry(0.25, 18, 8);
        web.deleteAttribute("uv");
        web.scale(1, 0.3, 1);
        web.translate(0, 0.19, 0.03);
        parts.Add(SeaModels.rigid(SeaModels.countershade(web, 0xc4533a, 0xf2bea6, -0.1, 0.5), OCTO_CROWN));

        // the arms: each a long taper, banded on top and pale underneath, with two rows of suckers
        var side = new THREE.Vector3(-1, 0, 0);
        for (int a = 0; a < ARMS; a++)
        {
            int arm = a;
            const int N = 29;
            var curve = armCurve(armLength(a));
            double r(double t) => 0.07 * Math.Pow(1 - 0.9 * t, 0.85) + 0.008;
            var own = SeaModels.owners(new[] { 0, 0.2, 0.4, 0.6, 0.8 },
                new[] { OCTO_CROWN, armBone(arm, 0), armBone(arm, 1), armBone(arm, 2), armBone(arm, 3), armBone(arm, 4) });
            var ap = new List<THREE.BufferGeometry>
            {
                SeaModels.loft(curve.getPoints(N), side, 8, (t, phi) => (Math.Cos(phi) * r(t), Math.Sin(phi) * r(t) * 0.92),
                    (t, phi, c) =>
                    {
                        double top = SeaModels.smooth(-0.35, 0.25, Math.Sin(phi));
                        c.copy(pale).lerp(skin, top);
                        if ((int)Math.Round(t * N) % 4 < 2) c.lerp(dark, 0.35 * top);
                    }, own),
            };
            for (int s = 0; s < 12; s++)
            {
                double ts = 0.07 + s * 0.078;
                var p = curve.getPoint(ts);
                var T = curve.getTangent(ts);
                var U = new THREE.Vector3().crossVectors(side, T).normalize();
                var across = new THREE.Vector3().crossVectors(T, U).normalize();
                double rr = r(ts), off = (s % 2 == 0 ? 1 : -1) * rr * 0.4;
                var sucker = new THREE.SphereGeometry(0.024 * (1 - 0.7 * ts) + 0.005, 5, 3);
                sucker.translate(p.x - U.x * rr * 0.8 + across.x * off, p.y - U.y * rr * 0.8 + across.y * off, p.z - U.z * rr * 0.8 + across.z * off);
                ap.Add(on(sucker, 0xf8dfd2, armBone(arm, Math.Min(ARM_BONES - 1, (int)(ts * ARM_BONES)))));
            }
            var whole = THREE.BufferGeometryUtils.mergeGeometries(ap, false);
            whole.rotateY(armAngle(a));
            var at = armRoot(a);
            whole.translate(at.x, at.y, at.z);
            parts.Add(whole);
        }
        return THREE.BufferGeometryUtils.mergeGeometries(parts, false);
    }

    private Animal octopus()
    {
        lock (buildLock) octoGeo ??= octopusGeometry();
        var bones = new THREE.Bone[2 + ARMS * ARM_BONES];
        var crown = bones[OCTO_CROWN] = new THREE.Bone();
        var mantle = bones[OCTO_MANTLE] = new THREE.Bone();
        mantle.position.set(0, 0.55, -0.05);
        crown.add(mantle);
        var arms = new List<(THREE.Bone[] b, double ph, double ang)>();
        for (int i = 0; i < ARMS; i++)
        {
            var curve = armCurve(armLength(i));
            var chain = new THREE.Bone[ARM_BONES];
            var last = new THREE.Vector3();
            for (int k = 0; k < ARM_BONES; k++)
            {
                var bn = chain[k] = bones[armBone(i, k)] = new THREE.Bone();
                var p = curve.getPoint((double)k / ARM_BONES);
                if (k == 0)
                {
                    // the first bone of an arm turns it to its place round the head
                    bn.position.copy(armRoot(i));
                    bn.rotation.set(0, armAngle(i), 0, "YXZ");
                    crown.add(bn);
                }
                else
                {
                    bn.position.set(0, p.y - last.y, p.z - last.z);
                    chain[k - 1].add(bn);
                }
                last.copy(p);
            }
            arms.Add((chain, JS.Random() * 6, armAngle(i)));
        }
        var model = skinned(octoGeo, bones, crown);
        var root = new THREE.Group();
        root.add(model);
        root.scale.setScalar(rnd(0.9, 1.2));
        double spread = 1;
        Animal a = null;
        a = new Animal
        {
            kind = "octopus", gone = 90, alive = true, respawn = 0, root = root,
            pts = new List<THREE.Vector3> { new THREE.Vector3(), new THREE.Vector3() }, x = 0, y = 0, z = 0, heading = 0,
            place = () => spot(a, new double[] { 0.02, 0.2 }),
            tick = (dt, t, cam) =>
            {
                bool fleeing = flee(a, cam, dt, 3.2);
                double speed = fleeing ? 2.4 : 0.35;
                a.heading += Math.Sin(t * 0.3 + a.x) * dt * 0.3;
                keepIn(a, dt);
                a.x += Math.Sin(a.heading) * speed * dt;
                a.z += Math.Cos(a.heading) * speed * dt;
                double f = floor(a.x, a.z);
                double want = f + (fleeing ? 1.4 : 0.03) + Math.Sin(t * 0.9 + a.z) * (fleeing ? 0.08 : 0.02);
                a.y += (want - a.y) * Math.Min(1, dt * 2.2);
                root.position.set(a.x, a.y, a.z);
                root.rotation.y = a.heading;
                // the mantle swells and sinks as it breathes. When fleeing it jets off mantle first: the whole animal tips
                // over until the mantle points the way it goes, and the arms trail behind in a bundle
                double pulse = 1 + Math.Sin(t * (fleeing ? 7 : 1.3)) * (fleeing ? 0.07 : 0.035);
                mantle.scale.set(pulse, 1 / pulse, pulse);
                spread += ((fleeing ? 0 : 1) - spread) * Math.Min(1, dt * 4);
                model.rotation.x = 1.7 * (1 - spread) + Math.Sin(t * 1.1) * 0.03 * spread;
                foreach (var arm in arms)
                {
                    // calm: the arms fan out round the body and a slow wave runs out along each; fleeing: they hang
                    // together under the head, laid out straight and rippling
                    for (int k = 0; k < ARM_BONES; k++)
                    {
                        double calm = Math.Sin(t * 1.2 + arm.ph + k * 1.1) * 0.08 * (0.6 + 0.25 * k);
                        double away = ARM_STRAIGHT[k] * 0.85 + Math.Sin(t * 7 + arm.ph - k * 0.9) * 0.07;
                        double rx = away + (calm - away) * spread;
                        double ry = Math.Sin(t * 0.8 + arm.ph * 1.7 + k * 0.8) * 0.11 * spread;
                        if (k == 0) arm.b[0].rotation.set(rx - 0.05 * spread + 1.25 * (1 - spread), arm.ang + ry, 0, "YXZ");
                        else arm.b[k].rotation.set(rx, ry, 0);
                    }
                }
                a.pts[0].set(a.x, a.y + 0.6, a.z);
                a.pts[1].set(a.x, a.y + 0.15, a.z);
            },
        };
        return a;
    }

    // ---------------------------------------------------------------- seahorse
    //
    // One skinned shape over nine bones: the trunk (0), the neck (1) and the head (2) above it, and six down the tail
    // (3..8), which curls and uncurls a little. It stands upright, facing +z; its fins are their own pieces, so they flutter.

    private const int SH_TRUNK = 0, SH_NECK = 1, SH_HEAD = 2, SH_TAIL = 3, SH_RINGS = 59;
    /// <summary>where along the body each bone turns</summary>
    private static readonly double[] SH_AT = { 0.30, 0.14, 0.03, 0.42, 0.51, 0.60, 0.69, 0.78, 0.87 };

    /// <summary>The middle of the body from under the head down to the tip of the tail, which curls forward.</summary>
    private static THREE.CatmullRomCurve3 seahorseCurve() => new THREE.CatmullRomCurve3(new (double y, double z)[]
    {
        (0.50, 0.03), (0.43, -0.03), (0.34, -0.035), (0.24, 0.0), (0.13, 0.0), (0.03, -0.04), (-0.07, -0.085), (-0.17, -0.09),
        (-0.245, -0.04), (-0.25, 0.04), (-0.19, 0.09), (-0.12, 0.075), (-0.105, 0.025), (-0.135, 0.0),
    }.Select(p => new THREE.Vector3(0, p.y, p.z)).ToList());

    private class SeahorseLook
    {
        public THREE.BufferGeometry body, dorsal;
        public THREE.BufferGeometry[] pectoral;
    }

    private static readonly Dictionary<int, SeahorseLook> seahorseLooks = new Dictionary<int, SeahorseLook>();
    private static readonly THREE.MeshStandardMaterial finMat = new THREE.MeshStandardMaterial { vertexColors = true, transparent = true, opacity = 0.8, side = THREE.Side.DoubleSide, roughness = 0.4 };

    private static SeahorseLook seahorseLook(int top)
    {
        var cTop = new THREE.Color(top);
        var cPale = cTop.clone().lerp(new THREE.Color(0xfff4cc), 0.65);
        int ridgeHex = cTop.clone().multiplyScalar(0.7).getHex();
        var curve = seahorseCurve();
        var pts = curve.getPoints(SH_RINGS);
        var side = new THREE.Vector3(1, 0, 0);
        var R = SeaModels.profile(new[] { (0.0, 0.034), (0.08, 0.04), (0.2, 0.058), (0.3, 0.066), (0.4, 0.05), (0.5, 0.037), (0.65, 0.026), (0.8, 0.018), (1.0, 0.007) });
        double belly(double t) => Math.Max(0, 1 - Math.Pow((t - 0.27) / 0.16, 2));
        bool ridge(double t) => (int)Math.Round(t * SH_RINGS) % 3 == 0;
        var own = SeaModels.owners(new[] { 0.03, 0.14, 0.42, 0.51, 0.60, 0.69, 0.78, 0.87 },
            new[] { SH_HEAD, SH_NECK, SH_TRUNK, SH_TAIL, SH_TAIL + 1, SH_TAIL + 2, SH_TAIL + 3, SH_TAIL + 4, SH_TAIL + 5 });
        // the body: ringed with bony ridges, squarish across, the belly swelling forward and paler
        var parts = new List<THREE.BufferGeometry>
        {
            SeaModels.loft(pts, side, 10,
                (t, phi) =>
                {
                    double r = R(t) * (ridge(t) ? 1.12 : 1), cx = Math.Cos(phi), sy = Math.Sin(phi);
                    return (Math.Sign(cx) * Math.Pow(Math.Abs(cx), 0.8) * r, sy * r * (sy < 0 ? 1 + 0.4 * belly(t) : 1));
                },
                (t, phi, c) =>
                {
                    int i = (int)Math.Round(t * SH_RINGS), j = (int)Math.Round(phi / (Math.PI * 2) * 10);
                    c.copy(cTop).lerp(cPale, 0.8 * SeaModels.smooth(0.2, -0.6, Math.Sin(phi)) * Math.Max(belly(t), 0.25));
                    if (ridge(t)) c.multiplyScalar(0.78);
                    if (hash(i, j) > 0.9) c.lerp(cPale, 0.75);
                }, own),
        };
        // a little spine on every ridge down the back
        for (int i = 3; i < SH_RINGS * 0.62; i += 3)
        {
            double t = (double)i / SH_RINGS;
            var T = new THREE.Vector3().subVectors(pts[i + 1], pts[i - 1]).normalize();
            var back = new THREE.Vector3().crossVectors(side, T).normalize();
            var (ba, bb, w) = own(t);
            parts.Add(on(spike(0.011, 0.03, pts[i].clone().addScaledVector(back, R(t) * 1.02), back), ridgeHex, w < 0.5 ? ba : bb));
        }
        // the head: a skull, a long snout held low with the mouth at its tip, a little crown, and an eye each side
        var skull = new THREE.SphereGeometry(0.06, 12, 9);
        skull.scale(0.9, 1, 1.1);
        skull.translate(0, 0.545, 0.05);
        parts.Add(on(skull, top, SH_HEAD));
        var nose = new THREE.Vector3(0, -0.305, 0.952);
        var snout = new THREE.CylinderGeometry(0.014, 0.022, 0.17, 8);
        snout.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(Y_AXIS, nose));
        snout.translate(0, 0.505, 0.174);
        parts.Add(on(snout, cTop.clone().lerp(cPale, 0.3).getHex(), SH_HEAD));
        var mouth = new THREE.SphereGeometry(0.019, 8, 6);
        mouth.translate(0, 0.479, 0.255);
        parts.Add(on(mouth, ridgeHex, SH_HEAD));
        for (int k = -1; k <= 2; k++)
            parts.Add(on(spike(0.012, 0.045 - Math.Abs(k - 0.5) * 0.008, new THREE.Vector3(0, 0.595, 0.045 - k * 0.022), new THREE.Vector3(0, 1, -0.25 - k * 0.3)), ridgeHex, SH_HEAD));
        foreach (var sx in new[] { -1, 1 })
        {
            var ring = new THREE.SphereGeometry(0.023, 8, 6);
            ring.scale(0.45, 1, 1);
            ring.translate(sx * 0.05, 0.552, 0.078);
            parts.Add(on(ring, 0xffe9a0, SH_HEAD));
            var pupil = new THREE.SphereGeometry(0.015, 8, 6);
            pupil.scale(0.5, 1, 1);
            pupil.translate(sx * 0.058, 0.552, 0.08);
            parts.Add(on(pupil, 0x101418, SH_HEAD));
            var glint = new THREE.SphereGeometry(0.005, 5, 4);
            glint.translate(sx * 0.065, 0.559, 0.086);
            parts.Add(on(glint, 0xffffff, SH_HEAD));
        }
        // the fins: a fan on the back and a small one behind each cheek
        var look = new SeahorseLook
        {
            body = THREE.BufferGeometryUtils.mergeGeometries(parts, false),
            dorsal = FishModels.fan(8, 1.0, 0.03, f => 0.09 * (1 - 0.2 * f * f), 0, cTop, cPale, null),
            pectoral = new THREE.BufferGeometry[2],
        };
        for (int s = 0; s < 2; s++)
        {
            var pec = FishModels.fan(5, 0.8, 0.012, f => 0.05 * (1 - 0.2 * f * f), 0, cTop, cPale, null);
            pec.rotateY(-(s == 0 ? -1 : 1) * 1.1);
            look.pectoral[s] = pec;
        }
        return look;
    }

    private Animal seahorse()
    {
        int top = new[] { 0xf2b630, 0xf08a3a, 0xe8607a }[(int)Math.Floor(JS.Random() * 3)];
        SeahorseLook look;
        lock (buildLock)
        {
            if (!seahorseLooks.TryGetValue(top, out look)) seahorseLooks[top] = look = seahorseLook(top);
        }
        var curve = seahorseCurve();
        // the trunk; the neck on it and the head on the neck; the tail's bones, each on the one before
        var rest = new List<(THREE.Vector3 at, int parent)>();
        for (int k = 0; k < SH_AT.Length; k++) rest.Add((curve.getPoint(SH_AT[k]), k == 0 ? -1 : k == SH_TAIL ? SH_TRUNK : k - 1));
        var bones = SeaModels.bones(rest);
        var model = skinned(look.body, bones, bones[SH_TRUNK]);
        var fin = new THREE.Mesh(look.dorsal, finMat);
        fin.position.set(0, 0.205 - rest[SH_TRUNK].at.y, -0.062 - rest[SH_TRUNK].at.z);
        bones[SH_TRUNK].add(fin);
        var pecs = new THREE.Mesh[2];
        for (int s = 0; s < 2; s++)
        {
            pecs[s] = new THREE.Mesh(look.pectoral[s], finMat);
            pecs[s].position.set((s == 0 ? -1 : 1) * 0.05 - rest[SH_HEAD].at.x, 0.515 - rest[SH_HEAD].at.y, 0.02 - rest[SH_HEAD].at.z);
            bones[SH_HEAD].add(pecs[s]);
        }
        model.scale.setScalar(rnd(0.8, 1.15));
        var root = new THREE.Group();
        root.add(model);
        double ph = JS.Random() * 6;
        Animal a = null;
        a = new Animal
        {
            kind = "seahorse", gone = 50, alive = true, respawn = 0, root = root,
            pts = new List<THREE.Vector3> { new THREE.Vector3() }, x = 0, y = 0, z = 0, heading = 0,
            place = () => spot(a, new double[] { 0.8, 3.2 }),
            tick = (dt, t, cam) =>
            {
                bool fleeing = flee(a, cam, dt, 2.2);
                double speed = fleeing ? 0.9 : 0.18;
                a.heading += Math.Sin(t * 0.4 + a.z) * dt * 0.4;
                keepIn(a, dt);
                a.x += Math.Sin(a.heading) * speed * dt;
                a.z += Math.Cos(a.heading) * speed * dt;
                double f = floor(a.x, a.z);
                a.y = Math.Min(-1.2, Math.Max(f + 0.6, a.y + Math.Sin(t * 0.8 + a.x) * dt * 0.1));
                root.position.set(a.x, a.y + Math.Sin(t * 1.4 + a.z) * 0.06, a.z);
                root.rotation.y = a.heading;
                model.rotation.x = -0.1 + Math.Sin(t * 1.1 + a.x) * 0.06;
                // it nods, and its tail curls and uncurls a little; the fins whirr
                bones[SH_NECK].rotation.x = Math.Sin(t * 0.7 + ph) * 0.07;
                bones[SH_HEAD].rotation.x = Math.Sin(t * 0.9 + ph * 1.3) * 0.09;
                for (int k = SH_TAIL; k < bones.Length; k++) bones[k].rotation.x = Math.Sin(t * 0.6 + ph - (k - SH_TAIL) * 0.5) * 0.05 * (1 + (k - SH_TAIL) * 0.5);
                fin.rotation.y = Math.Sin(t * 26 + ph) * 0.24;
                pecs[0].rotation.y = Math.Sin(t * 30 + ph) * 0.3;
                pecs[1].rotation.y = -pecs[0].rotation.y;
                a.pts[0].set(a.x, a.y + 0.25, a.z);
            },
        };
        return a;
    }

    // ---------------------------------------------------------------- sea snake
    //
    // A banded sea krait: one skinned shape over sixteen bones down its length, the head at the front (+z) and a tail
    // flattened into a paddle. A wave runs down it as it swims.

    private const int SN_BONES = 16, SN_RINGS = 112;
    private const double SN_LEN = 2.8, SN_NOSE = 0.1;
    private static THREE.BufferGeometry snakeGeo, tongueGeo;

    private static THREE.BufferGeometry snakeGeometry()
    {
        var pale = new THREE.Color(0xcfe0d8);
        var dark = new THREE.Color(0x1c3238);
        var belly = new THREE.Color(0xefe6b4);
        var snout = new THREE.Color(0xe6c648);
        var path = new List<THREE.Vector3>();
        for (int i = 0; i <= SN_RINGS; i++) path.Add(new THREE.Vector3(0, 0, SN_NOSE - SN_LEN * i / SN_RINGS));
        // half the width and half the height along it: a head a little wider than the neck, a long even body, and a tail
        // that thins from side to side and deepens into a paddle
        var RX = SeaModels.profile(new[] { (0.0, 0.0), (0.012, 0.045), (0.035, 0.072), (0.06, 0.06), (0.09, 0.056), (0.2, 0.068), (0.6, 0.066), (0.84, 0.04), (0.9, 0.02), (0.97, 0.012), (1.0, 0.002) });
        var RY = SeaModels.profile(new[] { (0.0, 0.0), (0.012, 0.03), (0.035, 0.048), (0.06, 0.046), (0.09, 0.05), (0.2, 0.064), (0.6, 0.062), (0.84, 0.045), (0.9, 0.07), (0.96, 0.075), (0.99, 0.045), (1.0, 0.003) });
        var bounds = new double[SN_BONES - 1];
        var owner = new int[SN_BONES];
        for (int k = 0; k < SN_BONES; k++)
        {
            owner[k] = k;
            if (k > 0) bounds[k - 1] = (SN_NOSE + k * SN_LEN / SN_BONES) / SN_LEN;
        }
        var parts = new List<THREE.BufferGeometry>
        {
            SeaModels.loft(path, new THREE.Vector3(1, 0, 0), 10, (t, phi) => (Math.Cos(phi) * RX(t), Math.Sin(phi) * RY(t)),
                (t, phi, c) =>
                {
                    double sy = Math.Sin(phi);
                    // dark and pale bands all down it, paler underneath; a dark head with a yellow snout and lip
                    bool band = t < 0.05 || (int)Math.Floor((t * SN_LEN + 0.02) / 0.1) % 2 == 1;
                    c.copy(band ? dark : pale);
                    c.lerp(belly, (band ? 0.3 : 0.8) * SeaModels.smooth(-0.2, -0.75, sy));
                    if (t < 0.018) c.copy(snout);
                    else if (t < 0.05 && sy < 0.15) c.lerp(snout, 0.85);
                }, SeaModels.owners(bounds, owner)),
        };
        foreach (var sx in new[] { -1, 1 })
        {
            const double te = 0.032;
            double ez = SN_NOSE - SN_LEN * te, ex = RX(te) * 0.84, ey = RY(te) * 0.5;
            var eye = new THREE.SphereGeometry(0.014, 8, 6);
            eye.translate(sx * ex, ey, ez);
            parts.Add(on(eye, 0x0c0f12, 0));
            var glint = new THREE.SphereGeometry(0.0045, 5, 4);
            glint.translate(sx * (ex + 0.009), ey + 0.007, ez + 0.006);
            parts.Add(on(glint, 0xffffff, 0));
        }
        return THREE.BufferGeometryUtils.mergeGeometries(parts, false);
    }

    /// <summary>The forked tongue, reaching along +z from the origin.</summary>
    private static THREE.BufferGeometry tongueGeometry()
    {
        var parts = new List<THREE.BufferGeometry>();
        var stem = new THREE.CylinderGeometry(0.004, 0.005, 0.07, 5);
        stem.rotateX(Math.PI / 2);
        stem.translate(0, 0, 0.035);
        parts.Add(solid(stem, 0x7a1c2a));
        foreach (var sx in new[] { -1, 1 })
            parts.Add(solid(spike(0.004, 0.04, new THREE.Vector3(0, 0, 0.068), new THREE.Vector3(sx * 0.4, 0, 1)), 0x7a1c2a));
        return THREE.BufferGeometryUtils.mergeGeometries(parts, false);
    }

    private Animal snake()
    {
        lock (buildLock)
        {
            snakeGeo ??= snakeGeometry();
            tongueGeo ??= tongueGeometry();
        }
        const double seg = SN_LEN / SN_BONES;
        var rest = new List<(THREE.Vector3 at, int parent)>();
        for (int k = 0; k < SN_BONES; k++) rest.Add((new THREE.Vector3(0, 0, -k * seg), k - 1));
        var bones = SeaModels.bones(rest);
        var root = new THREE.Group();
        root.add(skinned(snakeGeo, bones, bones[0]));
        var tongue = new THREE.Mesh(tongueGeo, vcol);
        tongue.position.set(0, -0.006, SN_NOSE - 0.012);
        bones[0].add(tongue);
        double ph = JS.Random() * 6;
        Animal a = null;
        a = new Animal
        {
            kind = "snake", gone = 60, alive = true, respawn = 0, root = root,
            pts = new List<THREE.Vector3> { new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3() }, x = 0, y = 0, z = 0, heading = 0,
            place = () => spot(a, new double[] { 0.5, 3.5 }),
            tick = (dt, t, cam) =>
            {
                bool fleeing = flee(a, cam, dt, 3.5);
                double speed = fleeing ? 2.6 : 0.8;
                a.heading += Math.Sin(t * 0.35 + a.x * 0.3) * dt * 0.5;
                keepIn(a, dt);
                a.x += Math.Sin(a.heading) * speed * dt;
                a.z += Math.Cos(a.heading) * speed * dt;
                double f = floor(a.x, a.z);
                a.y = Math.Min(-1.2, Math.Max(f + 0.4, a.y + Math.Sin(t * 0.5 + a.z * 0.2) * dt * 0.4));
                root.position.set(a.x, a.y, a.z);
                root.rotation.y = a.heading;
                // a wave runs down the body, wider toward the tail: `side(s)` is how far the body is off its line, `s`
                // metres back from the head, and each bone turns to follow it
                double w = t * (fleeing ? 9 : 4.5) + ph;
                double side(double s) => Math.Sin(w - s * 3.85) * 0.11 * (0.4 + s / SN_LEN);
                double lastYaw = 0;
                for (int k = 0; k < SN_BONES; k++)
                {
                    double yaw = -Math.Atan2(side((k + 1) * seg) - side(k * seg), seg);
                    bones[k].rotation.set(Math.Sin(t * 2 + k * 0.6) * 0.012, yaw - lastYaw, 0);
                    lastYaw = yaw;
                }
                bones[0].position.set(side(0), Math.Sin(t * 2 + ph) * 0.02, 0);
                // the tongue flicks out now and then
                double flick = Math.Pow(Math.Max(0, Math.Sin(t * 1.7 + ph)), 10) * (0.6 + 0.4 * Math.Sin(t * 31));
                tongue.visible = flick > 0.05;
                tongue.scale.set(1, 1, Math.Max(0.05, flick));
                toWorld(a, side(0), 0, 0, a.pts[0]);
                toWorld(a, side(SN_LEN / 2), 0, -SN_LEN / 2, a.pts[1]);
                toWorld(a, side(SN_LEN), 0, -SN_LEN, a.pts[2]);
            },
        };
        return a;
    }

    // ---------------------------------------------------------------- sea turtle
    //
    // A green turtle, facing +z: a domed shell of plates (five down the middle, four each side, a rim of small ones) over a
    // pale under-shell; a scaled head on a neck that turns; long front flippers that beat like wings and short hind ones.

    private class TurtleLook
    {
        public THREE.BufferGeometry shell, head;
        public THREE.BufferGeometry[] front = new THREE.BufferGeometry[2], hind = new THREE.BufferGeometry[2];
    }

    private static TurtleLook turtleLook;
    private static readonly THREE.Vector3 TURTLE_NECK = new THREE.Vector3(0, -0.03, 0.42);

    /// <summary>A point of the shell for a point of the unit disc (`a` across, `b` toward the head): the upper shell, or the under one.</summary>
    private static THREE.Vector3 shellAt(double a, double b, double lift = 0, bool under = false)
    {
        double r = Math.Min(1, JS.Hypot(a, b)), th = Math.Atan2(a, b);
        double ox = Math.Sin(th) * 0.5 * (1 + 0.12 * Math.Cos(th));
        double oz = Math.Cos(th) * (Math.Cos(th) > 0 ? 0.6 : 0.68);
        double y = under ? -0.07 * (1 - r * r) : 0.2 * (1 - Math.Pow(r, 2.6));
        return new THREE.Vector3(ox * r, y + lift, oz * r);
    }

    /// <summary>The whole upper or under shell, plain: what shows in the seams between the plates.</summary>
    private static THREE.BufferGeometry shellDome(bool under, THREE.Color c)
    {
        const int RINGS = 10, AROUND = 36;
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        for (int i = 0; i <= RINGS; i++)
        {
            for (int j = 0; j < AROUND; j++)
            {
                double r = (double)i / RINGS, th = (double)j / AROUND * Math.PI * 2;
                var p = shellAt(Math.Sin(th) * r, Math.Cos(th) * r, 0, under);
                pos.Add(p.x); pos.Add(p.y); pos.Add(p.z);
                col.Add(c.r); col.Add(c.g); col.Add(c.b);
                if (i == RINGS) continue;
                int a = i * AROUND + j, b = i * AROUND + (j + 1) % AROUND;
                if (under) idx.AddRange(new[] { a, b, a + AROUND, b, b + AROUND, a + AROUND });
                else idx.AddRange(new[] { a, a + AROUND, b, b, a + AROUND, b + AROUND });
            }
        }
        return SeaModels.mesh(pos, col, idx);
    }

    /// <summary>
    /// One plate of the shell from its outline on the unit disc: drawn in a little from its neighbours, raised in the middle
    /// and lighter there, darker toward its edge.
    /// </summary>
    private static THREE.BufferGeometry plate(IList<(double a, double b)> poly, THREE.Color centre, THREE.Color edge, double shrink = 0.93)
    {
        double ca = poly.Average(p => p.a), cb = poly.Average(p => p.b);
        var ring = new List<(double a, double b)>();
        for (int i = 0; i < poly.Count; i++)
        {
            var p = poly[i];
            var q = poly[(i + 1) % poly.Count];
            ring.Add(p);
            ring.Add(((p.a + q.a) / 2, (p.b + q.b) / 2));
        }
        var pos = new List<double>();
        var col = new List<double>();
        var idx = new List<int>();
        var c = new THREE.Color();
        void add(THREE.Vector3 p, double mix)
        {
            pos.Add(p.x); pos.Add(p.y); pos.Add(p.z);
            c.copy(centre).lerp(edge, mix);
            col.Add(c.r); col.Add(c.g); col.Add(c.b);
        }
        add(shellAt(ca, cb, 0.016), 0);
        foreach (var (k, lift, mix) in new[] { (0.55, 0.016, 0.3), (shrink, 0.002, 1.0) })
            foreach (var p in ring) add(shellAt(ca + (p.a - ca) * k, cb + (p.b - cb) * k, lift), mix);
        int n = ring.Count;
        // the outline may run either way round: the plate faces up whichever it is
        var p0 = ring[0];
        var p1 = ring[1];
        bool flip = (p0.b - cb) * (p1.a - ca) - (p0.a - ca) * (p1.b - cb) < 0;
        void tri(int i0, int i1, int i2)
        {
            idx.Add(i0);
            idx.Add(flip ? i2 : i1);
            idx.Add(flip ? i1 : i2);
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            tri(0, 1 + i, 1 + j);
            tri(1 + i, 1 + n + i, 1 + n + j);
            tri(1 + i, 1 + n + j, 1 + j);
        }
        return SeaModels.mesh(pos, col, idx);
    }

    /// <summary>
    /// A flipper lying out to one side from the origin (`side` -1 or 1), its leading edge toward the head: thick at the
    /// shoulder and thin at the tip, dark and scaled above, pale below. `back` swings it round toward the tail.
    /// </summary>
    private static THREE.BufferGeometry flipper(double span, double lead, double trail, double sweep, double thick, int side, double back)
    {
        const int NC = 6;
        var g = SeaModels.fin(span, -lead, trail, sweep, thick, 1.5, 0.6, 10, NC);
        g.rotateY(Math.PI);
        g.rotateZ(-side * Math.PI / 2);
        if (back != 0) g.rotateY(side * back);
        SeaModels.countershade(g, 0x7c9450, 0xdcd6a6, -0.1, 0.5);
        // scales: dark patches with the paler skin showing between them, on the upper side
        var col = g.attributes.color;
        var nrm = g.attributes.normal;
        var c = new THREE.Color();
        var patch = new THREE.Color(0x35502a);
        for (int v = 0; v < col.count; v++)
        {
            if (nrm.getY(v) < 0.2) continue;
            int i = v / (NC * 2), k = v % (NC * 2);
            if (i % 2 != 0 || k % 2 != 0) continue;
            c.setRGB(col.getX(v), col.getY(v), col.getZ(v)).lerp(patch, 0.8);
            col.setXYZ(v, c.r, c.g, c.b);
        }
        return g;
    }

    private static TurtleLook buildTurtle()
    {
        var look = new TurtleLook();
        var seam = new THREE.Color(0x8f9858);
        var plateMid = new THREE.Color(0x7d9a4a);
        var plateEdge = new THREE.Color(0x3c5628);
        var amber = new THREE.Color(0x9a7a3a);
        var parts = new List<THREE.BufferGeometry> { shellDome(false, seam), shellDome(true, new THREE.Color(0xe8dfb0)) };
        // five plates down the middle
        for (int k = 0; k < 5; k++)
        {
            double b = 0.6 - k * 0.3;
            parts.Add(plate(new[] { (0.14, b + 0.15), (0.25, b), (0.14, b - 0.15), (-0.14, b - 0.15), (-0.25, b), (-0.14, b + 0.15) },
                plateMid.clone().lerp(amber, k % 2 == 0 ? 0.25 : 0.05), plateEdge));
        }
        // four each side, out to the rim; the first and the last reach round the ends of the middle row
        const double RIM = 0.8;
        double X(double b) => Math.Sqrt(Math.Max(0, RIM * RIM - b * b));
        foreach (var sx in new[] { -1, 1 })
        {
            for (int m = 0; m < 4; m++)
            {
                double bt = 0.6 - m * 0.3, bb = bt - 0.3, bm = bt - 0.15;
                var poly = new List<(double a, double b)>();
                if (m == 0) poly.Add((0.14, 0.75));
                poly.Add((0.25, bt));
                poly.Add((0.14, bm));
                poly.Add((0.25, bb));
                if (m == 3)
                {
                    poly.Add((0.14, -0.75));
                    poly.Add((X(-0.75), -0.75));
                }
                poly.Add((X(bb), bb));
                poly.Add((X(bm), bm));
                poly.Add((X(bt), bt));
                if (m == 0) poly.Add((X(0.75), 0.75));
                parts.Add(plate(poly.Select(p => (p.a * sx, p.b)).ToList(), plateMid.clone().lerp(amber, m % 2 == 0 ? 0.05 : 0.25), plateEdge));
            }
        }
        // the small plates of the rim
        const int MARGIN = 22;
        for (int m = 0; m < MARGIN; m++)
        {
            double t0 = (m + 0.06) / MARGIN * Math.PI * 2, t1 = (m + 0.94) / MARGIN * Math.PI * 2, tm = (t0 + t1) / 2;
            parts.Add(plate(new[]
            {
                (Math.Sin(t0) * 0.85, Math.Cos(t0) * 0.85), (Math.Sin(tm) * 0.85, Math.Cos(tm) * 0.85), (Math.Sin(t1) * 0.85, Math.Cos(t1) * 0.85),
                (Math.Sin(t1) * 0.99, Math.Cos(t1) * 0.99), (Math.Sin(tm) * 0.99, Math.Cos(tm) * 0.99), (Math.Sin(t0) * 0.99, Math.Cos(t0) * 0.99),
            }, plateMid.clone().lerp(plateEdge, 0.35), plateEdge, 0.94));
        }
        // a short tail
        var tail = new THREE.ConeGeometry(0.05, 0.22, 6);
        tail.rotateX(-Math.PI / 2);
        tail.translate(0, -0.03, -0.72);
        parts.Add(solid(tail, 0x55703a));
        look.shell = THREE.BufferGeometryUtils.mergeGeometries(parts, false);

        // the head and neck, in the neck's own space (the neck leaves the shell at the origin): scaled on top, pale under
        // the chin, a horny beak, and a dark eye under a lid each side
        const int HR = 16, HA = 14;
        var headPath = new THREE.CatmullRomCurve3(new[] { new THREE.Vector3(0, 0, 0), new THREE.Vector3(0, 0.01, 0.2), new THREE.Vector3(0, 0.03, 0.4), new THREE.Vector3(0, 0.02, 0.56) }).getPoints(HR);
        var RX = SeaModels.profile(new[] { (0.0, 0.09), (0.3, 0.085), (0.62, 0.112), (0.82, 0.095), (0.94, 0.06), (1.0, 0.012) });
        var RY = SeaModels.profile(new[] { (0.0, 0.08), (0.3, 0.075), (0.62, 0.1), (0.82, 0.085), (0.94, 0.05), (1.0, 0.01) });
        var skinTop = new THREE.Color(0x4f6a34);
        var skinSeam = new THREE.Color(0xc9cf96);
        var chin = new THREE.Color(0xe8e0b4);
        var horn = new THREE.Color(0x7a7440);
        var hp = new List<THREE.BufferGeometry>
        {
            SeaModels.loft(headPath, new THREE.Vector3(-1, 0, 0), HA, (t, phi) => (Math.Cos(phi) * RX(t), Math.Sin(phi) * RY(t)),
                (t, phi, c) =>
                {
                    int i = (int)Math.Round(t * HR), j = (int)Math.Round(phi / (Math.PI * 2) * HA);
                    c.copy(skinTop);
                    if (i % 3 == 0 || j % 3 == 0) c.lerp(skinSeam, 0.55);
                    c.lerp(chin, SeaModels.smooth(0.0, -0.5, Math.Sin(phi)));
                    c.lerp(horn, SeaModels.smooth(0.86, 0.95, t));
                }),
        };
        foreach (var sx in new[] { -1, 1 })
        {
            var eye = new THREE.SphereGeometry(0.026, 10, 7);
            eye.translate(sx * 0.093, 0.05, 0.37);
            hp.Add(solid(eye, 0x0d1012));
            var lid = new THREE.SphereGeometry(0.031, 10, 4, 0, Math.PI * 2, 0, Math.PI * 0.45);
            lid.translate(sx * 0.091, 0.05, 0.37);
            hp.Add(solid(lid, 0x3f5628));
            var glint = new THREE.SphereGeometry(0.007, 5, 4);
            glint.translate(sx * 0.112, 0.06, 0.385);
            hp.Add(solid(glint, 0xffffff));
        }
        look.head = THREE.BufferGeometryUtils.mergeGeometries(hp, false);
        for (int s = 0; s < 2; s++)
        {
            int side = s == 0 ? -1 : 1;
            look.front[s] = flipper(0.66, 0.12, 0.11, 0.4, 0.055, side, 0);
            look.hind[s] = flipper(0.32, 0.1, 0.08, 0.2, 0.045, side, 0.9);
        }
        return look;
    }

    /// <summary>Gentle and slow.</summary>
    private Animal turtle()
    {
        lock (buildLock) turtleLook ??= buildTurtle();
        var look = turtleLook;
        var body = new THREE.Mesh(look.shell, vcol);
        var head = new THREE.Mesh(look.head, vcol);
        head.position.copy(TURTLE_NECK);
        body.add(head);
        // the flippers are separate, so they can beat
        var flippers = new List<(THREE.Mesh m, int side, bool front)>();
        for (int s = 0; s < 2; s++)
        {
            int side = s == 0 ? -1 : 1;
            foreach (var front in new[] { true, false })
            {
                var m = new THREE.Mesh(front ? look.front[s] : look.hind[s], vcol);
                m.position.set(side * (front ? 0.34 : 0.27), -0.03, front ? 0.3 : -0.47);
                flippers.Add((m, side, front));
                body.add(m);
            }
        }
        var model = new THREE.Group();
        model.add(body);
        model.scale.setScalar(rnd(1.0, 1.5));
        var root = new THREE.Group();
        root.add(model);
        double ph = JS.Random() * 6;
        Animal a = null;
        a = new Animal
        {
            kind = "turtle", gone = 1, alive = true, respawn = 0, root = root,
            pts = new List<THREE.Vector3>(), x = 0, y = 0, z = 0, heading = 0,
            place = () => spot(a, new double[] { 2.2, 6 }),
            tick = (dt, t, _cam) =>
            {
                a.heading += Math.Sin(t * 0.18 + a.x * 0.1) * dt * 0.25;
                keepIn(a, dt);
                const double speed = 0.75;
                a.x += Math.Sin(a.heading) * speed * dt;
                a.z += Math.Cos(a.heading) * speed * dt;
                double f = floor(a.x, a.z);
                a.y = Math.Min(-2.2, Math.Max(f + 1.4, a.y + Math.Sin(t * 0.25 + a.z * 0.1) * dt * 0.4));
                root.position.set(a.x, a.y + Math.Sin(t * 0.8 + a.z) * 0.08, a.z);
                root.rotation.y = a.heading;
                model.rotation.z = Math.Sin(t * 0.8) * 0.05;
                model.rotation.x = Math.Sin(t * 0.5 + a.x) * 0.04;
                // it looks about as it goes
                head.rotation.set(Math.Sin(t * 0.5 + ph) * 0.07, Math.Sin(t * 0.33 + ph * 2) * 0.2, 0);
                foreach (var fl in flippers)
                {
                    // the front flippers beat like wings, turning their leading edge down on the way down; the hind ones steer
                    double beat = t * 1.5 + ph;
                    if (fl.front) fl.m.rotation.set(Math.Cos(beat) * 0.28, fl.side * -0.12, fl.side * (0.04 + Math.Sin(beat) * 0.4));
                    else fl.m.rotation.set(0, fl.side * Math.Sin(beat * 0.5 + 1.2) * 0.2, fl.side * Math.Sin(beat + 1.2) * 0.14);
                }
            },
        };
        return a;
    }

    // ---------------------------------------------------------------- crab
    //
    // The reef's crab is the beach's (see Ecology: one skinned shape over 25 bones, legs that step, claws that open, eyes
    // on stalks) in the reef's colours: it walks sideways, nibbles as it stands, and raises its claws at a diver.

    private static readonly int[][] REEF_CRAB_COLOURS =
    {
        new[] { 0xd4552e, 0xf08a5a, 0xb8421f }, new[] { 0xc2452c, 0xe0703a, 0x9e2c20 }, new[] { 0x7a58b4, 0xb49ae0, 0x5a3f8c }, new[] { 0x3f86b8, 0x8cc6e6, 0x2a6694 },
    };
    private static THREE.BufferGeometry[] reefCrabs;

    private Animal crab()
    {
        lock (buildLock) reefCrabs ??= REEF_CRAB_COLOURS.Select(c => Ecology.crabGeometry(c[0], c[1], c[2])).ToArray();
        // mostly the red ones; now and then a violet or a blue one
        double pick = JS.Random();
        var geo = reefCrabs[pick < 0.4 ? 0 : pick < 0.72 ? 1 : pick < 0.86 ? 2 : 3];
        var B = SeaModels.bones(Ecology.CRAB_BONES);
        var rest = Ecology.CRAB_BONES;
        var root = new THREE.Group();
        root.add(skinned(geo, B, B[Ecology.BODY]));
        double size = rnd(0.8, 1.25) * 1.25;
        root.scale.setScalar(size);
        int dir = 1;
        double pause = 0, gait = JS.Random() * 6, walk = 0, threat = 0, ph = JS.Random() * 6;
        Animal a = null;
        a = new Animal
        {
            kind = "crab", gone = 35, alive = true, respawn = 0, root = root,
            pts = new List<THREE.Vector3> { new THREE.Vector3() }, x = 0, y = 0, z = 0, heading = 0,
            place = () =>
            {
                spot(a, new double[] { 0, 0 });
                a.y = floor(a.x, a.z);
            },
            tick = (dt, t, cam) =>
            {
                bool fleeing = flee(a, cam, dt, 2.6);
                pause -= dt;
                if (pause <= 0 && !fleeing && JS.Random() < dt * 0.6)
                {
                    pause = rnd(0.6, 2.2);
                    dir = JS.Random() < 0.5 ? -1 : 1;
                    a.heading += rnd(-0.6, 0.6);
                }
                keepIn(a, dt);
                double speed = fleeing ? 1.9 : pause > 0 ? 0.55 : 0;
                // a crab walks sideways
                double sx = Math.Cos(a.heading) * dir;
                double sz = -Math.Sin(a.heading) * dir;
                a.x += sx * speed * dt;
                a.z += sz * speed * dt;
                a.y = floor(a.x, a.z) + 0.01;
                root.position.set(a.x, a.y, a.z);
                root.rotation.y = a.heading;
                a.pts[0].set(a.x, a.y + 0.15, a.z);

                // the legs step in fours as it goes and settle when it stops; the body bobs and rocks with them
                walk += ((speed > 0 ? 1 : 0) - walk) * Math.Min(1, dt * 8);
                if (speed > 0) gait += dt * (6 + speed * 7) / size * dir;
                threat += ((JS.Hypot(cam.x - a.x, cam.z - a.z, cam.y - a.y) < 4 ? 1 : 0) - threat) * Math.Min(1, dt * 4);
                double bob = Math.Abs(Math.Sin(gait * 2)) * 0.007 * walk;
                B[Ecology.BODY].position.set(rest[Ecology.BODY].at.x, rest[Ecology.BODY].at.y + bob, rest[Ecology.BODY].at.z);
                B[Ecology.BODY].rotation.set(0, 0, Math.Sin(gait) * 0.04 * walk);
                foreach (var s in new[] { -1, 1 })
                {
                    for (int i = 0; i < 4; i++)
                    {
                        int h = Ecology.hipBone(s, i);
                        double lp = gait + ((i + (s > 0 ? 1 : 0)) % 2) * Math.PI + i * 0.25;
                        double lift = Math.Max(0, Math.Sin(lp)) * 0.5 * walk;
                        double sweep = Math.Cos(lp) * 0.28 * walk + Math.Sin(t * 0.7 + i + s) * 0.03 * (1 - walk);
                        B[h].rotation.set(0, sweep * -s, s * lift);
                        B[h + 1].rotation.set(0, 0, -s * lift * 0.7);
                    }
                    // the claws: held low and nibbling; up and open, ready to pinch, when a diver comes close
                    int cb = Ecology.clawBone(s);
                    double nib = (1 - threat) * Math.Max(0, Math.Sin(t * 1.6 + ph + s));
                    B[cb].rotation.set(-0.9 * threat + 0.12 * nib, s * 0.3 * threat, s * 0.7 * threat);
                    B[cb + 1].rotation.set(-0.3 * threat - 0.25 * nib, 0, 0);
                    B[cb + 2].rotation.set(-(threat > 0.3 ? 0.45 + 0.25 * Math.Sin(t * 9 + s) : 0.25 * nib), 0, 0);
                    // the eyes twitch on their stalks
                    int eb = Ecology.EYE + (s < 0 ? 0 : 1);
                    B[eb].rotation.set(Math.Sin(t * 3.1 + ph * 2 + s) > 0.96 ? -0.25 : 0, s * 0.15 * Math.Sin(t * 0.9 + ph), 0);
                }
            },
        };
        return a;
    }
}
