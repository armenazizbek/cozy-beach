using System;
using System.Collections.Generic;
using System.Linq;
using static Craft;

// Port of src/world/SeaTreasure.ts

public class Chest
{
    /// <summary>floating where it was left, in the player's hands (posed by the game), or stowed in its place on the boat</summary>
    public const int AFLOAT = 0, HELD = 1, ABOARD = 2;

    /// <summary>the chest as built (a description), realised once; its GameObjects are posed from the numbers below</summary>
    public THREE.Group group, lid, gold, buoy, rope;
    public UnityEngine.Transform groupT, lidT, goldT, buoyT, flagT, ropeT;
    /// <summary>where it floats, how it bobs and rolls, and how it drifts after the hull pushed it aside</summary>
    public double x, z, y, rx, ry, rz, vx, vz;
    /// <summary>its marker float: where it bobs, how it leans, and how its pennant swings</summary>
    public double bx, by, bz, brx, brz, flagRy;
    /// <summary>found: its gold has been counted (saved); it stays aboard from then on</summary>
    public bool taken;
    /// <summary>false until it has bobbed once: before that its GameObjects keep the pose they were built with</summary>
    public bool floated;
    public double phase;
    public int state = AFLOAT;
    /// <summary>its place on the boat (SeaTreasure.SLOTS), once it is aboard</summary>
    public int slot = -1;
    /// <summary>the pose the game gives it while it is held, and the one it has aboard: in the world</summary>
    public readonly THREE.Vector3 at = new THREE.Vector3();
    public readonly THREE.Quaternion turn = new THREE.Quaternion();
    /// <summary>
    /// While it is lifted out: how far its float has been pulled in on its line (0..1) toward `buoyTo`, and whether it has
    /// been brought aboard with it (then it is no longer shown).
    /// </summary>
    public double buoyPull;
    public readonly THREE.Vector3 buoyTo = new THREE.Vector3();
    public bool buoyIn;
    /// <summary>how far into opening it aboard (seconds; negative: not being opened), how far the lid is up, and how much gold is left in it</summary>
    public double openT = -1, lidUp, goldLeft = 1;
}

/// <summary>
/// Three sea chests adrift out at sea, each tied to a little marker float with a red pennant so it can be spotted from far
/// across the water. The boat's hull pushes them aside; to have one, stop beside it, stand up on the deck and lift it aboard
/// by hand (Game.Vehicles: the haul). Aboard, each has its own place in the cockpit, where it is opened for its gold and
/// stays as a keepsake.
/// </summary>
public class SeaTreasure
{
    public const double CHEST_REWARD = 175;

    /// <summary>how much larger than the dug-up chest of the treasure map (Finds.chest) these are</summary>
    public const double SCALE = 1.1;
    /// <summary>half the chest's length, half its depth and half its body's height, as built here</summary>
    public const double HALF_W = Finds.CHEST_W / 2 * SCALE, HALF_D = Finds.CHEST_D / 2 * SCALE, HALF_B = Finds.CHEST_B * SCALE;
    /// <summary>how far the lid swings back on its hinge when it is open</summary>
    public const double LID_OPEN = 1.85;
    /// <summary>how near the hull may come to a floating chest's middle before it is pushed aside</summary>
    private const double PUSH_R = 0.42;

    /// <summary>
    /// Where a hand goes to lift it: the middle of the palm against each end, a little up and toward its front (+z, the lock),
    /// in the chest's own space; ±x is the right and the left end.
    /// </summary>
    public static readonly THREE.Vector3 GRIP = new THREE.Vector3(HALF_W + 0.01, 0.08, 0.07);

    /// <summary>
    /// The places aboard, in the boat's own space: the middle of the chest's body and which way its front faces. Two stand on
    /// the cockpit floor by the sides, lengthwise, their fronts to the middle; the third sits on the stern bench, its front
    /// to the cockpit.
    /// </summary>
    public static readonly (double x, double y, double z, double yaw)[] SLOTS =
    {
        (-0.55, Boat.FLOOR_Y + HALF_B, 1.28, Math.PI / 2),
        (0.55, Boat.FLOOR_Y + HALF_B, 1.28, -Math.PI / 2),
        (0, 0.88 + HALF_B, 1.9, Math.PI),
    };

    /// <summary>Where the chests drift. All of them are out in open water, a boat ride from the beach.</summary>
    private static readonly double[][] SPOTS = { new double[] { -72, 92 }, new double[] { 58, 128 }, new double[] { 92, 66 } };

    /// <summary>The chests as built (a description); <see cref="Place"/> turns them into GameObjects.</summary>
    public readonly THREE.Group group = new THREE.Group();
    /// <summary>The chests' GameObjects under the world root, once placed; Pose moves them from the chests' numbers.</summary>
    private UnityEngine.Transform root;

    public UnityEngine.Transform Root => root;
    public readonly List<Chest> chests = new List<Chest>();
    private readonly ParticleSystem sparks = new ParticleSystem(160, 0.16, -0.3, true);
    private readonly THREE.Color gold = new THREE.Color(0xffd45a);
    private double sparkTimer;
    /// <summary>set by update when the hull has just shoved a chest aside</summary>
    public bool bumped;

    public SeaTreasure()
    {
        int i = 0;
        foreach (var s in SPOTS)
        {
            var c = new Chest { x = s[0], z = s[1], phase = JS.Random() * 6 };
            build(c, i++);
            group.add(c.group, c.buoy, c.rope);
            chests.Add(c);
        }
        group.add(sparks.points);
    }

    private static void build(Chest c, int seed)
    {
        // the chest dug up from the treasure map, level, its lid on a hinge and a heap of gold under it
        var g = new THREE.Group();
        var model = new THREE.Group();
        model.scale.set(SCALE, SCALE, SCALE);
        var lid = new THREE.Group();
        Finds.chest(model, lid);
        var heap = buildGold(seed);
        heap.position.set(0, Finds.CHEST_B, 0);
        model.add(heap);
        g.add(model);
        c.group = g;
        c.lid = lid;
        c.gold = heap;
        c.buoy = buildBuoy();
        // the line between them: one unit long, stretched and turned from end to end each frame
        var line = new THREE.CylinderGeometry(0.009, 0.009, 1, 5, 1, true);
        line.translate(0, 0.5, 0);
        c.rope = new THREE.Group();
        c.rope.add(new THREE.Mesh(line, new THREE.MeshStandardMaterial { color = 0xc9b48a, roughness = 0.95 }));
    }

    /// <summary>
    /// The gold inside, heaped above the body's rim so it shows the moment the lid lifts: a mound of coins with loose ones on
    /// top, a couple of jewels in it. Its foot is on the body's top (y 0), so squashing it toward 0 takes it away.
    /// </summary>
    internal static THREE.Group buildGold(int seed)
    {
        var g = new THREE.Group();
        var rand = Stones.rng(9001 + seed * 77);
        double hw = Finds.CHEST_W / 2 - 0.04, hd = Finds.CHEST_D / 2 - 0.035;
        THREE.Color goldAt(THREE.Vector3 p) => tarnish(0xf0c552, 0x8a5c18, p, 171 + seed, 0, 22, 0.5);
        var metal = new List<THREE.BufferGeometry>();
        // the mound, low at the walls and highest in the middle
        double height(double x, double z) => 0.075 * Math.Max(0, 1 - sq(x / hw) * 0.85 - sq(z / hd) * 0.9) + 0.004;
        var mound = sheet(16, 10, (u, v) =>
        {
            double x = lerp(-hw, hw, u), z = lerp(-hd, hd, v);
            return V(x, height(x, z), z);
        }, flip: true);
        metal.Add(paint(mound, (p, n) => goldAt(p).lerp(new THREE.Color(0x6e4612), smooth(0.55, 0.8, noise(p, 60, 172 + seed)) * 0.5)));
        // loose coins lying every way on it
        for (int i = 0; i < 22; i++)
        {
            double x = lerp(-hw * 0.85, hw * 0.85, rand()), z = lerp(-hd * 0.8, hd * 0.8, rand());
            var coin = new THREE.CylinderGeometry(0.026, 0.026, 0.005, 12);
            coin.rotateX((rand() - 0.5) * 0.9);
            coin.rotateZ((rand() - 0.5) * 0.9);
            coin.translate(x, height(x, z) + 0.004, z);
            metal.Add(paint(coin, (p, n) => goldAt(p)));
        }
        // a goblet lying on its side
        var cup = new THREE.LatheGeometry(new List<THREE.Vector2>
        {
            new THREE.Vector2(0, 0), new THREE.Vector2(0.022, 0), new THREE.Vector2(0.024, 0.004), new THREE.Vector2(0.006, 0.01),
            new THREE.Vector2(0.006, 0.04), new THREE.Vector2(0.02, 0.05), new THREE.Vector2(0.03, 0.075), new THREE.Vector2(0.031, 0.08),
            new THREE.Vector2(0.027, 0.08), new THREE.Vector2(0.026, 0.074), new THREE.Vector2(0, 0.06),
        }, 14);
        cup.rotateZ(Math.PI / 2 - 0.25);
        cup.rotateY(0.6 + seed);
        cup.translate(0.08, height(0.08, 0.02) + 0.02, 0.02);
        metal.Add(paint(cup, (p, n) => goldAt(p)));
        mesh(g, metal, stuff(0.32, 0.9));
        // a ruby, an emerald and a sapphire among the coins
        var stones = new List<THREE.BufferGeometry>();
        foreach (var (x, z, col) in new[] { (-0.13, 0.04, 0xc81d32), (0.17, -0.06, 0x1f9a55), (-0.02, -0.08, 0x2c5fd0) })
        {
            var gem = new THREE.OctahedronGeometry(0.022, 0);
            gem.scale(1, 0.75, 1);
            gem.rotateY(rand() * 3);
            gem.translate(x, height(x, z) + 0.014, z);
            stones.Add(paint(gem, (p, n) => new THREE.Color(col).lerp(new THREE.Color(0xffffff), Math.Max(0, n.y) * 0.25)));
        }
        mesh(g, stones, stuff(0.12, 0.2));
        g.visible = false;
        return g;
    }

    /// <summary>
    /// A marker float: a round float painted red with a white band, riding half under, and a thin pole out of it with a red
    /// pennant at the top (named "flag", which swings). Its origin is at the waterline.
    /// </summary>
    private static THREE.Group buildBuoy()
    {
        var g = new THREE.Group();
        var shell = new THREE.SphereGeometry(0.18, 16, 12);
        shell.scale(1, 0.82, 1);
        var paintGeo = paint(shell, (p, n) =>
        {
            bool band = p.y > -0.02 && p.y < 0.045;
            return new THREE.Color(band ? 0xf2efe6 : 0xd5352b).lerp(new THREE.Color(0x3d4a3a), p.y < -0.06 ? 0.55 : 0);
        });
        var body = new THREE.Mesh(paintGeo, stuff(0.45, 0.05));
        body.castShadow = true;
        g.add(body);
        var dark = new THREE.MeshStandardMaterial { color = 0x2c2f34, roughness = 0.5, metalness = 0.6 };
        var collar = new THREE.Mesh(new THREE.CylinderGeometry(0.035, 0.05, 0.06, 10), dark);
        collar.position.set(0, 0.16, 0);
        g.add(collar);
        var pole = new THREE.Mesh(new THREE.CylinderGeometry(0.012, 0.016, 1.25, 6), dark);
        pole.position.set(0, 0.78, 0);
        pole.castShadow = true;
        g.add(pole);
        // the pennant: tapering from the pole to a point, with a white stripe along it
        var flagGeo = new THREE.ShapeGeometry(new THREE.Shape(new List<THREE.Vector2> { new THREE.Vector2(0, 0.13), new THREE.Vector2(0.5, 0.01), new THREE.Vector2(0, -0.13) }));
        paint(flagGeo, (p, n) => new THREE.Color(Math.Abs(p.y) < 0.025 && p.x < 0.36 ? 0xf2efe6 : 0xe0302a));
        var flag = new THREE.Mesh(flagGeo, new THREE.MeshStandardMaterial { vertexColors = true, roughness = 0.7, emissive = 0x551010, emissiveIntensity = 0.4, side = THREE.Side.DoubleSide });
        flag.position.set(0.012, 1.28, 0);
        flag.name = "flag";
        g.add(flag);
        var knob = new THREE.Mesh(new THREE.SphereGeometry(0.03, 8, 6), dark);
        knob.position.set(0, 1.42, 0);
        g.add(knob);
        return g;
    }

    /// <summary>A burst of the same gold glints anywhere in the world (a chest dug up on the beach, counted as it goes).</summary>
    public void glint(THREE.Vector3 at, int n, double spread)
    {
        for (int i = 0; i < n; i++)
            sparks.emit(
                new THREE.Vector3(at.x + (JS.Random() - 0.5) * spread, at.y, at.z + (JS.Random() - 0.5) * spread),
                new THREE.Vector3((JS.Random() - 0.5) * 0.9, 0.8 + JS.Random() * 0.9, (JS.Random() - 0.5) * 0.9),
                1.1 + JS.Random() * 0.6,
                gold);
    }

    /// <summary>How many chests are still out there (not yet opened aboard).</summary>
    public int remaining => chests.Count(c => !c.taken);

    /// <summary>
    /// Puts the chests into the world as native objects, following each chest, its lid, its gold, its float and line as they
    /// move. The sparkles stay a particle pool the scene draws until particles are native (S24); the group they were in never moves.
    /// </summary>
    public void Place(THREE.Scene scene)
    {
        group.remove(sparks.points);
        Tracked.PlaceAll(sparks.points, World.Land);
        var live = Realizer.Realize(group, World.Land, World.Layer);
        root = live.root;
        foreach (var c in chests)
        {
            c.groupT = live[c.group];
            c.lidT = live[c.lid];
            c.goldT = live[c.gold];
            c.buoyT = live[c.buoy];
            c.flagT = live[c.buoy.getObjectByName("flag")];
            c.ropeT = live[c.rope];
        }
        foreach (var c in chests) Pose(c);
    }

    private static void Show(UnityEngine.Transform t, bool on)
    {
        if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
    }

    private static UnityEngine.Quaternion Q(THREE.Quaternion q) => new UnityEngine.Quaternion((float)q.x, (float)q.y, (float)q.z, (float)q.w);

    private static double ease(double x)
    {
        x = Math.Max(0, Math.Min(1, x));
        return x * x * (3 - 2 * x);
    }

    // (kept, not new each frame)
    private readonly THREE.Quaternion poseQ = new THREE.Quaternion();
    private readonly THREE.Euler poseE = new THREE.Euler();
    private readonly THREE.Vector3 ringAt = new THREE.Vector3();

    /// <summary>the end of the line on the chest: the ring at its left end, low down, in the chest's own space</summary>
    private static readonly THREE.Vector3 RING = new THREE.Vector3(-(HALF_W + 0.03), -0.09, 0);

    /// <summary>Sets a chest's GameObjects from its numbers.</summary>
    private void Pose(Chest c)
    {
        if (c.groupT == null) return;
        bool afloat = c.state == Chest.AFLOAT;
        if (afloat && !c.floated) return;
        Show(c.groupT, true);
        THREE.Quaternion q;
        if (afloat)
        {
            c.at.set(c.x, c.y, c.z);
            q = poseQ.setFromEuler(poseE.set(c.rx, c.ry, c.rz));
            c.turn.copy(q);
        }
        else q = c.turn;
        c.groupT.localPosition = GameSpace.V(c.at.x, c.at.y, c.at.z);
        c.groupT.localRotation = Q(q);
        // the lid on its hinge, and the gold under it while it is up
        c.lidT.localRotation = GameSpace.Euler(-LID_OPEN * ease(c.lidUp), 0, 0);
        bool goldOn = c.lidUp > 0.01 && c.goldLeft > 0.01;
        Show(c.goldT, goldOn);
        if (goldOn) c.goldT.localScale = GameSpace.V(1, Math.Max(0.02, c.goldLeft), 1);
        // the float and its line, until it comes aboard
        bool marker = !c.taken && !c.buoyIn;
        Show(c.buoyT, marker);
        Show(c.ropeT, marker);
        if (!marker) return;
        double bx = c.bx, bz = c.bz;
        if (!afloat)
        {
            bx += (c.buoyTo.x - bx) * c.buoyPull;
            bz += (c.buoyTo.z - bz) * c.buoyPull;
        }
        c.buoyT.localPosition = GameSpace.V(bx, c.by, bz);
        c.buoyT.localRotation = GameSpace.Euler(c.brx, 0, c.brz);
        if (c.flagT != null) c.flagT.localRotation = GameSpace.Euler(0, c.flagRy, 0);
        // the line from the ring to the foot of the float, a little under the water there
        var r = ringAt.copy(RING).applyQuaternion(q).add(c.at);
        double ex = bx, ey = c.by - 0.06, ez = bz;
        var d = new UnityEngine.Vector3((float)(ex - r.x), (float)(ey - r.y), (float)(ez - r.z));
        float len = d.magnitude;
        c.ropeT.localPosition = GameSpace.V(r.x, r.y, r.z);
        c.ropeT.localRotation = len > 1e-4f ? UnityEngine.Quaternion.FromToRotation(UnityEngine.Vector3.up, d / len) : UnityEngine.Quaternion.identity;
        c.ropeT.localScale = new UnityEngine.Vector3(1, Math.Max(0.01f, len), 1);
    }

    /// <summary>Marks chests as found (when loading a save): those are aboard, opened and empty; the rest float at their spots.</summary>
    public void setTaken(List<bool> flags)
    {
        int next = 0;
        for (int i = 0; i < chests.Count; i++)
        {
            var c = chests[i];
            c.taken = flags != null && i < flags.Count && flags[i];
            c.openT = -1;
            c.lidUp = 0;
            c.buoyPull = 0;
            c.vx = c.vz = 0;
            if (c.taken)
            {
                c.state = Chest.ABOARD;
                c.slot = next++;
                c.goldLeft = 0;
                c.buoyIn = true;
            }
            else
            {
                c.state = Chest.AFLOAT;
                c.slot = -1;
                c.goldLeft = 1;
                c.buoyIn = false;
                c.x = SPOTS[i][0];
                c.z = SPOTS[i][1];
            }
            Pose(c);
        }
    }

    public List<bool> takenFlags() => chests.Select(c => c.taken).ToList();

    /// <summary>Whether a place aboard has a chest in it (or one on its way there).</summary>
    public bool slotTaken(int slot) => chests.Any(c => c.slot == slot);

    /// <summary>
    /// The place aboard for a chest lifted over the side `side` (+1 starboard): that side's, else the other side's, else the
    /// bench. The bench comes last: a chest on it stands out over the ends of the places by the sides, so hands setting one
    /// down there would go in under it.
    /// </summary>
    public int freeSlot(int side)
    {
        int near = side > 0 ? 1 : 0, far = side > 0 ? 0 : 1;
        foreach (int s in new[] { near, far, 2 }) if (!slotTaken(s)) return s;
        return near;
    }

    /// <summary>The player takes hold of a floating chest: from now on the game poses it (setHeld) until it is stowed.</summary>
    public void hold(Chest c, int slot)
    {
        c.state = Chest.HELD;
        c.slot = slot;
        c.buoyPull = 0;
        c.buoyIn = false;
        c.vx = c.vz = 0;
    }

    /// <summary>Poses a held chest at once (the game moves it after this frame's update): where it is and how it is turned, in the world.</summary>
    public void setHeld(Chest c, THREE.Vector3 at, THREE.Quaternion turn)
    {
        c.at.copy(at);
        c.turn.copy(turn);
        Pose(c);
    }

    /// <summary>The held chest is set down in its place aboard, and opened.</summary>
    public void stow(Chest c)
    {
        c.state = Chest.ABOARD;
        c.buoyIn = true;
        c.openT = 0;
    }

    /// <summary>A lift cut short (a save loaded over it): the chest goes back in the water where it was taken from.</summary>
    public void letGo(Chest c)
    {
        if (c.state != Chest.HELD) return;
        c.state = Chest.AFLOAT;
        c.slot = -1;
        c.buoyIn = false;
        c.buoyPull = 0;
        Pose(c);
    }

    // the opening, in seconds from being set down: the lid comes up, the gold is counted, taken out, and the lid goes down
    /// <summary>Whether a chest just set down aboard has its lid up (from when it starts to open until it is shut again).</summary>
    public bool showing
    {
        get
        {
            foreach (var c in chests) if (c.state == Chest.ABOARD && c.openT >= 0 && c.openT < SHUT_FROM) return true;
            return false;
        }
    }

    private const double OPEN_FROM = 0.3, OPEN_UP = 1.1, REVEAL = 0.85, GOLD_FROM = 2.9, GOLD_GONE = 3.4, SHUT_FROM = 3.45, SHUT = 4.0;

    /// <summary>
    /// Floats the chests, lets the boat's hull push them aside, and runs the opening of one just set down aboard.
    /// Returns the chest whose gold has just been counted, or null.
    /// </summary>
    public Chest update(double dt, double t, double level, Boat boat, Func<double, double, double> ground)
    {
        var got = Float(dt, t, level, boat, ground);
        foreach (var c in chests) if (c.state == Chest.AFLOAT) Pose(c);
        return got;
    }

    private Chest Float(double dt, double t, double level, Boat boat, Func<double, double, double> ground)
    {
        Chest got = null;
        bumped = false;
        sparkTimer -= dt;
        foreach (var c in chests)
        {
            if (c.state == Chest.ABOARD && c.openT >= 0)
            {
                double before = c.openT;
                c.openT += dt;
                double o = c.openT;
                c.lidUp = o < OPEN_FROM ? 0 : o < OPEN_UP ? (o - OPEN_FROM) / (OPEN_UP - OPEN_FROM) : o < SHUT_FROM ? 1 : Math.Max(0, 1 - (o - SHUT_FROM) / (SHUT - SHUT_FROM));
                c.goldLeft = o < GOLD_FROM ? 1 : Math.Max(0, 1 - (o - GOLD_FROM) / (GOLD_GONE - GOLD_FROM));
                if (before < REVEAL && o >= REVEAL)
                {
                    c.taken = true;
                    got = c;
                    // a burst of glints out of the open chest
                    for (int i = 0; i < 26; i++)
                        sparks.emit(
                            new THREE.Vector3(c.at.x + (JS.Random() - 0.5) * 0.6, c.at.y + 0.25, c.at.z + (JS.Random() - 0.5) * 0.6),
                            new THREE.Vector3((JS.Random() - 0.5) * 0.9, 0.8 + JS.Random() * 0.9, (JS.Random() - 0.5) * 0.9),
                            1.1 + JS.Random() * 0.6,
                            gold);
                }
                // glints off the gold while it lies open
                if (c.lidUp > 0.5 && c.goldLeft > 0.3 && sparkTimer <= 0)
                    sparks.emit(
                        new THREE.Vector3(c.at.x + (JS.Random() - 0.5) * 0.5, c.at.y + 0.2, c.at.z + (JS.Random() - 0.5) * 0.5),
                        new THREE.Vector3((JS.Random() - 0.5) * 0.2, 0.45, (JS.Random() - 0.5) * 0.2),
                        0.9,
                        gold);
                if (o >= SHUT)
                {
                    c.openT = -1;
                    c.lidUp = 0;
                }
            }
            if (c.taken) continue;
            // the float bobs on its own beside the chest, its pennant flapping
            c.by = level + Math.Sin(t * 1.9 + c.phase * 2) * 0.05;
            c.brx = Math.Sin(t * 1.3 + c.phase) * 0.12;
            c.brz = Math.Cos(t * 1.1 + c.phase * 1.7) * 0.12;
            c.flagRy = Math.Sin(t * 3 + c.phase) * 0.35 + Math.Sin(t * 7.3 + c.phase) * 0.08;
            if (c.state != Chest.AFLOAT) continue;
            // low in the water, rocking with the swell
            c.y = level + 0.04 + Math.Sin(t * 1.4 + c.phase) * 0.05;
            c.rx = Math.Sin(t * 1.1 + c.phase) * 0.05;
            c.ry = c.phase + Math.Sin(t * 0.25 + c.phase) * 0.3;
            c.rz = Math.Cos(t * 0.9 + c.phase) * 0.06;
            c.floated = true;
            // drifting a little after a push, slowing to a stop; never onto the sand
            if (c.vx != 0 || c.vz != 0)
            {
                double nx = c.x + c.vx * dt, nz = c.z + c.vz * dt;
                if (ground(nx, nz) < level - 0.4)
                {
                    c.x = nx;
                    c.z = nz;
                }
                double k = Math.Exp(-dt * 0.7);
                c.vx *= k;
                c.vz *= k;
                if (Math.Abs(c.vx) + Math.Abs(c.vz) < 0.02) c.vx = c.vz = 0;
            }
            if (boat != null) pushAside(c, dt, level, boat, ground);
            // the float lies off the chest's left end on its line
            double cy = Math.Cos(c.ry), sy = Math.Sin(c.ry);
            double ox = -(HALF_W + 1.0), oz = 0.25;
            c.bx = c.x + ox * cy + oz * sy;
            c.bz = c.z - ox * sy + oz * cy;
            if (sparkTimer <= 0)
            {
                sparks.emit(
                    new THREE.Vector3(c.x + (JS.Random() - 0.5) * 0.7, level + 0.55, c.z + (JS.Random() - 0.5) * 0.45),
                    new THREE.Vector3((JS.Random() - 0.5) * 0.3, 0.7, (JS.Random() - 0.5) * 0.3),
                    1.4,
                    gold);
            }
        }
        if (sparkTimer <= 0) sparkTimer = 0.12;
        sparks.update(dt);
        return got;
    }

    /// <summary>
    /// A floating chest the hull has run onto is pushed out to its side, and drifts on a little the way it was shoved:
    /// a boat no longer sails through them (nor picks them up by running into them).
    /// </summary>
    private void pushAside(Chest c, double dt, double level, Boat boat, Func<double, double, double> ground)
    {
        double h = boat.heading;
        double fx = -Math.Sin(h), fz = -Math.Cos(h), rx = Math.Cos(h), rz = -Math.Sin(h);
        double dx = c.x - boat.x, dz = c.z - boat.z;
        // in the boat's own space: across (+ to starboard) and along (+ toward the stern)
        double side = dx * rx + dz * rz, along = -(dx * fx + dz * fz);
        if (along < Boat.STEM_Z - PUSH_R || along > Boat.TRANSOM_Z + PUSH_R) return;
        double half = Boat.halfBeamAt(Math.Max(Boat.STEM_Z + 0.05, Math.Min(Boat.TRANSOM_Z, along))) + PUSH_R;
        if (Math.Abs(side) >= half) return;
        double sgn = side >= 0 ? 1 : -1;
        double nx = boat.x + rx * sgn * half - fx * along, nz = boat.z + rz * sgn * half - fz * along;
        if (ground(nx, nz) >= level - 0.4) return;
        c.x = nx;
        c.z = nz;
        // shoved off at a pace that goes with the boat's
        double shove = Math.Min(1.6, 0.25 + Math.Abs(boat.speed) * 0.22);
        c.vx = rx * sgn * shove;
        c.vz = rz * sgn * shove;
        bumped = true;
    }

    /// <summary>
    /// Poses the chests aboard from the boat as it is now (after it has moved this frame), each in its place; a chest still
    /// being lifted is posed by the game.
    /// </summary>
    public void poseAboard(Boat boat)
    {
        foreach (var c in chests)
        {
            if (c.state != Chest.ABOARD || c.slot < 0) continue;
            var s = SLOTS[c.slot];
            boat.toWorld(c.at.set(s.x, s.y, s.z));
            boat.turnOf(c.turn).multiply(poseQ.setFromAxisAngle(UP, s.yaw));
            Pose(c);
        }
    }

    private static readonly THREE.Vector3 UP = new THREE.Vector3(0, 1, 0);
}
